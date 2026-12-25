using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XppLab.Interpreter;

if (args.Length < 3 || args[0] != "finalize")
{
    Console.Error.WriteLine("Usage: XppLab.ContentTool finalize <draft.json> <content.json>");
    return 1;
}

var draft = JsonNode.Parse(File.ReadAllText(args[1]))!.AsObject();
var exercises = draft["exercises"]!.AsArray();
int predictions = 0, validated = 0, failures = 0;

foreach (var node in exercises)
{
    if (node is not JsonObject ex) continue;
    string type = ex["type"]!.GetValue<string>();
    string slug = ex["slug"]!.GetValue<string>();

    if (type.Equals("predict", StringComparison.OrdinalIgnoreCase))
    {
        string prompt = ex["prompt"]!.GetValue<string>();
        var match = Regex.Match(prompt, "```xpp\\r?\\n(?<code>.*?)```", RegexOptions.Singleline);
        if (!match.Success)
        {
            Console.Error.WriteLine($"PREDICT without code fence: {slug}");
            failures++;
            continue;
        }
        string snippet = match.Groups["code"].Value.TrimEnd();
        var run = XppRunner.Run(snippet);
        if (!run.Success)
        {
            Console.Error.WriteLine($"PREDICT snippet fails: {slug}: {string.Join("; ", run.Diagnostics)}");
            failures++;
            continue;
        }
        string expected = string.Join("\n", run.Output);
        ex["answer"] = expected;
        ex["testCases"]![0]!["assertionJson"] = new JsonObject { ["answer"] = expected }.ToJsonString();
        predictions++;
    }
    else if (type is "code" or "debug")
    {
        string solution = ex["solutionCode"]!.GetValue<string>();
        var caseNodes = ex["testCases"]!.AsArray();
        foreach (var cn in caseNodes)
        {
            if (cn is not JsonObject tc) continue;
            var assertions = JsonNode.Parse(tc["assertionJson"]!.GetValue<string>())!.AsObject();
            var input = JsonNode.Parse(string.IsNullOrWhiteSpace(tc["inputJson"]!.GetValue<string>()) ? "{}" : tc["inputJson"]!.GetValue<string>()) as JsonObject ?? new JsonObject();
            string prelude = input.TryGetPropertyValue("setupCode", out var p) ? p?.GetValue<string>() ?? "" : "";
            string assertCode = input.TryGetPropertyValue("assertCode", out var ac) ? ac?.GetValue<string>() ?? "" : "";
            string effective = string.Join("\n", new[] { prelude, solution, assertCode }.Where(x => !string.IsNullOrEmpty(x)));
            var derived = XppRunner.Run(effective);
            if (!derived.Success)
            {
                Console.Error.WriteLine($"DERIVE failed for {slug}: {string.Join("; ", derived.Diagnostics)}");
                failures++;
                continue;
            }
            if (assertions.TryGetPropertyValue("_deriveOutput", out var doNode) && doNode!.GetValue<bool>())
            {
                assertions.Remove("_deriveOutput");
                assertions["output"] = new JsonArray(derived.Output.Select(o => (JsonNode)o).ToArray());
            }
            if (assertions.TryGetPropertyValue("_deriveVars", out var dvNode) && dvNode is JsonArray varNames)
            {
                assertions.Remove("_deriveVars");
                var vars = new JsonObject();
                foreach (var vn in varNames)
                {
                    string name = vn!.GetValue<string>();
                    if (!derived.FinalVariables.TryGetValue(name, out var val))
                    {
                        Console.Error.WriteLine($"DERIVE variable '{name}' missing in {slug}");
                        failures++;
                    }
                    else vars[name] = val;
                }
                assertions["finalVariables"] = vars;
            }
            if (assertions.TryGetPropertyValue("_deriveErrorCodes", out var deNode) && deNode is JsonArray wantCodes)
            {
                assertions.Remove("_deriveErrorCodes");
                assertions["expectedErrorCodes"] = wantCodes.DeepClone();
            }
            tc["assertionJson"] = assertions.ToJsonString();
        }

        var cases = caseNodes.Select(c => new TestCaseSpec(
            c!["visibility"]!.GetValue<string>(),
            c["inputJson"]!.GetValue<string>(),
            c["assertionJson"]!.GetValue<string>(),
            c["order"]!.GetValue<int>()))
            .ToList();
        // A public exercise must explain its observable contract; never make the learner
        // guess the exact variable names or output format that the grader expects.
        var contract = JsonNode.Parse(cases.First(c => c.Visibility == "public").AssertionJson)!.AsObject();
        var contractLines = new List<string>();
        if (contract["finalVariables"] is JsonObject required && required.Count > 0)
            contractLines.Add("Required final variable(s): " + string.Join(", ", required.Select(kv => "`" + kv.Key + "`")) + ".");
        if (contract["output"] is JsonArray output && output.Count > 0)
            contractLines.Add("Expected output (one line per `info()`):\n\n```text\n" + string.Join("\n", output.Select(v => v!.GetValue<string>())) + "\n```");
        if (contractLines.Count > 0) ex["prompt"] = ex["prompt"]!.GetValue<string>() + "\n\n" + string.Join("\n\n", contractLines);

        var grade = Grader.GradeCode(solution, cases);
        if (!grade.Passed)
        {
            Console.Error.WriteLine($"SOLUTION FAILS: {slug}: " +
                string.Join("; ", grade.PublicResults.Where(r => !r.Passed).Select(r => r.Message)) + " | " +
                string.Join("; ", grade.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + " " + d.Message)));
            failures++;
        }
        else validated++;
    }
    else if (type is "multiple-choice" or "fill" or "reorder")
    {
        string answer = ex["answer"]!.GetValue<string>();
        var a = JsonNode.Parse(ex["testCases"]![0]!["assertionJson"]!.GetValue<string>())!.AsObject();
        bool ok = a.TryGetPropertyValue("answer", out var expect) && expect is JsonValue && expect.GetValue<string>() == answer
               || a.TryGetPropertyValue("answerSet", out var set) && set is JsonArray arr && arr.Any(x => x is JsonValue && x.GetValue<string>() == answer)
               || a.TryGetPropertyValue("orderedSequence", out var seq) && seq is JsonArray order
                  && string.Join("|", order.Select(x => x?.GetValue<string>() ?? "")) == answer;
        if (type == "multiple-choice")
        {
            var options = JsonNode.Parse(ex["configJson"]!.GetValue<string>())?["options"] as JsonArray;
            var choices = options?.Select(v => v!.GetValue<string>()).ToArray() ?? [];
            ok &= choices.Length >= 2 && choices.Distinct().Count() == choices.Length && choices.Contains(answer)
                && choices.All(choice => Grader.GradeAnswer(type, choice, a.ToJsonString()).Passed == (choice == answer));
        }
        if (!ok) { Console.Error.WriteLine($"ANSWER assertion mismatch: {slug}"); failures++; }
        else validated++;
    }
}

if (failures > 0)
{
    Console.Error.WriteLine($"Content validation FAILED: {failures} invalid exercises out of {exercises.Count}.");
    return 1;
}

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2]))!);
File.WriteAllText(args[2], draft.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Content validated: {exercises.Count} exercises ({validated} deterministic answers/solutions, {predictions} predictions computed by XppRunner), {draft["lessons"]!.AsArray().Count} lessons.");
return 0;
