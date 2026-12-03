namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Read-only git access settings of a project. The credential is never returned.</summary>
public sealed record RepositoryLinkDto
{
    public required Guid Id { get; init; }

    public required Uri Url { get; init; }

    public required string DefaultBranch { get; init; }

    public required bool HasCredentials { get; init; }

    public required DateTimeOffset? LastSyncedAt { get; init; }
    public required string SyncStatus { get; init; }
    public required string? LastSyncError { get; init; }
    public required string? HeadCommit { get; init; }
    public required long? RepositorySizeBytes { get; init; }
    /// <summary>True while a Queued or Syncing state is old enough that a new sync may be requested.</summary>
    public required bool SyncStale { get; init; }
}
