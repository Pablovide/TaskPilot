using System.Net;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Tests.Infrastructure.Ai;

internal static class AiTestSupport
{
    public static LlmRequest ProbeRequest(string prompt = "Answer with ok true.", int maxTokens = 16) =>
        new("You answer with JSON only.", [new LlmMessage(LlmMessageRole.User, prompt)], LlmOutputSchemas.For<ConnectionProbeOutput>(), maxTokens, 0f);

    public static AiProviderConfig Config(ProviderKind kind, string? endpoint = "http://ollama:11434", string model = "qwen2.5:0.5b") =>
        AiProviderConfig.Configure(
            kind,
            model,
            endpoint is null ? null : new Uri(endpoint),
            kind == ProviderKind.Commercial ? EncryptedSecret.Create("v1:k:n:c").Value : null,
            1000,
            new UserId(Guid.NewGuid()),
            Role.Admin,
            DateTimeOffset.UnixEpoch).Value;

    public static ChatResponse Reply(string text, string? model = "qwen2.5:0.5b", long? input = 10, long? output = 5) =>
        new(new ChatMessage(ChatRole.Assistant, text))
        {
            ModelId = model,
            Usage = input is null && output is null ? null : new UsageDetails { InputTokenCount = input, OutputTokenCount = output },
        };

    public static string OllamaChatJson(string content, string model = "qwen2.5:0.5b", int? promptEval = 26, int? eval = 9)
    {
        var counts = new StringBuilder();
        if (promptEval is { } p)
        {
            counts.Append(System.Globalization.CultureInfo.InvariantCulture, $",\"prompt_eval_count\":{p}");
        }

        if (eval is { } e)
        {
            counts.Append(System.Globalization.CultureInfo.InvariantCulture, $",\"eval_count\":{e}");
        }

        var escaped = System.Text.Json.JsonSerializer.Serialize(content);
        return $"{{\"model\":\"{model}\",\"created_at\":\"2026-11-24T10:00:00.000000Z\",\"message\":{{\"role\":\"assistant\",\"content\":{escaped}}},"
            + $"\"done\":true,\"done_reason\":\"stop\",\"total_duration\":1000000,\"load_duration\":1000{counts}}}";
    }
}

internal sealed class FakeChatClient(Func<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken, Task<ChatResponse>> handler) : IChatClient
{
    public int Calls { get; private set; }

    public List<ChatMessage> LastMessages { get; } = [];

    public ChatOptions? LastOptions { get; private set; }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Calls++;
        LastMessages.Clear();
        LastMessages.AddRange(messages);
        LastOptions = options;
        return await handler(messages, options, cancellationToken);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}

internal sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    public List<string> Bodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
        return await send(request, cancellationToken);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

internal sealed class FakeHttpClientFactory(Func<string, HttpMessageHandler> handlerFor) : IHttpClientFactory
{
    public List<string> Names { get; } = [];

    public HttpClient CreateClient(string name)
    {
        Names.Add(name);
        Assert.True(TaskPilot.Infrastructure.Ai.OllamaHttpClientConfigurator.TryGetEndpoint(name, out var endpoint));
        return new HttpClient(handlerFor(name), disposeHandler: false)
        {
            BaseAddress = endpoint,
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }
}

internal sealed class CapturingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
