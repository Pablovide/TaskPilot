using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Queries;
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
}
