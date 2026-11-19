using System.Globalization;
using System.Text;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Queries;

namespace TaskPilot.Domain.Identity.Users;

public sealed class UserQueries(IUserReadStore store)
{
    public async Task<Result<UserReadPage>> ListAsync(Role? role, bool? isActive, int limit, string? cursor,
        CancellationToken cancellationToken = default)
    {
        if (!TryDecode(cursor, out var skip))
        {
            return Result.Failure<UserReadPage>(UserCommandErrors.CursorInvalid);
        }

        var rows = await store.ListAsync(role, isActive, skip, limit + 1, cancellationToken);
        return Result.Success(rows.Count > limit
            ? new UserReadPage(rows.Take(limit).ToList(), Convert.ToBase64String(Encoding.UTF8.GetBytes($"o:{skip + limit}")))
            : new UserReadPage(rows, null));
    }

    // U5: GetUser returns the user's teams (lead M12; contract schema UserDetail).
    public async Task<Result<UserDetailReadModel>> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await store.GetAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<UserDetailReadModel>(IdentityErrors.UserNotFound);
        }

        var teams = await store.ListTeamsAsync(userId, cancellationToken);
        return Result.Success(new UserDetailReadModel(user, teams));
    }

    // DECISION: same opaque base64 offset cursor ("o:<n>") as TaskQueries; the order (createdAt, id) is total, so offsets are stable.
    private static bool TryDecode(string? cursor, out int skip)
    {
        skip = 0;
        if (string.IsNullOrEmpty(cursor)) return true;
        try
        {
            var text = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return text.StartsWith("o:", StringComparison.Ordinal)
                && int.TryParse(text.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out skip);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
