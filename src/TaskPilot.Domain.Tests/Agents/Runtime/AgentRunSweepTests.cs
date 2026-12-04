using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>R5, C5, C9 (ADR 0116): old Queued runs are re-published, stale Running runs interrupted (re-queued, failed at the
/// limit or cancelled when a human asked), each in its own unit of work, published after commit, idempotently.</summary>
public class AgentRunSweepTests
{
    private readonly RuntimeHarness _h = new();
    private readonly AgentRunSweep _sweep;

    public AgentRunSweepTests()
    {
        _sweep = new AgentRunSweep(_h.Services, _h.Runs, AgentRunSweepOptions.Default);
    }

    private Task<AgentRunSweepResult> SweepAfterAsync(TimeSpan elapsed)
    {
        _h.Clock.Advance(elapsed);
        return _sweep.SweepAsync(_h.Now, CancellationToken.None);
    }

    private static readonly TimeSpan PastEveryThreshold = TimeSpan.FromSeconds(121);

    [Fact]
    public async Task RepublishesOldQueued()
    {
        var old = _h.Queue();
        _h.Clock.Advance(TimeSpan.FromSeconds(100));
        var recent = _h.Queue();

        var result = await SweepAfterAsync(TimeSpan.FromSeconds(30));

        Assert.Equal([(old.Id, 0)], _h.Dispatcher.Published);
        Assert.Equal(AgentRunStatus.Queued, old.Status);
        Assert.Equal(AgentRunStatus.Queued, recent.Status);
        Assert.Equal(1, result.Republished);
        Assert.Equal(0, _h.Store.Commits);
    }

    [Fact]
    public async Task InterruptsStaleRunningAndRepublishesNextAttempt()
    {
        var run = _h.Running();

        var result = await SweepAfterAsync(PastEveryThreshold);

        Assert.Equal(AgentRunStatus.Queued, run.Status);
        Assert.Equal(1, run.Attempt);
        Assert.Equal([(run.Id, 1)], _h.Dispatcher.Published);
        Assert.Equal(1, result.Requeued);
        // Published after the commit (messaging.md).
        Assert.Equal("commit:Queued", Assert.Single(_h.Store.TimelineSnapshot()));
    }

    [Fact]
    public async Task RunningRunWithFreshHeartbeatIsLeftAlone()
    {
        var run = _h.Running();
        _h.Clock.Advance(TimeSpan.FromSeconds(100));
        Assert.True(run.Heartbeat(_h.Now()).IsSuccess);

        var result = await SweepAfterAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Empty(_h.Dispatcher.Published);
        Assert.Equal(0, result.Found);
    }

    [Fact]
    public async Task FailsAtMaxAttempts()
    {
        var run = _h.Running(limits: RunLimits.Create(maxAttempts: 1).Value);

        var result = await SweepAfterAsync(PastEveryThreshold);

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Equal("Worker interrupted too many times.", run.FailureReason);
        Assert.Empty(_h.Dispatcher.Published);
        Assert.Equal(1, result.Failed);
    }

    [Fact]
    public async Task CancelsStaleRunningWithRequest()
    {
        var run = _h.Running();
        Assert.True(run.RequestCancellation(_h.Requester, _h.Now()).IsSuccess);

        var result = await SweepAfterAsync(PastEveryThreshold);

        Assert.Equal(AgentRunStatus.Cancelled, run.Status);
        Assert.Empty(_h.Dispatcher.Published);
        Assert.Equal(1, result.Cancelled);
        var cancelled = Assert.Single(_h.Store.Events.OfType<AgentRunStatusChanged>());
        Assert.Equal(Actor.Human(_h.Requester), cancelled.Actor);
    }

    [Fact]
    public async Task IsIdempotent()
    {
        var running = _h.Running();
        var terminal = _h.Running();
        Assert.True(terminal.Fail("x", _h.Now()).IsSuccess);

        await SweepAfterAsync(PastEveryThreshold);
        var second = await _sweep.SweepAsync(_h.Now, CancellationToken.None);

        // The second sweep changes nothing: the re-queued run only gets the same notice again (a no-op for the consumer).
        Assert.Equal(AgentRunStatus.Queued, running.Status);
        Assert.Equal(1, running.Attempt);
        Assert.Equal([(running.Id, 1), (running.Id, 1)], _h.Dispatcher.Published);
        Assert.Equal(1, _h.Store.Commits);
        Assert.Equal(1, second.Republished);
        Assert.Equal(AgentRunStatus.Failed, terminal.Status);
    }

    [Fact]
    public async Task AConflictingSaveSkipsTheRunWithoutPublishing()
    {
        _h.Running();
        _h.Store.SaveFailures.Enqueue(TaskPilot.Domain.Common.ConcurrencyErrors.PreconditionFailed);

        var result = await SweepAfterAsync(PastEveryThreshold);

        Assert.Empty(_h.Dispatcher.Published);
        Assert.Equal(1, result.Skipped);
    }

    [Fact]
    public async Task OneBrokenRunDoesNotStopTheOthers()
    {
        var first = _h.Queue();
        var second = _h.Queue();
        var dispatcher = new ThrowOnceDispatcher(first.Id, _h.Dispatcher);
        _h.Services.Singleton<IAgentRunDispatcher>(dispatcher);

        var result = await SweepAfterAsync(PastEveryThreshold);

        Assert.Equal(1, result.Errors);
        Assert.Equal([(second.Id, 0)], _h.Dispatcher.Published);
    }

    private sealed class ThrowOnceDispatcher(AgentRunId failing, FakeAgentRunDispatcher inner) : IAgentRunDispatcher
    {
        public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default) =>
            agentRunId == failing
                ? throw new InvalidOperationException("broker down")
                : inner.DispatchAsync(agentRunId, attempt, cancellationToken);
    }
}
