using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// One branch of a linked repository, as the writer needs it. The credential stays encrypted; the writer unprotects it only when
/// the remote asks for it.
/// </summary>
/// <param name="ProjectId">The project of the link; with the link id it names the clone.</param>
/// <param name="RepositoryLinkId">The link of the delivery.</param>
/// <param name="Url">The address of the link.</param>
/// <param name="DefaultBranch">The branch the writer refuses, whatever the caller checked.</param>
/// <param name="Credential">The stored token of the link; agent push needs one.</param>
/// <param name="Branch">The working branch.</param>
public sealed record RepositoryPushTarget(
    ProjectId ProjectId,
    RepositoryLinkId RepositoryLinkId,
    RepositoryUrl Url,
    BranchName DefaultBranch,
    EncryptedSecret Credential,
    BranchName Branch)
{
    /// <summary>The default branch of the remote itself, refused like the one of the link: the branch that HEAD of the remote names; null when the remote did not say it or no sync has read it yet (SA-2).</summary>
    public BranchName? RemoteDefaultBranch { get; init; }
}
