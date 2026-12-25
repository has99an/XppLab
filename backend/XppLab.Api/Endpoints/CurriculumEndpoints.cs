using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public static class CurriculumEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/modules", async (AppDbContext db) =>
        {
            var rows = await db.Modules.AsNoTracking().OrderBy(m => m.Order)
                .Select(m => new { m.Id, m.Slug, m.Title, m.Description, m.Order, m.PrerequisiteIdsJson, m.ObjectivesJson,
                    LessonCount = m.Lessons.Count }).ToListAsync();
            return Results.Ok(rows.Select(m => new { m.Id, m.Slug, m.Title, m.Description, m.Order, m.LessonCount,
                PrerequisiteIds = ArrayOf(m.PrerequisiteIdsJson), Objectives = ArrayOf(m.ObjectivesJson) }));
        });
        api.MapGet("/modules/{slug}", async (string slug, AppDbContext db) =>
        {
            var module = await db.Modules.AsNoTracking().FirstOrDefaultAsync(m => m.Slug == slug);
            if (module is null) return Results.NotFound();
            var lessons = await db.Lessons.AsNoTracking().Where(l => l.ModuleId == module.Id)
                .OrderBy(l => l.Order).Select(l => new { l.Id, l.Slug, l.Title, l.Order, l.Objective, l.EstimatedMinutes, l.Compatibility }).ToListAsync();
            return Results.Ok(new { module.Id, module.Slug, module.Title, module.Description, module.Order,
                PrerequisiteIds = ArrayOf(module.PrerequisiteIdsJson), Objectives = ArrayOf(module.ObjectivesJson), LessonCount = lessons.Count, Lessons = lessons });
        });
        api.MapGet("/lessons/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var lesson = await db.Lessons.AsNoTracking().Include(l => l.Module).FirstOrDefaultAsync(l => l.Id == id);
            if (lesson is null) return Results.NotFound();
            var version = await db.LessonVersions.AsNoTracking().Where(v => v.LessonId == id && v.Status == "published")
                .OrderByDescending(v => v.Version).FirstOrDefaultAsync();
            if (version is null) return Results.NotFound();
            var exercises = await db.Exercises.AsNoTracking().Where(e => e.LessonVersionId == version.Id)
                .OrderBy(e => e.Order).ThenBy(e => e.Slug)
                .Select(e => new { e.Id, e.Slug, e.Type, e.Difficulty, e.Order, e.IsIndependent, e.IsMandatory }).ToListAsync();
            return Results.Ok(new { lesson.Id, lesson.Slug, lesson.Title, lesson.Order, lesson.Objective, lesson.EstimatedMinutes,
                lesson.Compatibility, TheoryMarkdown = version.BodyMarkdown, lesson.ExampleCode, ModuleSlug = lesson.Module.Slug,
                Skills = ArrayOf(lesson.SkillsJson), Prerequisites = ArrayOf(lesson.PrerequisitesJson), Exercises = exercises, ExerciseCount = exercises.Count });
        });
        api.MapGet("/exercises", async (AppDbContext db, string? skill, string? difficulty, string? type, bool? independent) =>
        {
            var query = db.Exercises.AsNoTracking().Where(e => e.LessonVersion.Status == "published");
            if (!string.IsNullOrWhiteSpace(skill)) query = query.Where(e => e.Skills.Any(s => s.Skill.Slug == skill));
            if (!string.IsNullOrWhiteSpace(difficulty)) query = query.Where(e => e.Difficulty == difficulty);
            if (!string.IsNullOrWhiteSpace(type)) query = query.Where(e => e.Type == type);
            if (independent == true) query = query.Where(e => e.IsIndependent);
            var results = await query.OrderBy(e => e.LessonVersion.Lesson.Module.Order).ThenBy(e => e.LessonVersion.Lesson.Order)
                .ThenBy(e => e.Order).ThenBy(e => e.Slug).Select(e => new { e.Id, e.Slug, e.Type, e.Difficulty, e.Order,
                    e.IsIndependent, e.IsChallenge, e.Prompt, LessonId = e.LessonVersion.LessonId,
                    LessonTitle = e.LessonVersion.Lesson.Title, ModuleSlug = e.LessonVersion.Lesson.Module.Slug }).ToListAsync();
            return Results.Ok(results);
        });
        api.MapGet("/skills", async (AppDbContext db) => Results.Ok(await db.Skills.AsNoTracking().OrderBy(s => s.Title)
            .Select(s => new { s.Id, s.Slug, s.Title }).ToListAsync()));
        api.MapGet("/exercises/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var exercise = await db.Exercises.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.LessonVersion.Status == "published");
            if (exercise is null) return Results.NotFound();
            var hintCount = await db.Hints.CountAsync(h => h.ExerciseId == id);
            var skills = await db.ExerciseSkills.Where(es => es.ExerciseId == id).Select(es => es.Skill.Slug).ToListAsync();
            // The configuration is allowlisted; no raw assertions, answer keys or hint bodies in the DTO.
            var options = JsonNode.Parse(exercise.ConfigJson)?["options"] as JsonArray;
            return Results.Ok(new { exercise.Id, exercise.Slug, exercise.Type, exercise.Difficulty, exercise.Order, exercise.Prompt,
                exercise.StarterCode, exercise.IsIndependent, exercise.IsChallenge, exercise.IsMandatory, HintCount = hintCount,
                Options = options?.Select(x => x!.GetValue<string>()).ToArray() ?? Array.Empty<string>(), Skills = skills });
        });
        api.MapGet("/reference", async (AppDbContext db) => Results.Ok(await db.ReferenceEntries.AsNoTracking().OrderBy(r => r.Order).ToListAsync()));
    }

    private static string[] ArrayOf(string json) => (JsonNode.Parse(json) as JsonArray)?.Select(x => x!.GetValue<string>()).ToArray() ?? [];
}
