using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Identity.Users;

public sealed class User : AggregateRoot<UserId>
{
    private readonly List<RefreshToken> _refreshTokens = [];

    private User()
    {
        Email = default!;
        DisplayName = default!;
        PasswordHash = default!;
    }

    private User(
        UserId id,
        Email email,
        DisplayName displayName,
        PasswordHash passwordHash,
        Role role,
        DateTimeOffset createdAt)
        : base(id)
    {
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        Role = role;
        IsActive = true;
        CreatedAt = createdAt;
    }

    public Email Email { get; private set; }

    public DisplayName DisplayName { get; private set; }

    public PasswordHash PasswordHash { get; private set; }

    public Role Role { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    // Users are created only by an active Admin; emailTaken comes from IUserRepository.ExistsByEmailAsync.
    public static Result<User> Create(
        User creator,
        Email email,
        DisplayName displayName,
        PasswordHash passwordHash,
        Role role,
        bool emailTaken,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(creator);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(passwordHash);
        ThrowIfRoleUndefined(role);

        if (!creator.IsActive || creator.Role != Role.Admin)
        {
            return Result.Failure<User>(IdentityErrors.CreatorNotAdmin);
        }

        if (emailTaken)
        {
            return Result.Failure<User>(IdentityErrors.EmailTaken);
        }

        return Result.Success(Build(email, displayName, passwordHash, role, creator.Id, now));
    }

    // Bootstrap factory for the very first Admin, which no existing Admin can create.
    // DECISION: the "only when no users exist" guard cannot be checked in the domain; the application seeding step owns it.
    // DECISION: the event's CreatedBy is the new user's own id because no creator exists.
    public static Result<User> CreateInitialAdmin(
        Email email,
        DisplayName displayName,
        PasswordHash passwordHash,
        bool emailTaken,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(passwordHash);

        if (emailTaken)
        {
            return Result.Failure<User>(IdentityErrors.EmailTaken);
        }

        return Result.Success(Build(email, displayName, passwordHash, Role.Admin, creatorId: null, now));
    }

    private static void ThrowIfRoleUndefined(Role role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role.");
        }
    }

    // activeAdminCount comes from IUserRepository.CountActiveAdminsAsync and includes this user when active.
    public Result Deactivate(DateTimeOffset now, int activeAdminCount)
    {
        if (!IsActive)
        {
            return Result.Failure(IdentityErrors.UserAlreadyInactive);
        }

        if (Role == Role.Admin && activeAdminCount <= 1)
        {
            return Result.Failure(IdentityErrors.LastAdmin);
        }

        IsActive = false;
        RevokeAllRefreshTokens(now);
        return Result.Success();
    }

    public Result Reactivate()
    {
        if (IsActive)
        {
            return Result.Failure(IdentityErrors.UserAlreadyActive);
        }

        IsActive = true;
        return Result.Success();
    }

    // DECISION: changing to the role the user already has is a successful no-op (nothing is revoked).
    // DECISION: an inactive user's role can still be changed; they do not count toward activeAdminCount.
    // U4: a real role change revokes every refresh token, so a refresh can never hand out an access token with a stale role.
    public Result ChangeRole(Role newRole, int activeAdminCount, DateTimeOffset now)
    {
        ThrowIfRoleUndefined(newRole);

        if (newRole == Role)
        {
            return Result.Success();
        }

        if (IsActive && Role == Role.Admin && activeAdminCount <= 1)
        {
            return Result.Failure(IdentityErrors.LastAdmin);
        }

        Role = newRole;
        RevokeAllRefreshTokens(now);
        return Result.Success();
    }

    // The application verifies the current password; the domain stores the new hash and revokes every refresh token (U4).
    public Result ChangePassword(PasswordHash newPasswordHash, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(newPasswordHash);

        if (!IsActive)
        {
            return Result.Failure(IdentityErrors.UserInactive);
        }

        PasswordHash = newPasswordHash;
        RevokeAllRefreshTokens(now);
        return Result.Success();
    }

    public Result<RefreshToken> IssueRefreshToken(string tokenHash, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return Result.Failure<RefreshToken>(IdentityErrors.UserInactive);
        }

        var validation = ValidateNewToken(tokenHash, expiresAt, now);
        if (validation.IsFailure)
        {
            return Result.Failure<RefreshToken>(validation.Error);
        }

        var token = RefreshToken.Issue(tokenHash, expiresAt);
        _refreshTokens.Add(token);
        return Result.Success(token);
    }

    // Presenting an already-revoked token (reuse) returns TokenRevoked and changes nothing;
    // the caller is expected to react by invoking RevokeAllRefreshTokens.
    public Result<RefreshToken> RotateRefreshToken(
        RefreshTokenId tokenId,
        string newTokenHash,
        DateTimeOffset newExpiresAt,
        DateTimeOffset now)
    {
        if (!IsActive)
        {
            return Result.Failure<RefreshToken>(IdentityErrors.UserInactive);
        }

        var current = _refreshTokens.Find(t => t.Id == tokenId);
        if (current is null)
        {
            return Result.Failure<RefreshToken>(IdentityErrors.TokenNotFound);
        }

        if (current.IsRevoked)
        {
            return Result.Failure<RefreshToken>(IdentityErrors.TokenRevoked);
        }

        if (current.IsExpired(now))
        {
            return Result.Failure<RefreshToken>(IdentityErrors.TokenExpired);
        }

        var validation = ValidateNewToken(newTokenHash, newExpiresAt, now);
        if (validation.IsFailure)
        {
            return Result.Failure<RefreshToken>(validation.Error);
        }

        var replacement = RefreshToken.Issue(newTokenHash, newExpiresAt);
        current.Revoke(now, replacement.Id);
        _refreshTokens.Add(replacement);
        return Result.Success(replacement);
    }

    public void RevokeAllRefreshTokens(DateTimeOffset now)
    {
        foreach (var token in _refreshTokens)
        {
            token.Revoke(now);
        }
    }

    private static User Build(
        Email email,
        DisplayName displayName,
        PasswordHash passwordHash,
        Role role,
        UserId? creatorId,
        DateTimeOffset now)
    {
        var user = new User(UserId.New(), email, displayName, passwordHash, role, now);
        user.Raise(new UserCreated(user.Id, creatorId ?? user.Id, role, now));
        return user;
    }

    private static Result ValidateNewToken(string tokenHash, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            return Result.Failure(IdentityErrors.TokenHashInvalid);
        }

        return expiresAt <= now
            ? Result.Failure(IdentityErrors.TokenExpiryInvalid)
            : Result.Success();
    }
}
