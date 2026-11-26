using System.Globalization;
using Microsoft.Extensions.Configuration;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Ai.Pricing;

/// <summary>
/// Configuration-backed <see cref="ILlmPricing"/> (task 3.5a O9, ADR 0096, ADR 0099): a list at <c>Ai:Pricing:Models</c>, each entry
/// <c>Model</c>, <c>InputPerMTokUsd</c> and <c>OutputPerMTokUsd</c> in US dollars per million tokens (environment:
/// <c>Ai__Pricing__Models__0__Model=claude-sonnet-5-5</c>, <c>Ai__Pricing__Models__0__InputPerMTokUsd=3</c>, ...). The model is matched
/// exactly, ignoring case. Ollama is local inference and always costs 0; a commercial model with
/// no (or an invalid) price is unknown (null), never a guess. Read per call so a configuration reload applies.
/// </summary>
public sealed class ConfigLlmPricing(IConfiguration configuration) : ILlmPricing
{
    public const string SectionName = "Ai:Pricing:Models";

    // decimal(18,6) range of ActivityEntry.EstimatedCostUsd.
    private const decimal MaxCost = 999_999_999_999.999999m;

    public decimal? EstimateCostUsd(ProviderKind kind, string model, TokenUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        if (kind == ProviderKind.Ollama)
        {
            return 0m;
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        // DECISION (lead, deviates from the O9 key shape Ai__Pricing__<model>__...): a model name such as "qwen2.5:3b" contains ':' (the
        // configuration path separator), so it cannot be part of a key. The model is a value in a list entry instead.
        var section = configuration.GetSection(SectionName).GetChildren()
            .FirstOrDefault(entry => string.Equals(entry["Model"]?.Trim(), model.Trim(), StringComparison.OrdinalIgnoreCase));
        if (section is null || !TryPrice(section["InputPerMTokUsd"], out var input) || !TryPrice(section["OutputPerMTokUsd"], out var output))
        {
            return null;
        }

        try
        {
            var cost = (usage.Input / 1_000_000m * input) + (usage.Output / 1_000_000m * output);
            cost = Math.Round(cost, 6, MidpointRounding.AwayFromZero);
            return cost is < 0m or > MaxCost ? null : cost;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static bool TryPrice(string? text, out decimal price) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out price) && price >= 0m;
}
