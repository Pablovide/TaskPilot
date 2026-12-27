using System.Text.Json;
using TaskPilot.Domain.Agents.Choreography;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Memory;
using TaskPilot.Domain.Tests.Agents.Runtime;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>
/// C14 (P9): the AgentHandover, AgentStageCompleted and SummaryAdded entries, the Reassigned entry that stays for human -> human,
/// and the Pipeline fields (profile, review loops, follow-up) of the AgentRunFinished entry.
/// </summary>
public class PipelineActivityHandlerTests
{
    private readonly FakeActivityEntryRepository _activity = new();
    private readonly FakeTaskItemRepository _tasks = new();
    private readonly FakeUserRepository _users = new();
    private readonly User _ada;
    private readonly Actor _human;
    private readonly TaskItem _task;

    public PipelineActivityHandlerTests()
    {
        _ada = IdentityTestData.UserCreatedBy(IdentityTestData.InitialAdmin());
        _users.Items.Add(_ada);
        _human = Actor.Human(_ada.Id);
        _task = TaskTestData.TaskIn(TaskStatus.ToDo);
        TaskTestData.AssertSuccess(_task.Assign(_human, _human, TaskTestData.Now));
        _task.ClearDomainEvents();
        _tasks.Items.Add(_task);
    }

    private static JsonElement Parse(string json) => JsonElement.Parse(json);

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name)];

    [Fact]
    public async Task AgentHandoverHumanToAgentSingleEntryInstructionExcerpt140()
    {
        var instruction = string.Concat(Enumerable.Repeat("Rename the greeting  in\nREADME. ", 12));
        TaskTestData.AssertSuccess(_task.Reassign(
            Actor.Agent(), _human, "Over to the agent", instruction, TaskTestData.Branch("tp-1-fix"), TaskTestData.Later));
        var run = AgentRun.Queue(_task.Id, AgentRunKind.Pipeline, 8000, RunLimits.Default, _human, TaskTestData.Later).Value;

        // Both events of the hand-over's unit of work reach their handlers; only one entry results.
        await new TaskReassignedActivityHandler(_activity, _users).HandleAsync(_task.DomainEvents.OfType<TaskReassigned>().Single());
        TaskTestData.AssertSuccess(await new AgentHandoverActivityHandler(_activity, _tasks, _users).HandleAsync(
            run.DomainEvents.OfType<AgentRunQueued>().Single()));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal((ActivityType.AgentHandover, _human, TaskTestData.Later), (entry.Type, entry.Actor, entry.OccurredAt));
        var data = Parse(entry.Data);
        Assert.Equal(["v", "runId", "from", "to", "instruction", "branch"], Names(data));
        Assert.Equal(run.Id.Value.ToString("D"), data.GetProperty("runId").GetString());
        Assert.Equal("Ada Lovelace", data.GetProperty("from").GetProperty("name").GetString());
        Assert.Equal("Agent", data.GetProperty("to").GetProperty("kind").GetString());
        Assert.Equal("tp-1-fix", data.GetProperty("branch").GetString());
        var excerpt = data.GetProperty("instruction").GetString()!;
        Assert.True(excerpt.Length <= 140);
        Assert.EndsWith("\u2026", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", excerpt, StringComparison.Ordinal);
        Assert.StartsWith("Rename the greeting in README.", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AgentHandoverIgnoresAnalystRuns()
    {
        var run = AgentRun.Queue(_task.Id, AgentRunKind.Analyst, 8000, RunLimits.Default, _human, TaskTestData.Later).Value;

        TaskTestData.AssertSuccess(await new AgentHandoverActivityHandler(_activity, _tasks, _users).HandleAsync(
            run.DomainEvents.OfType<AgentRunQueued>().Single()));

        Assert.Empty(_activity.Entries);
    }

    [Fact]
    public async Task ReassignHumanToHumanStillReassigned()
    {
        var grace = TaskTestData.Human();

        await new TaskReassignedActivityHandler(_activity, _users).HandleAsync(
            new TaskReassigned(_task.Id, _human, grace, _human, TaskTestData.Later));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal((ActivityType.Reassigned, _human), (entry.Type, entry.Actor));
        Assert.Equal(["v", "from", "to"], Names(Parse(entry.Data)));
    }

    [Fact]
    public async Task AgentStageCompletedEntryWithModelAndTokens()
    {
        var run = PipelineRuns.Running(_task.Id);
        PipelineRuns.Stage(run, PipelineStage.Planner, PipelineRuns.PlannerOutput);
        PipelineRuns.Stage(run, PipelineStage.Implementer, PipelineRuns.ImplementerOutput);
        PipelineRuns.Stage(run, PipelineStage.Reviewer, PipelineRuns.ReviewerBounce, StageOutcome.Bounce, ReviewFindingKinds.Other);

        TaskTestData.AssertSuccess(await new AgentStageCompletedActivityHandler(_activity).HandleAsync(
            run.DomainEvents.OfType<AgentStageRecorded>().Last()));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal((ActivityType.AgentStageCompleted, Actor.Agent()), (entry.Type, entry.Actor));
        Assert.Equal("qwen2.5-coder:7b", entry.Model);
        Assert.Equal(120, entry.TokenUsage!.Total);
        Assert.Null(entry.EstimatedCostUsd);
        Assert.Equal(
            "{\"v\":1,\"runId\":\"" + run.Id.Value.ToString("D") + "\",\"stage\":\"Reviewer\",\"cycle\":1,\"outcome\":\"Bounce\","
            + "\"findings\":[\"Other\"],\"tokens\":{\"input\":100,\"output\":20,\"total\":120},\"promptTemplate\":\"reviewer.v1\"}",
            entry.Data);
        Assert.DoesNotContain("bounce", entry.Data.Replace("Bounce", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SummaryAddedEntry()
    {
        var runId = AgentRunId.New();
        var summary = _task.AddSummary(Actor.Agent(), "SECRET-SUMMARY-BODY", SummaryOutcome.Partial, TaskTestData.Later, runId).Value;

        TaskTestData.AssertSuccess(await new SummaryAddedActivityHandler(_activity).HandleAsync(
            _task.DomainEvents.OfType<TaskSummaryAdded>().Single()));

        var entry = Assert.Single(_activity.Entries);
        Assert.Equal((ActivityType.SummaryAdded, Actor.Agent(), TaskTestData.Later), (entry.Type, entry.Actor, entry.OccurredAt));
        Assert.Equal(
            "{\"v\":1,\"summaryId\":\"" + summary.Id.Value.ToString("D") + "\",\"outcome\":\"Partial\",\"authorKind\":\"Agent\","
            + "\"runId\":\"" + runId.Value.ToString("D") + "\"}",
            entry.Data);
        Assert.DoesNotContain("SECRET", entry.Data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AgentRunFinishedPipelineDataProfileAndLoops()
    {
        var store = new RuntimeStore();
        var runs = new FakeAgentRunRepository(store, new RunTracking());
        var run = PipelineRuns.Succeeded(_task.Id);
        store.Runs[run.Id] = run;
        var followUps = new PipelineFollowUps();
        followUps.NotApplied(run.Id, Domain.Tasks.TaskErrors.Blocked);
        var handler = new AgentRunFinishedActivityHandler(
            _activity, runs, new Agents.Providers.FakeAiProviderRepository(), new NoPricing(), followUps);

        TaskTestData.AssertSuccess(await handler.HandleAsync(run.DomainEvents.OfType<AgentRunStatusChanged>().Last()));

        var data = Parse(Assert.Single(_activity.Entries).Data);
        Assert.Equal("Pipeline", data.GetProperty("kind").GetString());
        Assert.Equal(run.Limits.Profile.ToString(), data.GetProperty("profile").GetString());
        Assert.Equal(1, data.GetProperty("reviewCycles").GetInt32());
        Assert.Equal("not-applied:Tasks.Blocked", data.GetProperty("followUp").GetString());
    }

    private async Task<string> FinishedDataAsync(AgentRun run)
    {
        var store = new RuntimeStore();
        store.Runs[run.Id] = run;
        var handler = new AgentRunFinishedActivityHandler(
            _activity, new FakeAgentRunRepository(store, new RunTracking()), new Agents.Providers.FakeAiProviderRepository(),
            new NoPricing(), new PipelineFollowUps());
        TaskTestData.AssertSuccess(await handler.HandleAsync(run.DomainEvents.OfType<AgentRunStatusChanged>().Last()));
        return Assert.Single(_activity.Entries).Data;
    }

    [Fact]
    public async Task FinishedFullRunRecordsItsTestCycles()
    {
        var data = Parse(await FinishedDataAsync(PipelineRuns.Full(_task.Id, "SECRET-DESIGN", "SECRET-SUMMARY")));

        Assert.Equal(["v", "kind", "status", "tokens", "durationMs", "profile", "reviewCycles", "testCycles"], Names(data));
        Assert.Equal("Full", data.GetProperty("profile").GetString());
        Assert.Equal(0, data.GetProperty("reviewCycles").GetInt32());
        Assert.Equal(1, data.GetProperty("testCycles").GetInt32());
        Assert.DoesNotContain("SECRET", data.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FinishedMinimalRunDataIsUnchanged()
    {
        Assert.Equal(
            "{\"v\":1,\"kind\":\"Pipeline\",\"status\":\"Succeeded\",\"tokens\":{\"input\":500,\"output\":100,\"total\":600},"
            + "\"durationMs\":59000,\"profile\":\"Minimal\",\"reviewCycles\":1}",
            await FinishedDataAsync(PipelineRuns.Succeeded(_task.Id)));
    }

    [Fact]
    public async Task AgentRunFinishedAnalystDataHasNoPipelineFields()
    {
        var store = new RuntimeStore();
        var run = PipelineRuns.Running(_task.Id, kind: AgentRunKind.Analyst);
        TaskTestData.AssertSuccess(run.Succeed(null, TaskTestData.Later));
        store.Runs[run.Id] = run;
        var handler = new AgentRunFinishedActivityHandler(
            _activity, new FakeAgentRunRepository(store, new RunTracking()), new Agents.Providers.FakeAiProviderRepository(),
            new NoPricing(), new PipelineFollowUps());

        TaskTestData.AssertSuccess(await handler.HandleAsync(run.DomainEvents.OfType<AgentRunStatusChanged>().Last()));

        var names = Names(Parse(Assert.Single(_activity.Entries).Data));
        Assert.DoesNotContain("profile", names);
        Assert.DoesNotContain("reviewCycles", names);
        Assert.DoesNotContain("testCycles", names);
        Assert.DoesNotContain("followUp", names);
    }

    private sealed class NoPricing : Domain.Agents.Llm.ILlmPricing
    {
        public decimal? EstimateCostUsd(Domain.Agents.Providers.ProviderKind kind, string model, TokenUsage usage) => null;
    }
}
