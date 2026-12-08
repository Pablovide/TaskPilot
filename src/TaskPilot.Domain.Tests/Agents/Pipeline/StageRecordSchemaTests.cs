using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Tests.Agents.Llm;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>3.8 WS0: the C9 stage records, their catalogue names (the stub keys on them) and their golden schema files.</summary>
public sealed class StageRecordSchemaTests
{
    public static TheoryData<string, Type> StageRecords() => new()
    {
        { "planner-output", typeof(PlannerOutput) },
        { "implementer-output", typeof(ImplementerOutput) },
        { "reviewer-output", typeof(ReviewerOutput) },
    };

    [Theory]
    [MemberData(nameof(StageRecords))]
    public void StageRecordsSchemaGoldenFilesMatchCatalogue(string name, Type type)
    {
        var schema = LlmOutputSchemas.ByName[name];
        var path = Path.Combine(RepoPaths.Root, "docs", "architecture", "ai-schemas", name + ".schema.json");

        Assert.Equal(type, schema.OutputType);
        Assert.True(File.Exists(path), path);
        Assert.Equal(File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal), schema.JsonSchema + "\n");
    }

    [Fact]
    public void PlannerSchemaHasTheC9MembersAndANullableQuestion()
    {
        using var planner = JsonDocument.Parse(LlmOutputSchemas.For<PlannerOutput>().JsonSchema);
        var properties = planner.RootElement.GetProperty("properties");

        Assert.Equal(["plan", "steps", "filesToRead", "filesToChange", "missingContext"], properties.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["string", "null"], properties.GetProperty("missingContext").GetProperty("type").EnumerateArray().Select(t => t.GetString()));
    }

    [Fact]
    public void ImplementerSchemaEditsAreClosedObjectsWithTheFourKinds()
    {
        using var implementer = JsonDocument.Parse(LlmOutputSchemas.For<ImplementerOutput>().JsonSchema);
        var edit = implementer.RootElement.GetProperty("properties").GetProperty("edits").GetProperty("items");

        Assert.Equal(JsonValueKind.False, edit.GetProperty("additionalProperties").ValueKind);
        Assert.Equal(["path", "kind", "search", "replace", "content"], edit.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(["modify", "create", "delete", "replaceFile"], edit.GetProperty("properties").GetProperty("kind").GetProperty("enum").EnumerateArray().Select(v => v.GetString()));
    }

    [Fact]
    public void ReviewerSchemaNeverOffersMissingContext()
    {
        using var reviewer = JsonDocument.Parse(LlmOutputSchemas.For<ReviewerOutput>().JsonSchema);
        var outcome = reviewer.RootElement.GetProperty("properties").GetProperty("outcome");

        Assert.Equal(["pass", "bounce", "blocked"], outcome.GetProperty("enum").EnumerateArray().Select(v => v.GetString()));
        Assert.False(LlmOutputParser.Parse<ReviewerOutput>(
            """{"outcome":"missingContext","findings":[],"rationale":"r","comments":[]}""", LlmOutputSchemas.For<ReviewerOutput>()).IsSuccess);
    }

    [Fact]
    public void ImplementerOutputParsesAndRoundTripsCamelCase()
    {
        const string Json = """{"edits":[{"path":"README","kind":"delete","search":null,"replace":null,"content":null}],"notes":"n","missingContext":"Which file?"}""";

        var parsed = LlmOutputParser.Parse<ImplementerOutput>(Json, LlmOutputSchemas.For<ImplementerOutput>());

        Assert.True(parsed.IsSuccess);
        Assert.Equal(EditKind.Delete, Assert.Single(parsed.Value.Edits).Kind);
        Assert.Equal("Which file?", parsed.Value.MissingContext);
        Assert.Equal(Json, JsonSerializer.Serialize(parsed.Value, LlmJson.Options));
    }

    [Fact]
    public void NullableMembersMustStillBeStated()
    {
        var result = LlmOutputParser.Parse<PlannerOutput>(
            """{"plan":"p","steps":["s"],"filesToRead":[],"filesToChange":["README"]}""", LlmOutputSchemas.For<PlannerOutput>());

        Assert.False(result.IsSuccess);
        Assert.Equal("$.missingContext", result.Violation!.Path);
    }
}
