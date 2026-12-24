using System.Text.RegularExpressions;
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapPost("/api/exercises/first-variable/check", (Submission input) => {
 if (input.Code is null || input.Code.Length > 4096) return Results.BadRequest();
 var code = Regex.Replace(input.Code, @"//[^\r\n]*", "");
 var passed = Regex.IsMatch(code, @"^\s*int\s+quantity\s*=\s*10\s*;\s*$", RegexOptions.CultureInvariant);
 return Results.Ok(new { passed, message = passed ? "Correct. Variable initialized." : "Check the type, name, value and semicolon. This first exercise expects a single declaration." });
});
app.Run();
record Submission(string? Code);