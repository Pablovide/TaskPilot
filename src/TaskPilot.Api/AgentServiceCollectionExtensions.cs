using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api;

public static class AgentServiceCollectionExtensions
{
    public static IServiceCollection AddAnalystApiOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AnalystOptions>()
            .Bind(configuration.GetSection("Agents:Analyst"))
            .Validate(options => options.Validate().Count == 0, "Agents:Analyst options are invalid.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<AnalystOptions>>().Value);
        return services;
    }
}
