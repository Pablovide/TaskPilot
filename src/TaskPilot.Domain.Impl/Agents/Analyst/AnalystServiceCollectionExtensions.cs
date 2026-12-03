using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>Registers the Analyst handler (WS2 of 3.6). The Worker calls it next to the runtime's <c>AddAgentRuntime</c>.</summary>
public static class AnalystServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="AnalystRunHandler"/> as an <see cref="IAgentRunHandler"/> (scoped, like the repositories it uses), the
    /// options (the bound <paramref name="options"/> or the defaults) and the null diagnostics unless the host registered its own.
    /// The handler also needs <c>IRepositoryContextProvider</c> (Infrastructure, 3.5b) and the repositories.
    /// </summary>
    public static IServiceCollection AddAnalystAgent(this IServiceCollection services, AnalystOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (options is not null)
        {
            var problems = options.Validate();
            if (problems.Count > 0)
            {
                throw new ArgumentException($"Invalid analyst options: {string.Join(" ", problems)}", nameof(options));
            }

            services.RemoveAll<AnalystOptions>();
            services.AddSingleton(options);
        }
        else
        {
            services.TryAddSingleton(AnalystOptions.Default);
        }

        services.TryAddSingleton<IAnalystRunDiagnostics, NullAnalystRunDiagnostics>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentRunHandler, AnalystRunHandler>());
        return services;
    }
}
