using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Runs.RunTestData;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>3.8 WS0: MissingContext (C4), usage counting (C5), stage fields and event (C6), base (C10), proposal on success.</summary>
public sealed class StageRecordingTests
{
    [Theory]
    [InlineData(PipelineStage.Planner)]
    [InlineData(PipelineStage.Implementer)]
    public void RecordStageMissingContextPlannerAndImplementerEscalatesMissingContextWithFixedReason(PipelineStage stage)
    {
        var run = Running(limits: RunLimits.Default);
        if (stage == PipelineStage.Implementer)
        {
            Pass(run, PipelineStage.Planner);
        }

        run.ClearDomainEvents();

        Ok(run.RecordStage(stage, """{"missingContext":"Which database?"}""", StageOutcome.MissingContext, ReviewFindingKinds.None, Usage(), Now));

        Assert.Equal(AgentRunStatus.Escalated, run.Status);
        Assert.Equal(EscalationKind.MissingContext, run.EscalationKind);
        Assert.Equal(AgentRunReasons.MissingContext, run.FailureReason);
        Assert.DoesNotContain("database", run.FailureReason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(StageOutcome.MissingContext, run.Stages[^1].Outcome);
        Assert.Equal(stage, run.Stages[^1].Stage);
        var changed = Assert.Single(run.DomainEvents.OfType<AgentRunStatusChanged>());
        Assert.Equal(EscalationKind.MissingContext, changed.EscalationKind);
    }

    [Fact]
    public void RecordStageMissingContextOnReviewerFails()
    {
        var run = Running(limits: RunLimits.Default);
        Pass(run, PipelineStage.Planner, PipelineStage.Implementer);

        var result = Record(run, PipelineStage.Reviewer, StageOutcome.MissingContext);

        Assert.Equal(AgentErrors.StageCannotAskForContext, result.Error);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(PipelineStage.Reviewer, run.NextStage);
        Assert.Equal(2, run.TotalStageExecutions);
    }

    [Fact]
    public void RecordStageMissingContextOnFullProfileArchitectOrTesterFails()
    {
        var run = Running(limits: FullLimits);
        Pass(run, PipelineStage.Planner);

        Assert.Equal(AgentErrors.StageCannotAskForContext, Record(run, PipelineStage.Architect, StageOutcome.MissingContext).Error);
    }

    [Fact]
    public void RecordStageWithoutCountingUsageKeepsRunTotalAndBudget()
    {
        var run = Running(budget: 100, limits: RunLimits.Default);
        Ok(run.AddUsage(Usage(30, 30), "m", Now));
        var before = run.TokenUsage;

        // 90 tokens would overrun the remaining 40 if counted; the helper already counted them (C5).
        Ok(run.RecordStage(PipelineStage.Planner, "{}", StageOutcome.Pass, ReviewFindingKinds.None, Usage(45, 45), Now, "planner.v1", countUsage: false));

        Assert.Equal(before, run.TokenUsage);
        Assert.Equal(AgentRunStatus.Running, run.Status);
        Assert.Equal(90, run.Stages[^1].TokenUsage.Total);
        Assert.Equal(PipelineStage.Implementer, run.NextStage);
    }

    [Fact]
    public void RecordStageCountingUsageStillAddsAndChecksTheBudget()
    {
        var run = Running(budget: 100, limits: RunLimits.Default);

        Assert.Equal(AgentErrors.TokenBudgetExceeded, run.RecordStage(PipelineStage.Planner, "{}", StageOutcome.Pass, ReviewFindingKinds.None, Usage(60, 60), Now).Error);
        Assert.Equal(EscalationKind.TokenBudget, run.EscalationKind);
        Assert.Empty(run.Stages);
    }

    [Fact]
    public void RecordStageStoresPromptTemplateAndRaisesAgentStageRecorded()
    {
        var run = Running(limits: RunLimits.Default);
        Ok(run.AddUsage(Usage(1, 1), "llama3.1", Now));
        run.ClearDomainEvents();
        var at = Now.AddMinutes(2);

        Ok(run.RecordStage(PipelineStage.Planner, """{"plan":"p"}""", StageOutcome.Pass, ReviewFindingKinds.None, Usage(3, 4), at, " planner.v1 ", countUsage: false));

        var stage = Assert.Single(run.Stages);
        Assert.Equal("planner.v1", stage.PromptTemplate);
        var raised = Assert.IsType<AgentStageRecorded>(Assert.Single(run.DomainEvents));
        Assert.Equal(run.Id, raised.RunId);
        Assert.Equal(run.TaskItemId, raised.TaskItemId);
        Assert.Equal(PipelineStage.Planner, raised.Stage);
        Assert.Equal(1, raised.Cycle);
        Assert.Equal(StageOutcome.Pass, raised.Outcome);
        Assert.Equal(ReviewFindingKinds.None, raised.Findings);
        Assert.Equal(7, raised.Usage.Total);
        Assert.Equal("planner.v1", raised.PromptTemplate);
        Assert.Equal("llama3.1", raised.Model);
        Assert.Equal(at, raised.OccurredAt);
    }

    [Fact]
    public void RecordStageEscalatingStageRaisesTheStageEventBeforeTheStatusChange()
    {
        var run = Running(limits: RunLimits.Default);

        Ok(Record(run, PipelineStage.Planner, StageOutcome.Blocked));

        Assert.Collection(
            run.DomainEvents,
            e => Assert.IsType<AgentStageRecorded>(e),
            e => Assert.IsType<AgentRunStatusChanged>(e));
    }

    [Fact]
    public void RecordStagePromptTemplateOverTheColumnCapThrows()
    {
        var run = Running(limits: RunLimits.Default);

        Assert.Throws<ArgumentOutOfRangeException>(() => run.RecordStage(
            PipelineStage.Planner, "{}", StageOutcome.Pass, ReviewFindingKinds.None, Usage(), Now, new string('t', AgentRun.PromptTemplateMaxLength + 1)));
    }

    [Fact]
    public void RecordBaseSetsOnceSameValueIdempotentDifferentFails()
    {
        var run = Running(limits: RunLimits.Default);
        var other = BranchName.Create("main").Value;

        Ok(run.RecordBase(Commit.ToUpperInvariant(), Branch));
        Assert.Equal(Commit, run.BaseCommit);
        Assert.Equal(Branch, run.Branch);

        Ok(run.RecordBase(Commit, Branch));
        Assert.Equal(AgentErrors.BaseAlreadyRecorded, run.RecordBase(Commit, other).Error);
        Assert.Equal(AgentErrors.BaseAlreadyRecorded, run.RecordBase(new string('a', 40), Branch).Error);
        Assert.Equal(Commit, run.BaseCommit);
        Assert.Equal(Branch, run.Branch);
    }

    [Fact]
    public void RecordBaseOnlyWhileRunningOnAPipelineRunWithAFullCommitId()
    {
        Assert.Equal(AgentErrors.NotRunning, Queued(limits: RunLimits.Default).RecordBase(Commit, Branch).Error);
        Assert.Equal(AgentErrors.NotPipelineRun, Running(AgentRunKind.Analyst).RecordBase(Commit, Branch).Error);
        Assert.Throws<ArgumentException>(() => Running(limits: RunLimits.Default).RecordBase("abc123", Branch));
        Assert.Throws<ArgumentException>(() => Running(limits: RunLimits.Default).RecordBase(new string('g', 40), Branch));
        Ok(Running(limits: RunLimits.Default).RecordBase(Commit, null));
    }

    [Fact]
    public void ChangeProposalCreateRequiresEditsBaseCommitAndBranch()
    {
        const string Edits = "[]";
        Assert.True(ChangeProposal.Create("plan", "", "diff", ChangeProposal.TestsNotExecuted, Edits, Commit, Branch, Now).IsSuccess);

        Assert.Equal(AgentErrors.ProposalInvalid, ChangeProposal.Create("plan", "", "diff", "", null, Commit, Branch, Now).Error);
        Assert.Equal(AgentErrors.ProposalInvalid, ChangeProposal.Create("plan", "", "diff", "", " ", Commit, Branch, Now).Error);
        Assert.Equal(AgentErrors.ProposalInvalid, ChangeProposal.Create("plan", "", "diff", "", Edits, null, Branch, Now).Error);
        Assert.Equal(AgentErrors.ProposalInvalid, ChangeProposal.Create("plan", "", "diff", "", Edits, "abc", Branch, Now).Error);
        Assert.Equal(AgentErrors.ProposalInvalid, ChangeProposal.Create("plan", "", "diff", "", Edits, new string('z', 40), Branch, Now).Error);
        Assert.Equal(AgentErrors.ProposalInvalid, ChangeProposal.Create("plan", "", "diff", "", Edits, Commit, null, Now).Error);
    }

    [Fact]
    public void SucceedPipelineKeepsProposalFields()
    {
        var run = Running(limits: RunLimits.Default);
        Ok(run.RecordBase(Commit, Branch));
        Pass(run, PipelineStage.Planner, PipelineStage.Implementer, PipelineStage.Reviewer);
        var edits = """[{"path":"README","kind":"modify","search":"Hello","replace":"Hi","content":null}]""";
        var proposal = ChangeProposal.Create(
            "plan", "", "--- a/README\n+++ b/README\n", ChangeProposal.TestsNotExecuted, edits, Commit, Branch, Now).Value;

        Ok(run.Succeed(proposal, Now));

        Assert.Equal(AgentRunStatus.Succeeded, run.Status);
        Assert.Same(proposal, run.Proposal);
        Assert.Equal(edits, run.Proposal!.EditsJson);
        Assert.Equal(Commit, run.Proposal.BaseCommit);
        Assert.Equal(Branch, run.Proposal.Branch);
        Assert.Equal(ChangeProposal.TestsNotExecuted, run.Proposal.TestSummary);
    }

    [Fact]
    public void SucceedPipelineBeforeTheReviewerPassedIsRefused()
    {
        var run = Running(limits: RunLimits.Default);
        Pass(run, PipelineStage.Planner, PipelineStage.Implementer);

        Assert.Equal(AgentErrors.PipelineNotCompleted, run.Succeed(Proposal(), Now).Error);
    }
}
