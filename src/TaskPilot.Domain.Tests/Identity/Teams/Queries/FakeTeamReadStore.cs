using TaskPilot.Domain.Identity.Teams.Queries;

namespace TaskPilot.Domain.Tests.Identity.Teams.Queries;

/// <summary>Visibility is modelled like the real store: admin sees all, a member only teams listing them.</summary>
internal sealed class FakeTeamReadStore : ITeamReadStore
{
    public List<TeamReadModel> Teams { get; } = [];

    private IEnumerable<TeamReadModel> Visible(Guid userId, bool isAdmin) =>
        Teams.Where(t => isAdmin || t.Members.Any(m => m.UserId == userId));

    public Task<IReadOnlyList<TeamReadModel>> ListForUserAsync(Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TeamReadModel>>(Visible(userId, isAdmin).ToList());

    public Task<TeamReadModel?> GetAsync(Guid teamId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
        Task.FromResult(Visible(userId, isAdmin).FirstOrDefault(t => t.Id == teamId));
}
