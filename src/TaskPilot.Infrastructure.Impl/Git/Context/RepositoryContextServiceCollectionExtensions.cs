using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Infrastructure.Git.Context;

public static class RepositoryContextServiceCollectionExtensions
{
    /// <summary>
    /// Registers the repository context provider and the token estimator. Worker only (3.5b ADR 0105): it needs the clone
    /// locator of the clone store and the clones themselves, which the Api does not have, so <c>AddInfrastructure</c> does not
    /// call it.
    /// </summary>
    public static IServiceCollection AddRepositoryContext(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ITokenEstimator, CharacterTokenEstimator>();
        services.TryAddSingleton<RepositoryContextBuilder>();
        services.AddScoped<IRepositoryContextProvider, RepositoryContextProvider>();

        return services;
    }
}
