using System.Text;
using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;

namespace TaskPilot.Domain.Tests.Agents.Llm.Schemas;

public sealed class LlmOutputSchemasTests
{
    private const string UpdateVariable = "TASKPILOT_UPDATE_GOLDEN";

    private static string GoldenPath(string name) =>
        Path.Combine(RepoPaths.Root, "docs", "architecture", "ai-schemas", name + ".schema.json");

    public static TheoryData<string> Names() => new(LlmOutputSchemas.ByName.Keys);

    [Fact]
    public void CatalogueHoldsTheSixContractsAndTheProbe()
    {
        Assert.Equal(
            ["analyst-output", "planner-output", "architect-output", "implementer-output", "reviewer-output", "tester-output", "connection-probe-output"],
            LlmOutputSchemas.ByName.Keys);
    }

    [Fact]
    public void ForReturnsTheSameCachedInstance()
    {
        Assert.Same(LlmOutputSchemas.For<AnalystOutput>(), LlmOutputSchemas.For<AnalystOutput>());
        Assert.Equal(typeof(ReviewerOutput), LlmOutputSchemas.For<ReviewerOutput>().OutputType);
        Assert.Same(LlmOutputSchemas.ByName["tester-output"], LlmOutputSchemas.For<TesterOutput>());
    }

    [Fact]
    public void ForRejectsAnUnknownType()
    {
        Assert.Throws<ArgumentException>(() => LlmOutputSchemas.For<string>());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void SchemaMatchesTheGoldenFile(string name)
    {
        var actual = LlmOutputSchemas.ByName[name].JsonSchema + "\n";
        var path = GoldenPath(name);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual, new UTF8Encoding(false));
        }

        Assert.True(File.Exists(path), $"{path} is missing. Run the tests with {UpdateVariable}=1 to write it.");
        var expected = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.True(
            expected == actual,
            $"The schema of {name} changed. If the output record change is intended, regenerate the golden files with "
            + $"{UpdateVariable}=1 dotnet test src/TaskPilot.Domain.Tests --filter LlmOutputSchemasTests and review the diff of docs/architecture/ai-schemas.");
    }

    [Fact]
    public void NoGoldenFileIsOrphaned()
    {
        var files = Directory.GetFiles(Path.GetDirectoryName(GoldenPath("x"))!, "*.schema.json")
            .Select(f => Path.GetFileName(f)[..^".schema.json".Length]);

        Assert.Equal(LlmOutputSchemas.ByName.Keys.Order(), files.Order());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EverySchemaIsAClosedObjectWithEveryPropertyRequired(string name)
    {
        using var document = JsonDocument.Parse(LlmOutputSchemas.ByName[name].JsonSchema);
        var root = document.RootElement;

        Assert.Equal("object", root.GetProperty("type").GetString());
        Assert.Equal(JsonValueKind.False, root.GetProperty("additionalProperties").ValueKind);
        var properties = root.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order();
        var required = root.GetProperty("required").EnumerateArray().Select(r => r.GetString()!).Order();
        Assert.Equal(properties, required);
    }

    [Fact]
    public void ScoreIsAnIntegerEnumAndFlagsAreAnArrayOfNames()
    {
        using var analyst = JsonDocument.Parse(LlmOutputSchemas.For<AnalystOutput>().JsonSchema);
        var score = analyst.RootElement.GetProperty("properties").GetProperty("proposedScore");
        Assert.Equal("integer", score.GetProperty("type").GetString());
        Assert.Equal([1, 2, 3, 5, 8, 13], score.GetProperty("enum").EnumerateArray().Select(v => v.GetInt32()));

        using var reviewer = JsonDocument.Parse(LlmOutputSchemas.For<ReviewerOutput>().JsonSchema);
        var findings = reviewer.RootElement.GetProperty("properties").GetProperty("findings");
        Assert.Equal("array", findings.GetProperty("type").GetString());
        Assert.Equal(["design", "pattern", "other"], findings.GetProperty("items").GetProperty("enum").EnumerateArray().Select(v => v.GetString()));
        Assert.True(findings.GetProperty("uniqueItems").GetBoolean());
    }
}
