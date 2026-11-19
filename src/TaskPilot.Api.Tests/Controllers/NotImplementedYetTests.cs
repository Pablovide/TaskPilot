using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Controllers;
using TaskPilot.Api.Http;

namespace TaskPilot.Api.Tests.Controllers;

public sealed class NotImplementedYetTests
{
    [Fact]
    public void StubAnswersA501ProblemThatIsAlwaysProblemJson()
    {
        var controller = new StubController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

        var result = controller.Stub();

        var problem = Assert.IsType<ProblemObjectResult>(result);
        Assert.Equal(StatusCodes.Status501NotImplemented, problem.StatusCode);
        Assert.Equal("Common.NotImplemented", ((TaskPilot.Api.Contracts.Common.ApiProblem)problem.Value!).Code);
    }

    private sealed class StubController : ApiControllerBase
    {
        public ObjectResult Stub() => NotImplementedYet();
    }
}
