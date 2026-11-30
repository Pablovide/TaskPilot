using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// Bound from the "Git" section (<c>Git__AllowedHosts</c>, <c>Git__ClonesRoot</c>, <c>Git__SyncTimeoutSeconds</c>,
/// <c>Git__MaxRepositorySizeMB</c>; 3.5b G10, C8). Configuration only: no API changes it.
/// </summary>
public sealed class GitOptions
{
    public const string SectionName = "Git";

    public const string DefaultAllowedHosts = "github.com,gitlab.com,bitbucket.org";

    public const int DefaultSyncTimeoutSeconds = 300;

    public const int MaxSyncTimeoutSeconds = 3600;

    public const int DefaultMaxRepositorySizeMB = 500;

    /// <summary>Comma-separated host names, matched exactly and case-insensitively by the URL policy.</summary>
    public string AllowedHosts { get; set; } = DefaultAllowedHosts;

    /// <summary>
    /// Folder of the Worker's clones; must be an absolute path. DECISION: the default is a folder under the temp directory
    /// (Development); the compose stack sets it to the mounted volume.
    /// </summary>
    public string ClonesRoot { get; set; } = Path.Combine(Path.GetTempPath(), "taskpilot-repos");

    public int SyncTimeoutSeconds { get; set; } = DefaultSyncTimeoutSeconds;

    public int MaxRepositorySizeMB { get; set; } = DefaultMaxRepositorySizeMB;

    public IReadOnlyList<string> AllowedHostList =>
        (AllowedHosts ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public TimeSpan SyncTimeout => TimeSpan.FromSeconds(SyncTimeoutSeconds);

    public long MaxRepositorySizeBytes => MaxRepositorySizeMB * 1024L * 1024L;
}

public static class GitOptionsServiceCollectionExtensions
{
    /// <summary>Binds and validates <see cref="GitOptions"/>; the host refuses to start on an invalid value.</summary>
    // DECISION: an invalid value fails startup instead of falling back to a default, so a typo never silently changes the
    // allow-list or a limit. A host entry is a bare name: no scheme, port, path, user or wildcard.
    public static IServiceCollection AddGitOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<GitOptions>(configuration.GetSection(GitOptions.SectionName));
        services.AddOptions<GitOptions>()
            .Validate(
                options => options.AllowedHostList is { Count: > 0 } hosts
                    && hosts.All(host => Uri.CheckHostName(host) != UriHostNameType.Unknown),
                "Git:AllowedHosts must be a comma-separated list of host names (no scheme, port, path or wildcard).")
            .Validate(options => Path.IsPathFullyQualified(options.ClonesRoot ?? string.Empty), "Git:ClonesRoot must be an absolute path.")
            .Validate(
                options => options.SyncTimeoutSeconds is > 0 and <= GitOptions.MaxSyncTimeoutSeconds,
                "Git:SyncTimeoutSeconds must be between 1 and 3600.")
            .Validate(options => options.MaxRepositorySizeMB > 0, "Git:MaxRepositorySizeMB must be greater than 0.")
            .ValidateOnStart();

        return services;
    }
}
