using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Projects;

internal sealed class ProjectRepository(TaskPilotDbContext dbContext) : IProjectRepository
{
    public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
        dbContext.Set<Project>()
            .Include(p => p.Accesses)
            .Include(p => p.RepositoryLink)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task AddAsync(Project project, CancellationToken cancellationToken = default) =>
        await dbContext.Set<Project>().AddAsync(project, cancellationToken);

    // DECISION: the aggregate is loaded through tracked reads, so change detection persists it; Update only attaches
    // an aggregate that is not yet tracked.
    public Task UpdateAsync(Project project, CancellationToken cancellationToken = default)
    {
        if (dbContext.Entry(project).State == EntityState.Detached)
        {
            dbContext.Set<Project>().Update(project);
        }

        return Task.CompletedTask;
    }

    // DECISION: keys are stored upper-case and the default SQL Server collation is case-insensitive, so key
    // uniqueness is case-insensitive.
    public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) =>
        dbContext.Set<Project>().AnyAsync(p => p.Key.Value == key.Value, cancellationToken);

    public async Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
        IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default)
    {
        var ids = teamIds.ToList();
        return await dbContext.Set<Project>()
            .AsNoTracking()
            .Include(p => p.Accesses)
            .Include(p => p.RepositoryLink)
            .AsSplitQuery()
            .Where(p => p.Accesses.Any(a => ids.Contains(a.Id)))
            .OrderBy(p => p.Name.Value)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        await dbContext.Set<Project>()
            .AsNoTracking()
            .Include(p => p.Accesses)
            .Include(p => p.RepositoryLink)
            .AsSplitQuery()
            .Where(p => p.Accesses.Any(a =>
                dbContext.Set<Team>().Any(t => t.Id == a.Id && t.Members.Any(m => m.Id == userId))))
            .OrderBy(p => p.Name.Value)
            .ToListAsync(cancellationToken);
}
