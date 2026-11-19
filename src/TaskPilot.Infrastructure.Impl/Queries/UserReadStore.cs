using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Queries;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Infrastructure.Queries;

internal sealed class UserReadStore(TaskPilotDbContext db) : IUserReadStore
{
    public async Task<IReadOnlyList<UserReadModel>> ListAsync(
        Role? role, bool? isActive, int skip, int take, CancellationToken cancellationToken)
    {
        var users = db.Set<User>().AsNoTracking();
        if (role is { } r) users = users.Where(u => u.Role == r);
        if (isActive is { } active) users = users.Where(u => u.IsActive == active);

        return await users.OrderBy(u => u.CreatedAt).ThenBy(u => u.Id).Skip(skip).Take(take)
            .Select(u => new UserReadModel(u.Id.Value, u.Email.Value, u.DisplayName.Value, u.Role, u.IsActive, u.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<UserReadModel?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var id = new UserId(userId);
        return await db.Set<User>().AsNoTracking().Where(u => u.Id == id)
            .Select(u => new UserReadModel(u.Id.Value, u.Email.Value, u.DisplayName.Value, u.Role, u.IsActive, u.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Typed id comparison (3.1 L16): `m.Id.Value == userId` is not translatable by EF.
    public async Task<IReadOnlyList<UserTeamReadModel>> ListTeamsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var member = new UserId(userId);
        var rows = await db.Set<Team>().AsNoTracking().Where(t => t.Members.Any(m => m.Id == member))
            .Select(t => new { Id = t.Id.Value, Name = t.Name.Value })
            .ToListAsync(cancellationToken);
        return rows.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Id)
            .Select(t => new UserTeamReadModel(t.Id, t.Name)).ToList();
    }
}
