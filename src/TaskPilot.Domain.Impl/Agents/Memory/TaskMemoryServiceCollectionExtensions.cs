using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>Registers <see cref="ITaskMemoryProvider"/> (C17); called by <c>AddDomain</c>, so both hosts have it.</summary>
public static class TaskMemoryServiceCollectionExtensions
{
    /// <summary>
    /// DECISION: a factory with fallbacks, because only the Worker binds <see cref="AgentRuntimeOptions"/> (<c>Agents__Memory__Share</c>)
    /// and registers an <see cref="ITokenEstimator"/>; the Api never builds a prompt, so it gets the defaults and still validates.
    /// </summary>
    public static IServiceCollection AddTaskMemory(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ITaskMemoryProvider>(Create);
        return services;
    }

    private static TaskMemoryProvider Create(IServiceProvider provider) => new(
        provider.GetService<ITokenEstimator>() ?? new CharacterTokenEstimator(),
        provider.GetService<AgentRuntimeOptions>()?.MemoryShare ?? AgentRuntimeOptions.DefaultMemoryShare);
}
