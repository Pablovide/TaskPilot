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

    /// <summary>The call does not fit the remaining budget even after shrinking: <c>Escalate(TokenBudget, ...)</c>; also the overrun text.</summary>
    public const string TokenBudgetExceeded = "The run would exceed its token budget.";

    /// <summary>The run timeout (<c>Agents__RunTimeoutSeconds</c>) elapsed: <c>Fail</c>.</summary>
    public const string TimedOut = "The run timed out.";

    /// <summary>No AI provider configuration exists when the run starts: <c>Fail</c>.</summary>
    public const string NoProviderConfigured = "No AI provider is configured.";

    /// <summary>The task left Backlog before the run started (R7): <c>Fail</c>, nothing posted.</summary>
    public const string TaskNotInBacklog = "Task is no longer in Backlog.";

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
}
