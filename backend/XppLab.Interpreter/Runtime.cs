using System.Globalization;

namespace XppLab.Interpreter;

public abstract record RuntimeValue
{
    public abstract XppType Type { get; }
    public abstract string Display();
    public virtual bool IsTruthy => this switch
    {
        BoolValue b => b.Value,
        IntValue i => i.Value != 0,
        Int64Value i => i.Value != 0,
        RealValue r => r.Value != 0m,
        StrValue s => s.Value.Length > 0,
        _ => true
    };
    public override string ToString() => Display();
}

public sealed record IntValue(int Value) : RuntimeValue
{
    public override XppType Type => XppType.Int;
    public override string Display() => Value.ToString(CultureInfo.InvariantCulture);
}
public sealed record Int64Value(long Value) : RuntimeValue
{
    public override XppType Type => XppType.Int64;
    public override string Display() => Value.ToString(CultureInfo.InvariantCulture) + "L";
}
public sealed record RealValue(decimal Value) : RuntimeValue
{
    public override XppType Type => XppType.Real;
    public override string Display() => Value.ToString(CultureInfo.InvariantCulture);
}
public sealed record StrValue(string Value) : RuntimeValue
{
    public override XppType Type => XppType.Str;
    public override string Display() => Value;
}
public sealed record BoolValue(bool Value) : RuntimeValue
{
    public override XppType Type => XppType.Boolean;
    public override string Display() => Value ? "true" : "false";
}
public sealed record VoidValue : RuntimeValue
{
    public override XppType Type => XppType.Void;
    public override string Display() => "void";
}
public sealed record ContainerValue(List<RuntimeValue> Items) : RuntimeValue
{
    public override XppType Type => XppType.Container;
    public override string Display() => "[" + string.Join(", ", Items.Select(i => i.Display())) + "]";
}
public sealed record CollectionValue(string CollectionKind, string ElementTypeDescription, List<RuntimeValue> Items, Dictionary<string, RuntimeValue>? MapItems = null) : RuntimeValue
{
    public override XppType Type => XppType.Collection;
    public override string Display() => CollectionKind switch
    {
        "List" => $"List({ElementTypeDescription}) [{string.Join(", ", Items.Select(i => i.Display()))}]",
        "Map" => $"Map({ElementTypeDescription}) {{{string.Join(", ", (MapItems ?? new()).Select(kv => kv.Key + ": " + kv.Value.Display()))}}}",
        "Set" => $"Set({ElementTypeDescription}) [{string.Join(", ", Items.Select(i => i.Display()))}]",
        _ => CollectionKind
    };
}
public sealed record ObjectValue(string ClassName, Dictionary<string, RuntimeValue> Fields) : RuntimeValue
{
    public override XppType Type => XppType.Object;
    public override string Display() => $"{ClassName} {{ {string.Join(", ", Fields.Select(kv => kv.Key + ": " + kv.Value.Display()))} }}";
}
public sealed record TableBufferValue(string TableName, Dictionary<string, RuntimeValue> Fields) : RuntimeValue
{
    public override XppType Type => XppType.TableBuffer;
    public override string Display() => $"{TableName} {{ {string.Join(", ", Fields.Select(kv => kv.Key + ": " + kv.Value.Display()))} }}";
}

public class Scope
{
    private readonly Dictionary<string, (string DeclaredName, XppType Type, RuntimeValue Value)> _variables = new(StringComparer.OrdinalIgnoreCase);
    public Scope? Parent { get; }
    public string Kind { get; }

    public Scope(string kind = "block", Scope? parent = null) { Kind = kind; Parent = parent; }

    public void Define(string name, XppType type, RuntimeValue value)
    {
        _variables[name] = (name, type, value);
    }

    public virtual bool TryGet(string name, out (string DeclaredName, XppType Type, RuntimeValue Value) found)
    {
        if (_variables.TryGetValue(name, out found!)) return true;
        return Parent is not null && Parent.TryGet(name, out found);
    }

    public virtual bool TryAssign(string name, RuntimeValue value)
    {
        if (_variables.TryGetValue(name, out var existing))
        {
            _variables[name] = (existing.DeclaredName, existing.Type, value);
            return true;
        }
        return Parent is not null && Parent.TryAssign(name, value);
    }

    public virtual Dictionary<string, string> Snapshot()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Parent is not null)
            foreach (var kv in Parent.Snapshot()) result[kv.Key] = kv.Value;
        foreach (var kv in _variables) result[kv.Value.DeclaredName] = $"{XppTypes.Display(kv.Value.Type)} = {kv.Value.Value.Display()}";
        return result;
    }

    public virtual Dictionary<string, RuntimeValue> OwnValues()
        => _variables.ToDictionary(kv => kv.Value.DeclaredName, kv => kv.Value.Value, StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, RuntimeValue> Values()
    {
        var result = new Dictionary<string, RuntimeValue>(StringComparer.OrdinalIgnoreCase);
        if (Parent is not null)
            foreach (var kv in Parent.Values()) result[kv.Key] = kv.Value;
        foreach (var kv in _variables) result[kv.Value.DeclaredName] = kv.Value.Value;
        return result;
    }
}

