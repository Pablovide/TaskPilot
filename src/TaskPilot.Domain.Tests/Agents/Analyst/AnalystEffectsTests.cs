using TaskPilot.Domain.Agents.Analyst;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using static TaskPilot.Domain.Tests.Agents.Analyst.AnalystHarness;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

/// <summary>R8 / C7 / C10 / C17: rounds, agent comments and promotion staged by a successful run.</summary>
public sealed class AnalystEffectsTests
{
    private const string Q1 = "Which file format do the customers need?";
    private const string Q2 = "Who may run the export, admins only?";
    private const string Q3 = "Should the export include cancelled invoices?";

    private static AnalystHarness WithAnsweredOpenRound(out RefinementRound open, AnalystOptions? options = null)
    {
        var h = new AnalystHarness();
        if (options is not null)
        {
            h.Options = options;
        }

        open = h.AddRound(Q1, Q2);
        h.AnswerAll(open);
        return h;
    }

    [Fact]
    public void FirstRunCreatesRoundOneWithQuestionComments()
    {
        var h = new AnalystHarness();

        Assert.True(h.Script(NotReady(Q1, "  " + Q2 + "  ")).IsSuccess);

        var round = Assert.Single(h.Rounds.Items);
        Assert.Equal(1, round.RoundNumber);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
        Assert.Equal(ScoreOf(5), round.ProposedScore);
        Assert.Equal(Rationale, round.Rationale);
        Assert.Equal(h.Run.Id, round.ProducedByRunId);
        Assert.Equal([Q1, Q2], round.Questions.Select(q => q.Text));
        Assert.Equal(
            [$"Analyst (round 1): proposed score 5. {Rationale}", $"Question 1/2: {Q1}", $"Question 2/2: {Q2}"],
            h.Task.Comments.Select(c => c.Body));
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
        Assert.Contains(h.Task, h.Tasks.Updated);
    }

    [Fact]
    public void QuestionCommentsAreAgentAuthoredAndLinked()
    {
        var h = new AnalystHarness();

        h.Script(NotReady(Q1, Q2, Q3));

        var round = Assert.Single(h.Rounds.Items);
        for (var i = 0; i < round.Questions.Count; i++)
        {
            var question = round.Questions[i];
            var comment = Assert.Single(h.Task.Comments, c => c.Id == question.QuestionCommentId);
            Assert.True(comment.Author.IsAgent);
            Assert.Equal($"Question {i + 1}/3: {question.Text}", comment.Body);
            Assert.Equal(Now, comment.CreatedAt);
            Assert.Null(comment.ReplyTo);
        }

        Assert.All(h.Task.Comments, c => Assert.True(c.Author.IsAgent));
        Assert.Equal(3, h.Task.DomainEvents.OfType<CommentAdded>().Count(e => round.Questions.Any(q => q.QuestionCommentId == e.CommentId)));
    }

    [Fact]
    public void PrefaceCommentCarriesScoreAndRationale()
    {
        var notReady = new AnalystHarness();
        notReady.Script(new AnalystOutput([Q1], ScoreOf(8), false, "  Large: data, service and UI.  "));
        var preface = notReady.Task.Comments[0];
        Assert.Equal("Analyst (round 1): proposed score 8. Large: data, service and UI.", preface.Body);
        Assert.True(preface.Author.IsAgent);
        Assert.Single(notReady.Task.Comments, c => c.Body.StartsWith("Analyst (round", StringComparison.Ordinal));

        var ready = new AnalystHarness();
        ready.Script(Ready(3, "Clear and small."));
        Assert.Equal("Analyst (round 1): ready for ToDo with score 3. Clear and small.", Assert.Single(ready.Task.Comments).Body);
    }

    [Fact]
    public void FirstRunReadyCreatesEvaluatedRoundAndPromotes()
    {
        var h = new AnalystHarness();

        Assert.True(h.Script(Ready(3)).IsSuccess);

        var round = Assert.Single(h.Rounds.Items);
        Assert.Equal(1, round.RoundNumber);
        Assert.Empty(round.Questions);
        Assert.Equal(RefinementOutcome.Ready, round.Outcome);
        Assert.Equal(ScoreOf(3), round.ConfirmedScore);
        Assert.Equal(h.Run.Id, round.ProducedByRunId);
        Assert.Equal(h.Run.Id, round.EvaluatedByRunId);
        Assert.Equal(Rationale, round.EvaluationRationale);
        Assert.Equal(TaskStatus.ToDo, h.Task.Status);
        Assert.Equal(ScoreOf(3), h.Task.Score);
        var moved = Assert.Single(h.Task.DomainEvents.OfType<TaskStatusChanged>());
        Assert.True(moved.ChangedBy.IsAgent);
        Assert.Single(round.DomainEvents.OfType<RefinementRoundEvaluated>());
    }

