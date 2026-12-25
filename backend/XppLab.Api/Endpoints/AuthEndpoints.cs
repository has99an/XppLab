using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using XppLab.Api;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public record RegisterRequest(string Email, string DisplayName, string Password);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string UserId, string Email, string DisplayName);

public static class AuthEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/auth/register", async (RegisterRequest req, UserManager<AppUser> userManager, SignInManager<AppUser> signInManager) =>
        {
            var email = req.Email?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(email) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) || email.Length > 254 || string.IsNullOrWhiteSpace(req.DisplayName) || req.DisplayName.Length > 100 || string.IsNullOrEmpty(req.Password) || req.Password.Length > 128)
                return Results.BadRequest(new Dictionary<string, string> { ["error"] = "Email, display name and password are required." });

            if (await userManager.FindByEmailAsync(email) is not null)
                return Results.Conflict(new Dictionary<string, string> { ["error"] = "An account with this email already exists." });

            var user = new AppUser { Id = Guid.NewGuid(), UserName = email, Email = email, DisplayName = req.DisplayName!.Trim() };
            var result = await userManager.CreateAsync(user, req.Password!);
            if (!result.Succeeded)
                return Results.BadRequest(new Dictionary<string, string> { ["error"] = string.Join("; ", result.Errors.Select(e => e.Description)) });

            await signInManager.SignInAsync(user, isPersistent: true);
            return Results.Ok(new AuthResponse(user.Id.ToString(), user.Email!, user.DisplayName!));
        }).RequireRateLimiting("login");

        api.MapPost("/auth/login", async (LoginRequest req, SignInManager<AppUser> signInManager, UserManager<AppUser> userManager, HttpContext ctx) =>
        {
            var email = req.Email?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(req.Password ?? ""))
                return ApiHelpers.Unauthenticated();
            var result = await signInManager.PasswordSignInAsync(email, req.Password!, isPersistent: true, lockoutOnFailure: true);
            if (!result.Succeeded)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.FindByEmailAsync(email);
            if (user is null) return ApiHelpers.Unauthenticated();
            return Results.Ok(new AuthResponse(user.Id.ToString(), user.Email!, user.DisplayName));
        }).RequireRateLimiting("login");

        api.MapPost("/auth/logout", async (SignInManager<AppUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.Ok(new { status = "signedOut" });
        });

        api.MapGet("/auth/me", async (HttpContext ctx, UserManager<AppUser> userManager) =>
        {
            if (ApiHelpers.CurrentUserId(ctx, userManager) == Guid.Empty)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.GetUserAsync(ctx.User);
            if (user is null)
                return ApiHelpers.Unauthenticated();
            return Results.Ok(new AuthResponse(user.Id.ToString(), user.Email!, user.DisplayName!));
        });

        api.MapGet("/auth/antiforgery", (IAntiforgery antiforgery, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            var tokens = antiforgery.GetAndStoreTokens(ctx);
            return Results.Ok(new
            {
                token = tokens.RequestToken
            });
        });
    }
}
