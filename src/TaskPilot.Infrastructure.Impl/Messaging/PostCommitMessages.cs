using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

/// <summary>
/// The messages of the current scope that wait for its unit of work to commit (ADR 0159). <c>PostCommitUnitOfWork</c> is the only
/// caller of <see cref="PublishAsync"/> and <see cref="Discard"/>.
/// </summary>
internal sealed partial class PostCommitMessages(
    IRepositorySyncDispatcher repositories, IAgentRunDispatcher agentRuns, IAgentDeliveryDispatcher deliveries,
    ILogger<PostCommitMessages> logger) : IPostCommitMessages
{
    /// <summary>The longest a save waits for all its messages together (C4).</summary>
    public static readonly TimeSpan PublishLimit = TimeSpan.FromSeconds(2);

    private readonly List<Pending> _pending = [];

    public void Add(SyncRepository message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _pending.Add(new(nameof(SyncRepository), ct => repositories.DispatchAsync(message, ct)));
    }

    public void Add(DeleteRepositoryClone message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _pending.Add(new(nameof(DeleteRepositoryClone), ct => repositories.DispatchAsync(message, ct)));
    }

    public void Add(RunAgentRun message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _pending.Add(new(nameof(RunAgentRun), ct => agentRuns.DispatchAsync(message.AgentRunId, message.Attempt, ct)));
    }

    public void Add(DeliverAgentRun message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _pending.Add(new(nameof(DeliverAgentRun), ct => deliveries.DispatchAsync(message, ct)));
    }

    public void Discard() => _pending.Clear();

    /// <summary>Takes the pending messages, then publishes them in order. Never throws: the save has already committed.</summary>
    public async Task PublishAsync()
    {
        if (_pending.Count == 0)
        {
            return;
        }

        Pending[] messages = [.. _pending];
        _pending.Clear();

        // Not the request token: a client that disconnects after the commit must not lose the message.
        using var limit = new CancellationTokenSource(PublishLimit);
        foreach (var message in messages)
        {
            try
            {
                limit.Token.ThrowIfCancellationRequested();

                // WaitAsync: a broker client that ignores the token is abandoned, it does not hold the request.
                await message.Publish(limit.Token).WaitAsync(limit.Token);
            }
            catch (Exception ex)
            {
                // The type only: an exception text of the broker client may name the host or the user.
                LogPublishFailed(message.Type, ex.GetType().Name);
            }
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Message {MessageType} was not published after the commit: {ExceptionType}")]
    private partial void LogPublishFailed(string messageType, string exceptionType);

    private sealed record Pending(string Type, Func<CancellationToken, Task> Publish);
}
