using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents;

public static class AgentErrors
{
    public static readonly DomainError NotAdmin = DomainError.Forbidden(
        "Agents.NotAdmin", "Only an Admin can manage the AI provider configuration.");

    public static readonly DomainError ProviderNotConfigured = DomainError.NotFound(
        "Agents.ProviderNotConfigured", "No AI provider has been configured yet.");

    public static readonly DomainError RunAlreadyActive = DomainError.Conflict(
        "Agents.RunAlreadyActive", "The task already has a queued or running agent run.");

    public static readonly DomainError RunNotActive = DomainError.Conflict(
        "Agents.RunNotActive", "The run already finished and cannot be cancelled.");

    public static readonly DomainError RunNotRetryable = DomainError.Conflict(
        "Agents.RunNotRetryable", "Only the latest failed, escalated or cancelled pipeline run of a task can be retried.");

    public static readonly DomainError UserRequired = DomainError.Validation(
        "Agents.UserRequired", "A valid acting user is required.");

    public static readonly DomainError ApiKeyRequired = DomainError.Validation(
        "Agents.ApiKeyRequired", "This provider requires a credential (an API key or token).");

    public static readonly DomainError EndpointRequired = DomainError.Validation(
        "Agents.EndpointRequired", "An Ollama provider requires an endpoint.");

    public static readonly DomainError EndpointInvalid = DomainError.Validation(
        "Agents.EndpointInvalid", "The endpoint must be an absolute http or https URL without credentials, query or fragment.");

    public static readonly DomainError ModelRequired = DomainError.Validation(
        "Agents.ModelRequired", "The model name cannot be empty.");

    public static readonly DomainError ModelInvalid = DomainError.Validation(
        "Agents.ModelInvalid", "The model name cannot contain control characters.");

    public static readonly DomainError MaxTokensInvalid = DomainError.Validation(
        "Agents.MaxTokensInvalid", "Max tokens per run must be greater than zero.");

    public static readonly DomainError EndpointNotAllowed = DomainError.Validation(
        "Agents.EndpointNotAllowed", "A Claude Code CLI provider does not take an endpoint.");

    public static readonly DomainError CredentialKindRequired = DomainError.Validation(
        "Agents.CredentialKindRequired", "A Claude Code CLI provider requires a credential kind.");

    public static readonly DomainError MaxUsdInvalid = DomainError.Validation(
        "Agents.MaxUsdInvalid", "Max USD per call must be greater than zero.");

    public static readonly DomainError TaskRequired = DomainError.Validation(
        "Agents.TaskRequired", "A task is required.");

    public static readonly DomainError TokenBudgetInvalid = DomainError.Validation(
        "Agents.TokenBudgetInvalid", "The token budget must be greater than zero.");

    public static readonly DomainError RunLimitsInvalid = DomainError.Validation(
        "Agents.RunLimitsInvalid", "Every run limit must be at least one.");

    public static readonly DomainError InvalidTransition = DomainError.Conflict(
        "Agents.InvalidTransition", "The run status does not allow this transition.");

    public static readonly DomainError NotRunning = DomainError.Conflict(
        "Agents.NotRunning", "The run is not running.");

    public static readonly DomainError TokenBudgetExceeded = DomainError.Conflict(
        "Agents.TokenBudgetExceeded", "The usage would exceed the token budget of the run.");

    public static readonly DomainError NotPipelineRun = DomainError.Conflict(
        "Agents.NotPipelineRun", "Only pipeline runs have stages.");

    public static readonly DomainError ProposalNotAllowed = DomainError.Conflict(
        "Agents.ProposalNotAllowed", "Only a pipeline run can carry a change proposal.");

    public static readonly DomainError ProposalRequired = DomainError.Validation(
        "Agents.ProposalRequired", "A pipeline run needs a change proposal to succeed.");

    public static readonly DomainError ProposalInvalid = DomainError.Validation(
        "Agents.ProposalInvalid", "A change proposal needs a plan, a patch, its edits, a base commit and a branch.");

    public static readonly DomainError PipelineCompleted = DomainError.Conflict(
        "Agents.PipelineCompleted", "Every pipeline stage already passed.");

    public static readonly DomainError PipelineNotCompleted = DomainError.Conflict(
        "Agents.PipelineNotCompleted", "A pipeline run can only succeed after the last stage of its profile passed.");

    public static readonly DomainError WrongStage = DomainError.Conflict(
        "Agents.WrongStage", "The recorded stage is not the next stage of the pipeline.");

    public static readonly DomainError StageOutputRequired = DomainError.Validation(
        "Agents.StageOutputRequired", "A stage execution needs an output.");

    public static readonly DomainError StageCannotBounce = DomainError.Validation(
        "Agents.StageCannotBounce", "Only the reviewer and the tester can bounce.");

    public static readonly DomainError FindingsNotAllowed = DomainError.Validation(
        "Agents.FindingsNotAllowed", "Findings are only allowed on a reviewer bounce.");

    public static readonly DomainError FailureReasonRequired = DomainError.Validation(
        "Agents.FailureReasonRequired", "A failure reason is required.");

    /// <summary>C4: only the Planner and the Implementer may answer <see cref="Runs.StageOutcome.MissingContext"/> (domain only, no HTTP mapping).</summary>
    public static readonly DomainError StageCannotAskForContext = DomainError.Validation(
        "Agents.StageCannotAskForContext", "Only the planner and the implementer can ask for more context.");

    /// <summary>C10: the base commit and branch of a run are set once; a different value is refused (domain only).</summary>
    public static readonly DomainError BaseAlreadyRecorded = DomainError.Conflict(
        "Agents.BaseAlreadyRecorded", "The run already recorded a different base commit or branch.");

    /// <summary>C30, P8: GetAgentRunProposal and DownloadAgentRunProposalPatch on a run without a proposal (404).</summary>
    public static readonly DomainError ProposalNotFound = DomainError.NotFound(
        "Agents.ProposalNotFound", "The agent run has no change proposal.");

    // DECISION (C12): the Conflict copy is a property, not a field, so the catalogue keeps one entry per code (codes stay unique
    // across catalogues) while QueueAnalystRun and the re-evaluation answer 409 with the same code and text.
    /// <summary>
    /// <see cref="ProviderNotConfigured"/> as a 409 (C12): QueueAnalystRun and the automatic re-evaluation answer it when no provider
    /// is configured; the admin GET keeps the 404 field.
    /// </summary>
    public static DomainError ProviderNotConfiguredConflict { get; } =
        ProviderNotConfigured with { Type = ErrorType.Conflict };
}
