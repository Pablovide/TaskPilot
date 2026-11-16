using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common;

/// <summary>Optimistic concurrency failures (docs/api/conventions.md 2, ADR 0039 and ADR 0070). They carry their own
/// <see cref="ErrorType"/> because the HTTP status (428, 412) has no counterpart among the generic kinds.</summary>
public static class ConcurrencyErrors
{
    public static readonly DomainError PreconditionRequired = new(
        "Concurrency.PreconditionRequired",
        "This operation needs an If-Match header with the version the client last read.",
        ErrorType.PreconditionRequired);

    public static readonly DomainError PreconditionFailed = new(
        "Concurrency.PreconditionFailed",
        "The resource changed since the version in If-Match. Reload it and try again.",
        ErrorType.PreconditionFailed);

    public static readonly DomainError Conflict = DomainError.Conflict(
        "Concurrency.Conflict",
        "The resource kept changing while the request was applied. Try again.");
}
