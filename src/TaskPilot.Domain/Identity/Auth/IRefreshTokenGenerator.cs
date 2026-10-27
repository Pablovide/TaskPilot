namespace TaskPilot.Domain.Identity.Auth;

/// <summary>Port for opaque refresh tokens: a secure random value and its stored hash.</summary>
public interface IRefreshTokenGenerator
{
    /// <summary>Returns a new opaque 256-bit token (the value that travels in the cookie).</summary>
    string Generate();

    /// <summary>Hash stored in <c>RefreshToken.TokenHash</c>; deterministic so a presented token can be looked up.</summary>
    string Hash(string token);
}
