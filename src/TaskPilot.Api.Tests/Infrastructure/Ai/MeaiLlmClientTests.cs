using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai;

namespace TaskPilot.Api.Tests.Infrastructure.Ai;

public class MeaiLlmClientTests
{
    private static MeaiLlmClient Client(FakeChatClient chat, TimeSpan? timeout = null, CapturingLogger<MeaiLlmClient>? logger = null) =>
        new(chat, ProviderKind.Ollama, "configured-model", timeout ?? TimeSpan.FromSeconds(30), logger ?? new CapturingLogger<MeaiLlmClient>());

    private static FakeChatClient Replying(ChatResponse response) => new((_, _, _) => Task.FromResult(response));

    private static FakeChatClient Throwing(Exception exception) => new((_, _, _) => throw exception);

    [Fact]
    public async Task SuccessParsesTheValueAndKeepsRawTextUsageAndModel()
    {
        var chat = Replying(AiTestSupport.Reply("{\"ok\":true}", model: "server-model", input: 12, output: 3));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Completion.Value.Ok);
        Assert.Equal("{\"ok\":true}", result.Completion.RawText);
        Assert.Equal(12, result.Completion.Usage.Input);
        Assert.Equal(3, result.Completion.Usage.Output);
        Assert.Equal("server-model", result.Completion.Model);
        Assert.False(result.Completion.UsageEstimated);
        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task RequestIsMappedToMessagesAndOptions()
    {
        var chat = Replying(AiTestSupport.Reply("{\"ok\":true}"));
        var request = new LlmRequest(
            "system text",
            [new LlmMessage(LlmMessageRole.User, "hello"), new LlmMessage(LlmMessageRole.Assistant, "hi"), new LlmMessage(LlmMessageRole.User, "again")],
            LlmOutputSchemas.For<ConnectionProbeOutput>(),
            77,
            0.25f);

        await Client(chat).CompleteAsync<ConnectionProbeOutput>(request, CancellationToken.None);

        Assert.Equal([ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User], chat.LastMessages.Select(m => m.Role).ToArray());
        Assert.Equal("system text", chat.LastMessages[0].Text);
        Assert.Equal("hi", chat.LastMessages[2].Text);
        Assert.Equal(77, chat.LastOptions!.MaxOutputTokens);
        Assert.Equal(0.25f, chat.LastOptions.Temperature);
        var format = Assert.IsType<ChatResponseFormatJson>(chat.LastOptions.ResponseFormat);
        Assert.Equal(nameof(ConnectionProbeOutput), format.SchemaName);
        using var sent = JsonDocument.Parse(format.Schema!.Value.GetRawText());
        using var expected = JsonDocument.Parse(request.OutputSchema.JsonSchema);
        Assert.Equal(expected.RootElement.GetRawText(), sent.RootElement.GetRawText());
    }

    [Fact]
    public async Task MissingUsageIsEstimatedAsCharactersOverFourAndFlagged()
    {
        var chat = Replying(AiTestSupport.Reply("{\"ok\":true}", model: null, input: null, output: null));
        var request = AiTestSupport.ProbeRequest(prompt: new string('p', 40));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(request, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Completion.UsageEstimated);
        Assert.Equal(("You answer with JSON only.".Length + 40) / 4, result.Completion.Usage.Input);
        Assert.Equal("{\"ok\":true}".Length / 4, result.Completion.Usage.Output);
        Assert.Equal("configured-model", result.Completion.Model);
    }

