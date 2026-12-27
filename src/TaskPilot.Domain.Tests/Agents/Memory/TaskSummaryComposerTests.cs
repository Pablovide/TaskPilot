using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Memory;

/// <summary>P4, C15 (ADR 0128): the deterministic run summary for every terminal state, its outcome mapping and its cap.</summary>
public sealed class TaskSummaryComposerTests
{
    private readonly TaskItem _task = TaskTestData.TaskIn(TaskStatus.Doing);
    private readonly Reassignment _handover;

    public TaskSummaryComposerTests()
    {
        TaskTestData.AssertSuccess(_task.Reassign(
            Actor.Agent(), TaskTestData.Human(), "Please do it", "Fix the login redirect after sign-in.", TaskTestData.Branch("tp-1-fix"),
            TaskTestData.Now));
        _handover = _task.Reassignments[^1];
    }

    [Fact]
    public void SummarySucceededCompletedWithFilesAndReview()
    {
        var run = PipelineRuns.Succeeded(_task.Id);

        var summary = TaskSummaryComposer.Compose(run, _task, _handover);

        Assert.Equal(SummaryOutcome.Completed, summary.Outcome);
        Assert.Equal("Pipeline run completed: proposal changes 2 files, review passed after 1 review loop.", summary.Headline);
        var lines = summary.Body.Split('\n');
        Assert.Equal(summary.Headline, lines[0]);
        Assert.Equal(
            [
                summary.Headline,
                "Outcome: Completed",
                "Run status: Succeeded",
                "Instruction: Fix the login redirect after sign-in.",
                "Plan: Change the greeting in README. Add an e2e note file. Keep the rest.",
                "Files: README (Modify, 2 edits); docs/taskpilot-e2e.md (Create, 1 edit)",
                "Review: Pass. The change matches the plan. No risk.",
                "Review loops: 1 of 3",
                "Tokens: 600 (input 500, output 100) of 10000",
                "Model: qwen2.5-coder:7b",
                "Base commit: " + PipelineRuns.Commit,
                "Branch: tp-1-fix",
            ],
            lines);
    }

    [Fact]
    public void FullRunSummaryIncludesDesignNotesAndStaticValidation()
    {
        var run = PipelineRuns.Full(_task.Id, "Keep the `greeting`\non line one.", "All tests pass.\nRead README.");

        var summary = TaskSummaryComposer.Compose(run, _task, _handover);

        var lines = summary.Body.Split('\n');
        Assert.Equal(
            [
                summary.Headline,
                "Outcome: Completed",
                "Run status: Succeeded",
                "Review loops: 0 of 3",
                "Test loops: 1 of 3",
                "Tokens: 960 (input 800, output 160) of 10000",
                "Model: qwen2.5-coder:7b",
                "Base commit: " + PipelineRuns.Commit,
                "Branch: tp-1-fix",
                "Instruction: Fix the login redirect after sign-in.",
                "Plan: Change the greeting in README. Add an e2e note file. Keep the rest.",
                "Design: Keep the greeting on line one.",
                "Review: Pass. The change matches the plan. No risk.",
                "Validation: " + ChangeProposal.StaticValidationOnly + " Pass. All tests pass. Read README.",
                "Files: README (Modify, 2 edits); docs/taskpilot-e2e.md (Create, 1 edit)",
            ],
            lines);

        // Long model text is cut; the stored summary passes the domain cap.
        var longRun = PipelineRuns.Full(_task.Id, new string('d', 6000), new string('t', 3000));
        var body = TaskSummaryComposer.Compose(longRun, _task, _handover).Body;
        Assert.True(body.Length <= TaskSummary.BodyMaxLength);
        Assert.Contains("\nDesign: " + new string('d', TaskSummaryComposer.RationaleMaxLength - 3) + "...\n", body, StringComparison.Ordinal);
        Assert.Contains(new string('t', TaskSummaryComposer.RationaleMaxLength - 3) + "...\n", body, StringComparison.Ordinal);

        // A run that ends before those stages says so.
        var early = PipelineRuns.Running(_task.Id, profile: PipelineProfile.Full);
        PipelineRuns.Stage(early, PipelineStage.Planner, PipelineRuns.PlannerOutput);
        TaskTestData.AssertSuccess(early.Fail(AgentRunReasons.TimedOut, PipelineRuns.Start.AddMinutes(5)));
        var earlyBody = TaskSummaryComposer.Compose(early, _task, _handover).Body;
        Assert.Contains("\nDesign: none\n", earlyBody, StringComparison.Ordinal);
        Assert.Contains("\nValidation: none\n", earlyBody, StringComparison.Ordinal);
    }

