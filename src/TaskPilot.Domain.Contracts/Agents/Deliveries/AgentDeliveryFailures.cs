using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The fixed texts of the failure codes (C12) and the typed errors that carry a code through the delivery ports, as
/// <c>RepositorySyncFailures</c> does for a sync. No exception text, URL, vendor message or credential ever takes their place.
/// </summary>
public static class AgentDeliveryFailures
{
    private const string CodePrefix = "AgentDelivery.";

    public static string MessageFor(AgentDeliveryFailure failure) => failure switch
    {
        AgentDeliveryFailure.BranchMoved => "The branch changed while the agent was working. Run the agent again.",
        AgentDeliveryFailure.PushNotAllowed => "Agents are not allowed to push to the linked repository.",
        AgentDeliveryFailure.DefaultBranchRefused => "Agents never push to the default branch.",
        AgentDeliveryFailure.CiFileRefused => "The change edits a CI file. Agents cannot push CI files.",
        AgentDeliveryFailure.BaseNotAvailable => "The commit the agent started from is no longer available. Run the agent again.",
        AgentDeliveryFailure.PatchMismatch => "The commit would differ from the reviewed patch. Nothing was pushed.",
        AgentDeliveryFailure.AuthenticationFailed => "Authentication failed.",
        AgentDeliveryFailure.PermissionDenied => "The token has no permission to push.",
        AgentDeliveryFailure.RepositoryNotFound => "Repository not found.",
        AgentDeliveryFailure.HostNotAllowed => "Host not allowed.",
        AgentDeliveryFailure.PushRejected => "The repository rejected the push.",
        AgentDeliveryFailure.RepositoryTooLarge => "Repository too large.",
        AgentDeliveryFailure.NetworkError => "Network error.",
        AgentDeliveryFailure.TimedOut => "Timed out.",
        AgentDeliveryFailure.PullRequestPermissionDenied => "The token has no permission to create a pull request.",
        AgentDeliveryFailure.PullRequestRejected => "The host rejected the pull request.",
        AgentDeliveryFailure.RateLimited => "The host is limiting requests. Try again later.",
        AgentDeliveryFailure.PullRequestUnavailable => "The pull request service did not answer correctly.",
        AgentDeliveryFailure.Interrupted => "The delivery was interrupted too many times.",
        AgentDeliveryFailure.Unexpected => "Unexpected error.",
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "Unknown agent delivery failure."),
    };

    /// <summary>True for a code that leaves the delivery in Pushed: only the pull request is missing (G5).</summary>
    public static bool KeepsPushed(AgentDeliveryFailure failure) => failure
        is AgentDeliveryFailure.PullRequestPermissionDenied
        or AgentDeliveryFailure.PullRequestRejected
        or AgentDeliveryFailure.RateLimited
        or AgentDeliveryFailure.PullRequestUnavailable
        or AgentDeliveryFailure.Interrupted
        or AgentDeliveryFailure.Unexpected;

    /// <summary>True for a code that ends the delivery as Failed: every one except the conflict and the pull request codes.</summary>
    public static bool EndsAsFailed(AgentDeliveryFailure failure) => failure
        is not AgentDeliveryFailure.BranchMoved
        and not AgentDeliveryFailure.PullRequestPermissionDenied
        and not AgentDeliveryFailure.PullRequestRejected
        and not AgentDeliveryFailure.RateLimited
        and not AgentDeliveryFailure.PullRequestUnavailable;

    /// <summary>The error a delivery port returns for <paramref name="failure"/>; its code is "AgentDelivery." and the member name.</summary>
    public static DomainError ToError(AgentDeliveryFailure failure) =>
        DomainError.Failure(CodePrefix + failure, MessageFor(failure));

    /// <summary>Reads the code back from an error made by <see cref="ToError"/>.</summary>
    public static bool TryGetFailure(DomainError error, out AgentDeliveryFailure failure)
    {
        ArgumentNullException.ThrowIfNull(error);
        foreach (var candidate in Enum.GetValues<AgentDeliveryFailure>())
        {
            if (error.Code == CodePrefix + candidate)
            {
                failure = candidate;
                return true;
            }
        }

        failure = default;
        return false;
    }
}
