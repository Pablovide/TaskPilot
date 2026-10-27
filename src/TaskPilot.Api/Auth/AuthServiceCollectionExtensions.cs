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

        // DECISION: model-binding failures (missing header, malformed body) use the contract shape: Validation.Failed + errors.
        services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = context =>
            {
                var errors = context.ModelState
                    .Where(entry => entry.Value is { Errors.Count: > 0 })
                    .ToDictionary(
                        entry => ToCamelPath(entry.Key),
                        entry => entry.Value!.Errors
                            .Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "The value is invalid." : e.ErrorMessage)
                            .ToArray());
                var problem = ProblemResponses.Create(
                    context.HttpContext, StatusCodes.Status400BadRequest, ProblemResponses.ValidationCode, "Validation failed", errors);
                return new ObjectResult(problem)
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    ContentTypes = { Contracts.Common.ProblemContentType.Value },
                };
            });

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
        app.UseRateLimiter();
        app.UseAuthentication();
        return app;
    }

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

    // The header binder reports the header name; the contract uses the camelCase parameter name (xRequestedWith).
    private static string ToCamelPath(string key) =>
        key == RequestedWithHeader.Name ? "xRequestedWith" : string.Join('.', key.Split('.').Select(segment =>
            segment.Length == 0 || segment == "$" ? segment : char.ToLowerInvariant(segment[0]) + segment[1..]));
}
