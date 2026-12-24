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
                Milestones = milestones.Select(m => new { m.Id, m.Order, m.Title, m.Description })
            });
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
            var submission = new ProjectSubmission
            {
                Id = Guid.NewGuid(), UserId = user.Id, ProjectId = id,
                MilestoneId = Guid.Empty, Code = req.Code ?? string.Empty, Passed = false,
                DiagnosticsJson = "[]", CreatedAt = DateTimeOffset.UtcNow
            };
            db.ProjectSubmissions.Add(submission);
            await db.SaveChangesAsync();
            return Results.Ok(new { id = submission.Id, passed = submission.Passed });
        });
    }

    public record SubmissionRequest(string Code);
}
