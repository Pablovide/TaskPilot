using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Git;

/// <summary>Whose REST API a host speaks.</summary>
internal enum GitHostVendor
{
    GitHub,
    GitLab,
    Bitbucket,
}

/// <summary>The REST API that stands in for a vendor's one behind a test host.</summary>
internal sealed record GitHostApi(GitHostVendor Vendor, Uri BaseAddress);

/// <summary>
/// The simulated Git hosts of the end-to-end tests (<c>Git__TestHosts</c>, ADR 0166). Exactly these <c>host:port</c> entries pass
/// the URL policy, skip the address filter and are checked against <c>Git__TestCertificateAuthority</c>. Read once when the
/// services are registered; outside Development a configured value stops the start.
/// </summary>
public sealed class GitTestHosts
{
    public const string HostsKey = "Git:TestHosts";
    public const string CertificateAuthorityKey = "Git:TestCertificateAuthority";
    public const string ApisKey = "Git:TestApis";

    private static readonly string[] EnvironmentKeys = ["environment", "ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT"];

    private readonly HashSet<string> hosts;
    private readonly Dictionary<string, GitHostApi> apis;
    private readonly X509Certificate2? authority;

    private GitTestHosts(HashSet<string> hosts, Dictionary<string, GitHostApi> apis, X509Certificate2? authority)
    {
        this.hosts = hosts;
        this.apis = apis;
        this.authority = authority;
    }

    /// <summary>No test host: what every real installation has.</summary>
    public static GitTestHosts None { get; } = new([], [], null);

    public bool Any => hosts.Count > 0;

    /// <exception cref="InvalidOperationException">A value is set outside Development, or is not valid.</exception>
    public static GitTestHosts FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (new[] { HostsKey, CertificateAuthorityKey, ApisKey }.All(key => string.IsNullOrWhiteSpace(configuration[key])))
        {
            return None;
        }

        // DECISION (ADR 0166): every name of the environment that is set must say Development, so two sources that disagree
        // refuse the start. Rejected: the first one found, which another source could contradict.
        var environments = EnvironmentKeys.Select(key => configuration[key]).OfType<string>().ToList();
        if (environments.Count == 0 || environments.Any(name => !name.Equals("Development", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                $"{HostsKey}, {CertificateAuthorityKey} and {ApisKey} are for tests only and are refused outside Development.");
        }

        var hosts = Split(configuration[HostsKey]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (hosts.Count == 0 || !hosts.All(IsHostAndPort))
        {
            throw new InvalidOperationException($"{HostsKey} must be a comma-separated list of host:port entries.");
        }

        return new GitTestHosts(hosts, ReadApis(configuration[ApisKey], hosts), ReadAuthority(configuration[CertificateAuthorityKey]));
    }

    internal bool Contains(Uri address) => hosts.Contains(KeyOf(address));

    internal GitHostApi? FindApi(RepositoryUrl repository) => apis.GetValueOrDefault(KeyOf(repository.Value));

    /// <summary>The usual checks of chain and host name, with the test authority as the only root.</summary>
    internal SslClientAuthenticationOptions CreateTlsOptions() => new()
    {
        CertificateChainPolicy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            CustomTrustStore = { authority! },
            RevocationMode = X509RevocationMode.NoCheck,
        },
    };

    public override string ToString() => string.Join(", ", hosts);

    private static Dictionary<string, GitHostApi> ReadApis(string? value, HashSet<string> hosts)
    {
        var apis = new Dictionary<string, GitHostApi>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Split(value))
        {
            var parts = entry.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length != 3
                || !hosts.Contains(parts[0])
                || !Enum.TryParse<GitHostVendor>(parts[1], ignoreCase: true, out var vendor)
                || !Enum.IsDefined(vendor)
                || !Uri.TryCreate(parts[2], UriKind.Absolute, out var address)
                || address.Scheme != Uri.UriSchemeHttps
                || !hosts.Contains(KeyOf(address))
                || !apis.TryAdd(parts[0], new GitHostApi(vendor, address)))
            {
                throw new InvalidOperationException(
                    $"{ApisKey} must be a comma-separated list of host:port|vendor|https address entries whose hosts are in {HostsKey}.");
            }
        }

        return apis;
    }

    private static X509Certificate2 ReadAuthority(string? path)
    {
        try
        {
            return Path.IsPathFullyQualified(path ?? string.Empty)
                ? X509CertificateLoader.LoadCertificateFromFile(path!)
                : throw new IOException("The path is not absolute.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new InvalidOperationException($"{CertificateAuthorityKey} must be the absolute path of a certificate file.", exception);
        }
    }

    private static string[] Split(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string KeyOf(Uri address) => string.Create(CultureInfo.InvariantCulture, $"{address.IdnHost}:{address.Port}");

    private static bool IsHostAndPort(string entry) =>
        entry.Split(':') is [var host, var port]
        && Uri.CheckHostName(host) is UriHostNameType.Dns or UriHostNameType.IPv4
        && int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number is >= 1 and <= 65535;
}

public static partial class GitTestHostsServiceProviderExtensions
{
    /// <summary>One warning when the process starts with test hosts; nothing otherwise.</summary>
    public static void WarnAboutGitTestHosts(this IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.GetRequiredService<GitTestHosts>() is { Any: true } hosts)
        {
            LogTestHosts(services.GetRequiredService<ILogger<GitTestHosts>>(), hosts);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Git test hosts are active, without the address filter: {Hosts}. For tests only.")]
    private static partial void LogTestHosts(ILogger logger, GitTestHosts hosts);
}
