using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

/// <summary>
/// <see cref="IOptimisticUnitOfWork"/> that loses the first <see cref="FailFirstSaves"/> saves to a concurrent writer and, like EF,
/// forgets the tracked state on <c>DiscardChanges</c> (the test supplies what "forget" means in <see cref="OnDiscard"/>).
/// </summary>
internal sealed class RollbackUnitOfWork : IOptimisticUnitOfWork
{
    public int FailFirstSaves { get; set; }

    public int SaveAttempts { get; private set; }

    public Action? OnDiscard { get; set; }

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull => 1;

    public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull =>
        Task.FromResult(++SaveAttempts <= FailFirstSaves ? Result.Failure(ConcurrencyErrors.PreconditionFailed) : Result.Success());

    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);

    public void DiscardChanges() => OnDiscard?.Invoke();
}
