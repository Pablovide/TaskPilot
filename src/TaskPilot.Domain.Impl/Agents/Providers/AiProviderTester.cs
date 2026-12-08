using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Providers;

/// <summary>
/// TestAiProvider (task 3.5a O8, ADR 0099): one tiny structured completion through the real <see cref="ILlmClient"/> of the saved
/// configuration. A provider failure is a successful call with <c>Ok = false</c> and a fixed message (SSRF: nothing from the provider,
/// the endpoint or an exception ever reaches the caller); only "never configured" is a failure.
/// </summary>
public sealed class AiProviderTester(
    IAiProviderConfigRepository repository,
    ILlmClientFactory factory,
    TimeProvider clock,
    // DECISION (ADR 0150): optional, so a host without a runtime description still tests the provider.
    IAiProviderRuntimeInfo? runtimeInfo = null)
{
    public const int ProbeMaxOutputTokens = 16;

    public const string ProbeSystemPrompt =
        "You are a connectivity probe. Reply only with a JSON object that matches the requested schema.";

    public const string ProbeUserMessage = "Reply with the JSON object {\"ok\": true}.";

    /// <summary>The cap on the whole call (O8). Settable so a test does not wait a minute.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(60);

    public async Task<Result<AiProviderTestOutcome>> TestAsync(CancellationToken cancellationToken = default)
    {
        var config = await repository.GetAsync(cancellationToken);
        if (config is null)
        {
            return Result.Failure<AiProviderTestOutcome>(AgentErrors.ProviderNotConfigured);
        }

        // The schema comes from the generated catalogue (golden file connection-probe-output), never a hand-written string.
        var request = new LlmRequest(
            ProbeSystemPrompt,
            [new LlmMessage(LlmMessageRole.User, ProbeUserMessage)],
            LlmOutputSchemas.For<ConnectionProbeOutput>(),
            ProbeMaxOutputTokens,
            0f);

        using var cap = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cap.CancelAfter(Timeout);
        var started = clock.GetTimestamp();
        LlmResult<ConnectionProbeOutput> result;
        try
        {
            result = await factory.Create(config).CompleteAsync<ConnectionProbeOutput>(request, cap.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Our own cap fired: the provider did not answer in time, the same class as an unreachable server.
            return Result.Success(Failed(config, started, AiProviderTestMessages.Unreachable));
        }

        // DECISION: any other exception from the client is a bug (the contract says failures are values) and propagates to the API's
        // 500 handler, which logs it with a trace id and publishes nothing; it is never turned into text here.
        if (result.IsFailure)
        {
            return Result.Success(Failed(config, started, MessageFor(result.Error)));
        }

        // The model that was configured is reported, not what the server echoes: it is what the admin typed and can compare.
        if (!result.Completion.Value.Ok)
        {
            return Result.Success(Failed(config, started, AiProviderTestMessages.InvalidOutput));
        }

        // The latency is the completion's alone, so it is read before the runtime is asked about itself.
        var latency = Elapsed(started);
        var message = await SuccessMessageAsync(config.Kind, cap.Token, cancellationToken);
        return Result.Success(new AiProviderTestOutcome(true, config.Kind, config.Model, latency, message));
    }

    // DECISION (ADR 0150): "Connection OK (<description>)." when there is something to say, otherwise no message, as before.
    private async Task<string?> SuccessMessageAsync(ProviderKind kind, CancellationToken capped, CancellationToken caller)
    {
        if (runtimeInfo is null)
        {
            return null;
        }

        try
        {
            var description = await runtimeInfo.DescribeAsync(kind, capped);
            return description is null ? null : $"Connection OK ({description}).";
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
            // The completion already succeeded; running out of time for the description does not undo it.
            return null;
        }
    }

    internal static string MessageFor(DomainError error) => error.Code switch
    {
        "Llm.ProviderUnavailable" => AiProviderTestMessages.Unreachable,
        "Llm.ModelNotAvailable" => AiProviderTestMessages.ModelNotAvailable,
        "Llm.InvalidOutput" => AiProviderTestMessages.InvalidOutput,
        "Llm.RateLimited" => AiProviderTestMessages.RateLimited,
        "Llm.ProviderNotSupportedYet" => AiProviderTestMessages.NotSupportedYet,
        "Llm.AuthenticationFailed" => AiProviderTestMessages.AuthenticationFailed,
        "Llm.ProviderNotInstalled" => AiProviderTestMessages.ProviderNotInstalled,
        "Llm.BudgetExceeded" => AiProviderTestMessages.BudgetExceeded,
        _ => AiProviderTestMessages.Generic,
    };

    private AiProviderTestOutcome Failed(AiProviderConfig config, long started, string message) =>
        new(false, config.Kind, config.Model, Elapsed(started), message);

    private int Elapsed(long started) =>
        (int)Math.Clamp(clock.GetElapsedTime(started).TotalMilliseconds, 0, int.MaxValue);
}
