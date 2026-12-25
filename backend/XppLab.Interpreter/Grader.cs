using System.Text.Json;
using System.Text.Json.Nodes;

namespace XppLab.Interpreter;

public sealed record TestCaseSpec(string Visibility, string InputJson, string AssertionJson, int Order);

public sealed record AssertionResult(bool Passed, string Message, string? Expected = null, string? Actual = null);

public sealed record GradeResult(
    bool Passed,
    IReadOnlyList<AssertionResult> PublicResults,
    int PublicPassed,
    int PublicTotal,
    int HiddenPassed,
    int HiddenTotal,
    IReadOnlyList<string> Output,
    IReadOnlyList<Diagnostic> Diagnostics,
    IReadOnlyList<TraceFrame> Trace,
    IReadOnlyDictionary<string, string> FinalVariables,
    int Steps,
    int DurationMs);

/// <summary>
/// Deterministic grading against public and hidden test cases. Hidden cases never leak to clients.
/// </summary>
public static class Grader
{
    public static GradeResult GradeCode(string code, IReadOnlyList<TestCaseSpec> cases, RunOptions? options = null)
    {
        var publicResults = new List<AssertionResult>();
        int publicPassed = 0, publicTotal = 0, hiddenPassed = 0, hiddenTotal = 0;
        List<string> lastOutput = new();
        List<Diagnostic> lastDiagnostics = new();
        List<TraceFrame> lastTrace = new();
        Dictionary<string, string> lastVars = new();
        int lastSteps = 0, lastDuration = 0;

        foreach (var testCase in cases.OrderBy(c => c.Order))
        {
            var input = JsonNode.Parse(string.IsNullOrWhiteSpace(testCase.InputJson) ? "{}" : testCase.InputJson) as JsonObject ?? new JsonObject();
            string prelude = input.TryGetPropertyValue("setupCode", out var s) ? s?.GetValue<string>() ?? "" : "";
            string assertCode = input.TryGetPropertyValue("assertCode", out var ac) ? ac?.GetValue<string>() ?? "" : "";
            string company = input.TryGetPropertyValue("company", out var c) ? c?.GetValue<string>() ?? SandboxFixtures.DefaultCompany : SandboxFixtures.DefaultCompany;
            string effectiveCode = string.Join("\n", new[] { prelude, code, assertCode }.Where(x => !string.IsNullOrEmpty(x)));

            var runOptions = options is null
                ? new RunOptions(company, CollectTrace: false)
                : new RunOptions(company, options.WallClock, options.CancellationToken, CollectTrace: false);
            var run = XppRunner.Run(effectiveCode, runOptions);
            var assertions = JsonNode.Parse(string.IsNullOrWhiteSpace(testCase.AssertionJson) ? "{}" : testCase.AssertionJson) as JsonObject ?? new JsonObject();
            var results = EvaluateAssertions(assertions, run, code);
            bool passed = run.Success && results.All(r => r.Passed);

            bool isPublic = testCase.Visibility.Equals("public", StringComparison.OrdinalIgnoreCase);
            if (isPublic) { publicTotal++; if (passed) publicPassed++; publicResults.AddRange(results); }
            else { hiddenTotal++; if (passed) hiddenPassed++; }

            if (!isPublic) continue;
            lastOutput = run.Output.ToList();
            lastDiagnostics = run.Diagnostics.ToList();
            lastTrace = run.Trace.ToList();
            lastVars = run.FinalVariables.ToDictionary(kv => kv.Key, kv => kv.Value);
            lastSteps = run.Steps;
            lastDuration = run.DurationMs;
        }

        bool overall = cases.Count > 0 && (publicTotal > 0 ? publicPassed == publicTotal && hiddenPassed == hiddenTotal
            : hiddenPassed == hiddenTotal);

        return new GradeResult(overall, publicResults, publicPassed, publicTotal, hiddenPassed, hiddenTotal,
            lastOutput, lastDiagnostics, lastTrace, lastVars, lastSteps, lastDuration);
    }

