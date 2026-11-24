using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Infrastructure.Ai.Pricing;

namespace TaskPilot.Infrastructure.Secrets;

public static class AiAdminServiceCollectionExtensions
{
    /// <summary>The one registration call AddInfrastructure makes for the secret protector and the LLM pricing (WS2).</summary>
    public static IServiceCollection AddAiSecretsAndPricing(this IServiceCollection services, IConfiguration configuration) =>
        services.AddSecretProtection(configuration).AddLlmPricing();
}
