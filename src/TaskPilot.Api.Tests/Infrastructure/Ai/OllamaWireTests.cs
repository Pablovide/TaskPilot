using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using OllamaSharp;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Infrastructure.Ai;
using Xunit.Abstractions;

namespace TaskPilot.Api.Tests.Infrastructure.Ai;

/// <summary>
/// The adapter over the REAL OllamaSharp <see cref="OllamaApiClient"/>, with a fake HttpMessageHandler replaying Ollama /api/chat
/// responses written from the Ollama API documentation (the live ones are in <see cref="LiveOllamaTests"/>).
/// </summary>
public class OllamaWireTests(ITestOutputHelper output)
{
    private static MeaiLlmClient Client(FakeHandler handler, TimeSpan? timeout = null)
    {
        var http = new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("http://ollama.test:11434/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };
        return new MeaiLlmClient(
            new OllamaApiClient(http, "qwen2.5:0.5b"),
            ProviderKind.Ollama,
            "qwen2.5:0.5b",
            timeout ?? TimeSpan.FromSeconds(30),
            new CapturingLogger<MeaiLlmClient>());
    }

    private static FakeHandler Replying(HttpStatusCode status, string body) =>
        new((_, _) => Task.FromResult(FakeHandler.Json(status, body)));

    private static Task<LlmResult<ConnectionProbeOutput>> Probe(MeaiLlmClient client, CancellationToken token = default) =>
        client.CompleteAsync<ConnectionProbeOutput>(AiTestSupport.ProbeRequest(), token);

    [Fact]
    public async Task SuccessWithPromptEvalCountAndEvalCount()
    {
        var handler = Replying(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true}", promptEval: 26, eval: 9));

        var result = await Probe(Client(handler));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.True(result.Completion.Value.Ok);
        Assert.Equal(26, result.Completion.Usage.Input);
        Assert.Equal(9, result.Completion.Usage.Output);
        Assert.False(result.Completion.UsageEstimated);
        Assert.Equal("qwen2.5:0.5b", result.Completion.Model);
    }

    [Fact]
    public async Task RequestBodyCarriesTheSchemaAsFormatTheModelAndNoStreaming()
    {
        var handler = Replying(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true}"));

        await Probe(Client(handler));

        var body = Assert.Single(handler.Bodies);
        output.WriteLine(body);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal("qwen2.5:0.5b", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.Equal(JsonValueKind.Object, root.GetProperty("format").ValueKind);
        Assert.False(root.GetProperty("format").GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(16, root.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.Equal(0, root.GetProperty("options").GetProperty("temperature").GetDouble());
        var messages = root.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()!).ToArray();
        Assert.Equal(["system", "user"], messages);
    }

    [Fact]
    public async Task MissingCountsAreEstimated()
    {
        var handler = Replying(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true}", promptEval: null, eval: null));

        var result = await Probe(Client(handler));

        Assert.True(result.IsSuccess);
        Assert.True(result.Completion.UsageEstimated);
        Assert.Equal("{\"ok\":true}".Length / 4, result.Completion.Usage.Output);
    }

    [Fact]
    public async Task ServerModelNameIsReported()
    {
        var handler = Replying(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true}", model: "qwen2.5:0.5b-instruct-q4"));

        var result = await Probe(Client(handler));

        Assert.Equal("qwen2.5:0.5b-instruct-q4", result.Completion.Model);
    }

    [Fact]
    public async Task MalformedContentIsInvalidOutput()
    {
        var handler = Replying(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("Sure! {\"ok\": true"));

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
        Assert.Equal("Sure! {\"ok\": true", result.Failure.RawText);
        Assert.Equal(26, result.Failure.Usage!.Input);
    }

    [Fact]
    public async Task SchemaViolatingContentIsInvalidOutput()
    {
        var handler = Replying(HttpStatusCode.OK, AiTestSupport.OllamaChatJson("{\"ok\":true,\"note\":\"hi\"}"));

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.InvalidOutput, result.Error);
    }

    [Fact]
    public async Task ModelNotFound404IsModelNotAvailable()
    {
        var handler = Replying(HttpStatusCode.NotFound, "{\"error\":\"model 'nope:1b' not found\"}");

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.ModelNotAvailable, result.Error);
    }

    [Fact]
    public async Task ConnectionRefusedIsProviderUnavailable()
    {
        var handler = new FakeHandler((_, _) => throw new HttpRequestException(
            "Connection refused (ollama.test:11434)", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused)));

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
    }

    [Fact]
    public async Task RequestTimeoutIsProviderUnavailable()
    {
        var handler = new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return FakeHandler.Json(HttpStatusCode.OK, "{}");
        });

        var result = await Probe(Client(handler, TimeSpan.FromMilliseconds(80)));

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
    }

    [Fact]
    public async Task CallerCancellationThroughTheRealClientPropagates()
    {
        using var cts = new CancellationTokenSource();
        var handler = new FakeHandler(async (_, token) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
            return FakeHandler.Json(HttpStatusCode.OK, "{}");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Probe(Client(handler), cts.Token));
    }

    [Fact]
    public async Task Status429IsRateLimited()
    {
        var handler = Replying(HttpStatusCode.TooManyRequests, "{\"error\":\"too many requests\"}");

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.RateLimited, result.Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Status5xxIsProviderUnavailable(HttpStatusCode status)
    {
        var handler = Replying(status, "{\"error\":\"llama runner process has terminated\"}");

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.ProviderUnavailable, result.Error);
    }

    [Fact]
    public async Task ContextLengthErrorIsContextTooLarge()
    {
        var handler = Replying(HttpStatusCode.BadRequest, "{\"error\":\"the prompt exceeds the context length\"}");

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.ContextTooLarge, result.Error);
    }

    [Fact]
    public async Task OtherErrorAnsweredByTheServerIsTheGenericFailure()
    {
        var handler = Replying(HttpStatusCode.BadRequest, "{\"error\":\"invalid options\"}");

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task InvalidModelNameIsModelNotAvailable(HttpStatusCode status)
    {
        var handler = Replying(status, "{\"error\":\"invalid model name\"}");

        var result = await Probe(Client(handler));

        Assert.Equal(LlmErrors.ModelNotAvailable, result.Error);
    }

    [Fact]
    public async Task ObservedExceptionShapes()
    {
        // Records, in the test output, the exception types OllamaSharp 5.5.2 throws (reported in ws1-report.md).
        foreach (var (status, body) in new (HttpStatusCode, string)[]
        {
            (HttpStatusCode.NotFound, "{\"error\":\"model 'nope:1b' not found\"}"),
            (HttpStatusCode.TooManyRequests, "{\"error\":\"too many requests\"}"),
            (HttpStatusCode.InternalServerError, "{\"error\":\"boom\"}"),
            (HttpStatusCode.BadRequest, "{\"error\":\"the prompt exceeds the context length\"}"),
        })
        {
            var handler = Replying(status, body);
            var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://ollama.test:11434/") };
            var client = new OllamaApiClient(http, "m");
            try
            {
                await client.GetResponseAsync("hi");
            }
            catch (Exception exception)
            {
                var chain = new List<string>();
                for (Exception? e = exception; e is not null; e = e.InnerException)
                {
                    chain.Add(e is HttpRequestException h ? $"{e.GetType().FullName}(status={h.StatusCode}; {e.Message})" : $"{e.GetType().FullName}({e.Message})");
                }

                output.WriteLine($"{(int)status}: {string.Join(" <- ", chain)}");
            }
        }
    }
}
