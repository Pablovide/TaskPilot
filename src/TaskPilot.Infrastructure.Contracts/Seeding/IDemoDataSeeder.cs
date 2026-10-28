namespace TaskPilot.Infrastructure.Seeding;

public interface IDemoDataSeeder
{
    /// <summary>Creates the demo team, projects and tasks once. Idempotent.</summary>
    Task<DemoSeedOutcome> SeedAsync(string adminEmail, string memberPassword, CancellationToken cancellationToken = default);
}
