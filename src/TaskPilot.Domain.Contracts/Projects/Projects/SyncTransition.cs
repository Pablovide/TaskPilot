namespace TaskPilot.Domain.Projects.Projects;

/// <summary>
/// Outcome of a sync command. <see cref="Stale"/> means nothing changed because the report no longer applies (the link was
/// removed or replaced, or the sync it belongs to was superseded); it is not a failure, the caller just drops its work.
/// </summary>
public enum SyncTransition
{
    Applied = 0,
    Stale = 1,
}
