using System.Globalization;
using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Pipeline.Edits;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>
/// The pipeline run (P7, ADR 0129, 0163): start checks (C23), the base commit (C10, C11), then the stages of the run's own profile,
/// Planner -> Implementer -> Reviewer (Minimal) or Planner -> Architect -> Implementer -> Reviewer -> Tester (Full), with the loops of
/// the domain, each stage validated (P6) and committed at once through the stage recorder in a side scope (C7). The last Pass ends
/// with a <see cref="ChangeProposal"/> (unified diff of the validated edits) and no effects: the task moves are choreography (P5). A
/// resumed attempt continues at the run's <c>NextStage</c> from the recorded outputs (C8).
/// </summary>
/// <remarks>
/// <para>Contract with the executor (ADR 0115, amended by ADR 0131): the handler never saves the shared unit of work and never
/// changes the run's status itself; only the stage recorder writes, each call on a fresh read of the run row. An escalation caused
/// by a recorded stage is already terminal when the recorder returns; the handler then returns the matching
/// <see cref="AgentRunOutcome.Escalated"/> and the executor's finish step, seeing the row terminal, only reports it. The in-memory
/// <see cref="AgentRunContext.Run"/> is the executor's read at start: the helper keeps its usage current, but its stages and
/// <c>NextStage</c> are not, so the handler follows the recorder's <see cref="StageRecordResult"/>.</para>
/// <para>Repository content, task text, memory and model output are data: they only enter a prompt as untrusted sections and are
/// logged only through <see cref="IAgentRunLog.Detail"/> (by the helper, and the rendered diff here). The handler writes nothing to Git;
/// a delivery does that after the run (ADR 0164).</para>
/// </remarks>
public sealed class PipelineRunHandler(
    IProjectRepository projects,
    IRepositoryContextProvider repositoryContext,
    IRepositoryFileReader fileReader,
    ITaskMemoryProvider memory,
    PipelineOptions options,
    AgentRuntimeOptions runtimeOptions,
    IAgentRunLog log) : IAgentRunHandler
{
    /// <summary>Information event per recorded stage (run id, attempt, stage, cycle, model, tokens, latency, outcome class; P9).</summary>
    public const string StageCompletedEvent = "Pipeline.StageCompleted";

    /// <summary>Information event when a stage call ended the run without a stage (invalid output 3 times, budget, provider).</summary>
    public const string StageEndedEvent = "Pipeline.StageEnded";

    /// <summary>Warning event when the repository context is unavailable for another reason than RepositoryNotSynced.</summary>
    public const string RepositoryContextUnavailableEvent = "Pipeline.RepositoryContextUnavailable";

    /// <summary>Warning event when the domain refused a stage or the base while the run was still Running (a bug).</summary>
    public const string StageNotRecordedEvent = "Pipeline.StageNotRecorded";

    public AgentRunKind Kind => AgentRunKind.Pipeline;

    public async Task<AgentRunOutcome> ExecuteAsync(AgentRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var task = context.Task;
        var run = context.Run;

        // C23: every check before any call; a failure records nothing.
        var project = await projects.GetByIdAsync(context.ProjectId, cancellationToken);
        if (project is null)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        if (project.Archived)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.ProjectArchived);
        }

        if (task.Status is not (TaskStatus.ToDo or TaskStatus.Doing))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.TaskNotWorkable);
        }

        if (task.Blocked is not null)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.TaskBlocked);
        }

        if (task.Assignee is not { IsAgent: true })
        {
            return AgentRunOutcome.Failed(AgentRunReasons.TaskNotAssignedToAgent);
        }

        var execution = new Execution(context, project);
        var baseFailure = await ResolveBaseAsync(execution, cancellationToken);
        if (baseFailure is not null)
        {
            return baseFailure;
        }

        // C8: a resumed attempt continues from what is recorded; nothing recorded runs again.
        if (!execution.Progress.CanRun(execution.Next))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        while (true)
        {
            // 3.6 R5: the token carries the human's cancellation, the timeout and the host stop; checked between stages.
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = execution.Next switch
            {
                PipelineStage.Planner => await PlannerAsync(execution, cancellationToken),
                PipelineStage.Architect => await ArchitectAsync(execution, cancellationToken),
                PipelineStage.Implementer => await ImplementerAsync(execution, cancellationToken),
                PipelineStage.Reviewer => await ReviewerAsync(execution, cancellationToken),
                PipelineStage.Tester => await TesterAsync(execution, cancellationToken),
                null => await CompleteAsync(execution, cancellationToken),
                _ => AgentRunOutcome.Failed(AgentRunReasons.Unexpected),
            };
            if (outcome is not null)
            {
                return outcome;
            }
        }
    }

    // C10, C11: the base is recorded once, before the planner call; a resumed run keeps it (DECISION: the base of a resumed run is
    // not resolved again, so every attempt validates against the same commit; a vanished clone then fails the file read with
    // RepositoryNotSynced). Rejected: re-resolving, which could move the base under recorded edits.
    private async Task<AgentRunOutcome?> ResolveBaseAsync(Execution execution, CancellationToken cancellationToken)
    {
        var run = execution.Context.Run;
        var task = execution.Context.Task;
        if (run.BaseCommit is { } recorded)
        {
            execution.BaseCommit = recorded;
            execution.Branch = run.Branch ?? task.WorkingBranch;
            return execution.Branch is null ? AgentRunOutcome.Failed(AgentRunReasons.Unexpected) : null;
        }

        var resolved = await fileReader.ResolveBaseAsync(execution.Context.ProjectId, task.WorkingBranch, cancellationToken);
        if (resolved.IsFailure)
        {
            return ReadFailure(resolved.Error.Code);
        }

        var commit = resolved.Value.Commit?.Trim().ToLowerInvariant();
        if (commit is not { Length: AgentRun.BaseCommitLength } || !commit.All(char.IsAsciiHexDigitLower))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        // The working branch is metadata for the human; when the task has none yet, the branch the base was read on stands in.
        var branch = task.WorkingBranch;
        if (branch is null)
        {
            var parsed = BranchName.Create(resolved.Value.Branch);
            if (parsed.IsFailure)
            {
                return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
            }

            branch = parsed.Value;
        }

        var result = await execution.Context.RecordBaseAsync(commit, branch, cancellationToken);
        if (!result.Recorded)
        {
            log.Warning(StageNotRecordedEvent, run.Id, "base");
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        execution.BaseCommit = commit;
        execution.Branch = branch;
        return null;
    }

    private async Task<AgentRunOutcome?> PlannerAsync(Execution execution, CancellationToken cancellationToken)
    {
        var context = execution.Context;
        var task = context.Task;
        var prompt = PromptBudget(context.Run, PipelineStage.Planner, options.PlannerMaxOutputTokens);
        var repositoryBudget = (int)Math.Floor(prompt * options.RepositoryContextShare);
        var query = $"{task.Title}\n{task.Description}\n{PipelinePromptInput.Instruction(task)}".Trim();
        var repository = await RepositoryTextAsync(execution, query, [], repositoryBudget, cancellationToken);

        var sections = new List<PromptSection>
        {
            Input(execution, PromptSectionNames.Task, PipelinePromptInput.TaskText(task, execution.TaskKey), prompt),
            Input(execution, PipelinePromptInput.InstructionSection, PipelinePromptInput.InstructionText(task), prompt),
            new(PromptSectionNames.Conversation, PipelinePromptInput.ConversationText(task), prompt, PipelinePromptInput.ConversationShrinkOrder, IsUntrusted: true),
            new(PromptSectionNames.RepositoryContext, repository, Math.Max(1, repositoryBudget), PipelinePromptInput.RepositoryShrinkOrder, IsUntrusted: true),
        };
        AddMemory(sections, task, prompt);

        var plan = context.Prompts.CreatePlan(
            PipelinePromptInput.PlannerTemplate, sections, LlmOutputSchemas.For<PlannerOutput>(), options.PlannerMaxOutputTokens, options.Temperature);
        var call = await CallAsync<PlannerOutput>(execution, PipelineStage.Planner, plan, PipelineOutputValidator.Planner, cancellationToken);
        if (call.Outcome is { } ended)
        {
            return ended;
        }

        var output = call.Value!;
        var outcome = PipelineOutputValidator.Question(output.MissingContext) is null ? StageOutcome.Pass : StageOutcome.MissingContext;
        return await RecordAsync(execution, PipelineStage.Planner, output, outcome, ReviewFindingKinds.None, call, cancellationToken);
    }

    // Full only (F2): how to carry out the plan inside this code base. A valid answer is always a Pass.
    private async Task<AgentRunOutcome?> ArchitectAsync(Execution execution, CancellationToken cancellationToken)
    {
        var context = execution.Context;
        var task = context.Task;
        var progress = execution.Progress;
        var plannerOutput = progress.Plan!;
        var rejected = await RejectedDiffAsync(execution, cancellationToken);
        if (rejected.Failure is { } unreadable)
        {
            return unreadable;
        }

        var read = await ReadFilesAsync(execution, cancellationToken);
        if (read.Failure is { } failed)
        {
            return failed;
        }

        var prompt = PromptBudget(context.Run, PipelineStage.Architect, options.ArchitectMaxOutputTokens);
        var repositoryBudget = (int)Math.Floor(prompt * options.RepositoryContextShare);
        var repository = await RepositoryTextAsync(execution, Query(task), Hints(plannerOutput), repositoryBudget, cancellationToken);

        var sections = new List<PromptSection>
        {
            Input(execution, PromptSectionNames.Task, PipelinePromptInput.TaskText(task, execution.TaskKey), prompt),
            Input(execution, PipelinePromptInput.InstructionSection, PipelinePromptInput.InstructionText(task), prompt),
            Input(execution, PipelinePromptInput.PlanSection, PipelinePromptInput.PlanText(plannerOutput), prompt),
            Required(PipelinePromptInput.FilesSection, PipelinePromptInput.FilesText(read.Files!, options.WholeFileMaxBytes)),
            new(PromptSectionNames.RepositoryContext, repository, Math.Max(1, repositoryBudget), PipelinePromptInput.RepositoryShrinkOrder, IsUntrusted: true),
        };
        if (progress.Feedback is { } feedback)
        {
            sections.Add(Required(PipelinePromptInput.PreviousDesignSection, PipelinePromptInput.DesignText(progress.Design!)));
            sections.Add(Required(PipelinePromptInput.DiffSection, rejected.Diff!));
            sections.Add(FeedbackSection(feedback));
        }

        AddMemory(sections, task, prompt);

        var plan = context.Prompts.CreatePlan(
            PipelinePromptInput.ArchitectTemplate, sections, LlmOutputSchemas.For<ArchitectOutput>(), options.ArchitectMaxOutputTokens, options.Temperature);
        var call = await CallAsync<ArchitectOutput>(execution, PipelineStage.Architect, plan, PipelineOutputValidator.Architect, cancellationToken);
        return call.Outcome
            ?? await RecordAsync(execution, PipelineStage.Architect, call.Value!, StageOutcome.Pass, ReviewFindingKinds.None, call, cancellationToken);
    }

    private async Task<AgentRunOutcome?> ImplementerAsync(Execution execution, CancellationToken cancellationToken)
    {
        var context = execution.Context;
        var task = context.Task;
        var progress = execution.Progress;
        var plannerOutput = progress.Plan!;
        var full = execution.IsFull;

        var rejected = await RejectedDiffAsync(execution, cancellationToken);
        if (rejected.Failure is { } unreadable)
        {
            return unreadable;
        }

        // C11: the full content of every file to change, read once per implementer attempt at the base commit.
        var read = await ReadFilesAsync(execution, cancellationToken);
        if (read.Failure is { } failed)
        {
            return failed;
        }

        var files = read.Files!;
        var prompt = PromptBudget(context.Run, PipelineStage.Implementer, options.ImplementerMaxOutputTokens);
        var repositoryBudget = (int)Math.Floor(prompt * options.RepositoryContextShare);
        var repository = await RepositoryTextAsync(execution, Query(task), Hints(plannerOutput), repositoryBudget, cancellationToken);

        var sections = new List<PromptSection>
        {
            Input(execution, PromptSectionNames.Task, PipelinePromptInput.TaskText(task, execution.TaskKey), prompt),
            Input(execution, PipelinePromptInput.InstructionSection, PipelinePromptInput.InstructionText(task), prompt),
            Input(execution, PipelinePromptInput.PlanSection, PipelinePromptInput.PlanText(plannerOutput), prompt),
            new(PipelinePromptInput.FilesSection, PipelinePromptInput.FilesText(files, options.WholeFileMaxBytes), PipelinePromptInput.Unbounded, null, IsUntrusted: true),
            new(PromptSectionNames.RepositoryContext, repository, Math.Max(1, repositoryBudget), PipelinePromptInput.RepositoryShrinkOrder, IsUntrusted: true),
        };
        if (full)
        {
            sections.Add(Required(PipelinePromptInput.DesignSection, PipelinePromptInput.DesignText(progress.Design!)));
            if (progress.Feedback is { } bounce)
            {
                sections.Add(Required(PipelinePromptInput.PreviousDiffSection, rejected.Diff!));
                sections.Add(FeedbackSection(bounce));
            }
        }
        else if (progress.Feedback is ReviewerOutput review)
        {
            sections.Add(new(PipelinePromptInput.ReviewFeedbackSection, PipelinePromptInput.FeedbackText(review), prompt, null, IsUntrusted: true));
        }

        AddMemory(sections, task, prompt);

        var plan = context.Prompts.CreatePlan(
            full ? PipelinePromptInput.FullImplementerTemplate : PipelinePromptInput.ImplementerTemplate,
            sections, LlmOutputSchemas.For<ImplementerOutput>(), options.ImplementerMaxOutputTokens, options.Temperature);

        // C16: the implementer writes the most output, so it has its own timeout.
        plan = plan with { Timeout = TimeSpan.FromSeconds(options.ImplementerTimeoutSeconds) };

        // P6: the EditSet rules are part of the structured-call validation, so a violation is retried with the C14 feedback
        // and the third invalid answer escalates Blocked through the helper (no stage recorded).
        var call = await CallAsync<ImplementerOutput>(
            execution,
            PipelineStage.Implementer,
            plan,
            output => PipelineOutputValidator.Implementer(output)
                ?? (PipelineOutputValidator.Question(output.MissingContext) is null
                    ? Apply(output.Edits, files, execution.WillBePushed).Error
                    : null),
            cancellationToken);
        if (call.Outcome is { } ended)
        {
            return ended;
        }

        var output = call.Value!;
        var asks = PipelineOutputValidator.Question(output.MissingContext) is not null;
        var recorded = await RecordAsync(
            execution, PipelineStage.Implementer, output, asks ? StageOutcome.MissingContext : StageOutcome.Pass, ReviewFindingKinds.None, call, cancellationToken);
        execution.Changes = asks ? null : Apply(output.Edits, files).Changes;
        return recorded;
    }

    private async Task<AgentRunOutcome?> ReviewerAsync(Execution execution, CancellationToken cancellationToken)
    {
        var judged = await JudgedSectionsAsync(execution, PipelineStage.Reviewer, options.ReviewerMaxOutputTokens, cancellationToken);
        if (judged.Failure is { } failed)
        {
            return failed;
        }

        var plan = execution.Context.Prompts.CreatePlan(
            execution.IsFull ? PipelinePromptInput.FullReviewerTemplate : PipelinePromptInput.ReviewerTemplate,
            judged.Sections!, LlmOutputSchemas.For<ReviewerOutput>(), options.ReviewerMaxOutputTokens, options.Temperature);
        var call = await CallAsync<ReviewerOutput>(execution, PipelineStage.Reviewer, plan, PipelineOutputValidator.Reviewer, cancellationToken);
        if (call.Outcome is { } ended)
        {
            return ended;
        }

        var output = call.Value!;

        // DECISION: findings are kept only with a bounce (the domain refuses them otherwise); a Pass or Blocked answer that names
        // findings is not retried for it. Rejected: an invalid-output retry for a field the outcome ignores.
        var findings = output.Outcome == StageOutcome.Bounce ? output.Findings : ReviewFindingKinds.None;
        return await RecordAsync(execution, PipelineStage.Reviewer, output, output.Outcome, findings, call, cancellationToken);
    }

    // Full only (F2, F3): the change a pending bounce rejected, rendered from the recorded edits (a resumed run has nothing else); null
    // without a bounce.
    private async Task<(string? Diff, AgentRunOutcome? Failure)> RejectedDiffAsync(Execution execution, CancellationToken cancellationToken)
    {
        if (!execution.IsFull || execution.Progress.Feedback is null)
        {
            return (null, null);
        }

        var failure = await ChangesAsync(execution, cancellationToken);
        return failure is null ? (UnifiedDiffRenderer.Render(execution.Changes!), null) : (null, failure);
    }

    // Full only (F4): static validation. Nothing is run; the proposal says so whatever the model writes.
    private async Task<AgentRunOutcome?> TesterAsync(Execution execution, CancellationToken cancellationToken)
    {
        var judged = await JudgedSectionsAsync(execution, PipelineStage.Tester, options.TesterMaxOutputTokens, cancellationToken);
        if (judged.Failure is { } failed)
        {
            return failed;
        }

        var plan = execution.Context.Prompts.CreatePlan(
            PipelinePromptInput.TesterTemplate, judged.Sections!, LlmOutputSchemas.For<TesterOutput>(), options.TesterMaxOutputTokens, options.Temperature);
        var call = await CallAsync<TesterOutput>(execution, PipelineStage.Tester, plan, PipelineOutputValidator.Tester, cancellationToken);
        return call.Outcome
            ?? await RecordAsync(execution, PipelineStage.Tester, call.Value!, call.Value!.Outcome, ReviewFindingKinds.None, call, cancellationToken);
    }

    // The inputs of the two stages that judge the change: the reviewer and, in Full, the tester.
    private async Task<(List<PromptSection>? Sections, AgentRunOutcome? Failure)> JudgedSectionsAsync(
        Execution execution, PipelineStage stage, int maxOutputTokens, CancellationToken cancellationToken)
    {
        var context = execution.Context;
        var task = context.Task;
        var progress = execution.Progress;
        var changed = await ChangesAsync(execution, cancellationToken);
        if (changed is not null)
        {
            return (null, changed);
        }

        var changes = execution.Changes!;
        var diff = UnifiedDiffRenderer.Render(changes);
        log.Detail(context.Run.Id, "diff", diff);

        var prompt = PromptBudget(context.Run, stage, maxOutputTokens);
        var repositoryBudget = (int)Math.Floor(prompt * options.RepositoryContextShare);
        var repository = await RepositoryTextAsync(execution, Query(task), Hints(progress.Plan!), repositoryBudget, cancellationToken);
        var sections = new List<PromptSection>
        {
            Input(execution, PromptSectionNames.Task, PipelinePromptInput.TaskText(task, execution.TaskKey), prompt),
            Input(execution, PipelinePromptInput.InstructionSection, PipelinePromptInput.InstructionText(task), prompt),
            Input(execution, PipelinePromptInput.PlanSection, PipelinePromptInput.PlanText(progress.Plan!), prompt),
        };
        if (execution.IsFull)
        {
            sections.Add(Required(PipelinePromptInput.DesignSection, PipelinePromptInput.DesignText(progress.Design!)));
        }

        sections.AddRange(
        [
            Required(PipelinePromptInput.DiffSection, diff),
            Input(execution, PipelinePromptInput.ImplementerNotesSection, PipelinePromptInput.NotesText(progress.Implementation!), prompt),
            new(PipelinePromptInput.ChangedFilesSection, ChangedContentExcerpt.Render(changes), prompt, PipelinePromptInput.ConversationShrinkOrder, IsUntrusted: true),
            new(PromptSectionNames.RepositoryContext, repository, Math.Max(1, repositoryBudget), PipelinePromptInput.RepositoryShrinkOrder, IsUntrusted: true),
        ]);
        if (stage == PipelineStage.Reviewer && progress.FeedbackForReviewer is { } reported)
        {
            sections.Add(FeedbackSection(reported));
        }

        AddMemory(sections, task, prompt);
        return (sections, null);
    }

    // C10: a section the stage cannot work without: never cut by a section budget and never shrunk (the helper's guard decides).
    private static PromptSection Required(string name, string content) =>
        new(name, content, PipelinePromptInput.Unbounded, null, IsUntrusted: true);

    // The inputs both profiles have. Full never cuts them (R1-01): its smaller shares would drop them although the whole prompt fits.
    // F0: Minimal keeps cutting them to the stage's prompt budget.
    private static PromptSection Input(Execution execution, string name, string content, int promptBudget) => execution.IsFull
        ? Required(name, content)
        : new(name, content, promptBudget, null, IsUntrusted: true);

    private static PromptSection FeedbackSection(object feedback) => feedback is TesterOutput tester
        ? Required(PipelinePromptInput.TestFeedbackSection, PipelinePromptInput.TestFeedbackText(tester))
        : Required(PipelinePromptInput.ReviewFeedbackSection, PipelinePromptInput.FeedbackText((ReviewerOutput)feedback));

    // The last Pass (NextStage null): the proposal from the validated edits; no effects, the task moves are choreography (P5).
    private async Task<AgentRunOutcome?> CompleteAsync(Execution execution, CancellationToken cancellationToken)
    {
        var progress = execution.Progress;
        var changed = await ChangesAsync(execution, cancellationToken);
        if (changed is not null)
        {
            return changed;
        }

        var diff = UnifiedDiffRenderer.Render(execution.Changes!);
        var editsJson = JsonSerializer.Serialize(progress.Implementation!.Edits, LlmJson.Options);

        // F4, C6: in Full the fixed line stands before the tester's text, so no model text can claim that something was run.
        var testSummary = execution.IsFull
            ? $"{ChangeProposal.StaticValidationOnly}\n\n{progress.Validation!.TestSummary.Trim()}"
            : ChangeProposal.TestsNotExecuted;
        var proposal = ChangeProposal.Create(
            progress.Plan!.Plan.Trim(),
            execution.IsFull ? progress.Design!.DesignNotes.Trim() : string.Empty,
            diff,
            testSummary,
            editsJson,
            execution.BaseCommit,
            execution.Branch,
            execution.Context.Clock.GetUtcNow());
        return proposal.IsSuccess
            ? AgentRunOutcome.Succeeded(proposal.Value)
            : AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
    }

    // C8: before the reviewer (or the proposal) of a resumed attempt the last implementer edits are re-validated and re-rendered
    // against the same base commit. DECISION: edits that no longer validate (the clone lost the commit's files) fail the run with
    // the generic reason. Rejected: running the implementer again, which would re-run a recorded stage.
    private async Task<AgentRunOutcome?> ChangesAsync(Execution execution, CancellationToken cancellationToken)
    {
        if (execution.Changes is not null)
        {
            return null;
        }

        if (execution.Progress.Plan is null || execution.Progress.Implementation is not { } implementation)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        var read = await ReadFilesAsync(execution, cancellationToken);
        if (read.Failure is { } failed)
        {
            return failed;
        }

        var applied = Apply(implementation.Edits, read.Files!);
        if (!applied.IsValid)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        execution.Changes = applied.Changes;
        return null;
    }

    // DECISION (G6): only a new answer of the implementer meets the rules of a push. Edits that are recorded already were valid when they were
    // made; if agent push was turned on since, the change builder refuses them with the code that says why, not this run.
    private EditSetResult Apply(
        IReadOnlyList<ProposedEdit?> edits, IReadOnlyList<RepositoryFileState> files, bool willBePushed = false) =>
        EditSet.Apply(edits, files, options.MaxEditBytes, options.WholeFileMaxBytes, willBePushed);

    private async Task<(IReadOnlyList<RepositoryFileState>? Files, AgentRunOutcome? Failure)> ReadFilesAsync(
        Execution execution, CancellationToken cancellationToken)
    {
        var paths = execution.Progress.Plan!.FilesToChange;
        var read = await fileReader.ReadAsync(execution.Context.ProjectId, execution.BaseCommit, paths, options.MaxFileBytes, cancellationToken);
        if (read.IsFailure)
        {
            return (null, ReadFailure(read.Error.Code));
        }

        // The port answers one state per path in the same order; anything else is a reader bug.
        return read.Value.Count == paths.Count && read.Value.Select(f => f.Path).SequenceEqual(paths, StringComparer.Ordinal)
            ? (read.Value, null)
            : (null, AgentRunOutcome.Failed(AgentRunReasons.Unexpected));
    }

    private static AgentRunOutcome ReadFailure(string code) => AgentRunOutcome.Failed(
        code == ProjectErrors.RepositoryNotSynced.Code ? AgentRunReasons.RepositoryNotSynced : AgentRunReasons.Unexpected);

    private async Task<StageCall<T>> CallAsync<T>(
        Execution execution, PipelineStage stage, PromptPlan plan, Func<T, string?> validate, CancellationToken cancellationToken)
        where T : class
    {
        var run = execution.Context.Run;
        var before = run.TokenUsage;
        var started = execution.Context.Clock.GetTimestamp();
        var result = await execution.Context.Calls.CallAsync(run, plan, validate, cancellationToken);
        var latency = execution.Context.Clock.GetElapsedTime(started);
        var usage = TokenUsage.Create(
            Math.Max(0, run.TokenUsage.Input - before.Input), Math.Max(0, run.TokenUsage.Output - before.Output)).Value;
        if (result.IsSuccess)
        {
            return new StageCall<T>(result.Value, null, usage, latency, plan.Template.ToString());
        }

        var ended = result.Outcome;
        var outcomeClass = ended.EscalationKind is { } kind ? $"{ended.Kind}:{kind}" : ended.Kind.ToString();
        log.Information(StageEndedEvent, run.Id, Detail(run, stage, execution.Progress.CycleOf(stage) + 1, usage, latency, outcomeClass));
        return new StageCall<T>(null, ended, usage, latency, plan.Template.ToString());
    }

    private async Task<AgentRunOutcome?> RecordAsync<T>(
        Execution execution,
        PipelineStage stage,
        T output,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        StageCall<T> call,
        CancellationToken cancellationToken)
        where T : class
    {
        var run = execution.Context.Run;
        var result = await execution.Context.RecordStageAsync(stage, output, outcome, findings, call.Usage, call.Template, cancellationToken);
        if (!result.Recorded)
        {
            log.Warning(StageNotRecordedEvent, run.Id, stage.ToString());
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        execution.Progress.Add(stage, outcome, output);
        var cycle = execution.Progress.CycleOf(stage);
        log.Information(StageCompletedEvent, run.Id, Detail(run, stage, cycle, call.Usage, call.Latency, outcome.ToString()));

        switch (result.Status)
        {
            case AgentRunStatus.Running:
                execution.Next = result.NextStage;
                return null;
            case AgentRunStatus.Escalated:
                var kind = result.Escalation ?? EscalationKind.Blocked;
                return AgentRunOutcome.Escalated(kind, EscalationReason(kind, stage, run.Limits));
            default:
                // Another writer finished the row meanwhile (it is terminal); the executor's finish step only reports it.
                return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }
    }

    // The same fixed texts the domain writes on the row (AgentRun.ApplyOutcome); never model output.
    private static string EscalationReason(EscalationKind kind, PipelineStage stage, RunLimits limits) => kind switch
    {
        EscalationKind.MissingContext => AgentRunReasons.MissingContext,
        EscalationKind.Blocked => $"The {stage} stage was blocked.",
        EscalationKind.ReviewLoopLimit => string.Create(
            CultureInfo.InvariantCulture, $"The reviewer bounced more than {limits.MaxReviewCycles} times."),
        EscalationKind.TestLoopLimit => string.Create(
            CultureInfo.InvariantCulture, $"The tester bounced more than {limits.MaxTestCycles} times."),
        EscalationKind.StageLimit => string.Create(
            CultureInfo.InvariantCulture, $"The pipeline used all {limits.MaxStageExecutions} allowed stage executions."),
        EscalationKind.TokenBudget => AgentRunReasons.TokenBudgetExceeded,
        _ => AgentRunReasons.Unexpected,
    };

    private static string Detail(AgentRun run, PipelineStage stage, int cycle, TokenUsage usage, TimeSpan latency, string outcome) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"attempt={run.Attempt} stage={stage} cycle={cycle} model={run.Model ?? "unknown"} tokensIn={usage.Input} tokensOut={usage.Output} latencyMs={(long)latency.TotalMilliseconds} outcome={outcome}");

    private static int PromptBudget(AgentRun run, PipelineStage stage, int maxOutputTokens) => PipelineStageBudget.PromptBudget(
        PipelineStageBudget.CallBudget(run.TokenBudget, run.TokenUsage.Total, stage, run.Limits.Profile), maxOutputTokens);

    // C17: the memory section, bounded by the memory share of the stage's prompt budget; always untrusted, shrunk last.
    private void AddMemory(List<PromptSection> sections, TaskItem task, int prompt)
    {
        var budget = Math.Max(1, (int)Math.Floor(prompt * runtimeOptions.MemoryShare));
        if (memory.Build(task, budget) is { } section)
        {
            // DECISION: the handler pins the name, the trust flag and the shrink order whatever the provider returned, so a
            // provider bug can never turn memory into trusted text. Rejected: trusting the section as given.
            sections.Add(section with
            {
                Name = PromptSectionNames.Memory,
                IsUntrusted = true,
                ShrinkOrder = PipelinePromptInput.MemoryShrinkOrder,
                TokenBudget = Math.Max(1, section.TokenBudget),
            });
        }
    }

    private static string Query(TaskItem task) => $"{task.Title}\n{task.Description}\n{PipelinePromptInput.Instruction(task)}".Trim();

    private static List<string> Hints(PlannerOutput plan) =>
        [.. plan.FilesToRead.Concat(plan.FilesToChange).Distinct(StringComparer.Ordinal).Take(RepositoryContextRequest.MaxPathHints)];

    // As the analyst (R7): context only from a successfully synced link, within its share; never triggers a sync. DECISION: the
    // context is read on the default branch (null in the request); the files to change come from the exact base commit, so the
    // context is a hint only. Rejected: passing the working branch, which the clone often does not have.
    private async Task<string> RepositoryTextAsync(
        Execution execution, string query, IReadOnlyList<string> hints, int budget, CancellationToken cancellationToken)
    {
        var runId = execution.Context.Run.Id;
        if (execution.Project.RepositoryLink is not { HasSuccessfulSync: true } link || budget < 1)
        {
            return PipelinePromptInput.NoRepositoryContext;
        }

        var request = RepositoryContextRequest.Create(
            execution.Context.ProjectId, null, query, Math.Min(budget, RepositoryContextRequest.MaxTokenBudget), hints);
        if (request.IsFailure)
        {
            log.Warning(RepositoryContextUnavailableEvent, runId, request.Error.Code);
            return PipelinePromptInput.NoRepositoryContext;
        }

        var result = await repositoryContext.GetContextAsync(request.Value, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error.Code != ProjectErrors.RepositoryNotSynced.Code)
            {
                log.Warning(RepositoryContextUnavailableEvent, runId, result.Error.Code);
            }

            return PipelinePromptInput.NoRepositoryContext;
        }

        return $"Commit: {result.Value.Commit}\nBranch: {link.DefaultBranch.Value}\n\n{result.Value.Context}";
    }

    private sealed record StageCall<T>(T? Value, AgentRunOutcome? Outcome, TokenUsage Usage, TimeSpan Latency, string Template)
        where T : class;

    /// <summary>The state of one execution: the base, the recorded stages, the rendered edits and the stage to run next.</summary>
    private sealed class Execution(AgentRunContext context, Project project)
    {
        public AgentRunContext Context { get; } = context;

        public Project Project { get; } = project;

        /// <summary>G6: with agent push on, the edits will be pushed, so <see cref="EditSet"/> has more rules. Read when the run starts.</summary>
        public bool WillBePushed { get; } = project.RepositoryLink is { AllowAgentPush: true };

        public string TaskKey { get; } = $"{project.Key.Value}-{context.Task.Number}";

        public string BaseCommit { get; set; } = string.Empty;

        public BranchName? Branch { get; set; }

        /// <summary>F0: the profile the run was queued with, never the configured one.</summary>
        public bool IsFull { get; } = context.Run.Limits.Profile == PipelineProfile.Full;

        /// <summary>The recorded stages: the executor's read at start, then every stage this execution records.</summary>
        public PipelineProgress Progress { get; } = PipelineProgress.From(context.Run);

        public PipelineStage? Next { get; set; } = context.Run.NextStage;

        /// <summary>The validated changes of the last recorded edits; null until rendered in this execution.</summary>
        public IReadOnlyList<FileChange>? Changes { get; set; }
    }
}
