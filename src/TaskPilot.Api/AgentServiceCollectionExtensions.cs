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

        // C18: the profile is copied into a pipeline run at queue time (hand-over); Full is refused at startup until task 9b.
        var pipeline = configuration.GetSection("Agents:Pipeline").Get<PipelineOptions>() ?? PipelineOptions.Default;
        var problems = pipeline.Validate();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("Invalid agent configuration: " + string.Join(" ", problems.Select(p => $"Agents:Pipeline: {p}")));
        }

        services.AddSingleton(pipeline);
        return services;
    }
}
