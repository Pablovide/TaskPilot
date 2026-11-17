using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Domain.Tests.Projects.Queries;

internal sealed class FakeProjectReadStore : IProjectReadStore
{
    public List<ProjectReadModel> Projects { get; } = [];

    public List<Guid> Teams { get; } = [];

    public List<ProjectAccessReadModel> Access { get; } = [];

    public List<ProjectMemberReadModel> Members { get; } = [];

    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<ProjectReadModel>> ListForUserAsync(Guid userId, Role role, bool includeArchived, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ProjectReadModel>>(Projects);

    public Task<ProjectReadModel?> GetAsync(Guid projectId, Guid userId, Role role, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(GetAsync));
        return Task.FromResult(Projects.FirstOrDefault(p => p.Id == projectId));
    }

    public Task<bool> TeamExistsAsync(Guid teamId, CancellationToken cancellationToken) => Task.FromResult(Teams.Contains(teamId));

    public Task<IReadOnlyList<ProjectAccessReadModel>> ListAccessAsync(Guid projectId, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(ListAccessAsync));
        return Task.FromResult<IReadOnlyList<ProjectAccessReadModel>>(Access);
    }

    public Task<IReadOnlyList<ProjectMemberReadModel>> ListMembersAsync(Guid projectId, int skip, int take, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(ListMembersAsync));
        return Task.FromResult<IReadOnlyList<ProjectMemberReadModel>>(Members.Skip(skip).Take(take).ToList());
    }
}
