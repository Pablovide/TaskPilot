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

    // DECISION (B3): the contract names a missing or invisible team `Common.NotFound` (projects.yaml TeamNotFound), which the
    // Identity.-prefixed IdentityErrors catalogue cannot hold (IdentityErrorsTests), so it lives here beside ProjectNotFound.
    public static readonly DomainError TeamNotFound = DomainError.NotFound(
        "Common.NotFound", "The resource was not found.");

    // Alias of IdentityErrors.PasswordPolicy: one code for one condition.
    public static readonly DomainError PasswordPolicy = IdentityErrors.PasswordPolicy;
}
