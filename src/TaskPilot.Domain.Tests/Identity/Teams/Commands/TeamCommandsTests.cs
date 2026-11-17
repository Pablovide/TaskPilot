using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

namespace TaskPilot.Domain.Tests.Identity.Teams.Commands;

public class TeamCommandsTests
{
    private static readonly DateTimeOffset Now = IdentityTestData.Now;
    private readonly InMemoryTeamRepository _teams = new();
    private readonly FakeUserRepository _users = new();
    private readonly FakeOptimisticUnitOfWork _uow = new();

    private TeamCommands Sut => new(_teams, _users, _uow);

    private Team AddTeam(string name = "Core")
    {
        var team = Team.Create(TeamName.Create(name).Value, false, Now).Value;
        _teams.Items.Add(team);
        return team;
    }

    private User AddUser(bool active = true)
    {
        var admin = IdentityTestData.InitialAdmin();
        var user = IdentityTestData.UserCreatedBy(admin, Role.Member, $"{Guid.NewGuid():N}@example.com");
        if (!active)
        {
            user.Deactivate(Now, 2);
        }

        _users.Items.Add(user);
        return user;
    }

    [Fact]
    public async Task CreateStoresTheTeamAndReturnsIt()
    {
        var result = await Sut.CreateAsync("  Platform ", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Platform", result.Value.Name);
        Assert.Empty(result.Value.Members);
        Assert.Single(_teams.Items);
        Assert.Equal(1, _uow.SuccessfulSaves);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateRejectsAnEmptyName(string? name)
    {
        var result = await Sut.CreateAsync(name, Now);

        Assert.Equal(IdentityErrors.TeamNameInvalid, result.Error);
        Assert.Empty(_teams.Items);
    }

    [Fact]
    public async Task CreateRejectsANameOver100Characters() =>
        Assert.Equal(IdentityErrors.TeamNameInvalid, (await Sut.CreateAsync(new string('a', 101), Now)).Error);

    [Fact]
    public async Task CreateAccepts100Characters() =>
        Assert.True((await Sut.CreateAsync(new string('a', 100), Now)).IsSuccess);

    [Fact]
    public async Task CreateRejectsADuplicateName()
    {
        AddTeam("Core");

        var result = await Sut.CreateAsync("Core", Now);

        Assert.Equal(IdentityErrors.TeamNameTaken, result.Error);
        Assert.Single(_teams.Items);
    }

    [Fact]
    public async Task CreateAnswersConflictWhenTheSaveRaces()
    {
        _uow.FailNextSaves = 1;

        var result = await Sut.CreateAsync("Core", Now);

        Assert.Equal(ConcurrencyErrors.Conflict, result.Error);
        Assert.Equal(1, _uow.Discards);
    }

    [Fact]
    public async Task AddMemberJoinsTheUser()
    {
        var team = AddTeam();
        var user = AddUser();

        var result = await Sut.AddMemberAsync(team.Id, user.Id, Now);

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value.Members, m => m.UserId == user.Id.Value && m.JoinedAt == Now);
        Assert.True(team.HasMember(user.Id));
    }

    [Fact]
    public async Task AddMemberAllowsAnInactiveUser()
    {
        var team = AddTeam();
        var user = AddUser(active: false);

        Assert.True((await Sut.AddMemberAsync(team.Id, user.Id, Now)).IsSuccess);
    }

    [Fact]
    public async Task AddMemberToAMissingTeamIsNotFound()
    {
        var user = AddUser();

        Assert.Equal(AuthErrors.TeamNotFound, (await Sut.AddMemberAsync(TeamId.New(), user.Id, Now)).Error);
    }

    [Fact]
    public async Task AddMissingUserIsNotFound()
    {
        var team = AddTeam();

        Assert.Equal(IdentityErrors.UserNotFound, (await Sut.AddMemberAsync(team.Id, UserId.New(), Now)).Error);
        Assert.Empty(team.Members);
    }

    [Fact]
    public async Task AddAnEmptyUserIdIsUserNotFoundNotACrash()
    {
        var team = AddTeam();

        Assert.Equal(IdentityErrors.UserNotFound, (await Sut.AddMemberAsync(team.Id, new UserId(Guid.Empty), Now)).Error);
    }

    [Fact]
    public async Task AddADuplicateMemberIsAConflict()
    {
        var team = AddTeam();
        var user = AddUser();
        await Sut.AddMemberAsync(team.Id, user.Id, Now);

        var result = await Sut.AddMemberAsync(team.Id, user.Id, Now);

        Assert.Equal(IdentityErrors.MemberAlreadyInTeam, result.Error);
        Assert.Single(team.Members);
    }

    [Fact]
    public async Task AddMemberAnswersConflictWhenTheSaveRaces()
    {
        var team = AddTeam();
        var user = AddUser();
        _uow.FailNextSaves = 1;

        Assert.Equal(ConcurrencyErrors.Conflict, (await Sut.AddMemberAsync(team.Id, user.Id, Now)).Error);
    }

    [Fact]
    public async Task RemoveMemberLeavesTheTeam()
    {
        var team = AddTeam();
        var user = AddUser();
        await Sut.AddMemberAsync(team.Id, user.Id, Now);

        var result = await Sut.RemoveMemberAsync(team.Id, user.Id);

        Assert.True(result.IsSuccess);
        Assert.False(team.HasMember(user.Id));
    }

    [Fact]
    public async Task RemoveFromAMissingTeamIsNotFound() =>
        Assert.Equal(AuthErrors.TeamNotFound, (await Sut.RemoveMemberAsync(TeamId.New(), UserId.New())).Error);

    [Fact]
    public async Task RemoveANonMemberIsNotFound()
    {
        var team = AddTeam();

        Assert.Equal(IdentityErrors.MemberNotInTeam, (await Sut.RemoveMemberAsync(team.Id, UserId.New())).Error);
    }

    [Fact]
    public async Task RemoveMemberAnswersConflictWhenTheSaveRaces()
    {
        var team = AddTeam();
        var user = AddUser();
        await Sut.AddMemberAsync(team.Id, user.Id, Now);
        _uow.FailNextSaves = 1;

        Assert.Equal(ConcurrencyErrors.Conflict, (await Sut.RemoveMemberAsync(team.Id, user.Id)).Error);
    }
}
