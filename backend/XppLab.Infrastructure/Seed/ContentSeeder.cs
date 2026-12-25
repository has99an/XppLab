using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using XppLab.Interpreter;
using XppLab.Infrastructure.Entities;

namespace XppLab.Infrastructure.Seed;

/// <summary>
/// Idempotent seeder for the versioned, reproducible curriculum content
/// (content.json produced by the ContentTool finalize step). Stable keys retain
/// learner references; exercise delivery corrections are applied on startup.
/// </summary>
public sealed class ContentSeeder
{
    public static Task SeedAsync(IServiceProvider services, string contentPath)
    {
        return SeedCoreAsync(services, contentPath);
    }

    private static async Task SeedCoreAsync(IServiceProvider services, string contentPath)
    {
        var draft = JsonNode.Parse(File.ReadAllText(contentPath))?.AsObject()
            ?? throw new InvalidOperationException("Invalid content JSON.");
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        // Serialize seed writes, including cold starts of multiple API instances.
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(88212870)");
        var currentExercises = await db.Exercises.ToDictionaryAsync(x => x.Id);
        var currentTests = (await db.TestCases.ToListAsync()).ToLookup(x => x.ExerciseId);

        var moduleIdBySlug = new Dictionary<string, Guid>();
        foreach (var m in draft["modules"]!.AsArray())
        {
            var slug = m!["slug"]!.GetValue<string>()!;
            var id = StableId("module:" + slug);
            moduleIdBySlug[slug] = id;
            if (await db.Modules.AnyAsync(x => x.Id == id)) continue;
            db.Modules.Add(new Module
            {
                Id = id,
                Slug = slug,
                Title = m!["title"]!.GetValue<string>()!,
                Description = m!["description"]!.GetValue<string>()!,
                Order = m!["order"]!.GetValue<int>(),
                PrerequisiteIdsJson = m!["prerequisiteIds"]!.ToJsonString(),
                ObjectivesJson = m!["objectives"]!.ToJsonString()
            });
            moduleIdBySlug[slug] = id;
        }

        var skillIdBySlug = new Dictionary<string, Guid>();
        foreach (var s in draft["skills"]!.AsArray())
        {
            var slug = s!["slug"]!.GetValue<string>()!;
            var id = StableId("skill:" + slug);
            skillIdBySlug[slug] = id;
            if (await db.Skills.AnyAsync(x => x.Id == id)) continue;
            db.Skills.Add(new Skill
            {
                Id = id,
                Slug = slug,
                Title = s!["title"]!.GetValue<string>()!,
                ModuleId = moduleIdBySlug[s!["module"]!.GetValue<string>()!]
            });
            skillIdBySlug[slug] = id;
        }

        var versionIdByLessonKey = new Dictionary<string, Guid>();
        foreach (var l in draft["lessons"]!.AsArray())
        {
            var slug = l!["slug"]!.GetValue<string>()!;
            var moduleSlug = l!["module"]!.GetValue<string>()!;
            var key = moduleSlug + "/" + slug;
            var id = StableId("lesson:" + key);
            var versionId = StableId("version:" + id);
            versionIdByLessonKey[key] = versionId;
            if (await db.Lessons.AnyAsync(x => x.Id == id)) continue;
            db.Lessons.Add(new Lesson
            {
                Id = id,
                ModuleId = moduleIdBySlug[moduleSlug],
                Slug = slug,
                Order = l!["order"]!.GetValue<int>(),
                Title = l!["title"]!.GetValue<string>()!,
                Objective = l!["objective"]!.GetValue<string>()!,
                EstimatedMinutes = l!["estimatedMinutes"]!.GetValue<int>(),
                PrerequisitesJson = l!["prerequisites"]!.ToJsonString(),
                TheoryMarkdown = l!["theoryMarkdown"]!.GetValue<string>()!,
                ExampleCode = l!["exampleCode"]?.GetValue<string>() ?? string.Empty,
                Compatibility = l!["compatibility"]?.GetValue<string>() ?? "supported",
                SkillsJson = l!["skills"]!.ToJsonString()
            });
            db.LessonVersions.Add(new LessonVersion
            {
                Id = versionId,
                LessonId = id,
                Version = 1,
                BodyMarkdown = l!["theoryMarkdown"]!.GetValue<string>()!,
                Status = "published"
            });
            versionIdByLessonKey[key] = versionId;
        }

        foreach (var e in draft["exercises"]!.AsArray())
        {
            var slug = e!["slug"]!.GetValue<string>()!;
            var lessonKey = e!["lesson"]!.GetValue<string>()!;
            if (!versionIdByLessonKey.TryGetValue(lessonKey, out var versionId)) continue;
            if (currentExercises.TryGetValue(StableId("exercise:" + slug), out var existing))
            {
                existing.ConfigJson = e!["configJson"]?.GetValue<string>() ?? "{}";
                existing.Order = e!["order"]!.GetValue<int>();
                existing.StarterCode = e!["starterCode"]?.GetValue<string>() ?? "";
                existing.Prompt = e!["prompt"]!.GetValue<string>();
                foreach (var tc in currentTests[existing.Id])
                {
                    var item = e!["testCases"]!.AsArray().FirstOrDefault(t => t!["order"]!.GetValue<int>() == tc.Order);
                    if (item is not null) tc.AssertionJson = item["assertionJson"]!.GetValue<string>();
                }
                continue;
            }
            db.Exercises.Add(new Exercise
            {
                Id = StableId("exercise:" + slug),
                LessonVersionId = versionId,
                Slug = slug,
                Type = e!["type"]!.GetValue<string>()!,
                Difficulty = e!["difficulty"]!.GetValue<string>()!,
                Order = e!["order"]!.GetValue<int>(),
                Prompt = e!["prompt"]!.GetValue<string>()!,
                StarterCode = e!["starterCode"]?.GetValue<string>() ?? string.Empty,
                SolutionCode = e!["solutionCode"]?.GetValue<string>() ?? string.Empty,
                ConfigJson = e!["configJson"]?.GetValue<string>() ?? "{}",
                IsIndependent = e!["isIndependent"]?.GetValue<bool>() ?? false,
                IsChallenge = e!["isChallenge"]?.GetValue<bool>() ?? false,
                IsMandatory = e!["isMandatory"]?.GetValue<bool>() ?? true
            });
            var exerciseId = StableId("exercise:" + slug);
            foreach (var tc in e!["testCases"]!.AsArray())
            {
                db.TestCases.Add(new TestCase
                {
                    Id = StableId("testcase:" + exerciseId + ":" + tc!["order"]!.GetValue<int>()),
                    ExerciseId = exerciseId,
                    Visibility = tc!["visibility"]!.GetValue<string>()!,
                    InputJson = tc!["inputJson"]!.GetValue<string>() ?? "{}",
                    AssertionJson = tc!["assertionJson"]!.GetValue<string>()!,
                    Order = tc!["order"]!.GetValue<int>()
                });
            }
            var hintIndex = 0;
            foreach (var h in e!["hints"]!.AsArray())
            {
                db.Hints.Add(new Hint
                {
                    Id = StableId("hint:" + exerciseId + ":" + (hintIndex++)),
                    ExerciseId = exerciseId,
                    Level = hintIndex,
                    Body = h!.GetValue<string>()!
                });
            }
            foreach (var skillSlug in e!["skills"]!.AsArray())
            {
                db.ExerciseSkills.Add(new ExerciseSkill
                {
                    ExerciseId = exerciseId,
                    SkillId = skillIdBySlug[skillSlug!.GetValue<string>()!]
                });
            }
        }

        foreach (var p in draft["projects"]!.AsArray())
        {
            var slug = p!["slug"]!.GetValue<string>()!;
            if (await db.Projects.AnyAsync(x => x.Slug == slug)) continue;
            db.Projects.Add(new Project
            {
                Id = StableId("project:" + slug),
                Slug = slug,
                Title = p!["title"]!.GetValue<string>()!,
                Description = p!["description"]!.GetValue<string>()!,
                Order = p!["order"]!.GetValue<int>(),
                Difficulty = p!["difficulty"]!.GetValue<string>()!,
                RubricJson = p!["rubric"]!.ToJsonString()
            });
            var projectId = StableId("project:" + slug);
            foreach (var m in p!["milestones"]!.AsArray())
            {
                db.ProjectMilestones.Add(new ProjectMilestone
                {
                    Id = StableId("milestone:" + projectId + ":" + m!["order"]!.GetValue<int>()),
                    ProjectId = projectId,
                    Order = m!["order"]!.GetValue<int>(),
                    Title = m!["title"]!.GetValue<string>()!,
                    Description = m!["description"]!.GetValue<string>()!,
                    AcceptanceJson = m!["acceptance"]!.ToJsonString()
                });
            }
        }

        foreach (var r in draft["reference"]!.AsArray())
        {
            var slug = r!["slug"]!.GetValue<string>()!;
            if (await db.ReferenceEntries.AnyAsync(x => x.Slug == slug)) continue;
            db.ReferenceEntries.Add(new ReferenceEntry
            {
                Id = StableId("reference:" + slug),
                Slug = slug,
                Category = r!["category"]!.GetValue<string>()!,
                Title = r!["title"]!.GetValue<string>()!,
                Syntax = r!["syntax"]!.GetValue<string>()!,
                Description = r!["description"]!.GetValue<string>()!,
                Supported = r!["supported"]!.GetValue<bool>(),
                Notes = r!["notes"]!.GetValue<string>()!,
                Order = r!["order"]!.GetValue<int>()
            });
        }

        if (await db.SandboxDatasets.AnyAsync(x => x.Version == SandboxFixtures.CurrentVersion) is not true)
        {
            db.SandboxDatasets.Add(new SandboxDataset
            {
                Id = StableId("dataset:" + SandboxFixtures.CurrentVersion),
                Version = SandboxFixtures.CurrentVersion,
                FixtureJson = BuildFixtureJson()
            });
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private static Guid StableId(string key)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key));
        return new Guid(bytes.Take(16).ToArray());
    }

    private static string BuildFixtureJson()
    {
        var tables = new Dictionary<string, object?>();
        foreach (var table in SandboxFixtures.Tables)
        {
            tables[table] = SandboxFixtures.TableAsJsonObjects(table);
        }
        return JsonSerializer.Serialize(tables);
    }
}
