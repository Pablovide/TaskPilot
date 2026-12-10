using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Providers;

/// <summary>C2, A4 (ADR 0145): the rules of the Claude Code CLI provider kind.</summary>
public sealed class AiProviderClaudeCodeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly UserId Admin = UserId.New();
    private static readonly Uri OllamaUrl = new("http://localhost:11434");

    private static EncryptedSecret Key() => EncryptedSecret.Create("cipher").Value;

    private static Result<AiProviderConfig> Cli(
        CredentialKind? credentialKind = CredentialKind.OAuthToken,
        EncryptedSecret? key = null,
        Uri? endpoint = null,
        string model = "sonnet",
        decimal? maxUsd = null) =>
        AiProviderConfig.Configure(
            ProviderKind.ClaudeCodeCli, model, endpoint, key ?? Key(), 1000, Admin, Role.Admin, Now, credentialKind, maxUsd);

    [Fact]
    public void ProviderKindValuesAreStable()
    {
        Assert.Equal(0, (int)ProviderKind.Commercial);
        Assert.Equal(1, (int)ProviderKind.Ollama);
        Assert.Equal(2, (int)ProviderKind.ClaudeCodeCli);
        Assert.Equal(0, (int)CredentialKind.ApiKey);
        Assert.Equal(1, (int)CredentialKind.OAuthToken);
    }

    [Fact]
    public void ConfigureClaudeCodeCliWithOAuthTokenSucceeds()
    {
        var result = Cli(CredentialKind.OAuthToken, maxUsd: 0.25m);

        Assert.True(result.IsSuccess);
        Assert.Equal(CredentialKind.OAuthToken, result.Value.CredentialKind);
        Assert.Equal(0.25m, result.Value.MaxUsdPerCall);
        Assert.Null(result.Value.Endpoint);
    }

    [Fact]
    public void ConfigureClaudeCodeCliWithApiKeySucceeds()
    {
        var result = Cli(CredentialKind.ApiKey);

        Assert.True(result.IsSuccess);
        Assert.Equal(CredentialKind.ApiKey, result.Value.CredentialKind);
        Assert.Null(result.Value.MaxUsdPerCall);
    }

    [Fact]
    public void ConfigureClaudeCodeCliWithoutCredentialFailsApiKeyRequired()
    {
        var result = AiProviderConfig.Configure(
            ProviderKind.ClaudeCodeCli, "sonnet", null, null, 1000, Admin, Role.Admin, Now, CredentialKind.ApiKey);

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData((CredentialKind)9)]
    public void ConfigureClaudeCodeCliWithoutCredentialKindFailsCredentialKindRequired(CredentialKind? kind)
    {
        Assert.Equal(AgentErrors.CredentialKindRequired, Cli(kind).Error);
    }

    [Theory]
    [InlineData("https://api.example.com")]
    [InlineData("ftp://host/x")]
    public void ConfigureClaudeCodeCliWithEndpointFailsEndpointNotAllowed(string endpoint)
    {
        Assert.Equal(AgentErrors.EndpointNotAllowed, Cli(endpoint: new Uri(endpoint)).Error);
    }

    [Fact]
    public void ConfigureWithModelOver200CharactersFailsModelInvalid()
    {
        Assert.True(Cli(model: new string('m', 200)).IsSuccess);
        Assert.Equal(AgentErrors.ModelInvalid, Cli(model: new string('m', 201)).Error);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.0000001")]
    [InlineData("1000000000000")]
    public void ConfigureWithNonPositiveMaxUsdFailsMaxUsdInvalid(string amount)
    {
        var result = Cli(maxUsd: decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(AgentErrors.MaxUsdInvalid, result.Error);
    }

    [Fact]
    public void ConfigureOllamaIgnoresCredentialKind()
    {
        var result = AiProviderConfig.Configure(
            ProviderKind.Ollama, "llama", OllamaUrl, null, 10, Admin, Role.Admin, Now, CredentialKind.OAuthToken, 2m);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.CredentialKind);
        Assert.Equal(2m, result.Value.MaxUsdPerCall);
    }

    [Fact]
    public void UpdateToClaudeCodeCliRaisesAiProviderConfigChanged()
    {
        var config = AiProviderConfig.Configure(ProviderKind.Ollama, "llama", OllamaUrl, null, 10, Admin, Role.Admin, Now).Value;
        config.ClearDomainEvents();

        var result = config.Update(
            ProviderKind.ClaudeCodeCli, "haiku", null, Key(), 10, Admin, Role.Admin, Now, CredentialKind.ApiKey, 1m);

        Assert.True(result.IsSuccess);
        Assert.Equal(CredentialKind.ApiKey, config.CredentialKind);
        Assert.Equal(1m, config.MaxUsdPerCall);
        Assert.IsType<AiProviderConfigChanged>(Assert.Single(config.DomainEvents));
    }
}
