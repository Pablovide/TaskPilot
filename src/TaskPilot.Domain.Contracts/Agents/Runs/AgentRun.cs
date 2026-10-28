using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class AgentRun : AggregateRoot<AgentRunId>
{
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

    public bool IsTerminal => Status is AgentRunStatus.Succeeded or AgentRunStatus.Failed
        or AgentRunStatus.Escalated or AgentRunStatus.Cancelled;

    // DECISION: the budget is passed in by the application, copied from AiProviderConfig.MaxTokensPerRun (A-9).
    public static Result<AgentRun> Queue(
        TaskItemId taskItemId,
        AgentRunKind kind,
        int tokenBudget,
        RunLimits limits,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(limits);

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind.");
        }

        if (taskItemId.Value == Guid.Empty)
        {
            return Result.Failure<AgentRun>(AgentErrors.TaskRequired);
        }

        if (tokenBudget <= 0)
        {
            return Result.Failure<AgentRun>(AgentErrors.TokenBudgetInvalid);
        }

        return new AgentRun(taskItemId, kind, tokenBudget, limits, now);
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
        StartedAt = now;
        ChangeStatus(AgentRunStatus.Running, Actor.Agent(), now);
        return Result.Success();
    }

    // DECISION: a crashed or redelivered run goes back to Queued while attempts remain; a pipeline keeps its
    // recorded stages and resumes at NextStage. Once Attempt reaches MaxAttempts the run fails (D3.c).
    public Result Interrupt(DateTimeOffset now)
    {
        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

        if (Attempt < Limits.MaxAttempts)
        {
            StartedAt = null;
            ChangeStatus(AgentRunStatus.Queued, Actor.Agent(), now);
            return Result.Success();
        }

        FailureReason = $"The run was interrupted {Attempt} times.";
        Finish(AgentRunStatus.Failed, Actor.Agent(), now);
        return Result.Success();
    }

    // DECISION: exceeding the budget escalates the run with TokenBudget (D3.b); the usage is not added and the
    // failure result is returned only so the caller can log it.
    public Result AddUsage(TokenUsage usage, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(usage);

        if (Status != AgentRunStatus.Running)
        {
            return Result.Failure(AgentErrors.NotRunning);
        }

        if (WouldExceedBudget(usage))
        {
            EscalateRun(Runs.EscalationKind.TokenBudget, TokenBudgetReason, now);
            return Result.Failure(AgentErrors.TokenBudgetExceeded);
        }

        TokenUsage = TokenUsage.Add(usage);
        return Result.Success();
    }

    public Result RecordStage(
        PipelineStage stage,
        string? output,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        TokenUsage usage,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(usage);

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

        if (WouldExceedBudget(usage))
        {
            EscalateRun(Runs.EscalationKind.TokenBudget, TokenBudgetReason, now);
            return Result.Failure(AgentErrors.TokenBudgetExceeded);
        }

        var cycle = _stages.Count(s => s.Stage == stage) + 1;
        _stages.Add(StageExecution.Create(stage, cycle, output!, outcome, findings, usage, now));
        TokenUsage = TokenUsage.Add(usage);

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

    public Result Cancel(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status is not (AgentRunStatus.Queued or AgentRunStatus.Running))
        {
            return Result.Failure(AgentErrors.InvalidTransition);
        }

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

    private const string TokenBudgetReason = "The run would exceed its token budget.";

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
            case StageOutcome.Pass:
                NextStage = stage == PipelineStage.Tester ? null : stage + 1;
                break;
            case StageOutcome.Bounce when stage == PipelineStage.Reviewer:
                if (ReviewCycles >= Limits.MaxReviewCycles)
                {
                    EscalateRun(Runs.EscalationKind.ReviewLoopLimit, $"The reviewer bounced more than {Limits.MaxReviewCycles} times.", now);
                    return;
                }

                ReviewCycles++;
                NextStage = (findings & (ReviewFindingKinds.Design | ReviewFindingKinds.Pattern)) != ReviewFindingKinds.None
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
