using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 C6: the model of the last call and the prompt template recorded on the run.</summary>
public sealed class AgentRunModelAndTemplateTests
{
    [Fact]
    public void AddUsageWithAModelRecordsIt()
    {
        var run = Running(AgentRunKind.Analyst);

        Ok(run.AddUsage(Usage(3, 4), "  llama3.1:8b ", Now));

        Assert.Equal("llama3.1:8b", run.Model);
        Assert.Equal(7, run.TokenUsage.Total);
    }

    [Fact]
    public void TheLastModelWins()
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.AddUsage(Usage(), "first", Now));

        Ok(run.AddUsage(Usage(), "second", Now));

        Assert.Equal("second", run.Model);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankModelKeepsThePreviousOne(string? model)
    {
        var run = Running(AgentRunKind.Analyst);
        Ok(run.AddUsage(Usage(), "kept", Now));

        Ok(run.AddUsage(Usage(), model, Now));

        Assert.Equal("kept", run.Model);
    }

    [Fact]
    public void TheOldOverloadAddsUsageWithoutAModel()
    {
        var run = Running(AgentRunKind.Analyst);

        Ok(run.AddUsage(Usage(2, 2), Now));

        Assert.Null(run.Model);
        Assert.Equal(4, run.TokenUsage.Total);
    }

    [Fact]
    public void AnOverrunStillRecordsTheModel()
    {
        var run = Running(AgentRunKind.Analyst, 10);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, run.AddUsage(Usage(20, 0), "big", Now).Error);

        Assert.Equal("big", run.Model);
        Assert.Equal(AgentRunStatus.Escalated, run.Status);
    }

    [Fact]
    public void AModelOverTheMaximumLengthIsAProgrammingError()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => run.AddUsage(Usage(), new string('m', AgentRun.ModelMaxLength + 1), Now));
        Ok(run.AddUsage(Usage(), new string('m', AgentRun.ModelMaxLength), Now));
    }

    [Fact]
    public void AddUsageWithAModelOnAQueuedRunFailsAndRecordsNothing()
    {
        var run = Queued(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.NotRunning, run.AddUsage(Usage(), "m", Now).Error);
        Assert.Null(run.Model);
    }

    [Fact]
    public void RecordPromptTemplateStoresTheTrimmedIdWhileRunning()
    {
        var run = Running(AgentRunKind.Analyst);

        Ok(run.RecordPromptTemplate(" analyst.v1 "));

        Assert.Equal("analyst.v1", run.PromptTemplate);
    }

    [Fact]
    public void RecordPromptTemplateOnAQueuedRunFailsWithNotRunning()
    {
        var run = Queued(AgentRunKind.Analyst);

        Assert.Equal(AgentErrors.NotRunning, run.RecordPromptTemplate("analyst.v1").Error);
        Assert.Null(run.PromptTemplate);
    }

    [Fact]
    public void RecordPromptTemplateRejectsBlankOrTooLongIds()
    {
        var run = Running(AgentRunKind.Analyst);

        Assert.ThrowsAny<ArgumentException>(() => run.RecordPromptTemplate(" "));
        Assert.ThrowsAny<ArgumentException>(() => run.RecordPromptTemplate(null!));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => run.RecordPromptTemplate(new string('t', AgentRun.PromptTemplateMaxLength + 1)));
    }
}
