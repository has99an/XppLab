using Microsoft.AspNetCore.Authentication.Cookies;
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
    ?? "Host=localhost;Port=5433;Database=xpplab;Username=xpplab;Password=xpplab_dev_local";

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequiredLength = 8;
})
.AddRoles<IdentityRole<Guid>>()
.AddEntityFrameworkStores<AppDbContext>();

builder.Services.AddAuthorization();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "XppLab.Cs";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.LoginPath = "/api/v1/auth/login";
        options.AccessDeniedPath = "/api/v1/auth/me";
    });

builder.Services.AddAntiforgery();

builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("login", opt =>
    {
        opt.PermitLimit = 10;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
    });
    options.AddFixedWindowLimiter("execution", opt =>
    {
        opt.PermitLimit = 30;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
    });
    options.AddFixedWindowLimiter("mutations", opt =>
    {
        opt.PermitLimit = 30;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
    });
});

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

app.UseExceptionHandler("/api/v1/problem");

app.UseAuthentication();
app.UseAntiforgery();
app.UseRateLimiter();
app.UseAuthorization();

var dataFile = FindSeedFile();
if (dataFile is not null && builder.Configuration["Seed:Enable"] == "true")
{
    await SeedAsync(app.Services, dataFile);
}

app.MapGet("/health/live", (HttpContext ctx) => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", async (AppDbContext db) =>
{
    try
    {
        await db.Database.CanConnectAsync();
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
