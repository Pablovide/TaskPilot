using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// The output rules of R7, checked after parsing. A violation is a short fixed message that the structured-call helper appends
/// for the retry (it counts as <c>Llm.InvalidOutput</c>); a message never quotes model text, so it is safe to log and to send back.
/// </summary>
public static class AnalystOutputValidator
{
    /// <summary>Shortest question after trimming (R7).</summary>
    public const int QuestionMinLength = 10;

    /// <summary>Longest question after trimming (R7).</summary>
    public const int QuestionMaxLength = 500;

    /// <summary>Longest rationale after trimming (R7, same bound as the round).</summary>
    public const int RationaleMaxLength = RefinementRound.RationaleMaxLength;

    /// <summary>
    /// Null when <paramref name="output"/> follows every rule, else the first violation in this order: readiness vs questions,
    /// question count, each question's length, duplicates within the output, questions already asked on the task, score,
    /// rationale.
    /// </summary>
    /// <param name="output">The parsed model output (untrusted).</param>
    /// <param name="maxQuestionsPerRound">The configured maximum (<c>Agents__Analyst__MaxQuestionsPerRound</c>).</param>
    /// <param name="alreadyAsked">Every question already asked on the task, in any round.</param>
    public static string? Validate(AnalystOutput? output, int maxQuestionsPerRound, IEnumerable<string> alreadyAsked)
    {
        ArgumentNullException.ThrowIfNull(alreadyAsked);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxQuestionsPerRound, 1);

        if (output is null)
        {
            return "The output is empty.";
        }

        // DECISION: a missing questions array is read as empty, so a ready answer without the property is still judged by its
        // other fields; the schema already requires the property, this only avoids a null dereference on untrusted input.
        var questions = output.Questions ?? [];

        if (output.IsReady && questions.Count > 0)
        {
            return "A ready task must have no questions.";
        }

        if (!output.IsReady && questions.Count == 0)
        {
            return "A task that is not ready needs at least one question.";
        }

        if (questions.Count > maxQuestionsPerRound)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Ask at most {maxQuestionsPerRound} questions.");
        }

        var asked = new HashSet<string>(alreadyAsked.Select(Normalize), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < questions.Count; i++)
        {
            var number = i + 1;
            var length = questions[i]?.Trim().Length ?? 0;
            if (length < QuestionMinLength || length > QuestionMaxLength)
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"Question {number} must be between {QuestionMinLength} and {QuestionMaxLength} characters.");
            }

            var key = Normalize(questions[i]!);
            if (!seen.Add(key))
            {
                return string.Create(CultureInfo.InvariantCulture, $"Question {number} repeats another question of this answer.");
            }

            if (asked.Contains(key))
            {
                return string.Create(CultureInfo.InvariantCulture, $"Question {number} was already asked in a previous round.");
            }
        }

        if (Score.Create(output.ProposedScore.Value).IsFailure)
        {
            return "The proposed score must be one of 1, 2, 3, 5, 8, 13.";
        }

        var rationaleLength = output.Rationale?.Trim().Length ?? 0;
        if (rationaleLength == 0)
        {
            return "The rationale is required.";
        }

        return rationaleLength > RationaleMaxLength
            ? string.Create(CultureInfo.InvariantCulture, $"The rationale must be at most {RationaleMaxLength} characters.")
            : null;
    }

    /// <summary>
    /// The comparison key of a question: trimmed, every whitespace run collapsed to one space, lower-cased with the invariant
    /// culture (R7 "case/whitespace-insensitive").
    /// </summary>
    public static string Normalize(string question)
    {
        ArgumentNullException.ThrowIfNull(question);

        var builder = new StringBuilder(question.Length);
        var pendingSpace = false;
        foreach (var character in question.Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }
}
