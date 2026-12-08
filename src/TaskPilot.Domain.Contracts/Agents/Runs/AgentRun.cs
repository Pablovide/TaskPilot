using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class AgentRun : AggregateRoot<AgentRunId>
{
    /// <summary>Maximum length of <see cref="Model"/> (the provider model name, same cap as the activity column).</summary>
    public const int ModelMaxLength = 200;

    /// <summary>Maximum length of <see cref="PromptTemplate"/> (for example <c>analyst.v1</c>).</summary>
    public const int PromptTemplateMaxLength = 100;

    /// <summary>Length of <see cref="BaseCommit"/>: a full SHA-1 object id in lowercase hex (C10).</summary>
    public const int BaseCommitLength = 40;

    /// <summary>Maximum length of <see cref="FailureDetail"/>; longer text is cut.</summary>
    public const int FailureDetailMaxLength = 500;

    private const ReviewFindingKinds AllFindingKinds =
        ReviewFindingKinds.Design | ReviewFindingKinds.Pattern | ReviewFindingKinds.Other;

    private readonly List<StageExecution> _stages = [];

    private AgentRun()
    {
        TokenUsage = TokenUsage.Zero;
        Limits = RunLimits.Default;
    }

    private AgentRun(
        TaskItemId taskItemId,
        AgentRunKind kind,
        int tokenBudget,
        RunLimits limits,
        DateTimeOffset queuedAt)
        : base(AgentRunId.New())
    {
        TaskItemId = taskItemId;
        Kind = kind;
        Status = AgentRunStatus.Queued;
        TokenUsage = TokenUsage.Zero;
        TokenBudget = tokenBudget;
        Limits = limits;
        QueuedAt = queuedAt;
        NextStage = kind == AgentRunKind.Pipeline ? PipelineStage.Planner : null;
    }

    public TaskItemId TaskItemId { get; private set; }

    public AgentRunKind Kind { get; private set; }

    public AgentRunStatus Status { get; private set; }

    public DateTimeOffset QueuedAt { get; private set; }

    public TokenUsage TokenUsage { get; private set; }

    public int TokenBudget { get; private set; }

    /// <summary>Sum of the cost the provider reported for the run's calls (ADR 0147); null until a call reports one.</summary>
    public decimal? ReportedCostUsd { get; private set; }

    public AgentRunTrigger Trigger { get; private set; }

    /// <summary>The run this one retries; null for a normal run and for an analyst retry that names none.</summary>
    public AgentRunId? RetryOf { get; private set; }

    /// <summary>Sanitized detail of why the run ended (edit index, path, rule); never prompt or model output.</summary>
    public string? FailureDetail { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public string? FailureReason { get; private set; }

    /// <summary>Set only while the run is Escalated.</summary>
    public EscalationKind? EscalationKind { get; private set; }

    /// <summary>Number of times the run was started; 0 while it was never started.</summary>
    public int Attempt { get; private set; }

    public RunLimits Limits { get; private set; }

    /// <summary>Reviewer bounces so far.</summary>
    public int ReviewCycles { get; private set; }

    /// <summary>Tester bounces so far.</summary>
    public int TestCycles { get; private set; }

    public int TotalStageExecutions => _stages.Count;

    /// <summary>The stage the pipeline must run next; null for Analyst runs and once every stage passed.</summary>
    public PipelineStage? NextStage { get; private set; }

    public IReadOnlyList<StageExecution> Stages => _stages.AsReadOnly();

    public ChangeProposal? Proposal { get; private set; }

    /// <summary>The commit the pipeline read the repository at (C10); set once by <see cref="RecordBase"/>, null until then.</summary>
    public string? BaseCommit { get; private set; }

    /// <summary>The task's working branch when the base was recorded (C10): metadata for the human, never written to.</summary>
    public BranchName? Branch { get; private set; }

    public bool IsTerminal => Status is AgentRunStatus.Succeeded or AgentRunStatus.Failed
        or AgentRunStatus.Escalated or AgentRunStatus.Cancelled;

    /// <summary>Queued or Running: the run counts against the single active run per task (ADR 0044), even with a pending cancellation request.</summary>
    public bool IsActive => Status is AgentRunStatus.Queued or AgentRunStatus.Running;

    /// <summary>Last sign of life from the executor; set by <see cref="Start"/> and <see cref="Heartbeat"/>, cleared when the run is re-queued.</summary>
    public DateTimeOffset? LastHeartbeatAt { get; private set; }

    /// <summary>The provider model of the last call that reported usage (last model wins).</summary>
    public string? Model { get; private set; }

    /// <summary>The versioned prompt template the run used, for example <c>analyst.v1</c>.</summary>
    public string? PromptTemplate { get; private set; }

    /// <summary>When a human asked to cancel the run (C5); for a Running run the executor finishes the cancellation.</summary>
    public DateTimeOffset? CancellationRequestedAt { get; private set; }

    public UserId? CancellationRequestedBy { get; private set; }

    public bool IsCancellationRequested => CancellationRequestedAt is not null;

    /// <summary><c>FinishedAt - StartedAt</c> of a finished run that was started; not stored.</summary>
    public TimeSpan? Duration => FinishedAt is { } finished && StartedAt is { } started ? finished - started : null;

    // DECISION: the budget is passed in by the application, copied from AiProviderConfig.MaxTokensPerRun (A-9).
    /// <summary>Creates a Queued run and raises <see cref="AgentRunQueued"/> with the actor who asked for it (C6).</summary>
    public static Result<AgentRun> Queue(
        TaskItemId taskItemId,
        AgentRunKind kind,
        int tokenBudget,
        RunLimits limits,
        Actor queuedBy,
        DateTimeOffset now,
        AgentRunTrigger trigger = AgentRunTrigger.Normal,
        AgentRunId? retryOf = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(queuedBy);

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind.");
        }

        if (!Enum.IsDefined(trigger))
        {
            throw new ArgumentOutOfRangeException(nameof(trigger), trigger, "Unknown run trigger.");
        }

        // DECISION (ADR 0138): an inconsistent retry link reuses RunNotRetryable instead of adding a code outside C18. An
        // analyst retry may name no previous run; a pipeline retry must; a normal run never does.
        if (retryOf is { } previous
            ? trigger != AgentRunTrigger.Retry || previous.Value == Guid.Empty
            : trigger == AgentRunTrigger.Retry && kind == AgentRunKind.Pipeline)
        {
            return Result.Failure<AgentRun>(AgentErrors.RunNotRetryable);
        }

        if (taskItemId.Value == Guid.Empty)
        {
            return Result.Failure<AgentRun>(AgentErrors.TaskRequired);
        }

        if (tokenBudget <= 0)
        {
            return Result.Failure<AgentRun>(AgentErrors.TokenBudgetInvalid);
        }

        var run = new AgentRun(taskItemId, kind, tokenBudget, limits, now) { Trigger = trigger, RetryOf = retryOf };
        run.Raise(new AgentRunQueued(run.Id, taskItemId, kind, queuedBy, tokenBudget, now, trigger, retryOf));
        return run;
    }

    // DECISION: Start/Succeed/Fail are driven by the agent runner, so their events carry Actor.Agent();
    // only Cancel (a human action) and Escalate take or imply a different actor.
    public Result Start(DateTimeOffset now)
    {
        if (Status != AgentRunStatus.Queued)
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        Attempt++;
        FailureDetail = null;
        StartedAt = now;
        LastHeartbeatAt = now;
        ChangeStatus(AgentRunStatus.Running, Actor.Agent(), now);
        return Result.Success();
    }

    // DECISION: a crashed or redelivered run goes back to Queued while attempts remain; a pipeline keeps its
    // recorded stages and resumes at NextStage. Once Attempt reaches MaxAttempts the run fails (D3.c) with the fixed
    // reason of C4. QueuedAt is kept (it orders the task's runs); the re-queued run is therefore at once "stale Queued"
    // for the sweeper, which only re-publishes it, and the consumer's attempt check makes a duplicate message a no-op.
    // DECISION: a run that carries a cancellation request is never re-queued (C5): Interrupt cancels it on behalf of the
    // human who asked, so the sweeper and the redelivery path cannot resurrect it.
    public Result Interrupt(DateTimeOffset now)
    {
        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        if (CancellationRequestedBy is { } requestedBy)
        {
            Finish(AgentRunStatus.Cancelled, Actor.Human(requestedBy), now);
            return Result.Success();
        }

        if (Attempt < Limits.MaxAttempts)
        {
            StartedAt = null;
            LastHeartbeatAt = null;
            ChangeStatus(AgentRunStatus.Queued, Actor.Agent(), now);
            return Result.Success();
        }

        FailureReason = AgentRunReasons.WorkerInterrupted;
        Finish(AgentRunStatus.Failed, Actor.Agent(), now);
        return Result.Success();
    }

    /// <summary>The executor's periodic sign of life while the run is Running (R5); the sweeper reads it through GetStaleAsync.</summary>
    public Result Heartbeat(DateTimeOffset now)
    {
        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        LastHeartbeatAt = now;
        return Result.Success();
    }

    /// <summary>Records the prompt template id (for example <c>analyst.v1</c>) the handler used; valid while Running.</summary>
    public Result RecordPromptTemplate(string templateId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateId);
        var trimmed = templateId.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, PromptTemplateMaxLength, nameof(templateId));

        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        PromptTemplate = trimmed;
        return Result.Success();
    }

    /// <summary>
    /// A human asks to cancel (C5). Queued: Cancelled at once by that human. Running: the request is recorded and the run stays
    /// Running until the executor calls <see cref="Cancel"/>; a second request is an idempotent success that keeps the first.
    /// A terminal run answers <see cref="AgentErrors.RunNotActive"/>.
    /// </summary>
    public Result RequestCancellation(UserId by, DateTimeOffset now)
    {
        if (by.Value == Guid.Empty)
        {
            return Result.Failure(AgentErrors.UserRequired);
        }

        if (!IsActive)
        {
            return Result.Failure(AgentErrors.RunNotActive);
        }

        if (CancellationRequestedAt is not null)
        {
            return Result.Success();
        }

        CancellationRequestedAt = now;
        CancellationRequestedBy = by;
        if (Status == AgentRunStatus.Queued)
        {
            Finish(AgentRunStatus.Cancelled, Actor.Human(by), now);
        }

        return Result.Success();
    }

    public Result AddUsage(TokenUsage usage, DateTimeOffset now) => AddUsage(usage, null, now);

    // DECISION (C3, replaces D3.b): the usage of a finished call is always added (truthful accounting); when it overruns the
    // budget the run is escalated with TokenBudget and the failure result is returned so the caller can log it.
    // DECISION: a blank model name is not recorded (the previous one stays); the last non-blank model wins.
    /// <summary>Adds the usage of one finished provider call and, when given, the model that served it. Valid while Running.</summary>
    public Result AddUsage(TokenUsage usage, string? model, DateTimeOffset now) => AddUsage(usage, model, null, now);

    // DECISION (ADR 0147): the cost is provider output, so a negative one is dropped and the sum is capped at the column's
    // maximum instead of failing a run whose tokens were already spent.
    /// <summary>Like <see cref="AddUsage(TokenUsage, string?, DateTimeOffset)"/>, also adding the cost the provider reported.</summary>
    public Result AddUsage(TokenUsage usage, string? model, decimal? reportedCostUsd, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(usage);
        var trimmedModel = string.IsNullOrWhiteSpace(model) ? null : model.Trim();
        if (trimmedModel is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmedModel.Length, ModelMaxLength, nameof(model));
        }

        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        var overrun = WouldExceedBudget(usage);
        TokenUsage = TokenUsage.Add(usage);
        Model = trimmedModel ?? Model;
        if (reportedCostUsd is { } cost && cost >= 0)
        {
            const decimal max = Tasks.Activity.ActivityEntry.EstimatedCostMax;
            ReportedCostUsd = Math.Min(max, (ReportedCostUsd ?? 0m) + Math.Min(cost, max));
        }

        if (overrun)
        {
            EscalateRun(Runs.EscalationKind.TokenBudget, TokenBudgetReason, now);
            return Result.Failure(AgentErrors.TokenBudgetExceeded);
        }

        return Result.Success();
    }

    /// <summary>
    /// Records the base commit and the working branch of a pipeline run (C10), once, while Running. The same values again are an
    /// idempotent success (a resumed attempt); different ones answer <see cref="AgentErrors.BaseAlreadyRecorded"/>.
    /// </summary>
    public Result RecordBase(string baseCommit, BranchName? branch)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseCommit);
        var commit = baseCommit.Trim().ToLowerInvariant();
        if (commit.Length != BaseCommitLength || !commit.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("The base commit must be a 40-character hexadecimal object id.", nameof(baseCommit));
        }

        if (Kind != AgentRunKind.Pipeline)
        {
            return Result.Failure(AgentErrors.NotPipelineRun);
        }

        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        if (BaseCommit is not null)
        {
            return BaseCommit == commit && Branch == branch
                ? Result.Success()
                : Result.Failure(AgentErrors.BaseAlreadyRecorded);
        }

        BaseCommit = commit;
        Branch = branch;
        return Result.Success();
    }

    /// <summary>
    /// Stores one stage execution and applies its outcome to the run (profile transitions, loop and global caps, escalations).
    /// <paramref name="promptTemplate"/> is the versioned template of the call (C6). With <paramref name="countUsage"/> false (the
    /// runtime, C5: every attempt's usage was already added by the call helper) the stage keeps <paramref name="usage"/> for reporting
    /// but neither the run total nor the budget check changes. Raises <see cref="AgentStageRecorded"/> for a stored stage.
    /// </summary>
    public Result RecordStage(
        PipelineStage stage,
        string? output,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        TokenUsage usage,
        DateTimeOffset now,
        string? promptTemplate = null,
        bool countUsage = true)
    {
        ArgumentNullException.ThrowIfNull(usage);
        var template = string.IsNullOrWhiteSpace(promptTemplate) ? null : promptTemplate.Trim();
        if (template is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(template.Length, PromptTemplateMaxLength, nameof(promptTemplate));
        }

        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown stage outcome.");
        }

        if ((findings & ~AllFindingKinds) != ReviewFindingKinds.None)
        {
            throw new ArgumentOutOfRangeException(nameof(findings), findings, "Unknown review finding kinds.");
        }

        var validation = ValidateStage(stage, output, outcome, findings);
        if (validation.IsFailure)
        {
            return validation;
        }

        // DECISION (C3): an overrunning stage adds its usage (truthful accounting) but is not recorded, so its outcome is
        // never applied; the run escalates with TokenBudget.
        if (countUsage && WouldExceedBudget(usage))
        {
            TokenUsage = TokenUsage.Add(usage);
            EscalateRun(Runs.EscalationKind.TokenBudget, TokenBudgetReason, now);
            return Result.Failure(AgentErrors.TokenBudgetExceeded);
        }

        var cycle = _stages.Count(s => s.Stage == stage) + 1;
        _stages.Add(StageExecution.Create(stage, cycle, output!, outcome, findings, usage, now, template));
        if (countUsage)
        {
            TokenUsage = TokenUsage.Add(usage);
        }

        Raise(new AgentStageRecorded(Id, TaskItemId, stage, cycle, outcome, findings, usage, template, Model, now));
        ApplyOutcome(stage, outcome, findings, now);
        return Result.Success();
    }

    public Result Succeed(ChangeProposal? proposal, DateTimeOffset now)
    {
        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        if (Kind == AgentRunKind.Analyst)
        {
            if (proposal is not null)
            {
                return Result.Failure(AgentErrors.ProposalNotAllowed);
            }
        }
        else
        {
            if (NextStage is not null)
            {
                return Result.Failure(AgentErrors.PipelineNotCompleted);
            }

            if (proposal is null)
            {
                return Result.Failure(AgentErrors.ProposalRequired);
            }
        }

        Proposal = proposal;
        Finish(AgentRunStatus.Succeeded, Actor.Agent(), now);
        return Result.Success();
    }

    public Result Fail(string? reason, DateTimeOffset now)
    {
        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(AgentErrors.FailureReasonRequired);
        }

        FailureReason = reason.Trim();
        Finish(AgentRunStatus.Failed, Actor.Agent(), now);
        return Result.Success();
    }

    /// <summary>
    /// Records the sanitized detail shown with the terminal reason (C15), cut to <see cref="FailureDetailMaxLength"/>. Valid while
    /// Running, Failed or Escalated (a stage outcome escalates the run before the caller can add it).
    /// </summary>
    public Result RecordFailureDetail(string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);

        if (Status is not (AgentRunStatus.Running or AgentRunStatus.Failed or AgentRunStatus.Escalated))
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        var trimmed = detail.Trim();
        FailureDetail = trimmed.Length > FailureDetailMaxLength ? trimmed[..FailureDetailMaxLength] : trimmed;
        return Result.Success();
    }

    // DECISION (ADR 0139): a run the agent gives up itself (the task left Backlog) keeps its sanitized reason in FailureReason;
    // a human cancellation passes none. Rejected: a new column, and ending such a run Failed (C11 asks for Cancelled).
    public Result Cancel(Actor by, DateTimeOffset now, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status is not (AgentRunStatus.Queued or AgentRunStatus.Running))
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        FailureReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Finish(AgentRunStatus.Cancelled, by, now);
        return Result.Success();
    }

    // DECISION: the agent runner can also hand a run to humans on its own initiative (any run kind, e.g. an
    // Analyst run with missing context), so Escalate is public; it is only valid while Running.
    public Result Escalate(EscalationKind kind, string? reason, DateTimeOffset now)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown escalation kind.");
        }

        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(AgentErrors.FailureReasonRequired);
        }

        EscalateRun(kind, reason.Trim(), now);
        return Result.Success();
    }

    private const string TokenBudgetReason = AgentRunReasons.TokenBudgetExceeded;

    private bool WouldExceedBudget(TokenUsage usage) =>
        usage.Total > TokenBudget - TokenUsage.Total;

    private Result ValidateStage(
        PipelineStage stage,
        string? output,
        StageOutcome outcome,
        ReviewFindingKinds findings)
    {
        if (Kind != AgentRunKind.Pipeline)
        {
            return Result.Failure(AgentErrors.NotPipelineRun);
        }

        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        if (NextStage is null)
        {
            return Result.Failure(AgentErrors.PipelineCompleted);
        }

        if (stage != NextStage)
        {
            return Result.Failure(AgentErrors.WrongStage);
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            return Result.Failure(AgentErrors.StageOutputRequired);
        }

        if (outcome == StageOutcome.Bounce && stage is not (PipelineStage.Reviewer or PipelineStage.Tester))
        {
            return Result.Failure(AgentErrors.StageCannotBounce);
        }

        if (outcome == StageOutcome.MissingContext && stage is not (PipelineStage.Planner or PipelineStage.Implementer))
        {
            return Result.Failure(AgentErrors.StageCannotAskForContext);
        }

        if (findings != ReviewFindingKinds.None && !(stage == PipelineStage.Reviewer && outcome == StageOutcome.Bounce))
        {
            return Result.Failure(AgentErrors.FindingsNotAllowed);
        }

        return Result.Success();
    }

    private void ApplyOutcome(PipelineStage stage, StageOutcome outcome, ReviewFindingKinds findings, DateTimeOffset now)
    {
        switch (outcome)
        {
            case StageOutcome.Blocked:
                EscalateRun(Runs.EscalationKind.Blocked, $"The {stage} stage was blocked.", now);
                return;
            case StageOutcome.MissingContext:
                EscalateRun(Runs.EscalationKind.MissingContext, AgentRunReasons.MissingContext, now);
                return;
            case StageOutcome.Pass:
                NextStage = NextAfterPass(stage);
                break;
            case StageOutcome.Bounce when stage == PipelineStage.Reviewer:
                if (ReviewCycles >= Limits.MaxReviewCycles)
                {
                    EscalateRun(Runs.EscalationKind.ReviewLoopLimit, $"The reviewer bounced more than {Limits.MaxReviewCycles} times.", now);
                    return;
                }

                ReviewCycles++;

                // C3: the Minimal profile has no architect, so a bounce goes back to the Implementer whatever the findings
                // (they are still stored on the stage).
                NextStage = Limits.Profile == PipelineProfile.Full
                    && (findings & (ReviewFindingKinds.Design | ReviewFindingKinds.Pattern)) != ReviewFindingKinds.None
                    ? PipelineStage.Architect
                    : PipelineStage.Implementer;
                break;
            case StageOutcome.Bounce:
                if (TestCycles >= Limits.MaxTestCycles)
                {
                    EscalateRun(Runs.EscalationKind.TestLoopLimit, $"The tester bounced more than {Limits.MaxTestCycles} times.", now);
                    return;
                }

                TestCycles++;
                NextStage = PipelineStage.Implementer;
                break;
        }

        // DECISION: the global cap is reached when the allowed number of executions was used up and the
        // pipeline still has a stage to run, so the (cap + 1)th execution is the one that never happens.
        if (NextStage is not null && TotalStageExecutions >= Limits.MaxStageExecutions)
        {
            EscalateRun(Runs.EscalationKind.StageLimit, $"The pipeline used all {Limits.MaxStageExecutions} allowed stage executions.", now);
        }
    }

    // C3: Minimal walks Planner -> Implementer -> Reviewer -> done; Full walks the five stages in enum order.
    private PipelineStage? NextAfterPass(PipelineStage stage) => Limits.Profile switch
    {
        PipelineProfile.Minimal => stage switch
        {
            PipelineStage.Planner => PipelineStage.Implementer,
            PipelineStage.Implementer => PipelineStage.Reviewer,
            _ => null,
        },
        _ => stage == PipelineStage.Tester ? null : stage + 1,
    };

    // DECISION: a bounce that would push a loop counter over its maximum is recorded as a stage but does not
    // increment the counter, so ReviewCycles/TestCycles never exceed the limit. Blocked stages escalate (A-9).
    private void EscalateRun(EscalationKind kind, string reason, DateTimeOffset now)
    {
        FailureReason = reason;
        EscalationKind = kind;
        Finish(AgentRunStatus.Escalated, Actor.Agent(), now);
    }

    private void Finish(AgentRunStatus status, Actor by, DateTimeOffset now)
    {
        FinishedAt = now;
        ChangeStatus(status, by, now);
    }

    private void ChangeStatus(AgentRunStatus to, Actor by, DateTimeOffset now)
    {
        var from = Status;
        Status = to;
        Raise(new AgentRunStatusChanged(Id, TaskItemId, Kind, from, to, by, TokenUsage, now, EscalationKind));
    }
}
