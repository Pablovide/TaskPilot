using System.Globalization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Infrastructure.Git.Files;

namespace TaskPilot.Worker;

/// <summary>
/// The Worker's agent runtime wiring (C9, ADR 0116): binds and validates the <c>Agents:*</c> configuration
/// (<c>Agents__RunTimeoutSeconds</c>, <c>Agents__HeartbeatSeconds</c>, <c>Agents__CancellationPollSeconds</c>,
/// <c>Agents__ProviderRetryDelaysSeconds</c> (comma separated, e.g. <c>2,8</c>), <c>Agents__Sweep__IntervalSeconds</c>,
/// <c>Agents__Sweep__QueuedOlderThanSeconds</c>, <c>Agents__Sweep__HeartbeatTimeoutSeconds</c>, <c>Agents__Analyst__*</c>, <c>Agents__Pipeline__*</c>, <c>Agents__Memory__Share</c>),
/// registers the runtime, the sweeper and the deliveries (the <c>IAgentRunLog</c> adapter comes from AddInfrastructure). An invalid value stops the Worker at start-up with every problem listed.
/// </summary>
public static class AgentWorkerServiceCollectionExtensions
{
    public const string SectionName = "Agents";

    public static IServiceCollection AddAgentWorker(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(SectionName);
        var runtime = BindRuntime(section);
        var sweep = BindSweep(section.GetSection("Sweep"));
        var analyst = BindAnalyst(section.GetSection("Analyst"));
        var pipeline = section.GetSection("Pipeline").Get<PipelineOptions>() ?? PipelineOptions.Default;
        var problems = runtime.Validate().Select(p => $"Agents: {p}")
            .Concat(sweep.Validate().Select(p => $"Agents:Sweep: {p}"))
            .Concat(analyst.Validate().Select(p => $"Agents:Analyst: {p}"))
            .Concat(pipeline.Validate().Select(p => $"Agents:Pipeline: {p}"))
            .Concat(runtime.ValidateAgainst(sweep).Select(p => $"Agents: {p}"))
            .ToList();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("Invalid agent configuration: " + string.Join(" ", problems));
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(runtime);
        services.AddSingleton(sweep);
        // DECISION: TryAdd, so a registration by the analyst module (WS2) or the Api (WS3, MaxRounds) wins without a duplicate.
        services.TryAddSingleton(analyst);
        services.TryAddSingleton(pipeline);
        services.AddAgentRuntime();
        services.AddRepositoryFileReader();
        services.AddHostedService<AgentRunSweeper>();
        // ADR 0168: deliveries. The writer, the change builder and the pull request client come from their own modules.
        services.AddAgentDeliveryWorker();
        services.AddHostedService<AgentDeliveryConsumer>();
        services.AddHostedService<AgentDeliverySweeper>();
        return services;
    }

    internal static AgentRuntimeOptions BindRuntime(IConfigurationSection section) => new()
    {
        RunTimeout = Seconds(section, "RunTimeoutSeconds") ?? AgentRuntimeOptions.DefaultRunTimeout,
        Heartbeat = Seconds(section, "HeartbeatSeconds") ?? AgentRuntimeOptions.DefaultHeartbeat,
        CancellationPoll = Seconds(section, "CancellationPollSeconds") ?? AgentRuntimeOptions.DefaultCancellationPoll,
        ProviderRetryDelays = SecondsList(section, "ProviderRetryDelaysSeconds") ?? AgentRuntimeOptions.DefaultProviderRetryDelays,
        MemoryShare = section.GetSection("Memory").GetValue<double?>("Share") ?? AgentRuntimeOptions.DefaultMemoryShare,
    };

    internal static AgentRunSweepOptions BindSweep(IConfigurationSection section) => new(
        Seconds(section, "IntervalSeconds") ?? AgentRunSweepOptions.DefaultInterval,
        Seconds(section, "QueuedOlderThanSeconds") ?? AgentRunSweepOptions.DefaultQueuedOlderThan,
        Seconds(section, "HeartbeatTimeoutSeconds") ?? AgentRunSweepOptions.DefaultHeartbeatTimeout);

    internal static AnalystOptions BindAnalyst(IConfigurationSection section) => new()
    {
        Temperature = section.GetValue<float?>("Temperature") ?? AnalystOptions.DefaultTemperature,
        MaxOutputTokens = section.GetValue<int?>("MaxOutputTokens") ?? AnalystOptions.DefaultMaxOutputTokens,
        MaxQuestionsPerRound = section.GetValue<int?>("MaxQuestionsPerRound") ?? AnalystOptions.DefaultMaxQuestionsPerRound,
        MaxRounds = section.GetValue<int?>("MaxRounds") ?? AnalystOptions.DefaultMaxRounds,
        MaxManualRounds = section.GetValue<int?>("MaxManualRounds") ?? AnalystOptions.DefaultMaxManualRounds,
        RepositoryContextShare = section.GetValue<double?>("RepositoryContextShare") ?? AnalystOptions.DefaultRepositoryContextShare,
    };

    private static TimeSpan? Seconds(IConfigurationSection section, string key) =>
        section.GetValue<double?>(key) is { } seconds ? TimeSpan.FromSeconds(seconds) : null;

    private static TimeSpan[]? SecondsList(IConfigurationSection section, string key)
    {
        var text = section[key];
        if (string.IsNullOrWhiteSpace(text))
        {
            // An array form (Agents:ProviderRetryDelaysSeconds:0, :1, ...) is accepted too.
            var items = section.GetSection(key).GetChildren().Select(c => c.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            return items.Count == 0 ? null : [.. items.Select(v => Parse(v!, key))];
        }

        return [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(v => Parse(v, key))];
    }

    private static TimeSpan Parse(string value, string key) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(seconds)
            : throw new InvalidOperationException($"Invalid agent configuration: Agents:{key} must be numbers of seconds.");
}
