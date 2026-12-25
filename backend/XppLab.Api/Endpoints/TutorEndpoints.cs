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
        api.MapPost("/tutor/messages", async (HttpContext ctx, UserManager<AppUser> users,
            AppDbContext db, TutorMessageRequest request) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, users);
            if (userId == Guid.Empty) return ApiHelpers.Unauthenticated();
            if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 2000)
                return Results.BadRequest(new { error = "Enter a question of up to 2,000 characters." });

            Lesson? lesson = null;
            if (request.ExerciseId is Guid exerciseId)
            {
                lesson = await db.Exercises.AsNoTracking().Where(e => e.Id == exerciseId && e.LessonVersion.Status == "published")
                    .Select(e => e.LessonVersion.Lesson).FirstOrDefaultAsync();
                if (lesson is null) return Results.NotFound();
            }
            else if (request.LessonId is Guid lessonId)
            {
                lesson = await db.Lessons.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lessonId);
                if (lesson is null) return Results.NotFound();
            }
            var question = request.Message.ToLowerInvariant();
            var response = question.Contains("error") || question.Contains("compile") || question.Contains("syntax")
                ? "Run your code and inspect the first diagnostic. Check the indicated line for a missing semicolon, incorrectly spelled identifier, or mismatched type. What does the first diagnostic say?"
                : question.Contains("output") || question.Contains("trace") || question.Contains("loop")
                ? "Use Trace to follow the program one statement at a time. Write down each changed variable, then compare your predicted output with the actual output. Which step first differs from your prediction?"
                : question.Contains("hint") || question.Contains("solution") || question.Contains("answer")
                ? "Use Get a hint above to reveal the exercise's next recorded hint. Try applying that idea before moving to the next level."
                : "Break the task into inputs, operations and expected output. Write the smallest runnable statement, run it, and build from there. Which part can you already explain?";
            if (lesson is not null) response = $"**{lesson.Title}** — {lesson.Objective}\n\n{response}";
            // This local guide does not send questions or code to external providers.
            return Results.Ok(new { provider = "course-guide", hintLevel = 0, explanation = response, question = "What have you tried so far?" });
        }).RequireRateLimiting("execution");
    }
}
