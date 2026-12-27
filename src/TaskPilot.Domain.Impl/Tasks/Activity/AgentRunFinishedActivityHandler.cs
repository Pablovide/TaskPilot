using TaskPilot.Domain.Agents.Choreography;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// AgentRunStatusChanged into a terminal status to ActivityType.AgentRunFinished (R6, C16). Data
/// <c>{kind, status, escalationKind?, reason?, tokens:{input,output,total}, durationMs, promptTemplate?}</c>; the entry's
/// <c>TokenUsage</c> is the run total, <c>Model</c> the run's last model and <c>EstimatedCostUsd</c> is the run's
/// <c>ReportedCostUsd</c> when the provider reported one, else <see cref="ILlmPricing"/> with the configured provider kind (0 for Ollama). The actor is the event's: the agent, or the human
/// who cancelled. The reason is the run's sanitized text (C4), never model output. A Pipeline run's entry adds
/// <c>profile</c>, <c>reviewCycles</c>, <c>testCycles</c> (Full profile only) and, when a choreography step was not applied, <c>followUp</c> (C14, C16).
/// </summary>
public sealed class AgentRunFinishedActivityHandler(
    IActivityEntryRepository activity,
    IAgentRunRepository runs,
    IAiProviderConfigRepository providers,
    ILlmPricing pricing,
    PipelineFollowUps followUps) : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.To is not (AgentRunStatus.Succeeded or AgentRunStatus.Failed or AgentRunStatus.Escalated
            or AgentRunStatus.Cancelled))
        {
            return Result.Success();
        }

        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        var model = run?.Model;
        var usage = domainEvent.TokenUsage;

        // DECISION: a run cancelled while Queued was never started, so its duration is 0 (durationMs is required by C16).
        var durationMs = run?.Duration is { } duration ? (long)Math.Max(0, duration.TotalMilliseconds) : 0L;
        var reason = domainEvent.To is AgentRunStatus.Failed or AgentRunStatus.Escalated ? run?.FailureReason : null;
        // C14, C16: a Pipeline entry also carries the profile, the review loops and the follow-up the choreography handlers
        // could not apply (they run before this handler for the same event, see PipelineFollowUps).
        var pipeline = domainEvent.Kind == AgentRunKind.Pipeline;
        var data = AgentRunActivityData.Finished(
            domainEvent.Kind, domainEvent.To, domainEvent.EscalationKind, reason, usage, durationMs, run?.PromptTemplate,
            pipeline ? run?.Limits.Profile : null,
            pipeline ? run?.ReviewCycles : null,
            pipeline && run?.Limits.Profile == PipelineProfile.Full ? run.TestCycles : null,
            pipeline ? followUps.For(domainEvent.RunId) : null);

        var created = ActivityEntry.Create(
            domainEvent.TaskItemId,
            domainEvent.Actor,
            ActivityType.AgentRunFinished,
            data,
            usage,
            model,
            // DECISION (ADR 0147): the preference lives here, at ILlmPricing's single caller.
            run?.ReportedCostUsd ?? (model is null ? null : await EstimateCostAsync(model, usage, cancellationToken)),
            domainEvent.OccurredAt);
        if (created.IsFailure)
        {
            return Result.Failure(created.Error);
        }

        await activity.AddAsync(created.Value, cancellationToken);
        return Result.Success();
    }

    // DECISION: the kind is the configured provider's (one installation-wide config); without one the cost is unknown (null).
    // Ollama is local inference and is always 0, whatever the pricing table says (ILlmPricing rule, enforced here too).
    private async Task<decimal?> EstimateCostAsync(string model, Common.ValueObjects.TokenUsage usage, CancellationToken cancellationToken)
    {
        var provider = await providers.GetAsync(cancellationToken);
        if (provider is null)
        {
            return null;
        }

        return provider.Kind == ProviderKind.Ollama ? 0m : pricing.EstimateCostUsd(provider.Kind, model, usage);
    }
}
