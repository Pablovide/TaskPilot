using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.Primitives;

/// <summary>
/// Unit of work with atomic optimistic concurrency (ADR 0070, implements ADR 0039). Versions are the numeric contract
/// version (the <c>ETag</c> value). No persistence type crosses this port: a token mismatch is a failed
/// <see cref="Result"/> carrying <see cref="ConcurrencyErrors.PreconditionFailed"/>.
/// </summary>
public interface IOptimisticUnitOfWork : IUnitOfWork
{
    /// <summary>Version the tracked <paramref name="aggregate"/> was loaded with. Throws when it is not tracked.</summary>
    long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull;

    /// <summary>
    /// Saves using <paramref name="expectedVersion"/> as the original value of <paramref name="aggregate"/>'s concurrency
    /// token, so the UPDATE only succeeds if the row still has that version. Every other tracked aggregate (for example
    /// the Project of a CreateTask) is checked against the version it was loaded with.
    /// </summary>
    Task<Result> SaveChangesAsync<TId>(
        AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull;

    /// <summary>Saves checking every tracked aggregate against the version it was loaded with (append-only operations).</summary>
    Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default);

    /// <summary>Forgets every tracked entity and pending event so a retry starts from a fresh load (A4).</summary>
    void DiscardChanges();
}
