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

            if ((req.Code?.Length ?? 0) > ExecutionBudget.MaxCodeLength || (req.Answer?.Length ?? 0) > 4096 ||
                (req.ClientAttemptId?.Length ?? 0) > 128) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            await LockLearner(db, userId);
            var exercise = await db.Exercises.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id && e.LessonVersion.Status == "published");
            if (exercise is null)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Exercise not found." });

            if (!string.IsNullOrEmpty(req.ClientAttemptId))
            {
                var existing = await db.Attempts.FirstOrDefaultAsync(a => a.ClientAttemptId == req.ClientAttemptId && a.UserId == userId);
                if (existing is not null)
                {
                    if (existing.ExerciseId != id || existing.Code != (req.Code ?? "") || existing.Answer != (req.Answer ?? ""))
                        return Results.Conflict(new { error = "Attempt identifier already used for a different submission." });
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

            var started = System.Diagnostics.Stopwatch.StartNew();
            var grade = await ComputeGradeAsync(db, exercise, req.Code ?? string.Empty, req.Answer ?? string.Empty);
            var hintLevel = await db.HintUsages.Where(h => h.UserId == userId && h.ExerciseId == id)
                .Select(h => h.Level).FirstOrDefaultAsync();
            var hintCount = await db.Hints.CountAsync(h => h.ExerciseId == id);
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
                DurationMs = (int)started.ElapsedMilliseconds,
                HintsUsed = hintLevel,
                SolutionRevealed = hintCount > 0 && hintLevel >= hintCount,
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

            var masteryChanges = await UpdateProgressAsync(db, userId, attempt, exercise);

            await db.SaveChangesAsync();
            await transaction.CommitAsync(ctx.RequestAborted);

            return Results.Ok(new
            {
                attemptId = attempt.Id,
                passed = grade.Passed,
                publicResults = grade.PublicResults,
                diagnostics = grade.Diagnostics,
                masteryChanges
            });
        }).RequireRateLimiting("execution");

        api.MapPost("/exercises/{id}/hints/{level:int}", async (Guid id, int level, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();
            var hints = await db.Hints.Where(h => h.ExerciseId == id).OrderBy(h => h.Level).ToListAsync();
            if (level < 1 || level > hints.Count)
                return Results.NotFound(new Dictionary<string, string> { ["error"] = "Hint level not available." });
            await using var transaction = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            await LockLearner(db, userId);
            var usage = await db.HintUsages.FindAsync(userId, id);
            if (usage is null)
            {
                usage = new HintUsage { UserId = userId, ExerciseId = id };
                db.HintUsages.Add(usage);
            }
            if (level > usage.Level + 1) return Results.BadRequest(new { error = "Reveal hints in order." });
            usage.Level = Math.Max(usage.Level, level);
            await db.SaveChangesAsync();
            await transaction.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { level, body = hints[level - 1].Body });
        });

        api.MapGet("/exercises/{id}/draft", async (Guid id, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            if (!await db.Exercises.AnyAsync(e => e.Id == id)) return Results.NotFound();
            var draft = await db.Drafts.FirstOrDefaultAsync(d => d.UserId == userId && d.ExerciseId == id);
            var exercise = await db.Exercises.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
            return Results.Ok(new
            {
                code = draft?.Code ?? exercise?.StarterCode ?? string.Empty,
                revision = draft?.Revision ?? 0,
                hintLevel = await db.HintUsages.Where(h => h.UserId == userId && h.ExerciseId == id).Select(h => h.Level).FirstOrDefaultAsync()
            });
        });

        api.MapPut("/exercises/{id}/draft", async (Guid id, DraftPutRequest req, HttpContext ctx,
            UserManager<AppUser> userManager, AppDbContext db) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, userManager);
                if (userId == Guid.Empty)
                    return ApiHelpers.Unauthenticated();

            if ((req.Code?.Length ?? 0) > ExecutionBudget.MaxCodeLength) return Results.BadRequest();
            if (!await db.Exercises.AnyAsync(e => e.Id == id)) return Results.NotFound();
            await using var transaction = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            await LockLearner(db, userId);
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
                await transaction.CommitAsync(ctx.RequestAborted);
                return Results.Ok(new { code = req.Code ?? string.Empty, revision = 1 });
            }
            if (req.ExpectedRevision.HasValue && req.ExpectedRevision.Value != draft.Revision)
                return Results.Conflict(new Dictionary<string, string> { ["error"] = "Draft revision conflict.", ["revision"] = draft.Revision.ToString() });
            draft.Code = req.Code ?? string.Empty;
            draft.Revision++;
            draft.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            await transaction.CommitAsync(ctx.RequestAborted);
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
            var skillNames = await db.Skills.ToDictionaryAsync(s => s.Id, s => s.Slug);
            var progress = new ProgressResponse(
                lessons.Select(l => (object)new { l.LessonId, Status = l.Status, Completed = l.CompletedAt != null, l.LastVisitedAt }).ToList(),
                skills.Select(s => new MasteryDto(s.SkillId, skillNames.GetValueOrDefault(s.SkillId, ""), s.Score, s.IndependentPasses, s.NextReviewAt)).ToList(),
                due.Select(r => new ReviewDto(r.Id, r.ExerciseId.ToString(), r.DueAt)).ToList());
            var passedExerciseIds = await db.Attempts.Where(a => a.UserId == userId && a.Passed).Select(a => a.ExerciseId).Distinct().ToListAsync();
            var recent = await db.Attempts.Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAt).Take(20)
                .Select(a => new { a.ExerciseId, a.Passed, a.CreatedAt, a.HintsUsed }).ToListAsync();
            return Results.Ok(new { progress.Lessons, progress.Skills, progress.DueReviews, passedExerciseIds, RecentAttempts = recent });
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
            if (req.Theme is not null && req.Theme is not ("light" or "dark" or "system")) return Results.BadRequest(new { error = "Invalid theme." });
            if (req.EditorFontSize is < 12 or > 24) return Results.BadRequest(new { error = "Editor font size must be 12–24." });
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

        if (exercise.Type is "multiple-choice" or "fill" or "reorder" or "predict")
        {
            var first = testCases[0];
            var result = Grader.GradeAnswer(exercise.Type, answer, first.AssertionJson);
            return new GradeOutcome(result.Passed, new List<AssertionResult> { result with { Expected = null } }, new List<Diagnostic>());
        }

        var cases = testCases.Select(t => new TestCaseSpec(t.Visibility, t.InputJson, t.AssertionJson, t.Order)).ToList();
        var grade = Grader.GradeCode(code, cases);
        return new GradeOutcome(grade.Passed, grade.PublicResults.ToList(), grade.Diagnostics.ToList());
    }

    private static async Task LockLearner(AppDbContext db, Guid userId)
    {
        var key = BitConverter.ToInt64(userId.ToByteArray());
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})");
    }

    private static async Task<List<MasteryDto>> UpdateProgressAsync(AppDbContext db, Guid userId, Attempt attempt, Exercise exercise)
    {
        var result = new List<MasteryDto>();
        var now = DateTimeOffset.UtcNow;
        var version = await db.LessonVersions.SingleAsync(v => v.Id == exercise.LessonVersionId);
        var required = await db.Exercises.Where(e => e.LessonVersionId == version.Id && e.IsMandatory).Select(e => e.Id).ToListAsync();
        var passedIds = await db.Attempts.Where(a => a.UserId == userId && a.LessonVersionId == version.Id && a.Passed)
            .Select(a => a.ExerciseId).Distinct().ToListAsync();
        if (attempt.Passed) passedIds.Add(exercise.Id);
        var completed = required.Count > 0 && required.All(passedIds.Contains);
        var progress = await db.LessonProgress.FirstOrDefaultAsync(p => p.UserId == userId && p.LessonId == version.LessonId);
        if (progress is null)
        {
            progress = new LessonProgress { Id = Guid.NewGuid(), UserId = userId, LessonId = version.LessonId };
            db.LessonProgress.Add(progress);
        }
        progress.LastVisitedAt = now;
        if (completed) { progress.Status = "completed"; progress.CompletedAt ??= now; }
        var skills = await db.ExerciseSkills.Where(es => es.ExerciseId == exercise.Id).Select(es => es.Skill).ToListAsync();
        var independent = attempt.Passed && exercise.IsIndependent && attempt.HintsUsed == 0 && !attempt.SolutionRevealed;
        var previousPass = await db.Attempts.AnyAsync(a => a.UserId == userId && a.ExerciseId == exercise.Id && a.Passed);
        var previousIndependent = await db.Attempts.AnyAsync(a => a.UserId == userId && a.ExerciseId == exercise.Id &&
            a.Passed && a.HintsUsed == 0 && !a.SolutionRevealed);
        foreach (var skill in skills)
        {
            var mastery = await db.SkillMasteries.FirstOrDefaultAsync(m => m.UserId == userId && m.SkillId == skill.Id);
            if (mastery is null)
            {
                mastery = new SkillMastery { Id = Guid.NewGuid(), UserId = userId, SkillId = skill.Id };
                db.SkillMasteries.Add(mastery);
            }
            int delta = !attempt.Passed ? -5 : attempt.SolutionRevealed ? 0 : independent ? (previousIndependent ? 0 : 15) : previousPass ? 0 : 5;
            mastery.Score = Math.Clamp(mastery.Score + delta, 0, 100);
            if (independent && !previousIndependent) mastery.IndependentPasses++;
            mastery.LastPracticedAt = now;
            var review = await db.ReviewItems.FirstOrDefaultAsync(r => r.UserId == userId && r.SkillId == skill.Id);
            if (review is null)
            {
                review = new ReviewItem { Id = Guid.NewGuid(), UserId = userId, SkillId = skill.Id, ExerciseId = exercise.Id };
                db.ReviewItems.Add(review);
            }
            else if (!independent) review.IntervalDays = 1;
            else if (review.DueAt <= now)
                review.IntervalDays = review.IntervalDays switch { <= 1 => 3, <= 3 => 7, <= 7 => 14, _ => 30 };
            review.ExerciseId = exercise.Id;
            if (attempt.Passed) review.LastPassedAt = now;
            review.DueAt = now.AddDays(review.IntervalDays);
            mastery.NextReviewAt = review.DueAt;
            result.Add(new MasteryDto(skill.Id, skill.Slug, mastery.Score, mastery.IndependentPasses, mastery.NextReviewAt));
        }
        return result;
    }
}
