using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectRepositoryErrorsTests
{
    [Fact]
    public void RepositoryUrlSchemeNotAllowedIsAValidationError() =>
        AssertError(ProjectErrors.RepositoryUrlSchemeNotAllowed, "Projects.RepositoryUrlSchemeNotAllowed", ErrorType.Validation);

    [Fact]
    public void RepositoryHostNotAllowedIsAValidationError() =>
        AssertError(ProjectErrors.RepositoryHostNotAllowed, "Projects.RepositoryHostNotAllowed", ErrorType.Validation);

    [Fact]
    public void RepositoryNotSyncedIsAConflict() =>
        AssertError(ProjectErrors.RepositoryNotSynced, "Projects.RepositoryNotSynced", ErrorType.Conflict);

    [Fact]
    public void BranchNotFoundIsANotFoundError() =>
        AssertError(ProjectErrors.BranchNotFound, "Projects.BranchNotFound", ErrorType.NotFound);

    [Fact]
    public void CommitShaInvalidIsAValidationError() =>
        AssertError(ProjectErrors.CommitShaInvalid, "Projects.CommitShaInvalid", ErrorType.Validation);

    private static void AssertError(DomainError error, string code, ErrorType type)
    {
        Assert.Equal(code, error.Code);
        Assert.Equal(type, error.Type);
        Assert.NotEmpty(error.Description);
    }
}
