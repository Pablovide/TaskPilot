using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm.Schemas;

/// <summary>
/// Static catalogue of the output schemas (ADR 0095). Each schema is generated once from the C# record with
/// <see cref="JsonSchemaExporter"/> over <see cref="LlmJson.Options"/>, then adjusted by a transform: every property is required (a nullable one
/// through a "null" type union), every object is closed (<c>additionalProperties: false</c>), <c>Score</c> is the integer enum of its allowed values and a
/// flags enum is a unique array of its camelCase names, matching the converters. The text is stable (2-space indent, LF), so the
/// golden files in docs/architecture/ai-schemas show every change of an output record in review.
/// </summary>
public static class LlmOutputSchemas
{
    private static readonly JsonSerializerOptions Writer = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly IReadOnlyList<(string Name, LlmOutputSchema Schema)> Catalogue =
    [
        ("analyst-output", Generate(typeof(AnalystOutput))),
        ("planner-output", Generate(typeof(PlannerOutput))),
        ("architect-output", Generate(typeof(ArchitectOutput))),
        ("implementer-output", Generate(typeof(ImplementerOutput))),
        ("reviewer-output", Generate(typeof(ReviewerOutput))),
        ("tester-output", Generate(typeof(TesterOutput))),
        ("connection-probe-output", Generate(typeof(ConnectionProbeOutput))),
    ];

    /// <summary>The catalogue by golden-file name (<c>analyst-output</c> for <c>docs/architecture/ai-schemas/analyst-output.schema.json</c>).</summary>
    public static IReadOnlyDictionary<string, LlmOutputSchema> ByName { get; } =
        Catalogue.ToDictionary(entry => entry.Name, entry => entry.Schema);

    /// <summary>The schema of an output contract. Throws for a type that is not in the catalogue (a programming error, never input).</summary>
    public static LlmOutputSchema For<T>() =>
        Catalogue.Where(entry => entry.Schema.OutputType == typeof(T)).Select(entry => entry.Schema).FirstOrDefault()
            ?? throw new ArgumentException($"{typeof(T).Name} is not an LLM output contract of the catalogue.", nameof(T));

    private static LlmOutputSchema Generate(Type type)
    {
        var node = JsonSchemaExporter.GetJsonSchemaAsNode(
            LlmJson.Options,
            type,
            new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true, TransformSchemaNode = Transform });

        return LlmOutputSchema.Create(node.ToJsonString(Writer), type).Value;
    }

    private static JsonNode Transform(JsonSchemaExporterContext context, JsonNode schema)
    {
        var type = context.TypeInfo.Type;

        if (type == typeof(Score))
        {
            return new JsonObject
            {
                ["type"] = "integer",
                ["enum"] = new JsonArray(Score.AllowedValues.Select(value => JsonValue.Create(value)).ToArray<JsonNode?>()),
            };
        }

        if (type.IsEnum && type.IsDefined(typeof(FlagsAttribute), inherit: false))
        {
            return new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray(FlagsEnumJsonConverter.Members(type).Select(member => JsonValue.Create(member.Name)).ToArray<JsonNode?>()),
                },
                ["uniqueItems"] = true,
            };
        }

        if (type.IsEnum)
        {
            // DECISION (C4, 0124): no stage output carries StageOutcome.MissingContext; a stage asks for context through its own
            // MissingContext text, so the outcome enum the model sees stays pass / bounce / blocked.
            var names = Enum.GetNames(type)
                .Where(name => type != typeof(StageOutcome) || name != nameof(StageOutcome.MissingContext));
            return new JsonObject
            {
                ["type"] = "string",
                ["enum"] = new JsonArray(names.Select(name => JsonValue.Create(JsonNamingPolicy.CamelCase.ConvertName(name))).ToArray<JsonNode?>()),
            };
        }

        // DECISION (0124): every property is required, a nullable one through a type union with "null" (the strict
        // structured-output convention), so a model always states a nullable member such as missingContext explicitly and the
        // schema matches LlmJson's required constructor parameters.
        if (schema is JsonObject obj && obj["properties"] is JsonObject properties)
        {
            obj["required"] = new JsonArray(properties
                .Select(property => JsonValue.Create(property.Key))
                .ToArray<JsonNode?>());
            obj["additionalProperties"] = false;
        }

        return schema;
    }
}
