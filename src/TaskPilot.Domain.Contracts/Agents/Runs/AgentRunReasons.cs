namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// The fixed, sanitized failure and escalation reasons of a run (C4), shared by the runtime, the tests, the docs and the UI.
/// A reason never contains model output, prompts, exception messages or secrets.
/// </summary>
public static class AgentRunReasons
{
    /// <summary>Invalid output after the initial call and two retries: <c>Escalate(Blocked, ...)</c>.</summary>
    public const string InvalidOutput = "The model output was invalid after 3 attempts.";

    /// <summary><c>Llm.ProviderUnavailable</c> after two retries: <c>Fail</c>.</summary>
    public const string ProviderUnavailable = "The AI provider is unavailable.";

    /// <summary><c>Llm.RateLimited</c> after two retries: <c>Fail</c>.</summary>
    public const string RateLimited = "The AI provider rate limited the run.";

    /// <summary><c>Llm.ModelNotAvailable</c>: <c>Fail</c> at once.</summary>
    public const string ModelNotAvailable = "The configured model is not available.";

    /// <summary><c>Llm.ContextTooLarge</c>: <c>Fail</c> at once.</summary>
    public const string ContextTooLarge = "The request is too large for the model context window.";

    /// <summary><c>Llm.ProviderNotSupportedYet</c> or <c>Llm.InvalidRequest</c>: <c>Fail</c> at once.</summary>
    public const string ProviderCannotRun = "The AI provider cannot run this request.";
    /// <summary><c>Llm.AuthenticationFailed</c> (ADR 0149): <c>Fail</c> at once; an admin must check the credential.</summary>
    public const string AuthenticationFailed = "The AI provider rejected the credential.";
    /// <summary><c>Llm.ProviderNotInstalled</c> (ADR 0149): <c>Fail</c> at once.</summary>
    public const string ProviderNotInstalled = "The AI provider is not installed on this server.";
    /// <summary><c>Llm.BudgetExceeded</c> (ADR 0149): the per-call USD cap was reached; <c>Fail</c> at once.</summary>
    public const string BudgetExceeded = "The call reached the maximum USD per call.";

    /// <summary>The call does not fit the remaining budget even after shrinking: <c>Escalate(TokenBudget, ...)</c>; also the overrun text.</summary>
    public const string TokenBudgetExceeded = "The run would exceed its token budget.";

    /// <summary>The run timeout (<c>Agents__RunTimeoutSeconds</c>) elapsed: <c>Fail</c>.</summary>
    public const string TimedOut = "The run timed out.";

    /// <summary>No AI provider configuration exists when the run starts: <c>Fail</c>.</summary>
    public const string NoProviderConfigured = "No AI provider is configured.";

    /// <summary>The task left Backlog before the run started or before its effects were written (C11): nothing posted.</summary>
    public const string TaskNotInBacklog = "Task left Backlog.";

    /// <summary>A stage call ran past its timeout (C15); never reported as invalid output.</summary>
    public const string ProviderTimeout = "The AI provider did not answer in time.";

    /// <summary>The task is blocked when the run starts (R7): <c>Fail</c>, nothing posted.</summary>
    public const string TaskBlocked = "Task is blocked.";

    /// <summary>
    /// The task's project is archived (R9): checked when the run starts (no model call) and again before the effects are
    /// written (nothing written). <c>Fail</c>.
    /// </summary>
    public const string ProjectArchived = "The project is archived.";

    /// <summary>A Pipeline run before task 3.8 registers its handler: <c>Fail</c>.</summary>
    public const string PipelineNotAvailable = "Pipeline arrives with task 3.8.";

    /// <summary>The interruption limit (<see cref="RunLimits.MaxAttempts"/>) was reached: set by <see cref="AgentRun.Interrupt"/>.</summary>
    public const string WorkerInterrupted = "Worker interrupted too many times.";

    /// <summary>Dead-letter path or an unexpected exception: <c>Fail</c>.</summary>
    public const string Unexpected = "The run failed unexpectedly.";

    /// <summary>
    /// A Planner or Implementer stage recorded <see cref="StageOutcome.MissingContext"/> (C4): <c>Escalate(MissingContext, ...)</c>.
    /// The model's question is never part of the reason.
    /// </summary>
    public const string MissingContext = "The agent needs more context from a human.";

    /// <summary>The pipeline start check found no successful clone of the project's repository (C19, C23): <c>Fail</c>.</summary>
    public const string RepositoryNotSynced = "The repository is not synced.";

    /// <summary>The pipeline start check found the task outside ToDo and Doing (C19, C23): <c>Fail</c>, nothing recorded.</summary>
    public const string TaskNotWorkable = "Task is not in ToDo or Doing.";

    /// <summary>The pipeline start check found the task assigned to someone else than the agent (C19, C23): <c>Fail</c>.</summary>
    public const string TaskNotAssignedToAgent = "Task is no longer assigned to the agent.";
}
