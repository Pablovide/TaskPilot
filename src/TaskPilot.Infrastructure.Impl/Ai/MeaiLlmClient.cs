using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>
/// The structured-output pipeline (ADR 0097) over any Microsoft.Extensions.AI <see cref="IChatClient"/>: one provider attempt, a linked
/// timeout, strict parse and validation through <see cref="LlmOutputParser"/>, usage and model mapping, failures as <see cref="LlmResult{T}"/>.
/// Logs carry the error code, provider kind and model only; prompts, outputs, response bodies and endpoints are never logged.
/// </summary>
public sealed partial class MeaiLlmClient(
    IChatClient chatClient,
    ProviderKind kind,
    string configuredModel,
    TimeSpan requestTimeout,
    ILogger<MeaiLlmClient> logger) : ILlmClient
{
    public async Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.OutputSchema is null || request.OutputSchema.OutputType != typeof(T)
            || request.MaxOutputTokens <= 0 || request.Messages is null)
        {
            return Fail<T>(LlmErrors.InvalidRequest);
        }

        var messages = BuildMessages(request);
        JsonElement schema;
        try
        {
            using var document = JsonDocument.Parse(request.OutputSchema.JsonSchema);
            schema = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Fail<T>(LlmErrors.InvalidRequest);
        }

        var options = new ChatOptions
        {
            MaxOutputTokens = request.MaxOutputTokens,
            Temperature = request.Temperature,
            ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, typeof(T).Name),
        };

        ChatResponse response;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(request.Timeout ?? requestTimeout);
        try
        {
            response = await chatClient.GetResponseAsync(messages, options, linked.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Not the caller's token: our timeout, an HttpClient cancellation, or a provider fault.
            var timedOut = exception is OperationCanceledException;

            // Only our own timer is a timeout of the call (C15); a connect timeout of the handler stays "unavailable".
            if (timedOut && linked.IsCancellationRequested)
            {
                LogWarning("Llm.ProviderTimeout", kind, configuredModel);
                return LlmResult.Fail<T>(LlmFailure.TimedOut());
            }

            var mapping = LlmExceptionMapper.Map(exception, timedOut);
            if (!mapping.Recognized)
            {
                LogUnrecognized(kind, configuredModel, exception.GetType().Name);
            }

            return Fail<T>(mapping.Error);
        }

        var model = string.IsNullOrWhiteSpace(response.ModelId) ? configuredModel : response.ModelId;
        var text = response.Text ?? string.Empty;
        var (usage, estimated) = ResolveUsage(response.Usage, messages, text);

        var parsed = LlmOutputParser.Parse<T>(text, request.OutputSchema);
        if (!parsed.IsSuccess)
        {
            LogWarning(LlmErrors.InvalidOutput.Code, kind, configuredModel);
            return LlmResult.Fail<T>(LlmFailure.InvalidOutput(text, parsed.Violation!.ToString(), usage, model, estimated));
        }

        return LlmResult.Success(new LlmCompletion<T>(parsed.Value, text, usage, model, estimated));
    }

    private static List<ChatMessage> BuildMessages(LlmRequest request)
    {
        var messages = new List<ChatMessage>(request.Messages.Count + 1);
        if (!string.IsNullOrEmpty(request.SystemPrompt))
        {
            messages.Add(new ChatMessage(ChatRole.System, request.SystemPrompt));
        }

        foreach (var message in request.Messages)
        {
            var role = message.Role == LlmMessageRole.Assistant ? ChatRole.Assistant : ChatRole.User;
            messages.Add(new ChatMessage(role, message.Content));
        }

        return messages;
    }

    // C5: provider counts when both sides are usable, else characters / 4 on both sides and the flag set. DECISION: OllamaSharp maps an
    // absent prompt_eval_count / eval_count to 0 (observed), and Ollama itself omits prompt_eval_count when the prompt came from its cache,
    // so a zero count for a non-empty prompt or answer counts as missing.
    private static (TokenUsage Usage, bool Estimated) ResolveUsage(UsageDetails? details, List<ChatMessage> messages, string output)
    {
        var hasPrompt = messages.Any(m => !string.IsNullOrEmpty(m.Text));
        if (details is { InputTokenCount: { } input, OutputTokenCount: { } outputTokens }
            && (input > 0 || !hasPrompt)
            && (outputTokens > 0 || output.Length == 0)
            && TokenUsage.Create(input, outputTokens) is { IsSuccess: true } reported)
        {
            return (reported.Value, false);
        }

        long promptChars = 0;
        foreach (var message in messages)
        {
            promptChars += message.Text?.Length ?? 0;
        }

        var estimate = TokenUsage.Create(promptChars / 4, output.Length / 4);
        return (estimate.Value, true);
    }

    private LlmResult<T> Fail<T>(Domain.Common.Results.DomainError error)
    {
        LogWarning(error.Code, kind, configuredModel);
        return LlmResult.Fail<T>(error);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "LLM call failed: error {ErrorCode}, provider {Kind}, model {Model}")]
    private partial void LogWarning(string errorCode, ProviderKind kind, string model);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "LLM provider failure not recognized, mapped to Llm.ProviderUnavailable: provider {Kind}, model {Model}, exception {ExceptionType}")]
    private partial void LogUnrecognized(ProviderKind kind, string model, string exceptionType);
}
