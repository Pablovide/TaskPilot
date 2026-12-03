using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Agents;

internal sealed class RefinementRoundRepository(TaskPilotDbContext context) : IRefinementRoundRepository
{
    public Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default) =>
        context.Set<RefinementRound>()
            .Include(r => r.Questions)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(round);
        await context.Set<RefinementRound>().AddAsync(round, cancellationToken);
    }

    // DECISION: keys are client-assigned, so DbSet.Update on a tracked graph would mark new children Modified (UPDATE
    // of a missing row); a tracked round is left to change detection, which inserts new children. A detached round (for
    // example one from the untracked GetByTaskAsync) has no loaded row version: attaching it would save `WHERE Version IS NULL`
    // and fail as a fake concurrency conflict (3.6 M7), so it is refused (review 1 R1-06).
    public Task UpdateAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(round);
        DetachedAggregate.ThrowIfDetached(context, round);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(round);
        context.Set<RefinementRound>().Remove(round);
        return Task.CompletedTask;
    }

    public Task<int> CountByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        context.Set<RefinementRound>().CountAsync(r => r.TaskItemId == taskItemId, cancellationToken);

    public async Task<IReadOnlyList<RefinementRound>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        await context.Set<RefinementRound>()
            .AsNoTracking()
            .Include(r => r.Questions)
            .Where(r => r.TaskItemId == taskItemId)
            .OrderBy(r => r.RoundNumber)
            .ToListAsync(cancellationToken);

    public Task<RefinementRound?> GetLatestOpenByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        context.Set<RefinementRound>()
            .Include(r => r.Questions)
            .Where(r => r.TaskItemId == taskItemId && r.Outcome == RefinementOutcome.Open)
            .OrderByDescending(r => r.RoundNumber)
            .FirstOrDefaultAsync(cancellationToken);
}
