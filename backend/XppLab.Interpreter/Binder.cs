namespace XppLab.Interpreter;

/// <summary>
/// Static semantic checks: known types, declaration-before-use, method signatures,
/// assignment compatibility and explicit diagnostics for unsupported constructs.
/// </summary>
public sealed class Binder
{
    private static readonly HashSet<string> Builtins = new(StringComparer.OrdinalIgnoreCase)
    {
        "info", "int2Str", "int642Str", "str2Int", "str2Int64", "real2Str", "strLen", "subStr",
        "strReplace", "abs", "min", "max", "conPeek", "conLen", "conIns", "conDel", "any2Str",
        "num2Str", "changeCompany", "curCompany", "ttsBegin", "ttsCommit", "ttsAbort", "super"
    };

    private static readonly HashSet<string> BuiltinsWithSideEffects = new(StringComparer.OrdinalIgnoreCase)
    {
        "info", "changeCompany", "ttsBegin", "ttsCommit", "ttsAbort"
    };

    private readonly DiagnosticBag _diagnostics;
    private readonly Dictionary<string, ClassDeclaration> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MethodDeclaration> _methods = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _bufferTables = new(StringComparer.OrdinalIgnoreCase);

    public Binder(DiagnosticBag diagnostics) { _diagnostics = diagnostics; }

    public void Bind(ProgramNode program)
    {
        foreach (var stmt in program.Statements)
        {
            if (stmt is ClassDeclaration cls)
            {
                if (!_classes.TryAdd(cls.Name, cls))
                    _diagnostics.Error("XPP_DUPLICATE_TYPE", $"Class '{cls.Name}' is declared more than once.", cls.Span, "semantic");
            }
            else if (stmt is MethodDeclaration method)
            {
                if (!_methods.TryAdd(method.Name, method))
                    _diagnostics.Error("XPP_DUPLICATE_METHOD", $"Method '{method.Name}' is declared more than once.", method.Span, "semantic");
            }
        }
        var scope = new Scope("global");
        foreach (var stmt in program.Statements) BindStatement(stmt, scope, null);
    }

