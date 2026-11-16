using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity;

namespace TaskPilot.Api.Tests.Http;

public class ResultMappingTests
{
    private static DefaultHttpContext Http()
    {
        var services = new ServiceCollection().AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    [Theory]
    [InlineData("Identity.InvalidCredentials", ErrorType.Forbidden, 401)]
    [InlineData("Identity.TokenNotFound", ErrorType.NotFound, 401)]
    [InlineData("Identity.TokenExpired", ErrorType.Forbidden, 401)]
    [InlineData("Identity.TokenRevoked", ErrorType.Forbidden, 401)]
    [InlineData("Identity.UserInactive", ErrorType.Forbidden, 401)]
    [InlineData("Auth.RefreshTokenMissing", ErrorType.Forbidden, 401)]
    [InlineData("Identity.EmailInvalid", ErrorType.Validation, 400)]
    [InlineData("Common.NotFound", ErrorType.NotFound, 404)]
    [InlineData("Identity.EmailTaken", ErrorType.Conflict, 409)]
    [InlineData("Tasks.NotCommentAuthor", ErrorType.Forbidden, 403)]
    [InlineData("Common.NullValue", ErrorType.Failure, 500)]
    public void MapsCodeAndKindToTheDocumentedStatus(string code, ErrorType type, int status)
    {
        Assert.Equal(status, new DomainError(code, "d", type).ToStatusCode());
    }

    [Fact]
    public void ProblemCarriesCodeTraceIdAndProblemJsonContentType()
    {
        var result = IdentityErrors.TokenRevoked.ToProblem(Http());

        var problem = Assert.IsAssignableFrom<ApiProblem>(result.Value);
        Assert.Equal(401, result.StatusCode);
        Assert.Equal("Identity.TokenRevoked", problem.Code);
        Assert.False(string.IsNullOrEmpty(problem.TraceId));
        Assert.Contains(ProblemContentType.Value, result.ContentTypes);
    }

    [Fact]
    public void ValidationProblemNamesTheFieldInErrors()
    {
        var result = IdentityErrors.EmailInvalid.ToProblem(Http(), "email");

        var problem = Assert.IsType<ValidationApiProblem>(result.Value);
        Assert.Contains("email", problem.Errors.Keys);
    }

    [Fact]
    public void ServerErrorsNeverLeakTheDomainCode()
    {
        var result = DomainError.NullValue.ToProblem(Http());

        var problem = Assert.IsAssignableFrom<ApiProblem>(result.Value);
        Assert.Equal(500, result.StatusCode);
        Assert.Equal("Common.Unexpected", problem.Code);
        Assert.DoesNotContain("NullValue", problem.Title + problem.Detail);
    }

    [Fact]
    public void RequestedWithMarkerIsRequiredExactly()
    {
        Assert.Null(RequestedWithHeader.Reject(Http(), "TaskPilot"));
        Assert.Equal(400, RequestedWithHeader.Reject(Http(), null)!.StatusCode);
        Assert.Equal(400, RequestedWithHeader.Reject(Http(), "taskpilot")!.StatusCode);
        // Always problem+json, whatever the client's Accept or the action's [Produces] say (task 3.1 e2e finding 1).
        Assert.IsType<ProblemObjectResult>(RequestedWithHeader.Reject(Http(), null));
    }

    [Fact]
    public void RefreshCookieIsHttpOnlyStrictScopedAndExpiresWithTheToken()
    {
        var context = Http();
        var now = DateTimeOffset.UtcNow;

        RefreshCookie.Append(context.Response, "abc", now.AddDays(7), now, secure: true);

        var header = context.Response.Headers.SetCookie.ToString();
        Assert.StartsWith("tp_refresh=abc", header, StringComparison.Ordinal);
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure;", header + ";", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=604800", header, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ClearedCookieExpiresImmediatelyAndDevelopmentIsNotSecure()
    {
        var context = Http();

        RefreshCookie.Clear(context.Response, secure: false);

        var header = context.Response.Headers.SetCookie.ToString();
        Assert.Contains("max-age=0", header, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("; secure", header, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProblemIsWrittenAsProblemJsonEvenWhenTheClientAcceptsOnlyJson()
    {
        var context = Http();
        context.Request.Headers.Accept = "application/json";
        context.Response.Body = new MemoryStream();

        var result = IdentityErrors.TokenRevoked.ToProblem(context);
        await result.ExecuteResultAsync(new Microsoft.AspNetCore.Mvc.ActionContext { HttpContext = context });

        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }
}
