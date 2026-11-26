using System.Net;

namespace TaskPilot.Api.Tests.Http;

public sealed class AiProviderLimiterConfigTests
{
    [Fact]
    public async Task PermitLimitIsConfigurable()
    {
        await using var h = await AiProviderHarness.StartAsync(new Dictionary<string, string?> { ["RateLimiting:AiProviderTest:PermitLimit"] = "2" });
        var admin = AiProviderHarness.Token(Guid.NewGuid(), "Admin");
        await h.Client.SendAsync(
            AiProviderHarness.Request(HttpMethod.Put, "admin/ai-provider", admin, """{"kind":"Ollama","model":"m","endpoint":"http://h","maxTokensPerRun":10}"""));

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            var response = await h.Client.SendAsync(
                AiProviderHarness.Request(HttpMethod.Post, "admin/ai-provider/test", admin));
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }
}
