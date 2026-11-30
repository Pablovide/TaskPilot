namespace TaskPilot.Domain.Projects.Repositories.Sync;

/// <summary>How a repository message was handled. Every value means "handled": the delivery is acknowledged.</summary>
public enum RepositorySyncHandling
{
    /// <summary>The sync ran and its success is stored.</summary>
    Succeeded = 0,

    /// <summary>The sync failed for a business reason and one of the fixed messages is stored.</summary>
    Failed = 1,

    /// <summary>The message no longer applies (link removed, replaced or queued again); nothing was recorded.</summary>
    Stale = 2,

    /// <summary>The clone of a removed link was deleted.</summary>
    Deleted = 3,
}
