using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>
/// Maps what the CLI printed to an <see cref="LlmResult{T}"/> (C4, A2, ADR 0149). Pure. Failure is read from <c>is_error</c>,
/// <c>api_error</c> and the exit code; <c>subtype</c> "success" is never trusted. Unknown fields are ignored and optional ones may be
/// missing.
/// </summary>
public static class ClaudeCodeResultParser
{
    public static LlmResult<T> Parse<T>(
        int exitCode,
        string standardOutput,
        string standardError,
        LlmOutputSchema schema,
        string configuredModel,
        long inputCharacters)
    {
        ArgumentNullException.ThrowIfNull(standardOutput);
        ArgumentNullException.ThrowIfNull(standardError);
        ArgumentNullException.ThrowIfNull(schema);

        using var document = TryParse(standardOutput);
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return NoResultObject<T>(exitCode, standardOutput, standardError, configuredModel);
        }

        var root = document.RootElement;
        var model = Model(root, configuredModel);
        var usage = Usage(root);
        var cost = Cost(root);
        var apiError = Text(root, "api_error");

        if (exitCode != 0 || apiError is not null || (root.TryGetProperty("is_error", out var flag) && flag.ValueKind == JsonValueKind.True))
        {
            return LlmResult.Fail<T>(LlmFailure.Of(Classify(root, apiError)) with
            {
                Usage = usage,
                Model = usage is null ? null : model,
                // A failure before any model call reports 0: that is "nothing spent", not a reported cost.
                ReportedCostUsd = cost > 0 ? cost : null,
            });
        }

        var raw = root.TryGetProperty("structured_output", out var structured) && structured.ValueKind != JsonValueKind.Null
            ? structured.GetRawText()
            : Text(root, "result") ?? string.Empty;

        // DECISION: without a usage block the tokens are estimated (characters / 4) like the Ollama adapter, so the run budget keeps
        // counting (rejected: recording zero).
        var estimated = usage is null;
        usage ??= TokenUsage.Create(inputCharacters / 4, raw.Length / 4).Value;

        var parsed = LlmOutputParser.Parse<T>(raw, schema);

        return parsed.IsSuccess
            ? LlmResult.Success(new LlmCompletion<T>(parsed.Value, raw, usage, model, estimated, cost))
            : LlmResult.Fail<T>(LlmFailure.InvalidOutput(raw, parsed.Violation!.ToString(), usage, model, estimated, cost));
    }

    private static LlmResult<T> NoResultObject<T>(int exitCode, string output, string error, string configuredModel)
    {
        // 126 / 127 are a wrapper's "cannot execute" / "not found"; "unknown option" is a CLI of the wrong version.
        if (exitCode is 126 or 127 || (exitCode != 0 && error.Contains("unknown option", StringComparison.OrdinalIgnoreCase)))
        {
            return LlmResult.Fail<T>(LlmErrors.ProviderNotInstalled);
        }

        if (exitCode == 0 && !string.IsNullOrWhiteSpace(output))
        {
            return LlmResult.Fail<T>(LlmFailure.InvalidOutput(output, "$: the output is not the expected JSON object.", null, configuredModel));
        }

        return LlmResult.Fail<T>(LlmErrors.ProviderUnavailable);
    }

    // The budget cap first, then the category, the HTTP status and the error text of the CLI. The first match wins.
    private static DomainError Classify(JsonElement root, string? apiError)
    {
        var status = root.TryGetProperty("api_error_status", out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var number)
                ? number
                : 0;

        // The cap is not an API error: it shows as this subtype or as budget wording in a result without a category.
        if (Text(root, "subtype") == "error_max_budget_usd"
            || (apiError is null && ErrorText(root).Contains("budget", StringComparison.OrdinalIgnoreCase)))
        {
            return LlmErrors.BudgetExceeded;
        }

        return FromText(apiError)
            ?? status switch
            {
                401 or 403 => LlmErrors.AuthenticationFailed,
                404 => LlmErrors.ModelNotAvailable,
                413 => LlmErrors.ContextTooLarge,
                429 or 529 => LlmErrors.RateLimited,
                _ => null,
            }
            ?? FromText(Text(root, "terminal_reason"))
            ?? FromText(ErrorText(root))
            ?? LlmErrors.ProviderUnavailable;
    }

    private static DomainError? FromText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        bool Has(params string[] needles) => needles.Any(needle => text.Contains(needle, StringComparison.OrdinalIgnoreCase));

        if (Has("max_budget", "budget_exceeded", "budget_exhausted"))
        {
            return LlmErrors.BudgetExceeded;
        }

        if (Has("no_credential", "authentication", "oauth_org_not_allowed", "billing", "not logged in", "invalid api key",
            "invalid x-api-key", "oauth token", "credit balance"))
        {
            return LlmErrors.AuthenticationFailed;
        }

        if (Has("rate_limit", "rate limit", "overloaded"))
        {
            return LlmErrors.RateLimited;
        }

        if (Has("model_not_found", "model not found", "issue with the selected model"))
        {
            return LlmErrors.ModelNotAvailable;
        }

        return Has("max_output_tokens", "output token maximum", "prompt is too long", "prompt_too_long", "context window", "context_length",
            "context length", "request too large", "request_too_large")
            ? LlmErrors.ContextTooLarge
            : null;
    }

    // "result" holds the error text; the error_* results carry an "errors" array instead.
    private static string ErrorText(JsonElement root)
    {
        var text = Text(root, "result") ?? string.Empty;
        if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in errors.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    text += "\n" + item.GetString();
                }
            }
        }

        return text;
    }

    // DECISION (C4): cache creation and cache read tokens count as input, so the run budget sees everything the model read
    // (rejected: dropping them, which would under-count most of a cached prompt).
    private static TokenUsage? Usage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var input = SaturatingAdd(
            SaturatingAdd(Count(usage, "input_tokens"), Count(usage, "cache_creation_input_tokens")),
            Count(usage, "cache_read_input_tokens"));
        var output = Count(usage, "output_tokens");

        // All zero means no model call was made (the error shape of the probe).
        return input == 0 && output == 0 ? null : TokenUsage.Create(input, Math.Min(output, long.MaxValue - input)).Value;
    }

    private static long Count(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var count)
            ? Math.Max(count, 0)
            : 0;

    private static long SaturatingAdd(long left, long right) => left > long.MaxValue - right ? long.MaxValue : left + right;

    // DECISION: with several entries in modelUsage (the CLI may use a small model for side work) the one that wrote the most output
    // is the model of the call. The name is logged and stored, so an unusable one falls back to the configured model.
    private static string Model(JsonElement root, string configuredModel)
    {
        if (!root.TryGetProperty("modelUsage", out var byModel) || byModel.ValueKind != JsonValueKind.Object)
        {
            return configuredModel;
        }

        var best = byModel.EnumerateObject()
            .Where(entry => entry.Value.ValueKind == JsonValueKind.Object
                && entry.Name.Length is > 0 and <= AiProviderConfig.ModelMaxLength
                && !entry.Name.Any(char.IsControl))
            .OrderByDescending(entry => Count(entry.Value, "outputTokens"))
            .Select(entry => entry.Name)
            .FirstOrDefault();

        return best ?? configuredModel;
    }

    private static decimal? Cost(JsonElement root) =>
        root.TryGetProperty("total_cost_usd", out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetDecimal(out var cost) && cost >= 0
            ? cost
            : null;

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static JsonDocument? TryParse(string text)
    {
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
