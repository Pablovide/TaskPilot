using Microsoft.Extensions.Options;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Infrastructure.Git;

/// <summary>Installation allow-list; compare normalized DNS names exactly and case-insensitively.</summary>
public sealed class RepositoryUrlPolicy(IOptions<GitOptions> options, GitTestHosts? testHosts = null) : IRepositoryUrlPolicy
{
    public Result EnsureAllowed(RepositoryUrl url)
    {
        ArgumentNullException.ThrowIfNull(url);
        var host = url.Value.IdnHost;
        // DECISION: reject a trailing dot instead of normalizing it; allow-list entries remain canonical host names.
        if (host.EndsWith('.'))
        {
            return Result.Failure(ProjectErrors.RepositoryHostNotAllowed);
        }

        if (testHosts?.Contains(url.Value) == true)
        {
            return Result.Success();
        }

        // DECISION (review 1 R1-09): a bare entry allows the default https port only; another port needs an entry that names
        // exactly this "host:port" ("[address]:port" for an IPv6 literal).
        var withPort = url.Value.HostNameType == UriHostNameType.IPv6
            ? $"[{host.Trim('[', ']')}]:{url.Value.Port}"
            : $"{host}:{url.Value.Port}";
        return options.Value.AllowedHostList.Any(allowed =>
            (url.Value.IsDefaultPort && Matches(allowed, host)) || Matches(allowed, withPort))
            ? Result.Success()
            : Result.Failure(ProjectErrors.RepositoryHostNotAllowed);
    }

    private static bool Matches(string allowed, string candidate) =>
        string.Equals(allowed.Trim().TrimEnd('.'), candidate, StringComparison.OrdinalIgnoreCase);
}
