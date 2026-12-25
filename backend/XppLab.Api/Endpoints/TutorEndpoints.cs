using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XppLab.Api;
using XppLab.Infrastructure;
using XppLab.Infrastructure.Entities;

namespace XppLab.Api.Endpoints;

public record TutorMessageRequest(string Message, Guid? LessonId, Guid? ExerciseId, bool UseAi = false, string? Code = null);

public static class TutorEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/tutor/status", (OpenAiTutor tutor) => Results.Ok(new { aiAvailable = tutor.Enabled }));
        api.MapPost("/tutor/messages", async (HttpContext ctx, UserManager<AppUser> users,
            AppDbContext db, TutorMessageRequest request, OpenAiTutor tutor) =>
        {
            var userId = ApiHelpers.CurrentUserId(ctx, users);
            if (userId == Guid.Empty) return ApiHelpers.Unauthenticated();
            if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 2000)
                return Results.BadRequest(new { error = "Enter a question of up to 2,000 characters." });

            Lesson? lesson = null;
            string exercisePrompt = "";
            if (request.ExerciseId is Guid exerciseId)
            {
                lesson = await db.Exercises.AsNoTracking().Where(e => e.Id == exerciseId && e.LessonVersion.Status == "published")
                    .Select(e => e.LessonVersion.Lesson).FirstOrDefaultAsync();
                if (lesson is null) return Results.NotFound();
                exercisePrompt = await db.Exercises.AsNoTracking().Where(e => e.Id == exerciseId).Select(e => e.Prompt).FirstAsync();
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
            if (request.UseAi && tutor.Enabled)
            {
                var ai = await tutor.AskAsync(request.Message, lesson is null ? "" : lesson.Title + "\n" + lesson.Objective,
                    exercisePrompt, request.Code ?? "", ctx.RequestAborted);
                if (!string.IsNullOrWhiteSpace(ai))
                    return Results.Ok(new { provider = "openai", hintLevel = 0, explanation = ai, question = "What have you tried so far?" });
                response = "AI tutor is temporarily unavailable; here is the local guide.\n\n" + response;
            }
            // No provider receives any question or source code unless the learner opts in.
            return Results.Ok(new { provider = "course-guide", hintLevel = 0, explanation = response, question = "What have you tried so far?" });
        }).RequireRateLimiting("tutor");
    }
}
