using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Deliveries;

namespace TaskPilot.Infrastructure.Git.Push;

public static class RepositoryWriterServiceCollectionExtensions
{
    /// <summary>Registers the port that pushes, in the Worker only: the Api has no clone and never writes to a remote.</summary>
    public static IServiceCollection AddRepositoryWriter(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IRepositoryWriter, RepositoryWriter>();
        return services;
    }
}
