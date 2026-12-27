using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Infrastructure.Persistence;

/// <summary>
/// Decorates the unit of work (ADR 0159): the messages that in-process handlers collected during a save are published after it
/// committed, and dropped when it throws, returns a failure or the changes are discarded.
/// </summary>
internal sealed class PostCommitUnitOfWork(IOptimisticUnitOfWork inner, PostCommitMessages messages) : IOptimisticUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        int saved;
        try
        {
            saved = await inner.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            messages.Discard();
            throw;
        }

        await messages.PublishAsync();
        return saved;
    }

    public Task<Result> SaveChangesAsync<TId>(
        AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull =>
        SaveThenPublishAsync(() => inner.SaveChangesAsync(aggregate, expectedVersion, cancellationToken));

    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) =>
        SaveThenPublishAsync(() => inner.SaveCheckedAsync(cancellationToken));

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull => inner.GetLoadedVersion(aggregate);

    public void DiscardChanges()
    {
        messages.Discard();
        inner.DiscardChanges();
    }

    private async Task<Result> SaveThenPublishAsync(Func<Task<Result>> save)
    {
        Result result;
        try
        {
            result = await save();
        }
        catch
        {
            messages.Discard();
            throw;
        }

        if (result.IsFailure)
        {
            messages.Discard();
            return result;
        }

        await messages.PublishAsync();
        return result;
    }
}
