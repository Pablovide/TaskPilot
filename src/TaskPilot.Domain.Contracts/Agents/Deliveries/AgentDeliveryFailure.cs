namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>Why a delivery did not go on (C12). Stored by number and answered by name, so append only.</summary>
public enum AgentDeliveryFailure
{
    /// <summary>The only code of <see cref="AgentDeliveryStatus.Conflict"/>.</summary>
    BranchMoved = 0,

    PushNotAllowed = 1,
    DefaultBranchRefused = 2,
    CiFileRefused = 3,
    BaseNotAvailable = 4,
    PatchMismatch = 5,
    AuthenticationFailed = 6,
    PermissionDenied = 7,
    RepositoryNotFound = 8,
    HostNotAllowed = 9,

    /// <summary>The server refused the ref although the branch had not moved: a protected branch or a server rule.</summary>
    PushRejected = 10,

    RepositoryTooLarge = 11,
    NetworkError = 12,
    TimedOut = 13,

    PullRequestPermissionDenied = 14,
    PullRequestRejected = 15,
    RateLimited = 16,
    PullRequestUnavailable = 17,

    /// <summary>The Worker lost too many attempts in a row.</summary>
    Interrupted = 18,

    Unexpected = 19,
}
