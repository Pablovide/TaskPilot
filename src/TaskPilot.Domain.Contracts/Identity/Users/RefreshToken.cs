using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Identity.Users;

public sealed class RefreshToken : Entity<RefreshTokenId>
{
    private RefreshToken()
    {
        TokenHash = string.Empty;
    }

    private RefreshToken(RefreshTokenId id, string tokenHash, DateTimeOffset expiresAt)
        : base(id)
    {
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }

    public string TokenHash { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public RefreshTokenId? ReplacedBy { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool IsActive(DateTimeOffset now) => !IsRevoked && !IsExpired(now);

    internal static RefreshToken Issue(string tokenHash, DateTimeOffset expiresAt) =>
        new(RefreshTokenId.New(), tokenHash, expiresAt);

    // Keeps the first revocation time and link when revoked more than once.
    internal void Revoke(DateTimeOffset now, RefreshTokenId? replacedBy = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = now;
        ReplacedBy = replacedBy;
    }
}
