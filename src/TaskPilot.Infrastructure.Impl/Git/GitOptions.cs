using System.Globalization;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// Bound from the "Git" section (<c>Git__AllowedHosts</c>, <c>Git__ClonesRoot</c>, <c>Git__SyncTimeoutSeconds</c>,
/// <c>Git__MaxRepositorySizeMB</c>, <c>Git__PushTimeoutSeconds</c>, <c>Git__CommitEmail</c>; 3.5b G10, C8). Configuration only: no API changes it.
/// </summary>
public sealed class GitOptions
{
    public const string SectionName = "Git";

    public const string DefaultAllowedHosts = "github.com,gitlab.com,bitbucket.org";

    public const int DefaultSyncTimeoutSeconds = 300;

    /// <summary>
    /// DECISION (review 1 R1-12, ADR 0107): below RabbitMQ's default consumer timeout (30 minutes), after which the broker
    /// closes the channel of an unacknowledged delivery.
    /// </summary>
    public const int MaxSyncTimeoutSeconds = 1500;

    public const int DefaultPushTimeoutSeconds = 120;

    /// <summary>
    /// DECISION (ADR 0166): the limit covers a push with its retries, so 600 keeps an attempt with the default sync timeout below
    /// RabbitMQ's consumer timeout as well.
    /// </summary>
    public const int MaxPushTimeoutSeconds = 600;

    public const string DefaultCommitEmail = "agent@taskpilot.invalid";

    public const int DefaultMaxRepositorySizeMB = 500;

    /// <summary>
    /// Comma-separated <c>host</c> or <c>host:port</c> entries, matched exactly and case-insensitively by the URL policy. A bare
    /// host allows the default https port only.
    /// </summary>
    public string AllowedHosts { get; set; } = DefaultAllowedHosts;

    /// <summary>
    /// Folder of the Worker's clones; must be an absolute path. DECISION: the default is a folder under the temp directory
    /// (Development); the compose stack sets it to the mounted volume.
    /// </summary>
    public string ClonesRoot { get; set; } = Path.Combine(Path.GetTempPath(), "taskpilot-repos");

    public int SyncTimeoutSeconds { get; set; } = DefaultSyncTimeoutSeconds;

    /// <summary>The limit of one push of an agent's commit, its retries included (ADR 0166).</summary>
    public int PushTimeoutSeconds { get; set; } = DefaultPushTimeoutSeconds;

    /// <summary>The address of the author and committer of the agent's commits.</summary>
    public string CommitEmail { get; set; } = DefaultCommitEmail;

    public int MaxRepositorySizeMB { get; set; } = DefaultMaxRepositorySizeMB;

    public IReadOnlyList<string> AllowedHostList =>
        (AllowedHosts ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public TimeSpan SyncTimeout => TimeSpan.FromSeconds(SyncTimeoutSeconds);

    public TimeSpan PushTimeout => TimeSpan.FromSeconds(PushTimeoutSeconds);

    public long MaxRepositorySizeBytes => MaxRepositorySizeMB * 1024L * 1024L;
}

public static class GitOptionsServiceCollectionExtensions
{
    /// <summary>Binds and validates <see cref="GitOptions"/>; the host refuses to start on an invalid value.</summary>
    // DECISION: an invalid value fails startup instead of falling back to a default, so a typo never silently changes the
    // allow-list or a limit. An entry is a host name, optionally with ":port" (review 1 R1-09; an IPv6 literal then needs its
    // brackets): no scheme, path, user or wildcard.
    public static IServiceCollection AddGitOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Not part of GitOptions: read once, here, so nothing that changes later can add a test host.
        services.AddSingleton(GitTestHosts.FromConfiguration(configuration));
        services.Configure<GitOptions>(configuration.GetSection(GitOptions.SectionName));
        services.AddOptions<GitOptions>()
            .Validate(
                options => options.AllowedHostList is { Count: > 0 } hosts
                    && hosts.All(IsAllowedHostEntry),
                "Git:AllowedHosts must be a comma-separated list of host or host:port entries (no scheme, path or wildcard).")
            .Validate(options => Path.IsPathFullyQualified(options.ClonesRoot ?? string.Empty), "Git:ClonesRoot must be an absolute path.")
            .Validate(
                options => options.SyncTimeoutSeconds is > 0 and <= GitOptions.MaxSyncTimeoutSeconds,
                "Git:SyncTimeoutSeconds must be between 1 and 1500.")
            .Validate(
                options => options.PushTimeoutSeconds is > 0 and <= GitOptions.MaxPushTimeoutSeconds,
                "Git:PushTimeoutSeconds must be between 1 and 600.")
            .Validate(
                options => IsPlainAddress(options.CommitEmail),
                "Git:CommitEmail must be one plain e-mail address.")
            .Validate(options => options.MaxRepositorySizeMB > 0, "Git:MaxRepositorySizeMB must be greater than 0.")
            .ValidateOnStart();

        return services;
    }

    /// <summary>How long a sync may take as the domain sees it, from the same <c>Git</c> options in the Api and the Worker.</summary>
    public static IServiceCollection AddRepositorySyncTiming(this IServiceCollection services) =>
        services.AddSingleton(provider => new RepositorySyncTiming(
            provider.GetRequiredService<IOptions<GitOptions>>().Value.SyncTimeout + RepositorySyncTiming.StaleMargin,
            RepositorySyncTiming.DefaultAfterRequestTimeout));

    /// <summary>How long a delivery may take as the domain sees it (ADR 0164), from the same <c>Git</c> options in the Api and the Worker.</summary>
    public static IServiceCollection AddAgentDeliveryTiming(this IServiceCollection services) =>
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<GitOptions>>().Value;
            return AgentDeliveryTiming.From(options.PushTimeout, options.SyncTimeout);
        });

    // Stricter than the RFC: no quoted or commented form, and nothing that ends the address in a commit header.
    private static bool IsPlainAddress(string? value) =>
        value is { Length: > 0 and <= 254 }
        && !value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || "<>()\"\\,;:".Contains(c, StringComparison.Ordinal))
        && MailAddress.TryCreate(value, out var address)
        && address.Address == value;

    private static bool IsAllowedHostEntry(string entry)
    {
        if (Uri.CheckHostName(entry) != UriHostNameType.Unknown)
        {
            return true;
        }

        var separator = entry.LastIndexOf(':');
        if (separator <= 0
            || !int.TryParse(entry.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            || port is < 1 or > 65535)
        {
            return false;
        }

        var host = entry[..separator];
        var kind = Uri.CheckHostName(host);
        // "::1:8443" is ambiguous, so an IPv6 address with a port needs brackets.
        return kind != UriHostNameType.Unknown && (kind != UriHostNameType.IPv6 || host.StartsWith('['));
    }
}
