using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Tests.Http;

public class ConcurrencyHttpTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static DefaultHttpContext Http()
    {
        var services = new ServiceCollection().AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingIfMatchIsPreconditionRequired(string? header)
    {
        var result = IfMatchHeader.Parse(header);

        Assert.Equal(ConcurrencyErrors.PreconditionRequired, result.Error);
        Assert.Equal(428, result.Error.ToStatusCode());
    }

    [Theory]
    [InlineData("\"7\"", 7L)]
    [InlineData("\"0\"", 0L)]
    [InlineData("  \"12\"  ", 12L)]
    [InlineData("\"9223372036854775807\"", long.MaxValue)]
    public void ValidStrongTagParsesToTheVersion(string header, long expected)
    {
        var result = IfMatchHeader.Parse(header);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value);
    }

    [Theory]
    [InlineData("W/\"7\"")]
    [InlineData("\"7\", \"8\"")]
    [InlineData("*")]
    [InlineData("7")]
    [InlineData("\"abc\"")]
    [InlineData("\"-1\"")]
    [InlineData("\"+1\"")]
    [InlineData("\"1.5\"")]
    [InlineData("\"\"")]
    [InlineData("\"9223372036854775808\"")]
    [InlineData("\"7")]
    public void MalformedIfMatchIsAValidationError(string header)
    {
        var result = IfMatchHeader.Parse(header);

        Assert.Equal(ProblemResponses.ValidationCode, result.Error.Code);
        Assert.Equal(400, result.Error.ToStatusCode());
    }

    [Fact]
    public void TryParseReturnsTheVersionOnSuccess()
    {
        Assert.True(IfMatchHeader.TryParse("\"3\"", Http(), out var version, out _));
        Assert.Equal(3, version);
    }

    [Fact]
    public void TryParseAnswers428WithTheConcurrencyCodeWhenMissing()
    {
        Assert.False(IfMatchHeader.TryParse(null, Http(), out _, out var problem));

        var result = Assert.IsType<ProblemObjectResult>(problem);
        var body = Assert.IsAssignableFrom<ApiProblem>(result.Value);
        Assert.Equal(428, result.StatusCode);
        Assert.Equal("Concurrency.PreconditionRequired", body.Code);
        Assert.Contains(ProblemContentType.Value, result.ContentTypes);
    }

    [Fact]
    public void TryParseAnswers400WithErrorsForIfMatchWhenMalformed()
    {
        Assert.False(IfMatchHeader.TryParse("W/\"3\"", Http(), out _, out var problem));

        var result = Assert.IsType<ProblemObjectResult>(problem);
        var body = Assert.IsType<ValidationApiProblem>(result.Value);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("Validation.Failed", body.Code);
        Assert.Contains("If-Match", body.Errors.Keys);
    }

    [Fact]
    public void FormatProducesTheTextParseAccepts()
    {
        Assert.Equal("\"42\"", IfMatchHeader.Format(42));
        Assert.Equal(42, IfMatchHeader.Parse(IfMatchHeader.Format(42)).Value);
    }

    [Theory]
    [InlineData("Concurrency.PreconditionFailed", ErrorType.PreconditionFailed, 412)]
    [InlineData("Concurrency.PreconditionRequired", ErrorType.PreconditionRequired, 428)]
    [InlineData("Concurrency.Conflict", ErrorType.Conflict, 409)]
    public void ConcurrencyErrorsMapToTheDocumentedStatus(string code, ErrorType type, int status)
    {
        Assert.Equal(status, new DomainError(code, "d", type).ToStatusCode());
    }

    [Fact]
    public void ConcurrencyErrorCatalogMapsTo412428And409()
    {
        Assert.Equal(412, ConcurrencyErrors.PreconditionFailed.ToStatusCode());
        Assert.Equal(428, ConcurrencyErrors.PreconditionRequired.ToStatusCode());
        Assert.Equal(409, ConcurrencyErrors.Conflict.ToStatusCode());
    }

    [Fact]
    public void ConcurrencyProblemsCarryTheirCodeAndProblemJson()
    {
        var result = ConcurrencyErrors.PreconditionFailed.ToProblem(Http());

        var body = Assert.IsAssignableFrom<ApiProblem>(result.Value);
        Assert.Equal(412, result.StatusCode);
        Assert.Equal("Concurrency.PreconditionFailed", body.Code);
        Assert.Contains(ProblemContentType.Value, result.ContentTypes);
    }

    [Fact]
    public void ValidationFactoryReturnsTheContractShape()
    {
        var modelState = new ModelStateDictionary();
        modelState.AddModelError("Title", "The field Title must be a string with a minimum length of 1.");
        modelState.AddModelError("$.position", string.Empty);
        modelState.AddModelError(string.Empty, string.Empty);
        var context = new ActionContext(Http(), new Microsoft.AspNetCore.Routing.RouteData(),
            new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor(), modelState);

        var result = Assert.IsType<ProblemObjectResult>(ValidationProblemFactory.Create(context));

        var body = Assert.IsType<ValidationApiProblem>(result.Value);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal(400, body.Status);
        Assert.Equal("Validation.Failed", body.Code);
        Assert.False(string.IsNullOrEmpty(body.TraceId));
        Assert.Contains(ProblemContentType.Value, result.ContentTypes);
        Assert.Equal("The field Title must be a string with a minimum length of 1.", Assert.Single(body.Errors["title"]));
        Assert.Single(body.Errors["position"]);
        Assert.Single(body.Errors["body"]);
        Assert.DoesNotContain("Title", body.Errors.Keys);
    }

    [Theory]
    [InlineData("Title", "title")]
    [InlineData("$.title", "title")]
    [InlineData("X-Requested-With", "xRequestedWith")]
    [InlineData("$.Items[0].Name", "items[0].name")]
    [InlineData("$", "body")]
    [InlineData("", "body")]
    public void ValidationFieldNamesAreCamelCased(string key, string expected)
    {
        Assert.Equal(expected, ValidationProblemFactory.FieldName(key));
    }

    [Fact]
    public void ValidationFactoryWithoutEntriesStillReportsAnError()
    {
        var context = new ActionContext(Http(), new Microsoft.AspNetCore.Routing.RouteData(),
            new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor(), new ModelStateDictionary());

        var result = Assert.IsType<ProblemObjectResult>(ValidationProblemFactory.Create(context));

        Assert.Contains("body", Assert.IsType<ValidationApiProblem>(result.Value).Errors.Keys);
    }

    [Fact]
    public void UpdateTaskPatchDistinguishesAbsentFromNull()
    {
        var absent = JsonSerializer.Deserialize<UpdateTaskRequest>("{}", Json)!;
        var nulls = JsonSerializer.Deserialize<UpdateTaskRequest>("{\"title\":null,\"description\":null,\"position\":null}", Json)!;
        var values = JsonSerializer.Deserialize<UpdateTaskRequest>("{\"title\":\"T\",\"description\":\"D\",\"position\":2.5}", Json)!;

        Assert.False(absent.HasAnyField);
        Assert.True(nulls.HasTitle && nulls.HasDescription && nulls.HasPosition);
        Assert.Null(nulls.Title);
        Assert.True(values.HasTitle && values.HasDescription && values.HasPosition);
        Assert.Equal("T", values.Title);
        Assert.Equal("D", values.Description);
        Assert.Equal(2.5, values.Position);
    }

    [Fact]
    public void UpdateTaskPatchTracksEachFieldOnItsOwn()
    {
        var onlyDescription = JsonSerializer.Deserialize<UpdateTaskRequest>("{\"description\":\"x\"}", Json)!;

        Assert.False(onlyDescription.HasTitle);
        Assert.True(onlyDescription.HasDescription);
        Assert.False(onlyDescription.HasPosition);
        Assert.True(onlyDescription.HasAnyField);
    }

    [Fact]
    public void UpdateTaskPresenceFlagsStayOutOfTheWireFormat()
    {
        var json = JsonSerializer.Serialize(new UpdateTaskRequest { Title = "T" }, Json);

        Assert.DoesNotContain("has", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"title\":\"T\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void MoveTaskRequestReadsAnOptionalScore()
    {
        var move = JsonSerializer.Deserialize<MoveTaskRequest>("{\"to\":\"ToDo\",\"score\":5}", Json)!;
        var plain = JsonSerializer.Deserialize<MoveTaskRequest>("{\"to\":\"Doing\"}", Json)!;

        Assert.Equal(5, move.Score);
        Assert.Null(plain.Score);
    }

    [Fact]
    public void PositionAbsentStaysAbsentAndFiniteValuesConvert()
    {
        Assert.Null(PositionValue.Parse(null).Value);
        Assert.Equal(1.5m, PositionValue.Parse(1.5).Value);
        Assert.Equal(-3m, PositionValue.Parse(-3).Value);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(1e30)]
    [InlineData(-1e30)]
    [InlineData(double.MaxValue)]
    public void PositionNaNInfinityAndOutOfRangeAreValidationErrors(double position)
    {
        var result = PositionValue.Parse(position);

        Assert.Equal(ProblemResponses.ValidationCode, result.Error.Code);
        Assert.Equal(400, result.Error.ToStatusCode());
        var problem = Assert.IsType<ValidationApiProblem>(result.Error.ToProblem(Http(), PositionValue.Field).Value);
        Assert.Contains("position", problem.Errors.Keys);
    }
}
