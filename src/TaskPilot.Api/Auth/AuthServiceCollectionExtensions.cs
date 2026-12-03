using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Api.Auth;

public static class AuthServiceCollectionExtensions
{
    public const int DefaultLoginPermitLimit = 10;

    public const int DefaultRefreshPermitLimit = 60;

    public const int DefaultPasswordPermitLimit = 5;

    public const int DefaultAiProviderTestPermitLimit = 5;

    public const int DefaultRepositorySyncPermitLimit = 6;

    public static IServiceCollection AddTaskPilotAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        jwt.Validate();

        services.AddHttpContextAccessor();
        services.AddSingleton(jwt);
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
        services.AddHostedService<BootstrapHostedService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(JwtOptions.MaxClockSkewSeconds),
                    NameClaimType = AuthClaims.Subject,
                    RoleClaimType = AuthClaims.Role,
                };
                options.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        if (context.Exception is SecurityTokenExpiredException)
                        {
                            context.HttpContext.Items[ProblemAuthorizationResultHandler.ExpiredItem] = true;
                        }

                        return Task.CompletedTask;
                    },
                };
            });

        // DECISION: every endpoint requires an authenticated user unless it opts out with [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(AuthPolicies.AdminOnly, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaims.Role, nameof(Role.Admin)));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AuthPolicies.LoginRateLimit, http => IpWindow(http, configuration, "Login", DefaultLoginPermitLimit));
            options.AddPolicy(AuthPolicies.RefreshRateLimit, http => IpWindow(http, configuration, "Refresh", DefaultRefreshPermitLimit));
            // Review 1 #3: ChangeMyPassword verifies the current password, so it must not be an unthrottled guessing oracle for a
            // holder of an access token. Partitioned by user (authentication runs before the limiter), IP when anonymous.
            options.AddPolicy(AuthPolicies.PasswordRateLimit, http => UserWindow(http, configuration, "Password", DefaultPasswordPermitLimit));
            // TestAiProvider spends provider quota on every call: per administrator, 5 per minute (RateLimiting:AiProviderTest:*).
            options.AddPolicy(AuthPolicies.AiProviderTestRateLimit, http => UserWindow(http, configuration, "AiProviderTest", DefaultAiProviderTestPermitLimit));
            // DECISION (3.5b WS6 F1): the limiter runs before authorization, so a partition keyed by the project alone let callers
            // without access (even anonymous ones) spend a project's quota and lock its members out. The partition is the project AND
            // the caller (JWT subject, client IP when anonymous): each caller gets 6 per minute per project; the Sync idempotency rule
            // (no second message while Queued/Syncing) still bounds the work per project. Rejected: limiting inside the service after
            // the access guard (a second limiter mechanism beside the ASP.NET one).
            options.AddPolicy(AuthPolicies.RepositorySyncRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                $"RepositorySync:{ProjectPartition(http)}:{http.User.FindFirst(AuthClaims.Subject)?.Value ?? "ip:" + http.Connection.RemoteIpAddress}",
                _ => new FixedWindowRateLimiterOptions
                { PermitLimit = DefaultRepositorySyncPermitLimit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.OnRejected = async (context, cancellationToken) =>
            {
                var http = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                await ProblemResponses.WriteAsync(
                    http,
                    ProblemResponses.Create(http, StatusCodes.Status429TooManyRequests, "Http.TooManyRequests", "Too many requests"));
            };
        });

        // The model-binding problem factory lives in Http/ValidationProblemFactory (one place, K11 of task 3.1).
        return services;
    }

    /// <summary>Exception handler (5xx never leaks), rate limiter and authentication, in pipeline order.</summary>
    public static WebApplication UseTaskPilotAuth(this WebApplication app)
    {
        app.UseExceptionHandler(errorApp => errorApp.Run(context =>
        {
            var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            var problem = ProblemResponses.Create(
                context, StatusCodes.Status500InternalServerError, ProblemResponses.UnexpectedCode, "An unexpected error occurred");
            ApiLog.UnhandledException(
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("TaskPilot.Api.Unhandled"),
                exception ?? new InvalidOperationException("Unknown failure."),
                problem.TraceId);
            return ProblemResponses.WriteAsync(context, problem);
        }));
        // DECISION (review 1 #3): authentication runs before the limiter so a policy can partition by user; it never short-circuits
        // (authorization does), and the login/refresh policies partition by IP, so their behaviour is unchanged.
        app.UseAuthentication();
        app.UseRateLimiter();
        return app;
    }

    // DECISION (3.5b review 1 R1-06): the route value as typed has many spellings (letter case, braces, no dashes) and each one
    // had a quota of its own. One canonical form per project; whatever is not an id shares one bucket.
    private static string ProjectPartition(HttpContext http) =>
        Guid.TryParse(http.Request.RouteValues["projectId"]?.ToString(), out var projectId) ? projectId.ToString("D") : "unknown";

    // Partitioned by the authenticated user (the JWT subject), falling back to the client IP.
    private static RateLimitPartition<string> UserWindow(HttpContext http, IConfiguration configuration, string name, int defaultPermit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"{name}:{http.User.FindFirst(AuthClaims.Subject)?.Value ?? http.Connection.RemoteIpAddress?.ToString()}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = configuration.GetValue($"RateLimiting:{name}:PermitLimit", defaultPermit),
                Window = TimeSpan.FromSeconds(configuration.GetValue($"RateLimiting:{name}:WindowSeconds", 60)),
                QueueLimit = 0,
            });

    // Partitioned by client IP. DECISION: behind the Next rewrite every browser shares the web container's address, which is
    // why the refresh window is wider than the login window and both are configurable.
    private static RateLimitPartition<string> IpWindow(HttpContext http, IConfiguration configuration, string name, int defaultPermit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"{name}:{http.Connection.RemoteIpAddress}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = configuration.GetValue($"RateLimiting:{name}:PermitLimit", defaultPermit),
                Window = TimeSpan.FromSeconds(configuration.GetValue($"RateLimiting:{name}:WindowSeconds", 60)),
                QueueLimit = 0,
            });
}
