using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Infrastructure.Ai.Pricing;

public static class PricingServiceCollectionExtensions
{
    public static IServiceCollection AddLlmPricing(this IServiceCollection services) =>
        services.AddSingleton<ILlmPricing, ConfigLlmPricing>();
}
