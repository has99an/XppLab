using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace XppLab.Infrastructure;

/// <summary>
/// Design-time factory so EF tooling (migrations, scaffolding) can create the
/// context from the local development connection string.
/// </summary>
public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseNpgsql(Environment.GetEnvironmentVariable("Xpplab__ConnectionString") ?? "Host=localhost;Port=5433;Database=xpplab;Username=xpplab;Password=xpplab_dev_local");
        return new AppDbContext(optionsBuilder.Options);
    }
}
