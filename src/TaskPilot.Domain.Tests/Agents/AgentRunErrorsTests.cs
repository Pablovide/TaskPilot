using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tests.Agents;

/// <summary>3.6: one test per new error (R10), pinned to the codes and statuses of docs/api/conventions.md.</summary>
public sealed class AgentRunErrorsTests
{
    [Fact]
    public void RunAlreadyActiveIsA409()
    {
        Assert.Equal("Agents.RunAlreadyActive", AgentErrors.RunAlreadyActive.Code);
        Assert.Equal(ErrorType.Conflict, AgentErrors.RunAlreadyActive.Type);
    }

    [Fact]
    public void RunNotActiveIsA409()
    {
        Assert.Equal("Agents.RunNotActive", AgentErrors.RunNotActive.Code);
        Assert.Equal(ErrorType.Conflict, AgentErrors.RunNotActive.Type);
    }

    [Fact]
    public void ProviderNotConfiguredConflictIsThe409CopyWithTheSameCodeAndText()
    {
        var conflict = AgentErrors.ProviderNotConfiguredConflict;

        Assert.Equal(ErrorType.Conflict, conflict.Type);
        Assert.Equal(AgentErrors.ProviderNotConfigured.Code, conflict.Code);
        Assert.Equal(AgentErrors.ProviderNotConfigured.Description, conflict.Description);
        Assert.Equal(ErrorType.NotFound, AgentErrors.ProviderNotConfigured.Type);
        Assert.Same(conflict, AgentErrors.ProviderNotConfiguredConflict);
    }

    [Fact]
    public void RationaleRequiredIsA400()
    {
        Assert.Equal("Refinement.RationaleRequired", RefinementErrors.RationaleRequired.Code);
        Assert.Equal(ErrorType.Validation, RefinementErrors.RationaleRequired.Type);
    }

    [Fact]
    public void AlreadyPromotedIsA409()
    {
        Assert.Equal("Refinement.AlreadyPromoted", RefinementErrors.AlreadyPromoted.Code);
        Assert.Equal(ErrorType.Conflict, RefinementErrors.AlreadyPromoted.Type);
    }
}
