using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Messaging;

/// <summary>Asks the Worker to bring the clone of a repository link up to date. It carries no URL and no credential.</summary>
public sealed record SyncRepository(ProjectId ProjectId, RepositoryLinkId LinkId, DateTimeOffset RequestedAt);
