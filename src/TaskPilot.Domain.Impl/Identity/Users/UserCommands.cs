using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Domain.Identity.Users;

/// <summary>Administrator user management (U5) and the caller's own password change (U4). <c>now</c> is always a parameter (B12).</summary>
public sealed class UserCommands(IUserRepository users, IOptimisticUnitOfWork unitOfWork, IPasswordHasher passwordHasher)
{
    public const int PasswordMinLength = 12;

    public const int PasswordMaxLength = 128;

    public async Task<Result<User>> CreateAsync(
        UserId actorId, string? email, string? displayName, string? password, Role role, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(role))
        {
            return Result.Failure<User>(UserCommandErrors.RoleInvalid);
        }

        var actor = await users.GetByIdAsync(actorId, cancellationToken);
        if (actor is null)
        {
            return Result.Failure<User>(AuthErrors.Unauthenticated);
        }

        var parsedEmail = Email.Create(email);
        if (parsedEmail.IsFailure)
        {
            return Result.Failure<User>(parsedEmail.Error);
        }

        var parsedName = DisplayName.Create(displayName);
        if (parsedName.IsFailure)
        {
            return Result.Failure<User>(parsedName.Error);
        }

        if (!IsValidPassword(password))
        {
            return Result.Failure<User>(IdentityErrors.PasswordPolicy);
        }

        var emailTaken = await users.ExistsByEmailAsync(parsedEmail.Value, cancellationToken);
        var hash = PasswordHash.Create(passwordHasher.Hash(password!));
        var created = User.Create(actor, parsedEmail.Value, parsedName.Value, hash.Value, role, emailTaken, now);
        if (created.IsFailure)
        {
            return created;
        }

        await users.AddAsync(created.Value, cancellationToken);

        // DECISION (review 1 #2): two parallel creates with the same new email both pass ExistsByEmailAsync; the loser fails on the
        // unique email index, which the checked save reports as a failure instead of a 500. The only unique constraint on a new user
        // row is the email, so the loser answers the catalogued 409 Identity.EmailTaken.
        var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
        if (saved.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return Result.Failure<User>(IdentityErrors.EmailTaken);
        }

        return created;
    }

    // DECISION (U5/B10): self-demotion is allowed; only the domain's LastAdmin rule refuses it.
    public Task<Result<User>> ChangeRoleAsync(
        UserId userId, Role role, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        MutateAsync(
            userId,
            (user, count) => Enum.IsDefined(role) ? user.ChangeRole(role, count, now) : Result.Failure(UserCommandErrors.RoleInvalid),
            cancellationToken);

    public Task<Result<User>> DeactivateAsync(UserId userId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        MutateAsync(userId, (user, count) => user.Deactivate(now, count), cancellationToken);

    public Task<Result<User>> ReactivateAsync(UserId userId, CancellationToken cancellationToken = default) =>
        MutateAsync(userId, (user, _) => user.Reactivate(), cancellationToken);

    // DECISION: ChangeMyPassword lives here (not in AuthService) because it shares the hasher, the policy and the user repository.
    public async Task<Result> ChangeMyPasswordAsync(
        UserId userId, string? currentPassword, string? newPassword, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(AuthErrors.Unauthenticated);
        }

        if (!user.IsActive)
        {
            return Result.Failure(IdentityErrors.UserInactive);
        }

        if (!passwordHasher.Verify(user.PasswordHash.Value, currentPassword ?? string.Empty))
        {
            return Result.Failure(IdentityErrors.CurrentPasswordIncorrect);
        }

        if (!IsValidPassword(newPassword))
        {
            return Result.Failure(IdentityErrors.PasswordPolicy);
        }

        var hash = PasswordHash.Create(passwordHasher.Hash(newPassword!));
        var changed = user.ChangePassword(hash.Value, now);
        if (changed.IsFailure)
        {
            return changed;
        }

        await users.UpdateAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<Result<User>> MutateAsync(
        UserId userId, Func<User, int, Result> mutate, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure<User>(IdentityErrors.UserNotFound);
        }

        var count = await users.CountActiveAdminsAsync(cancellationToken);
        var outcome = mutate(user, count);
        if (outcome.IsFailure)
        {
            return Result.Failure<User>(outcome.Error);
        }

        await users.UpdateAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(user);
    }

    private static bool IsValidPassword(string? password) =>
        password is { Length: >= PasswordMinLength and <= PasswordMaxLength };
}
