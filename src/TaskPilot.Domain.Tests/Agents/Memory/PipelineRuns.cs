using System.Text.Json;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Agents.Memory;

/// <summary>Pipeline runs in each terminal state with realistic stage outputs (camelCase JSON of the C9 records).</summary>
internal static class PipelineRuns
{
    public static readonly DateTimeOffset Start = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    public const string Commit = "0123456789abcdef0123456789abcdef01234567";

    public const string PlannerOutput =
        """{"plan":"Change the greeting in README.\nAdd an e2e note file.\nKeep the rest.\nFourth line not in the headline.","steps":["Edit README","Create the note"],"filesToRead":["README"],"filesToChange":["README","docs/taskpilot-e2e.md"],"missingContext":null}""";

    public const string ImplementerOutput =
        """{"edits":[{"path":"README","kind":"modify","search":"Hello World!","replace":"Hello TaskPilot!","content":null},{"path":"README","kind":"modify","search":"TaskPilot!","replace":"TaskPilot!!","content":null},{"path":"docs/taskpilot-e2e.md","kind":"create","search":null,"replace":null,"content":"note"}],"notes":"Two files.","missingContext":null}""";

    public const string ReviewerPass =
        """{"outcome":"pass","findings":[],"rationale":"The **change** matches the `plan`.\nNo risk.","comments":[]}""";

    public const string ReviewerBounce =
        """{"outcome":"bounce","findings":["other"],"rationale":"Missing the note file.","comments":[{"path":"README","note":"Fix"}]}""";

    public const string PlannerMissing =
        """{"plan":"Cannot plan yet.","steps":[],"filesToRead":[],"filesToChange":[],"missingContext":"Which greeting should the README show?"}""";

    public const string EditsJson =
        """[{"path":"README","kind":"modify","search":"Hello World!","replace":"Hello TaskPilot!","content":null},{"path":"README","kind":"modify","search":"TaskPilot!","replace":"TaskPilot!!","content":null},{"path":"docs/taskpilot-e2e.md","kind":"create","search":null,"replace":null,"content":"note"}]""";

    private static readonly TokenUsage StageUsage = TokenUsage.Create(100, 20).Value;

    public static AgentRun Running(TaskItemId taskId, int budget = 10_000, AgentRunKind kind = AgentRunKind.Pipeline,
        PipelineProfile profile = PipelineProfile.Minimal)
    {
        var run = AgentRun.Queue(taskId, kind, budget, RunLimits.Create(profile: profile).Value, Actor.Human(UserId.New()), Start).Value;
        TaskTestData.AssertSuccess(run.Start(Start.AddSeconds(1)));
        if (kind == AgentRunKind.Pipeline)
        {
            TaskTestData.AssertSuccess(run.RecordBase(Commit, BranchName.Create("tp-1-fix").Value));
        }

        TaskTestData.AssertSuccess(run.AddUsage(TokenUsage.Zero, "qwen2.5-coder:7b", Start.AddSeconds(2)));
        return run;
    }

    public static void Stage(AgentRun run, PipelineStage stage, string output, StageOutcome outcome = StageOutcome.Pass,
        ReviewFindingKinds findings = ReviewFindingKinds.None) =>
        TaskTestData.AssertSuccess(run.RecordStage(stage, output, outcome, findings, StageUsage, Start.AddSeconds(10), $"{stage.ToString().ToLowerInvariant()}.v1"));

    public static AgentRun Succeeded(TaskItemId taskId)
    {
        var run = Running(taskId);
        Stage(run, PipelineStage.Planner, PlannerOutput);
        Stage(run, PipelineStage.Implementer, ImplementerOutput);
        Stage(run, PipelineStage.Reviewer, ReviewerBounce, StageOutcome.Bounce, ReviewFindingKinds.Other);
        Stage(run, PipelineStage.Implementer, ImplementerOutput);
        Stage(run, PipelineStage.Reviewer, ReviewerPass);
        var proposal = ChangeProposal.Create(
            "Change the greeting in README.", string.Empty, "diff --git a/README b/README\n", ChangeProposal.TestsNotExecuted, EditsJson,
            Commit, BranchName.Create("tp-1-fix").Value, Start.AddMinutes(1)).Value;
        TaskTestData.AssertSuccess(run.Succeed(proposal, Start.AddMinutes(1)));
        return run;
    }

    /// <summary>A Full run with one tester bounce.</summary>
    public static AgentRun Full(TaskItemId taskId, string designNotes, string testSummary)
    {
        var run = Running(taskId, profile: PipelineProfile.Full);
        Stage(run, PipelineStage.Planner, PlannerOutput);
        Stage(run, PipelineStage.Architect, JsonSerializer.Serialize(new { designNotes }));
        Stage(run, PipelineStage.Implementer, ImplementerOutput);
        Stage(run, PipelineStage.Reviewer, ReviewerPass);
        Stage(run, PipelineStage.Tester, JsonSerializer.Serialize(new { outcome = "bounce", testSummary = "First." }), StageOutcome.Bounce);
        Stage(run, PipelineStage.Implementer, ImplementerOutput);
        Stage(run, PipelineStage.Reviewer, ReviewerPass);
        Stage(run, PipelineStage.Tester, JsonSerializer.Serialize(new { outcome = "pass", testSummary }));
        var proposal = ChangeProposal.Create(
            "Change the greeting in README.", designNotes, "diff --git a/README b/README\n",
            ChangeProposal.StaticValidationOnly + "\n\n" + testSummary, EditsJson,
            Commit, BranchName.Create("tp-1-fix").Value, Start.AddMinutes(1)).Value;
        TaskTestData.AssertSuccess(run.Succeed(proposal, Start.AddMinutes(1)));
        return run;
    }

    public static AgentRun EscalatedMissingContext(TaskItemId taskId)
    {
        var run = Running(taskId);
        Stage(run, PipelineStage.Planner, PlannerMissing, StageOutcome.MissingContext);
        return run;
    }

    public static AgentRun EscalatedLoopLimit(TaskItemId taskId)
    {
        var run = Running(taskId);
        Stage(run, PipelineStage.Planner, PlannerOutput);
        for (var i = 0; i < 4; i++)
        {
            Stage(run, PipelineStage.Implementer, ImplementerOutput);
            Stage(run, PipelineStage.Reviewer, ReviewerBounce, StageOutcome.Bounce, ReviewFindingKinds.Other);
        }

        return run;
    }

    public static AgentRun CancelledWithoutStages(TaskItemId taskId)
    {
        var run = AgentRun.Queue(taskId, AgentRunKind.Pipeline, 10_000, RunLimits.Default, Actor.Human(UserId.New()), Start).Value;
        TaskTestData.AssertSuccess(run.RequestCancellation(UserId.New(), Start.AddSeconds(3)));
        return run;
    }

    public static AgentRun Failed(TaskItemId taskId, string reason = AgentRunReasons.ProviderUnavailable)
    {
        var run = Running(taskId);
        Stage(run, PipelineStage.Planner, PlannerOutput);
        TaskTestData.AssertSuccess(run.Fail(reason, Start.AddMinutes(2)));
        return run;
    }
}