    public static AssertionResult GradeAnswer(string exerciseType, string? answer, string assertionJson)
    {
        var assertions = JsonNode.Parse(string.IsNullOrWhiteSpace(assertionJson) ? "{}" : assertionJson) as JsonObject ?? new JsonObject();
        string submitted = (answer ?? string.Empty).Trim();

        if (assertions.TryGetPropertyValue("answer", out var expectedNode) && expectedNode is not null)
        {
            string expected = expectedNode.GetValue<string>().Trim();
            bool ok = exerciseType.Equals("predict", StringComparison.OrdinalIgnoreCase)
                ? string.Equals(submitted, expected, StringComparison.OrdinalIgnoreCase)
                : string.Equals(submitted, expected, StringComparison.Ordinal);
            return new AssertionResult(ok, ok ? "Correct." : "Not quite. Review the expected result.",
                ok ? expected : null, submitted);
        }
        if (assertions.TryGetPropertyValue("answerSet", out var setNode) && setNode is JsonArray arr)
        {
            bool ok = arr.Any(x => x is not null && string.Equals(x.GetValue<string>().Trim(), submitted, StringComparison.OrdinalIgnoreCase));
            return new AssertionResult(ok, ok ? "Correct." : "Not quite. Check the semantics.", null, submitted);
        }
        if (assertions.TryGetPropertyValue("orderedSequence", out var seqNode) && seqNode is JsonArray sequence)
        {
            var expectedItems = sequence.Select(x => x?.GetValue<string>() ?? "").ToArray();
            var actualItems = submitted.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            bool ok = expectedItems.SequenceEqual(actualItems, StringComparer.OrdinalIgnoreCase);
            return new AssertionResult(ok, ok ? "Correct order." : "The steps are not in the right order.",
                ok ? string.Join(" | ", expectedItems) : null, string.Join(" | ", actualItems));
        }
        return new AssertionResult(false, "This exercise cannot be graded with the submitted answer.");
    }