    private void BindStatement(Statement stmt, Scope scope, ClassDeclaration? enclosingClass)
    {
        switch (stmt)
        {
            case VarDeclStatement v:
                ResolveType(v.TypeName, v.Span);
                if (v.Initializer is not null) BindExpression(v.Initializer, scope);
                if (SandboxFixtures.TableFields.ContainsKey(v.TypeName)) _bufferTables[v.Name] = v.TypeName;
                scope.Define(v.Name, XppTypes.TryParse(v.TypeName, out var t) ? t : XppType.Object, new VoidValue());
                break;
            case AssignStatement a:
                BindExpression(a.Value, scope);
                if (!scope.TryGet(a.Name, out _))
                    _diagnostics.Error("XPP_UNDECLARED_VARIABLE", $"Variable '{a.Name}' is used before it is declared.", a.Span, "semantic");
                break;
            case MemberAssignStatement m:
                BindExpression(m.Target, scope);
                BindExpression(m.Value, scope);
                break;
            case IndexAssignStatement idx:
                BindExpression(idx.Target, scope);
                BindExpression(idx.Index, scope);
                BindExpression(idx.Value, scope);
                break;
            case ExpressionStatement e:
                BindExpression(e.Expression, scope);
                break;
            case BlockStatement b:
            {
                var inner = new Scope("block", scope);
                foreach (var s in b.Statements) BindStatement(s, inner, enclosingClass);
                break;
            }
            case IfStatement i:
                BindExpression(i.Condition, scope);
                BindStatement(i.Then, scope, enclosingClass);
                if (i.Else is not null) BindStatement(i.Else, scope, enclosingClass);
                break;
            case WhileStatement w:
                BindExpression(w.Condition, scope);
                BindStatement(w.Body, scope, enclosingClass);
                break;
            case ForStatement f:
            {
                var inner = new Scope("for", scope);
                if (f.Initializer is not null) BindStatement(f.Initializer, inner, enclosingClass);
                if (f.Condition is not null) BindExpression(f.Condition, inner);
                if (f.Step is not null) BindStatement(f.Step, inner, enclosingClass);
                BindStatement(f.Body, inner, enclosingClass);
                break;
            }
            case ReturnStatement r:
                if (r.Value is not null) BindExpression(r.Value, scope);
                break;
            case ClassDeclaration cls:
            {
                var classScope = new Scope("class", scope);
                foreach (var member in cls.Members)
                {
                    if (member is FieldMember field)
                    {
                        ResolveType(field.TypeName, field.Span);
                        if (field.Initializer is not null) BindExpression(field.Initializer, classScope);
                        classScope.Define(field.Name, XppTypes.TryParse(field.TypeName, out var ft) ? ft : XppType.Object, new VoidValue());
                    }
                    else if (member is MethodMember mm)
                    {
                        var method = mm.Method;
                        ResolveType(method.ReturnType, method.Span);
                        var mScope = new Scope("method", classScope);
                        foreach (var inherited in CollectInheritedFields(cls))
                            mScope.Define(inherited, XppType.Object, new VoidValue());
                        mScope.Define("this", XppType.Object, new VoidValue());
                        foreach (var p in method.Parameters)
                        {
                            ResolveType(p.TypeName, p.Span);
                            mScope.Define(p.Name, XppTypes.TryParse(p.TypeName, out var pt) ? pt : XppType.Object, new VoidValue());
                        }
                        BindStatement(method.Body, mScope, cls);
                    }
                }
                break;
            }
            case MethodDeclaration method:
            {
                ResolveType(method.ReturnType, method.Span);
                var mScope = new Scope("method", scope);
                foreach (var p in method.Parameters)
                {
                    ResolveType(p.TypeName, p.Span);
                    mScope.Define(p.Name, XppTypes.TryParse(p.TypeName, out var pt) ? pt : XppType.Object, new VoidValue());
                }
                BindStatement(method.Body, mScope, enclosingClass);
                break;
            }
            case SelectStatement sel:
            {
                if (sel.FirstOnly && sel.Body is not null)
                    _diagnostics.Error("XPP_SELECT_COMBINATION", "firstOnly cannot be combined with a while select body.", sel.Span, "semantic");
                if (!_bufferTables.ContainsKey(sel.TableName) && !SandboxFixtures.TableFields.ContainsKey(sel.TableName))
                    ResolveType(sel.TableName, sel.Span);
                else scope.Define(sel.Alias, XppType.TableBuffer, new VoidValue());
                var selectScope = new Scope("select", scope);
                // The buffer variable keeps its own scope; joins introduce new buffers.
                if (sel.Where is not null) BindExpression(sel.Where, scope);
                foreach (var join in sel.Joins)
                {
                    if (!_bufferTables.ContainsKey(join.TableName) && !SandboxFixtures.TableFields.ContainsKey(join.TableName))
                        ResolveType(join.TableName, join.Span);
                    if (join.Condition is not null) BindExpression(join.Condition, scope);
                    if (!scope.TryGet(join.Alias, out _) && !SandboxFixtures.TableFields.ContainsKey(join.TableName))
                        _diagnostics.Error("XPP_UNDECLARED_BUFFER", $"Joined buffer '{join.Alias}' is not declared.", join.Span, "semantic");
                }
                foreach (var (field, _) in sel.OrderBy)
                {
                    if (!SandboxFixtures.TableFields.Values.Any(fs => fs.Contains(field, StringComparer.OrdinalIgnoreCase)))
                        _diagnostics.Error("XPP_UNKNOWN_FIELD", $"Unknown field '{field}' in order by clause.", sel.Span, "semantic");
                }
                if (sel.Body is not null) BindStatement(sel.Body, selectScope, enclosingClass);
                break;
            }
            case BreakStatement:
            case ContinueStatement:
                break;
            default:
                _diagnostics.Error("XPP_UNSUPPORTED", $"Statement kind '{stmt.GetType().Name}' is not supported.", stmt.Span, "semantic");
                break;
        }
    }

