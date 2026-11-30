using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>
/// What a clone store must bring up to date. The credential stays encrypted; the store unprotects it only at the moment the
/// remote asks for it (3.5b G3). No member is a path: where the clone lives is the store's business.
/// </summary>
public sealed record RepositorySyncTarget(
    ProjectId ProjectId,
    RepositoryLinkId RepositoryLinkId,
    RepositoryUrl Url,
    BranchName DefaultBranch,
    EncryptedSecret? Credential);
