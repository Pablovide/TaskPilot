using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>3.6 C8: the value types of the runtime contract (the interfaces are implemented and tested by WS1/WS2).</summary>
public sealed class RuntimeAbstractionsTests
{
    [Fact]
    public void SucceededAndCancelledOutcomesCarryNoReason()
    {
        Assert.Equal(AgentRunOutcomeKind.Succeeded, AgentRunOutcome.Succeeded().Kind);
        Assert.True(AgentRunOutcome.Succeeded().IsSuccess);
        Assert.Null(AgentRunOutcome.Succeeded().Reason);
        Assert.Equal(AgentRunOutcomeKind.Cancelled, AgentRunOutcome.Cancelled().Kind);
        Assert.False(AgentRunOutcome.Cancelled().IsSuccess);
        Assert.Null(AgentRunOutcome.Cancelled().EscalationKind);
    }

    [Fact]
    public void FailedAndEscalatedOutcomesCarryTheirReason()
    {
        var failed = AgentRunOutcome.Failed(AgentRunReasons.TimedOut);
        var escalated = AgentRunOutcome.Escalated(EscalationKind.Blocked, AgentRunReasons.InvalidOutput);

        Assert.Equal((AgentRunOutcomeKind.Failed, AgentRunReasons.TimedOut, (EscalationKind?)null), (failed.Kind, failed.Reason, failed.EscalationKind));
        Assert.Equal(
            (AgentRunOutcomeKind.Escalated, AgentRunReasons.InvalidOutput, (EscalationKind?)EscalationKind.Blocked),
            (escalated.Kind, escalated.Reason, escalated.EscalationKind));
    }

    [Fact]
    public void OutcomesWithoutReasonOrWithAnUnknownKindAreProgrammingErrors()
    {
        Assert.ThrowsAny<ArgumentException>(() => AgentRunOutcome.Failed(" "));
        Assert.ThrowsAny<ArgumentException>(() => AgentRunOutcome.Escalated(EscalationKind.TokenBudget, ""));
        Assert.Throws<ArgumentOutOfRangeException>(() => AgentRunOutcome.Escalated((EscalationKind)99, "x"));
    }

    [Fact]
    public void ASuccessfulCallResultHasAValueAndNoOutcome()
    {
        var result = StructuredCallResult.Success("value", 2);

        Assert.True(result.IsSuccess);
        Assert.Equal("value", result.Value);
        Assert.Equal(2, result.Attempts);
        Assert.Throws<InvalidOperationException>(() => result.Outcome);
    }

    [Fact]
    public void ATerminalCallResultHasAnOutcomeAndNoValue()
    {
        var result = StructuredCallResult.Terminal<string>(AgentRunOutcome.Failed(AgentRunReasons.ProviderUnavailable), 3);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentRunReasons.ProviderUnavailable, result.Outcome.Reason);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void ATerminalCallResultCannotBeASuccessOutcome()
    {
        Assert.Throws<ArgumentException>(() => StructuredCallResult.Terminal<string>(AgentRunOutcome.Succeeded(), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StructuredCallResult.Success("v", 0));
    }

    [Fact]
    public void PromptTemplateIdRendersNameDotVersion()
    {
        var id = PromptTemplateId.Create("analyst", 1);

        Assert.Equal("analyst.v1", id.ToString());
        Assert.Equal(id, PromptTemplateId.Create("analyst", 1));
        Assert.True(id.ToString().Length <= AgentRun.PromptTemplateMaxLength);
    }

    [Theory]
    [InlineData("Analyst")]
    [InlineData("")]
    [InlineData("an alyst")]
    [InlineData("1analyst")]
    public void PromptTemplateIdRejectsInvalidNames(string name)
    {
        Assert.Throws<ArgumentException>(() => PromptTemplateId.Create(name, 1));
    }

    [Fact]
    public void PromptTemplateIdRejectsVersionZero()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PromptTemplateId.Create("analyst", 0));
    }

    [Fact]
    public void TheMemorySectionNameIsReservedForTask37()
    {
        Assert.Equal("memory", PromptSectionNames.Memory);
        Assert.Equal(
            5,
            new[] { PromptSectionNames.Task, PromptSectionNames.Conversation, PromptSectionNames.PreviousRounds, PromptSectionNames.RepositoryContext, PromptSectionNames.Memory }
                .Distinct(StringComparer.Ordinal).Count());
    }
}
