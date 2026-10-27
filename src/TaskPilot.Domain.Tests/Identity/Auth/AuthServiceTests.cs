using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Auth;

public class AuthServiceTests
{
    private const string Password = "correct-horse-battery";

    private readonly InMemoryUserRepository _users = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakeClock _clock = new(IdentityTestData.Now);
    private readonly User _admin;
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _admin = User.CreateInitialAdmin(
            IdentityTestData.ValidEmail("admin@example.com"),
            IdentityTestData.ValidDisplayName("Admin"),
            IdentityTestData.ValidPasswordHash(_hasher.Hash(Password)),
            emailTaken: false,
            IdentityTestData.Now).Value;
        _users.Items.Add(_admin);
        _sut = new AuthService(
            _users, _unitOfWork, _hasher, new FakeAccessTokenIssuer(), new SequentialTokenGenerator(), new AuthOptions());
    }

    [Fact]
    public async Task LoginWithValidCredentialsIssuesSessionAndStoresOnlyTheTokenHash()
    {
        var result = await _sut.LoginAsync("  Admin@Example.com ", Password, _clock.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("token-1", result.Value.RefreshToken);
        Assert.Equal("jwt-for-" + _admin.Id, result.Value.AccessToken.Value);
        Assert.Equal(900, result.Value.AccessToken.ExpiresInSeconds);
        Assert.Equal(_clock.Now.AddDays(7), result.Value.RefreshTokenExpiresAt);
        var stored = Assert.Single(_admin.RefreshTokens);
        Assert.Equal("sha(token-1)", stored.TokenHash);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task LoginWithWrongPasswordFailsWithInvalidCredentials()
    {
        var result = await _sut.LoginAsync("admin@example.com", "nope", _clock.Now);

        Assert.Equal(AuthErrors.InvalidCredentials, result.Error);
        Assert.Empty(_admin.RefreshTokens);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task LoginWithUnknownEmailIsIndistinguishableFromWrongPasswordAndStillVerifiesAHash()
    {
        var wrongPassword = await _sut.LoginAsync("admin@example.com", "nope", _clock.Now);
        var verificationsAfterWrongPassword = _hasher.Verifications;

        var unknown = await _sut.LoginAsync("ghost@example.com", "nope", _clock.Now);

        Assert.Equal(wrongPassword.Error, unknown.Error);
        Assert.Equal(verificationsAfterWrongPassword + 1, _hasher.Verifications);
    }

    [Fact]
    public async Task LoginOfInactiveUserWithCorrectPasswordFailsWithInvalidCredentials()
    {
        var member = User.Create(
            _admin,
            IdentityTestData.ValidEmail("member@example.com"),
            IdentityTestData.ValidDisplayName(),
            IdentityTestData.ValidPasswordHash(_hasher.Hash(Password)),
            Role.Member,
            emailTaken: false,
            IdentityTestData.Now).Value;
        member.Deactivate(_clock.Now, activeAdminCount: 2);
        _users.Items.Add(member);

        var result = await _sut.LoginAsync("member@example.com", Password, _clock.Now);

        Assert.Equal(AuthErrors.InvalidCredentials, result.Error);
        Assert.Empty(member.RefreshTokens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task LoginWithMalformedEmailFailsValidation(string? email)
    {
        var result = await _sut.LoginAsync(email, Password, _clock.Now);

        Assert.Equal(IdentityErrors.EmailInvalid, result.Error);
    }

    [Fact]
    public async Task RefreshRotatesTheTokenAndRevokesThePreviousOne()
    {
        var login = (await _sut.LoginAsync("admin@example.com", Password, _clock.Now)).Value;
        _clock.Now = _clock.Now.AddMinutes(10);

        var refreshed = await _sut.RefreshAsync(login.RefreshToken, _clock.Now);

        Assert.True(refreshed.IsSuccess);
        Assert.Equal("token-2", refreshed.Value.RefreshToken);
        Assert.Equal(_clock.Now.AddDays(7), refreshed.Value.RefreshTokenExpiresAt);
        var old = _admin.RefreshTokens.Single(t => t.TokenHash == "sha(token-1)");
        var replacement = _admin.RefreshTokens.Single(t => t.TokenHash == "sha(token-2)");
        Assert.True(old.IsRevoked);
        Assert.Equal(replacement.Id, old.ReplacedBy);
        Assert.True(replacement.IsActive(_clock.Now));
    }

    [Fact]
    public async Task RefreshWithARevokedTokenRevokesTheWholeFamilyAndFails()
    {
        var first = (await _sut.LoginAsync("admin@example.com", Password, _clock.Now)).Value;
        var second = (await _sut.RefreshAsync(first.RefreshToken, _clock.Now)).Value;

        var reuse = await _sut.RefreshAsync(first.RefreshToken, _clock.Now);

        Assert.Equal(IdentityErrors.TokenRevoked, reuse.Error);
        Assert.All(_admin.RefreshTokens, t => Assert.True(t.IsRevoked));
        var legit = await _sut.RefreshAsync(second.RefreshToken, _clock.Now);
        Assert.Equal(IdentityErrors.TokenRevoked, legit.Error);
    }

    [Fact]
    public async Task RefreshWithoutATokenFailsWithRefreshTokenMissing()
    {
        Assert.Equal(AuthErrors.RefreshTokenMissing, (await _sut.RefreshAsync(null, _clock.Now)).Error);
        Assert.Equal(AuthErrors.RefreshTokenMissing, (await _sut.RefreshAsync("  ", _clock.Now)).Error);
    }

    [Fact]
    public async Task RefreshWithAnUnknownTokenFailsWithTokenNotFound()
    {
        var result = await _sut.RefreshAsync("never-issued", _clock.Now);

        Assert.Equal(IdentityErrors.TokenNotFound, result.Error);
    }

    [Fact]
    public async Task RefreshWithAnExpiredTokenFails()
    {
        var login = (await _sut.LoginAsync("admin@example.com", Password, _clock.Now)).Value;
        _clock.Now = _clock.Now.AddDays(8);

        var result = await _sut.RefreshAsync(login.RefreshToken, _clock.Now);

        Assert.Equal(IdentityErrors.TokenExpired, result.Error);
    }

    [Fact]
    public async Task RefreshOfADeactivatedUserFailsWithUserInactive()
    {
        var member = IdentityTestData.UserCreatedBy(_admin, email: "member@example.com");
        member.IssueRefreshToken("sha(member-token)", _clock.Now.AddDays(1), _clock.Now);
        member.Deactivate(_clock.Now, activeAdminCount: 2);
        _users.Items.Add(member);

        var result = await _sut.RefreshAsync("member-token", _clock.Now);

        Assert.Equal(IdentityErrors.UserInactive, result.Error);
    }

    [Fact]
    public async Task LogoutRevokesEveryTokenOfTheUser()
    {
        var first = (await _sut.LoginAsync("admin@example.com", Password, _clock.Now)).Value;
        await _sut.LoginAsync("admin@example.com", Password, _clock.Now);

        var result = await _sut.LogoutAsync(first.RefreshToken, _clock.Now);

        Assert.True(result.IsSuccess);
        Assert.All(_admin.RefreshTokens, t => Assert.True(t.IsRevoked));
    }

    [Fact]
    public async Task LogoutIsIdempotentForMissingUnknownAndRevokedTokens()
    {
        var login = (await _sut.LoginAsync("admin@example.com", Password, _clock.Now)).Value;
        await _sut.LogoutAsync(login.RefreshToken, _clock.Now);

        Assert.True((await _sut.LogoutAsync(null, _clock.Now)).IsSuccess);
        Assert.True((await _sut.LogoutAsync("never-issued", _clock.Now)).IsSuccess);
        Assert.True((await _sut.LogoutAsync(login.RefreshToken, _clock.Now)).IsSuccess);
    }

    [Fact]
    public async Task GetMeReturnsTheActiveUser()
    {
        var result = await _sut.GetMeAsync(_admin.Id);

        Assert.Same(_admin, result.Value);
    }

    [Fact]
    public async Task GetMeOfAnUnknownUserFailsUnauthenticated()
    {
        var result = await _sut.GetMeAsync(UserId.New());

        Assert.Equal(AuthErrors.Unauthenticated, result.Error);
    }

    [Fact]
    public async Task GetMeOfADeactivatedUserFailsWithUserInactive()
    {
        var member = IdentityTestData.UserCreatedBy(_admin, email: "member@example.com");
        member.Deactivate(_clock.Now, activeAdminCount: 2);
        _users.Items.Add(member);

        var result = await _sut.GetMeAsync(member.Id);

        Assert.Equal(IdentityErrors.UserInactive, result.Error);
    }
}
