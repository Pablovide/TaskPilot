using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runs;

public sealed class ChangeProposalTests
{
    [Fact]
    public void CreateKeepsAllFields()
    {
        var result = ChangeProposal.Create("plan", "notes", "diff", "summary", RunTestData.Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("plan", result.Value.Plan);
        Assert.Equal("notes", result.Value.DesignNotes);
        Assert.Equal("diff", result.Value.Patch);
        Assert.Equal("summary", result.Value.TestSummary);
        Assert.Equal(RunTestData.Now, result.Value.CreatedAt);
    }

    [Fact]
    public void CreateAllowsMissingNotesAndSummary()
    {
        var result = ChangeProposal.Create("plan", null, "diff", null, RunTestData.Now);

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
        var result = ChangeProposal.Create(plan, "notes", patch, "summary", RunTestData.Now);

        Assert.Equal(AgentErrors.ProposalInvalid, result.Error);
    }
}
