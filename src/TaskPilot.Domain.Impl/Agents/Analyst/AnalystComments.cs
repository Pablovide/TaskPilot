using System.Globalization;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// The agent comments of C17, posted with <c>Actor.Agent()</c>. The E2E tests assert the prefixes, so keep them stable.
/// </summary>
// DECISION: the C17 copy is used as is; no refinement of the wording was needed.
public static class AnalystComments
{
    /// <summary>Body of the comment posted when the analyst gives up after the last round (R8).</summary>
    public const string MaxRoundsReached = "Refinement needs a human decision: maximum rounds reached.";

    /// <summary>Preface of a round that asks questions (or of the last round when no new round can be opened).</summary>
    public static string Proposed(int roundNumber, Score score, string rationale) =>
        string.Create(CultureInfo.InvariantCulture, $"Analyst (round {roundNumber}): proposed score {score.Value}. {rationale}");

    /// <summary>Preface of a round evaluated Ready.</summary>
    public static string Ready(int roundNumber, Score score, string rationale) =>
        string.Create(CultureInfo.InvariantCulture, $"Analyst (round {roundNumber}): ready for ToDo with score {score.Value}. {rationale}");

    /// <summary>One question, numbered within its round.</summary>
    public static string Question(int index, int count, string text) =>
        string.Create(CultureInfo.InvariantCulture, $"Question {index}/{count}: {text}");
}