    private static List<AssertionResult> EvaluateAssertions(JsonObject a, RunResult run, string originalCode)
    {
        var results = new List<AssertionResult>();

        if (a.TryGetPropertyValue("diagnosticsNone", out var dn) && dn?.GetValue<bool>() == true)
            results.Add(!run.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)
                ? new AssertionResult(true, "Program runs without diagnostics.")
                : new AssertionResult(false, "Program has diagnostics: " + string.Join("; ", run.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message))));

        if (a.TryGetPropertyValue("expectedErrorCodes", out var ec) && ec is JsonArray codes)
        {
            var expected = codes.Select(x => x?.GetValue<string>() ?? "").ToArray();
            var actual = run.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code).ToArray();
            bool ok = expected.All(e => actual.Contains(e, StringComparer.OrdinalIgnoreCase));
            results.Add(new AssertionResult(ok, ok ? "Expected diagnostic produced." : "Expected diagnostic was not produced.",
                string.Join(", ", expected), string.Join(", ", actual)));
        }

        if (a.TryGetPropertyValue("output", out var outNode) && outNode is JsonArray expectedLines)
        {
            var expected = expectedLines.Select(x => x?.GetValue<string>() ?? "").ToArray();
            var actual = run.Output.ToArray();
            bool ok = expected.SequenceEqual(actual, StringComparer.Ordinal);
            results.Add(new AssertionResult(ok, ok ? "Output matches exactly." : "Output does not match the expected lines.",
                string.Join("\n", expected), string.Join("\n", actual)));
        }

        if (a.TryGetPropertyValue("outputContains", out var containsNode) && containsNode is JsonArray snippets)
        {
            var joined = string.Join("\n", run.Output);
            foreach (var s in snippets)
            {
                string needle = s?.GetValue<string>() ?? "";
                results.Add(joined.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    ? new AssertionResult(true, $"Output contains '{needle}'.")
                    : new AssertionResult(false, $"Output is missing '{needle}'.", needle, joined));
            }
        }

        if (a.TryGetPropertyValue("finalVariables", out var varsNode) && varsNode is JsonObject expectedVars)
        {
            foreach (var kv in expectedVars)
            {
                string expected = kv.Value?.GetValue<string>() ?? "";
                bool has = run.FinalVariables.TryGetValue(kv.Key, out var actual);
                // Accept either "int = 10" display or plain "10" value.
                bool ok = has && (actual!.Equals(expected, StringComparison.OrdinalIgnoreCase) ||
                                  actual.EndsWith("= " + expected, StringComparison.OrdinalIgnoreCase));
                results.Add(new AssertionResult(ok, ok ? $"'{kv.Key}' is correct." : $"Variable '{kv.Key}' has an unexpected value.",
                    expected, has ? actual : "<not declared>"));
            }
        }

        if (a.TryGetPropertyValue("returnValue", out var retNode))
        {
            string expected = retNode?.GetValue<string>() ?? "";
            string actual = run.ReturnValue?.Display() ?? "<none>";
            bool ok = actual.Equals(expected, StringComparison.OrdinalIgnoreCase);
            results.Add(new AssertionResult(ok, ok ? "Return value matches." : "Return value does not match.", expected, actual));
        }

        if (a.TryGetPropertyValue("maxSteps", out var maxSteps) && maxSteps is JsonValue)
        {
            int limit = maxSteps.GetValue<int>();
            results.Add(run.Steps <= limit
                ? new AssertionResult(true, $"Executed in {run.Steps} steps (limit {limit}).")
                : new AssertionResult(false, $"Used {run.Steps} steps, exceeding the recommended limit of {limit}.", limit.ToString(), run.Steps.ToString()));
        }

        if (a.TryGetPropertyValue("ast", out var astNode) && astNode is JsonObject ast)
            results.AddRange(CheckAst(ast, originalCode));

        if (results.Count == 0)
            results.Add(new AssertionResult(false, "No deterministic assertions were configured for this test case."));

        return results;
    }

    private static List<AssertionResult> CheckAst(JsonObject ast, string code)
    {
        var results = new List<AssertionResult>();
        var diagnostics = new DiagnosticBag();
        var tokens = new Lexer(code, diagnostics).Tokenize();
        var program = new Parser(tokens, diagnostics).ParseProgram();
        if (diagnostics.HasErrors)
        {
            results.Add(new AssertionResult(false, "Code must parse cleanly for structural checks."));
            return results;
        }

        if (ast.TryGetPropertyValue("declaresVariable", out var dv) && dv is JsonObject want)
        {
            string name = want.TryGetPropertyValue("name", out var n) ? n!.GetValue<string>() : "";
            string? type = want.TryGetPropertyValue("type", out var t) ? t?.GetValue<string>() : null;
            JsonNode? value = want.TryGetPropertyValue("value", out var v) ? v : null;
            var decls = Flatten(program).OfType<VarDeclStatement>().Where(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            var match = decls.FirstOrDefault(d =>
                (type is null || d.TypeName.Equals(type, StringComparison.OrdinalIgnoreCase)) &&
                (value is null || MatchesLiteral(d.Initializer, value)));
            results.Add(match is not null
                ? new AssertionResult(true, $"Declaration of '{name}' satisfies the structural requirement.")
                : new AssertionResult(false, $"Expected a declaration of '{name}' with the requested type and initial value.",
                    $"{type} {name} = {value?.ToJsonString()}", decls.Count > 0 ? $"{decls[0].TypeName} {name} = {decls[0].Initializer}" : "<none>"));
        }

        if (ast.TryGetPropertyValue("requiresNode", out var rn))
        {
            string nodeName = rn!.GetValue<string>();
            bool found = Flatten(program).Any(s => s.GetType().Name.Equals(nodeName, StringComparison.OrdinalIgnoreCase));
            results.Add(new AssertionResult(found, found ? $"Uses {nodeName}." : $"Expected construct {nodeName} was not found.", nodeName));
        }

        if (ast.TryGetPropertyValue("forbiddenNodes", out var fn) && fn is JsonArray forbidden)
        {
            foreach (var item in forbidden)
            {
                string nodeName = item?.GetValue<string>() ?? "";
                bool found = Flatten(program).Any(s => s.GetType().Name.Equals(nodeName, StringComparison.OrdinalIgnoreCase));
                results.Add(!found ? new AssertionResult(true, $"Avoids {nodeName}.")
                    : new AssertionResult(false, $"This exercise should not use {nodeName}.", "not " + nodeName, nodeName));
            }
        }
        return results;
    }

    private static bool MatchesLiteral(Expression? expr, JsonNode expected)
    {
        if (expr is not LiteralExpression lit) return false;
        if (expected is JsonValue jv)
        {
            if (jv.TryGetValue<int>(out int iv)) return lit.Value is int i && i == iv;
            if (jv.TryGetValue<long>(out long lv)) return Convert.ToInt64(lit.Value) == lv;
            if (jv.TryGetValue<decimal>(out decimal dv)) return Convert.ToDecimal(lit.Value) == dv;
            if (jv.TryGetValue<string>(out string? sv)) return string.Equals(lit.Value?.ToString(), sv, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private static IEnumerable<Statement> Flatten(ProgramNode program)
    {
        foreach (var s in program.Statements)
            foreach (var node in Walk(s)) yield return node;
    }

    private static IEnumerable<Statement> Walk(Statement stmt)
    {
        yield return stmt;
        switch (stmt)
        {
            case BlockStatement b:
                foreach (var s in b.Statements) foreach (var w in Walk(s)) yield return w;
                break;
            case IfStatement i:
                foreach (var w in Walk(i.Then)) yield return w;
                if (i.Else is not null) foreach (var w in Walk(i.Else)) yield return w;
                break;
            case WhileStatement w:
                foreach (var x in Walk(w.Body)) yield return x;
                break;
            case ForStatement f:
                if (f.Initializer is not null) foreach (var x in Walk(f.Initializer)) yield return x;
                foreach (var x in Walk(f.Body)) yield return x;
                if (f.Step is not null) foreach (var x in Walk(f.Step)) yield return x;
                break;
            case MethodDeclaration m:
                foreach (var x in Walk(m.Body)) yield return x;
                break;
            case SelectStatement sel when sel.Body is not null:
                foreach (var x in Walk(sel.Body)) yield return x;
                break;
        }
    }
}