    [Fact]
    public void AnalystPromotionUnassignsTheTask()
    {
        var h = new AnalystHarness();
        Ok(h.Task.Assign(Actor.Human(h.Reporter), Actor.Human(h.Reporter), Created));

        Assert.True(h.Script(Ready(3)).IsSuccess);

        Assert.Equal(TaskStatus.ToDo, h.Task.Status);
        Assert.Null(h.Task.Assignee);
        Assert.Single(h.Task.DomainEvents.OfType<TaskUnassigned>());
    }

    [Fact]
    public void OpenRoundReadyEvaluatesAndPromotesInSameUnitOfWork()
    {
        var h = WithAnsweredOpenRound(out var open);
        var commentsBefore = h.Task.Comments.Count;

        Assert.True(h.Script(Ready(5)).IsSuccess);

        // Everything is staged on the tracked aggregates in this one call, nothing is saved: the executor commits it with Succeed.
        Assert.Single(h.Rounds.Items);
        Assert.Equal(RefinementOutcome.Ready, open.Outcome);
        Assert.Equal(h.Run.Id, open.EvaluatedByRunId);
        Assert.Equal(Now, open.EvaluatedAt);
        var evaluated = Assert.Single(open.DomainEvents.OfType<RefinementRoundEvaluated>());
        Assert.Equal(RefinementOutcome.Ready, evaluated.Outcome);
        Assert.Equal(TaskStatus.ToDo, h.Task.Status);
        var moved = Assert.Single(h.Task.DomainEvents.OfType<TaskStatusChanged>());
        Assert.Equal(Now, moved.OccurredAt);
        Assert.Equal(commentsBefore + 1, h.Task.Comments.Count);
        Assert.Equal($"Analyst (round 1): ready for ToDo with score 5. {Rationale}", h.Task.Comments[^1].Body);
        Assert.Empty(h.Activity.Entries);
    }

    [Fact]
    public void ReadyUsesTheNewProposedScore()
    {
        var h = WithAnsweredOpenRound(out var open);
        Assert.Equal(ScoreOf(3), open.ProposedScore);

        h.Script(Ready(8));

        Assert.Equal(ScoreOf(8), open.ProposedScore);
        Assert.Equal(ScoreOf(8), open.ConfirmedScore);
        Assert.Equal(ScoreOf(8), h.Task.Score);
        Assert.Equal(8, Assert.Single(h.Task.DomainEvents.OfType<TaskStatusChanged>()).Score!.Value.Value);
    }

    [Fact]
    public async Task PromotionFailureKeepsRoundReadyAndSucceeds()
    {
        var h = WithAnsweredOpenRound(out var open);
        // The task changed in the meantime (R8, review 1 R1-02): it is blocked by the time the effects are applied.
        h.Calls.DuringCall = () =>
        {
            Ok(h.Task.FlagBlocked("Waiting for legal.", Actor.Human(h.Reporter), Created));
            h.Task.ClearDomainEvents();
        };
        h.Calls.Outputs.Add(Ready(5));

        var outcome = await h.RunAsync();

        Assert.True(outcome.IsSuccess);
        Assert.Equal(RefinementOutcome.Ready, open.Outcome);
        Assert.Equal(ScoreOf(5), open.ConfirmedScore);
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
        Assert.Empty(h.Task.DomainEvents.OfType<TaskStatusChanged>());
        Assert.Equal($"Analyst (round 1): ready for ToDo with score 5. {Rationale}", h.Task.Comments[^1].Body);

        // Review 1 R1-15: no second entry; the round's own RefinementEvaluated carries the failure.
        Assert.Empty(h.Activity.Entries);
        var evaluated = Assert.Single(open.DomainEvents.OfType<RefinementRoundEvaluated>());
        Assert.Equal("Tasks.Blocked", evaluated.PromotionError);
        Ok(await new RefinementEvaluatedActivityHandler(h.Activity).HandleAsync(evaluated));
        var entry = Assert.Single(h.Activity.Entries);
        Assert.Equal(ActivityType.RefinementEvaluated, entry.Type);
        Assert.True(entry.Actor.IsAgent);
        Assert.Equal(
            """{"v":1,"roundNumber":1,"outcome":"Ready","proposedScore":5,"confirmedScore":5,"questions":2,"promotion":"Failed","error":"Tasks.Blocked"}""",
            entry.Data);
    }

