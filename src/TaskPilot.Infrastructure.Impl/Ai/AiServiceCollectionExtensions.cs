using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>
    /// Registers the LLM client factory (singleton, with its cache), the named-client configuration of the Ollama endpoints and the
    /// handler that clears the cache on <c>AiProviderConfigChanged</c>. Called by <c>AddInfrastructure</c>, so Api and Worker share it.
    /// The handler is registered explicitly: the handler scan only covers Domain.Impl (C10).
    /// </summary>
    public static IServiceCollection AddAi(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<AiOllamaOptions>(configuration.GetSection(AiOllamaOptions.SectionName));
        services.AddHttpClient();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<HttpClientFactoryOptions>, OllamaHttpClientConfigurator>());
        services.AddSingleton<LlmClientFactory>();
        services.AddSingleton<ILlmClientFactory>(sp => sp.GetRequiredService<LlmClientFactory>());
        services.AddScoped<IDomainEventHandler<AiProviderConfigChanged>, AiProviderConfigChangedHandler>();

        // 3.6 R6: the agent runtime logs through a Domain port; prompt text only in Development (lead M2).
        var environment = configuration["DOTNET_ENVIRONMENT"] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["environment"];
        var isDevelopment = string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);
        services.AddSingleton<IAgentRunLog>(sp => new LoggerAgentRunLog(
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<LoggerAgentRunLog>>(), isDevelopment));

        return services;
    }
}
