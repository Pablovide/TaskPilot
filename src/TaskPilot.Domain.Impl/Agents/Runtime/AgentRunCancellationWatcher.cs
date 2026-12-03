using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// Turns a human's cancellation request (C5, <c>AgentRun.CancellationRequestedAt</c>) into a cancelled token (R5). It reads the
/// row afresh in a scope of its own before every model call and every <c>CancellationPoll</c> (2 s) while a call runs.
/// </summary>
internal sealed class AgentRunCancellationWatcher(
    AgentRunSession session,
    IAgentRunLog log,
    TimeProvider clock,
    TimeSpan poll) : IDisposable
{
    private readonly CancellationTokenSource _source = new();

    /// <summary>Cancelled once a request was seen; linked into the handler's token.</summary>
    public CancellationToken Token => _source.Token;

    public bool IsRequested => RequestedBy is not null;

    public UserId? RequestedBy { get; private set; }

    /// <summary>Between calls: reads the row; when a request is pending, cancels the token (the caller's linked token follows).</summary>
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (IsRequested)
        {
            return;
        }

        var snapshot = await session.ReadAsync(cancellationToken);
        if (snapshot?.CancellationRequestedBy is { } by)
        {
            RequestedBy = by;
            await _source.CancelAsync();
        }
    }

    /// <summary>During a call: polls until a request is seen or <paramref name="stop"/> fires; a failed read is logged and retried.</summary>
    public async Task PollAsync(CancellationToken stop)
    {
        try
        {
            while (!IsRequested)
            {
                await Task.Delay(poll, clock, stop);
                try
                {
                    await CheckAsync(stop);
                }
                catch (Exception exception) when (!stop.IsCancellationRequested)
                {
                    log.Warning("CancellationPollFailed", session.Run.Id, exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
    }

    public void Dispose() => _source.Dispose();
}
