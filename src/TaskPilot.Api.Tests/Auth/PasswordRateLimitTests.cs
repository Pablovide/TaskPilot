using System.Reflection;
using Microsoft.AspNetCore.RateLimiting;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Controllers.Identity;

namespace TaskPilot.Api.Tests.Auth;

public sealed class PasswordRateLimitTests
{
    // Review 1 #3: the current-password check must not be an unthrottled guessing oracle.
    [Fact]
    public void ChangeMyPasswordIsRateLimitedPerUser()
    {
        var action = typeof(MeController).GetMethod(nameof(MeController.ChangeMyPassword))!;

        var attribute = action.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(AuthPolicies.PasswordRateLimit, attribute.PolicyName);
        Assert.True(AuthServiceCollectionExtensions.DefaultPasswordPermitLimit <= 10);
    }
}
