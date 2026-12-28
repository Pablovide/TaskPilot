using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Infrastructure.Git;

internal static class RepositoryCloneServiceCollectionExtensions
{
    /// <summary>
    /// The clone store and the locator are one singleton, so they share the per-link locks. Both hosts register it and only the
    /// Worker resolves it: nothing runs and nothing touches the disk until then.
    /// </summary>
    public static IServiceCollection AddRepositoryCloneStore(this IServiceCollection services)
    {
        services.AddSingleton<IHostAddressResolver, DnsHostAddressResolver>();
        services.TryAddSingleton(GitTestHosts.None);
        services.AddSingleton<IGitHostConnections, GitHostConnections>();
        services.AddSingleton<RepositoryCloneStore>();
        services.AddSingleton<IRepositoryCloneStore>(provider => provider.GetRequiredService<RepositoryCloneStore>());
        services.AddSingleton<IRepositoryCloneLocator>(provider => provider.GetRequiredService<RepositoryCloneStore>());
        services.AddSingleton<GitSelfCheck>();
        return services;
    }
}
