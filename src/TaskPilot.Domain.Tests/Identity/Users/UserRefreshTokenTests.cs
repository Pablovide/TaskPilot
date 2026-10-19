using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tests.Identity.Users;

public class UserRefreshTokenTests
{
    private static readonly DateTimeOffset Now = IdentityTestData.Now;

    private static User NewUser() => IdentityTestData.InitialAdmin();

    [Fact]
    public void IssueActiveUserAddsActiveToken()
    {
        var user = NewUser();

        var result = user.IssueRefreshToken("hash-1", Now.AddDays(7), Now);

        Assert.True(result.IsSuccess);
        var token = result.Value;
        Assert.Same(token, Assert.Single(user.RefreshTokens));
        Assert.Equal("hash-1", token.TokenHash);
        Assert.Equal(Now.AddDays(7), token.ExpiresAt);
        Assert.Null(token.RevokedAt);
        Assert.Null(token.ReplacedBy);
        Assert.True(token.IsActive(Now));
    }

    [Fact]
    public void IssueInactiveUserFails()
    {
        var admin = NewUser();
        var member = IdentityTestData.UserCreatedBy(admin);
        member.Deactivate(Now, activeAdminCount: 1);

        var result = member.IssueRefreshToken("hash-1", Now.AddDays(7), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.UserInactive, result.Error);
        Assert.Empty(member.RefreshTokens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void IssueEmptyHashFails(string? hash)
    {
        var user = NewUser();

        var result = user.IssueRefreshToken(hash!, Now.AddDays(7), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TokenHashInvalid, result.Error);
        Assert.Empty(user.RefreshTokens);
    }

    [Fact]
    public void IssueExpiryNotInFutureFails()
    {
        var user = NewUser();

        var result = user.IssueRefreshToken("hash-1", Now, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TokenExpiryInvalid, result.Error);
        Assert.Empty(user.RefreshTokens);
    }

    [Fact]
    public void TokenIsInactiveFromItsExpiryInstant()
    {
        var user = NewUser();
        var token = user.IssueRefreshToken("hash-1", Now.AddDays(1), Now).Value;

        Assert.True(token.IsActive(Now.AddDays(1).AddTicks(-1)));
        Assert.False(token.IsActive(Now.AddDays(1)));
        Assert.True(token.IsExpired(Now.AddDays(1)));
    }

    [Fact]
    public void RotateRevokesOldTokenLinksReplacementAndAddsNewActiveToken()
    {
        var user = NewUser();
        var old = user.IssueRefreshToken("old", Now.AddDays(1), Now).Value;
        var later = Now.AddHours(1);

        var result = user.RotateRefreshToken(old.Id, "new", later.AddDays(1), later);

        Assert.True(result.IsSuccess);
        var replacement = result.Value;
        Assert.NotEqual(old.Id, replacement.Id);
        Assert.Equal("new", replacement.TokenHash);
        Assert.True(replacement.IsActive(later));
        Assert.Equal(later, old.RevokedAt);
        Assert.Equal(replacement.Id, old.ReplacedBy);
        Assert.False(old.IsActive(later));
        Assert.Equal(2, user.RefreshTokens.Count);
    }

    [Fact]
    public void RotateUnknownTokenFails()
    {
        var user = NewUser();
        user.IssueRefreshToken("old", Now.AddDays(1), Now);

        var result = user.RotateRefreshToken(RefreshTokenId.New(), "new", Now.AddDays(2), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TokenNotFound, result.Error);
        Assert.Single(user.RefreshTokens);
    }

    [Fact]
    public void RotateExpiredTokenFailsAndChangesNothing()
    {
        var user = NewUser();
        var old = user.IssueRefreshToken("old", Now.AddDays(1), Now).Value;
        var afterExpiry = Now.AddDays(2);

        var result = user.RotateRefreshToken(old.Id, "new", afterExpiry.AddDays(1), afterExpiry);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TokenExpired, result.Error);
        Assert.Null(old.RevokedAt);
        Assert.Single(user.RefreshTokens);
    }

    [Fact]
    public void RotateAlreadyRotatedTokenIsReuseAndFailsWithTokenRevoked()
    {
        var user = NewUser();
        var old = user.IssueRefreshToken("old", Now.AddDays(1), Now).Value;
        user.RotateRefreshToken(old.Id, "new", Now.AddDays(2), Now.AddHours(1));

        var result = user.RotateRefreshToken(old.Id, "newer", Now.AddDays(2), Now.AddHours(2));

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.TokenRevoked, result.Error);
        Assert.Equal(2, user.RefreshTokens.Count);
    }

