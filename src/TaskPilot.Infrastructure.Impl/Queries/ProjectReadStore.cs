using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Infrastructure.Persistence;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Infrastructure.Queries;

internal sealed class ProjectReadStore(TaskPilotDbContext db) : IProjectReadStore
{
    public async Task<IReadOnlyList<ProjectReadModel>> ListForUserAsync(Guid userId, Role role, bool includeArchived,
        CancellationToken cancellationToken)
    {
        var projects = db.Set<Project>().AsNoTracking().VisibleTo(db, userId, role == Role.Admin);
        if (!includeArchived) projects = projects.Where(p => !p.Archived);

        return await ToReadModel(projects.OrderBy(p => p.Name.Value), role).ToListAsync(cancellationToken);
    }

    public async Task<ProjectReadModel?> GetAsync(Guid projectId, Guid userId, Role role, CancellationToken cancellationToken)
    {
        var id = new ProjectId(projectId);
        var projects = db.Set<Project>().AsNoTracking().VisibleTo(db, userId, role == Role.Admin).Where(p => p.Id == id);
        return await ToReadModel(projects, role).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<bool> TeamExistsAsync(Guid teamId, CancellationToken cancellationToken)
    {
        var id = new TeamId(teamId);
        return db.Set<Team>().AnyAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ProjectAccessReadModel>> ListAccessAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var id = new ProjectId(projectId);
        return await db.Set<Project>().AsNoTracking().Where(p => p.Id == id)
            .SelectMany(p => p.Accesses)
            .OrderBy(a => a.GrantedAt).ThenBy(a => a.Id)
            .Select(a => new ProjectAccessReadModel(a.Id.Value, a.GrantedBy.Value, a.GrantedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ProjectMemberReadModel>> ListMembersAsync(
        Guid projectId, int skip, int take, CancellationToken cancellationToken)
    {
        var id = new ProjectId(projectId);
        var memberIds = db.Set<Project>().Where(p => p.Id == id)
            .SelectMany(p => p.Accesses)
            .SelectMany(a => db.Set<Team>().Where(t => t.Id == a.Id).SelectMany(t => t.Members.Select(m => m.Id)))
            .Distinct();

        // Ordered by display name then id (ADR 0037 addendum); the email is never selected.
        return await db.Set<User>().AsNoTracking().Where(u => memberIds.Contains(u.Id))
            .OrderBy(u => u.DisplayName.Value).ThenBy(u => u.Id)
            .Skip(skip).Take(take)
            .Select(u => new ProjectMemberReadModel(u.Id.Value, u.DisplayName.Value, u.IsActive))
            .ToListAsync(cancellationToken);
    }

    // The one projection of ProjectDto (list and get), so both answer the same derived fields.
    private IQueryable<ProjectReadModel> ToReadModel(IQueryable<Project> projects, Role role) =>
        projects.Select(p => new ProjectReadModel(p.Id.Value, p.Name.Value,
            p.Key.Value, p.Description, p.CreatedAt, p.Archived, p.RepositoryLink != null, role,
            p.Accesses.SelectMany(a => db.Set<Team>().Where(t => t.Id == a.Id).SelectMany(t => t.Members.Select(m => m.Id.Value))).Distinct().Count(),
            db.Set<TaskItem>().Count(t => t.ProjectId == p.Id && t.Status != TaskStatus.Done),
            db.Set<TaskItem>().Count(t => t.ProjectId == p.Id),
            db.Set<ActivityEntry>().Where(a => db.Set<TaskItem>().Any(t => t.ProjectId == p.Id && t.Id == a.TaskItemId))
                .Select(a => (DateTimeOffset?)a.OccurredAt).Max()));
}
