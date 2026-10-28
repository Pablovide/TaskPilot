using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Infrastructure.Seeding;

namespace TaskPilot.Infrastructure.Identity;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityAdapters(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<IRefreshTokenGenerator, Sha256RefreshTokenGenerator>();
        services.AddScoped<IProjectAccessService, ProjectAccessService>();
        services.AddScoped<IDemoDataSeeder, DemoDataSeeder>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
