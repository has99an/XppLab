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
                preferences = db.UserPreferences.Where(p => p.UserId == user.Id).Select(p => p.Theme).ToList(),
                attempts = db.Attempts.Where(a => a.UserId == user.Id).Select(a => a.Id).ToList(),
                drafts = db.Drafts.Where(d => d.UserId == user.Id).Select(d => d.Id).ToList(),
                lessonProgress = db.LessonProgress.Where(l => l.UserId == user.Id).Select(l => l.Id).ToList(),
                skillMastery = db.SkillMasteries.Where(s => s.UserId == user.Id).Select(s => s.Id).ToList()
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
            await userManager.DeleteAsync(user);
            await signInManager.SignOutAsync();
            return Results.Ok(new { status = "deleted" });
        });
    }
}
