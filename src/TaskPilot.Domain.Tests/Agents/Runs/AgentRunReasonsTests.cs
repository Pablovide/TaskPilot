using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>3.6 C4: the sanitized reasons are fixed texts shared by runtime, docs, UI and E2E.</summary>
public sealed class AgentRunReasonsTests
{
    [Theory]
    [InlineData(AgentRunReasons.InvalidOutput, "The model output was invalid after 3 attempts.")]
    [InlineData(AgentRunReasons.ProviderUnavailable, "The AI provider is unavailable.")]
    [InlineData(AgentRunReasons.RateLimited, "The AI provider rate limited the run.")]
    [InlineData(AgentRunReasons.ModelNotAvailable, "The configured model is not available.")]
    [InlineData(AgentRunReasons.ContextTooLarge, "The request is too large for the model context window.")]
    [InlineData(AgentRunReasons.ProviderCannotRun, "The AI provider cannot run this request.")]
    [InlineData(AgentRunReasons.AuthenticationFailed, "The AI provider rejected the credential.")]
    [InlineData(AgentRunReasons.ProviderNotInstalled, "The AI provider is not installed on this server.")]
    [InlineData(AgentRunReasons.BudgetExceeded, "The call reached the maximum USD per call.")]
    [InlineData(AgentRunReasons.TokenBudgetExceeded, "The run would exceed its token budget.")]
    [InlineData(AgentRunReasons.TimedOut, "The run timed out.")]
    [InlineData(AgentRunReasons.ProviderTimeout, "The AI provider did not answer in time.")]
    [InlineData(AgentRunReasons.NoProviderConfigured, "No AI provider is configured.")]
    [InlineData(AgentRunReasons.TaskNotInBacklog, "Task left Backlog.")]
    [InlineData(AgentRunReasons.TaskBlocked, "Task is blocked.")]
    [InlineData(AgentRunReasons.ProjectArchived, "The project is archived.")]
    [InlineData(AgentRunReasons.PipelineNotAvailable, "Pipeline arrives with task 3.8.")]
    [InlineData(AgentRunReasons.WorkerInterrupted, "Worker interrupted too many times.")]
    [InlineData(AgentRunReasons.Unexpected, "The run failed unexpectedly.")]
    [InlineData(AgentRunReasons.MissingContext, "The agent needs more context from a human.")]
    [InlineData(AgentRunReasons.RepositoryNotSynced, "The repository is not synced.")]
    [InlineData(AgentRunReasons.TaskNotWorkable, "Task is not in ToDo or Doing.")]
    [InlineData(AgentRunReasons.TaskNotAssignedToAgent, "Task is no longer assigned to the agent.")]
    public void EveryReasonHasTheContractText(string actual, string expected)
    {
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReasonsAreDistinctAndFitTheFailureReasonColumn()
    {
        var reasons = typeof(AgentRunReasons).GetFields()
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.Equal(23, reasons.Count);
        Assert.Equal(reasons.Count, reasons.Distinct(StringComparer.Ordinal).Count());
        Assert.All(reasons, r => Assert.InRange(r.Length, 1, 2000));
    }
}