    [Fact]
    public async Task OnlyOneUsageSideMissingIsStillEstimated()
    {
        var chat = Replying(AiTestSupport.Reply("{\"ok\":true}", input: 9, output: null));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.True(result.Completion.UsageEstimated);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"ok\":true,}")]
    [InlineData("```json\n{\"ok\":true}\n```")]
    [InlineData("")]
    public async Task MalformedJsonIsInvalidOutputWithRawTextUsageAndModel(string text)
    {
        var chat = Replying(AiTestSupport.Reply(text, model: "server-model", input: 7, output: 2));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.Equal(text, result.Failure.RawText);
        Assert.NotNull(result.Failure.Detail);
        Assert.Equal(7, result.Failure.Usage!.Input);
        Assert.Equal("server-model", result.Failure.Model);
    }

    [Theory]
    [InlineData("{\"ok\":true,\"extra\":1}")]
    [InlineData("{}")]
    [InlineData("{\"ok\":\"yes\"}")]
    public async Task SchemaViolationIsInvalidOutput(string text)
    {
        var chat = Replying(AiTestSupport.Reply(text));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.StartsWith("$", result.Failure.Detail);
        Assert.DoesNotContain("yes", result.Failure.Detail);
    }

    [Fact]
    public async Task BadEnumIsInvalidOutput()
    {
        var chat = Replying(AiTestSupport.Reply("{\"outcome\":\"maybe\",\"testSummary\":\"x\"}"));
        var request = new LlmRequest("s", [new LlmMessage(LlmMessageRole.User, "u")], LlmOutputSchemas.For<TesterOutput>(), 50, 0f);

        var result = await Client(chat).CompleteAsync<TesterOutput>(request, CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.Contains("$.outcome", result.Failure.Detail);
    }

    [Fact]
    public async Task MissingRequiredPropertyOfAnotherContractIsInvalidOutput()
    {
        var chat = Replying(AiTestSupport.Reply("{\"questions\":[],\"proposedScore\":5,\"isReady\":true}"));
        var request = new LlmRequest("s", [new LlmMessage(LlmMessageRole.User, "u")], LlmOutputSchemas.For<AnalystOutput>(), 50, 0f);

        var result = await Client(chat).CompleteAsync<AnalystOutput>(request, CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
    }

    [Fact]
    public async Task WrongOutputTypeIsInvalidRequestAndNoProviderCall()
    {
        var chat = Replying(AiTestSupport.Reply("{\"ok\":true}"));

        var result = await Client(chat).CompleteAsync<PlannerOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
        Assert.Equal(0, chat.Calls);
    }

    [Fact]
    public async Task NonPositiveMaxTokensIsInvalidRequest()
    {
        var chat = Replying(AiTestSupport.Reply("{\"ok\":true}"));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(maxTokens: 0), CancellationToken.None);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
        Assert.Equal(0, chat.Calls);
    }

    [Fact]
    public async Task CallerCancellationPropagatesAndIsNotAFailure()
    {
        using var cts = new CancellationTokenSource();
        var chat = new FakeChatClient(async (_, _, token) =>
        {
            await cts.CancelAsync();
            token.ThrowIfCancellationRequested();
            return AiTestSupport.Reply("{\"ok\":true}");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), cts.Token));
    }

    [Fact]
    public async Task RequestTimeoutMapsToProviderUnavailableNotCancellation()
    {
        var chat = new FakeChatClient(async (_, _, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return AiTestSupport.Reply("{\"ok\":true}");
        });

        var result = await Client(chat, timeout: TimeSpan.FromMilliseconds(50))
            .CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
        Assert.Null(result.Failure.RawText);
        Assert.Null(result.Failure.Usage);
    }

    [Fact]
    public async Task RequestTimeoutOfTheCallWinsAndIsReportedAsTimeout()
    {
        var chat = new FakeChatClient(async (_, _, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return AiTestSupport.Reply("{\"ok\":true}");
        });

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(
            AiTestSupport.ProbeRequest() with { Timeout = TimeSpan.FromMilliseconds(50) }, CancellationToken.None);

        Assert.True(result.Failure.IsTimeout);
        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
    }

    [Fact]
    public async Task HttpClientTimeoutCancellationNotFromCallerMapsToProviderUnavailable()
    {
        var chat = Throwing(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
        Assert.False(result.Failure.IsTimeout);
    }

    [Theory]
    [InlineData(null, "ProviderUnavailable")]
    [InlineData(HttpStatusCode.TooManyRequests, "RateLimited")]
    [InlineData(HttpStatusCode.NotFound, "ModelNotAvailable")]
    [InlineData(HttpStatusCode.InternalServerError, "ProviderUnavailable")]
    [InlineData(HttpStatusCode.BadGateway, "ProviderUnavailable")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ProviderUnavailable")]
    [InlineData(HttpStatusCode.BadRequest, "ProviderUnavailable")]
    public async Task HttpFailuresAreClassifiedByStatus(HttpStatusCode? status, string expectedName)
    {
        var chat = Throwing(new HttpRequestException("boom http://secret-host:1234 prompt text", null, status));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(typeof(LlmErrors).GetField(expectedName)!.GetValue(null), result.Error);
    }

    [Theory]
    [InlineData("model 'x' not found", "ModelNotAvailable")]
    [InlineData("the prompt exceeds the context length", "ContextTooLarge")]
    [InlineData("something else", "ProviderUnavailable")]
    public async Task UntypedProviderErrorsFallBackToTheMessageOnlyForKnownShapes(string message, string expectedName)
    {
        var chat = Throwing(new InvalidOperationException(message));

        var result = await Client(chat).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), CancellationToken.None);

        Assert.Equal(typeof(LlmErrors).GetField(expectedName)!.GetValue(null), result.Error);
    }

    [Fact]
    public async Task UnrecognizedFailureLogsAWarningWithoutTheExceptionMessage()
    {
        var logger = new CapturingLogger<MeaiLlmClient>();
        var chat = Throwing(new InvalidOperationException("secret prompt text"));

        await Client(chat, logger: logger).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest("secret prompt text"), CancellationToken.None);

        Assert.NotEmpty(logger.Entries);
        Assert.All(logger.Entries, e => Assert.Equal(LogLevel.Warning, e.Level));
        Assert.All(logger.Entries, e => Assert.DoesNotContain("secret", e.Message));
        Assert.Contains(logger.Entries, e => e.Message.Contains("Llm.ProviderUnavailable") && e.Message.Contains("configured-model"));
    }

    [Fact]
    public async Task InvalidOutputLogsNeitherTheOutputNorThePrompt()
    {
        var logger = new CapturingLogger<MeaiLlmClient>();
        var chat = Replying(AiTestSupport.Reply("model said secret-output"));

        await Client(chat, logger: logger).CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest("secret-prompt"), CancellationToken.None);

        Assert.All(logger.Entries, e => Assert.DoesNotContain("secret", e.Message));
        Assert.Single(logger.Entries);
        Assert.Contains("Llm.InvalidOutput", logger.Entries[0].Message);
    }
}
