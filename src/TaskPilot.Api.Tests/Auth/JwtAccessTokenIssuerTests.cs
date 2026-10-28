using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskPilot.Api.Auth;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tests.Identity;

namespace TaskPilot.Api.Tests.Auth;

public class JwtAccessTokenIssuerTests
{
    private const string Key = "a-development-signing-key-of-32+-bytes!";

    private static readonly JwtOptions Options = new() { Issuer = "taskpilot-api", Audience = "taskpilot-web", SigningKey = Key };

    private static TokenValidationParameters Parameters(string key = Key) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Options.Issuer,
        ValidateAudience = true,
        ValidAudience = Options.Audience,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(JwtOptions.MaxClockSkewSeconds),
    };

    [Fact]
    public async Task TokenCarriesSubRoleJtiAndExpiresInFifteenMinutes()
    {
        var user = IdentityTestData.InitialAdmin();

        var token = new JwtAccessTokenIssuer(Options).Issue(user, DateTimeOffset.UtcNow);

        Assert.Equal(900, token.ExpiresInSeconds);
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, Parameters());
        Assert.True(result.IsValid);
        var jwt = (JsonWebToken)result.SecurityToken;
        Assert.Equal(user.Id.Value.ToString(), jwt.Subject);
        Assert.Equal(nameof(Role.Admin), jwt.GetClaim(AuthClaims.Role).Value);
        Assert.False(string.IsNullOrEmpty(jwt.Id));
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Alg);
    }

    [Fact]
    public void EveryTokenHasItsOwnJti()
    {
        var issuer = new JwtAccessTokenIssuer(Options);
        var user = IdentityTestData.InitialAdmin();

        var a = new JsonWebToken(issuer.Issue(user, DateTimeOffset.UtcNow).Value);
        var b = new JsonWebToken(issuer.Issue(user, DateTimeOffset.UtcNow).Value);

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public async Task ExpiredTokenBeyondTheSkewIsRejected()
    {
        var token = new JwtAccessTokenIssuer(Options).Issue(IdentityTestData.InitialAdmin(), DateTimeOffset.UtcNow.AddMinutes(-16));

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, Parameters());

        Assert.False(result.IsValid);
        Assert.IsType<SecurityTokenExpiredException>(result.Exception);
    }

    [Fact]
    public async Task TokenSignedWithAnotherKeyIsRejected()
    {
        var token = new JwtAccessTokenIssuer(Options).Issue(IdentityTestData.InitialAdmin(), DateTimeOffset.UtcNow);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, Parameters("another-development-key-of-32+-bytes!!"));

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    [InlineData("31-bytes-31-bytes-31-bytes-31-")]
    public void ShortSigningKeyFailsFast(string key)
    {
        var options = new JwtOptions { Issuer = "i", Audience = "a", SigningKey = key };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    [Fact]
    public void ThirtyTwoByteKeyIsAccepted()
    {
        new JwtOptions { Issuer = "i", Audience = "a", SigningKey = new string('k', 32) }.Validate();
    }
}
