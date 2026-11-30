namespace TaskPilot.Domain.Projects.Projects;

/// <summary>Why a sync failed (3.5b G4). The only text ever stored or shown is the one of <see cref="RepositorySyncFailures"/>.</summary>
public enum RepositorySyncFailure
{
    HostNotAllowed = 0,
    AuthenticationFailed = 1,
    RepositoryNotFound = 2,
    DefaultBranchNotFound = 3,
    TimedOut = 4,
    RepositoryTooLarge = 5,
    NetworkError = 6,
}
