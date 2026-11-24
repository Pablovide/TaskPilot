using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;

namespace TaskPilot.Domain.Tests.Agents.Llm.Schemas;

public sealed class LlmSchemaValidatorTests
{
    private const string Schema = """
        {
          "type": "object",
          "properties": {
            "name": { "type": "string" },
            "kind": { "type": "string", "enum": ["a", "b"] },
            "count": { "type": "integer" },
            "note": { "type": ["string", "null"] },
            "tags": { "type": "array", "items": { "type": "string" } },
            "inner": {
              "type": "object",
              "properties": { "flag": { "type": "boolean" } },
              "required": ["flag"],
              "additionalProperties": false
            }
          },
          "required": ["name", "kind", "count", "note", "tags", "inner"],
          "additionalProperties": false
        }
        """;

    private const string Valid = """{"name":"n","kind":"a","count":2,"note":null,"tags":["x"],"inner":{"flag":true}}""";

    private static LlmSchemaViolation? Check(string json)
    {
        using var document = JsonDocument.Parse(json);

        return LlmSchemaValidator.Validate(Schema, document.RootElement);
    }

    [Fact]
    public void ValidInstancePasses() => Assert.Null(Check(Valid));

    [Fact]
    public void MissingRequiredPropertyIsReportedWithItsPath()
    {
        var violation = Check("""{"name":"n","kind":"a","count":2,"note":null,"inner":{"flag":true}}""");

        Assert.Equal("$.tags", violation!.Path);
    }

    [Fact]
    public void InvalidEnumValueIsRefusedWithoutEchoingIt()
    {
        var violation = Check(Valid.Replace("\"kind\":\"a\"", "\"kind\":\"zzz\"", StringComparison.Ordinal));

        Assert.Equal("$.kind", violation!.Path);
        Assert.DoesNotContain("zzz", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedObjectViolationsCarryTheFullPath()
    {
        Assert.Equal("$.inner.flag", Check(Valid.Replace("\"flag\":true", "\"flag\":\"yes\"", StringComparison.Ordinal))!.Path);
        Assert.Equal("$.inner.flag", Check(Valid.Replace("\"flag\":true", string.Empty, StringComparison.Ordinal))!.Path);
        Assert.Equal("$.inner.extra", Check(Valid.Replace("\"flag\":true", "\"flag\":true,\"extra\":1", StringComparison.Ordinal))!.Path);
    }

    [Fact]
    public void ArrayItemsAreCheckedByIndex()
    {
        var violation = Check(Valid.Replace("[\"x\"]", "[\"x\",\"y\",3]", StringComparison.Ordinal));

        Assert.Equal("$.tags[2]", violation!.Path);
    }

    [Fact]
    public void NullIsAcceptedOnlyWhereTheTypeAllowsIt()
    {
        Assert.Null(Check(Valid));
        Assert.Equal("$.name", Check(Valid.Replace("\"name\":\"n\"", "\"name\":null", StringComparison.Ordinal))!.Path);
        Assert.Null(Check(Valid.Replace("\"note\":null", "\"note\":\"text\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void ExtraPropertyIsRefused()
    {
        var violation = Check(Valid[..^1] + ",\"surprise\":1}");

        Assert.Equal("$.surprise", violation!.Path);
    }

    [Theory]
    [InlineData("\"count\":2", "\"count\":\"2\"")]
    [InlineData("\"count\":2", "\"count\":2.5")]
    [InlineData("\"name\":\"n\"", "\"name\":5")]
    [InlineData("\"tags\":[\"x\"]", "\"tags\":\"x\"")]
    [InlineData("\"inner\":{\"flag\":true}", "\"inner\":[]")]
    public void WrongTypeIsRefused(string from, string to)
    {
        Assert.NotNull(Check(Valid.Replace(from, to, StringComparison.Ordinal)));
    }

    [Fact]
    public void IntegerWithAZeroFractionIsAnInteger()
    {
        Assert.Null(Check(Valid.Replace("\"count\":2", "\"count\":2.0", StringComparison.Ordinal)));
    }

    [Fact]
    public void RootOfTheWrongTypeIsRefused()
    {
        Assert.Equal("$", Check("[]")!.Path);
    }

    [Fact]
    public void NumericEnumMatchesByValue()
    {
        const string scoreSchema = """{"type":"integer","enum":[1,2,3,5,8,13]}""";
        using var five = JsonDocument.Parse("5");
        using var four = JsonDocument.Parse("4");

        Assert.Null(LlmSchemaValidator.Validate(scoreSchema, five.RootElement));
        Assert.NotNull(LlmSchemaValidator.Validate(scoreSchema, four.RootElement));
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        using var document = JsonDocument.Parse("{}");

        Assert.Throws<ArgumentNullException>(() => LlmSchemaValidator.Validate((LlmOutputSchema)null!, document.RootElement));
        Assert.Throws<ArgumentException>(() => LlmSchemaValidator.Validate(" ", document.RootElement));
    }
}
