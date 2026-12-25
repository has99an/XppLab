using System.Text.Json.Nodes;
using System.Text.Json;
using XppLab.Interpreter;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XppLab.Api;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public static class ProjectEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/projects", async (AppDbContext db) =>
        {
            var projects = await db.Projects.AsNoTracking().ToListAsync();
            return Results.Ok(projects.Select(p => new
            {
                p.Id, p.Slug, p.Title, p.Description, p.Difficulty,
                MilestoneCount = db.ProjectMilestones.Count(m => m.ProjectId == p.Id)
            }));
        });

        api.MapGet("/projects/{id}", async (Guid id, AppDbContext db) =>
        {
            var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (project is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Project not found." });
            var milestones = await db.ProjectMilestones.Where(m => m.ProjectId == id).OrderBy(m => m.Order).ToListAsync();
            return Results.Ok(new
            {
                project.Id, project.Slug, project.Title, project.Description, project.Difficulty,
                Milestones = milestones.Select(m => new { m.Id, m.Order, m.Title, m.Description }), Rubric = JsonNode.Parse(project.RubricJson)
            });
        });

        api.MapGet("/projects/{id}/submissions", async (Guid id, HttpContext ctx, UserManager<AppUser> users, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, users);
            if (userId == Guid.Empty) return ApiHelpers.Unauthenticated();
            if (!await db.Projects.AnyAsync(p => p.Id == id)) return Results.NotFound();
            var submissions = await db.ProjectSubmissions.AsNoTracking().Where(s => s.UserId == userId && s.ProjectId == id)
                .OrderByDescending(s => s.CreatedAt).Select(s => new { s.Id, s.MilestoneId, s.Passed, s.Code, s.CreatedAt }).Take(100).ToListAsync();
            return Results.Ok(submissions);
        });

        api.MapPost("/projects/{id}/submissions", async (Guid id, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db, SubmissionRequest req) =>
        {
            if (ApiHelpers.CurrentUserId(ctx, userManager) == Guid.Empty)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.GetUserAsync(ctx.User);
            if (user is null)
                return ApiHelpers.Unauthenticated();
            var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            if (project is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Project not found." });
            if (string.IsNullOrWhiteSpace(req.Code) || req.Code.Length > ExecutionBudget.MaxCodeLength) return Results.BadRequest();
            var milestone = await db.ProjectMilestones.AsNoTracking().FirstOrDefaultAsync(m => m.Id == req.MilestoneId && m.ProjectId == id);
            if (milestone is null) return Results.NotFound(new { error = "Milestone not found." });
            var acceptance = JsonNode.Parse(milestone.AcceptanceJson)!;
            var grade = Grader.GradeCode(req.Code, new[] { new TestCaseSpec("public", acceptance["inputJson"]?.GetValue<string>() ?? "{}", acceptance["assertionJson"]!.ToJsonString(), 1) });
            var submission = new ProjectSubmission
            {
                Id = Guid.NewGuid(), UserId = user.Id, ProjectId = id,
                MilestoneId = milestone.Id, Code = req.Code, Passed = grade.Passed,
                DiagnosticsJson = JsonSerializer.Serialize(grade.Diagnostics), CreatedAt = DateTimeOffset.UtcNow
            };
            db.ProjectSubmissions.Add(submission);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = submission.Id, passed = submission.Passed, publicResults = grade.PublicResults, diagnostics = grade.Diagnostics });
        }).RequireRateLimiting("execution");
    }

    public record SubmissionRequest(Guid MilestoneId, string Code);
}
