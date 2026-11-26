using System.Text.Json;

namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>
/// The whole strict parse of a model answer in one place (ADR 0095): raw text, then strict JSON (no trailing commas, comments or
/// duplicate properties), then the schema validator on the raw element, then binding to <typeparamref name="T"/> with
/// <see cref="LlmJson.Options"/>. Any failure is a violation; the adapter maps it to <see cref="LlmErrors.InvalidOutput"/> with the
/// raw text. The text is never trimmed of markdown fences or otherwise repaired: a model that wraps its JSON gets a retry (3.6).
/// </summary>
public static class LlmOutputParser
{
    public static LlmParseResult<T> Parse<T>(string rawText, LlmOutputSchema schema)
    {
        ArgumentNullException.ThrowIfNull(rawText);
        ArgumentNullException.ThrowIfNull(schema);
        if (schema.OutputType != typeof(T))
        {
            throw new ArgumentException($"The schema describes {schema.OutputType.Name}, not {typeof(T).Name}.", nameof(schema));
        }

        if (string.IsNullOrWhiteSpace(rawText))
        {
            return LlmParseResult.Fail<T>(new LlmSchemaViolation("$", "the output is empty."));
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(rawText, LlmJson.DocumentOptions);
        }
        catch (JsonException exception)
        {
            return LlmParseResult.Fail<T>(new LlmSchemaViolation(
                "$", $"the output is not valid JSON (line {exception.LineNumber + 1}, position {exception.BytePositionInLine + 1})."));
        }

        using (document)
        {
            if (LlmSchemaValidator.Validate(schema, document.RootElement) is { } violation)
            {
                return LlmParseResult.Fail<T>(violation);
            }

            try
            {
                var value = document.RootElement.Deserialize<T>(LlmJson.Options);

                return value is null
                    ? LlmParseResult.Fail<T>(new LlmSchemaViolation("$", "the output is null."))
                    : LlmParseResult.Success(value);
            }
            catch (JsonException exception)
            {
                return LlmParseResult.Fail<T>(new LlmSchemaViolation(
                    LlmSchemaValidator.DeclaredPath(schema.JsonSchema, exception.Path), "the output could not be bound to the contract."));
            }
        }
    }
}
