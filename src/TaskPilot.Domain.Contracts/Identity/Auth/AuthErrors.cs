using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Auth;

public static class AuthErrors
{
    // DECISION: the domain has no Unauthenticated kind, so the 401 outcomes are Forbidden here and the Api maps these
    // codes to 401 (docs/api/conventions.md 2.2 and 2.3).
    public static readonly DomainError InvalidCredentials = DomainError.Forbidden(
        "Identity.InvalidCredentials", "Invalid credentials.");

    public static readonly DomainError RefreshTokenMissing = DomainError.Forbidden(
        "Auth.RefreshTokenMissing", "No refresh token was presented.");

    public static readonly DomainError Unauthenticated = DomainError.Forbidden(
        "Auth.Unauthenticated", "Authentication is required.");

    public static readonly DomainError ProjectNotFound = DomainError.NotFound(
        "Common.NotFound", "The resource was not found.");

    public static readonly DomainError PasswordPolicy = DomainError.Validation(
        "Identity.PasswordPolicy", "The password does not meet the policy.");
}
