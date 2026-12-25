using System.Diagnostics;

namespace XppLab.Interpreter;

public sealed record RunOptions(
    string Company = SandboxFixtures.DefaultCompany,
    TimeSpan? WallClock = null,
    CancellationToken CancellationToken = default,
    bool CollectTrace = true);

/// <summary>
/// Public entry point for executing untrusted educational X++ source within strict budgets.
/// </summary>
public static class XppRunner
{
    public static RunResult Run(string code, RunOptions? options = null)
    {
        options ??= new RunOptions();
        var sw = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(code))
            return RunResult.Failure(new[] { new Diagnostic(DiagnosticSeverity.Error, "XPP_EMPTY", "Write some X++ code before running.", SourceSpan.None, "syntax") });

        if (code.Length > ExecutionBudget.MaxCodeLength)
            return RunResult.Failure(new[] { new Diagnostic(DiagnosticSeverity.Error, "XPP_CODE_LIMIT", $"Code exceeds the {ExecutionBudget.MaxCodeLength / 1024} KiB limit.", SourceSpan.None, "syntax") }, (int)sw.ElapsedMilliseconds);

        var diagnostics = new DiagnosticBag();
        var budget = new ExecutionBudget(options.WallClock, options.CancellationToken);
        var trace = new TraceCollector(budget, options.CollectTrace);
        var db = new SandboxDatabase(options.Company);

        var tokens = new Lexer(code, diagnostics).Tokenize();
        if (diagnostics.HasErrors) return RunResult.Failure(diagnostics.Items, (int)sw.ElapsedMilliseconds);

        var program = new Parser(tokens, diagnostics).ParseProgram();
        if (diagnostics.HasErrors) return RunResult.Failure(diagnostics.Items, (int)sw.ElapsedMilliseconds);

        new Binder(diagnostics).Bind(program);
        if (diagnostics.HasErrors) return RunResult.Failure(diagnostics.Items, (int)sw.ElapsedMilliseconds);

        var evaluator = new Evaluator(program, code, diagnostics, budget, trace, db);
        var returnValue = evaluator.Execute();

        return new RunResult(
            !diagnostics.HasErrors,
            evaluator.Output,
            diagnostics.Items,
            options.CollectTrace ? trace.Frames : Array.Empty<TraceFrame>(),
            evaluator.GlobalScope.Snapshot(),
            returnValue,
            budget.Steps,
            (int)sw.ElapsedMilliseconds);
    }
}
