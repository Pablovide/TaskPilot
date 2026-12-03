using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Projects;

/// <summary>
/// The fixed, sanitized messages of a failed sync and the typed errors that carry them through <c>IRepositoryCloneStore</c>.
/// No exception text, URL or credential ever takes their place. The same strings are listed in docs/api/modules/projects.yaml.
/// </summary>
public static class RepositorySyncFailures
{
    public const string HostNotAllowed = "Host not allowed.";
    public const string AuthenticationFailed = "Authentication failed.";
    public const string RepositoryNotFound = "Repository not found.";
    public const string DefaultBranchNotFound = "Default branch not found.";
    public const string TimedOut = "Timed out.";
    public const string RepositoryTooLarge = "Repository too large.";
    public const string NetworkError = "Network error.";

    private const string CodePrefix = "RepositorySync.";

    public static string MessageFor(RepositorySyncFailure failure) => failure switch
    {
        RepositorySyncFailure.HostNotAllowed => HostNotAllowed,
        RepositorySyncFailure.AuthenticationFailed => AuthenticationFailed,
        RepositorySyncFailure.RepositoryNotFound => RepositoryNotFound,
        RepositorySyncFailure.DefaultBranchNotFound => DefaultBranchNotFound,
        RepositorySyncFailure.TimedOut => TimedOut,
        RepositorySyncFailure.RepositoryTooLarge => RepositoryTooLarge,
        RepositorySyncFailure.NetworkError => NetworkError,
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "Unknown repository sync failure."),
    };

    /// <summary>The error a clone store returns for <paramref name="failure"/>; its code is "RepositorySync." and the member name.</summary>
    public static DomainError ToError(RepositorySyncFailure failure) =>
        DomainError.Failure(CodePrefix + failure, MessageFor(failure));

    /// <summary>Reads the reason back from an error made by <see cref="ToError"/>.</summary>
    public static bool TryGetFailure(DomainError error, out RepositorySyncFailure failure)
    {
        ArgumentNullException.ThrowIfNull(error);
        foreach (var candidate in Enum.GetValues<RepositorySyncFailure>())
        {
            if (error.Code == CodePrefix + candidate)
            {
                failure = candidate;
                return true;
            }
        }

        failure = default;
        return false;
    }
}
