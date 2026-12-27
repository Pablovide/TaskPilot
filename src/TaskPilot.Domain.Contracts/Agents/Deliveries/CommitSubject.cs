using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The subject of the agent's commit and the title of its pull request (G4, C4): <c>&lt;TASK-KEY&gt;: &lt;task title&gt;</c> on one line
/// without control or formatting characters, at most <see cref="MaxLength"/> characters. The delivery stores it when it is created,
/// so a title that changes later does not change the commit id. A title is data: a Git host acts on a mention, an issue reference
/// ("fixes #12" closes the issue when the commit is merged) or an address in it, so a space breaks each of them.
/// </summary>
public sealed partial record CommitSubject
{
    public const int MaxLength = 72;

    private const char Ellipsis = '…';

    private CommitSubject(string value)
    {
        Value = value;
    }

    public string Value { get; }

    /// <summary>Cleans and cuts the title; it fails only without a task key.</summary>
    public static Result<CommitSubject> Create(string? taskKey, string? title)
    {
        var key = Clean(taskKey);
        if (key.Length == 0)
        {
            return Result.Failure<CommitSubject>(AgentErrors.CommitSubjectInvalid);
        }

        var text = HostReference().Replace(Clean(title), "$0 ");
        return Result.Success(new CommitSubject(Cut(text.Length == 0 ? key : $"{key}: {text}")));
    }

    /// <summary>Reads a stored subject back; the text must already be what <see cref="Create"/> makes.</summary>
    public static Result<CommitSubject> FromStored(string? value) =>
        value is { Length: > 0 and <= MaxLength } && Clean(value) == value
            ? Result.Success(new CommitSubject(value))
            : Result.Failure<CommitSubject>(AgentErrors.CommitSubjectInvalid);

    public override string ToString() => Value;

    [GeneratedRegex(@"@(?=\w)|[#!](?=\d)|\bGH-(?=\d)|://(?=\S)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HostReference();

    // Every run of white space and control characters (new lines, tabs) is one space, so two words never join. Format characters
    // (bidirectional overrides, zero-width) and lone surrogates, which cannot be written as UTF-8, are dropped.
    private static string Clean(string? value)
    {
        var text = new StringBuilder();
        var gap = false;
        foreach (var rune in (value ?? string.Empty).EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune == Rune.ReplacementChar || category == UnicodeCategory.Format)
            {
                continue;
            }

            if (Rune.IsWhiteSpace(rune) || category == UnicodeCategory.Control)
            {
                gap = text.Length > 0;
                continue;
            }

            if (gap)
            {
                text.Append(' ');
                gap = false;
            }

            text.Append(rune.ToString());
        }

        return text.ToString();
    }

    private static string Cut(string value)
    {
        if (value.Length <= MaxLength)
        {
            return value;
        }

        var end = MaxLength - 1;
        if (char.IsHighSurrogate(value[end - 1]))
        {
            end--;
        }

        return value[..end].TrimEnd() + Ellipsis;
    }
}
