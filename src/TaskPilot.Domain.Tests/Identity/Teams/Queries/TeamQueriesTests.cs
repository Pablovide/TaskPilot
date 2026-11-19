using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Teams.Queries;

namespace TaskPilot.Domain.Tests.Identity.Teams.Queries;

public class TeamQueriesTests
{
    private static readonly Guid Member = Guid.NewGuid();
    private readonly FakeTeamReadStore _store = new();
    private readonly TeamReadModel _mine;
    private readonly TeamReadModel _other;

    public TeamQueriesTests()
    {
        _mine = new TeamReadModel(Guid.NewGuid(), "Mine", [new TeamMemberReadModel(Member, DateTimeOffset.UnixEpoch)]);
        _other = new TeamReadModel(Guid.NewGuid(), "Other", []);
        _store.Teams.AddRange([_mine, _other]);
    }

    private TeamQueries Sut => new(_store);

    [Fact]
    public async Task AdminListsEveryTeam() =>
        Assert.Equal([_mine, _other], await Sut.ListAsync(Guid.NewGuid(), true));

    [Fact]
    public async Task MemberListsOnlyTheirTeams() =>
        Assert.Equal([_mine], await Sut.ListAsync(Member, false));

    [Fact]
    public async Task AdminGetsAnyTeam()
    {
        var result = await Sut.GetAsync(_other.Id, Guid.NewGuid(), true);

        Assert.True(result.IsSuccess);
        Assert.Equal(_other, result.Value);
    }

    [Fact]
    public async Task MemberGetsTheirTeam() =>
        Assert.True((await Sut.GetAsync(_mine.Id, Member, false)).IsSuccess);

    [Fact]
    public async Task MemberGetsNotFoundForATeamTheyAreNotIn() =>
        Assert.Equal(AuthErrors.TeamNotFound, (await Sut.GetAsync(_other.Id, Member, false)).Error);

    [Fact]
    public async Task MissingTeamIsNotFoundForAnAdmin() =>
        Assert.Equal(AuthErrors.TeamNotFound, (await Sut.GetAsync(Guid.NewGuid(), Guid.NewGuid(), true)).Error);

    [Fact]
    public void TeamNotFoundUsesTheContractCode() =>
        Assert.Equal("Common.NotFound", AuthErrors.TeamNotFound.Code);
}
