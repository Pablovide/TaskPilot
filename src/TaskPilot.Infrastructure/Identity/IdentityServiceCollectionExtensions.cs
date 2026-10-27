using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Infrastructure.Identity;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityAdapters(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<IRefreshTokenGenerator, Sha256RefreshTokenGenerator>();
        return services;
    }
}
