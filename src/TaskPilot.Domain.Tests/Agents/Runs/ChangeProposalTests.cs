using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class ChangeProposalTests
{
    private const string Edits = """[{"path":"README","kind":"modify"}]""";

    [Fact]
    public void CreateKeepsAllFields()
    {
        var result = ChangeProposal.Create("plan", "notes", "diff", "summary", Edits, Commit, Branch, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("plan", result.Value.Plan);
        Assert.Equal("notes", result.Value.DesignNotes);
        Assert.Equal("diff", result.Value.Patch);
        Assert.Equal("summary", result.Value.TestSummary);
        Assert.Equal(Edits, result.Value.EditsJson);
        Assert.Equal(Commit, result.Value.BaseCommit);
        Assert.Equal(Branch, result.Value.Branch);
        Assert.Equal(Now, result.Value.CreatedAt);
    }

    [Fact]
    public void CreateAllowsMissingNotesAndSummary()
    {
        var result = ChangeProposal.Create("plan", null, "diff", null, Edits, Commit, Branch, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.DesignNotes);
        Assert.Equal(string.Empty, result.Value.TestSummary);
    }

    [Theory]
    [InlineData(null, "diff")]
    [InlineData(" ", "diff")]
    [InlineData("plan", null)]
    [InlineData("plan", "")]
    public void CreateFailsWithoutPlanOrPatch(string? plan, string? patch)
    {
        var result = ChangeProposal.Create(plan, "notes", patch, "summary", Edits, Commit, Branch, Now);

        Assert.Equal(AgentErrors.ProposalInvalid, result.Error);
    }

    [Fact]
    public void CreateNormalisesTheBaseCommitToLowercase()
    {
        var result = ChangeProposal.Create("plan", "", "diff", "", Edits, Commit.ToUpperInvariant(), Branch, Now);

        Assert.Equal(Commit, result.Value.BaseCommit);
    }

    [Fact]
    public void TestsNotExecutedIsTheFixedP7Text()
    {
        Assert.Equal("Tests not executed (container test execution is a later feature)", ChangeProposal.TestsNotExecuted);
    }
}
