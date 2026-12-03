using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// DI of the shared agent runtime (WS1). The host adds the options (<c>AgentRuntimeOptions</c>, <c>AgentRunSweepOptions</c>), the
/// <c>IAgentRunLog</c> adapter (Infrastructure), a <see cref="TimeProvider"/> and the ports (repositories, unit of work, LLM client factory,
/// dispatcher); handler modules add their <see cref="IAgentRunHandler"/> and their templates with <see cref="AddPromptTemplates"/>.
/// </summary>
public static class AgentRuntimeServiceCollectionExtensions
{
    public static IServiceCollection AddAgentRuntime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ITokenEstimator, CharacterTokenEstimator>();
        services.TryAddSingleton<IPromptTemplateStore, EmbeddedPromptTemplateStore>();
        services.TryAddSingleton<IPromptBuilder, PromptBuilder>();
        services.TryAddScoped<AgentRunExecutor>();
        services.TryAddScoped<AgentRunSweep>();
        return services;
    }

    /// <summary>Registers <paramref name="assembly"/> as a source of embedded <c>Prompts/*.md</c> templates (once per assembly).</summary>
    public static IServiceCollection AddPromptTemplates(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);

        if (!services.Any(d => d.ServiceType == typeof(PromptTemplateAssembly)
            && d.ImplementationInstance is PromptTemplateAssembly existing && existing.Assembly == assembly))
        {
            services.AddSingleton(new PromptTemplateAssembly(assembly));
        }

        return services;
    }
}
