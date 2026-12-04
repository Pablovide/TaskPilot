using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>R5, C5: the watcher reads the request between calls and every 2 s during a call; the run ends Cancelled by the
/// human, staged effects are discarded and spent usage is kept.</summary>
public class AgentRunCancellationTests
{
    private readonly RuntimeHarness _h = new();

    private async Task<AgentRunOutcome> TwoCalls(AgentRunContext context, Action betweenCalls, CancellationToken token)
    {
        var first = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
        Assert.True(first.IsSuccess);
        betweenCalls();
        var second = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
        return second.IsSuccess ? AgentRunOutcome.Succeeded() : second.Outcome;
    }

    [Fact]
    public async Task CancelRequestedBetweenCallsCancelsRun()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        AgentRun? run = null;
        _h.Handle((context, token) => TwoCalls(context, () =>
            Assert.True(run!.RequestCancellation(_h.Requester, _h.Now()).IsSuccess), token));
        run = _h.Queue();

        Assert.Equal(AgentRunExecutionResult.Finished, await _h.ExecuteAsync(run));

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Single(_h.Client.Requests);
    }

    [Fact]
    public async Task CancelRequestedDuringCallCancelsWithinPoll()
    {
        _h.Client.ThenHang();
        var inCall = new TaskCompletionSource();
        _h.Handle(async (context, token) =>
        {
            inCall.SetResult();
            var result = await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            return result.IsSuccess ? AgentRunOutcome.Succeeded() : result.Outcome;
        });
        var run = _h.Queue();

        var execution = _h.ExecuteAsync(run);
        await inCall.Task;
        await Eventually.TrueAsync(() => _h.Client.Requests.Count == 1, "the call started");
        Assert.True(run.RequestCancellation(_h.Requester, _h.Now()).IsSuccess);

        // Nothing happens before the next poll (2 s on the run clock) ...
        await Task.Delay(100);
        Assert.False(execution.IsCompleted);
        Assert.Equal(AgentRunStatus.Running, run.Status);

        // ... and the poll at 2 s cancels the call and the run.
        _h.Clock.Advance(AgentRuntimeOptions.DefaultCancellationPoll);
        Assert.Equal(AgentRunExecutionResult.Finished, await execution);
        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(_h.Requester, run.CancellationRequestedBy);
    }

    [Fact]
    public async Task CancelledRunIsFinishedByTheHumanWhoAsked()
    {
        _h.Client.ThenHang();
        var inCall = new TaskCompletionSource();
        _h.Handle(async (context, token) =>
        {
            inCall.SetResult();
            await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            return AgentRunOutcome.Succeeded();
        });
        var run = _h.Queue();
        var execution = _h.ExecuteAsync(run);
        await inCall.Task;
        Assert.True(run.RequestCancellation(_h.Requester, _h.Now()).IsSuccess);

        _h.Clock.Advance(AgentRuntimeOptions.DefaultCancellationPoll);
        await execution;

        var cancelled = Assert.Single(_h.Store.Events.OfType<AgentRunStatusChanged>(), e => e.To == AgentRunStatus.Cancelled);
        Assert.Equal(Actor.Human(_h.Requester), cancelled.Actor);
        Assert.Equal(AgentRunStatus.Running, cancelled.From);
    }

    [Fact]
    public async Task PendingEffectsDiscardedOnCancel()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok());
        AgentRun? run = null;
        _h.Handle(async (context, token) =>
        {
            await context.Calls.CallAsync<TestOutput>(context.Run, _h.Plan(), _ => null, token);
            _h.CurrentEffects.Stage("question-comment");
            Assert.True(run!.RequestCancellation(_h.Requester, _h.Now()).IsSuccess);
            return AgentRunOutcome.Succeeded();
        });
        run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Empty(_h.Store.CommittedEffects);
        Assert.True(_h.Store.Discards > 0);
    }

    [Fact]
    public async Task UsageKeptOnCancel()
    {
        _h.Client.ThenReturn(ScriptedLlmClient.Ok(input: 70, output: 30));
        AgentRun? run = null;
        _h.Handle((context, token) => TwoCalls(context, () =>
            Assert.True(run!.RequestCancellation(_h.Requester, _h.Now()).IsSuccess), token));
        run = _h.Queue();

        await _h.ExecuteAsync(run);

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Equal(100, run.TokenUsage.Total);
        Assert.Equal("test-model", run.Model);
        var timeline = _h.Store.TimelineSnapshot();
        var call = Array.IndexOf(timeline, "call");
        Assert.Equal("commit:Running", timeline[call + 1]);
    }

    [Fact]
    public async Task QueuedRunCancelledBeforeDeliveryIsIgnored()
    {
        var run = _h.Queue();
        Assert.True(run.RequestCancellation(_h.Requester, _h.Now()).IsSuccess);
        var handler = _h.Handle((_, _) => Task.FromResult(AgentRunOutcome.Succeeded()));

        Assert.Equal(AgentRunExecutionResult.Ignored, await _h.ExecuteAsync(run));
        Assert.Equal(0, handler.Executions);
        Assert.Equal(Actor.Human(_h.Requester), Actor.Human(run.CancellationRequestedBy!.Value));
    }
}
