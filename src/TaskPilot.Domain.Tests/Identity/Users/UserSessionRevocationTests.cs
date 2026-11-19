using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

/// <summary>U4: which user changes revoke every refresh token (and which must not).</summary>
public class UserSessionRevocationTests
{
    private static readonly DateTimeOffset Now = IdentityTestData.Now;
    private static readonly DateTimeOffset Later = IdentityTestData.Now.AddMinutes(5);

    private static (User Admin, User Member) WithSessions()
    {
        var admin = IdentityTestData.InitialAdmin();
        var member = IdentityTestData.UserCreatedBy(admin);
        member.IssueRefreshToken("hash-1", Now.AddDays(7), Now);
        member.IssueRefreshToken("hash-2", Now.AddDays(7), Now);
        admin.IssueRefreshToken("admin-hash", Now.AddDays(7), Now);
        return (admin, member);
    }

    [Fact]
    public void ChangingTheRoleRevokesEveryActiveRefreshToken()
    {
        var (_, member) = WithSessions();

        var result = member.ChangeRole(Role.Admin, activeAdminCount: 1, Later);

        Assert.True(result.IsSuccess);
        Assert.All(member.RefreshTokens, t => Assert.False(t.IsActive(Later)));
        Assert.All(member.RefreshTokens, t => Assert.Equal(Later, t.RevokedAt));
    }

    [Fact]
    public void DemotingAnAdminRevokesTheirTokensWhenAnotherAdminExists()
    {
        var (admin, _) = WithSessions();

        var result = admin.ChangeRole(Role.Member, activeAdminCount: 2, Later);

        Assert.True(result.IsSuccess);
        Assert.All(admin.RefreshTokens, t => Assert.False(t.IsActive(Later)));
    }

    [Fact]
    public void ChangingToTheSameRoleRevokesNothing()
    {
        var (_, member) = WithSessions();

        var result = member.ChangeRole(Role.Member, activeAdminCount: 1, Later);

        Assert.True(result.IsSuccess);
        Assert.All(member.RefreshTokens, t => Assert.True(t.IsActive(Later)));
    }

    [Fact]
    public void ARefusedLastAdminDemotionRevokesNothing()
    {
        var (admin, _) = WithSessions();

        var result = admin.ChangeRole(Role.Member, activeAdminCount: 1, Later);

        Assert.Equal(IdentityErrors.LastAdmin, result.Error);
        Assert.Equal(Role.Admin, admin.Role);
        Assert.All(admin.RefreshTokens, t => Assert.True(t.IsActive(Later)));
    }

    [Fact]
    public void ChangingThePasswordRevokesEveryActiveRefreshToken()
    {
        var (_, member) = WithSessions();

        var result = member.ChangePassword(IdentityTestData.ValidPasswordHash("new-hash"), Later);

        Assert.True(result.IsSuccess);
        Assert.All(member.RefreshTokens, t => Assert.False(t.IsActive(Later)));
    }

    [Fact]
    public void ARefusedPasswordChangeOfAnInactiveUserRevokesNothingMore()
    {
        var (_, member) = WithSessions();
        member.Deactivate(Now, activeAdminCount: 1);
        var revokedAt = member.RefreshTokens.Select(t => t.RevokedAt).ToList();

        var result = member.ChangePassword(IdentityTestData.ValidPasswordHash("new-hash"), Later);

        Assert.Equal(IdentityErrors.UserInactive, result.Error);
        Assert.Equal(revokedAt, member.RefreshTokens.Select(t => t.RevokedAt));
    }

    [Fact]
    public void DeactivatingStillRevokesEveryRefreshToken()
    {
        var (_, member) = WithSessions();

        var result = member.Deactivate(Later, activeAdminCount: 1);

        Assert.True(result.IsSuccess);
        Assert.All(member.RefreshTokens, t => Assert.False(t.IsActive(Later)));
    }

    [Fact]
    public void ReactivatingDoesNotRestoreSessions()
    {
        var (_, member) = WithSessions();
        member.Deactivate(Now, activeAdminCount: 1);

        member.Reactivate();

        Assert.All(member.RefreshTokens, t => Assert.False(t.IsActive(Later)));
    }

    [Fact]
    public void AnotherUsersTokensAreNotTouched()
    {
        var (admin, member) = WithSessions();

        member.ChangeRole(Role.Admin, activeAdminCount: 1, Later);

        Assert.All(admin.RefreshTokens, t => Assert.True(t.IsActive(Later)));
    }
}
