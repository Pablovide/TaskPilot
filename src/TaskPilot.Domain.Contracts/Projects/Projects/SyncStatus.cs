namespace TaskPilot.Domain.Projects.Projects;

/// <summary>State of the Worker's read-only clone of a linked repository (3.5b G4). Stored as a number: append only.</summary>
public enum SyncStatus
{
    NeverSynced = 0,
    Queued = 1,
    Syncing = 2,
    Succeeded = 3,
    Failed = 4,
}
