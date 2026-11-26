using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>
/// The one strict serializer configuration for model output (ADR 0095, C4). Adapters parse with <see cref="Options"/> and never with
/// their own; the schema catalogue is generated from the same options so schema and parser cannot drift.
/// camelCase names; enums as camelCase strings (no integers); a <c>[Flags]</c> enum as an array of camelCase names
/// (<c>ReviewFindingKinds</c> is <c>["design","pattern"]</c>, empty array = none); <c>Score</c> as a plain integer validated by
/// <c>Score.Create</c>; unmapped members, missing required constructor parameters, null for a non-nullable member, trailing commas,
/// comments, duplicate properties and numbers in strings are all errors.
/// </summary>
public static class LlmJson
{
    /// <summary>Read-only options shared by the exporter, the parser and anything that writes an output contract.</summary>
    public static JsonSerializerOptions Options { get; } = Build();

    /// <summary>Strict options for the raw parse that precedes validation: no trailing commas, no comments, no duplicate properties.</summary>
    public static JsonDocumentOptions DocumentOptions { get; } = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private static JsonSerializerOptions Build()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            AllowTrailingCommas = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowDuplicateProperties = false,
            NumberHandling = JsonNumberHandling.Strict,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            WriteIndented = false,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };

        // Order matters: the first converter that can convert a type wins, so the flags converter precedes the string enum one.
        options.Converters.Add(new FlagsEnumJsonConverter());
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.Converters.Add(new ScoreJsonConverter());
        options.MakeReadOnly();

        return options;
    }
}
