using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

internal static class RefinementTestData
{
    public static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    public const string Rationale = "Small change in one module.";

    public static Score ScoreOf(int value) => Score.Create(value).Value;

    public static QuestionDraft Draft(string text = "Which API?") => new(text, CommentId.New());

    public static void Ok(Result result) => Assert.True(result.IsSuccess, result.Error.Code);

    public static RefinementRound Round(int questions = 2, int proposed = 5)
    {
        var drafts = Enumerable.Range(0, questions).Select(i => Draft($"Question {i}")).ToList();
        return RefinementRound.Create(TaskItemId.New(), 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(proposed), drafts, Rationale, AgentRunId.New(), Now).Value;
    }

    public static void AnswerAll(RefinementRound round)
    {
        foreach (var question in round.Questions)
        {
            Ok(round.AnswerQuestion(question.Id, CommentId.New(), Now));
        }
    }

    public static RefinementRound ReadyRound(int proposed = 5)
    {
        var round = Round(2, proposed);
        AnswerAll(round);
        Ok(Evaluate(round, RefinementOutcome.Ready, proposed));
        return round;
    }

    public static Result Evaluate(RefinementRound round, RefinementOutcome verdict, int? proposed = null) =>
        round.Evaluate(verdict, proposed is { } value ? ScoreOf(value) : round.ProposedScore, Rationale, AgentRunId.New(), Now);
}
