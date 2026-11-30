using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Llm.Schemas;

public sealed class LlmJsonTests
{
    private static readonly Dictionary<string, (Type Type, string Json)> Valid = new()
    {
        ["analyst-output"] = (typeof(AnalystOutput), """{"questions":["Which db?","Which tenant?"],"proposedScore":5,"isReady":false,"rationale":"needs scope"}"""),
        ["planner-output"] = (typeof(PlannerOutput), """{"plan":"1. do it"}"""),
        ["architect-output"] = (typeof(ArchitectOutput), """{"designNotes":"use a port"}"""),
        ["implementer-output"] = (typeof(ImplementerOutput), """{"patch":"--- a\n+++ b"}"""),
        ["reviewer-output"] = (typeof(ReviewerOutput), """{"outcome":"bounce","findings":["design","pattern"],"rationale":"coupling"}"""),
        ["tester-output"] = (typeof(TesterOutput), """{"outcome":"pass","testSummary":"12 passed"}"""),
        ["connection-probe-output"] = (typeof(ConnectionProbeOutput), """{"ok":true}"""),
    };

    public static TheoryData<string> Names() => new(Valid.Keys);

    private static LlmParseResult<T> Parse<T>(string json) => LlmOutputParser.Parse<T>(json, LlmOutputSchemas.For<T>());

