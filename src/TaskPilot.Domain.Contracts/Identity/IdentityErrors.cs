using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity;

public static class IdentityErrors
{
    public static readonly DomainError EmailInvalid = DomainError.Validation(
        "Identity.EmailInvalid", "Email address is not valid.");

    public static readonly DomainError EmailTaken = DomainError.Conflict(
        "Identity.EmailTaken", "A user with this email already exists.");

    public static readonly DomainError DisplayNameInvalid = DomainError.Validation(
        "Identity.DisplayNameInvalid", "Display name must be between 1 and 100 characters.");

    public static readonly DomainError PasswordHashInvalid = DomainError.Validation(
        "Identity.PasswordHashInvalid", "Password hash cannot be empty.");

    public static readonly DomainError CreatorNotAdmin = DomainError.Forbidden(
        "Identity.CreatorNotAdmin", "Only an active admin can create users.");

    public static readonly DomainError UserInactive = DomainError.Forbidden(
        "Identity.UserInactive", "The user is inactive.");

    public static readonly DomainError UserAlreadyActive = DomainError.Conflict(
        "Identity.UserAlreadyActive", "The user is already active.");

    public static readonly DomainError UserAlreadyInactive = DomainError.Conflict(
        "Identity.UserAlreadyInactive", "The user is already inactive.");

    public static readonly DomainError LastAdmin = DomainError.Conflict(
        "Identity.LastAdmin", "The last active admin cannot be deactivated or demoted.");

    public static readonly DomainError TokenHashInvalid = DomainError.Validation(
        "Identity.TokenHashInvalid", "Refresh token hash cannot be empty.");

    public static readonly DomainError TokenExpiryInvalid = DomainError.Validation(
        "Identity.TokenExpiryInvalid", "Refresh token expiry must be in the future.");

    public static readonly DomainError TokenNotFound = DomainError.NotFound(
        "Identity.TokenNotFound", "Refresh token not found for this user.");

    public static readonly DomainError TokenExpired = DomainError.Forbidden(
        "Identity.TokenExpired", "The refresh token has expired.");

    public static readonly DomainError TokenRevoked = DomainError.Forbidden(
        "Identity.TokenRevoked", "The refresh token has been revoked.");

    public static readonly DomainError TeamNameInvalid = DomainError.Validation(
        "Identity.TeamNameInvalid", "Team name must be between 1 and 100 characters.");

    public static readonly DomainError TeamNameTaken = DomainError.Conflict(
        "Identity.TeamNameTaken", "A team with this name already exists.");

    public static readonly DomainError MemberAlreadyInTeam = DomainError.Conflict(
        "Identity.MemberAlreadyInTeam", "The user is already a member of the team.");

    public static readonly DomainError MemberNotInTeam = DomainError.NotFound(
        "Identity.MemberNotInTeam", "The user is not a member of the team.");

    // B3 (task 3.2): shared errors pre-added by WS0 so the parallel workstreams never edit this file.
    public static readonly DomainError UserNotFound = DomainError.NotFound(
        "Identity.UserNotFound", "The user does not exist.");

    // Same code as AuthErrors.PasswordPolicy (BootstrapAdminService keeps using that alias); one condition, one code.
    public static readonly DomainError PasswordPolicy = DomainError.Validation(
        "Identity.PasswordPolicy", "The password must be between 12 and 128 characters.");

    public static readonly DomainError CurrentPasswordIncorrect = DomainError.Validation(
        "Identity.CurrentPasswordIncorrect", "The current password is incorrect.");
}
