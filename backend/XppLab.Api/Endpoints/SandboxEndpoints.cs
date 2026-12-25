using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public static class SandboxEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/sandbox/datasets", async (AppDbContext db) =>
        {
            var datasets = await db.SandboxDatasets.AsNoTracking().ToListAsync();
            return Results.Ok(datasets.Select(d => new { d.Id, d.Version, FixtureJson = d.FixtureJson }));
        });

        api.MapGet("/sandbox/datasets/{id}/tables/{name}", async (Guid id, string name, AppDbContext db) =>
        {
            var dataset = await db.SandboxDatasets.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            if (dataset is null || string.IsNullOrEmpty(dataset.FixtureJson))
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Dataset not found." });
            var fixture = JsonNode.Parse(dataset.FixtureJson)?.AsObject();
            if (fixture is null || !fixture.TryGetPropertyValue(name, out var rowsNode) || rowsNode is not JsonArray rows)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = $"Table '{name}' not found in dataset." });
            return Results.Ok(rows.Select(r => r?.AsObject() ?? new JsonObject()));
        });

        api.MapPost("/sandbox/reset", (HttpContext ctx) =>
            Results.Ok(new { status = "fresh-per-run", message = "Each code execution starts with an isolated copy of the fictional dataset." }));
    }
}
