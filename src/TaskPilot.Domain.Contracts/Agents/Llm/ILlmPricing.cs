using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// Estimated cost of one completion in US dollars (ActivityEntry.EstimatedCostUsd, ADR 0096). Provider neutral.
/// Returns null when the price of the model is unknown (the activity then stores no cost, never a guess).
/// Implementation rule, not enforced here: <see cref="ProviderKind.Ollama"/> is local inference and always costs 0
/// (the energy cost is not computed); the configuration-backed implementation is WS2's.
/// </summary>
public interface ILlmPricing
{
    decimal? EstimateCostUsd(ProviderKind kind, string model, TokenUsage usage);
}
