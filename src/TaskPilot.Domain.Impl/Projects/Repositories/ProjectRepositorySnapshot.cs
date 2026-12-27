using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Projects.Repositories;

public sealed record ProjectRepositorySnapshot(Guid Id, Uri Url, string DefaultBranch, bool HasCredentials,
    SyncStatus SyncStatus, DateTimeOffset? LastSyncedAt, string? LastSyncError, string? HeadCommit, long? RepositorySizeBytes,
    bool SyncStale, bool AllowAgentPush);