    [Fact]
    public void EveryCatalogueEntryHasAValidInstance()
    {
        Assert.Equal(LlmOutputSchemas.ByName.Keys.Order(), Valid.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ValidInstanceRoundTripsThroughTheParserAndTheOptions(string name)
    {
        var (type, json) = Valid[name];
        var parse = typeof(LlmOutputParser).GetMethod(nameof(LlmOutputParser.Parse))!.MakeGenericMethod(type);

        var result = parse.Invoke(null, [json, LlmOutputSchemas.ByName[name]])!;

        Assert.True((bool)result.GetType().GetProperty("IsSuccess")!.GetValue(result)!);
        var value = result.GetType().GetProperty("Value")!.GetValue(result)!;
        var written = JsonSerializer.Serialize(value, type, LlmJson.Options);
        using var expected = JsonDocument.Parse(json);
        Assert.Equal(JsonSerializer.Serialize(expected.RootElement), written);
        using var reparsed = JsonDocument.Parse(written);
        Assert.Null(LlmSchemaValidator.Validate(LlmOutputSchemas.ByName[name], reparsed.RootElement));
    }

    [Fact]
    public void ScoreIsAPlainIntegerAndGoesThroughScoreCreate()
    {
        var output = Parse<AnalystOutput>("""{"questions":[],"proposedScore":8,"isReady":true,"rationale":"r"}""").Value;

        Assert.Equal(Score.Create(8).Value, output.ProposedScore);
        Assert.Contains("\"proposedScore\":8", JsonSerializer.Serialize(output, LlmJson.Options), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("4")]
    [InlineData("0")]
    [InlineData("\"5\"")]
    [InlineData("5.5")]
    [InlineData("null")]
    public void ScoreOutsideTheAllowedValuesIsRefused(string score)
    {
        var result = Parse<AnalystOutput>($$"""{"questions":[],"proposedScore":{{score}},"isReady":true,"rationale":"r"}""");

        Assert.False(result.IsSuccess);
        Assert.StartsWith("$.proposedScore", result.Violation!.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void BindingAloneRefusesAnInvalidScore()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AnalystOutput>(
            """{"questions":[],"proposedScore":4,"isReady":true,"rationale":"r"}""", LlmJson.Options));
    }

    [Fact]
    public void EnumsAreCamelCaseStringsAndIntegersAreRefused()
    {
        Assert.Equal(StageOutcome.Blocked, Parse<TesterOutput>("""{"outcome":"blocked","testSummary":"t"}""").Value.Outcome);
        Assert.False(Parse<TesterOutput>("""{"outcome":"Blocked","testSummary":"t"}""").IsSuccess);
        Assert.False(Parse<TesterOutput>("""{"outcome":2,"testSummary":"t"}""").IsSuccess);
        Assert.Equal("\"blocked\"", JsonSerializer.Serialize(StageOutcome.Blocked, LlmJson.Options));
    }

    [Fact]
    public void FlagsEnumIsAnArrayOfCamelCaseNames()
    {
        Assert.Equal(
            ReviewFindingKinds.Design | ReviewFindingKinds.Other,
            Parse<ReviewerOutput>("""{"outcome":"bounce","findings":["design","other"],"rationale":"r"}""").Value.Findings);
        Assert.Equal(ReviewFindingKinds.None, Parse<ReviewerOutput>("""{"outcome":"pass","findings":[],"rationale":"r"}""").Value.Findings);
        Assert.Equal("[\"design\",\"pattern\"]", JsonSerializer.Serialize(ReviewFindingKinds.Design | ReviewFindingKinds.Pattern, LlmJson.Options));
        Assert.Equal("[]", JsonSerializer.Serialize(ReviewFindingKinds.None, LlmJson.Options));
    }

    [Theory]
    [InlineData("\"design\"")]
    [InlineData("3")]
    [InlineData("[\"Design\"]")]
    [InlineData("[\"design\",\"design\"]")]
    [InlineData("[\"none\"]")]
    [InlineData("[1]")]
    public void FlagsInAnyOtherShapeAreRefused(string findings)
    {
        var result = Parse<ReviewerOutput>($$"""{"outcome":"bounce","findings":{{findings}},"rationale":"r"}""");

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void UnmappedMembersAreRefused()
    {
        var result = Parse<PlannerOutput>("""{"plan":"p","extra":1}""");

        Assert.False(result.IsSuccess);
        Assert.Equal("$", result.Violation!.Path);
        Assert.Equal("an undeclared property is not allowed.", result.Violation.Message);
    }

    [Fact]
    public void BindingAloneRefusesUnmappedMissingNullAndWrongCaseMembers()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlannerOutput>("""{"plan":"p","extra":1}""", LlmJson.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlannerOutput>("{}", LlmJson.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlannerOutput>("""{"plan":null}""", LlmJson.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlannerOutput>("""{"Plan":"p"}""", LlmJson.Options));
    }

    [Theory]
    [InlineData("""{"plan":"p",}""")]
    [InlineData("""{"plan":"p" /* c */}""")]
    [InlineData("""{"plan":"p","plan":"q"}""")]
    [InlineData("""{"plan":"p"} trailing""")]
    [InlineData("""```json {"plan":"p"}```""")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    public void MalformedTextIsRefused(string text)
    {
        var result = Parse<PlannerOutput>(text);

        Assert.False(result.IsSuccess);
        Assert.Equal("$", result.Violation!.Path);
    }

    [Fact]
    public void ViolationNeverEchoesTheModelText()
    {
        var extra = Parse<PlannerOutput>("""{"plan":"SECRET-ECHO","extra":"SECRET-ECHO"}""");
        var broken = Parse<PlannerOutput>("SECRET-ECHO {");

        Assert.DoesNotContain("SECRET", extra.Violation!.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", broken.Violation!.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"plan":"p","sk-live-SECRET0123":1}""")]
    [InlineData("""{"plan":"p","a.sk-live-SECRET0123[0]":{"x":1}}""")]
    public void AnUndeclaredPropertyNameNeverReachesTheViolation(string text)
    {
        var result = Parse<PlannerOutput>(text);

        Assert.Equal("$: an undeclared property is not allowed.", result.Violation!.ToString());
    }

    // The binder fallback: a schema that lets an undeclared property through leaves the refusal to the serializer, whose path names it.
    [Fact]
    public void TheBinderFallbackPathDropsAPropertyNameSentByTheModel()
    {
        var open = LlmOutputSchema.Create(
            """{"type":"object","properties":{"plan":{"type":"string"}}}""", typeof(PlannerOutput)).Value;

        var result = LlmOutputParser.Parse<PlannerOutput>("""{"plan":"p","sk-live-SECRET0123":1}""", open);

        Assert.False(result.IsSuccess);
        Assert.Equal("$", result.Violation!.Path);
        Assert.DoesNotContain("SECRET", result.Violation.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ParserRejectsASchemaOfAnotherTypeAndAFailedValueIsInaccessible()
    {
        Assert.Throws<ArgumentException>(() => LlmOutputParser.Parse<PlannerOutput>("{}", LlmOutputSchemas.For<TesterOutput>()));
        Assert.Throws<InvalidOperationException>(() => Parse<PlannerOutput>("{}").Value);
        Assert.Throws<ArgumentNullException>(() => LlmParseResult.Fail<PlannerOutput>(null!));
    }

    [Fact]
    public void OptionsAreReadOnlyAndStrict()
    {
        Assert.True(LlmJson.Options.IsReadOnly);
        Assert.Equal(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow, LlmJson.Options.UnmappedMemberHandling);
        Assert.True(LlmJson.Options.RespectRequiredConstructorParameters);
        Assert.True(LlmJson.Options.RespectNullableAnnotations);
        Assert.False(LlmJson.Options.AllowTrailingCommas);
    }
}
