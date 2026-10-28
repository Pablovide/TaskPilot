using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Api.Auth;

// DECISION: the issuer lives in the Api, not Infrastructure: the JWT packages are only referenced by the Api project
// and the contract forbids adding packages (D10).
public sealed class JwtAccessTokenIssuer(JwtOptions options) : IAccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();
    private readonly SigningCredentials _credentials =
        new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)), SecurityAlgorithms.HmacSha256);

    public AccessToken Issue(User user, DateTimeOffset now)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.UtcDateTime.AddSeconds(JwtOptions.AccessTokenLifetimeSeconds),
            SigningCredentials = _credentials,
            Claims = new Dictionary<string, object>
            {
                [AuthClaims.Subject] = user.Id.Value.ToString(),
                [AuthClaims.Role] = user.Role.ToString(),
                [AuthClaims.TokenId] = Guid.NewGuid().ToString(),
            },
        };

        return new AccessToken(_handler.CreateToken(descriptor), JwtOptions.AccessTokenLifetimeSeconds);
    }
}
