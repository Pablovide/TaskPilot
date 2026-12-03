using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tests.Tasks.Activity;
using static TaskPilot.Domain.Tests.Agents.Analyst.AnalystHarness;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

/// <summary>C16: the RefinementEvaluated entry written from RefinementRoundEvaluated.</summary>
public sealed class RefinementEvaluatedActivityTests
{
    private static RefinementRoundEvaluated Event(RefinementOutcome outcome, int proposed, int? confirmed, int questions) =>
        new(RefinementRoundId.New(), TaskItemId.New(), 2, outcome, ScoreOf(proposed), confirmed is { } c ? ScoreOf(c) : null,
            questions, Actor.Agent(), Now);

    [Fact]
    public async Task RefinementEvaluatedActivityData()
    {
        var activity = new FakeActivityEntryRepository();
        var handler = new RefinementEvaluatedActivityHandler(activity);
        var ready = Event(RefinementOutcome.Ready, 5, 5, 2);
        var another = Event(RefinementOutcome.NeedsAnotherRound, 8, null, 3);

        Ok(await handler.HandleAsync(ready));
        Ok(await handler.HandleAsync(another));

        Assert.Equal(2, activity.Entries.Count);
        var first = activity.Entries[0];
        Assert.Equal(ActivityType.RefinementEvaluated, first.Type);
        Assert.Equal(ready.TaskItemId, first.TaskItemId);
        Assert.True(first.Actor.IsAgent);
        Assert.Equal(Now, first.OccurredAt);
        Assert.Null(first.TokenUsage);
        Assert.Equal("""{"v":1,"roundNumber":2,"outcome":"Ready","proposedScore":5,"confirmedScore":5,"questions":2}""", first.Data);
        Assert.Equal("""{"v":1,"roundNumber":2,"outcome":"NeedsAnotherRound","proposedScore":8,"questions":3}""", activity.Entries[1].Data);
    }

    [Fact]
    public void ARealEvaluationRaisesTheEventTheHandlerReads()
    {
        var h = new AnalystHarness();

        h.Script(Ready(13));

        var raised = Assert.Single(h.Rounds.Items[0].DomainEvents.OfType<RefinementRoundEvaluated>());
        Assert.Equal((1, RefinementOutcome.Ready, 13, 13, 0), (raised.RoundNumber, raised.Outcome, raised.ProposedScore.Value, raised.ConfirmedScore!.Value.Value, raised.QuestionCount));
    }
}
