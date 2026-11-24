using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Infrastructure.Secrets;

/// <summary>
/// Failures of <see cref="AesGcmSecretProtector"/>. DECISION: kept in Infrastructure (the brief forbids touching Domain.Contracts);
/// the descriptions never contain the value. Requested for Domain.Contracts in the WS2 report if a shared code is wanted.
/// </summary>
public static class SecretProtectionErrors
{
    public static readonly DomainError ProtectFailed = DomainError.Failure(
        "Secrets.ProtectFailed", "The secret could not be protected.");

    public static readonly DomainError Malformed = DomainError.Failure(
        "Secrets.Malformed", "The stored secret is not in a recognised format.");

    public static readonly DomainError UnknownKey = DomainError.Failure(
        "Secrets.UnknownKey", "The stored secret was protected with a key that is not configured.");

    public static readonly DomainError Tampered = DomainError.Failure(
        "Secrets.Tampered", "The stored secret could not be authenticated with the configured key.");
}
