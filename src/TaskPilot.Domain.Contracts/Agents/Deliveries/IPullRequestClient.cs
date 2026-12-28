using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The pull requests of the known hosts (G5), registered in the Worker only. It finds, creates or comments; it never merges,
/// approves, closes, assigns or labels.
/// </summary>
public interface IPullRequestClient
{
    /// <summary>False for a host without an adapter: the delivery then ends without a pull request.</summary>
    bool Supports(RepositoryUrl repository);

    /// <summary>
    /// Makes sure that an open pull request from the source to the target branch exists and names this run, and answers its number
    /// and address. Repeating it changes nothing (C10). A business failure is a failed result made by
    /// <see cref="AgentDeliveryFailures.ToError"/> with a code of <see cref="AgentDeliveryFailures.KeepsPushed"/>. Throws
    /// <see cref="NotSupportedException"/> for a host that <see cref="Supports"/> refuses.
    /// </summary>
    Task<Result<PullRequestReference>> EnsureAsync(PullRequestRequest request, CancellationToken cancellationToken);
}
