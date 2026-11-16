using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Infrastructure.Queries;

internal static class ProjectVisibility
{
    /// <summary>
    /// The single read-side visibility rule (ADR 0053): an administrator sees every project, a member sees the projects
    /// that grant access to a team they belong to. Mirrors <c>Project.HasAccess</c>; keep both in step.
    /// </summary>
    // DECISION: compare strongly typed ids (translated through the value converter); `m.Id.Value == userId` is not translatable and
    // made every member query fail with 500 (found by the task 3.1 API e2e; admins short-circuit on isAdmin and never hit it).
    public static IQueryable<Project> VisibleTo(this IQueryable<Project> projects, TaskPilotDbContext db, Guid userId, bool isAdmin)
    {
        var member = new UserId(userId);
        return projects.Where(p => isAdmin ||
            p.Accesses.Any(a => db.Set<Team>().Any(t => t.Id == a.Id && t.Members.Any(m => m.Id == member))));
    }
}