    private void BindExpression(Expression expr, Scope scope)
    {
        switch (expr)
        {
            case LiteralExpression:
                break;
            case IdentifierExpression id:
                if (id.Name.Contains("::"))
                {
                    if (!id.Name.StartsWith("Types::", StringComparison.OrdinalIgnoreCase))
                        _diagnostics.Error("XPP_UNSUPPORTED", $"Enum '{id.Name}' is not supported.", id.Span, "semantic");
                    break;
                }
                if (Builtins.Contains(id.Name)) break;
                if (!scope.TryGet(id.Name, out _))
                    _diagnostics.Error("XPP_UNDECLARED_VARIABLE", $"Identifier '{id.Name}' is not declared.", id.Span, "semantic");
                break;
            case UnaryExpression u:
                if (u.Operator is not ("-" or "+" or "!" or "pre++" or "pre--" or "post++" or "post--"))
                    _diagnostics.Error("XPP_UNSUPPORTED", $"Unary operator '{u.Operator}' is not supported.", u.Span, "semantic");
                BindExpression(u.Operand, scope);
                break;
            case BinaryExpression b:
                BindExpression(b.Left, scope);
                BindExpression(b.Right, scope);
                break;
            case MemberAccessExpression m:
                BindExpression(m.Target, scope);
                break;
            case IndexAccessExpression i:
                BindExpression(i.Target, scope);
                BindExpression(i.Index, scope);
                break;
            case CallExpression c:
                if (c.Target is not null) BindExpression(c.Target, scope);
                foreach (var arg in c.Arguments) BindExpression(arg, scope);
                if (c.Target is null && !Builtins.Contains(c.Name) && !_methods.ContainsKey(c.Name))
                    _diagnostics.Warning("XPP_UNKNOWN_FUNCTION", $"Function '{c.Name}' is not a recognized built-in or declared method. Runtime call will fail.", c.Span, "semantic");
                break;
            case NewExpression n:
                ResolveType(n.TypeName, n.Span);
                foreach (var arg in n.Arguments) BindExpression(arg, scope);
                break;
            case ContainerExpression ctr:
                foreach (var item in ctr.Items) BindExpression(item, scope);
                break;
            default:
                _diagnostics.Error("XPP_UNSUPPORTED", $"Expression kind '{expr.GetType().Name}' is not supported.", expr.Span, "semantic");
                break;
        }
    }

    private IEnumerable<string> CollectInheritedFields(ClassDeclaration cls, int depth = 0)
    {
        if (depth > 32 || cls.BaseClass is null || !_classes.TryGetValue(cls.BaseClass, out var baseCls))
            return Array.Empty<string>();
        return baseCls.Members.OfType<FieldMember>().Select(f => f.Name)
            .Concat(CollectInheritedFields(baseCls, depth + 1));
    }

    private void ResolveType(string typeName, SourceSpan span)
    {
        if (XppTypes.TryParse(typeName, out _)) return;
        if (SandboxFixtures.TableFields.ContainsKey(typeName)) return;
        if (typeName.Equals("List", StringComparison.OrdinalIgnoreCase) ||
            typeName.Equals("Map", StringComparison.OrdinalIgnoreCase) ||
            typeName.Equals("Set", StringComparison.OrdinalIgnoreCase)) return;
        if (_classes.ContainsKey(typeName)) return;
        _diagnostics.Error("XPP_UNKNOWN_TYPE", $"Type '{typeName}' is not supported by the educational interpreter.", span, "semantic");
    }

    public static bool IsBuiltin(string name) => Builtins.Contains(name);
    public static bool IsBuiltinWithSideEffects(string name) => BuiltinsWithSideEffects.Contains(name);
}