/// <summary>Scope that reads and writes an object's fields directly so nested constructors stay consistent.</summary>
public sealed class ObjectScope : Scope
{
    public ObjectValue Instance { get; }

    public ObjectScope(ObjectValue instance, Scope? parent) : base("object", parent)
    {
        Instance = instance;
        Define("this", XppType.Object, instance);
    }

    public override bool TryGet(string name, out (string DeclaredName, XppType Type, RuntimeValue Value) found)
    {
        if (Instance.Fields.TryGetValue(name, out var value))
        {
            found = (name, value.Type, value);
            return true;
        }
        return base.TryGet(name, out found);
    }

    public override bool TryAssign(string name, RuntimeValue value)
    {
        if (Instance.Fields.ContainsKey(name))
        {
            Instance.Fields[name] = value;
            return true;
        }
        return base.TryAssign(name, value);
    }

    public override Dictionary<string, string> Snapshot()
    {
        var result = Parent is not null ? Parent.Snapshot() : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in Instance.Fields) result[k] = $"{XppTypes.Display(v.Type)} = {v.Display()}";
        return result;
    }

    public override Dictionary<string, RuntimeValue> OwnValues()
        => new(Instance.Fields, StringComparer.OrdinalIgnoreCase);
}

public sealed class ExecutionBudget
{
    public const int MaxCodeLength = 16 * 1024;
    public const int MaxOutputChars = 64 * 1024;
    public const int MaxTraceFrames = 1000;
    public const int MaxSteps = 100_000;
    public const int MaxCallDepth = 64;
    public const int MaxCollectionSize = 10_000;
    public static readonly TimeSpan DefaultWallClock = TimeSpan.FromSeconds(2);

    public int Steps { get; private set; }
    public int CallDepth { get; private set; }
    public int OutputChars { get; private set; }
    public int TraceFrames { get; private set; }
    public TimeSpan WallClock { get; }
    public CancellationToken CancellationToken { get; }
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    public int ElapsedMs => (int)_clock.ElapsedMilliseconds;

    public ExecutionBudget(TimeSpan? wallClock = null, CancellationToken cancellationToken = default)
    {
        WallClock = wallClock ?? DefaultWallClock;
        CancellationToken = cancellationToken;
    }

    public bool Step()
    {
        Steps++;
        CancellationToken.ThrowIfCancellationRequested();
        if (Steps > MaxSteps) return false;
        if (_clock.Elapsed > WallClock) return false;
        return true;
    }

    public bool EnterCall()
    {
        CallDepth++;
        return CallDepth <= MaxCallDepth;
    }

    public void ExitCall() => CallDepth--;

    public bool AddOutput(int length)
    {
        OutputChars += length;
        return OutputChars <= MaxOutputChars;
    }

    public bool AddTrace()
    {
        TraceFrames++;
        return TraceFrames <= MaxTraceFrames;
    }
}

public sealed record TraceFrame(
    int Step,
    int Line,
    int Column,
    string Kind,
    string Statement,
    Dictionary<string, string> Variables,
    string[] OutputDelta);

public sealed class TraceCollector
{
    private readonly List<TraceFrame> _frames = new();
    private readonly ExecutionBudget _budget;
    private int _outputCursor;
    private readonly bool _enabled;

    public TraceCollector(ExecutionBudget budget, bool enabled = true) { _budget = budget; _enabled = enabled; }
    public IReadOnlyList<TraceFrame> Frames => _frames;

    public void Record(SourceSpan span, string kind, string statement, Scope scope, List<string> output)
    {
        if (!_enabled || !_budget.AddTrace()) return;
        var delta = output.Count > _outputCursor ? output.Skip(_outputCursor).ToArray() : Array.Empty<string>();
        _outputCursor = output.Count;
        _frames.Add(new TraceFrame(_frames.Count + 1, span.Line, span.Column, kind, statement, scope.Snapshot(), delta));
    }
}

public sealed record RunResult(
    bool Success,
    IReadOnlyList<string> Output,
    IReadOnlyList<Diagnostic> Diagnostics,
    IReadOnlyList<TraceFrame> Trace,
    IReadOnlyDictionary<string, string> FinalVariables,
    RuntimeValue? ReturnValue,
    int Steps,
    int DurationMs)
{
    public static RunResult Failure(IReadOnlyList<Diagnostic> diagnostics, int durationMs = 0) =>
        new(false, Array.Empty<string>(), diagnostics, Array.Empty<TraceFrame>(),
            new Dictionary<string, string>(), null, 0, durationMs);
}
