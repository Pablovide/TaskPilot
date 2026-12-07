using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>3.7 + 3.8 C30: one test per new domain error, pinned to its code and type (the HTTP status of docs/api/conventions.md).</summary>
public sealed class PipelineErrorsTests
{
    [Fact]
    public void AgentHandoverNotAllowedIsA409()
    {
        Assert.Equal("Tasks.AgentHandoverNotAllowed", TaskErrors.AgentHandoverNotAllowed.Code);
        Assert.Equal(ErrorType.Conflict, TaskErrors.AgentHandoverNotAllowed.Type);
    }

    [Fact]
    public void AgentRunActiveIsA409()
    {
        Assert.Equal("Tasks.AgentRunActive", TaskErrors.AgentRunActive.Code);
        Assert.Equal(ErrorType.Conflict, TaskErrors.AgentRunActive.Type);
        Assert.Contains("Cancel the agent run first", TaskErrors.AgentRunActive.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SummaryBodyTooLongIsA400()
    {
        Assert.Equal("Tasks.SummaryBodyTooLong", TaskErrors.SummaryBodyTooLong.Code);
        Assert.Equal(ErrorType.Validation, TaskErrors.SummaryBodyTooLong.Type);
    }

    [Fact]
    public void SummaryOutcomeRequiredIsA400()
    {
        Assert.Equal("Tasks.SummaryOutcomeRequired", TaskErrors.SummaryOutcomeRequired.Code);
        Assert.Equal(ErrorType.Validation, TaskErrors.SummaryOutcomeRequired.Type);
    }

    [Fact]
    public void ProposalNotFoundIsA404()
    {
        Assert.Equal("Agents.ProposalNotFound", AgentErrors.ProposalNotFound.Code);
        Assert.Equal(ErrorType.NotFound, AgentErrors.ProposalNotFound.Type);
    }

    [Fact]
    public void StageCannotAskForContextIsADomainValidationError()
    {
        Assert.Equal("Agents.StageCannotAskForContext", AgentErrors.StageCannotAskForContext.Code);
        Assert.Equal(ErrorType.Validation, AgentErrors.StageCannotAskForContext.Type);
    }

    [Fact]
    public void BaseAlreadyRecordedIsADomainConflict()
    {
        Assert.Equal("Agents.BaseAlreadyRecorded", AgentErrors.BaseAlreadyRecorded.Code);
        Assert.Equal(ErrorType.Conflict, AgentErrors.BaseAlreadyRecorded.Type);
    }
}
