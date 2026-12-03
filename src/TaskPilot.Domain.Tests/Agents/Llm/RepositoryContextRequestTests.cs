using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Tests.Agents.Llm;

public sealed class RepositoryContextRequestTests
{
    private static readonly ProjectId Project = ProjectId.New();

    [Fact]
    public void CreateKeepsTheValuesAndNormalisesHintSeparators()
    {
        var result = RepositoryContextRequest.Create(Project, "feature/x", "login form", 2000, ["src\\app", "README.md"]);

        Assert.True(result.IsSuccess);
        Assert.Equal(Project, result.Value.ProjectId);
        Assert.Equal("feature/x", result.Value.Branch!.Value);
        Assert.Equal("login form", result.Value.Query);
        Assert.Equal(2000, result.Value.TokenBudget);
        Assert.Equal(["src/app", "README.md"], result.Value.PathHints);
    }

    [Fact]
    public void BranchAndHintsAreOptional()
    {
        var result = RepositoryContextRequest.Create(Project, null, "query", RepositoryContextRequest.MaxTokenBudget);

        Assert.Null(result.Value.Branch);
        Assert.Empty(result.Value.PathHints);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData("", 10)]
    [InlineData("   ", 10)]
    [InlineData("query", 0)]
    [InlineData("query", -1)]
    [InlineData("query", RepositoryContextRequest.MaxTokenBudget + 1)]
    public void CreateRejectsAnEmptyQueryOrABudgetOutOfRange(string? query, int budget)
    {
        var result = RepositoryContextRequest.Create(Project, null, query, budget);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
    }

    [Fact]
    public void CreateRejectsAnEmptyProjectId()
    {
        var result = RepositoryContextRequest.Create(default, null, "query", 10);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a..b")]
    [InlineData("-x")]
    public void CreateRejectsAnInvalidBranch(string branch)
    {
        var result = RepositoryContextRequest.Create(Project, branch, "query", 10);

        Assert.Equal(CommonErrors.BranchNameInvalid, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("/etc/passwd")]
    [InlineData("\\\\server\\share")]
    [InlineData("C:\\Windows")]
    [InlineData("c:relative")]
    [InlineData("..")]
    [InlineData("../secret")]
    [InlineData("src/../../secret")]
    [InlineData("src\\..\\secret")]
    [InlineData("src/\0x")]
    public void CreateRejectsAHintThatIsNotASafeRelativePath(string? hint)
    {
        var result = RepositoryContextRequest.Create(Project, null, "query", 10, [hint!]);

        Assert.Equal(LlmErrors.InvalidRequest, result.Error);
    }

    [Fact]
    public void DotsInsideASegmentAreNotParentSegments()
    {
        Assert.True(RepositoryContextRequest.Create(Project, null, "query", 10, ["a..b/c...d"]).IsSuccess);
    }

    [Fact]
    public void CreateRejectsTooManyHints()
    {
        var hints = Enumerable.Repeat("a", RepositoryContextRequest.MaxPathHints + 1).ToList();

        Assert.True(RepositoryContextRequest.Create(Project, null, "query", 10, hints).IsFailure);
        Assert.True(RepositoryContextRequest.Create(Project, null, "query", 10, hints.Skip(1).ToList()).IsSuccess);
    }

    [Fact]
    public void LaterChangesToTheCallersListDoNotReachTheRequest()
    {
        var hints = new List<string> { "src" };
        var request = RepositoryContextRequest.Create(Project, null, "query", 10, hints).Value;

        hints.Add("../secret");

        Assert.Equal(["src"], request.PathHints);
    }
}
