using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>Registers the pipeline handler (3.8 WS2). The Worker calls it next to <c>AddAgentRuntime</c> and <c>AddAnalystAgent</c>.</summary>
public static class PipelineServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="PipelineRunHandler"/> as an <see cref="IAgentRunHandler"/> (scoped, like the repositories it uses), the
    /// options (the bound <paramref name="options"/>, an earlier registration, or the defaults) and this assembly's prompt templates.
    /// The handler also needs <c>IRepositoryContextProvider</c> and <c>IRepositoryFileReader</c> (Infrastructure, Worker only),
    /// <c>ITaskMemoryProvider</c> (task memory, 3.7), <c>AgentRuntimeOptions</c>, <c>IAgentRunLog</c> and the repositories.
    /// </summary>
    public static IServiceCollection AddPipelineAgent(this IServiceCollection services, PipelineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (options is not null)
        {
            var problems = options.Validate();
            if (problems.Count > 0)
            {
                throw new ArgumentException($"Invalid pipeline options: {string.Join(" ", problems)}", nameof(options));
            }

            services.RemoveAll<PipelineOptions>();
            services.AddSingleton(options);
        }
        else
        {
            services.TryAddSingleton(PipelineOptions.Default);
        }

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgentRunHandler, PipelineRunHandler>());
        services.AddPromptTemplates(typeof(PipelineRunHandler).Assembly);
        return services;
    }
}
