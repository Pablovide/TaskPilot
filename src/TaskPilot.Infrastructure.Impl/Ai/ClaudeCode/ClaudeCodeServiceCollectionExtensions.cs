using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Processes;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

public static class ClaudeCodeServiceCollectionExtensions
{
    /// <summary>
    /// Registers the CLI provider for Api and Worker. It needs <c>ISecretProtector</c> (AddAiSecretsAndPricing). Until it is called,
    /// <see cref="LlmClientFactory"/> answers "not supported yet" for the CLI kind.
    /// </summary>
    public static IServiceCollection AddClaudeCode(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var environment = configuration["DOTNET_ENVIRONMENT"] ?? configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["environment"];
        var isDevelopment = string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);

        services.Configure<ClaudeCodeOptions>(configuration.GetSection(ClaudeCodeOptions.SectionName));
        services.TryAddSingleton<IProcessRunner, ProcessRunner>();
        services.TryAddSingleton(sp => new ClaudeCodeClientFactory(
            sp.GetRequiredService<IOptions<ClaudeCodeOptions>>(),
            sp.GetRequiredService<IProcessRunner>(),
            sp.GetRequiredService<ISecretProtector>(),
            sp.GetRequiredService<ILoggerFactory>(),
            isDevelopment));
        services.TryAddSingleton<ClaudeCodeRuntimeInfo>();
        services.AddSingleton<IAiProviderRuntimeInfo>(sp => sp.GetRequiredService<ClaudeCodeRuntimeInfo>());

        return services;
    }
}
