using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using TaskPilot.Api.Http;

namespace TaskPilot.Api.Auth;

/// <summary>Turns authorization outcomes into the contract problems: 401 Auth.* and 403 Auth.AdminRequired.</summary>
public sealed class ProblemAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    public const string ExpiredItem = "auth.expired";

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            var expired = context.Items.ContainsKey(ExpiredItem);
            var problem = ProblemResponses.Create(
                context,
                StatusCodes.Status401Unauthorized,
                expired ? "Auth.AccessTokenExpired" : "Auth.Unauthenticated",
                expired ? "The access token has expired" : "Authentication is required");
            context.Response.Headers.WWWAuthenticate = "Bearer";
            return ProblemResponses.WriteAsync(context, problem);
        }

        if (authorizeResult.Forbidden)
        {
            // DECISION: the only role-gated policy today is AdminOnly, so every forbidden outcome is Auth.AdminRequired.
            return ProblemResponses.WriteAsync(
                context,
                ProblemResponses.Create(context, StatusCodes.Status403Forbidden, "Auth.AdminRequired", "Administrator role required"));
        }

        return _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
