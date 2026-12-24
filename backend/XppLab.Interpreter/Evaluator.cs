using System.Globalization;
using System.Text;

namespace XppLab.Interpreter;

/// <summary>
/// Deterministic tree-walking evaluator for the supported educational X++ subset.
/// No host-language compilation, reflection, filesystem or network access is available to user code.
/// </summary>
public sealed class Evaluator
{
    private readonly ProgramNode _program;
    private readonly string _source;
    private readonly DiagnosticBag _diagnostics;
    private readonly ExecutionBudget _budget;
    private readonly TraceCollector _trace;
    private readonly SandboxDatabase _database;
    private readonly List<string> _output = new();

    private readonly Dictionary<string, ClassDeclaration> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MethodDeclaration> _globalMethods = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Class, string Method), MethodDeclaration> _classMethods = new();
    private Scope _scope = new("global");
    private ClassDeclaration? _currentClass;
    private ObjectValue? _currentObject;

    public Evaluator(ProgramNode program, string source, DiagnosticBag diagnostics,
        ExecutionBudget budget, TraceCollector trace, SandboxDatabase database)
    {
        _program = program;
        _source = source;
        _diagnostics = diagnostics;
        _budget = budget;
        _trace = trace;
        _database = database;
    }

    public IReadOnlyList<string> Output => _output;
    public Scope GlobalScope => _scope;

    public RuntimeValue? Execute()
    {
        CollectDeclarations();
        try
        {
            RuntimeValue? last = new VoidValue();
            foreach (var stmt in _program.Statements)
            {
                if (!_budget.Step())
                {
                    _diagnostics.Error("XPP_BUDGET_EXCEEDED", "Execution exceeded the step or wall-clock limit.", stmt.Span, "runtime");
                    return null;
                }
                if (stmt is ClassDeclaration or MethodDeclaration) continue;
                last = ExecuteStatement(stmt);
            }
            return last;
        }
        catch (XppRuntimeException ex)
        {
            _diagnostics.Error(ex.Code, ex.Message, ex.Span, "runtime");
            return null;
        }
        catch (OperationCanceledException)
        {
            _diagnostics.Error("XPP_TIMEOUT", "Execution was cancelled.", SourceSpan.None, "runtime");
            return null;
        }
    }

    private void CollectDeclarations()
    {
        foreach (var stmt in _program.Statements)
        {
            if (stmt is ClassDeclaration cls)
            {
                _classes[cls.Name] = cls;
                foreach (var m in cls.Members)
                    if (m is MethodMember mm)
                        _classMethods[(cls.Name, mm.Method.Name)] = mm.Method;
            }
            else if (stmt is MethodDeclaration method)
                _globalMethods[method.Name] = method;
        }
    }

    private void Record(SourceSpan span, string kind, string label)
    {
        _trace.Record(span, kind, label, _scope, _output);
    }

    private static string Snippet(string source, SourceSpan span)
    {
        if (span.Offset < 0 || span.Offset >= source.Length) return string.Empty;
        int end = Math.Min(source.Length, span.Offset + Math.Max(span.Length, 1));
        int newline = source.IndexOf('\n', span.Offset, end - span.Offset);
        if (newline >= 0) end = newline;
        return source[span.Offset..end].Trim();
    }

    private RuntimeValue ExecuteStatement(Statement stmt)
    {
        if (!_budget.Step()) throw new XppRuntimeException("XPP_BUDGET_EXCEEDED", "Execution exceeded the step or wall-clock limit.", stmt.Span);

        switch (stmt)
        {
            case VarDeclStatement v:
            {
                Record(v.Span, "decl", $"{v.TypeName} {v.Name}");
                RuntimeValue value = v.Initializer is not null
                    ? Evaluate(v.Initializer)
                    : DefaultValue(v.TypeName, v.Span);
                var declaredType = ResolveDeclaredType(v.TypeName, value);
                CheckAssignmentCompatibility(declaredType, value, v.Span);
                _scope.Define(v.Name, declaredType, Coerce(value, declaredType));
                return new VoidValue();
            }
            case AssignStatement a:
            {
                Record(a.Span, "assign", a.Name);
                var current = RequireVariable(a.Name, a.Span);
                var rhs = Evaluate(a.Value);
                RuntimeValue result = a.Operator switch
                {
                    "=" => rhs,
                    "+=" => Binary("+", current.Value, rhs, a.Span),
                    "-=" => Binary("-", current.Value, rhs, a.Span),
                    "*=" => Binary("*", current.Value, rhs, a.Span),
                    "/=" => Binary("/", current.Value, rhs, a.Span),
                    _ => throw new XppRuntimeException("XPP_UNSUPPORTED", $"Assignment operator '{a.Operator}' is not supported.", a.Span)
                };
                CheckAssignmentCompatibility(current.Type, result, a.Span);
                _scope.TryAssign(a.Name, Coerce(result, current.Type));
                return new VoidValue();
            }
            case MemberAssignStatement m:
            {
                Record(m.Span, "assign", "...");
                var target = Evaluate(m.Target);
                switch (target)
                {
                    case ObjectValue obj when obj.Fields.TryGetValue(m.Member, out var existing):
                    {
                        var rhs = Evaluate(m.Value);
                        var val = m.Operator == "=" ? rhs : Binary(m.Operator[..1], existing, rhs, m.Span);
                        obj.Fields[m.Member] = val;
                        return val;
                    }
                    case TableBufferValue buf when buf.Fields.ContainsKey(m.Member):
                    {
                        var rhs = Evaluate(m.Value);
                        var existing = buf.Fields[m.Member];
                        var val = m.Operator == "=" ? rhs : Binary(m.Operator[..1], existing, rhs, m.Span);
                        buf.Fields[m.Member] = CoerceField(val, existing);
                        return val;
                    }
                    default:
                        throw new XppRuntimeException("XPP_UNKNOWN_FIELD", $"Field '{m.Member}' does not exist on the target.", m.Span);
                }
            }
            case IndexAssignStatement ia:
            {
                Record(ia.Span, "assign", "[]");
                var target = Evaluate(ia.Target);
                var index = AsInt(Evaluate(ia.Index), ia.Span);
                var value = Evaluate(ia.Value);
                switch (target)
                {
                    case CollectionValue { CollectionKind: "Map", MapItems: not null } map:
                        if (index < 0) throw new XppRuntimeException("XPP_INDEX_RANGE", "Map index cannot be negative.", ia.Span);
                        map.Items.Add(value);
                        map.MapItems[index.ToString(CultureInfo.InvariantCulture)] = value;
                        break;
                    case ContainerValue container:
                    {
                        int pos = index - 1;
                        if (pos < 0 || pos >= container.Items.Count)
                            throw new XppRuntimeException("XPP_INDEX_RANGE", "Container index is out of range (containers are 1-based).", ia.Span);
                        container.Items[pos] = value;
                        break;
                    }
                    case CollectionValue list when list.CollectionKind == "List":
                    {
                        if (index < 0 || index >= list.Items.Count)
                            throw new XppRuntimeException("XPP_INDEX_RANGE", "List index is out of range.", ia.Span);
                        list.Items[index] = value;
                        break;
                    }
                    default:
                        throw new XppRuntimeException("XPP_UNSUPPORTED", "Index assignment is not supported on this value.", ia.Span);
                }
                return value;
            }
            case ExpressionStatement es:
                Record(es.Span, "expr", Snippet(_source, es.Span));
                return Evaluate(es.Expression);
            case BlockStatement block:
            {
                var saved = _scope;
                _scope = new Scope("block", saved);
                try
                {
                    RuntimeValue? last = new VoidValue();
                    foreach (var s in block.Statements) last = ExecuteStatement(s);
                    return last ?? new VoidValue();
                }
                finally { _scope = saved; }
            }
            case IfStatement iff:
            {
                Record(iff.Span, "if", Snippet(_source, iff.Span));
                if (Evaluate(iff.Condition).IsTruthy) return ExecuteStatement(iff.Then);
                return iff.Else is not null ? ExecuteStatement(iff.Else) : new VoidValue();
            }
            case WhileStatement wh:
            {
                Record(wh.Span, "while", Snippet(_source, wh.Span));
                while (Evaluate(wh.Condition).IsTruthy)
                {
                    if (!_budget.Step()) throw new XppRuntimeException("XPP_BUDGET_EXCEEDED", "Execution exceeded the step or wall-clock limit.", wh.Span);
                    try { ExecuteStatement(wh.Body); }
                    catch (BreakSignal) { break; }
                    catch (ContinueSignal) { continue; }
                }
                return new VoidValue();
            }
            case ForStatement f:
            {
                Record(f.Span, "for", Snippet(_source, f.Span));
                var saved = _scope;
                _scope = new Scope("for", saved);
                try
                {
                    if (f.Initializer is not null) ExecuteStatement(f.Initializer);
                    while (f.Condition is null || Evaluate(f.Condition).IsTruthy)
                    {
                        if (!_budget.Step()) throw new XppRuntimeException("XPP_BUDGET_EXCEEDED", "Execution exceeded the step or wall-clock limit.", f.Span);
                        try { ExecuteStatement(f.Body); }
                        catch (BreakSignal) { break; }
                        catch (ContinueSignal) { /* fall through to step */ }
                        if (f.Step is not null) ExecuteStatement(f.Step);
                    }
                    return new VoidValue();
                }
                finally { _scope = saved; }
            }
            case BreakStatement:
                throw new BreakSignal();
            case ContinueStatement:
                throw new ContinueSignal();
            case ReturnStatement ret:
                throw new ReturnSignal(ret.Value is not null ? Evaluate(ret.Value) : new VoidValue());
            case SelectStatement sel:
                ExecuteSelect(sel);
                return new VoidValue();
            default:
                throw new XppRuntimeException("XPP_UNSUPPORTED", $"Statement '{stmt.GetType().Name}' is not executable.", stmt.Span);
        }
    }

    private void ExecuteSelect(SelectStatement sel)
    {
        Record(sel.Span, "select", Snippet(_source, sel.Span));
        string tableName = ResolveBufferTableName(sel.TableName, sel.Span);
        var rows = _database.Rows(tableName)
            .Select(r => new Dictionary<string, RuntimeValue>(r, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (sel.Where is not null)
            rows = rows.Where(r => { BindBuffer(sel.Alias, tableName, r); return Evaluate(sel.Where).IsTruthy; }).ToList();

        // Joins (inner / exists / notExists) over the company-scoped fixture rows.
        foreach (var join in sel.Joins)
        {
            string joinTable = ResolveBufferTableName(join.TableName, join.Span);
            var joinRows = _database.Rows(joinTable)
                .Select(r => new Dictionary<string, RuntimeValue>(r, StringComparer.OrdinalIgnoreCase))
                .ToList();
            var matched = new List<Dictionary<string, RuntimeValue>>();
            foreach (var outer in rows)
            {
                BindBuffer(sel.Alias, tableName, outer);
                bool any = false;
                foreach (var inner in joinRows)
                {
                    BindBuffer(join.Alias, joinTable, inner);
                    bool ok = join.Condition is null || Evaluate(join.Condition).IsTruthy;
                    if (ok) { any = true; if (!join.IsExists) matched.Add(Merge(outer, joinTable, inner)); }
                }
                if (join.IsNotExists && !any) matched.Add(outer);
                else if (join.IsExists && any) matched.Add(outer);
            }
            rows = matched;
        }

        foreach (var (field, desc) in sel.OrderBy.AsEnumerable().Reverse())
        {
            rows = rows.OrderBy(r => r.TryGetValue(field, out var v) ? v : new StrValue(""),
                Comparer<RuntimeValue>.Create((a, b) => desc ? -CompareValues(a, b) : CompareValues(a, b))).ToList();
        }

        if (sel.FirstOnly) rows = rows.Take(sel.FirstOnlyCount).ToList();

        if (sel.Body is not null)
        {
            foreach (var row in rows)
            {
                if (!_budget.Step()) throw new XppRuntimeException("XPP_BUDGET_EXCEEDED", "Execution exceeded the step or wall-clock limit.", sel.Span);
                BindBuffer(sel.Alias, tableName, row);
                try { ExecuteStatement(sel.Body); }
                catch (BreakSignal) { break; }
                catch (ContinueSignal) { continue; }
            }
        }
        else if (rows.Count > 0)
        {
            BindBuffer(sel.Alias, tableName, rows[0]);
        }
        else
        {
            if (!_scope.TryGet(sel.Alias, out _) && !SandboxFixtures.TableFields.ContainsKey(sel.TableName))
                throw new XppRuntimeException("XPP_UNDECLARED_BUFFER", $"Table buffer '{sel.Alias}' is not declared.", sel.Span);
            BindBuffer(sel.Alias, tableName, NewBuffer(tableName));
        }
    }

    private Dictionary<string, RuntimeValue> Merge(Dictionary<string, RuntimeValue> outer, string joinTable, Dictionary<string, RuntimeValue> inner)
    {
        var merged = new Dictionary<string, RuntimeValue>(outer, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in inner)
        {
            if (k.Equals("DataAreaId", StringComparison.OrdinalIgnoreCase)) continue;
            merged[joinTable + "." + k] = v;
        }
        return merged;
    }

    private string ResolveBufferTableName(string nameOrType, SourceSpan span)
    {
        if (SandboxFixtures.TableFields.ContainsKey(nameOrType)) return nameOrType;
        if (_scope.TryGet(nameOrType, out var v) && v.Value is TableBufferValue buf) return buf.TableName;
        throw new XppRuntimeException("XPP_UNKNOWN_TABLE", $"Table '{nameOrType}' is not part of the educational sandbox.", span);
    }

    private void BindBuffer(string name, string tableName, Dictionary<string, RuntimeValue> fields)
    {
        var full = new Dictionary<string, RuntimeValue>(fields, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in fields)
            if (!k.Contains('.')) full[tableName + "." + k] = v;
        _scope.Define(name, XppType.TableBuffer, new TableBufferValue(tableName, full));
    }

    private RuntimeValue Evaluate(Expression expr)
    {
        if (!_budget.Step()) throw new XppRuntimeException("XPP_BUDGET_EXCEEDED", "Execution exceeded the step or wall-clock limit.", expr.Span);
        switch (expr)
        {
            case LiteralExpression lit:
                return lit.Type switch
                {
                    XppType.Int => new IntValue(Convert.ToInt32(lit.Value, CultureInfo.InvariantCulture)),
                    XppType.Int64 => new Int64Value(Convert.ToInt64(lit.Value, CultureInfo.InvariantCulture)),
                    XppType.Real => new RealValue(Convert.ToDecimal(lit.Value, CultureInfo.InvariantCulture)),
                    XppType.Str => new StrValue(Convert.ToString(lit.Value, CultureInfo.InvariantCulture) ?? string.Empty),
                    XppType.Boolean => new BoolValue(Convert.ToBoolean(lit.Value, CultureInfo.InvariantCulture)),
                    _ => new VoidValue()
                };
            case IdentifierExpression id:
            {
                if (id.Name.StartsWith("Types::", StringComparison.OrdinalIgnoreCase))
                    return new StrValue(id.Name);
                if (_scope.TryGet(id.Name, out var found)) return found.Value;
                throw new XppRuntimeException("XPP_UNDECLARED_VARIABLE", $"Identifier '{id.Name}' is not declared.", id.Span);
            }
            case UnaryExpression u:
            {
                if (u.Operator.StartsWith("pre", StringComparison.Ordinal) || u.Operator.StartsWith("post", StringComparison.Ordinal))
                    return EvaluateIncrement(u);
                var v = Evaluate(u.Operand);
                if (u.Operator == "!") return new BoolValue(!v.IsTruthy);
                if (u.Operator == "-") return Negate(v, u.Span);
                return v;
            }
            case BinaryExpression b:
            {
                if (b.Operator == "&&")
                {
                    var l = Evaluate(b.Left);
                    return new BoolValue(l.IsTruthy && Evaluate(b.Right).IsTruthy);
                }
                if (b.Operator == "||")
                {
                    var l = Evaluate(b.Left);
                    return new BoolValue(l.IsTruthy || Evaluate(b.Right).IsTruthy);
                }
                return Binary(b.Operator, Evaluate(b.Left), Evaluate(b.Right), b.Span);
            }
            case MemberAccessExpression m:
            {
                var target = Evaluate(m.Target);
                return target switch
                {
                    ObjectValue obj when obj.Fields.TryGetValue(m.Member, out var field) => field,
                    TableBufferValue buf when buf.Fields.TryGetValue(m.Member, out var field) => field,
                    _ => throw new XppRuntimeException("XPP_UNKNOWN_FIELD", $"Member '{m.Member}' is not available on {target.Display()}.", m.Span)
                };
            }
            case IndexAccessExpression i:
            {
                var target = Evaluate(i.Target);
                var index = AsInt(Evaluate(i.Index), i.Span);
                return target switch
                {
                    ContainerValue c => index >= 1 && index <= c.Items.Count ? c.Items[index - 1]
                        : throw new XppRuntimeException("XPP_INDEX_RANGE", "Container index is out of range (1-based).", i.Span),
                    CollectionValue { CollectionKind: "List" } l => index >= 0 && index < l.Items.Count ? l.Items[index]
                        : throw new XppRuntimeException("XPP_INDEX_RANGE", "List index is out of range (0-based).", i.Span),
                    CollectionValue { CollectionKind: "Map", MapItems: not null } mp =>
                        mp.MapItems.TryGetValue(index.ToString(CultureInfo.InvariantCulture), out var v) ? v
                        : throw new XppRuntimeException("XPP_KEY_NOT_FOUND", "Map key not found.", i.Span),
                    _ => throw new XppRuntimeException("XPP_UNSUPPORTED", "Index access is not supported on this value.", i.Span)
                };
            }
            case ContainerExpression c:
            {
                var items = c.Items.Select(Evaluate).ToList();
                CheckCollectionSize(items.Count, c.Span);
                return new ContainerValue(items);
            }
            case NewExpression n:
                return EvaluateNew(n);
            case CallExpression call:
                return EvaluateCall(call);
            default:
                throw new XppRuntimeException("XPP_UNSUPPORTED", "Expression is not executable.", expr.Span);
        }
    }

    private RuntimeValue EvaluateIncrement(UnaryExpression u)
    {
        bool isPre = u.Operator.StartsWith("pre", StringComparison.Ordinal);
        bool isPlus = u.Operator.EndsWith("++", StringComparison.Ordinal);
        string delta = isPlus ? "+" : "-";
        var operand = u.Operand;
        if (operand is IdentifierExpression id)
        {
            var current = RequireVariable(id.Name, u.Span);
            var next = Binary(delta, current.Value, new IntValue(1), u.Span);
            CheckAssignmentCompatibility(current.Type, next, u.Span);
            var coerced = Coerce(next, current.Type);
            _scope.TryAssign(id.Name, coerced);
            return isPre ? coerced : current.Value;
        }
        if (operand is MemberAccessExpression m)
        {
            var target = Evaluate(m.Target);
            var fields = target switch
            {
                ObjectValue o => o.Fields,
                TableBufferValue b => b.Fields,
                _ => throw new XppRuntimeException("XPP_INVALID_ASSIGNMENT", "Cannot increment this member.", u.Span)
            };
            if (!fields.TryGetValue(m.Member, out var existing))
                throw new XppRuntimeException("XPP_UNKNOWN_FIELD", $"Field '{m.Member}' does not exist.", u.Span);
            var next = Binary(delta, existing, new IntValue(1), u.Span);
            fields[m.Member] = CoerceField(next, existing);
            return isPre ? fields[m.Member] : existing;
        }
        throw new XppRuntimeException("XPP_INVALID_ASSIGNMENT", "Increment/decrement requires a variable or field.", u.Span);
    }

    private RuntimeValue EvaluateNew(NewExpression n)
    {
        var args = n.Arguments.Select(Evaluate).ToList();
        if (_classes.TryGetValue(n.TypeName, out var cls))
        {
            var obj = Instantiate(cls, n.Span);
            var ctor = FindMethod(cls, "new") ?? FindMethod(cls, cls.Name);
            if (ctor is not null) InvokeClassMethod(cls, obj, ctor, args, n.Span);
            return obj;
        }
        if (SandboxFixtures.TableFields.ContainsKey(n.TypeName))
        {
            var buf = NewBuffer(n.TypeName);
            return new TableBufferValue(n.TypeName, buf);
        }
        if (n.TypeName.Equals("List", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Count != 1) throw new XppRuntimeException("XPP_ARITY", "List constructor expects one Types:: value.", n.Span);
            return new CollectionValue("List", args[0].Display(), new List<RuntimeValue>());
        }
        if (n.TypeName.Equals("Map", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Count != 2) throw new XppRuntimeException("XPP_ARITY", "Map constructor expects key and value Types:: values.", n.Span);
            return new CollectionValue("Map", args[0].Display() + " -> " + args[1].Display(), new List<RuntimeValue>(), new Dictionary<string, RuntimeValue>());
        }
        if (n.TypeName.Equals("Set", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Count != 1) throw new XppRuntimeException("XPP_ARITY", "Set constructor expects one Types:: value.", n.Span);
            return new CollectionValue("Set", args[0].Display(), new List<RuntimeValue>());
        }
        throw new XppRuntimeException("XPP_UNKNOWN_TYPE", $"Cannot construct '{n.TypeName}'.", n.Span);
    }

    private ObjectValue Instantiate(ClassDeclaration cls, SourceSpan span)
    {
        var fields = new Dictionary<string, RuntimeValue>(StringComparer.OrdinalIgnoreCase);
        if (cls.BaseClass is not null)
        {
            if (!_classes.TryGetValue(cls.BaseClass, out var baseClass))
                throw new XppRuntimeException("XPP_UNKNOWN_TYPE", $"Base class '{cls.BaseClass}' is not declared.", span);
            var baseObj = Instantiate(baseClass, span);
            foreach (var (k, v) in baseObj.Fields) fields[k] = v;
        }
        foreach (var member in cls.Members)
        {
            if (member is FieldMember f && !f.IsStatic)
            {
                fields[f.Name] = f.Initializer is not null
                    ? EvaluateWithFields(f.Initializer!, new ObjectValue(cls.Name, fields))
                    : DefaultValue(f.TypeName, f.Span);
            }
        }
        return new ObjectValue(cls.Name, fields);
    }

    private RuntimeValue EvaluateWithFields(Expression expr, ObjectValue obj)
    {
        var saved = _scope;
        _scope = new Scope("field-init", saved);
        _scope.Define("this", XppType.Object, obj);
        try { return Evaluate(expr); }
        finally { _scope = saved; }
    }

    private MethodDeclaration? FindMethod(ClassDeclaration cls, string name, int depth = 0)
    {
        if (depth > 32) return null;
        if (_classMethods.TryGetValue((cls.Name, name), out var m)) return m;
        if (cls.BaseClass is not null && _classes.TryGetValue(cls.BaseClass, out var baseCls))
            return FindMethod(baseCls, name, depth + 1);
        return null;
    }

    private RuntimeValue InvokeClassMethod(ClassDeclaration cls, ObjectValue obj, MethodDeclaration method, List<RuntimeValue> args, SourceSpan span)
    {
        if (!_budget.EnterCall()) throw new XppRuntimeException("XPP_RECURSION_LIMIT", "Maximum call depth (64) exceeded.", span);
        var saved = _scope;
        var savedClass = _currentClass;
        var savedObject = _currentObject;
        _currentClass = cls;
        _currentObject = obj;
        try
        {
            var objectScope = new ObjectScope(obj, saved);
            var callScope = new Scope("method", objectScope);
            if (method.Parameters.Count != args.Count)
                throw new XppRuntimeException("XPP_ARITY", $"Method '{method.Name}' expects {method.Parameters.Count} argument(s), got {args.Count}.", span);
            for (int i = 0; i < args.Count; i++)
            {
                var pt = ResolveDeclaredType(method.Parameters[i].TypeName, args[i]);
                callScope.Define(method.Parameters[i].Name, pt, Coerce(args[i], pt));
            }
            _scope = callScope;
            try { ExecuteStatement(method.Body); }
            catch (ReturnSignal r) { return r.Value; }
            return new VoidValue();
        }
        finally { _scope = saved; _currentClass = savedClass; _currentObject = savedObject; _budget.ExitCall(); }
    }

    private RuntimeValue EvaluateCall(CallExpression call)
    {
        var args = call.Arguments.Select(Evaluate).ToList();
        if (call.Target is not null)
        {
            var target = Evaluate(call.Target);
            return target switch
            {
                ObjectValue obj => InvokeObjectMethod(obj, call.Name, args, call.Span),
                TableBufferValue buf => call.Arguments.Count == 0 ? InvokeBufferMethod(buf, call.Name, call.Span)
                    : throw new XppRuntimeException("XPP_ARITY", "Table buffer CRUD methods take no arguments.", call.Span),
                CollectionValue col => InvokeCollectionMethod(col, call.Name, args, call.Span),
                _ => throw new XppRuntimeException("XPP_UNSUPPORTED", $"Method calls on {target.Display()} are not supported.", call.Span)
            };
        }

        if (call.Name.Equals("super", StringComparison.OrdinalIgnoreCase))
        {
            if (_currentObject is null)
                throw new XppRuntimeException("XPP_UNSUPPORTED", "super() can only be called inside a class constructor or method.", call.Span);
            return InvokeObjectMethod(_currentObject, "super", args, call.Span);
        }

        if (_globalMethods.TryGetValue(call.Name, out var method))
        {
            if (!_budget.EnterCall()) throw new XppRuntimeException("XPP_RECURSION_LIMIT", "Maximum call depth (64) exceeded.", call.Span);
            var saved = _scope;
            try
            {
                var callScope = new Scope("method", saved);
                if (method.Parameters.Count != args.Count)
                    throw new XppRuntimeException("XPP_ARITY", $"Method '{call.Name}' expects {method.Parameters.Count} argument(s), got {args.Count}.", call.Span);
                for (int i = 0; i < args.Count; i++)
                {
                    var pt = ResolveDeclaredType(method.Parameters[i].TypeName, args[i]);
                    callScope.Define(method.Parameters[i].Name, pt, Coerce(args[i], pt));
                }
                _scope = callScope;
                try { ExecuteStatement(method.Body); }
                catch (ReturnSignal r) { return r.Value; }
                return new VoidValue();
            }
            finally { _scope = saved; _budget.ExitCall(); }
        }

        return Builtin(call.Name, args, call.Span);
    }

    private RuntimeValue InvokeObjectMethod(ObjectValue obj, string name, List<RuntimeValue> args, SourceSpan span)
    {
        if (!_classes.TryGetValue(obj.ClassName, out var cls))
            throw new XppRuntimeException("XPP_UNKNOWN_TYPE", $"Class '{obj.ClassName}' is not declared.", span);
        if (name.Equals("super", StringComparison.OrdinalIgnoreCase))
        {
            if (cls.BaseClass is null || !_classes.TryGetValue(cls.BaseClass, out var baseCls))
                throw new XppRuntimeException("XPP_UNSUPPORTED", "super() requires a base class.", span);
            var ctor = FindMethod(baseCls, "new") ?? FindMethod(baseCls, baseCls.Name);
            if (ctor is null) return new VoidValue();
            return InvokeClassMethod(baseCls, obj, ctor, args, span);
        }
        var method = FindMethod(cls, name) ?? throw new XppRuntimeException("XPP_UNKNOWN_METHOD", $"Method '{name}' does not exist on '{obj.ClassName}'.", span);
        return InvokeClassMethod(cls, obj, method, args, span);
    }

    private RuntimeValue InvokeBufferMethod(TableBufferValue buf, string name, SourceSpan span)
    {
        if (name.Equals("insert", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("update", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("delete", StringComparison.OrdinalIgnoreCase))
            return InvokeBufferCrud(buf, name, span);
        throw new XppRuntimeException("XPP_UNKNOWN_METHOD", $"Table buffer method '{name}' is not supported.", span);
    }

    private RuntimeValue InvokeBufferCrud(TableBufferValue buf, string method, SourceSpan span)
    {
        var keyFields = buf.TableName switch
        {
            "CustTable" => new[] { "AccountNum" },
            "SalesTable" => new[] { "SalesId" },
            "SalesLine" => new[] { "SalesId", "LineNum" },
            "InventTable" => new[] { "ItemId" },
            _ => Array.Empty<string>()
        };
        switch (method.ToLowerInvariant())
        {
            case "insert": _database.Insert(buf.TableName, new Dictionary<string, RuntimeValue>(buf.Fields, StringComparer.OrdinalIgnoreCase)); return new VoidValue();
            case "update": _database.Update(buf.TableName, keyFields, buf.Fields); return new VoidValue();
            case "delete": _database.Delete(buf.TableName, keyFields, buf.Fields); return new VoidValue();
            default: throw new XppRuntimeException("XPP_UNKNOWN_METHOD", $"Table method '{method}' is not supported.", span);
        }
    }

    private RuntimeValue InvokeCollectionMethod(CollectionValue col, string name, List<RuntimeValue> args, SourceSpan span)
    {
        switch (col.CollectionKind, name.ToLowerInvariant())
        {
            case ("List", "addend") or ("List", "addstart"):
                RequireArgs(args, 1, name, span);
                CheckCollectionSize(col.Items.Count + 1, span);
                if (name.Equals("addstart", StringComparison.OrdinalIgnoreCase)) col.Items.Insert(0, args[0]);
                else col.Items.Add(args[0]);
                return new VoidValue();
            case ("List", "removeend"):
                RequireArgs(args, 0, name, span);
                if (col.Items.Count == 0) throw new XppRuntimeException("XPP_COLLECTION_EMPTY", "Cannot remove from an empty List.", span);
                var last = col.Items[^1]; col.Items.RemoveAt(col.Items.Count - 1); return last;
            case ("List", "removestart"):
                RequireArgs(args, 0, name, span);
                if (col.Items.Count == 0) throw new XppRuntimeException("XPP_COLLECTION_EMPTY", "Cannot remove from an empty List.", span);
                var first = col.Items[0]; col.Items.RemoveAt(0); return first;
            case ("List", "count") or ("Set", "count") or ("Map", "count"):
                RequireArgs(args, 0, name, span);
                return new IntValue(col.CollectionKind == "Map" ? col.MapItems!.Count : col.Items.Count);
            case ("List", "empty") or ("Set", "empty") or ("Map", "empty"):
                RequireArgs(args, 0, name, span);
                return new BoolValue(col.CollectionKind == "Map" ? col.MapItems!.Count == 0 : col.Items.Count == 0);
            case ("Set", "add"):
                RequireArgs(args, 1, name, span);
                CheckCollectionSize(col.Items.Count + 1, span);
                if (!col.Items.Any(x => CompareKeys(x, args[0]) == 0)) col.Items.Add(args[0]);
                return new VoidValue();
            case ("Set", "remove"):
                RequireArgs(args, 1, name, span);
                col.Items.RemoveAll(x => CompareKeys(x, args[0]) == 0);
                return new VoidValue();
            case ("Set", "exists"):
                RequireArgs(args, 1, name, span);
                return new BoolValue(col.Items.Any(x => CompareKeys(x, args[0]) == 0));
            case ("Map", "insert"):
                RequireArgs(args, 2, name, span);
                CheckCollectionSize(col.MapItems!.Count + 1, span);
                col.MapItems[args[0].Display()] = args[1];
                return new VoidValue();
            case ("Map", "lookup"):
                RequireArgs(args, 1, name, span);
                return col.MapItems!.TryGetValue(args[0].Display(), out var found) ? found
                    : throw new XppRuntimeException("XPP_KEY_NOT_FOUND", $"Map key '{args[0].Display()}' not found.", span);
            case ("Map", "exists"):
                RequireArgs(args, 1, name, span);
                return new BoolValue(col.MapItems!.ContainsKey(args[0].Display()));
            case ("Map", "remove"):
                RequireArgs(args, 1, name, span);
                return new BoolValue(col.MapItems!.Remove(args[0].Display()));
            default:
                throw new XppRuntimeException("XPP_UNKNOWN_METHOD", $"Method '{name}' is not supported on {col.CollectionKind}.", span);
        }
    }

    private static void RequireArgs(List<RuntimeValue> args, int count, string name, SourceSpan span)
    {
        if (args.Count != count) throw new XppRuntimeException("XPP_ARITY", $"'{name}' expects {count} argument(s), got {args.Count}.", span);
    }

    private RuntimeValue Builtin(string name, List<RuntimeValue> args, SourceSpan span)
    {
        static string S(RuntimeValue v) => v is StrValue s ? s.Value : v.Display();

        switch (name.ToLowerInvariant())
        {
            case "info":
                RequireArgs(args, 1, name, span);
            {
                var line = S(args[0]);
                if (!_budget.AddOutput(line.Length + 1))
                    throw new XppRuntimeException("XPP_OUTPUT_LIMIT", "Output exceeds the 64 KiB limit.", span);
                _output.Add(line);
                return new VoidValue();
            }
            case "int2str":
                RequireArgs(args, 1, name, span);
                return new StrValue(AsInt(args[0], span).ToString(CultureInfo.InvariantCulture));
            case "int642str":
                RequireArgs(args, 1, name, span);
                return new StrValue(AsInt64(args[0], span).ToString(CultureInfo.InvariantCulture));
            case "real2str":
                RequireArgs(args, 1, name, span);
                return new StrValue(AsDecimal(args[0], span).ToString(CultureInfo.InvariantCulture));
            case "num2str":
                RequireArgs(args, 2, name, span);
                return new StrValue(AsDecimal(args[0], span).ToString("F" + Math.Clamp(AsInt(args[1], span), 0, 10), CultureInfo.InvariantCulture));
            case "any2str":
                RequireArgs(args, 1, name, span);
                return new StrValue(args[0].Display());
            case "str2int":
                RequireArgs(args, 1, name, span);
                if (!int.TryParse(S(args[0]).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int si))
                    throw new XppRuntimeException("XPP_CONVERSION", $"Cannot convert '{S(args[0])}' to int.", span);
                return new IntValue(si);
            case "str2int64":
                RequireArgs(args, 1, name, span);
                if (!long.TryParse(S(args[0]).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long sl))
                    throw new XppRuntimeException("XPP_CONVERSION", $"Cannot convert '{S(args[0])}' to int64.", span);
                return new Int64Value(sl);
            case "strlen":
                RequireArgs(args, 1, name, span);
                return new IntValue(S(args[0]).Length);
            case "substr":
                RequireArgs(args, 3, name, span);
            {
                string text = S(args[0]);
                int start = AsInt(args[1], span), len = AsInt(args[2], span);
                if (start < 1 || len < 0) throw new XppRuntimeException("XPP_ARGUMENT_RANGE", "subStr expects 1-based start and non-negative length.", span);
                int from = Math.Clamp(start - 1, 0, text.Length);
                return new StrValue(text.Substring(from, Math.Min(len, text.Length - from)));
            }
            case "strreplace":
                RequireArgs(args, 3, name, span);
                return new StrValue(S(args[0]).Replace(S(args[1]), S(args[2]), StringComparison.OrdinalIgnoreCase));
            case "abs":
                RequireArgs(args, 1, name, span);
                return args[0] switch
                {
                    IntValue i => new IntValue(Math.Abs(i.Value)),
                    Int64Value l => new Int64Value(Math.Abs(l.Value)),
                    _ => new RealValue(Math.Abs(AsDecimal(args[0], span)))
                };
            case "min":
            case "max":
                RequireArgs(args, 2, name, span);
            {
                int cmp = CompareValues(args[0], args[1]);
                return (name.Equals("min", StringComparison.OrdinalIgnoreCase) ? cmp <= 0 : cmp >= 0) ? args[0] : args[1];
            }
            case "conpeek":
                RequireArgs(args, 2, name, span);
            {
                if (args[0] is not ContainerValue c) throw new XppRuntimeException("XPP_TYPE", "conPeek expects a container.", span);
                int idx = AsInt(args[1], span);
                if (idx < 1 || idx > c.Items.Count) throw new XppRuntimeException("XPP_INDEX_RANGE", "conPeek index is out of range (1-based).", span);
                return c.Items[idx - 1];
            }
            case "conlen":
                RequireArgs(args, 1, name, span);
                if (args[0] is not ContainerValue cc) throw new XppRuntimeException("XPP_TYPE", "conLen expects a container.", span);
                return new IntValue(cc.Items.Count);
            case "conins":
                RequireArgs(args, 3, name, span);
            {
                if (args[0] is not ContainerValue c) throw new XppRuntimeException("XPP_TYPE", "conIns expects a container.", span);
                int idx = AsInt(args[1], span);
                if (idx < 1 || idx > c.Items.Count + 1) throw new XppRuntimeException("XPP_INDEX_RANGE", "conIns insertion position is out of range.", span);
                CheckCollectionSize(c.Items.Count + 1, span);
                c.Items.Insert(idx - 1, args[2]);
                return new ContainerValue(c.Items);
            }
            case "condel":
                RequireArgs(args, 2, name, span);
            {
                if (args[0] is not ContainerValue c) throw new XppRuntimeException("XPP_TYPE", "conDel expects a container.", span);
                int idx = AsInt(args[1], span);
                if (idx < 1 || idx > c.Items.Count) throw new XppRuntimeException("XPP_INDEX_RANGE", "conDel index is out of range.", span);
                c.Items.RemoveAt(idx - 1);
                return new ContainerValue(c.Items);
            }
            case "strfmt":
                RequireArgs(args, args.Count, name, span);
            {
                string fmt = S(args[0]);
                var sb = new StringBuilder();
                for (int i = 0; i < fmt.Length; i++)
                {
                    if (fmt[i] == '%' && i + 1 < fmt.Length && char.IsDigit(fmt[i + 1]))
                    {
                        int placeholder = fmt[i + 1] - '0';
                        if (placeholder >= 1 && placeholder < args.Count) sb.Append(S(args[placeholder]));
                        else throw new XppRuntimeException("XPP_FORMAT", $"strFmt placeholder %{placeholder} has no matching argument.", span);
                        i++;
                    }
                    else sb.Append(fmt[i]);
                }
                return new StrValue(sb.ToString());
            }
            case "changecompany":
                RequireArgs(args, 1, name, span);
                _database.ChangeCompany(S(args[0]));
                return new VoidValue();
            case "curcompany":
                RequireArgs(args, 0, name, span);
                return new StrValue(_database.Company);
            case "ttsbegin":
                RequireArgs(args, 0, name, span);
                _database.BeginTransaction();
                return new VoidValue();
            case "ttscommit":
                RequireArgs(args, 0, name, span);
                _database.Commit();
                return new VoidValue();
            case "ttsabort":
                RequireArgs(args, 0, name, span);
                _database.Abort();
                return new VoidValue();
            default:
                throw new XppRuntimeException("XPP_UNKNOWN_BUILTIN", $"Built-in function '{name}' is not supported by the educational interpreter.", span);
        }
    }

    private static RuntimeValue Binary(string op, RuntimeValue left, RuntimeValue right, SourceSpan span)
    {
        if (op is "==" or "!=" or "<" or "<=" or ">" or ">=")
        {
            int cmp = CompareValues(left, right);
            return new BoolValue(op switch
            {
                "==" => cmp == 0, "!=" => cmp != 0, "<" => cmp < 0,
                "<=" => cmp <= 0, ">" => cmp > 0, ">=" => cmp >= 0, _ => false
            });
        }
        if (op == "+" && (left.Type == XppType.Str || right.Type == XppType.Str))
        {
            var text = left.Display() + right.Display();
            if (text.Length > ExecutionBudget.MaxOutputChars * 2)
                throw new XppRuntimeException("XPP_SIZE_LIMIT", "String result exceeds the interpreter limit.", span);
            return new StrValue(text);
        }

        if (op == "mod")
        {
            if (left is IntValue li && right is IntValue ri)
            {
                if (ri.Value == 0) throw new XppRuntimeException("XPP_DIVISION_BY_ZERO", "Division by zero.", span);
                return new IntValue(li.Value % ri.Value);
            }
            if (left is Int64Value l64 && right is Int64Value r64)
            {
                if (r64.Value == 0) throw new XppRuntimeException("XPP_DIVISION_BY_ZERO", "Division by zero.", span);
                return new Int64Value(l64.Value % r64.Value);
            }
            throw new XppRuntimeException("XPP_TYPE", "mod requires integer operands.", span);
        }

        if (left is IntValue a && right is IntValue b)
        {
            checked
            {
                try
                {
                    return op switch
                    {
                        "+" => new IntValue(a.Value + b.Value),
                        "-" => new IntValue(a.Value - b.Value),
                        "*" => new IntValue(a.Value * b.Value),
                        "/" => b.Value == 0 ? throw new XppRuntimeException("XPP_DIVISION_BY_ZERO", "Division by zero.", span)
                            : new IntValue(a.Value / b.Value),
                        _ => throw new XppRuntimeException("XPP_UNSUPPORTED", $"Operator '{op}' is not supported.", span)
                    };
                }
                catch (OverflowException)
                {
                    throw new XppRuntimeException("XPP_OVERFLOW", "Integer arithmetic overflow.", span);
                }
            }
        }
        if (left is Int64Value or IntValue && right is Int64Value or IntValue)
        {
            long x = AsInt64(left, span), y = AsInt64(right, span);
            try
            {
                return op switch
                {
                    "+" => new Int64Value(x + y),
                    "-" => new Int64Value(x - y),
                    "*" => new Int64Value(x * y),
                    "/" => y == 0 ? throw new XppRuntimeException("XPP_DIVISION_BY_ZERO", "Division by zero.", span)
                        : new Int64Value(x / y),
                    _ => throw new XppRuntimeException("XPP_UNSUPPORTED", $"Operator '{op}' is not supported.", span)
                };
            }
            catch (OverflowException) { throw new XppRuntimeException("XPP_OVERFLOW", "Int64 arithmetic overflow.", span); }
        }

        if (left is BoolValue lb && right is BoolValue rb)
        {
            if (op == "==") return new BoolValue(lb.Value == rb.Value);
            if (op == "!=") return new BoolValue(lb.Value != rb.Value);
            throw new XppRuntimeException("XPP_TYPE", $"Operator '{op}' is not valid for boolean values.", span);
        }

        decimal l = AsDecimal(left, span), r = AsDecimal(right, span);
        return op switch
        {
            "+" => new RealValue(l + r),
            "-" => new RealValue(l - r),
            "*" => new RealValue(l * r),
            "/" => r == 0m ? throw new XppRuntimeException("XPP_DIVISION_BY_ZERO", "Division by zero.", span)
                : new RealValue(l / r),
            _ => throw new XppRuntimeException("XPP_UNSUPPORTED", $"Operator '{op}' is not supported for real values.", span)
        };
    }

    private static int CompareValues(RuntimeValue left, RuntimeValue right)
    {
        if (left is StrValue || right is StrValue)
            return string.Compare(left.Display(), right.Display(), StringComparison.OrdinalIgnoreCase);
        if (left is BoolValue || right is BoolValue)
            return left.IsTruthy.CompareTo(right.IsTruthy);
        return AsDecimal(left, SourceSpan.None).CompareTo(AsDecimal(right, SourceSpan.None));
    }

    private static int CompareKeys(RuntimeValue left, RuntimeValue right) => CompareValues(left, right);

    private static RuntimeValue Negate(RuntimeValue v, SourceSpan span) => v switch
    {
        IntValue i => new IntValue(-i.Value),
        Int64Value l => new Int64Value(-l.Value),
        _ => new RealValue(-AsDecimal(v, span))
    };

    private static int AsInt(RuntimeValue v, SourceSpan span) => v switch
    {
        IntValue i => i.Value,
        Int64Value l => l.Value > int.MaxValue || l.Value < int.MinValue
            ? throw new XppRuntimeException("XPP_OVERFLOW", "Value does not fit in int.", span) : (int)l.Value,
        RealValue r when r.Value == decimal.Truncate(r.Value) => (int)r.Value,
        _ => throw new XppRuntimeException("XPP_TYPE", $"Expected an integer value, got {XppTypes.Display(v.Type)}.", span)
    };

    private static long AsInt64(RuntimeValue v, SourceSpan span) => v switch
    {
        IntValue i => i.Value,
        Int64Value l => l.Value,
        _ => throw new XppRuntimeException("XPP_TYPE", $"Expected an integer value, got {XppTypes.Display(v.Type)}.", span)
    };

    private static decimal AsDecimal(RuntimeValue v, SourceSpan span) => v switch
    {
        IntValue i => i.Value,
        Int64Value l => l.Value,
        RealValue r => r.Value,
        _ => throw new XppRuntimeException("XPP_TYPE", $"Expected a numeric value, got {XppTypes.Display(v.Type)}.", span)
    };

    private (string DeclaredName, XppType Type, RuntimeValue Value) RequireVariable(string name, SourceSpan span)
        => _scope.TryGet(name, out var found) ? found
            : throw new XppRuntimeException("XPP_UNDECLARED_VARIABLE", $"Variable '{name}' is not declared.", span);

    private RuntimeValue DefaultValue(string typeName, SourceSpan span)
    {
        if (typeName.Equals("int", StringComparison.OrdinalIgnoreCase)) return new IntValue(0);
        if (typeName.Equals("int64", StringComparison.OrdinalIgnoreCase)) return new Int64Value(0);
        if (typeName.Equals("real", StringComparison.OrdinalIgnoreCase)) return new RealValue(0m);
        if (typeName.Equals("str", StringComparison.OrdinalIgnoreCase)) return new StrValue(string.Empty);
        if (typeName.Equals("boolean", StringComparison.OrdinalIgnoreCase)) return new BoolValue(false);
        if (typeName.Equals("container", StringComparison.OrdinalIgnoreCase)) return new ContainerValue(new List<RuntimeValue>());
        if (SandboxFixtures.TableFields.ContainsKey(typeName)) return new TableBufferValue(typeName, NewBuffer(typeName));
        if (_classes.ContainsKey(typeName)) return Instantiate(_classes[typeName], span);
        throw new XppRuntimeException("XPP_UNKNOWN_TYPE", $"Type '{typeName}' is not supported.", span);
    }

    private Dictionary<string, RuntimeValue> NewBuffer(string tableName)
    {
        var fields = new Dictionary<string, RuntimeValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in SandboxFixtures.TableFields[tableName])
            fields[field] = field == "DataAreaId" ? new StrValue(_database.Company)
                : field.Contains("Price") || field.Contains("CreditMax") ? new RealValue(0m)
                : field is "SalesQty" or "LineNum" ? new IntValue(0)
                : new StrValue(string.Empty);
        return fields;
    }

    private XppType ResolveDeclaredType(string typeName, RuntimeValue value)
    {
        if (XppTypes.TryParse(typeName, out var t)) return t;
        return value.Type;
    }

    private static void CheckAssignmentCompatibility(XppType declared, RuntimeValue value, SourceSpan span)
    {
        bool ok = declared switch
        {
            XppType.Int => value is IntValue,
            XppType.Int64 => value is IntValue or Int64Value,
            XppType.Real => value is IntValue or Int64Value or RealValue,
            XppType.Str => value is StrValue,
            XppType.Boolean => value is BoolValue,
            XppType.Container => value is ContainerValue,
            XppType.Object or XppType.TableBuffer or XppType.Collection => true,
            _ => false
        };
        if (!ok)
            throw new XppRuntimeException("XPP_TYPE", $"Cannot assign {XppTypes.Display(value.Type)} to {XppTypes.Display(declared)}.", span);
    }

    private static RuntimeValue Coerce(RuntimeValue value, XppType target) => (target, value) switch
    {
        (XppType.Int64, IntValue i) => new Int64Value(i.Value),
        (XppType.Real, IntValue i) => new RealValue(i.Value),
        (XppType.Real, Int64Value l) => new RealValue(l.Value),
        _ => value
    };

    private static RuntimeValue CoerceField(RuntimeValue value, RuntimeValue existing) => (existing, value) switch
    {
        (RealValue, IntValue i) => new RealValue(i.Value),
        (IntValue, RealValue r) when r.Value == decimal.Truncate(r.Value) => new IntValue((int)r.Value),
        _ => value
    };

    private static void CheckCollectionSize(int count, SourceSpan span)
    {
        if (count > ExecutionBudget.MaxCollectionSize)
            throw new XppRuntimeException("XPP_SIZE_LIMIT", "Collection exceeds the 10,000 item limit.", span);
    }
}

internal sealed class XppRuntimeException : Exception
{
    public string Code { get; }
    public SourceSpan Span { get; }
    public XppRuntimeException(string code, string message, SourceSpan span) : base(message)
    {
        Code = code;
        Span = span;
    }
}
internal sealed class BreakSignal : Exception;
internal sealed class ContinueSignal : Exception;
internal sealed class ReturnSignal : Exception
{
    public RuntimeValue Value { get; }
    public ReturnSignal(RuntimeValue value) { Value = value; }
}

