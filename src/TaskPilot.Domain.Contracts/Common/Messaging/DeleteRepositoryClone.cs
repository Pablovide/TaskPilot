using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Messaging;

/// <summary>Asks the Worker to remove the clone of a link that no longer exists.</summary>
public sealed record DeleteRepositoryClone(ProjectId ProjectId, RepositoryLinkId LinkId);
