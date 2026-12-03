using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Tests.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>
/// 3.6 review 1: the success commit applies the handler's effects on fresh state and re-applies them on a conflict without a
/// second model call (R1-01/R1-02), the usage commit writes only the run row (R1-04), a success carries its proposal (R1-05), the
/// template survives an early terminal outcome (R1-10) and the LLM call line carries the run attempt (R1-11).
/// </summary>
public class AgentRunSuccessCommitTests
{
    private readonly RuntimeHarness _h = new();

    private async Task<AgentRunOutcome> CallOnce(AgentRunContext context, IAgentRunEffects? effects, CancellationToken token)
    {
        var result = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
        return result.IsSuccess ? AgentRunOutcome.Succeeded(effects: effects) : result.Outcome;
    }

    [Fact]
    public async Task EffectsAreAppliedOnFreshTrackedState()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        AgentRun? executed = null;
        AgentRunStatus? statusWhenApplied = null;
        var effects = new TestEffects((context, _) =>
        {
            statusWhenApplied = context.Run.Status;
            _h.CurrentEffects.Stage("round");
            return AgentRunOutcome.Succeeded();
        });
        _h.Handle((context, token) =>
        {
            executed = context.Run;
            return CallOnce(context, effects, token);
        });
        var run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        var applied = Assert.Single(effects.Contexts);
        Assert.NotSame(executed, applied.Run);
        Assert.Equal(run.Id, applied.Run.Id);
        Assert.Equal(AgentRunStatus.Running, statusWhenApplied);
        Assert.Equal(15, applied.Run.TokenUsage.Total);
        Assert.Same(_h.Task, applied.Task);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(["round"], _h.Store.CommittedEffects);
    }

    [Fact]
    public async Task ConflictAtTheSuccessCommitReappliesWithoutCallingTheModelAgain()
    {
        // R1-01: a human writes during the call; the success commit conflicts once; the effects are applied again on newer state.
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        var run = _h.Queue();
        var effects = new TestEffects((_, application) =>
        {
            if (application == 1)
            {
                _h.Store.Touch(run.Id);
            }

            _h.CurrentEffects.Stage($"round-{application}");
            return AgentRunOutcome.Succeeded();
        });
        _h.Handle((context, token) => CallOnce(context, effects, token));

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Single(_h.Client.Requests);
        Assert.Equal(2, effects.Applications);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(1, run.Attempt);
        Assert.Equal(15, run.TokenUsage.Total);
        Assert.Equal(["round-2"], _h.Store.CommittedEffects);
    }

    [Fact]
    public async Task ConflictsBeyondTheRetriesFailTheRunWithTheGenericReason()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        var run = _h.Queue();
        var effects = new TestEffects((_, _) =>
        {
            _h.Store.Touch(run.Id);
            _h.CurrentEffects.Stage("round");
            return AgentRunOutcome.Succeeded();
        });
        _h.Handle((context, token) => CallOnce(context, effects, token));

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Single(_h.Client.Requests);
        Assert.Equal(AgentRunExecutor.SuccessCommitRetries + 1, effects.Applications);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(AgentRunReasons.Unexpected, run.FailureReason);
        Assert.Empty(_h.Store.CommittedEffects);
        Assert.Contains(_h.Log.Lines, l => l.StartsWith(AgentRunExecutor.SuccessCommitConflictEvent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task EffectsThatRefuseFailTheRunAndWriteNothing()
    {
        // R1-03 shape: the effects find the project archived on the fresh read.
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        var effects = new TestEffects((_, _) =>
        {
            _h.CurrentEffects.Stage("comment");
            return AgentRunOutcome.Failed(AgentRunReasons.ProjectArchived);
        });
        _h.Handle((context, token) => CallOnce(context, effects, token));
        var run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("The project is archived.", run.FailureReason);
        Assert.Empty(_h.Store.CommittedEffects);
        Assert.Equal(15, run.TokenUsage.Total);
    }

    [Fact]
    public async Task ACancellationRequestBeforeTheSuccessCommitWins()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        var run = _h.Queue();
        var effects = new TestEffects((_, _) => AgentRunOutcome.Succeeded());
        _h.Handle(async (context, token) =>
        {
            var outcome = await CallOnce(context, effects, token);
            Assert.True(run.RequestCancellation(_h.Requester, _h.Now()).IsSuccess);
            return outcome;
        });

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(0, effects.Applications);
    }

    [Fact]
    public async Task UsageCommitNeverCommitsWorkStagedBeforeACall()
    {
        // R1-04: a multi-call handler stages work, calls the model (the usage is committed), then fails: nothing of its work stays.
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        _h.Handle(async (context, token) =>
        {
            _h.CurrentEffects.Stage("stage-record");
            var result = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            Assert.True(result.IsSuccess);
            return AgentRunOutcome.Failed(AgentRunReasons.InvalidOutput);
        });
        var run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Empty(_h.Store.CommittedEffects);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(15, run.TokenUsage.Total);
        Assert.Equal("test-model", run.Model);
        Assert.Equal(RuntimeHarness.Template.ToString(), run.PromptTemplate);
    }

    [Fact]
    public async Task WorkStagedOutsideTheEffectsIsNotCommittedOnSuccess()
    {
        // R1-01 contract: the success commit starts from a clean unit of work; only what the effects stage is written.
        _h.Handle((_, _) =>
        {
            _h.CurrentEffects.Stage("stale");
            return Task.FromResult(AgentRunOutcome.Succeeded());
        });
        var run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Empty(_h.Store.CommittedEffects);
    }

    [Fact]
    public async Task PipelineSuccessCarriesItsProposal()
    {
        // R1-05: a registered Pipeline handler (a test double, not 3.8's) succeeds with a proposal; its effects replay the stages
        // on the fresh run (the usage is the helper's, so the stages could carry zero usage in 3.8).
        var proposal = RunTestData.Proposal();
        var effects = new TestEffects((context, _) =>
        {
            RunTestData.Pass(
                context.Run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer,
                PipelineStage.Tester);
            return AgentRunOutcome.Succeeded();
        });
        _h.Handle((_, _) => Task.FromResult(AgentRunOutcome.Succeeded(proposal, effects)), AgentRunKind.Pipeline);
        var run = _h.Queue(AgentRunKind.Pipeline);

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Same(proposal, run.Proposal);
        Assert.Equal(5, run.Stages.Count);
    }

    [Fact]
    public async Task PipelineSuccessWithoutProposalFailsWithTheGenericReason()
    {
        _h.Handle((_, _) => Task.FromResult(AgentRunOutcome.Succeeded()), AgentRunKind.Pipeline);
        var run = _h.Queue(AgentRunKind.Pipeline);

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(AgentRunReasons.Unexpected, run.FailureReason);
    }

    [Fact]
    public async Task TemplateIsKeptWhenTheBudgetEscalatesBeforeAnyCall()
    {
        // R1-10: the handler recorded its template, the helper escalated before calling; nothing was committed in between.
        _h.Handle(async (context, token) =>
        {
            Assert.True(context.Run.RecordPromptTemplate("test.v1").IsSuccess);
            var result = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            return result.Outcome;
        });
        var run = _h.Queue(budget: 50);

        await _h.ExecuteAsync(run);

        Assert.Empty(_h.Client.Requests);
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.TokenBudget, run.EscalationKind);
        Assert.Equal("test.v1", run.PromptTemplate);
    }

    [Fact]
    public async Task CallLineCarriesTheRunAttempt()
    {
        // R1-11: the re-executed run (attempt 2) logs "call 1" with run attempt 2.
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        _h.Handle((context, token) => CallOnce(context, null, token));
        var run = _h.Running();
        _h.Clock.Advance(AgentRunSweepOptions.Default.HeartbeatTimeout + TimeSpan.FromSeconds(1));

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run, messageAttempt: 0));

        var call = Assert.Single(_h.Log.Calls);
        Assert.Equal(1, call.Attempt);
        Assert.Equal(2, call.RunAttempt);
    }

    [Fact]
    public async Task UpdatingARunTheScopeDidNotLoadIsRefused()
    {
        // R1-06: the fake refuses an instance it did not hand out, like the EF repository refuses a detached aggregate.
        var run = _h.Queue();
        var repository = new FakeAgentRunRepository(_h.Store, new RunTracking());

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateAsync(run));

        var tracked = await repository.GetByIdAsync(run.Id);
        await repository.UpdateAsync(tracked!);
        var untracked = Assert.Single(await repository.GetByTaskAsync(run.TaskItemId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.UpdateAsync(untracked));
    }

    [Fact]
    public async Task ASaveOfAStaleCopyConflicts()
    {
        var run = _h.Queue();
        var tracking = new RunTracking();
        var repository = new FakeAgentRunRepository(_h.Store, tracking);
        var unitOfWork = new TestUnitOfWork(_h.Store, new EffectSink(), tracking);
        var copy = (await repository.GetByIdAsync(run.Id))!;
        Assert.True(copy.Start(_h.Now()).IsSuccess);
        await repository.UpdateAsync(copy);
        _h.Store.Touch(run.Id);

        var saved = await unitOfWork.SaveCheckedAsync();

        Assert.Equal(ConcurrencyErrors.PreconditionFailed.Code, saved.Error.Code);
        Assert.Equal(AgentRunStatus.Queued, run.Status);
    }
}