    [Fact]
    public void ReuseDetectionThenRevokeAllKillsTheWholeChain()
    {
        var user = NewUser();
        var old = user.IssueRefreshToken("old", Now.AddDays(1), Now).Value;
        var current = user.RotateRefreshToken(old.Id, "new", Now.AddDays(2), Now.AddHours(1)).Value;

        var reuse = user.RotateRefreshToken(old.Id, "stolen", Now.AddDays(2), Now.AddHours(2));
        user.RevokeAllRefreshTokens(Now.AddHours(2));

        Assert.Equal(IdentityErrors.TokenRevoked, reuse.Error);
        Assert.False(current.IsActive(Now.AddHours(2)));
        Assert.All(user.RefreshTokens, t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public void RotateInactiveUserFails()
    {
        var admin = NewUser();
        var member = IdentityTestData.UserCreatedBy(admin);
        var token = member.IssueRefreshToken("old", Now.AddDays(1), Now).Value;
        member.Deactivate(Now, activeAdminCount: 1);

        var result = member.RotateRefreshToken(token.Id, "new", Now.AddDays(2), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(IdentityErrors.UserInactive, result.Error);
    }

    [Fact]
    public void RotateInvalidReplacementFailsAndKeepsOldTokenUsable()
    {
        var user = NewUser();
        var old = user.IssueRefreshToken("old", Now.AddDays(1), Now).Value;

        var emptyHash = user.RotateRefreshToken(old.Id, " ", Now.AddDays(2), Now);
        var pastExpiry = user.RotateRefreshToken(old.Id, "new", Now, Now);

        Assert.Equal(IdentityErrors.TokenHashInvalid, emptyHash.Error);
        Assert.Equal(IdentityErrors.TokenExpiryInvalid, pastExpiry.Error);
        Assert.Null(old.RevokedAt);
        Assert.Single(user.RefreshTokens);
    }

    [Fact]
    public void RevokeAllRevokesEveryTokenOnce()
    {
        var user = NewUser();
        var first = user.IssueRefreshToken("h1", Now.AddDays(1), Now).Value;
        var second = user.IssueRefreshToken("h2", Now.AddDays(1), Now).Value;

        user.RevokeAllRefreshTokens(Now.AddMinutes(1));
        user.RevokeAllRefreshTokens(Now.AddMinutes(9));

        Assert.Equal(Now.AddMinutes(1), first.RevokedAt);
        Assert.Equal(Now.AddMinutes(1), second.RevokedAt);
    }

    [Fact]
    public void RevokeAllKeepsEarlierRevocationAndReplacementLink()
    {
        var user = NewUser();
        var old = user.IssueRefreshToken("old", Now.AddDays(1), Now).Value;
        var current = user.RotateRefreshToken(old.Id, "new", Now.AddDays(2), Now.AddMinutes(1)).Value;

        user.RevokeAllRefreshTokens(Now.AddMinutes(5));

        Assert.Equal(Now.AddMinutes(1), old.RevokedAt);
        Assert.Equal(current.Id, old.ReplacedBy);
        Assert.Equal(Now.AddMinutes(5), current.RevokedAt);
        Assert.Null(current.ReplacedBy);
    }

    [Fact]
    public void RevokeAllWithoutTokensDoesNothing()
    {
        var user = NewUser();

        user.RevokeAllRefreshTokens(Now);

        Assert.Empty(user.RefreshTokens);
    }

    [Fact]
    public void RefreshTokensCannotBeMutatedThroughTheExposedList()
    {
        var user = NewUser();
        Assert.True(user.IssueRefreshToken("hash-1", Now.AddDays(7), Now).IsSuccess);

        Assert.False(user.RefreshTokens is List<RefreshToken>);
    }
}
