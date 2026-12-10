using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// Everything the caller keeps about a failed attempt, provider neutral. <see cref="RawText"/> (the model text that did not
/// conform) and <see cref="Detail"/> (first schema violation, for example <c>$.questions[1]</c>) are only set for
/// <see cref="LlmErrors.InvalidOutput"/>; they are diagnostics for the stage retry (3.6) and the run log, never for an API client.
/// <see cref="Usage"/> and <see cref="Model"/> are set whenever the provider answered, so spent tokens are not lost.
/// </summary>
public sealed record LlmFailure
{
    private LlmFailure(DomainError error, string? rawText, string? detail, TokenUsage? usage, string? model, bool usageEstimated)
    {
        Error = error;
        RawText = rawText;
        Detail = detail;
        Usage = usage;
        Model = model;
        UsageEstimated = usageEstimated;
    }

    public DomainError Error { get; }

    public string? RawText { get; }

    public string? Detail { get; }

    public TokenUsage? Usage { get; init; }

    public string? Model { get; init; }

    /// <summary>The provider's own cost estimate of the failed attempt: spent money is not lost, like usage (ADR 0147).</summary>
    public decimal? ReportedCostUsd { get; init; }

    public bool UsageEstimated { get; }

    /// <summary>The call ran past its request timeout (C15); the error stays <see cref="LlmErrors.ProviderUnavailable"/>.</summary>
    public bool IsTimeout { get; private init; }

    /// <summary>No answer within the request timeout.</summary>
    public static LlmFailure TimedOut() => Of(LlmErrors.ProviderUnavailable) with { IsTimeout = true };

    /// <summary>A failure with no payload (unavailable, rate limited, model not available, context too large, not supported yet).</summary>
    public static LlmFailure Of(DomainError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return error == DomainError.None
            ? throw new ArgumentException("A failure needs a real error.", nameof(error))
            : new LlmFailure(error, null, null, null, null, false);
    }

    /// <summary>The provider answered but the text did not parse or did not satisfy the schema.</summary>
    public static LlmFailure InvalidOutput(string rawText, string detail, TokenUsage? usage, string? model, bool usageEstimated = false, decimal? reportedCostUsd = null)
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(detail);

        return new LlmFailure(LlmErrors.InvalidOutput, rawText, detail, usage, model, usageEstimated) { ReportedCostUsd = reportedCostUsd };
    }
}
