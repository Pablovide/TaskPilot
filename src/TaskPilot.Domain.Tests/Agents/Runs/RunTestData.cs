using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runs;

internal static class RunTestData
{
    public static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    public static TokenUsage Usage(long input = 1, long output = 1) => TokenUsage.Create(input, output).Value;

    public static void Ok(Result result) => Assert.True(result.IsSuccess, result.Error.Code);

    public static readonly UserId Human = UserId.New();

    /// <summary>A 40-hex base commit for proposals and RecordBase (C10).</summary>
    public const string Commit = "0123456789abcdef0123456789abcdef01234567";

    public static readonly BranchName Branch = BranchName.Create("feature/tp-1").Value;

    /// <summary>
    /// The default caps with the five-stage profile (C3): the pre-3.8 pipeline tests run on Full explicitly, the only change to them.
    /// </summary>
    public static RunLimits FullLimits { get; } = RunLimits.Create(profile: PipelineProfile.Full).Value;

    public static AgentRun Queued(AgentRunKind kind = AgentRunKind.Pipeline, int budget = 1_000_000, RunLimits? limits = null)
    {
        var run = AgentRun.Queue(TaskItemId.New(), kind, budget, limits ?? FullLimits, Actor.Human(Human), Now).Value;
        run.ClearDomainEvents();
        return run;
    }

    public static AgentRun Running(AgentRunKind kind = AgentRunKind.Pipeline, int budget = 1_000_000, RunLimits? limits = null)
    {
        var run = Queued(kind, budget, limits);
        Ok(run.Start(Now));
        run.ClearDomainEvents();
        return run;
    }

    public static Result Record(
        AgentRun run,
        PipelineStage stage,
        StageOutcome outcome = StageOutcome.Pass,
        ReviewFindingKinds findings = ReviewFindingKinds.None) =>
        run.RecordStage(stage, "output", outcome, findings, Usage(), Now);

    public static void Pass(AgentRun run, params PipelineStage[] stages)
    {
        foreach (var stage in stages)
        {
            Ok(Record(run, stage));
        }
    }

    public static RunLimits Limits(int review = 3, int test = 3, int stages = 20, PipelineProfile profile = PipelineProfile.Full) =>
        RunLimits.Create(review, test, stages, profile: profile).Value;

    public static ChangeProposal Proposal() =>
        ChangeProposal.Create("plan", "notes", "diff --git a b", "all green", "[]", Commit, Branch, Now).Value;

    public static AgentRun CompletedPipeline()
    {
        var run = Running();
        Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer, PipelineStage.Tester);
        return run;
    }
}
