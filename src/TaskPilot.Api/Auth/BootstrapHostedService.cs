using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Infrastructure.Seeding;

namespace TaskPilot.Api.Auth;

/// <summary>
/// Creates the bootstrap administrator, then the demo data, once the schema exists. Runs in the background so the host
/// serves /health while the database is still starting; gives up after a bounded number of attempts and never crashes the host.
/// </summary>
public sealed partial class BootstrapHostedService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<BootstrapHostedService> logger) : BackgroundService
{
    public const int MaxAttempts = 12;

    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(2);
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                AttemptFailed(exception, attempt, MaxAttempts, delay.TotalSeconds);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxDelay.Ticks));
        }

        GaveUp(MaxAttempts);
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var email = configuration["Admin:Email"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            AdminNotConfigured();
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var admins = scope.ServiceProvider.GetRequiredService<BootstrapAdminService>();
        var result = await admins.EnsureAdminAsync(email, password, clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure)
        {
            // A configuration problem, not a transient one: retrying cannot help, so do not throw.
            AdminNotCreated(result.Error.Code);
            return;
        }

        if (result.Value == BootstrapAdminOutcome.Created)
        {
            AdminCreated(email);
        }

        if (!configuration.GetValue<bool>("Seed:DemoData"))
        {
            return;
        }

        var seeder = scope.ServiceProvider.GetRequiredService<IDemoDataSeeder>();
        // DECISION: demo members share the demo password (Seed:DemoPassword, default the administrator password).
        var outcome = await seeder.SeedAsync(email, configuration["Seed:DemoPassword"] ?? password, cancellationToken);
        DemoSeeded(outcome);

        // Task 3.5a (O6, C13): Seed:AiProvider=ollama creates an Ollama provider config for the compose `ollama` service with
        // OLLAMA_MODEL (default qwen2.5:3b). Off by default; never overwrites an existing configuration.
        if (string.Equals(configuration["Seed:AiProvider"], "ollama", StringComparison.OrdinalIgnoreCase))
        {
            var model = configuration["OLLAMA_MODEL"] is { Length: > 0 } configured ? configured : DefaultSeedOllamaModel;
            var created = await seeder.SeedOllamaProviderAsync(email, model, SeedOllamaEndpoint, cancellationToken);
            AiProviderSeeded(created, model);
        }
    }

    private const string DefaultSeedOllamaModel = "qwen2.5:3b";

    private static readonly Uri SeedOllamaEndpoint = new("http://ollama:11434");

    [LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "AI provider seed (Ollama, model {Model}): created {Created}")]
    private partial void AiProviderSeeded(bool created, string model);

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Bootstrap attempt {Attempt}/{Max} failed (database not ready?); retrying in {DelaySeconds}s")]
    private partial void AttemptFailed(Exception exception, int attempt, int max, double delaySeconds);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Bootstrap gave up after {Max} attempts; no administrator or demo data was created")]
    private partial void GaveUp(int max);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Admin:Email or Admin:Password is not set; the bootstrap administrator is skipped")]
    private partial void AdminNotConfigured();

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Bootstrap administrator not created: {Code}")]
    private partial void AdminNotCreated(string code);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Bootstrap administrator {Email} created; change its password after the first sign-in")]
    private partial void AdminCreated(string email);

    [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "Demo data seed: {Outcome}")]
    private partial void DemoSeeded(DemoSeedOutcome outcome);
}
