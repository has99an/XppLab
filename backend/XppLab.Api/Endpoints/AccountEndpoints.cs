using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XppLab.Api;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public static class AccountEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/account", async (HttpContext ctx, UserManager<AppUser> userManager, AppDbContext db) =>
        {
            if (ApiHelpers.CurrentUserId(ctx, userManager) == Guid.Empty)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.GetUserAsync(ctx.User);
            if (user is null)
                return ApiHelpers.Unauthenticated();
            var counts = new
            {
                Attempts = db.Attempts.Count(a => a.UserId == user.Id),
                Drafts = db.Drafts.Count(d => d.UserId == user.Id),
                CompletedLessons = db.LessonProgress.Count(l => l.UserId == user.Id && l.Status == "completed")
            };
            return Results.Ok(new { user.Id, user.Email, user.DisplayName, counts });
        });

        api.MapPost("/account/export", async (HttpContext ctx, UserManager<AppUser> userManager, AppDbContext db) =>
        {
            if (ApiHelpers.CurrentUserId(ctx, userManager) == Guid.Empty)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.GetUserAsync(ctx.User);
            if (user is null)
                return ApiHelpers.Unauthenticated();
            var data = new
            {
                user = new { user.Id, user.Email, user.DisplayName, user.CreatedAt },
                preferences = await db.UserPreferences.AsNoTracking().Where(p => p.UserId == user.Id).ToListAsync(),
                attempts = await db.Attempts.AsNoTracking().Where(a => a.UserId == user.Id).ToListAsync(),
                drafts = await db.Drafts.AsNoTracking().Where(d => d.UserId == user.Id).ToListAsync(),
                lessonProgress = await db.LessonProgress.AsNoTracking().Where(l => l.UserId == user.Id).ToListAsync(),
                skillMastery = await db.SkillMasteries.AsNoTracking().Where(s => s.UserId == user.Id).ToListAsync(),
                reviews = await db.ReviewItems.AsNoTracking().Where(r => r.UserId == user.Id).ToListAsync(),
                hints = await db.HintUsages.AsNoTracking().Where(h => h.UserId == user.Id).ToListAsync(),
                projectSubmissions = await db.ProjectSubmissions.AsNoTracking().Where(s => s.UserId == user.Id).ToListAsync(),
                tutorMessages = await db.TutorMessages.AsNoTracking().Where(m => m.Session.UserId == user.Id)
                    .Select(m => new { m.SessionId, m.Role, m.Content, m.CreatedAt }).ToListAsync()
            };
            return Results.Ok(data);
        });

        api.MapDelete("/account", async (HttpContext ctx, UserManager<AppUser> userManager, SignInManager<AppUser> signInManager) =>
        {
            if (ApiHelpers.CurrentUserId(ctx, userManager) == Guid.Empty)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.GetUserAsync(ctx.User);
            if (user is null)
                return ApiHelpers.Unauthenticated();
            var result = await userManager.DeleteAsync(user);
            if (!result.Succeeded) return Results.Problem(statusCode: 409, title: "Account could not be deleted");
            await signInManager.SignOutAsync();
            return Results.Ok(new { status = "deleted" });
        });
    }
}
