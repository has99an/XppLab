using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XppLab.Api;
using XppLab.Interpreter;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public record CheckRequest(string Code, string Answer, string? ClientAttemptId, int? HintsUsed);
public record DraftPutRequest(string Code, long? ExpectedRevision);
public record PreferencesRequest(string? Theme, int? EditorFontSize, bool? ReducedMotion);
public record MasteryDto(Guid SkillId, string SkillSlug, int Score, int IndependentPasses, DateTimeOffset? NextReviewAt);
public record ReviewDto(Guid Id, string ExerciseSlug, DateTimeOffset DueAt);
public record ProgressResponse(List<object> Lessons, List<MasteryDto> Skills, List<ReviewDto> DueReviews);

public sealed record GradeOutcome(bool Passed, List<AssertionResult> PublicResults, List<Diagnostic> Diagnostics);

public static class LearningEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/exercises/{id}/check", async (Guid id, CheckRequest req, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var exercise = await db.Exercises.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id);
            if (exercise is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Exercise not found." });

            if (!string.IsNullOrEmpty(req.ClientAttemptId))
            {
                var existing = await db.Attempts.FirstOrDefaultAsync(a => a.ClientAttemptId == req.ClientAttemptId && a.UserId == userId);
                if (existing is not null)
                {
                    var existingGrade = await ComputeGradeAsync(db, exercise, existing.Code, existing.Answer);
                    return Results.Ok(new
                    {
                        attemptId = existing.Id,
                        passed = existingGrade.Passed,
                        publicResults = existingGrade.PublicResults,
                        diagnostics = existingGrade.Diagnostics,
                        masteryChanges = Array.Empty<object>()
                    });
                }
            }

            var grade = await ComputeGradeAsync(db, exercise, req.Code ?? string.Empty, req.Answer ?? string.Empty);
            var attempt = new Attempt
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ExerciseId = id,
                LessonVersionId = exercise.LessonVersionId,
                Code = req.Code ?? string.Empty,
                Answer = req.Answer ?? string.Empty,
                Passed = grade.Passed,
                DiagnosticsJson = JsonSerializer.Serialize(grade.Diagnostics),
                DurationMs = 0,
                HintsUsed = req.HintsUsed ?? 0,
                SolutionRevealed = false,
                ClientAttemptId = string.IsNullOrEmpty(req.ClientAttemptId) ? null : req.ClientAttemptId
            };
            db.Attempts.Add(attempt);

            var draft = await db.Drafts.FirstOrDefaultAsync(d => d.UserId == userId && d.ExerciseId == id);
            if (draft is null)
            {
                db.Drafts.Add(new Draft
                {
                    Id = Guid.NewGuid(), UserId = userId, ExerciseId = id,
                    Code = attempt.Code, Revision = 1, UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            else
            {
                draft.Code = attempt.Code;
                draft.Revision++;
                draft.UpdatedAt = DateTimeOffset.UtcNow;
            }

            var masteryChanges = await UpdateProgressAsync(db, userId, id, grade.Passed, exercise);

            await db.SaveChangesAsync();

            return Results.Ok(new
            {
                attemptId = attempt.Id,
                passed = grade.Passed,
                publicResults = grade.PublicResults,
                diagnostics = grade.Diagnostics,
                masteryChanges
            });
        });

        api.MapPost("/exercises/{id}/hints/{level:int}", async (Guid id, int level, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();
            var hints = await db.Hints.Where(h => h.ExerciseId == id).OrderBy(h => h.Level).ToListAsync();
            if (level < 1 || level > hints.Count)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Hint level not available." });
            return Results.Ok(new { level, body = hints[level - 1].Body });
        });

        api.MapGet("/exercises/{id}/draft", async (Guid id, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var draft = await db.Drafts.FirstOrDefaultAsync(d => d.UserId == userId && d.ExerciseId == id);
            var exercise = await db.Exercises.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
            return Results.Ok(new
            {
                code = draft?.Code ?? exercise?.StarterCode ?? string.Empty,
                revision = draft?.Revision ?? 0
            });
        });

        api.MapPut("/exercises/{id}/draft", async (Guid id, DraftPutRequest req, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var draft = await db.Drafts.FirstOrDefaultAsync(d => d.UserId == userId && d.ExerciseId == id);
            if (draft is null)
            {
                if (req.ExpectedRevision.HasValue && req.ExpectedRevision.Value != 0)
                    return Results.Conflict(new Dictionary<string, string> { ["error"] = "Draft revision conflict." });
                db.Drafts.Add(new Draft
                {
                    Id = Guid.NewGuid(), UserId = userId, ExerciseId = id,
                    Code = req.Code ?? string.Empty, Revision = 1, UpdatedAt = DateTimeOffset.UtcNow
                });
                await db.SaveChangesAsync();
                return Results.Ok(new { code = req.Code ?? string.Empty, revision = 1 });
            }
            if (req.ExpectedRevision.HasValue && req.ExpectedRevision.Value != draft.Revision)
                return Results.Conflict(new Dictionary<string, string> { ["error"] = "Draft revision conflict.", ["revision"] = draft.Revision.ToString() });
            draft.Code = req.Code ?? string.Empty;
            draft.Revision++;
            draft.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { code = draft.Code, revision = draft.Revision });
        });

        api.MapGet("/progress", async (HttpContext ctx, UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var lessons = await db.LessonProgress.Where(l => l.UserId == userId).OrderBy(l => l.LastVisitedAt).ToListAsync();
            var skills = await db.SkillMasteries.Where(s => s.UserId == userId).OrderBy(s => s.SkillId).ToListAsync();
            var now = DateTimeOffset.UtcNow;
            var due = await db.ReviewItems.Where(r => r.UserId == userId && r.DueAt <= now).ToListAsync();
            var progress = new ProgressResponse(
                lessons.Select(l => (object)new { l.Id, Status = l.Status, Completed = l.CompletedAt != null }).ToList(),
                skills.Select(s => new MasteryDto(s.Id, s.SkillId.ToString(), s.Score, s.IndependentPasses, s.NextReviewAt)).ToList(),
                due.Select(r => new ReviewDto(r.Id, r.ExerciseId.ToString(), r.DueAt)).ToList());
            return Results.Ok(progress);
        });

        api.MapGet("/review/due", async (HttpContext ctx, UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var now = DateTimeOffset.UtcNow;
            var due = await db.ReviewItems.Where(r => r.UserId == userId && r.DueAt <= now)
                .OrderBy(r => r.DueAt).ToListAsync();
            return Results.Ok(due.Select(r => new ReviewDto(r.Id, r.ExerciseId.ToString(), r.DueAt)).ToList());
        });

        api.MapGet("/preferences", async (HttpContext ctx, UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var pref = await db.UserPreferences.FirstOrDefaultAsync(p => p.UserId == userId);
            if (pref is null)
            {
                pref = new UserPreference { UserId = userId };
                db.UserPreferences.Add(pref);
                await db.SaveChangesAsync();
            }
            return Results.Ok(new { pref.Theme, pref.EditorFontSize, pref.ReducedMotion });
        });

        api.MapPatch("/preferences", async (HttpContext ctx, UserManager<AppUser> userManager, AppDbContext db, PreferencesRequest req) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            var pref = await db.UserPreferences.FirstOrDefaultAsync(p => p.UserId == userId);
            if (pref is null)
            {
                pref = new UserPreference { UserId = userId };
                db.UserPreferences.Add(pref);
            }
            if (!string.IsNullOrEmpty(req.Theme)) pref.Theme = req.Theme;
            if (req.EditorFontSize.HasValue) pref.EditorFontSize = req.EditorFontSize.Value;
            if (req.ReducedMotion.HasValue) pref.ReducedMotion = req.ReducedMotion.Value;
            await db.SaveChangesAsync();
            return Results.Ok(new { pref.Theme, pref.EditorFontSize, pref.ReducedMotion });
        });
    }

    private static async Task<GradeOutcome> ComputeGradeAsync(
        AppDbContext db, Exercise exercise, string code, string answer)
    {
        var testCases = await db.TestCases.Where(t => t.ExerciseId == exercise.Id).OrderBy(t => t.Order).ToListAsync();
        if (testCases.Count == 0)
            return new GradeOutcome(false, new List<AssertionResult>(), new List<Diagnostic>());

        if (exercise.Type is "multiple-choice" or "fill" or "reorder")
        {
            var first = testCases[0];
            var result = Grader.GradeAnswer(exercise.Type, answer, first.AssertionJson);
            return new GradeOutcome(result.Passed, new List<AssertionResult> { result }, new List<Diagnostic>());
        }

        var cases = testCases.Select(t => new TestCaseSpec(t.Visibility, t.InputJson, t.AssertionJson, t.Order)).ToList();
        var grade = Grader.GradeCode(code, cases);
        return new GradeOutcome(grade.Passed, grade.PublicResults.ToList(), grade.Diagnostics.ToList());
    }

    private static async Task<List<MasteryDto>> UpdateProgressAsync(
        AppDbContext db, Guid userId, Guid exerciseId, bool passed, Exercise exercise)
    {
        var result = new List<MasteryDto>();
        var now = DateTimeOffset.UtcNow;

        // Lesson progress.
        var version = await db.LessonVersions.FirstOrDefaultAsync(v => v.Id == exercise.LessonVersionId);
        if (version is not null)
        {
            var lesson = await db.Lessons.FirstOrDefaultAsync(l => l.Id == version.LessonId);
            if (lesson is not null)
            {
                var progress = await db.LessonProgress.FirstOrDefaultAsync(p => p.UserId == userId && p.LessonId == lesson.Id);
                if (progress is null)
                {
                    progress = new LessonProgress
                    {
                        Id = Guid.NewGuid(), UserId = userId, LessonId = lesson.Id,
                        Status = "completed", CompletedAt = now, LastVisitedAt = now
                    };
                    db.LessonProgress.Add(progress);
                }
                else
                {
                    progress.LastVisitedAt = now;
                    if (passed && progress.Status != "completed")
                    {
                        progress.Status = "completed";
                        progress.CompletedAt = now;
                    }
                }
            }
        }

        // Skill mastery.
        var skills = await db.ExerciseSkills.Where(es => es.ExerciseId == exerciseId)
            .Select(es => es.Skill).ToListAsync();
        foreach (var skill in skills)
        {
            var mastery = await db.SkillMasteries.FirstOrDefaultAsync(m => m.UserId == userId && m.SkillId == skill.Id);
            bool isNew = mastery is null;
            if (isNew)
            {
                mastery = new SkillMastery
                {
                    Id = Guid.NewGuid(), UserId = userId, SkillId = skill.Id,
                    Score = 0, IndependentPasses = 0
                };
                db.SkillMasteries.Add(mastery);
            }
            int delta = passed ? (exercise.IsIndependent ? 15 : 5) : -5;
            mastery!.Score = Math.Clamp(mastery.Score + delta, 0, 100);
            if (passed && exercise.IsIndependent) mastery.IndependentPasses++;
            mastery.LastPracticedAt = now;
            mastery.NextReviewAt = now.AddDays(1);
            var review = await db.ReviewItems.FirstOrDefaultAsync(r => r.UserId == userId && r.SkillId == skill.Id);
            if (review is null)
            {
                db.ReviewItems.Add(new ReviewItem
                {
                    Id = Guid.NewGuid(), UserId = userId, SkillId = skill.Id,
                    ExerciseId = exerciseId, IntervalDays = 1, DueAt = now.AddDays(1)
                });
            }
            else
            {
                review.LastPassedAt = now;
                review.DueAt = now.AddDays(1);
            }
            result.Add(new MasteryDto(mastery.Id, skill.Slug, mastery.Score, mastery.IndependentPasses, mastery.NextReviewAt));
        }
        return result;
    }
}
