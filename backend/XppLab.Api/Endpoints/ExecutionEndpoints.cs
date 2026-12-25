using XppLab.Interpreter;

namespace XppLab.Api.Endpoints;

public record RunRequest(string Code, string Mode);
public record ExecutionResponse(string Status, List<string> Output, List<object> Diagnostics,
    List<object>? Trace, int Steps, int DurationMs);

public static class ExecutionEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/execution/run", (RunRequest req, HttpContext ctx) =>
        {
            var code = req.Code ?? string.Empty;
            if (code.Length > ExecutionBudget.MaxCodeLength)
                return Results.BadRequest(new Dictionary<string, string> { ["error"] = "Code exceeds the 16 KiB execution limit." });
            if (string.IsNullOrWhiteSpace(code))
                return Results.BadRequest(new Dictionary<string, string> { ["error"] = "Code is required." });

            var mode = string.IsNullOrEmpty(req.Mode) ? "output" : req.Mode;
            var collectTrace = mode.Equals("trace", StringComparison.OrdinalIgnoreCase);
            var run = XppRunner.Run(code, new RunOptions(CancellationToken: ctx.RequestAborted, CollectTrace: collectTrace));

            var diagnostics = run.Diagnostics.Select(d => new
            {
                Severity = d.Severity.ToString(),
                d.Code,
                d.Message,
                Line = d.Span.Line,
                Column = d.Span.Column
            }).ToList();

            var trace = run.Trace.Select(t => new
            {
                t.Step,
                Line = t.Line,
                Column = t.Column,
                t.Kind,
                t.Statement,
                Variables = t.Variables,
                OutputDelta = t.OutputDelta
            }).ToList();

            var response = new ExecutionResponse(
                run.Success ? "success" : "error",
                run.Output.ToList(),
                diagnostics.Cast<object>().ToList(),
                collectTrace ? trace.Cast<object>().ToList() : null,
                run.Steps,
                run.DurationMs);
            return Results.Ok(response);
        }).RequireRateLimiting("execution");
    }
}
