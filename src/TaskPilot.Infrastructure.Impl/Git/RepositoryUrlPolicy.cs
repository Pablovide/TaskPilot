using Microsoft.Extensions.Options;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Infrastructure.Git;

/// <summary>Installation allow-list; compare normalized DNS names exactly and case-insensitively.</summary>
public sealed class RepositoryUrlPolicy(IOptions<GitOptions> options) : IRepositoryUrlPolicy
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

        return options.Value.AllowedHostList.Any(allowed =>
            string.Equals(allowed.Trim().TrimEnd('.'), host, StringComparison.OrdinalIgnoreCase))
            ? Result.Success()
            : Result.Failure(ProjectErrors.RepositoryHostNotAllowed);
    }
}
