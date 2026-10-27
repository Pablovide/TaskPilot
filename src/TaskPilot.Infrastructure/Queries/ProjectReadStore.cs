using Microsoft.EntityFrameworkCore;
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
        var projects = db.Set<Project>().AsNoTracking().Where(p => role == Role.Admin ||
            p.Accesses.Any(a => db.Set<Team>().Any(t => t.Id == a.Id && t.Members.Any(m => m.Id.Value == userId))));
        if (!includeArchived) projects = projects.Where(p => !p.Archived);

        return await projects.OrderBy(p => p.Name.Value).Select(p => new ProjectReadModel(p.Id.Value, p.Name.Value,
            p.Key.Value, p.Description, p.CreatedAt, p.Archived, p.RepositoryLink != null, role,
            p.Accesses.SelectMany(a => db.Set<Team>().Where(t => t.Id == a.Id).SelectMany(t => t.Members.Select(m => m.Id.Value))).Distinct().Count(),
            db.Set<TaskItem>().Count(t => t.ProjectId == p.Id && t.Status != TaskStatus.Done),
            db.Set<TaskItem>().Count(t => t.ProjectId == p.Id),
            db.Set<ActivityEntry>().Where(a => db.Set<TaskItem>().Any(t => t.ProjectId == p.Id && t.Id == a.TaskItemId))
                .Select(a => (DateTimeOffset?)a.OccurredAt).Max())).ToListAsync(cancellationToken);
    }
}
