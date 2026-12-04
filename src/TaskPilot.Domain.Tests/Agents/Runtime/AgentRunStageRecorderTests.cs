using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>
/// The runtime's <see cref="IAgentRunStageRecorder"/> (C7, ADR 0131): <c>AgentRunSession</c> records a stage or the base on a fresh
/// read of the row in a scope of its own and commits at once, through the real executor.
/// </summary>
public class AgentRunStageRecorderTests
{
    private static readonly PlannerOutput Plan = new("Change the greeting.", ["Edit README."], [], ["README"], null);

    private static TokenUsage Usage(long input, long output) => TokenUsage.Create(input, output).Value;

    [Fact]
    public async Task RecordStageSideScopeCommitsAndSurvivesExecutorDiscard()
    {
        var harness = new RuntimeHarness();
        var run = harness.Queue(AgentRunKind.Pipeline);
        StageRecordResult? recorded = null;
        int committedBeforeReturn = -1;
        harness.Handle(
            async (context, token) =>
            {
                // Staged in the executor's unit of work: never committed by the side scope, dropped by the executor.
                harness.CurrentEffects.Stage("handler-effect");
                recorded = await context.RecordStageAsync(
                    PipelineStage.Planner, Plan, StageOutcome.Pass, ReviewFindingKinds.None, Usage(10, 5), "planner.v1", token);
                committedBeforeReturn = harness.Store.Runs[run.Id].Stages.Count;
                return AgentRunOutcome.Failed(AgentRunReasons.ProviderUnavailable);
            },
            AgentRunKind.Pipeline);

        var result = await harness.ExecuteAsync(run);

        Assert.Equal(AgentRunExecutionResult.Finished, result);
        Assert.NotNull(recorded);
        Assert.True(recorded.Recorded);
        Assert.Equal(AgentRunStatus.Running, recorded.Status);
        Assert.Equal(PipelineStage.Implementer, recorded.NextStage);
        Assert.Equal(1, committedBeforeReturn);

        var row = harness.Store.Runs[run.Id];
        Assert.Equal(AgentRunStatus.Failed, row.Status);
        var stage = Assert.Single(row.Stages);
        Assert.Equal(PipelineStage.Planner, stage.Stage);
        Assert.Equal("planner.v1", stage.PromptTemplate);
        Assert.Contains("\"plan\":\"Change the greeting.\"", stage.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("handler-effect", harness.Store.CommittedEffects);
        Assert.Contains(harness.Store.Events, e => e is AgentStageRecorded { Stage: PipelineStage.Planner });
    }

    [Fact]
    public async Task RecordStageRunLostThrows()
    {
        var harness = new RuntimeHarness();
        var run = harness.Queue(AgentRunKind.Pipeline);
        Exception? thrown = null;
        harness.Handle(
            async (context, token) =>
            {
                // The sweeper recovered the row meanwhile and another delivery started attempt 2.
                var stored = harness.Store.Runs[run.Id];
                Assert.True(stored.Interrupt(harness.Now()).IsSuccess);
                Assert.True(stored.Start(harness.Now()).IsSuccess);
                harness.Store.Touch(run.Id);

                thrown = await Record.ExceptionAsync(() => context.RecordStageAsync(
                    PipelineStage.Planner, Plan, StageOutcome.Pass, ReviewFindingKinds.None, Usage(1, 1), "planner.v1", token));
                throw thrown!;
            },
            AgentRunKind.Pipeline);

        var result = await harness.ExecuteAsync(run);

        Assert.NotNull(thrown);
        Assert.Equal("AgentRunLostException", thrown.GetType().Name);
        Assert.Equal(AgentRunExecutionResult.Ignored, result);
        Assert.Empty(harness.Store.Runs[run.Id].Stages);
        Assert.Equal(2, harness.Store.Runs[run.Id].Attempt);
    }

    [Fact]
    public async Task RecordStageDoesNotDoubleCountUsage()
    {
        var harness = new RuntimeHarness();
        var run = harness.Queue(AgentRunKind.Pipeline);
        harness.Client.ThenReturn(ScriptedLlmClient.Invalid(input: 7, output: 3)).ThenReturn(ScriptedLlmClient.Ok(input: 10, output: 5));
        harness.Handle(
            async (context, token) =>
            {
                var call = await context.Calls.CallAsync<TestOutput>(context.Run, harness.Plan(), _ => null, token);
                Assert.True(call.IsSuccess);

                // The stage reports both attempts (20 + 10 tokens); the helper already committed them on the row.
                await context.RecordStageAsync(
                    PipelineStage.Planner, Plan, StageOutcome.Pass, ReviewFindingKinds.None, Usage(17, 8), "test.v1", token);
                return AgentRunOutcome.Failed(AgentRunReasons.ProviderUnavailable);
            },
            AgentRunKind.Pipeline);

        await harness.ExecuteAsync(run);

        var row = harness.Store.Runs[run.Id];
        Assert.Equal(25, row.TokenUsage.Total);
        Assert.Equal(25, Assert.Single(row.Stages).TokenUsage.Total);
        var recorded = Assert.Single(harness.Store.Events.OfType<AgentStageRecorded>());
        Assert.Equal("test-model", recorded.Model);
    }

    [Fact]
    public async Task RecordBaseSideScopeIdempotent()
    {
        var harness = new RuntimeHarness();
        var run = harness.Queue(AgentRunKind.Pipeline);
        var commit = new string('c', 40);
        var branch = BranchName.Create("tp-1-fix").Value;
        var results = new List<StageRecordResult>();
        string? committedBase = null;
        harness.Handle(
            async (context, token) =>
            {
                results.Add(await context.RecordBaseAsync(commit, branch, token));
                committedBase = harness.Store.Runs[run.Id].BaseCommit;
                results.Add(await context.RecordBaseAsync(commit.ToUpperInvariant(), branch, token));
                results.Add(await context.RecordBaseAsync(new string('d', 40), branch, token));
                return AgentRunOutcome.Failed(AgentRunReasons.ProviderUnavailable);
            },
            AgentRunKind.Pipeline);

        await harness.ExecuteAsync(run);

        Assert.Equal([true, true, false], results.Select(r => r.Recorded));
        Assert.All(results, r => Assert.Equal(AgentRunStatus.Running, r.Status));
        Assert.Equal(commit, committedBase);
        var row = harness.Store.Runs[run.Id];
        Assert.Equal(commit, row.BaseCommit);
        Assert.Equal(branch, row.Branch);
    }
}
