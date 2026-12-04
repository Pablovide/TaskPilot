using TaskPilot.Domain.Agents.Analyst;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Analyst.AnalystHarness;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

/// <summary>R7 output rules: the first violation is a short message without model text; valid outputs give null.</summary>
public sealed class AnalystOutputValidatorTests
{
    private const string Question = "Which file format do the customers need?";

    private static string? Validate(AnalystOutput output, params string[] asked) =>
        AnalystOutputValidator.Validate(output, 5, asked);

    [Fact]
    public void ValidOutputsPass()
    {
        Assert.Null(Validate(Ready()));
        Assert.Null(Validate(NotReady(Question, "Who may run the export, admins only?")));
    }

    [Fact]
    public void ReadyRequiresZeroQuestions()
    {
        var output = new AnalystOutput([Question], ScoreOf(3), true, Rationale);

        Assert.Equal("A ready task must have no questions.", Validate(output));
    }

    [Fact]
    public void NotReadyRequiresAtLeastOneQuestion()
    {
        Assert.Equal("A task that is not ready needs at least one question.", Validate(NotReady()));
    }

    [Fact]
    public void TooManyQuestionsIsInvalid()
    {
        var six = Enumerable.Range(1, 6).Select(i => $"Distinct question number {i}?").ToArray();

        Assert.Equal("Ask at most 5 questions.", Validate(NotReady(six)));
        Assert.Null(Validate(NotReady(six[..5])));
        Assert.Equal("Ask at most 2 questions.", AnalystOutputValidator.Validate(NotReady(six[..3]), 2, []));
    }

    [Fact]
    public void QuestionTooShortIsInvalid()
    {
        Assert.Equal("Question 2 must be between 10 and 500 characters.", Validate(NotReady(Question, "   Why?    ")));
        Assert.Null(Validate(NotReady("  " + new string('q', 10) + "  ")));
    }

    [Fact]
    public void QuestionTooLongIsInvalid()
    {
        Assert.Equal("Question 1 must be between 10 and 500 characters.", Validate(NotReady(new string('q', 501))));
        Assert.Null(Validate(NotReady(new string('q', 500))));
    }

    [Fact]
    public void DuplicateQuestionWithinOutputIsInvalid()
    {
        var output = NotReady(Question, "  which FILE   format do the customers\tneed? ");

        Assert.Equal("Question 2 repeats another question of this answer.", Validate(output));
    }

    [Fact]
    public void QuestionAlreadyAskedOnTaskIsInvalidIgnoringCaseAndWhitespace()
    {
        var output = NotReady("Who may run the export, admins only?", "WHICH file\nformat   do the customers need?");

        Assert.Equal("Question 2 was already asked in a previous round.", Validate(output, Question));
        Assert.Null(Validate(output, "Which file format do the suppliers need?"));
    }

    [Fact]
    public void ScoreOutsideFibonacciIsInvalid()
    {
        // The parser already refuses 4 (ScoreJsonConverter); a default Score (0) is what an unchecked value would look like.
        var output = new AnalystOutput([], default, true, Rationale);

        Assert.Equal("The proposed score must be one of 1, 2, 3, 5, 8, 13.", Validate(output));
        Assert.All(Score.AllowedValues, v => Assert.Null(Validate(Ready(v))));
    }

    [Fact]
    public void EmptyRationaleIsInvalid()
    {
        Assert.Equal("The rationale is required.", Validate(Ready(rationale: "   ")));
        Assert.Equal("The rationale is required.", Validate(new AnalystOutput([], ScoreOf(3), true, null!)));
    }

    [Fact]
    public void RationaleTooLongIsInvalid()
    {
        Assert.Equal("The rationale must be at most 2000 characters.", Validate(Ready(rationale: new string('r', 2001))));
        Assert.Null(Validate(Ready(rationale: " " + new string('r', 2000) + " ")));
    }

    [Fact]
    public void MessagesNeverQuoteTheModelOutput()
    {
        const string marker = "SECRET-MARKER-QUESTION";
        var outputs = new[]
        {
            new AnalystOutput([marker], ScoreOf(3), true, marker),
            NotReady(marker + " is long enough", marker + " is long enough"),
            NotReady(new string('x', 600) + marker),
        };

        Assert.All(outputs, o => Assert.DoesNotContain(marker, Validate(o) ?? string.Empty, StringComparison.Ordinal));
        Assert.Equal("The output is empty.", AnalystOutputValidator.Validate(null, 5, []));
    }

    [Fact]
    public void NormalizeCollapsesWhitespaceAndCase()
    {
        Assert.Equal("which api? v2", AnalystOutputValidator.Normalize("  Which\t\tAPI?\r\n V2 "));
    }
}
