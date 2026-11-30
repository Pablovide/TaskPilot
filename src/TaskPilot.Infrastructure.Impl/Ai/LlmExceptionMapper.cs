using System.Net;
using OllamaSharp.Models.Exceptions;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>
/// Classifies a provider exception into an <see cref="LlmErrors"/> value (ADR 0097). Type and HTTP status first; message text is only a
/// last resort for the conditions Ollama reports solely as a JSON error string (model not found, invalid model name, context length),
/// because OllamaSharp surfaces them without a typed member.
/// </summary>
internal static class LlmExceptionMapper
{
    internal readonly record struct Mapping(DomainError Error, bool Recognized);

    /// <param name="exception">The exception thrown by the chat client.</param>
    /// <param name="timedOut">True when the cancellation did not come from the caller (our request timeout or an HttpClient timeout).</param>
    internal static Mapping Map(Exception exception, bool timedOut)
    {
        if (timedOut)
        {
            return new Mapping(LlmErrors.ProviderUnavailable, true);
        }

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case HttpRequestException { StatusCode: { } status }:
                    return FromStatus(status, current.Message);
                case OllamaException:
                    // OllamaSharp raises this from an answer of the server (an error body), so "unreachable" would be wrong.
                    return FromServerError(current.Message);
                case HttpRequestException:
                    // Connection refused, DNS failure, TLS failure, connection reset: no status.
                    return new Mapping(LlmErrors.ProviderUnavailable, true);
                case TaskCanceledException or OperationCanceledException or TimeoutException:
                    return new Mapping(LlmErrors.ProviderUnavailable, true);
            }
        }

        return FromMessage(exception.Message);
    }

    private static Mapping FromStatus(HttpStatusCode status, string message)
    {
        var code = (int)status;
        if (code is >= 300 and < 400)
        {
            // Redirects are not followed. Decided on the status alone: the reason phrase is chosen by the server.
            return new Mapping(LlmErrors.ProviderUnavailable, true);
        }

        if (code == 429)
        {
            return new Mapping(LlmErrors.RateLimited, true);
        }

        if (code == 404)
        {
            return new Mapping(LlmErrors.ModelNotAvailable, true);
        }

        if (code >= 500)
        {
            return new Mapping(LlmErrors.ProviderUnavailable, true);
        }

        var fromMessage = FromMessage(message);
        return fromMessage.Recognized ? fromMessage : new Mapping(LlmErrors.ProviderUnavailable, false);
    }

    // DECISION: an error the server reported and nothing more specific matches is Llm.InvalidRequest (the server refused the request),
    // which TestAiProvider shows as the generic message.
    private static Mapping FromServerError(string message)
    {
        var fromMessage = FromMessage(message);
        return fromMessage.Recognized ? fromMessage : new Mapping(LlmErrors.InvalidRequest, true);
    }

    private static Mapping FromMessage(string message)
    {
        if (message.Contains("invalid model name", StringComparison.OrdinalIgnoreCase))
        {
            return new Mapping(LlmErrors.ModelNotAvailable, true);
        }

        if (message.Contains("not found", StringComparison.OrdinalIgnoreCase)
            && message.Contains("model", StringComparison.OrdinalIgnoreCase))
        {
            return new Mapping(LlmErrors.ModelNotAvailable, true);
        }

        if (message.Contains("context", StringComparison.OrdinalIgnoreCase)
            && (message.Contains("length", StringComparison.OrdinalIgnoreCase)
                || message.Contains("window", StringComparison.OrdinalIgnoreCase)
                || message.Contains("exceed", StringComparison.OrdinalIgnoreCase)))
        {
            return new Mapping(LlmErrors.ContextTooLarge, true);
        }

        return new Mapping(LlmErrors.ProviderUnavailable, false);
    }
}
