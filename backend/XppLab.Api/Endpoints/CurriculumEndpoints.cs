using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public record ModuleDto(Guid Id, string Slug, string Title, string Description, int Order,
    List<string> PrerequisiteIds, List<string> Objectives, int LessonCount);
public record LessonDto(Guid Id, string Slug, int Order, string Title, string Objective,
    int EstimatedMinutes, string Compatibility, List<string> Skills, int ExerciseCount);
public record HintDto(int Level, string Body);
public record PublicTestCaseDto(string Visibility, string InputJson, string AssertionJson, int Order);
public record ExerciseDto(Guid Id, string Slug, string Type, string Difficulty, int Order,
    string Prompt, string StarterCode, bool IsIndependent, bool IsChallenge, bool IsMandatory,
    List<HintDto> Hints, List<PublicTestCaseDto> TestCases, List<string> Skills);

public static class CurriculumEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/modules", async (AppDbContext db) =>
        {
            var modules = await db.Modules.AsNoTracking().ToListAsync();
            var result = modules.Select(m => new ModuleDto(
                m.Id, m.Slug, m.Title, m.Description, m.Order,
                ParseJsonArray(m.PrerequisiteIdsJson),
                ParseJsonArray(m.ObjectivesJson),
                m.Lessons.Count)).ToList();
            return Results.Ok(result);
        });

        api.MapGet("/modules/{slug}", async (string slug, AppDbContext db) =>
        {
            var module = await db.Modules.AsNoTracking().FirstOrDefaultAsync(m => m.Slug == slug);
            if (module is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Module not found." });
            var lessons = await db.Lessons.Where(l => l.ModuleId == module.Id)
                .OrderBy(l => l.Order).ToListAsync();
            var result = new ModuleDto(
                module.Id, module.Slug, module.Title, module.Description, module.Order,
                ParseJsonArray(module.PrerequisiteIdsJson),
                ParseJsonArray(module.ObjectivesJson),
                lessons.Count);
            return Results.Ok(result);
        });

        api.MapGet("/lessons/{id}", async (Guid id, AppDbContext db) =>
        {
            var lesson = await db.Lessons.AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == id);
            if (lesson is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Lesson not found." });
            var version = await db.LessonVersions.FirstOrDefaultAsync(v => v.LessonId == id && v.Status == "published");
            if (version is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Lesson has no published version." });
            var exercises = await db.Exercises.Where(e => e.LessonVersionId == version.Id)
                .OrderBy(e => e.Order).ToListAsync();
            var result = new LessonDto(
                lesson.Id, lesson.Slug, lesson.Order, lesson.Title, lesson.Objective,
                lesson.EstimatedMinutes, lesson.Compatibility,
                ParseJsonArray(lesson.SkillsJson), exercises.Count);
            return Results.Ok(result);
        });

        api.MapGet("/exercises", async (AppDbContext db) =>
        {
            var exercises = await db.Exercises.AsNoTracking().OrderBy(e => e.Order).ToListAsync();
            return Results.Ok(exercises.Select(e => new { e.Id, e.Slug, e.Type, e.Difficulty, e.Order }));
        });

        api.MapGet("/exercises/{id}", async (Guid id, AppDbContext db) =>
        {
            var exercise = await db.Exercises.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id);
            if (exercise is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Exercise not found." });
            var hints = await db.Hints.Where(h => h.ExerciseId == id).OrderBy(h => h.Level).ToListAsync();
            var testCases = await db.TestCases.Where(t => t.ExerciseId == id && t.Visibility == "public")
                .OrderBy(t => t.Order).ToListAsync();
            var skillSlugs = await db.ExerciseSkills.Where(es => es.ExerciseId == id)
                .Select(es => es.Skill.Slug).ToListAsync();
            var result = new ExerciseDto(
                exercise.Id, exercise.Slug, exercise.Type, exercise.Difficulty, exercise.Order,
                exercise.Prompt, exercise.StarterCode, exercise.IsIndependent, exercise.IsChallenge,
                exercise.IsMandatory,
                hints.Select(h => new HintDto(h.Level, h.Body)).ToList(),
                testCases.Select(t => new PublicTestCaseDto(t.Visibility, t.InputJson, t.AssertionJson, t.Order)).ToList(),
                skillSlugs);
            return Results.Ok(result);
        });

        api.MapGet("/reference", async (AppDbContext db) =>
        {
            var entries = await db.ReferenceEntries.AsNoTracking().OrderBy(r => r.Order).ToListAsync();
            return Results.Ok(entries.Select(r => new
            {
                r.Id, r.Slug, r.Category, r.Title, r.Syntax, r.Description, r.Supported, r.Notes, r.Order
            }));
        });
    }

    private static List<string> ParseJsonArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "[]") return new List<string>();
        var node = JsonNode.Parse(json);
        if (node is JsonArray arr)
        {
            var result = new List<string>();
            foreach (var item in arr) result.Add(item?.GetValue<string>() ?? string.Empty);
            return result;
        }
        return new List<string>();
    }
}
