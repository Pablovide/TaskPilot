using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Providers;

public sealed class AiProviderCommandsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly UserId Admin = UserId.New();

    private readonly FakeAiProviderRepository _repository = new();
    private readonly FakeSecretProtector _protector = new();
    private readonly FakeOptimisticUnitOfWork _unitOfWork = new();

    private AiProviderCommands Commands() => new(_repository, _protector, _unitOfWork);

    private Task<Result<ConfigureAiProviderOutcome>> Configure(
        ProviderKind kind = ProviderKind.Ollama,
        string? model = "qwen2.5:3b",
        string? endpoint = "http://ollama:11434",
        string? apiKey = null,
        int maxTokens = 100_000,
        Role role = Role.Admin) =>
        Commands().ConfigureAsync(Admin, role, kind, model, endpoint, apiKey, maxTokens, Now);

    [Fact]
    public async Task FirstConfigurationCreatesAndSaves()
    {
        var result = await Configure();

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Created);
        Assert.Equal(1, _repository.Adds);
        Assert.Equal(0, _repository.Updates);
        Assert.Equal(1, _unitOfWork.Saves);
        Assert.Equal(ProviderKind.Ollama, result.Value.Provider.Kind);
        Assert.Equal("qwen2.5:3b", result.Value.Provider.Model);
        Assert.Equal("http://ollama:11434", result.Value.Provider.Endpoint);
        Assert.False(result.Value.Provider.HasApiKey);
        Assert.Equal(Admin, result.Value.Provider.UpdatedBy);
        Assert.Equal(Now, result.Value.Provider.UpdatedAt);
    }

    [Fact]
    public async Task ConfigurationRaisesTheChangedEventForTheDispatcher()
    {
        await Configure();

        Assert.IsType<AiProviderConfigChanged>(Assert.Single(_repository.Stored!.DomainEvents));
    }

    [Fact]
    public async Task SecondConfigurationUpdatesTheSameConfig()
    {
        await Configure();
        var first = _repository.Stored;

        var result = await Configure(model: "llama3.1:8b");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.Created);
        Assert.Same(first, _repository.Stored);
        Assert.Equal(1, _repository.Adds);
        Assert.Equal(1, _repository.Updates);
        Assert.Equal("llama3.1:8b", result.Value.Provider.Model);
    }

    [Fact]
    public async Task ApiKeyIsProtectedBeforeItReachesTheDomain()
    {
        var result = await Configure(ProviderKind.Commercial, "claude", null, "sk-secret-value");

        Assert.True(result.IsSuccess);
        Assert.Equal(["sk-secret-value"], _protector.Protected);
        Assert.Equal("enc(sk-secret-value)", _repository.Stored!.ApiKey!.Ciphertext);
        Assert.True(result.Value.Provider.HasApiKey);
        Assert.DoesNotContain("sk-secret-value", result.Value.Provider.ToString());
    }

    [Fact]
    public async Task OmittedApiKeyKeepsTheStoredOneOnUpdate()
    {
        await Configure(ProviderKind.Commercial, "claude", null, "sk-one");
        var stored = _repository.Stored!.ApiKey;

        var result = await Configure(ProviderKind.Commercial, "claude-2", null, null);

        Assert.True(result.IsSuccess);
        Assert.Same(stored, _repository.Stored!.ApiKey);
        Assert.Equal(["sk-one"], _protector.Protected);
        Assert.True(result.Value.Provider.HasApiKey);
    }

    [Fact]
    public async Task GivenApiKeyReplacesTheStoredOneOnUpdate()
    {
        await Configure(ProviderKind.Commercial, "claude", null, "sk-one");

        await Configure(ProviderKind.Commercial, "claude", null, "sk-two");

        Assert.Equal("enc(sk-two)", _repository.Stored!.ApiKey!.Ciphertext);
    }

    [Fact]
    public async Task WhitespaceApiKeyCountsAsOmitted()
    {
        var result = await Configure(ProviderKind.Commercial, "claude", null, "   ");

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
        Assert.Empty(_protector.Protected);
    }

    [Fact]
    public async Task SwitchingToOllamaKeepsTheStoredKeyUnused()
    {
        await Configure(ProviderKind.Commercial, "claude", null, "sk-one");

        var result = await Configure(ProviderKind.Ollama, "llama", "http://ollama:11434");

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Provider.HasApiKey);
    }

    [Fact]
    public async Task CommercialWithoutAnyKeyIsRefused()
    {
        var result = await Configure(ProviderKind.Commercial, "claude", null, null);

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
        Assert.Null(_repository.Stored);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task OllamaWithoutEndpointIsRefused()
    {
        var result = await Configure(endpoint: null);

        Assert.Equal(AgentErrors.EndpointRequired, result.Error);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("/relative/path")]
    [InlineData("ftp://host/x")]
    [InlineData("file:///etc/passwd")]
    public async Task NonHttpOrRelativeEndpointIsRefused(string endpoint)
    {
        var result = await Configure(endpoint: endpoint);

        Assert.Equal(AgentErrors.EndpointInvalid, result.Error);
    }

    [Fact]
    public async Task BlankEndpointCountsAsMissing()
    {
        var result = await Configure(endpoint: "  ");

        Assert.Equal(AgentErrors.EndpointRequired, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmptyModelIsRefused(string? model)
    {
        var result = await Configure(model: model);

        Assert.Equal(AgentErrors.ModelRequired, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task NonPositiveMaxTokensIsRefused(int maxTokens)
    {
        var result = await Configure(maxTokens: maxTokens);

        Assert.Equal(AgentErrors.MaxTokensInvalid, result.Error);
    }

    [Fact]
    public async Task NonAdminIsRefusedBeforeTheKeyIsProtected()
    {
        var result = await Configure(ProviderKind.Commercial, "claude", null, "sk-secret", role: Role.Member);

        Assert.Equal(AgentErrors.NotAdmin, result.Error);
        Assert.Empty(_protector.Protected);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task UndefinedKindIsRefusedWithoutReachingTheAggregate()
    {
        var result = await Configure((ProviderKind)42);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
    }

    [Fact]
    public async Task ProtectorFailureIsReportedAndNothingIsSaved()
    {
        _protector.Fail = DomainError.Failure("Secrets.ProtectFailed", "x");

        var result = await Configure(ProviderKind.Commercial, "claude", null, "sk-secret");

        Assert.Equal("Secrets.ProtectFailed", result.Error.Code);
        Assert.Null(_repository.Stored);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task FailedUpdateLeavesTheStoredConfigUntouched()
    {
        await Configure();

        var result = await Configure(model: " ");

        Assert.Equal(AgentErrors.ModelRequired, result.Error);
        Assert.Equal("qwen2.5:3b", _repository.Stored!.Model);
    }

    [Fact]
    public async Task LostRaceIsRetriedFromAFreshLoad()
    {
        _unitOfWork.SaveFailures.Enqueue(ConcurrencyErrors.PreconditionFailed);

        var result = await Configure();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, _unitOfWork.Saves);
        Assert.Equal(1, _unitOfWork.Discards);
    }

    [Fact]
    public async Task EndlessRaceEndsInAConflict()
    {
        for (var i = 0; i < 3; i++)
        {
            _unitOfWork.SaveFailures.Enqueue(ConcurrencyErrors.PreconditionFailed);
        }

        var result = await Configure();

        Assert.Equal(ConcurrencyErrors.Conflict, result.Error);
        Assert.Equal(3, _unitOfWork.Saves);
    }

    [Fact]
    public async Task OtherSaveFailureIsReturnedWithoutRetry()
    {
        var error = DomainError.Failure("Test.Boom", "boom");
        _unitOfWork.SaveFailures.Enqueue(error);

        var result = await Configure();

        Assert.Equal(error, result.Error);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Theory]
    [InlineData("http://ollama:11434", "http://ollama:11434")]
    [InlineData("http://ollama:11434/", "http://ollama:11434/")]
    [InlineData("  http://Ollama:11434  ", "http://Ollama:11434")]
    [InlineData("https://host.example/ollama/", "https://host.example/ollama/")]
    [InlineData("http://ollama:11434/a%23b%20c", "http://ollama:11434/a%23b%20c")]
    public async Task EndpointIsShownAsTyped(string endpoint, string expected)
    {
        var result = await Configure(endpoint: endpoint);

        Assert.Equal(expected, result.Value.Provider.Endpoint);
    }

    private Task<Result<ConfigureAiProviderOutcome>> ConfigureCli(
        string? apiKey = "cli-token",
        CredentialKind? credentialKind = CredentialKind.OAuthToken,
        string? endpoint = null,
        decimal? maxUsd = null) =>
        Commands().ConfigureAsync(
            Admin, Role.Admin, ProviderKind.ClaudeCodeCli, "sonnet", endpoint, apiKey, 1000, Now, credentialKind, maxUsd);

    [Fact]
    public async Task ConfigureClaudeCodeCliProtectsCredentialBeforeDomain()
    {
        var result = await ConfigureCli();

        Assert.True(result.IsSuccess);
        Assert.Equal(["cli-token"], _protector.Protected);
        Assert.Equal("enc(cli-token)", _repository.Stored!.ApiKey!.Ciphertext);
        Assert.Equal(CredentialKind.OAuthToken, _repository.Stored.CredentialKind);
    }

    [Fact]
    public async Task ConfigureClaudeCodeCliWithoutCredentialKindFails()
    {
        var result = await ConfigureCli(credentialKind: null);

        Assert.Equal(AgentErrors.CredentialKindRequired, result.Error);
        Assert.Null(_repository.Stored);
    }

    [Theory]
    [InlineData("http://anthropic.example")]
    [InlineData("not a url")]
    public async Task ConfigureClaudeCodeCliWithEndpointFailsEndpointNotAllowed(string endpoint)
    {
        var result = await ConfigureCli(endpoint: endpoint);

        Assert.Equal(AgentErrors.EndpointNotAllowed, result.Error);
        Assert.Null(_repository.Stored);
    }

    [Theory]
    [InlineData(CredentialKind.OAuthToken)]
    [InlineData(null)]
    public async Task ConfigureClaudeCodeCliOmittedCredentialKeepsStored(CredentialKind? sent)
    {
        await ConfigureCli();
        var stored = _repository.Stored!.ApiKey;

        var result = await ConfigureCli(apiKey: null, credentialKind: sent);

        // Without a credential kind the key is still kept, so the error names the field that is really missing.
        Assert.Equal(sent is null ? AgentErrors.CredentialKindRequired : null, result.IsFailure ? result.Error : null);
        Assert.Same(stored, _repository.Stored.ApiKey);
    }

    [Fact]
    public async Task ConfigureClaudeCodeCliOmittedCredentialOfAnotherKindFails()
    {
        await ConfigureCli();

        var result = await ConfigureCli(apiKey: null, credentialKind: CredentialKind.ApiKey);

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
        Assert.Equal(CredentialKind.OAuthToken, _repository.Stored!.CredentialKind);
    }

    [Theory]
    [InlineData(ProviderKind.Commercial, null)]
    [InlineData(ProviderKind.Ollama, "http://ollama:11434")]
    public async Task ConfigureSwitchToClaudeCodeCliDoesNotReuseAnotherProvidersKey(ProviderKind from, string? endpoint)
    {
        await Configure(from, "m", endpoint, "sk-other");

        var result = await ConfigureCli(apiKey: null);

        Assert.Equal(AgentErrors.ApiKeyRequired, result.Error);
        Assert.Equal(from, _repository.Stored!.Kind);
    }

    [Fact]
    public async Task ConfigureSwitchFromClaudeCodeCliToOllamaKeepsWorking()
    {
        await ConfigureCli();

        var result = await Configure();

        Assert.True(result.IsSuccess);
        Assert.Equal(ProviderKind.Ollama, result.Value.Provider.Kind);
        Assert.Null(result.Value.Provider.CredentialKind);
        Assert.True(result.Value.Provider.HasApiKey);
    }

    [Fact]
    public async Task ReadModelExposesCredentialKindAndMaxUsdNeverSecret()
    {
        await ConfigureCli(maxUsd: 0.25m);

        var result = await new AiProviderQueries(_repository).GetAsync();

        Assert.Equal(CredentialKind.OAuthToken, result.Value.CredentialKind);
        Assert.Equal(0.25m, result.Value.MaxUsdPerCall);
        Assert.True(result.Value.HasApiKey);
        Assert.DoesNotContain("cli-token", result.Value.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAnswersNotConfiguredWhenMissing()
    {
        var result = await new AiProviderQueries(_repository).GetAsync();

        Assert.Equal(AgentErrors.ProviderNotConfigured, result.Error);
    }

    [Fact]
    public async Task GetReturnsTheReadModelWithoutTheKey()
    {
        await Configure(ProviderKind.Commercial, "claude", null, "sk-secret");

        var result = await new AiProviderQueries(_repository).GetAsync();

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.HasApiKey);
        Assert.Equal("claude", result.Value.Model);
        Assert.Null(result.Value.Endpoint);
        Assert.DoesNotContain(
            typeof(AiProviderReadModel).GetProperties(), p => p.PropertyType == typeof(EncryptedSecret) || p.Name.Contains("Key", StringComparison.Ordinal) && p.Name != "HasApiKey");
    }
}
