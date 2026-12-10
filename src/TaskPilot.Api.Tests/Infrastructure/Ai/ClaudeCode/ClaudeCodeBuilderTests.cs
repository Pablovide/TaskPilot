using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai.ClaudeCode;

namespace TaskPilot.Api.Tests.Infrastructure.Ai.ClaudeCode;

public class ClaudeCodeBuilderTests
{
    private static IReadOnlyList<string> Arguments(CredentialKind kind = CredentialKind.OAuthToken, decimal? maxUsd = null) =>
        ClaudeCodeArgumentsBuilder.Build("sonnet", "line one\n\"two\" --bare", "{\"type\": \"object\"}", 3, maxUsd, kind);

    private static string After(IReadOnlyList<string> arguments, string flag) => arguments[arguments.ToList().IndexOf(flag) + 1];

    private static IReadOnlyDictionary<string, string> Environment(
        CredentialKind kind = CredentialKind.OAuthToken, Dictionary<string, string>? host = null) =>
        ClaudeCodeEnvironmentBuilder.Build(
            "/w/home", "/w/config", ClaudeCodeTestSupport.Credential, kind,
            name => (host ?? new() { ["PATH"] = "/usr/bin" }).GetValueOrDefault(name));

    [Fact]
    public void ArgumentsContainEveryRequiredFlag() => Assert.Equal(
        [
            "-p", "--output-format", "json", "--json-schema", "{\"type\": \"object\"}", "--model", "sonnet", "--system-prompt",
            "line one\n\"two\" --bare", "--tools", "", "--disallowedTools", "mcp__*", "--strict-mcp-config", "--permission-mode",
            "dontAsk", "--no-session-persistence", "--max-turns", "3", "--setting-sources", "",
            "--settings", "{\"permissions\":{\"deny\":[\"Read(//**)\",\"Read(~/**)\"]}}",
        ],
        Arguments());

    [Fact]
    public void ArgumentsUseBareOnlyForApiKey()
    {
        Assert.Equal("--bare", Arguments(CredentialKind.ApiKey)[^1]);
        Assert.DoesNotContain("--bare", Arguments(CredentialKind.OAuthToken));
    }

    [Fact]
    public void ArgumentsAddMaxBudgetOnlyWhenSet()
    {
        Assert.DoesNotContain("--max-budget-usd", Arguments());
        Assert.Equal("0.25", After(Arguments(maxUsd: 0.250000m), "--max-budget-usd"));
    }

    [Fact]
    public async Task ArgumentsNeverContainTheCredential()
    {
        using var harness = new ClientHarness(new FakeProcessRunner(ClaudeCodeTestSupport.Run()));

        await harness.CallAsync();

        Assert.DoesNotContain(harness.Runner.Last!.Arguments, a => a.Contains(ClaudeCodeTestSupport.Credential, StringComparison.Ordinal));
        Assert.DoesNotContain(ClaudeCodeTestSupport.Credential, harness.Runner.Last.StandardInput, StringComparison.Ordinal);
    }

    [Fact]
    public void ArgumentsPassSchemaAndSystemPromptAsSingleArguments()
    {
        Assert.Equal("{\"type\": \"object\"}", After(Arguments(), "--json-schema"));
        Assert.Equal("line one\n\"two\" --bare", After(Arguments(), "--system-prompt"));
    }

    [Fact]
    public void ArgumentsUseEmptySettingSources() => Assert.Equal(string.Empty, After(Arguments(), "--setting-sources"));

    [Fact]
    public void EnvironmentStartsEmptyAndSetsOnlyAllowedVariables()
    {
        var environment = Environment(host: new() { ["PATH"] = "/usr/bin", ["HOME"] = "/root", ["SECRETS__KEY"] = "x" });

        Assert.Equal(
            ["CLAUDE_CODE_DISABLE_ATTACHMENTS", "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC", "CLAUDE_CODE_OAUTH_TOKEN", "CLAUDE_CONFIG_DIR", "DISABLE_AUTOUPDATER", "HOME", "PATH"],
            environment.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("/w/home", environment["HOME"]);
        Assert.Equal("/w/config", environment["CLAUDE_CONFIG_DIR"]);
        Assert.Equal("/usr/bin", environment["PATH"]);
    }

    [Fact]
    public void EnvironmentSetsOAuthVariableForOAuthToken() =>
        Assert.Equal(ClaudeCodeTestSupport.Credential, Environment()["CLAUDE_CODE_OAUTH_TOKEN"]);

    [Fact]
    public void EnvironmentSetsApiKeyVariableForApiKey() =>
        Assert.Equal(ClaudeCodeTestSupport.Credential, Environment(CredentialKind.ApiKey)["ANTHROPIC_API_KEY"]);

    [Fact]
    public void EnvironmentNeverSetsBothCredentialVariables()
    {
        var host = new Dictionary<string, string> { ["ANTHROPIC_API_KEY"] = "host", ["CLAUDE_CODE_OAUTH_TOKEN"] = "host" };

        Assert.False(Environment(CredentialKind.OAuthToken, host).ContainsKey("ANTHROPIC_API_KEY"));
        Assert.False(Environment(CredentialKind.ApiKey, host).ContainsKey("CLAUDE_CODE_OAUTH_TOKEN"));
    }

    [Fact]
    public void EnvironmentCopiesProxyVariablesOnlyWhenPresent()
    {
        var environment = Environment(host: new() { ["HTTPS_PROXY"] = "http://proxy:3128", ["no_proxy"] = "localhost", ["HTTP_PROXY"] = "" });

        Assert.Equal("http://proxy:3128", environment["HTTPS_PROXY"]);
        Assert.Equal("localhost", environment["no_proxy"]);
        Assert.False(environment.ContainsKey("HTTP_PROXY"));
        Assert.False(environment.ContainsKey("NO_PROXY"));
    }

    [Fact]
    public void EnvironmentDisablesFileAttachments() => Assert.Equal("1", Environment()["CLAUDE_CODE_DISABLE_ATTACHMENTS"]);

    [Fact]
    public void ArgumentsDenyEveryFileRead() => Assert.Equal(
        "{\"permissions\":{\"deny\":[\"Read(//**)\",\"Read(~/**)\"]}}", After(Arguments(), "--settings"));

    [Fact]
    public void EnvironmentDisablesAutoUpdateAndNonEssentialTraffic()
    {
        Assert.Equal("1", Environment()["DISABLE_AUTOUPDATER"]);
        Assert.Equal("1", Environment()["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"]);
    }

    [Fact]
    public void StdinFormatMatchesGolden() => Assert.Equal(
        "<<<USER>>>\nfirst\nsecond line\n\n<<<ASSISTANT>>>\n{\"ok\":false}\n\n<<<USER>>>\nagain\n\nAnswer with the JSON object only.\n",
        ClaudeCodeStdinFormatter.Format(
        [
            new LlmMessage(LlmMessageRole.User, "first\nsecond line"),
            new LlmMessage(LlmMessageRole.Assistant, "{\"ok\":false}"),
            new LlmMessage(LlmMessageRole.User, "again"),
        ]));

    [Fact]
    public async Task StdinOver9MbFailsContextTooLargeWithoutStartingProcess()
    {
        using var harness = new ClientHarness(new FakeProcessRunner(ClaudeCodeTestSupport.Run()));

        var result = await harness.Client.CompleteAsync<ConnectionProbeOutput>(
            AiTestSupport.ProbeRequest(new string('a', 9 * 1024 * 1024)), CancellationToken.None);

        Assert.Equal(LlmErrors.ContextTooLarge, result.Error);
        Assert.Equal(0, harness.Runner.Calls);
    }
}
