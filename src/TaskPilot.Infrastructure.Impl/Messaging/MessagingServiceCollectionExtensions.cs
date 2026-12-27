using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

public static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddTaskPilotMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton<RabbitMqConnection>();
        services.AddSingleton<IAgentRunDispatcher, RabbitMqAgentRunDispatcher>();
        services.AddSingleton<IRepositorySyncDispatcher, RabbitMqRepositorySyncDispatcher>();
        services.AddSingleton<IAgentDeliveryDispatcher, UnavailableAgentDeliveryDispatcher>();
        return services;
    }
}
