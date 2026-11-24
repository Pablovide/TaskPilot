namespace TaskPilot.Infrastructure.Seeding;

public interface IDemoDataSeeder
{
    /// <summary>Creates the demo team, projects and tasks once. Idempotent.</summary>
    Task<DemoSeedOutcome> SeedAsync(string adminEmail, string memberPassword, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an Ollama AI provider configuration (task 3.5a, O6) when none exists; never overwrites one. Returns true when it created it.
    /// </summary>
    Task<bool> SeedOllamaProviderAsync(string adminEmail, string model, Uri endpoint, CancellationToken cancellationToken = default);
}
