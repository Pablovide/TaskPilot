using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The subject of the agent's commit and the title of its pull request (G4, C4): <c>&lt;TASK-KEY&gt;: &lt;task title&gt;</c> on one line
/// without control or formatting characters, at most <see cref="MaxLength"/> characters. The delivery stores it when it is created,
/// so a title that changes later does not change the commit id. A title is data, so <see cref="BreakHostCommands"/> applies to it.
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
        // DECISION (SA-5): the key too. Only a project with the key GH is affected ("GH- 12: ..."), where a host would link its own
        // issue 12. Rejected: an exception for it, because the link would be wrong in every commit of that project.
        var ownKey = Clean(taskKey);
        var key = BreakHostCommands(ownKey);
        if (key.Length == 0)
        {
            return Result.Failure<CommitSubject>(AgentErrors.CommitSubjectInvalid);
        }

        var text = BreakHostCommands(title, ownKey);
        return Result.Success(new CommitSubject(Cut(text.Length == 0 ? key : $"{key}: {text}")));
    }

    /// <summary>Reads a stored subject back; the text must already be what <see cref="Create"/> makes.</summary>
    public static Result<CommitSubject> FromStored(string? value) =>
        value is { Length: > 0 and <= MaxLength } && Clean(value) == value
            ? Result.Success(new CommitSubject(value))
            : Result.Failure<CommitSubject>(AgentErrors.CommitSubjectInvalid);

    /// <summary>
    /// One clean line in which a Git host or its CI finds nothing to act on: no mention, issue reference ("fixes #12" closes the issue
    /// when the commit is merged), address, or command that skips the CI. For every text of a commit message that is data. The text
    /// stays readable: a space breaks the word, and <c>[skip ci]</c> becomes <c>(skip ci)</c>. Applied twice it changes nothing more.
    /// </summary>
    /// <param name="text">A title or a name.</param>
    /// <param name="ownKey">The key of the task itself, which a closing keyword may name.</param>
    public static string BreakHostCommands(string? text, string? ownKey = null)
    {
        var broken = SkipCommand().Replace(Clean(text), "($1)");
        broken = AzureSkipCommand().Replace(broken, " ");
        broken = ClosedIssueKey().Replace(broken, match => match.Value == ownKey ? match.Value : match.Value.Replace("-", "- ", StringComparison.Ordinal));
        return HostReference().Replace(broken, "$0 ");
    }

    public override string ToString() => Value;

    // [skip ci], [ci skip], [no ci], [skip actions], [actions skip], and the same for the names of other services.
    [GeneratedRegex(@"\[(\s*(?:skip[\s_-]+[\w\s-]+|\w[\w\s-]*[\s_-]skip|no[\s_-]+ci)\s*)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SkipCommand();

    // The "_" of ***NO_CI*** (Azure Pipelines).
    [GeneratedRegex(@"(?<=\*{3}\s*NO)_(?=CI\s*\*{3})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AzureSkipCommand();

    // A key of Jira's form (upper case) after a closing keyword, or in the list that follows one.
    [GeneratedRegex(
        @"(?<=\b(?i:clos(?:e[sd]?|ing)|fix(?:e[sd]|ing)?|resolv(?:e[sd]?|ing)|implement(?:s|ed|ing)?)\b\s?:?\s?(?i:issues?\s)?"
        + @"(?:(?:[A-Z][A-Z0-9_]+-|[#!])[0-9]+(?:\s?,\s?(?i:and\s)?|\s(?i:and\s)?))*)\b[A-Z][A-Z0-9_]+-[0-9]+",
        RegexOptions.CultureInvariant)]
    private static partial Regex ClosedIssueKey();

    [GeneratedRegex(@"@(?=\w)|[#!](?=\d)|\bGH-(?=\d)|://(?=\S)|\bskip-(?=checks\s*:\s*true)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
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
