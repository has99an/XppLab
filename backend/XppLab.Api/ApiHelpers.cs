using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api;

public static class ApiHelpers
{
    public static Guid CurrentUserId(HttpContext ctx, UserManager<AppUser> userManager)
    {
        var value = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : Guid.Empty;
    }

    public static Task<AppUser?> CurrentUserAsync(HttpContext ctx, UserManager<AppUser> userManager)
        => userManager.GetUserAsync(ctx.User);

    public static IResult Unauthenticated() =>
        Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", detail: "Authentication required.");
}