    [Fact]
    public async Task EffectsTaskLeftBacklogBeforeCommitCancelsAndWritesNothing()
    {
        var h = WithAnsweredOpenRound(out var open);
        var comments = h.Task.Comments.Count;
        h.Calls.DuringCall = () =>
        {
            Ok(h.Task.PromoteManually(ScoreOf(3), Actor.Human(h.Reporter), Created.AddMinutes(1)));
            h.Task.ClearDomainEvents();
        };
        h.Calls.Outputs.Add(Ready(5));

        var outcome = await h.RunAsync();

        Assert.Equal(AgentRunOutcomeKind.Cancelled, outcome.Kind);
        Assert.Equal(AgentRunReasons.TaskNotInBacklog, outcome.Reason);
        Assert.Same(open, Assert.Single(h.Rounds.Items));
        Assert.Equal(RefinementOutcome.Open, open.Outcome);
        Assert.Equal(comments, h.Task.Comments.Count);
        Assert.Equal(ScoreOf(3), h.Task.Score);
        Assert.Empty(h.Task.DomainEvents);
        Assert.Empty(h.Tasks.Updated);
    }

    [Fact]
    public async Task EffectsRetryRunCreatesRoundStartedByRetry()
    {
        var h = new AnalystHarness { Options = AnalystOptions.Default with { MaxRounds = 1 } };
        h.AddClosedRound(Q1);
        h.UseRetryRun();
        h.Calls.Outputs.Add(NotReady(Q2));

        Assert.True((await h.RunAsync()).IsSuccess);

        var round = h.Rounds.Items[^1];
        Assert.Equal(2, round.RoundNumber);
        Assert.True(round.StartedByRetry);
        Assert.Contains("opens round 2 of at most 2", h.SectionText(AnalystPromptInput.LimitsSection), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PromptIncludesSupersededRoundQuestionsAsHistory()
    {
        var h = new AnalystHarness();
        Ok(h.AddRound(Q1).Supersede(Created));
        h.UseRetryRun();
        // A question nobody answered before the retry may be asked again.
        h.Calls.Outputs.Add(NotReady(Q1));

        Assert.True((await h.RunAsync()).IsSuccess);

        var history = h.SectionText(PromptSectionNames.PreviousRounds);
        Assert.Contains("superseded by a manual retry", history, StringComparison.Ordinal);
        Assert.Contains(Q1, history, StringComparison.Ordinal);
        Assert.Contains("(not answered)", history, StringComparison.Ordinal);
        Assert.Empty(h.Calls.Rejections);
        Assert.Equal(2, h.Rounds.Items.Count);
    }

    [Fact]
    public async Task EffectsTaskBlockedBeforeCommitKeepsR102BehaviourRoundStoredPromotionFails()
    {
        var h = new AnalystHarness();
        h.Calls.DuringCall = () => Ok(h.Task.FlagBlocked("Waiting.", Actor.Human(h.Reporter), Created));
        h.Calls.Outputs.Add(Ready(5));

        Assert.True((await h.RunAsync()).IsSuccess);

        var round = Assert.Single(h.Rounds.Items);
        Assert.Equal(RefinementOutcome.Ready, round.Outcome);
        Assert.Equal("Tasks.Blocked", Assert.Single(round.DomainEvents.OfType<RefinementRoundEvaluated>()).PromotionError);
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
    }

    [Fact]
    public async Task BlockedDuringTheCallWithQuestionsStillOpensTheRound()
    {
        // R1-02: a NotReady output on a task blocked meanwhile still stores the round and posts its questions (no promotion).
        var h = new AnalystHarness();
        h.Calls.DuringCall = () => Ok(h.Task.FlagBlocked("Waiting.", Actor.Human(h.Reporter), Created));
        h.Calls.Outputs.Add(NotReady(Q1, Q2));

        Assert.True((await h.RunAsync()).IsSuccess);

        var round = Assert.Single(h.Rounds.Items);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
        Assert.Equal(2, round.Questions.Count);
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
    }

    [Fact]
    public async Task ArchivedDuringTheCallFailsAndWritesNothing()
    {
        // R1-03: the project was archived while the model answered: Failed "The project is archived.", nothing staged.
        var h = WithAnsweredOpenRound(out var open);
        h.Calls.DuringCall = () => Ok(h.Project.Archive());
        h.Calls.Outputs.Add(Ready(5));
        var comments = h.Task.Comments.Count;

        var outcome = await h.RunAsync();

        Assert.Equal(AgentRunOutcomeKind.Failed, outcome.Kind);
        Assert.Equal(AgentRunReasons.ProjectArchived, outcome.Reason);
        Assert.Equal(RefinementOutcome.Open, open.Outcome);
        Assert.Equal(comments, h.Task.Comments.Count);
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
        Assert.Empty(h.Tasks.Updated);
    }

    [Fact]
    public void OpenRoundNotReadyCreatesNextRound()
    {
        var h = WithAnsweredOpenRound(out var open);
        var commentsBefore = h.Task.Comments.Count;

        Assert.True(h.Script(new AnalystOutput([Q3], ScoreOf(8), false, "Scope still open.")).IsSuccess);

        Assert.Equal(RefinementOutcome.NeedsAnotherRound, open.Outcome);
        Assert.Equal(ScoreOf(8), open.ProposedScore);
        Assert.Null(open.ConfirmedScore);
        Assert.Equal("Scope still open.", open.EvaluationRationale);
        var next = Assert.Single(h.Rounds.Items, r => r.RoundNumber == 2);
        Assert.Equal(RefinementOutcome.Open, next.Outcome);
        Assert.Equal(h.Run.Id, next.ProducedByRunId);
        Assert.Equal([Q3], next.Questions.Select(q => q.Text));
        Assert.Equal(
            ["Analyst (round 2): proposed score 8. Scope still open.", $"Question 1/1: {Q3}"],
            h.Task.Comments.Skip(commentsBefore).Select(c => c.Body));
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
    }

    [Fact]
    public void MaxRoundsReachedPostsHumanDecisionComment()
    {
        var h = new AnalystHarness { Options = AnalystOptions.Default with { MaxRounds = 2 } };
        h.AddClosedRound(Q1);
        var last = h.AddRound(Q2);
        h.AnswerAll(last);
        var commentsBefore = h.Task.Comments.Count;

        Assert.True(h.Script(NotReady(Q3)).IsSuccess);

        Assert.Equal(RefinementOutcome.NeedsAnotherRound, last.Outcome);
        Assert.Equal(2, h.Rounds.Items.Count);
        Assert.Equal(
            [$"Analyst (round 2): proposed score 5. {Rationale}", "Refinement needs a human decision: maximum rounds reached."],
            h.Task.Comments.Skip(commentsBefore).Select(c => c.Body));
        Assert.All(h.Task.Comments.Skip(commentsBefore), c => Assert.True(c.Author.IsAgent));
        Assert.Equal(TaskStatus.Backlog, h.Task.Status);
    }

    [Fact]
    public void RoundThreeOnceAnsweredCanStillBeEvaluatedReady()
    {
        // C10: an Open round counts as a round left, even when it is the last one.
        var h = new AnalystHarness();
        h.AddClosedRound(Q1);
        h.AddClosedRound(Q2);
        var third = h.AddRound(Q3);
        h.AnswerAll(third);

        Assert.True(h.Script(Ready(2)).IsSuccess);

        Assert.Equal(RefinementOutcome.Ready, third.Outcome);
        Assert.Equal(TaskStatus.ToDo, h.Task.Status);
    }

    [Fact]
    public void ARunWithoutAnOpenRoundOpensTheNextNumber()
    {
        var h = new AnalystHarness();
        h.AddClosedRound(Q1);

        h.Script(NotReady(Q2));

        Assert.Equal([1, 2], h.Rounds.Items.Select(r => r.RoundNumber).Order());
        Assert.StartsWith("Analyst (round 2)", h.Task.Comments.Single(c => c.Body.StartsWith("Analyst", StringComparison.Ordinal)).Body, StringComparison.Ordinal);
    }

    [Fact]
    public void RefinementEvaluatedEventCarriesTheC16Fields()
    {
        var h = WithAnsweredOpenRound(out var open);

        h.Script(new AnalystOutput([Q3], ScoreOf(13), false, "Too big."));

        var evaluated = Assert.Single(open.DomainEvents.OfType<RefinementRoundEvaluated>());
        Assert.Equal((1, RefinementOutcome.NeedsAnotherRound, 13, (Score?)null, 2), (evaluated.RoundNumber, evaluated.Outcome, evaluated.ProposedScore.Value, evaluated.ConfirmedScore, evaluated.QuestionCount));
    }
}
