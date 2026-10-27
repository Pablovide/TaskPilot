using System.Text;

namespace TaskPilot.Api.Auth;

/// <summary>Bound from <c>Jwt:*</c> (environment <c>Jwt__Issuer</c>, <c>Jwt__Audience</c>, <c>Jwt__SigningKey</c>).</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public const int MinKeyBytes = 32;

    public const int AccessTokenLifetimeSeconds = 15 * 60;

    public const int MaxClockSkewSeconds = 30;

    public string Issuer { get; init; } = string.Empty;

    public string Audience { get; init; } = string.Empty;

    public string SigningKey { get; init; } = string.Empty;

    /// <summary>Fails fast at startup: a weak or missing key must never reach a running host.</summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Issuer) || string.IsNullOrWhiteSpace(Audience))
        {
            throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience must be configured.");
        }

        if (Encoding.UTF8.GetByteCount(SigningKey) < MinKeyBytes)
        {
            throw new InvalidOperationException($"Jwt:SigningKey must be at least {MinKeyBytes} bytes.");
        }
    }
}
