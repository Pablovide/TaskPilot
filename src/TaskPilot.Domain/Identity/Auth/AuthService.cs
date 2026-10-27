using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Identity.Auth;

public sealed class AuthService(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IAccessTokenIssuer accessTokens,
    IRefreshTokenGenerator refreshTokens,
    AuthOptions options,
    TimeProvider clock)
{
    // Verified against when the email is unknown, so both failures cost one hash verification.
    private readonly string _dummyHash = passwordHasher.Hash(Guid.NewGuid().ToString("N"));

    public async Task<Result<AuthSessionResult>> LoginAsync(string? email, string? password, CancellationToken cancellationToken = default)
    {
        var parsed = Email.Create(email);
        if (parsed.IsFailure)
        {
            return Result.Failure<AuthSessionResult>(parsed.Error);
        }

        var user = await users.GetByEmailAsync(parsed.Value, cancellationToken);
        var passwordOk = passwordHasher.Verify(user?.PasswordHash.Value ?? _dummyHash, password ?? string.Empty);

        // Unknown email, wrong password and inactive account are indistinguishable (identity.yaml, Login).
        if (user is null || !passwordOk || !user.IsActive)
        {
            return Result.Failure<AuthSessionResult>(AuthErrors.InvalidCredentials);
        }

        var now = clock.GetUtcNow();
        var token = refreshTokens.Generate();
        var expiresAt = now + options.RefreshTokenLifetime;
        var issued = user.IssueRefreshToken(refreshTokens.Hash(token), expiresAt, now);
        if (issued.IsFailure)
        {
            return Result.Failure<AuthSessionResult>(issued.Error);
        }

        await users.UpdateAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(new AuthSessionResult(user, accessTokens.Issue(user, now), token, expiresAt));
    }

    public async Task<Result<AuthSessionResult>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result.Failure<AuthSessionResult>(AuthErrors.RefreshTokenMissing);
        }

        var hash = refreshTokens.Hash(refreshToken);
        var user = await users.GetByRefreshTokenHashAsync(hash, cancellationToken);
        var current = user?.RefreshTokens.FirstOrDefault(t => t.TokenHash == hash);
        if (user is null || current is null)
        {
            return Result.Failure<AuthSessionResult>(IdentityErrors.TokenNotFound);
        }

        var now = clock.GetUtcNow();
        var newToken = refreshTokens.Generate();
        var expiresAt = now + options.RefreshTokenLifetime;
        var rotated = user.RotateRefreshToken(current.Id, refreshTokens.Hash(newToken), expiresAt, now);
        if (rotated.IsFailure)
        {
            // Reuse of a revoked token: the whole family is dead (ADR 0032).
            if (rotated.Error == IdentityErrors.TokenRevoked)
            {
                user.RevokeAllRefreshTokens(now);
                await users.UpdateAsync(user, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }

            return Result.Failure<AuthSessionResult>(rotated.Error);
        }

        await users.UpdateAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(new AuthSessionResult(user, accessTokens.Issue(user, now), newToken, expiresAt));
    }

    // Idempotent: no token, an unknown token or an already revoked one all succeed.
    // DECISION: the domain only exposes RevokeAllRefreshTokens, so logout ends every session of the user.
    public async Task<Result> LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result.Success();
        }

        var user = await users.GetByRefreshTokenHashAsync(refreshTokens.Hash(refreshToken), cancellationToken);
        if (user is null)
        {
            return Result.Success();
        }

        user.RevokeAllRefreshTokens(clock.GetUtcNow());
        await users.UpdateAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<User>> GetMeAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<User>(AuthErrors.Unauthenticated);
        }

        return user.IsActive ? Result.Success(user) : Result.Failure<User>(IdentityErrors.UserInactive);
    }
}
