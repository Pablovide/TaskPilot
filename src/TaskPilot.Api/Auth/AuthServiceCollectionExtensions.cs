using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Api.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddTaskPilotAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IProjectAccessService, ProjectAccessService>();
        return services;
    }
}
