using System.Text.Json;
using System.Text.Json.Serialization;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>Reads and writes a <see cref="Score"/> as a plain JSON integer; reading goes through <see cref="Score.Create"/> so only the allowed values pass.</summary>
internal sealed class ScoreJsonConverter : JsonConverter<Score>
{
    public override Score Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out var value))
        {
            throw new JsonException("A score must be a plain integer.");
        }

        var score = Score.Create(value);

        return score.IsSuccess
            ? score.Value
            : throw new JsonException($"A score must be one of {string.Join(", ", Score.AllowedValues)}.");
    }

    public override void Write(Utf8JsonWriter writer, Score value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteNumberValue(value.Value);
    }
}
