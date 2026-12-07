using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>R2, C4, C8 (ADR 0116): delivery rules, start before the call, handler resolution, outcomes, timeout, host stop,
/// the dead-letter path and the heartbeat.</summary>
public class AgentRunExecutorTests
{
    private readonly RuntimeHarness _h = new();

    private static Task<AgentRunOutcome> Done(AgentRunOutcome outcome) => Task.FromResult(outcome);

    [Fact]
    public async Task StaleAttemptIsAckedWithoutStart()
    {
        var handler = _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()));
        var run = _h.Queue();

        var result = await _h.ExecuteAsync(run, messageAttempt: 3);

        Assert.Equal(AgentRunExecutionResult.Ignored, result);
        Assert.Equal(AgentRunAckAction.Ack, AgentRunAck.For(result));
        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Equal(0, run.Attempt);
        Assert.Equal(0, handler.Executions);
        Assert.Equal(0, _h.Store.Commits);
    }

    [Fact]
    public async Task TerminalRunIsAckedAsDuplicate()
    {
        var run = _h.Running();
        Assert.True(run.Fail("x", _h.Now()).IsSuccess);

        Assert.Equal(AgentRunExecutionResult.Ignored, await _h.ExecuteAsync(run, messageAttempt: 0));
    }

    [Fact]
    public async Task UnknownRunIsDeadLettered()
    {
        var run = TaskPilot.Domain.Agents.Runs.AgentRun.Queue(
            _h.Task.Id, AgentRunKind.Analyst, 10, RunLimits.Default, Actor.Agent(), _h.Now()).Value;

        var result = await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunExecutionResult.UnknownRun, result);
        Assert.Equal(AgentRunAckAction.Reject, AgentRunAck.For(result));
    }

    [Fact]
    public async Task DuplicateDeliveryOfRunningRunWithFreshHeartbeatIsIgnored()
    {
        var handler = _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()));
        var run = _h.Running();
        _h.Clock.Advance(TimeSpan.FromSeconds(30));

        var result = await _h.ExecuteAsync(run, messageAttempt: 0);

        Assert.Equal(AgentRunExecutionResult.Ignored, result);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(1, run.Attempt);
        Assert.Equal(0, handler.Executions);
    }

    [Fact]
    public async Task RedeliveryOfRunningRunWithStaleHeartbeatInterruptsThenStarts()
    {
        var handler = _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()));
        var run = _h.Running();
        _h.Clock.Advance(AgentRunSweepOptions.Default.HeartbeatTimeout + TimeSpan.FromSeconds(1));

        var result = await _h.ExecuteAsync(run, messageAttempt: 0);

        Assert.Equal(AgentRunExecutionResult.Finished, result);
        Assert.Equal(2, run.Attempt);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(1, handler.Executions);
    }

    [Fact]
    public async Task StartIsCommittedBeforeFirstLlmCall()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        _h.Handle(async (context, token) =>
        {
            var result = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            return result.IsSuccess ? AgentRunOutcome.Succeeded() : result.Outcome;
        });
        var run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        var timeline = _h.Store.TimelineSnapshot();
        var firstCall = Array.IndexOf(timeline, "call");
        Assert.True(firstCall > 0, string.Join(" | ", timeline));
        Assert.Equal("commit:Running", timeline[0]);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(1, run.Attempt);
    }

    [Fact]
    public async Task ResolvesHandlerByKind()
    {
        var pipeline = _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()), AgentRunKind.Pipeline);
        var analyst = _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()));
        var run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(1, analyst.Executions);
        Assert.Equal(0, pipeline.Executions);
        var context = analyst.Context!;
        // The executor's own tracked copy of the run (its scope), never the stored instance.
        Assert.Equal(run.Id, context.Run.Id);
        Assert.Same(_h.Task, context.Task);
        Assert.Equal(_h.Task.ProjectId, context.ProjectId);
        Assert.Same(_h.Providers.Stored, context.Provider);
    }

    [Fact]
    public async Task PipelineRunFailsUntil38()
    {
        _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()));
        var run = _h.Queue(AgentRunKind.Pipeline);

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("Pipeline arrives with task 3.8.", run.FailureReason);
        Assert.Empty(_h.Client.Requests);
    }

    [Fact]
    public async Task NoProviderFailsRun()
    {
        var handler = _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded()));
        _h.Providers.Stored = null;
        var run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(AgentRunReasons.NoProviderConfigured, run.FailureReason);
        Assert.Equal(1, run.Attempt);
        Assert.Equal(0, handler.Executions);
    }

    [Fact]
    public async Task SucceededOutcomeSucceedsRun()
    {
        _h.Handle((_, _) => Done(AgentRunOutcome.Succeeded(effects: new TestEffects((_, _) =>
        {
            _h.CurrentEffects.Stage("round-1");
            return AgentRunOutcome.Succeeded();
        }))));
        var run = _h.Queue();

        var result = await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunExecutionResult.Finished, result);
        Assert.Equal(AgentRunAckAction.Ack, AgentRunAck.For(result));
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(["round-1"], _h.Store.CommittedEffects);
        Assert.Equal("commit:Succeeded", _h.Store.TimelineSnapshot()[^1]);
    }

    [Fact]
    public async Task FailedOutcomeFailsRunWithReason()
    {
        _h.Handle((_, _) =>
        {
            _h.CurrentEffects.Stage("comment");
            return Done(AgentRunOutcome.Failed(AgentRunReasons.TaskNotInBacklog));
        });
        var run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("Task left Backlog.", run.FailureReason);
        Assert.Empty(_h.Store.CommittedEffects);
    }

    [Fact]
    public async Task CancelledOutcomeWithReasonCancelsRunAsAgentAndKeepsReason()
    {
        _h.Handle((_, _) => Done(AgentRunOutcome.Cancelled(AgentRunReasons.TaskNotInBacklog)));
        var run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal("Task left Backlog.", run.FailureReason);
        Assert.Empty(_h.Store.CommittedEffects);
    }

    [Fact]
    public async Task EscalatedOutcomeEscalatesRun()
    {
        _h.Handle((_, _) => Done(AgentRunOutcome.Escalated(EscalationKind.Blocked, AgentRunReasons.InvalidOutput)));
        var run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.Blocked, run.EscalationKind);
        Assert.Equal(AgentRunReasons.InvalidOutput, run.FailureReason);
    }

    [Fact]
    public async Task TimeoutFailsRun()
    {
        var entered = new TaskCompletionSource();
        _h.Handle(async (_, token) =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return AgentRunOutcome.Succeeded();
        });
        _h.Options = AgentRuntimeOptions.Default with { RunTimeout = TimeSpan.FromSeconds(60) };
        var run = _h.Queue();

        var execution = _h.ExecuteAsync(run);
        await entered.Task;
        _h.Clock.Advance(TimeSpan.FromSeconds(60));

        Assert.Equal(AgentRunExecutionResult.Finished, await execution);
        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("The run timed out.", run.FailureReason);
    }

    [Fact]
    public async Task HostStopLeavesRunRunning()
    {
        var entered = new TaskCompletionSource();
        _h.Handle(async (_, token) =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return AgentRunOutcome.Succeeded();
        });
        using var host = new CancellationTokenSource();
        var run = _h.Queue();

        var execution = _h.ExecuteAsync(run, stoppingToken: host.Token);
        await entered.Task;
        await host.CancelAsync();
        var result = await execution;

        Assert.Equal(AgentRunExecutionResult.HostStopping, result);
        Assert.Equal(AgentRunAckAction.None, AgentRunAck.For(result));
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Null(run.FailureReason);
    }

    [Fact]
    public async Task UnexpectedExceptionIsNackedAndDeadLetterMarksFailed()
    {
        _h.Handle((_, _) => throw new InvalidOperationException("SECRET-DETAIL"));
        var run = _h.Queue(limits: RunLimits.Create(maxAttempts: 2).Value);

        // First delivery: the exception reaches the consumer (no ack); the run stays Running with the started attempt.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _h.ExecuteAsync(run, messageAttempt: 0));
        Assert.Equal(AgentRunStatus.Running, run.Status);
        var owned = _h.LastExecutor!.StartedAttempt;
        Assert.Equal(1, owned);

        // The consumer's retry recovers its own run at once (no stale heartbeat needed): Interrupt, then Start attempt 2.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _h.ExecuteAsync(run, messageAttempt: 0, ownedAttempt: owned));
        Assert.Equal(2, run.Attempt);

        // Attempts used up: the delivery is dead-lettered and the run marked failed with the sanitized reason.
        var result = await _h.ExecuteAsync(run, messageAttempt: 0, ownedAttempt: 2);
        Assert.Equal(AgentRunExecutionResult.DeadLetter, result);
        Assert.Equal(AgentRunAckAction.Reject, AgentRunAck.For(result));
        Assert.True(await _h.NewExecutor().FailDeadLetteredAsync(run.Id, _h.Now, CancellationToken.None));
        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("The run failed unexpectedly.", run.FailureReason);
    }

    [Fact]
    public async Task DeadLetterOfAQueuedRunStartsAndFailsIt()
    {
        var run = _h.Queue();

        Assert.True(await _h.NewExecutor().FailDeadLetteredAsync(run.Id, _h.Now, CancellationToken.None));

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal(AgentRunReasons.Unexpected, run.FailureReason);
        Assert.False(await _h.NewExecutor().FailDeadLetteredAsync(run.Id, _h.Now, CancellationToken.None));
    }

    [Fact]
    public async Task HeartbeatIsWrittenWhileRunning()
    {
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _h.Handle(async (_, token) =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(token);
            return AgentRunOutcome.Succeeded();
        });
        var run = _h.Queue();

        var execution = _h.ExecuteAsync(run);
        await entered.Task;
        Assert.Equal(RuntimeHarness.Start, run.LastHeartbeatAt);

        _h.Clock.Advance(TimeSpan.FromSeconds(15));
        await Eventually.TrueAsync(() => run.LastHeartbeatAt == RuntimeHarness.Start.AddSeconds(15), "first heartbeat");
        _h.Clock.Advance(TimeSpan.FromSeconds(15));
        await Eventually.TrueAsync(() => run.LastHeartbeatAt == RuntimeHarness.Start.AddSeconds(30), "second heartbeat");

        release.SetResult();
        Assert.Equal(AgentRunExecutionResult.Finished, await execution);
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
    }

    [Fact]
    public async Task UsageCommitConflictIsRefreshedOnceAndRetried()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        _h.Handle(async (context, token) =>
        {
            // A human's cancellation request (other columns) bumped the row version between two saves.
            _h.Store.SaveFailures.Enqueue(ConcurrencyErrors.PreconditionFailed);
            var result = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            return result.IsSuccess ? AgentRunOutcome.Succeeded() : result.Outcome;
        });
        var run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));
        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Equal(15, run.TokenUsage.Total);
    }
}
