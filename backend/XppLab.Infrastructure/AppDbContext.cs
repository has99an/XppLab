using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using XppLab.Infrastructure.Entities;

namespace XppLab.Infrastructure;

public sealed class AppDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();
    public DbSet<Module> Modules => Set<Module>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LessonVersion> LessonVersions => Set<LessonVersion>();
    public DbSet<Exercise> Exercises => Set<Exercise>();
    public DbSet<ExerciseSkill> ExerciseSkills => Set<ExerciseSkill>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<Hint> Hints => Set<Hint>();
    public DbSet<HintUsage> HintUsages => Set<HintUsage>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<Draft> Drafts => Set<Draft>();
    public DbSet<LessonProgress> LessonProgress => Set<LessonProgress>();
    public DbSet<SkillMastery> SkillMasteries => Set<SkillMastery>();
    public DbSet<ReviewItem> ReviewItems => Set<ReviewItem>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();
    public DbSet<ProjectSubmission> ProjectSubmissions => Set<ProjectSubmission>();
    public DbSet<SandboxDataset> SandboxDatasets => Set<SandboxDataset>();
    public DbSet<TutorSession> TutorSessions => Set<TutorSession>();
    public DbSet<TutorMessage> TutorMessages => Set<TutorMessage>();
    public DbSet<ReferenceEntry> ReferenceEntries => Set<ReferenceEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<UserPreference>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithOne().HasForeignKey<UserPreference>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Module>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.Order);
        });
        builder.Entity<Skill>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasOne(x => x.Module).WithMany().HasForeignKey(x => x.ModuleId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Lesson>(e =>
        {
            e.HasIndex(x => new { x.ModuleId, x.Slug }).IsUnique();
            e.HasIndex(x => new { x.ModuleId, x.Order });
            e.HasOne(x => x.Module).WithMany(m => m.Lessons).HasForeignKey(x => x.ModuleId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<LessonVersion>(e =>
        {
            e.HasIndex(x => new { x.LessonId, x.Version }).IsUnique();
            e.HasOne(x => x.Lesson).WithMany(l => l.Versions).HasForeignKey(x => x.LessonId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Exercise>(e =>
        {
            e.HasIndex(x => new { x.LessonVersionId, x.Slug }).IsUnique();
            e.HasIndex(x => x.Type);
            e.HasOne(x => x.LessonVersion).WithMany(v => v.Exercises).HasForeignKey(x => x.LessonVersionId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExerciseSkill>(e =>
        {
            e.HasKey(x => new { x.ExerciseId, x.SkillId });
            e.HasOne(x => x.Exercise).WithMany(x => x.Skills).HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<TestCase>(e =>
        {
            e.HasOne(x => x.Exercise).WithMany(x => x.TestCases).HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ExerciseId, x.Order });
        });
        builder.Entity<Hint>(e =>
        {
            e.HasOne(x => x.Exercise).WithMany(x => x.Hints).HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ExerciseId, x.Level }).IsUnique();
        });
        builder.Entity<HintUsage>(e =>
        {
            e.HasKey(x => new { x.UserId, x.ExerciseId });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Attempt>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.ClientAttemptId }).IsUnique().HasFilter("\"ClientAttemptId\" IS NOT NULL");
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Draft>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.ExerciseId }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<LessonProgress>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.LessonId }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<SkillMastery>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.SkillId }).IsUnique();
            e.HasIndex(x => x.NextReviewAt);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ReviewItem>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.DueAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Project>(e => { e.HasIndex(x => x.Slug).IsUnique(); e.HasIndex(x => x.Order); });
        builder.Entity<ProjectMilestone>(e =>
        {
            e.HasIndex(x => new { x.ProjectId, x.Order });
            e.HasOne(x => x.Project).WithMany(p => p.Milestones).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ProjectSubmission>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<SandboxDataset>(e => e.HasIndex(x => x.Version).IsUnique());
        builder.Entity<TutorSession>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<TutorMessage>(e =>
            e.HasOne(x => x.Session).WithMany(s => s.Messages).HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade));
        builder.Entity<ReferenceEntry>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.Category);
        });
    }
}
