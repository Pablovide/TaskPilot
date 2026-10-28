using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Identity.Auth;

/// <summary>Creates the first administrator when none exists (the guard <c>User.CreateInitialAdmin</c> leaves to the application).</summary>
public sealed class BootstrapAdminService(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher)
{
    public const string DefaultDisplayName = "Administrator";

    public async Task<Result<BootstrapAdminOutcome>> EnsureAdminAsync(
        string? email, string? password, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (await users.CountActiveAdminsAsync(cancellationToken) > 0)
        {
            return Result.Success(BootstrapAdminOutcome.AlreadyExists);
        }

        var parsedEmail = Email.Create(email);
        if (parsedEmail.IsFailure)
        {
            return Result.Failure<BootstrapAdminOutcome>(parsedEmail.Error);
        }

        if (string.IsNullOrEmpty(password))
        {
            return Result.Failure<BootstrapAdminOutcome>(AuthErrors.PasswordPolicy);
        }

        var hash = PasswordHash.Create(passwordHasher.Hash(password));
        var name = DisplayName.Create(DefaultDisplayName);
        var emailTaken = await users.ExistsByEmailAsync(parsedEmail.Value, cancellationToken);
        var admin = User.CreateInitialAdmin(parsedEmail.Value, name.Value, hash.Value, emailTaken, now);
        if (admin.IsFailure)
        {
            return Result.Failure<BootstrapAdminOutcome>(admin.Error);
        }

        await users.AddAsync(admin.Value, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(BootstrapAdminOutcome.Created);
    }
}
