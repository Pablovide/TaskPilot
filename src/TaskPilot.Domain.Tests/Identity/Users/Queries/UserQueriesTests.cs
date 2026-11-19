using System.Text;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Queries;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users.Queries;

public class UserQueriesTests
{
    private readonly FakeUserReadStore _store = new();
    private readonly UserQueries _sut;

    public UserQueriesTests()
    {
        for (var i = 0; i < 5; i++)
        {
            _store.Rows.Add(new UserReadModel(
                Guid.NewGuid(), $"u{i}@example.com", $"User {i}", i == 0 ? Role.Admin : Role.Member, i != 4, IdentityTestData.Now.AddMinutes(i)));
        }

        _sut = new UserQueries(_store);
    }

    [Fact]
    public async Task ListReturnsOnePageAndACursorWhenMoreRowsExist()
    {
        var page = await _sut.ListAsync(null, null, 2, null);

        Assert.True(page.IsSuccess);
        Assert.Equal(["User 0", "User 1"], page.Value.Items.Select(u => u.DisplayName));
        Assert.NotNull(page.Value.NextCursor);
    }

    [Fact]
    public async Task ListFollowsTheCursorToTheLastPage()
    {
        var first = await _sut.ListAsync(null, null, 2, null);
        var second = await _sut.ListAsync(null, null, 2, first.Value.NextCursor);
        var third = await _sut.ListAsync(null, null, 2, second.Value.NextCursor);

        Assert.Equal(["User 2", "User 3"], second.Value.Items.Select(u => u.DisplayName));
        Assert.Equal(["User 4"], third.Value.Items.Select(u => u.DisplayName));
        Assert.Null(third.Value.NextCursor);
    }

    [Fact]
    public async Task ListWithExactlyOnePageHasNoCursor()
    {
        var page = await _sut.ListAsync(null, null, 5, null);

        Assert.Equal(5, page.Value.Items.Count);
        Assert.Null(page.Value.NextCursor);
    }

    [Fact]
    public async Task ListPassesTheFiltersToTheStore()
    {
        var admins = await _sut.ListAsync(Role.Admin, null, 50, null);
        var inactive = await _sut.ListAsync(null, false, 50, null);

        Assert.Single(admins.Value.Items);
        Assert.Equal("User 4", Assert.Single(inactive.Value.Items).DisplayName);
    }

    [Theory]
    [InlineData("!!not-base64!!")]
    [InlineData("eDoxMg==")]
    public async Task ListRejectsAMalformedCursor(string cursor)
    {
        var page = await _sut.ListAsync(null, null, 2, cursor);

        Assert.Equal(UserCommandErrors.CursorInvalid, page.Error);
    }

    [Fact]
    public async Task ListRejectsANegativeOffsetCursor()
    {
        var page = await _sut.ListAsync(null, null, 2, Convert.ToBase64String(Encoding.UTF8.GetBytes("o:-1")));

        Assert.Equal(UserCommandErrors.CursorInvalid, page.Error);
    }

    [Fact]
    public async Task GetReturnsTheUserAndTheirTeams()
    {
        var row = _store.Rows[2];
        var team = new UserTeamReadModel(Guid.NewGuid(), "Backend");
        _store.Teams[row.Id] = [team];

        var result = await _sut.GetAsync(row.Id);

        Assert.Equal(row, result.Value.User);
        Assert.Equal([team], result.Value.Teams);
    }

    [Fact]
    public async Task GetOfAUserWithoutTeamsHasAnEmptyList()
    {
        var result = await _sut.GetAsync(_store.Rows[0].Id);

        Assert.Empty(result.Value.Teams);
    }

    [Fact]
    public async Task GetOfAnUnknownUserIsNotFound()
    {
        var result = await _sut.GetAsync(Guid.NewGuid());

        Assert.Equal(IdentityErrors.UserNotFound, result.Error);
    }

    private sealed class FakeUserReadStore : IUserReadStore
    {
        public List<UserReadModel> Rows { get; } = [];

        public Task<IReadOnlyList<UserReadModel>> ListAsync(
            Role? role, bool? isActive, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserReadModel>>(Rows
                .Where(r => (role is null || r.Role == role) && (isActive is null || r.IsActive == isActive))
                .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Skip(skip).Take(take).ToList());

        public Task<UserReadModel?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.Id == userId));

        public Dictionary<Guid, List<UserTeamReadModel>> Teams { get; } = [];

        public Task<IReadOnlyList<UserTeamReadModel>> ListTeamsAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserTeamReadModel>>(Teams.TryGetValue(userId, out var teams) ? teams : []);
    }
}
