using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Teams;

namespace TaskPilot.Domain.Tests.Identity.Teams;

public class TeamTests
{
    private static readonly DateTimeOffset Now = IdentityTestData.Now;

    private static Team NewTeam() => Team.Create(TeamName.Create("Platform").Value, nameTaken: false, Now).Value;

    [Fact]
    public void CreateValidInputBuildsEmptyTeamAndRaisesTeamCreated()
    {
        var result = Team.Create(TeamName.Create("Platform").Value, nameTaken: false, Now);

        Assert.True(result.IsSuccess);
        var team = result.Value;
        Assert.NotEqual(default, team.Id);
        Assert.Equal("Platform", team.Name.Value);
        Assert.Empty(team.Members);
        var created = Assert.IsType<TeamCreated>(Assert.Single(team.DomainEvents));
        Assert.Equal(team.Id, created.TeamId);
        Assert.Equal(Now, created.OccurredAt);
    }

    [Fact]
    public void CreateNameTakenFailsWithoutEvent()
    {
        var result = Team.Create(TeamName.Create("Platform").Value, nameTaken: true, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TeamNameTaken, result.Error);
    }

    [Fact]
    public void CreateNullNameThrows()
    {
        Assert.Throws<ArgumentNullException>(() => Team.Create(null!, nameTaken: false, Now));
    }

    [Fact]
    public void AddMemberRecordsMemberWithJoinTime()
    {
        var team = NewTeam();
        var userId = UserId.New();

        var result = team.AddMember(userId, Now);

        Assert.True(result.IsSuccess);
        var member = Assert.Single(team.Members);
        Assert.Equal(userId, member.Id);
        Assert.Equal(Now, member.JoinedAt);
        Assert.True(team.HasMember(userId));
    }

    [Fact]
    public void AddMemberDuplicateFailsAndKeepsSingleMember()
    {
        var team = NewTeam();
        var userId = UserId.New();
        team.AddMember(userId, Now);

        var result = team.AddMember(userId, Now.AddDays(1));

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.MemberAlreadyInTeam, result.Error);
        var member = Assert.Single(team.Members);
        Assert.Equal(Now, member.JoinedAt);
    }

    [Fact]
    public void AddMemberEmptyUserIdThrows()
    {
        var team = NewTeam();

        Assert.Throws<ArgumentException>(() => team.AddMember(default, Now));
    }

    [Fact]
    public void AddMemberDifferentUsersAreAllKept()
    {
        var team = NewTeam();

        team.AddMember(UserId.New(), Now);
        team.AddMember(UserId.New(), Now);

        Assert.Equal(2, team.Members.Count);
    }

    [Fact]
    public void RemoveMemberRemovesOnlyThatMember()
    {
        var team = NewTeam();
        var staying = UserId.New();
        var leaving = UserId.New();
        team.AddMember(staying, Now);
        team.AddMember(leaving, Now);

        var result = team.RemoveMember(leaving);

        Assert.True(result.IsSuccess);
        Assert.False(team.HasMember(leaving));
        Assert.True(team.HasMember(staying));
    }

    [Fact]
    public void RemoveMemberNotInTeamFails()
    {
        var team = NewTeam();
        team.AddMember(UserId.New(), Now);

        var result = team.RemoveMember(UserId.New());

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.MemberNotInTeam, result.Error);
        Assert.Single(team.Members);
    }

    [Fact]
    public void RemovedMemberCanRejoin()
    {
        var team = NewTeam();
        var userId = UserId.New();
        team.AddMember(userId, Now);
        team.RemoveMember(userId);

        var result = team.AddMember(userId, Now.AddDays(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(Now.AddDays(1), Assert.Single(team.Members).JoinedAt);
    }

    [Fact]
    public void MembersCannotBeMutatedThroughTheExposedList()
    {
        var team = NewTeam();
        Assert.True(team.AddMember(UserId.New(), Now).IsSuccess);

        Assert.False(team.Members is List<TeamMember>);
    }
}
