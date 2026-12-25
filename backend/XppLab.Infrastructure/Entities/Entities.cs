using Microsoft.AspNetCore.Identity;

namespace XppLab.Infrastructure.Entities;

public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string TimeZoneId { get; set; } = "UTC";
    public bool TutorConsent { get; set; }
}

public sealed class UserPreference
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string Theme { get; set; } = "system";
    public int EditorFontSize { get; set; } = 14;
    public bool ReducedMotion { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Module
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Order { get; set; }
    public string PrerequisiteIdsJson { get; set; } = "[]";
    public string ObjectivesJson { get; set; } = "[]";
    public ICollection<Lesson> Lessons { get; set; } = new List<Lesson>();
}

public sealed class Skill
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public Guid ModuleId { get; set; }
    public Module Module { get; set; } = null!;
}

public sealed class Lesson
{
    public Guid Id { get; set; }
    public Guid ModuleId { get; set; }
    public Module Module { get; set; } = null!;
    public string Slug { get; set; } = string.Empty;
    public int Order { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Objective { get; set; } = string.Empty;
    public int EstimatedMinutes { get; set; } = 8;
    public string PrerequisitesJson { get; set; } = "[]";
    public string TheoryMarkdown { get; set; } = string.Empty;
    public string ExampleCode { get; set; } = string.Empty;
    public string Compatibility { get; set; } = "supported";
    public string SkillsJson { get; set; } = "[]";
    public Guid? PublishedVersionId { get; set; }
    public ICollection<LessonVersion> Versions { get; set; } = new List<LessonVersion>();
}

public sealed class LessonVersion
{
    public Guid Id { get; set; }
    public Guid LessonId { get; set; }
    public Lesson Lesson { get; set; } = null!;
    public int Version { get; set; }
    public string BodyMarkdown { get; set; } = string.Empty;
    public string Status { get; set; } = "published";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<Exercise> Exercises { get; set; } = new List<Exercise>();
}

public sealed class Exercise
{
    public Guid Id { get; set; }
    public Guid LessonVersionId { get; set; }
    public LessonVersion LessonVersion { get; set; } = null!;
    public string Slug { get; set; } = string.Empty;
    public string Type { get; set; } = "code";
    public string Difficulty { get; set; } = "beginner";
    public int Order { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public string StarterCode { get; set; } = string.Empty;
    public string SolutionCode { get; set; } = string.Empty;
    public string ConfigJson { get; set; } = "{}";
    public ICollection<TestCase> TestCases { get; set; } = new List<TestCase>();
    public ICollection<Hint> Hints { get; set; } = new List<Hint>();
    public ICollection<ExerciseSkill> Skills { get; set; } = new List<ExerciseSkill>();
    public bool IsIndependent { get; set; }
    public bool IsChallenge { get; set; }
    public bool IsMandatory { get; set; } = true;
}

public sealed class ExerciseSkill
{
    public Guid ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public Guid SkillId { get; set; }
    public Skill Skill { get; set; } = null!;
}

public sealed class TestCase
{
    public Guid Id { get; set; }
    public Guid ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public string Visibility { get; set; } = "public";
    public string InputJson { get; set; } = "{}";
    public string AssertionJson { get; set; } = "{}";
    public int Order { get; set; }
}

public sealed class Hint
{
    public Guid Id { get; set; }
    public Guid ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public int Level { get; set; }
    public string Body { get; set; } = string.Empty;
}

public sealed class Attempt
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ExerciseId { get; set; }
    public Guid LessonVersionId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public bool Passed { get; set; }
    public string DiagnosticsJson { get; set; } = "[]";
    public int DurationMs { get; set; }
    public int HintsUsed { get; set; }
    public bool SolutionRevealed { get; set; }
    public string? ClientAttemptId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Draft
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ExerciseId { get; set; }
    public string Code { get; set; } = string.Empty;
    public int Revision { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LessonProgress
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid LessonId { get; set; }
    public string Status { get; set; } = "in_progress";
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset LastVisitedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SkillMastery
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid SkillId { get; set; }
    public int Score { get; set; }
    public int IndependentPasses { get; set; }
    public DateTimeOffset? LastPracticedAt { get; set; }
    public DateTimeOffset? NextReviewAt { get; set; }
}

public sealed class ReviewItem
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ExerciseId { get; set; }
    public Guid SkillId { get; set; }
    public int IntervalDays { get; set; } = 1;
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? LastPassedAt { get; set; }
}

public sealed class Project
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Order { get; set; }
    public string Difficulty { get; set; } = "intermediate";
    public string RubricJson { get; set; } = "[]";
    public ICollection<ProjectMilestone> Milestones { get; set; } = new List<ProjectMilestone>();
}

public sealed class ProjectMilestone
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int Order { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string AcceptanceJson { get; set; } = "{}";
}

public sealed class ProjectSubmission
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ProjectId { get; set; }
    public Guid MilestoneId { get; set; }
    public string Code { get; set; } = string.Empty;
    public bool Passed { get; set; }
    public string DiagnosticsJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SandboxDataset
{
    public Guid Id { get; set; }
    public string Version { get; set; } = string.Empty;
    public string FixtureJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TutorSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid? LessonId { get; set; }
    public Guid? ExerciseId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }
    public ICollection<TutorMessage> Messages { get; set; } = new List<TutorMessage>();
}

public sealed class TutorMessage
{
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public TutorSession Session { get; set; } = null!;
    public string Role { get; set; } = "user";
    public string Content { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReferenceEntry
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Syntax { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool Supported { get; set; }
    public string Notes { get; set; } = string.Empty;
    public int Order { get; set; }
}

// The server records the maximum hint level revealed per learner/exercise.
public sealed class HintUsage
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid ExerciseId { get; set; }
    public int Level { get; set; }
}
