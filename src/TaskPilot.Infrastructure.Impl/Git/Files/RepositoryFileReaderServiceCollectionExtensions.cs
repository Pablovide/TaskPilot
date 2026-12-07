using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Infrastructure.Git.Files;

/// <summary>Registers read-only clone file access in the Worker only.</summary>
public static class RepositoryFileReaderServiceCollectionExtensions
{
    public static IServiceCollection AddRepositoryFileReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IRepositoryFileReader, RepositoryFileReader>();
        return services;
    }
}
