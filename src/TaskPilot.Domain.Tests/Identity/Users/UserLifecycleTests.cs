using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

public class UserLifecycleTests
{
    private static readonly DateTimeOffset Now = IdentityTestData.Now;

    private static (User Admin, User Member) AdminAndMember()
    {
        var admin = IdentityTestData.InitialAdmin();
        return (admin, IdentityTestData.UserCreatedBy(admin));
    }

    [Fact]
    public void DeactivateMemberMarksInactive()
    {
        var (_, member) = AdminAndMember();

        var result = member.Deactivate(Now, activeAdminCount: 1);

        Assert.True(result.IsSuccess);
        Assert.False(member.IsActive);
    }

    [Fact]
    public void DeactivateAlreadyInactiveFails()
    {
        var (_, member) = AdminAndMember();
        member.Deactivate(Now, activeAdminCount: 1);

        var result = member.Deactivate(Now, activeAdminCount: 1);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.UserAlreadyInactive, result.Error);
    }

    [Fact]
    public void DeactivateLastAdminFailsAndStaysActive()
    {
        var (admin, _) = AdminAndMember();

        var result = admin.Deactivate(Now, activeAdminCount: 1);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.LastAdmin, result.Error);
        Assert.True(admin.IsActive);
    }

    [Fact]
    public void DeactivateAdminWhenAnotherAdminExistsSucceeds()
    {
        var (admin, _) = AdminAndMember();

        var result = admin.Deactivate(Now, activeAdminCount: 2);

        Assert.True(result.IsSuccess);
        Assert.False(admin.IsActive);
    }

    [Fact]
    public void DeactivateRevokesAllRefreshTokens()
    {
        var (_, member) = AdminAndMember();
        member.IssueRefreshToken("h1", Now.AddDays(1), Now);
        member.IssueRefreshToken("h2", Now.AddDays(1), Now);

        member.Deactivate(Now.AddMinutes(5), activeAdminCount: 1);

        Assert.All(member.RefreshTokens, t => Assert.Equal(Now.AddMinutes(5), t.RevokedAt));
    }

    [Fact]
    public void DeactivateFailureLeavesTokensUntouched()
    {
        var (admin, _) = AdminAndMember();
        admin.IssueRefreshToken("h1", Now.AddDays(1), Now);

        admin.Deactivate(Now, activeAdminCount: 1);

        Assert.All(admin.RefreshTokens, t => Assert.Null(t.RevokedAt));
    }

    [Fact]
    public void ReactivateInactiveUserMakesItActive()
    {
        var (_, member) = AdminAndMember();
        member.Deactivate(Now, activeAdminCount: 1);

        var result = member.Reactivate();

        Assert.True(result.IsSuccess);
        Assert.True(member.IsActive);
    }

    [Fact]
    public void ReactivateDoesNotRestoreRevokedTokens()
    {
        var (_, member) = AdminAndMember();
        member.IssueRefreshToken("h1", Now.AddDays(1), Now);
        member.Deactivate(Now, activeAdminCount: 1);

        member.Reactivate();

        Assert.All(member.RefreshTokens, t => Assert.False(t.IsActive(Now)));
    }

    [Fact]
    public void ReactivateActiveUserFails()
    {
        var (_, member) = AdminAndMember();

        var result = member.Reactivate();

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.UserAlreadyActive, result.Error);
    }

    [Fact]
    public void ChangeRolePromotesMember()
    {
        var (_, member) = AdminAndMember();

        var result = member.ChangeRole(Role.Admin, activeAdminCount: 1, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(Role.Admin, member.Role);
    }

    [Fact]
    public void ChangeRoleDemotesAdminWhenAnotherAdminExists()
    {
        var (admin, _) = AdminAndMember();

        var result = admin.ChangeRole(Role.Member, activeAdminCount: 2, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(Role.Member, admin.Role);
    }

    [Fact]
    public void ChangeRoleDemotingLastAdminFailsAndKeepsRole()
    {
        var (admin, _) = AdminAndMember();

        var result = admin.ChangeRole(Role.Member, activeAdminCount: 1, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.LastAdmin, result.Error);
        Assert.Equal(Role.Admin, admin.Role);
    }

    [Fact]
    public void ChangeRoleSameRoleIsNoOpEvenForLastAdmin()
    {
        var (admin, _) = AdminAndMember();

        var result = admin.ChangeRole(Role.Admin, activeAdminCount: 1, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(Role.Admin, admin.Role);
    }

    [Fact]
    public void ChangeRoleInactiveAdminIsNotTheLastActiveAdmin()
    {
        var (admin, _) = AdminAndMember();
        var second = IdentityTestData.UserCreatedBy(admin, Role.Admin, "second@example.com");
        second.Deactivate(Now, activeAdminCount: 2);

        var result = second.ChangeRole(Role.Member, activeAdminCount: 1, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(Role.Member, second.Role);
    }

    [Fact]
    public void ChangePasswordReplacesHash()
    {
        var (_, member) = AdminAndMember();

        var result = member.ChangePassword(IdentityTestData.ValidPasswordHash("new-hash"), Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-hash", member.PasswordHash.Value);
    }

    [Fact]
    public void ChangePasswordInactiveUserFailsAndKeepsHash()
    {
        var (_, member) = AdminAndMember();
        member.Deactivate(Now, activeAdminCount: 1);

        var result = member.ChangePassword(IdentityTestData.ValidPasswordHash("new-hash"), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.UserInactive, result.Error);
        Assert.Equal("hash-value", member.PasswordHash.Value);
    }

    [Fact]
    public void ChangePasswordNullThrows()
    {
        var (_, member) = AdminAndMember();

        Assert.Throws<ArgumentNullException>(() => member.ChangePassword(null!, Now));
    }

    [Fact]
    public void ChangeRoleWithUndefinedRoleIsAProgrammingErrorAndKeepsRole()
    {
        var (_, member) = AdminAndMember();

        Assert.Throws<ArgumentOutOfRangeException>(() => member.ChangeRole((Role)99, activeAdminCount: 2, Now));
        Assert.Equal(Role.Member, member.Role);
    }
}
