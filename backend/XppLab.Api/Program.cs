using Microsoft.AspNetCore.Antiforgery;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;
using XppLab.Api.Endpoints;
using XppLab.Infrastructure.Seed;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var connectionString = builder.Configuration["Xpplab:ConnectionString"]
    ?? throw new InvalidOperationException("Set Xpplab__ConnectionString.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));


builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.User.RequireUniqueEmail = true;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequiredLength = 8;
})
.AddRoles<IdentityRole<Guid>>()
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));
builder.Services.AddHttpClient<OpenAiTutor>(client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<RecoveryEmail>();

builder.Services.AddAuthorization();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("tutor", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "guest",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("recovery", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    options.AddPolicy("execution", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 40, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 240, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 128 * 1024);
builder.Services.AddProblemDetails();

var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        var csp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'";
        headers["Content-Security-Policy"] = csp;
        return Task.CompletedTask;
    });
    await next();
});

app.UseExceptionHandler();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1") && !HttpMethods.IsGet(context.Request.Method) &&
        !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
    {
        try { await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException)
        {
            await Results.Problem(statusCode: 400, title: "Request verification failed", detail: "Refresh your session and try again.").ExecuteAsync(context);
            return;
        }
    }
    await next();
});

var dataFile = FindSeedFile();
if (builder.Configuration.GetValue<bool>("Seed:Enable"))
{
    if (dataFile is null) throw new InvalidOperationException("Seed content file not found.");
    await SeedAsync(app.Services, dataFile);
}

app.MapGet("/health/live", (HttpContext ctx) => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", async (AppDbContext db) =>
{
    try
    {
        if (!await db.Database.CanConnectAsync()) return Results.Problem(statusCode: 503, title: "Database unavailable");
        return Results.Ok(new { status = "ready" });
    }
    catch (Exception)
    {
        return Results.Problem(statusCode: 503, title: "Service Unavailable", detail: "The database is not reachable.");
    }
});

var api = app.MapGroup("/api/v1");

AuthEndpoints.Map(api);
CurriculumEndpoints.Map(api);
ExecutionEndpoints.Map(api);
LearningEndpoints.Map(api);
AccountEndpoints.Map(api);
SandboxEndpoints.Map(api);
ProjectEndpoints.Map(api);
TutorEndpoints.Map(api);

app.Run();

static string? FindSeedFile()
{
    var candidates = new[]
    {
        Path.Combine(AppContext.BaseDirectory, "SeedData", "content.json"),
        Path.Combine(AppContext.BaseDirectory, "content.json"),
        "backend/XppLab.Infrastructure/Seed/Data/content.json",
        Path.Combine(Directory.GetCurrentDirectory(), "backend/XppLab.Infrastructure/Seed/Data/content.json"),
        Path.Combine(Directory.GetCurrentDirectory(), "content.json"),
    };
    foreach (var candidate in candidates)
    {
        if (File.Exists(candidate)) return candidate;
    }
    return null;
}

static async Task SeedAsync(IServiceProvider services, string path)
{
    await ContentSeeder.SeedAsync(services, path);
}

public partial class Program { }
