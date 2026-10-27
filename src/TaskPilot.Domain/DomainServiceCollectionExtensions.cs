using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Domain;

public static class DomainServiceCollectionExtensions
{
    public static IServiceCollection AddDomain(this IServiceCollection services)
    {
        services.AddSingleton(new AuthOptions());
        services.AddScoped<AuthService>();
        services.AddScoped<BootstrapAdminService>();
        return services;
    }
}
