using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

/// <summary>Registers the fixed-host pull request adapters with the shared Git host connection policy.</summary>
public static class PullRequestServiceCollectionExtensions
{
    public static IServiceCollection AddPullRequestAdapters(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddScoped<IPullRequestClient>(provider =>
        {
            return new PullRequestClient(
                provider.GetRequiredService<TaskPilot.Domain.Agents.Llm.ISecretProtector>(),
                provider.GetRequiredService<IGitHostConnections>(),
                configuration["App:PublicUrl"],
                provider.GetRequiredService<ILogger<PullRequestClient>>());
        });
        return services;
    }
}
