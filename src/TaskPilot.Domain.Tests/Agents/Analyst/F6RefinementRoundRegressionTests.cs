using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Analyst.AnalystHarness;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

/// <summary>
/// F6: a human moved the task forward while the analyst's model call was in flight and the effects still committed a round on it.
/// One test per reproduced path of lead-repro-f6.md (S1, S2, S4).
/// </summary>
public sealed class F6RefinementRoundRegressionTests
{
    private const string Q1 = "Which file format do the customers need?";
    private const string Q2 = "Who may run the export, admins only?";

    // S1: the run is Running, the human promotes, assigns and starts the task, the verdict is Ready.
    [Fact]
    public async Task F6ReadyRoundCommittedOnDoingTaskRegressionFailsBeforeFix()
    {
        var h = new AnalystHarness();
        h.Calls.DuringCall = () => MoveToDoing(h);
        h.Calls.Outputs.Add(Ready());

        var outcome = await h.RunAsync();

        Assert.Equal(AgentRunOutcomeKind.Cancelled, outcome.Kind);
        Assert.Empty(h.Rounds.Items);
        Assert.Empty(h.Task.Comments);
    }

    // S2, the reported defect: the re-evaluation after the last answer opens round 2 on a Doing task.
    [Fact]
    public async Task F6ReevaluationOpensSecondRoundOnDoingTaskRegressionFailsBeforeFix()
    {
        var h = new AnalystHarness();
        var first = h.AddRound(Q1);
        h.AnswerAll(first);
        var comments = h.Task.Comments.Count;
        h.Calls.DuringCall = () => MoveToDoing(h);
        h.Calls.Outputs.Add(NotReady(Q2));

        var outcome = await h.RunAsync();

        Assert.Equal(AgentRunOutcomeKind.Cancelled, outcome.Kind);
        Assert.Same(first, Assert.Single(h.Rounds.Items));
        Assert.Equal(RefinementOutcome.Open, first.Outcome);
        Assert.Equal(comments, h.Task.Comments.Count);
    }

    // S4: the human moves the task to ToDo right after queueing; the effects open a round with questions on it.
    [Fact]
    public async Task F6QuestionsRoundOpenedOnToDoTaskRegressionFailsBeforeFix()
    {
        var h = new AnalystHarness();
        h.Calls.DuringCall = () => Ok(h.Task.PromoteManually(ScoreOf(3), Actor.Human(h.Reporter), Created));
        h.Calls.Outputs.Add(NotReady(Q1, Q2));

        var outcome = await h.RunAsync();

        Assert.Equal(AgentRunOutcomeKind.Cancelled, outcome.Kind);
        Assert.Empty(h.Rounds.Items);
        Assert.Empty(h.Task.Comments);
    }

    private static void MoveToDoing(AnalystHarness h)
    {
        var human = Actor.Human(h.Reporter);
        Ok(h.Task.PromoteManually(ScoreOf(3), human, Created));
        Ok(h.Task.Assign(human, human, Created));
        Ok(h.Task.StartDoing(human, Created));
    }
}
