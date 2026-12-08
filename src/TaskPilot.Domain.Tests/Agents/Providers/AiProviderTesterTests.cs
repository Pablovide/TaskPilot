using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Providers;

public sealed class AiProviderTesterTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeAiProviderRepository _repository = new();
    private readonly FakeLlmClient _client = new();
    private readonly ManualClock _clock = new();

    public AiProviderTesterTests()
    {
        _repository.Stored = AiProviderConfig.Configure(
            ProviderKind.Ollama, "qwen2.5:3b", new Uri("http://secret-host.internal:11434"), null, 1000, UserId.New(), Role.Admin, Now).Value;
    }

    private FakeLlmClientFactory Factory => new(_client);

    private AiProviderTester Tester(TimeSpan? timeout = null) =>
        new(_repository, Factory, _clock) { Timeout = timeout ?? TimeSpan.FromSeconds(60) };

    [Fact]
    public async Task NotConfiguredIsAFailure()
    {
        _repository.Stored = null;

        var result = await Tester().TestAsync();

        Assert.Equal(AgentErrors.ProviderNotConfigured, result.Error);
        Assert.Empty(_client.Requests);
    }

    [Fact]
    public async Task SuccessReportsOkModelKindAndMeasuredLatency()
    {
        _client.Handler = (_, _) =>
        {
            _clock.AdvanceMilliseconds(412);
            return Task.FromResult(FakeLlmClient.Success(true));
        };

        var result = await Tester().TestAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new AiProviderTestOutcome(true, ProviderKind.Ollama, "qwen2.5:3b", 412, null), result.Value);
    }

    [Fact]
    public async Task ProbeIsTheTinyDeterministicRequestOfTheContract()
    {
        await Tester().TestAsync();

        var request = Assert.Single(_client.Requests);
        Assert.Equal(AiProviderTester.ProbeSystemPrompt, request.SystemPrompt);
        var message = Assert.Single(request.Messages);
        Assert.Equal(LlmMessageRole.User, message.Role);
        Assert.Equal(AiProviderTester.ProbeUserMessage, message.Content);
        Assert.Equal(16, request.MaxOutputTokens);
        Assert.Equal(0f, request.Temperature);
        Assert.Same(LlmOutputSchemas.For<ConnectionProbeOutput>(), request.OutputSchema);
        Assert.Equal(typeof(ConnectionProbeOutput), request.OutputSchema.OutputType);
    }

    [Fact]
    public async Task ClientIsBuiltFromTheSavedConfig()
    {
        var factory = Factory;

        await new AiProviderTester(_repository, factory, _clock).TestAsync();

        Assert.Same(_repository.Stored, Assert.Single(factory.Created));
    }

    [Theory]
    [MemberData(nameof(ErrorMessages))]
    public async Task EveryFailureClassMapsToItsFixedMessage(DomainError error, string message)
    {
        _client.Handler = (_, _) =>
        {
            _clock.AdvanceMilliseconds(38);
            return Task.FromResult(LlmResult.Fail<ConnectionProbeOutput>(error));
        };

        var result = await Tester().TestAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.Ok);
        Assert.Equal(message, result.Value.Message);
        Assert.Equal(38, result.Value.LatencyMs);
        Assert.Equal("qwen2.5:3b", result.Value.Model);
        Assert.Equal(ProviderKind.Ollama, result.Value.Kind);
    }

    public static TheoryData<DomainError, string> ErrorMessages => new()
    {
        { LlmErrors.ProviderUnavailable, AiProviderTestMessages.Unreachable },
        { LlmErrors.ModelNotAvailable, AiProviderTestMessages.ModelNotAvailable },
        { LlmErrors.InvalidOutput, AiProviderTestMessages.InvalidOutput },
        { LlmErrors.RateLimited, AiProviderTestMessages.RateLimited },
        { LlmErrors.ProviderNotSupportedYet, AiProviderTestMessages.NotSupportedYet },
        { LlmErrors.ContextTooLarge, AiProviderTestMessages.Generic },
        { LlmErrors.InvalidRequest, AiProviderTestMessages.Generic },
        { DomainError.Failure("Llm.SomethingNew", "x"), AiProviderTestMessages.Generic },
    };

    [Fact]
    public async Task InvalidOutputNeverLeaksTheRawTextOrTheDetail()
    {
        _client.Handler = (_, _) => Task.FromResult(LlmResult.Fail<ConnectionProbeOutput>(
            LlmFailure.InvalidOutput("RAW-MODEL-TEXT secret-host.internal", "$.ok: expected boolean", TokenUsage.Zero, "m")));

        var result = await Tester().TestAsync();

        Assert.Equal(AiProviderTestMessages.InvalidOutput, result.Value.Message);
        Assert.DoesNotContain("RAW-MODEL-TEXT", result.Value.ToString());
        Assert.DoesNotContain("secret-host", result.Value.ToString());
    }

    [Fact]
    public async Task AnswerWithOkFalseIsAnInvalidOutput()
    {
        _client.Handler = (_, _) => Task.FromResult(FakeLlmClient.Success(false));

        var result = await Tester().TestAsync();

        Assert.False(result.Value.Ok);
        Assert.Equal(AiProviderTestMessages.InvalidOutput, result.Value.Message);
    }

    [Fact]
    public async Task OwnTimeoutIsReportedAsUnreachableNotAsACancellation()
    {
        _client.Handler = async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return FakeLlmClient.Success(true);
        };

        var result = await Tester(TimeSpan.FromMilliseconds(50)).TestAsync();

        Assert.False(result.Value.Ok);
        Assert.Equal(AiProviderTestMessages.Unreachable, result.Value.Message);
    }

    [Fact]
    public async Task CallerCancellationPropagates()
    {
        using var cts = new CancellationTokenSource();
        _client.Handler = async (_, token) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return FakeLlmClient.Success(true);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Tester().TestAsync(cts.Token));
    }

    [Fact]
    public async Task TheCapIsLinkedToTheCallersToken()
    {
        CancellationToken seen = default;
        _client.Handler = (_, token) =>
        {
            seen = token;
            return Task.FromResult(FakeLlmClient.Success(true));
        };

        await Tester().TestAsync();

        Assert.NotEqual(CancellationToken.None, seen);
        Assert.True(seen.CanBeCanceled);
    }

    [Fact]
    public async Task UnexpectedClientExceptionPropagatesInsteadOfBeingTurnedIntoText()
    {
        _client.Handler = (_, _) => throw new InvalidOperationException("http://secret-host.internal:11434 exploded");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Tester().TestAsync());
    }

    [Fact]
    public void DefaultCapIsSixtySeconds() =>
        Assert.Equal(TimeSpan.FromSeconds(60), new AiProviderTester(_repository, Factory, _clock).Timeout);

    private void StoreClaudeCodeCli() =>
        _repository.Stored = AiProviderConfig.Configure(
            ProviderKind.ClaudeCodeCli, "sonnet", null, EncryptedSecret.Create("c").Value, 10, UserId.New(), Role.Admin, Now,
            CredentialKind.OAuthToken).Value;

    private async Task<AiProviderTestOutcome> TestCliFailure(DomainError error)
    {
        StoreClaudeCodeCli();
        _client.Handler = (_, _) => Task.FromResult(LlmResult.Fail<ConnectionProbeOutput>(error));
        return (await Tester().TestAsync()).Value;
    }

    [Fact]
    public async Task TesterAuthenticationFailedReturnsAuthMessage() =>
        Assert.Equal(AiProviderTestMessages.AuthenticationFailed, (await TestCliFailure(LlmErrors.AuthenticationFailed)).Message);

    [Fact]
    public async Task TesterProviderNotInstalledReturnsNotInstalledMessage() =>
        Assert.Equal(AiProviderTestMessages.ProviderNotInstalled, (await TestCliFailure(LlmErrors.ProviderNotInstalled)).Message);

    [Fact]
    public async Task TesterBudgetExceededReturnsBudgetMessage() =>
        Assert.Equal(AiProviderTestMessages.BudgetExceeded, (await TestCliFailure(LlmErrors.BudgetExceeded)).Message);

    [Fact]
    public async Task TesterSuccessAppendsRuntimeDescription()
    {
        StoreClaudeCodeCli();

        var result = await new AiProviderTester(_repository, Factory, _clock, new FakeRuntimeInfo()).TestAsync();

        Assert.True(result.Value.Ok);
        Assert.Equal("Connection OK (Claude Code CLI 2.1.339).", result.Value.Message);
    }

    [Fact]
    public async Task TesterOllamaSuccessMessageUnchanged()
    {
        var result = await new AiProviderTester(_repository, Factory, _clock, new FakeRuntimeInfo()).TestAsync();

        Assert.True(result.Value.Ok);
        Assert.Null(result.Value.Message);
    }

    [Fact]
    public async Task CommercialIsReportedAsNotSupportedYetThroughTheFactoryClient()
    {
        _repository.Stored = AiProviderConfig.Configure(
            ProviderKind.Commercial, "claude", null, EncryptedSecret.Create("c").Value, 10, UserId.New(), Role.Admin, Now).Value;
        _client.Handler = (_, _) => Task.FromResult(LlmResult.Fail<ConnectionProbeOutput>(LlmErrors.ProviderNotSupportedYet));

        var result = await Tester().TestAsync();

        Assert.Equal(new AiProviderTestOutcome(false, ProviderKind.Commercial, "claude", 0, AiProviderTestMessages.NotSupportedYet), result.Value);
    }
}
