using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using TaskPilot.Api.Auth;

namespace TaskPilot.Api.Tests.Auth;

public class ProblemAuthorizationResultHandlerTests
{
    private static readonly AuthorizationPolicy Policy = new AuthorizationPolicyBuilder().RequireAssertion(_ => true).Build();

    private static async Task<(int Status, string? ContentType, JsonElement Body, bool NextCalled)> Run(PolicyAuthorizationResult result)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var nextCalled = false;

        await new ProblemAuthorizationResultHandler().HandleAsync(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            context,
            Policy,
            result);

        context.Response.Body.Position = 0;
        var body = await JsonDocument.ParseAsync(context.Response.Body);
        return (context.Response.StatusCode, context.Response.ContentType, body.RootElement.Clone(), nextCalled);
    }

    [Fact]
    public async Task AMemberOnAnAdministratorActionGets403ProblemJsonAuthAdminRequired()
    {
        var (status, contentType, body, nextCalled) = await Run(PolicyAuthorizationResult.Forbid());

        Assert.Equal(403, status);
        Assert.StartsWith("application/problem+json", contentType, StringComparison.Ordinal);
        Assert.Equal("Auth.AdminRequired", body.GetProperty("code").GetString());
        Assert.Equal(403, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
        Assert.False(nextCalled);
    }

    [Fact]
    public async Task AnUnauthenticatedCallerGets401Unauthenticated()
    {
        var (status, contentType, body, _) = await Run(PolicyAuthorizationResult.Challenge());

        Assert.Equal(401, status);
        Assert.StartsWith("application/problem+json", contentType, StringComparison.Ordinal);
        Assert.Equal("Auth.Unauthenticated", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ASucceededAuthorizationContinuesThePipeline()
    {
        var context = new DefaultHttpContext();
        var nextCalled = false;

        await new ProblemAuthorizationResultHandler().HandleAsync(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            context,
            Policy,
            PolicyAuthorizationResult.Success());

        Assert.True(nextCalled);
    }
}
