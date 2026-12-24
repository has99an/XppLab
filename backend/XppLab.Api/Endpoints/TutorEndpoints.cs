using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XppLab.Api;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public record TutorMessageRequest(string Message, Guid? LessonId, Guid? ExerciseId);

public static class TutorEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapPost("/tutor/messages", async (HttpContext ctx, UserManager<AppUser> userManager,
            AppDbContext db, TutorMessageRequest req) =>
        {
            if (ApiHelpers.CurrentUserId(ctx, userManager) == Guid.Empty)
                return ApiHelpers.Unauthenticated();
            var user = await userManager.GetUserAsync(ctx.User);
            if (user is null)
                return ApiHelpers.Unauthenticated();

            string response;
            if (req.ExerciseId.HasValue)
            {
                var exercise = await db.Exercises.AsNoTracking().FirstOrDefaultAsync(e => e.Id == req.ExerciseId);
                if (exercise is not null)
                {
                    var hints = await db.Hints.Where(h => h.ExerciseId == exercise.Id).OrderBy(h => h.Level).ToListAsync();
                    response = hints.Count > 0 ? hints[0].Body : "Ask what you have already tried before asking for the solution.";
                }
                else
                {
                    response = "I could not find that exercise. Describe the task instead.";
                }
            }
            else if (req.LessonId.HasValue)
            {
                var lesson = await db.Lessons.AsNoTracking().FirstOrDefaultAsync(l => l.Id == req.LessonId);
                if (lesson is not null)
                {
                    var lines = lesson.TheoryMarkdown.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    response = lines.Length > 0 ? lines[0] : "Read the lesson objective first.";
                }
                else
                {
                    response = "I could not find that lesson.";
                }
            }
            else
            {
                response = "Ask about the current lesson or exercise, or describe what you are stuck on.";
            }

            var session = await db.TutorSessions.FirstOrDefaultAsync(s => s.UserId == user.Id);
            if (session is null)
            {
                session = new TutorSession
                {
                    Id = Guid.NewGuid(), UserId = user.Id,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                db.TutorSessions.Add(session);
            }
            db.TutorMessages.Add(new TutorMessage
            {
                Id = Guid.NewGuid(), SessionId = session.Id, Role = "assistant", Content = response,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();

            return Results.Ok(new { hintLevel = 1, explanation = response, question = response });
        });
    }
}
