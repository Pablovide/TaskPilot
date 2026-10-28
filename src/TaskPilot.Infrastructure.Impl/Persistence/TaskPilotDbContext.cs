using Microsoft.EntityFrameworkCore;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence;

/// <summary>
/// Single DbContext of the installation. Entity mappings live in <c>Persistence/Configurations/&lt;Module&gt;</c>
/// and are discovered from the assembly; there are no DbSet properties, repositories use <c>Set&lt;T&gt;()</c>.
/// </summary>
public sealed class TaskPilotDbContext(DbContextOptions<TaskPilotDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.ApplyTaskPilotConventions();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TaskPilotDbContext).Assembly);
    }
}
