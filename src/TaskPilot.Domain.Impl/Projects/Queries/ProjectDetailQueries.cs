using System.Globalization;
using System.Text;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Access;

namespace TaskPilot.Domain.Projects.Queries;

/// <summary>
/// GetProject, ListProjectAccess, ListProjectMembers (U3, U7): every operation first passes <see cref="ProjectAccessGuard"/>, so a
/// missing or inaccessible project is the same 404 <see cref="ProjectErrors.NotFound"/>. ListProjects stays in <see cref="ProjectQueries"/>.
/// </summary>
public sealed class ProjectDetailQueries(ProjectAccessGuard guard, IProjectReadStore store)
{
    public async Task<Result<ProjectReadModel>> GetAsync(
        ProjectId projectId, UserId userId, Role role, CancellationToken cancellationToken = default)
    {
        var loaded = await guard.GetProjectAsync(projectId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<ProjectReadModel>(loaded.Error);
        }

        var project = await store.GetAsync(projectId.Value, userId.Value, role, cancellationToken);
        return project is null ? Result.Failure<ProjectReadModel>(ProjectErrors.NotFound) : Result.Success(project);
    }

    public async Task<Result<IReadOnlyList<ProjectAccessReadModel>>> ListAccessAsync(
        ProjectId projectId, CancellationToken cancellationToken = default)
    {
        var loaded = await guard.GetProjectAsync(projectId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<IReadOnlyList<ProjectAccessReadModel>>(loaded.Error);
        }

        return Result.Success(await store.ListAccessAsync(projectId.Value, cancellationToken));
    }

    public async Task<Result<ProjectMemberPage>> ListMembersAsync(
        ProjectId projectId, int limit, string? cursor, CancellationToken cancellationToken = default)
    {
        var loaded = await guard.GetProjectAsync(projectId, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<ProjectMemberPage>(loaded.Error);
        }

        if (!TryDecode(cursor, out var skip))
        {
            return Result.Failure<ProjectMemberPage>(ProjectErrors.CursorInvalid);
        }

        // DECISION: same opaque offset cursor as TaskQueries ("o:<n>"); the store returns limit + 1 rows to detect a next page.
        var rows = await store.ListMembersAsync(projectId.Value, skip, limit + 1, cancellationToken);
        return Result.Success(rows.Count > limit
            ? new ProjectMemberPage(rows.Take(limit).ToList(), Convert.ToBase64String(Encoding.UTF8.GetBytes($"o:{skip + limit}")))
            : new ProjectMemberPage(rows, null));
    }

    private static bool TryDecode(string? cursor, out int skip)
    {
        skip = 0;
        if (string.IsNullOrEmpty(cursor))
        {
            return true;
        }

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
