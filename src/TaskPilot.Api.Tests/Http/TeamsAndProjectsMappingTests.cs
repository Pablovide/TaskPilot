using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams.Queries;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Api.Tests.Http;

/// <summary>Task 3.2 WS2: the status, code and field of every team and project error, and the read-model to DTO mappings.</summary>
public class TeamsAndProjectsMappingTests
{
    private static DefaultHttpContext Http()
    {
        var services = new ServiceCollection().AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    public static TheoryData<DomainError, int, string> Errors => new()
    {
        { IdentityErrors.TeamNameTaken, 409, "Identity.TeamNameTaken" },
        { IdentityErrors.TeamNameInvalid, 400, "Identity.TeamNameInvalid" },
        { IdentityErrors.MemberAlreadyInTeam, 409, "Identity.MemberAlreadyInTeam" },
        { IdentityErrors.MemberNotInTeam, 404, "Identity.MemberNotInTeam" },
        { IdentityErrors.UserNotFound, 404, "Identity.UserNotFound" },
        { AuthErrors.TeamNotFound, 404, "Common.NotFound" },
        { ProjectErrors.NotFound, 404, "Projects.NotFound" },
        { ProjectErrors.KeyTaken, 409, "Projects.KeyTaken" },
        { ProjectErrors.KeyInvalid, 400, "Projects.KeyInvalid" },
        { ProjectErrors.NameInvalid, 400, "Projects.NameInvalid" },
        { ProjectErrors.DescriptionTooLong, 400, "Projects.DescriptionTooLong" },
        { ProjectErrors.Archived, 409, "Projects.Archived" },
        { ProjectErrors.NotArchived, 409, "Projects.NotArchived" },
        { ProjectErrors.AccessAlreadyGranted, 409, "Projects.AccessAlreadyGranted" },
        { ProjectErrors.AccessNotFound, 404, "Projects.AccessNotFound" },
        { ProjectErrors.NotAdmin, 403, "Projects.NotAdmin" },
        { ProjectErrors.CursorInvalid, 400, "Projects.CursorInvalid" },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public void EveryTeamAndProjectErrorMapsToItsDocumentedStatusAndCode(DomainError error, int status, string code)
    {
        var result = error.ToProblem(Http(), ProjectErrorFields.For(error));

        var problem = Assert.IsAssignableFrom<ApiProblem>(result.Value);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(code, problem.Code);
    }

    [Theory]
    [InlineData("Projects.NameInvalid", "name")]
    [InlineData("Identity.TeamNameInvalid", "name")]
    [InlineData("Projects.KeyInvalid", "key")]
    [InlineData("Projects.DescriptionTooLong", "description")]
    [InlineData("Projects.CursorInvalid", "cursor")]
    [InlineData("Projects.KeyTaken", null)]
    public void ValidationErrorsNameTheirRequestField(string code, string? field) =>
        Assert.Equal(field, ProjectErrorFields.For(new DomainError(code, "d")));

    [Fact]
    public void AValidationFailureCarriesErrorsForTheField()
    {
        var result = ProjectErrors.KeyInvalid.ToProblem(Http(), ProjectErrorFields.For(ProjectErrors.KeyInvalid));

        var problem = Assert.IsType<ValidationApiProblem>(result.Value);
        Assert.True(problem.Errors.ContainsKey("key"));
    }

    [Fact]
    public void ToFieldResultMapsSuccessAndFailure()
    {
        var ok = Result.Success(1).ToFieldResult(Http(), v => new OkObjectResult(v));
        var failed = Result.Failure<int>(ProjectErrors.NameInvalid).ToFieldResult(Http(), v => new OkObjectResult(v));

        Assert.IsType<OkObjectResult>(ok);
        Assert.Equal(400, Assert.IsType<ObjectResult>(failed, exactMatch: false).StatusCode);
    }

    [Fact]
    public void MapsTeamReadModelsToTheContractDto()
    {
        var joined = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var user = Guid.NewGuid();
        var team = new TeamReadModel(Guid.NewGuid(), "Core", [new TeamMemberReadModel(user, joined)]);

        var dto = team.ToTeamDto();

        Assert.Equal(team.Id, dto.Id);
        Assert.Equal("Core", dto.Name);
        var member = Assert.Single(dto.Members);
        Assert.Equal(user, member.UserId);
        Assert.Equal(joined, member.JoinedAt);
    }

    [Fact]
    public void MapsAccessAndMemberReadModels()
    {
        var grantedAt = DateTimeOffset.UnixEpoch;
        var access = new ProjectAccessReadModel(Guid.NewGuid(), Guid.NewGuid(), grantedAt).ToProjectAccessDto();
        var member = new ProjectMemberReadModel(Guid.NewGuid(), "Grace", false).ToProjectMember();

        Assert.Equal(grantedAt, access.GrantedAt);
        Assert.NotEqual(Guid.Empty, access.TeamId);
        Assert.NotEqual(Guid.Empty, access.GrantedBy);
        Assert.Equal("Grace", member.DisplayName);
        Assert.False(member.IsActive);
    }

    [Fact]
    public void MapsAProjectReadModelWithItsDerivedFields()
    {
        var read = new ProjectReadModel(Guid.NewGuid(), "TaskPilot", "TP", "d", DateTimeOffset.UnixEpoch, true, false, Role.Admin, 3, 2, 5, null);

        var dto = read.ToProjectDto();

        Assert.Equal("TP", dto.Key);
        Assert.True(dto.Archived);
        Assert.Equal(3, dto.MemberCount);
        Assert.Equal(5, dto.TotalTaskCount);
        Assert.Equal(Role.Admin, dto.Role);
    }
}
