using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Seeding;

namespace TaskPilot.Domain;

public static class DomainServiceCollectionExtensions
{
    public static IServiceCollection AddDomain(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new AuthOptions());
        services.AddScoped<AuthService>();
        services.AddScoped<BootstrapAdminService>();
        services.AddScoped<DemoDataSeeder>();
        return services;
    }
}