    [Fact]
    public void FullRunSummaryKeepsTheReasonWithManyFiles()
    {
        static string Json(object value) => System.Text.Json.JsonSerializer.Serialize(value);
        var edits = Json(new
        {
            edits = Enumerable.Range(0, 30).Select(i => new { path = $"src/{new string('f', 180)}{i}.cs", kind = "create", content = "x" }),
            notes = string.Empty,
        });
        var bounce = Json(new { outcome = "bounce", testSummary = new string('t', 3000) });
        var run = PipelineRuns.Running(_task.Id, profile: PipelineProfile.Full);
        PipelineRuns.Stage(run, PipelineStage.Planner, Json(new { plan = new string('p', 6000) }));
        PipelineRuns.Stage(run, PipelineStage.Architect, Json(new { designNotes = new string('d', 6000) }));
        for (var i = 0; i < 4; i++)
        {
            PipelineRuns.Stage(run, PipelineStage.Implementer, edits);
            PipelineRuns.Stage(run, PipelineStage.Reviewer, Json(new { outcome = "pass", rationale = new string('r', 3000) }));
            PipelineRuns.Stage(run, PipelineStage.Tester, bounce, StageOutcome.Bounce);
        }

        var body = TaskSummaryComposer.Compose(run, _task, _handover).Body;

        Assert.Equal(EscalationKind.TestLoopLimit, run.EscalationKind);
        Assert.Equal(TaskSummary.BodyMaxLength, body.Length);
        Assert.Contains("\nEscalation: TestLoopLimit. The tester bounced more than 3 times.\n", body, StringComparison.Ordinal);
        Assert.Contains("\nTest loops: 3 of 3\n", body, StringComparison.Ordinal);
        Assert.Contains($"\nTokens: {run.TokenUsage.Total} (", body, StringComparison.Ordinal);
        Assert.Contains("\nModel: qwen2.5-coder:7b\n", body, StringComparison.Ordinal);
        Assert.Contains("\nBase commit: " + PipelineRuns.Commit + "\n", body, StringComparison.Ordinal);
        Assert.Contains("\nBranch: tp-1-fix\n", body, StringComparison.Ordinal);

        // Only the file list is cut: the tester's text is still whole up to its own limit.
        Assert.Contains("\nValidation: " + ChangeProposal.StaticValidationOnly + " Bounce. ttt", body, StringComparison.Ordinal);
        Assert.StartsWith("Files: src/fff", body.Split('\n')[^1], StringComparison.Ordinal);
        Assert.EndsWith("...", body, StringComparison.Ordinal);
    }

    [Fact]
    public void MinimalRunSummaryIsUnchanged()
    {
        var body = TaskSummaryComposer.Compose(PipelineRuns.Succeeded(_task.Id), _task, _handover).Body;

        Assert.Equal(
            "Pipeline run completed: proposal changes 2 files, review passed after 1 review loop.\n"
            + "Outcome: Completed\nRun status: Succeeded\nInstruction: Fix the login redirect after sign-in.\n"
            + "Plan: Change the greeting in README. Add an e2e note file. Keep the rest.\n"
            + "Files: README (Modify, 2 edits); docs/taskpilot-e2e.md (Create, 1 edit)\n"
            + "Review: Pass. The change matches the plan. No risk.\nReview loops: 1 of 3\n"
            + "Tokens: 600 (input 500, output 100) of 10000\nModel: qwen2.5-coder:7b\n"
            + "Base commit: " + PipelineRuns.Commit + "\nBranch: tp-1-fix",
            body);
    }

