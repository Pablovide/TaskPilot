using System.Net;
using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Api.Tests.Http;

/// <summary>
/// GetAiProvider, ConfigureAiProvider and TestAiProvider through the real MVC pipeline (JWT, AdminOnly policy, model binding,
/// validation problems, the TestAiProvider limiter, problem+json) on a loopback Kestrel host. Persistence and the LLM are fakes.
/// </summary>
public sealed class AiProviderHttpTests : IAsyncLifetime
{
    private const string OllamaBody = """{"kind":"Ollama","model":"qwen2.5:3b","endpoint":"http://ollama:11434","maxTokensPerRun":100000}""";
    private const string SecretKey = "sk-ant-LEAK-CANARY-0123456789";

    private static readonly Guid AdminId = Guid.NewGuid();
    private static readonly string Admin = AiProviderHarness.Token(AdminId, "Admin");
    private static readonly string Member = AiProviderHarness.Token(Guid.NewGuid(), "Member");

    private AiProviderHarness _h = null!;

    public async Task InitializeAsync() => _h = await AiProviderHarness.StartAsync();

    public async Task DisposeAsync() => await _h.DisposeAsync();

    private async Task<(HttpResponseMessage Response, string Body)> Send(HttpMethod method, string path, string? token, string? json = null)
    {
        var response = await _h.Client.SendAsync(AiProviderHarness.Request(method, path, token, json));
        return (response, await response.Content.ReadAsStringAsync());
    }

    private static JsonElement Json(string body) => JsonElement.Parse(body);

