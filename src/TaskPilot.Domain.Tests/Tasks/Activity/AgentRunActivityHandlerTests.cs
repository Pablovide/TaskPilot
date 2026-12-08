using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tests.Agents.Providers;
using TaskPilot.Domain.Tests.Agents.Runtime;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>R6, C16: the AgentRunQueued / AgentRunStarted / AgentRunFinished entries, their actors and exact data, and the
/// model, token and cost columns of the finished entry.</summary>
public class AgentRunActivityHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeActivityEntryRepository _activity = new();
    private readonly RuntimeStore _store = new();
    private readonly FakeAgentRunRepository _runs;
    private readonly FakeAiProviderRepository _providers = new();
    private readonly FakePricing _pricing = new();
    private readonly UserId _human = UserId.New();

    public AgentRunActivityHandlerTests()
    {
        _runs = new FakeAgentRunRepository(_store, new RunTracking());
    }

    private AgentRunFinishedActivityHandler Finished() => new(_activity, _runs, _providers, _pricing, new TaskPilot.Domain.Agents.Choreography.PipelineFollowUps());

    private AgentRun Queue()
    {
        var run = AgentRun.Queue(TaskItemId.New(), AgentRunKind.Analyst, 5_000, RunLimits.Default, Actor.Human(_human), At).Value;
        _store.Runs[run.Id] = run;
        return run;
    }

    private static TEvent Last<TEvent>(AgentRun run) => run.DomainEvents.OfType<TEvent>().Last();

    private static AiProviderConfig Commercial() => AiProviderConfig.Configure(
        ProviderKind.Commercial, "gpt-x", null, EncryptedSecret.Create("enc").Value, 100_000, UserId.New(), Role.Admin, At).Value;

    private AgentRun FinishedRun()
    {
        var run = Queue();
        Assert.True(run.Start(At.AddSeconds(5)).IsSuccess);
        Assert.True(run.RecordPromptTemplate("analyst.v1").IsSuccess);
        Assert.True(run.AddUsage(TokenUsage.Create(1200, 300).Value, "qwen2.5:3b", At.AddSeconds(20)).IsSuccess);
        Assert.True(run.Succeed(null, At.AddSeconds(47.5)).IsSuccess);
        return run;
    }

    [Fact]
    public async Task QueuedEntryWithHumanActor()
    {
        var run = Queue();

        var result = await new AgentRunQueuedActivityHandler(_activity).HandleAsync(Last<AgentRunQueued>(run));

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(_activity.Entries);
        Assert.Equal(ActivityType.AgentRunQueued, entry.Type);
        Assert.Equal(Actor.Human(_human), entry.Actor);
        Assert.Equal(run.TaskItemId, entry.TaskItemId);
        Assert.Equal(At, entry.OccurredAt);
        Assert.Equal("{\"v\":1,\"kind\":\"Analyst\",\"tokenBudget\":5000}", entry.Data);
        Assert.Null(entry.TokenUsage);
        Assert.Null(entry.Model);
    }

    [Fact]
    public async Task StartedEntry()
    {
        var run = Queue();
        Assert.True(run.Start(At.AddSeconds(5)).IsSuccess);
        var handler = new AgentRunStartedActivityHandler(_activity, _runs);

        await handler.HandleAsync(Last<AgentRunStatusChanged>(run));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal(ActivityType.AgentRunStarted, entry.Type);
        Assert.Equal(Actor.Agent(), entry.Actor);
        Assert.Equal(At.AddSeconds(5), entry.OccurredAt);
        Assert.Equal("{\"v\":1,\"kind\":\"Analyst\",\"attempt\":1}", entry.Data);
        Assert.Null(entry.TokenUsage);
    }

    [Fact]
    public async Task StartedHandlerIgnoresOtherTransitionsAndFinishedIgnoresStarts()
    {
        var run = FinishedRun();
        var started = run.DomainEvents.OfType<AgentRunStatusChanged>().First(e => e.To == AgentRunStatus.Running);

        await new AgentRunStartedActivityHandler(_activity, _runs).HandleAsync(Last<AgentRunStatusChanged>(run));
        await Finished().HandleAsync(started);

        Assert.Empty(_activity.Entries);
    }

    [Fact]
    public async Task FinishedEntryWithModelTokensCostDuration()
    {
        _providers.Stored = Commercial();
        _pricing.Cost = 0.0042m;
        var run = FinishedRun();

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal(ActivityType.AgentRunFinished, entry.Type);
        Assert.Equal(Actor.Agent(), entry.Actor);
        Assert.Equal("qwen2.5:3b", entry.Model);
        Assert.Equal(0.0042m, entry.EstimatedCostUsd);
        Assert.Equal(1500, entry.TokenUsage!.Total);
        Assert.Equal((ProviderKind.Commercial, "qwen2.5:3b", 1500L), (_pricing.Asked!.Value.Kind, _pricing.Asked.Value.Model, _pricing.Asked.Value.Total));
        Assert.Equal(
            "{\"v\":1,\"kind\":\"Analyst\",\"status\":\"Succeeded\",\"tokens\":{\"input\":1200,\"output\":300,\"total\":1500},"
            + "\"durationMs\":42500,\"promptTemplate\":\"analyst.v1\"}",
            entry.Data);
    }

    [Fact]
    public async Task RunFinishedActivityPrefersReportedCostOverPricing()
    {
        _providers.Stored = Commercial();
        _pricing.Cost = 9.99m;
        var run = Queue();
        Assert.True(run.Start(At).IsSuccess);
        Assert.True(run.AddUsage(TokenUsage.Create(10, 5).Value, "sonnet", 0.0123m, At).IsSuccess);
        Assert.True(run.Succeed(null, At.AddSeconds(1)).IsSuccess);

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        Assert.Equal(0.0123m, Assert.Single(_activity.Entries).EstimatedCostUsd);
        Assert.Null(_pricing.Asked);
    }

    [Fact]
    public async Task RunFinishedActivityWithoutReportedCostUsesPricing()
    {
        _providers.Stored = Commercial();
        _pricing.Cost = 0.5m;
        var run = FinishedRun();

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        Assert.Equal(0.5m, Assert.Single(_activity.Entries).EstimatedCostUsd);
        Assert.NotNull(_pricing.Asked);
    }

    [Fact]
    public async Task RunFinishedActivityOllamaStillZero()
    {
        _providers.Stored = RuntimeHarness.Ollama();
        _pricing.Cost = 9.99m;
        var run = FinishedRun();

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        Assert.Equal(0m, Assert.Single(_activity.Entries).EstimatedCostUsd);
    }

    [Fact]
    public async Task FinishedEntryOfAnEscalationCarriesKindAndSanitizedReason()
    {
        _providers.Stored = RuntimeHarness.Ollama();
        var run = Queue();
        Assert.True(run.Start(At).IsSuccess);
        Assert.True(run.Escalate(EscalationKind.Blocked, AgentRunReasons.InvalidOutput, At.AddSeconds(3)).IsSuccess);

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal(
            "{\"v\":1,\"kind\":\"Analyst\",\"status\":\"Escalated\",\"escalationKind\":\"Blocked\","
            + "\"reason\":\"The model output was invalid after 3 attempts.\",\"tokens\":{\"input\":0,\"output\":0,\"total\":0},"
            + "\"durationMs\":3000}",
            entry.Data);
        Assert.Null(entry.Model);
        Assert.Null(entry.EstimatedCostUsd);
    }

    [Fact]
    public async Task CancelledWhileQueuedHasTheHumanActorAndZeroDuration()
    {
        _providers.Stored = RuntimeHarness.Ollama();
        var run = Queue();
        Assert.True(run.RequestCancellation(_human, At.AddSeconds(1)).IsSuccess);

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal(Actor.Human(_human), entry.Actor);
        Assert.Contains("\"status\":\"Cancelled\"", entry.Data, StringComparison.Ordinal);
        Assert.Contains("\"durationMs\":0", entry.Data, StringComparison.Ordinal);
        Assert.DoesNotContain("reason", entry.Data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAProviderTheCostIsUnknown()
    {
        _pricing.Cost = 1m;
        var run = FinishedRun();

        await Finished().HandleAsync(Last<AgentRunStatusChanged>(run));

        Assert.Null(Assert.Single(_activity.Entries).EstimatedCostUsd);
    }

    private sealed class FakePricing : ILlmPricing
    {
        public decimal? Cost { get; set; }

        public (ProviderKind Kind, string Model, long Total)? Asked { get; private set; }

        public decimal? EstimateCostUsd(ProviderKind kind, string model, TokenUsage usage)
        {
            Asked = (kind, model, usage.Total);
            return Cost;
        }
    }
}
