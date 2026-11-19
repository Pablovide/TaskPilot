using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tests.Identity.Auth;

namespace TaskPilot.Domain.Tests.Identity.Users;

/// <summary>U4 through <see cref="AuthService.RefreshAsync"/>: a token issued before a role or password change, or for an inactive user, is refused.</summary>
public class RefreshAfterSessionChangeTests
{
    private readonly InMemoryUserRepository _users = new();
    private readonly FakeClock _clock = new(IdentityTestData.Now);
    private readonly User _admin = IdentityTestData.InitialAdmin();
    private readonly User _member;
    private readonly AuthService _sut;

    public RefreshAfterSessionChangeTests()
    {
        _member = IdentityTestData.UserCreatedBy(_admin, email: "member@example.com");
        _member.IssueRefreshToken("sha(member-token)", _clock.Now.AddDays(1), _clock.Now);
        _users.Items.Add(_admin);
        _users.Items.Add(_member);
        _sut = new AuthService(
            _users, new FakeUnitOfWork(), new FakePasswordHasher(), new FakeAccessTokenIssuer(), new SequentialTokenGenerator(), new AuthOptions());
    }

    [Fact]
    public async Task RefreshWithATokenIssuedBeforeARoleChangeIsRefused()
    {
        _member.ChangeRole(Role.Admin, activeAdminCount: 1, _clock.Now);

        var result = await _sut.RefreshAsync("member-token", _clock.Now);

        Assert.Equal(IdentityErrors.TokenRevoked, result.Error);
    }

    [Fact]
    public async Task RefreshWithATokenIssuedBeforeAPasswordChangeIsRefused()
    {
        _member.ChangePassword(IdentityTestData.ValidPasswordHash("new-hash"), _clock.Now);

        var result = await _sut.RefreshAsync("member-token", _clock.Now);

        Assert.Equal(IdentityErrors.TokenRevoked, result.Error);
    }

    [Fact]
    public async Task RefreshAfterANoOpRoleChangeStillWorks()
    {
        _member.ChangeRole(Role.Member, activeAdminCount: 1, _clock.Now);

        var result = await _sut.RefreshAsync("member-token", _clock.Now);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task RefreshOfAnInactiveUserIsRefusedEvenWithAnUnrevokedToken()
    {
        // A token the domain did not revoke (e.g. legacy data) must still not work for an inactive user.
        var legacy = IdentityTestData.UserCreatedBy(_admin, email: "legacy@example.com");
        legacy.IssueRefreshToken("sha(legacy-token)", _clock.Now.AddDays(1), _clock.Now);
        _users.Items.Add(legacy);
        typeof(User).GetProperty(nameof(User.IsActive))!.SetValue(legacy, false);

        var result = await _sut.RefreshAsync("legacy-token", _clock.Now);

        Assert.Equal(IdentityErrors.UserInactive, result.Error);
    }
}