    // ---- authorization ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "admin/ai-provider")]
    [InlineData("PUT", "admin/ai-provider")]
    [InlineData("POST", "admin/ai-provider/test")]
    public async Task AnonymousIs401(string method, string path)
    {
        var (response, body) = await Send(new HttpMethod(method), path, null, method == "PUT" ? OllamaBody : null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Auth.Unauthenticated", Json(body).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("GET", "admin/ai-provider")]
    [InlineData("PUT", "admin/ai-provider")]
    [InlineData("POST", "admin/ai-provider/test")]
    public async Task MemberIs403AndNothingRuns(string method, string path)
    {
        var (response, body) = await Send(new HttpMethod(method), path, Member, method == "PUT" ? OllamaBody : null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Auth.AdminRequired", Json(body).GetProperty("code").GetString());
        Assert.Null(_h.Repository.Stored);
        Assert.Equal(0, _h.Llm.Calls);
    }

    // ---- GetAiProvider ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task GetBeforeConfiguringIs404ProviderNotConfigured()
    {
        var (response, body) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Agents.ProviderNotConfigured", Json(body).GetProperty("code").GetString());
    }

    [Fact]
    public async Task GetAfterConfiguringReturnsTheContractShape()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);

        var (response, body) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = Json(body);
        Assert.Equal("Ollama", json.GetProperty("kind").GetString());
        Assert.Equal("qwen2.5:3b", json.GetProperty("model").GetString());
        Assert.Equal("http://ollama:11434", json.GetProperty("endpoint").GetString());
        Assert.False(json.GetProperty("hasApiKey").GetBoolean());
        Assert.Equal(100000, json.GetProperty("maxTokensPerRun").GetInt32());
        Assert.Equal(AdminId, json.GetProperty("updatedBy").GetGuid());
        Assert.True(json.TryGetProperty("updatedAt", out _));
        Assert.Equal(
            ["credentialKind", "endpoint", "hasApiKey", "kind", "maxTokensPerRun", "maxUsdPerCall", "model", "updatedAt", "updatedBy"],
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    // ---- ConfigureAiProvider ------------------------------------------------------------------------------------------

    [Fact]
    public async Task FirstConfigureIs201WithLocationThenSecondIs200()
    {
        var (first, firstBody) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);
        var (second, secondBody) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody.Replace("qwen2.5:3b", "llama3.1:8b", StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal("/api/v1/admin/ai-provider", first.Headers.Location?.OriginalString);
        Assert.Equal("qwen2.5:3b", Json(firstBody).GetProperty("model").GetString());
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Null(second.Headers.Location);
        Assert.Equal("llama3.1:8b", Json(secondBody).GetProperty("model").GetString());
        Assert.Equal(2, _h.Uow.Saves);
    }

    [Fact]
    public async Task ConfigureAiProviderRequestMapsCredentialKindAndMaxUsd()
    {
        var request = $$"""{"kind":"ClaudeCodeCli","model":"sonnet","apiKey":"{{SecretKey}}","credentialKind":"OAuthToken","maxUsdPerCall":0.5,"maxTokensPerRun":200000}""";

        var (put, putBody) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, request);
        var (_, getBody) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);

        Assert.Equal(HttpStatusCode.Created, put.StatusCode);
        Assert.Equal(CredentialKind.OAuthToken, _h.Repository.Stored!.CredentialKind);
        Assert.Equal(0.5m, _h.Repository.Stored.MaxUsdPerCall);
        var json = Json(getBody);
        Assert.Equal("ClaudeCodeCli", json.GetProperty("kind").GetString());
        Assert.Equal("OAuthToken", json.GetProperty("credentialKind").GetString());
        Assert.Equal(0.5m, json.GetProperty("maxUsdPerCall").GetDecimal());
        Assert.DoesNotContain(SecretKey, putBody + getBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApiKeyIsStoredEncryptedAndNeverReturned()
    {
        var request = $$"""{"kind":"Commercial","model":"claude-sonnet-5-5","apiKey":"{{SecretKey}}","maxTokensPerRun":200000}""";

        var (put, putBody) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, request);
        var (_, getBody) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);

        Assert.Equal(HttpStatusCode.Created, put.StatusCode);
        Assert.True(Json(putBody).GetProperty("hasApiKey").GetBoolean());
        Assert.True(Json(getBody).GetProperty("hasApiKey").GetBoolean());
        Assert.DoesNotContain(SecretKey, putBody, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, getBody, StringComparison.Ordinal);
        Assert.False(Json(getBody).TryGetProperty("apiKey", out _));
        var stored = _h.Repository.Stored!.ApiKey!.Ciphertext;
        Assert.StartsWith("v1:test-key:", stored, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretKey, stored, StringComparison.Ordinal);
        Assert.Equal(SecretKey, _h.Protector.Unprotect(_h.Repository.Stored.ApiKey).Value);
    }

    [Fact]
    public async Task OmittedKeyOnUpdateKeepsTheStoredCiphertext()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, $$"""{"kind":"Commercial","model":"a","apiKey":"{{SecretKey}}","maxTokensPerRun":10}""");
        var before = _h.Repository.Stored!.ApiKey!.Ciphertext;

        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, """{"kind":"Commercial","model":"b","maxTokensPerRun":20}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(Json(body).GetProperty("hasApiKey").GetBoolean());
        Assert.Equal(before, _h.Repository.Stored.ApiKey!.Ciphertext);
        Assert.Equal("b", _h.Repository.Stored.Model);
    }

    [Fact]
    public async Task CommercialWithoutKeyIs400WithTheApiKeyField()
    {
        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, """{"kind":"Commercial","model":"m","maxTokensPerRun":10}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = Json(body);
        Assert.Equal("Agents.ApiKeyRequired", json.GetProperty("code").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty("apiKey", out _));
        Assert.Null(_h.Repository.Stored);
    }

    [Theory]
    [InlineData("""{"kind":"Ollama","model":"m","maxTokensPerRun":10}""", "Agents.EndpointRequired", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"ftp://h/x","maxTokensPerRun":10}""", "Agents.EndpointInvalid", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"not a url","maxTokensPerRun":10}""", "Agents.EndpointInvalid", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"  ","endpoint":"http://h","maxTokensPerRun":10}""", "Agents.ModelRequired", "model")]
    public async Task DomainRulesAnswer400WithTheirCodeAndField(string request, string code, string field)
    {
        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = Json(body);
        Assert.Equal(code, json.GetProperty("code").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Theory]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"http://h","maxTokensPerRun":0}""", "maxTokensPerRun")]
    [InlineData("""{"kind":"Ollama","model":"","endpoint":"http://h","maxTokensPerRun":10}""", "model")]
    [InlineData("""{"kind":42,"model":"m","endpoint":"http://h","maxTokensPerRun":10}""", "kind")]
    [InlineData("""{"kind":"Nope","model":"m","endpoint":"http://h","maxTokensPerRun":10}""", "kind")]
    [InlineData("""{"kind":"Commercial","model":"m","apiKey":"","maxTokensPerRun":10}""", "apiKey")]
    public async Task ModelBindingValidationIs400WithTheField(string request, string field)
    {
        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(field, body, StringComparison.OrdinalIgnoreCase);
        Assert.Null(_h.Repository.Stored);
    }

    [Theory]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"http://svc:URLPASSWORD@h:1","maxTokensPerRun":10}""", "Agents.EndpointInvalid", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"http://h/p?key=QUERYTOKEN","maxTokensPerRun":10}""", "Agents.EndpointInvalid", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"http://h/p#FRAGMENT","maxTokensPerRun":10}""", "Agents.EndpointInvalid", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"m","endpoint":"http://h/a\nb","maxTokensPerRun":10}""", "Agents.EndpointInvalid", "endpoint")]
    [InlineData("""{"kind":"Ollama","model":"x\nfail: forged log line","endpoint":"http://h","maxTokensPerRun":10}""", "Agents.ModelInvalid", "model")]
    public async Task SecretsInTheEndpointAndControlCharactersAre400(string request, string code, string field)
    {
        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = Json(body);
        Assert.Equal(code, json.GetProperty("code").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty(field, out _));
        Assert.Null(_h.Repository.Stored);
    }

    [Fact]
    public async Task AnEscapedEndpointPathRoundTripsAsTyped()
    {
        const string Endpoint = "http://ollama:11434/a%23b%20c";

        var (_, putBody) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody.Replace("http://ollama:11434", Endpoint, StringComparison.Ordinal));
        var (_, getBody) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);

        Assert.Equal(Endpoint, Json(putBody).GetProperty("endpoint").GetString());
        Assert.Equal(Endpoint, Json(getBody).GetProperty("endpoint").GetString());
    }

    private static string CommercialBody(string apiKey) =>
        JsonSerializer.Serialize(new { kind = "Commercial", model = "m", apiKey, maxTokensPerRun = 10 });

    [Fact]
    public async Task AnApiKeyOf2000PrintableAsciiCharactersIs201Then200()
    {
        // Every allowed character, repeated up to the limit.
        var key = string.Concat(Enumerable.Range(0, 2000).Select(i => (char)(0x21 + (i % 94))));

        var (first, _) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, CommercialBody(key));
        var (second, _) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, CommercialBody(key));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(key, _h.Protector.Unprotect(_h.Repository.Stored!.ApiKey!).Value);
        Assert.InRange(_h.Repository.Stored.ApiKey!.Ciphertext.Length, 1, 4000);
    }

    [Theory]
    [InlineData("\u20ac", 2000)]
    [InlineData("\u20ac", 1100)]
    [InlineData("\u00e9", 1)]
    [InlineData("a b", 1)]
    [InlineData(" sk-leading-space", 1)]
    [InlineData("sk-trailing-newline\n", 1)]
    [InlineData("sk\u007f", 1)]
    [InlineData("a", 2001)]
    public async Task AnApiKeyOutsidePrintableAsciiOrTooLongIs400OnTheApiKeyField(string unit, int count)
    {
        var key = string.Concat(Enumerable.Repeat(unit, count));

        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, CommercialBody(key));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = Json(body).GetProperty("errors");
        Assert.True(errors.TryGetProperty("apiKey", out var messages), body);
        Assert.DoesNotContain("sk-", messages.GetRawText(), StringComparison.Ordinal);
        Assert.Null(_h.Repository.Stored);
    }

    [Fact]
    public async Task MissingBodyOrRequiredPropertyIs400()
    {
        var (noBody, _) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, string.Empty);
        var (missing, _) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, """{"kind":"Ollama","endpoint":"http://h","maxTokensPerRun":10}""");

        Assert.Equal(HttpStatusCode.BadRequest, noBody.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
    }

    // ---- ClaudeCodeCli ------------------------------------------------------------------------------------------------

    private const string CliBody =
        $$"""{"kind":"ClaudeCodeCli","model":"sonnet","apiKey":"{{SecretKey}}","credentialKind":"OAuthToken","maxTokensPerRun":1000}""";

    [Fact]
    public async Task ConfigureClaudeCodeCliReturns200AndGetHidesCredential()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);

        var (put, putBody) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, CliBody);
        var (get, getBody) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.True(Json(getBody).GetProperty("hasApiKey").GetBoolean());
        Assert.Equal("OAuthToken", Json(getBody).GetProperty("credentialKind").GetString());
        Assert.DoesNotContain(SecretKey, putBody + getBody, StringComparison.Ordinal);
    }

    private async Task AssertCliBodyIsRefused(string request, string code, string field)
    {
        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Admin, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = Json(body);
        Assert.Equal(code, json.GetProperty("code").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty(field, out _));
        Assert.DoesNotContain(SecretKey, body, StringComparison.Ordinal);
        Assert.Null(_h.Repository.Stored);
    }

    [Fact]
    public Task ConfigureClaudeCodeCliWithEndpointReturns400() => AssertCliBodyIsRefused(
        CliBody.Replace("\"model\"", "\"endpoint\":\"http://h\",\"model\"", StringComparison.Ordinal),
        "Agents.EndpointNotAllowed",
        "endpoint");

    [Fact]
    public Task ConfigureClaudeCodeCliWithoutCredentialKindReturns400() => AssertCliBodyIsRefused(
        CliBody.Replace("\"credentialKind\":\"OAuthToken\",", string.Empty, StringComparison.Ordinal),
        "Agents.CredentialKindRequired",
        "credentialKind");

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public Task ConfigureWithNonPositiveMaxUsdReturns400(string maxUsd) => AssertCliBodyIsRefused(
        CliBody.Replace("\"model\"", $"\"maxUsdPerCall\":{maxUsd},\"model\"", StringComparison.Ordinal),
        "Agents.MaxUsdInvalid",
        "maxUsdPerCall");

    [Fact]
    public async Task MemberGets403OnClaudeCodeCliConfigure()
    {
        var (response, body) = await Send(HttpMethod.Put, "admin/ai-provider", Member, CliBody);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Auth.AdminRequired", Json(body).GetProperty("code").GetString());
        Assert.DoesNotContain(SecretKey, body, StringComparison.Ordinal);
        Assert.Null(_h.Repository.Stored);
    }

    // ---- TestAiProvider -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task TestBeforeConfiguringIs404ProviderNotConfigured()
    {
        var (response, body) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Agents.ProviderNotConfigured", Json(body).GetProperty("code").GetString());
        Assert.Equal(0, _h.Llm.Calls);
    }

    [Fact]
    public async Task TestSuccessIs200OkWithoutAMessage()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);

        var (response, body) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = Json(body);
        Assert.True(json.GetProperty("ok").GetBoolean());
        Assert.Equal("Ollama", json.GetProperty("kind").GetString());
        Assert.Equal("qwen2.5:3b", json.GetProperty("model").GetString());
        Assert.True(json.GetProperty("latencyMs").GetInt32() >= 0);
        Assert.False(json.TryGetProperty("message", out _));
        Assert.Equal(1, _h.Llm.Calls);
    }

    [Fact]
    public async Task TestProviderFailureIs200OkFalseWithTheFixedMessageAndNoLeak()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);
        _h.Llm.Answer = () => LlmResult.Fail<ConnectionProbeOutput>(LlmErrors.ProviderUnavailable);

        var (response, body) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = Json(body);
        Assert.False(json.GetProperty("ok").GetBoolean());
        Assert.Equal(AiProviderTestMessages.Unreachable, json.GetProperty("message").GetString());
        Assert.DoesNotContain("ollama:11434", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestOnACommercialConfigAnswersNotSupportedYet()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, $$"""{"kind":"Commercial","model":"claude-sonnet-5-5","apiKey":"{{SecretKey}}","maxTokensPerRun":10}""");
        _h.Llm.Answer = () => LlmResult.Fail<ConnectionProbeOutput>(LlmErrors.ProviderNotSupportedYet);

        var (response, body) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AiProviderTestMessages.NotSupportedYet, Json(body).GetProperty("message").GetString());
        Assert.DoesNotContain(SecretKey, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnexpectedClientExceptionIs500WithoutLeakingItsText()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);
        _h.Llm.Answer = () => throw new InvalidOperationException("http://internal-host:11434 exploded");

        var (response, body) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("internal-host", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestIsRateLimitedToFivePerMinutePerAdministrator()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);

        for (var i = 0; i < 5; i++)
        {
            var (ok, _) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        var (limited, body) = await Send(HttpMethod.Post, "admin/ai-provider/test", Admin);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Http.TooManyRequests", Json(body).GetProperty("code").GetString());
        Assert.True(limited.Headers.Contains("Retry-After"));
        Assert.Equal(5, _h.Llm.Calls);

        // Another administrator has their own budget, and Get / Configure are not counted.
        var other = AiProviderHarness.Token(Guid.NewGuid(), "Admin");
        var (otherAdmin, _) = await Send(HttpMethod.Post, "admin/ai-provider/test", other);
        var (get, _) = await Send(HttpMethod.Get, "admin/ai-provider", Admin);
        Assert.Equal(HttpStatusCode.OK, otherAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
    }

    [Fact]
    public async Task MemberNeverRunsTheProbe()
    {
        await Send(HttpMethod.Put, "admin/ai-provider", Admin, OllamaBody);

        for (var i = 0; i < 8; i++)
        {
            var (response, _) = await Send(HttpMethod.Post, "admin/ai-provider/test", Member);
            Assert.True(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests);
        }

        Assert.Equal(0, _h.Llm.Calls);
    }
}