    [Fact]
    public void SummaryEscalatedWithStagesPartial()
    {
        var run = PipelineRuns.EscalatedLoopLimit(_task.Id);

        var summary = TaskSummaryComposer.Compose(run, _task, _handover);

        Assert.Equal(SummaryOutcome.Partial, summary.Outcome);
        Assert.Equal("Pipeline run escalated (ReviewLoopLimit) after 9 stages.", summary.Headline);
        Assert.Contains("\nEscalation: ReviewLoopLimit. The reviewer bounced more than 3 times.\n", summary.Body, StringComparison.Ordinal);
        Assert.Contains("\nReview: Bounce. Missing the note file.\n", summary.Body, StringComparison.Ordinal);
        Assert.Contains("\nReview loops: 3 of 3\n", summary.Body, StringComparison.Ordinal);
        Assert.Contains("(last implementer attempt, not proposed)", summary.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void SummaryEscalatedMissingContextCarriesTheQuestionAsData()
    {
        var run = PipelineRuns.EscalatedMissingContext(_task.Id);

        var summary = TaskSummaryComposer.Compose(run, _task, _handover);

        Assert.Equal(SummaryOutcome.Partial, summary.Outcome);
        Assert.Contains("\nMissing context: Which greeting should the README show?\n", summary.Body, StringComparison.Ordinal);
        Assert.Contains("\nEscalation: MissingContext. " + AgentRunReasons.MissingContext + "\n", summary.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void SummaryCancelledWithoutStagesFailed()
    {
        var run = PipelineRuns.CancelledWithoutStages(_task.Id);

        var summary = TaskSummaryComposer.Compose(run, _task, _handover);

        Assert.Equal(SummaryOutcome.Failed, summary.Outcome);
        Assert.Equal("Pipeline run cancelled after 0 stages.", summary.Headline);
        Assert.Contains("\nPlan: none\n", summary.Body, StringComparison.Ordinal);
        Assert.Contains("\nBase commit: none\n", summary.Body, StringComparison.Ordinal);
        Assert.EndsWith("\nBranch: tp-1-fix", summary.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void SummaryCancelledWithStagesPartial()
    {
        var run = PipelineRuns.Running(_task.Id);
        PipelineRuns.Stage(run, PipelineStage.Planner, PipelineRuns.PlannerOutput);
        TaskTestData.AssertSuccess(run.Cancel(TaskTestData.Human(), PipelineRuns.Start.AddMinutes(1)));

        Assert.Equal(SummaryOutcome.Partial, TaskSummaryComposer.Compose(run, _task, _handover).Outcome);
    }

    [Fact]
    public void SummaryFailedFailedWithReason()
    {
        var run = PipelineRuns.Failed(_task.Id);

        var summary = TaskSummaryComposer.Compose(run, _task, _handover);

        Assert.Equal(SummaryOutcome.Failed, summary.Outcome);
        Assert.Equal("Pipeline run failed after 1 stage: " + AgentRunReasons.ProviderUnavailable, summary.Headline);
        Assert.Contains("\nFailure: " + AgentRunReasons.ProviderUnavailable + "\n", summary.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Escalation:", summary.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void SummaryCappedAt4000PlainText()
    {
        var instruction = "Do `this` **now**\r\n\t" + new string('x', 5000);
        var task = TaskTestData.TaskIn(TaskStatus.Doing);
        TaskTestData.AssertSuccess(task.Reassign(
            Actor.Agent(), TaskTestData.Human(), "note", instruction, TaskTestData.Branch(), TaskTestData.Now));
        var run = PipelineRuns.Running(task.Id, budget: 100_000);
        var longPlan = "{\"plan\":\"" + string.Concat(Enumerable.Repeat("Plan line with `code` and *stars*.\\n", 300)) + "\",\"steps\":[\"a\"],\"filesToRead\":[],\"filesToChange\":[\"README\"],\"missingContext\":null}";
        PipelineRuns.Stage(run, PipelineStage.Planner, longPlan);
        var manyFiles = "{\"edits\":[" + string.Join(',', Enumerable.Range(0, 30).Select(i => $"{{\"path\":\"src/{new string('f', 150)}{i}.cs\",\"kind\":\"create\",\"search\":null,\"replace\":null,\"content\":\"x\"}}")) + "],\"notes\":\"\",\"missingContext\":null}";
        PipelineRuns.Stage(run, PipelineStage.Implementer, manyFiles);
        TaskTestData.AssertSuccess(run.Fail(AgentRunReasons.TimedOut, PipelineRuns.Start.AddMinutes(5)));

        var summary = TaskSummaryComposer.Compose(run, task, task.Reassignments[^1]);

        Assert.True(summary.Body.Length <= TaskSummary.BodyMaxLength, summary.Body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.EndsWith("...", summary.Body, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', summary.Body);
        Assert.DoesNotContain('\t', summary.Body);
        Assert.DoesNotContain('`', summary.Body);
        Assert.DoesNotContain('*', summary.Body);
        var instructionLine = summary.Body.Split('\n').Single(l => l.StartsWith("Instruction: ", StringComparison.Ordinal));
        Assert.Equal("Instruction: ".Length + TaskSummaryComposer.InstructionMaxLength, instructionLine.Length);
        Assert.StartsWith("Instruction: Do this now xxx", instructionLine, StringComparison.Ordinal);
        // The stored summary passes the domain cap.
        TaskTestData.AssertSuccess(task.AddSummary(Actor.Agent(), summary.Body, summary.Outcome, TaskTestData.Later, run.Id));
    }

    [Fact]
    public void SummaryOfUnreadableStageOutputStillComposes()
    {
        var run = PipelineRuns.Running(_task.Id);
        PipelineRuns.Stage(run, PipelineStage.Planner, "not json");
        TaskTestData.AssertSuccess(run.Fail(AgentRunReasons.Unexpected, PipelineRuns.Start.AddMinutes(1)));

        var summary = TaskSummaryComposer.Compose(run, _task, null);

        Assert.Contains("\nPlan: none\n", summary.Body, StringComparison.Ordinal);
        Assert.Contains("\nInstruction: none\n", summary.Body, StringComparison.Ordinal);
    }
}
