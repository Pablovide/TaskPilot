using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Deliveries;

namespace TaskPilot.Infrastructure.PullRequests;

internal static class PullRequestBodyBuilder
{
    internal const int SectionLimit = 5000;
    internal const int BodyLimit = 60000;
    private const char ZeroWidthSpace = '\u200B';
    private const char NoBreakSpace = '\u00A0';

    internal static string Body(PullRequestRequest request, string? publicUrl)
    {
        var sections = new List<string>
        {
            "Task: " + Safe(request.TaskKey, 200),
        };
        if (publicUrl is not null)
        {
            sections.Add($"Task link:\n{publicUrl}/projects/{request.ProjectId}/tasks/{request.TaskItemId}");
        }

        sections.Add("Plan:\n" + Safe(request.Plan, SectionLimit));
        if (!string.IsNullOrWhiteSpace(request.DesignNotes))
        {
            sections.Add("Design notes:\n" + Safe(request.DesignNotes, SectionLimit));
        }

        sections.Add("Validation:\n" + Safe(request.TestSummary, SectionLimit));
        sections.Add("Model: " + Safe(request.Model ?? "Not reported", 300));
        sections.Add($"Tokens: input {request.Usage.Input}, output {request.Usage.Output}");
        if (request.ReportedCostUsd is { } cost)
        {
            sections.Add($"Reported cost: ${cost.ToString("0.0000", CultureInfo.InvariantCulture)} USD");
        }

        sections.Add("Created by the TaskPilot agent. Review it before merging.");
        sections.Add($"TaskPilot run id: {request.AgentRunId}");
        var body = string.Join("\n\n", sections);
        if (body.Length > BodyLimit)
        {
            throw new InvalidOperationException("The bounded pull request body exceeded its fixed limit.");
        }

        return body;
    }

    internal static string Comment(TaskPilot.Domain.Common.Ids.AgentRunId runId) => $"TaskPilot agent run: {runId}";

    internal static string Safe(string? value, int limit)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var cleaned = Clean(value);
        cleaned = Cut(cleaned, limit);
        cleaned = ProtectLineIndentation(cleaned);
        return EscapeAndNeutralize(cleaned);
    }

    private static string Clean(string value)
    {
        var builder = new StringBuilder(value.Length);
        var remaining = value.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (remaining.Length >= 2 && remaining[0] == '\r' && remaining[1] == '\n')
            {
                builder.Append('\n');
                remaining = remaining[2..];
                continue;
            }

            var status = Rune.DecodeFromUtf16(remaining, out var rune, out var consumed);
            if (status != System.Buffers.OperationStatus.Done)
            {
                remaining = remaining[1..];
                continue;
            }

            remaining = remaining[consumed..];
            if (rune.Value == '\n' || rune.Value == '\t')
            {
                builder.Append((char)rune.Value);
                continue;
            }

            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                continue;
            }

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    private static string Cut(string value, int limit)
    {
        if (value.Length <= limit)
        {
            return value;
        }

        var length = limit;
        if (length > 0 && char.IsHighSurrogate(value[length - 1]) && length < value.Length && char.IsLowSurrogate(value[length]))
        {
            length--;
        }

        return value[..length];
    }

    private static string ProtectLineIndentation(string value)
    {
        var builder = new StringBuilder(value.Length);
        var atLineStart = true;
        foreach (var character in value)
        {
            if (atLineStart && character is ' ' or '\t')
            {
                builder.Append(NoBreakSpace);
                continue;
            }

            builder.Append(character);
            atLineStart = character == '\n';
        }

        return builder.ToString();
    }

    private static string EscapeAndNeutralize(string value)
    {
        var builder = new StringBuilder(value.Length * 2);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            var punctuation = IsAsciiPunctuation(character);
            if (punctuation)
            {
                builder.Append('\\');
            }

            builder.Append(character);
            if (character == '@'
                || character is '#' or '!' && index + 1 < value.Length && char.IsAsciiDigit(value[index + 1])
                || character == '-' && IsIssueKeyHyphen(value, index)
                || character == ':' && index + 2 < value.Length && value[index + 1] == '/' && value[index + 2] == '/')
            {
                builder.Append(ZeroWidthSpace);
            }
        }

        return builder.ToString();
    }

    private static bool IsIssueKeyHyphen(string value, int index) =>
        index >= 2
        && index + 1 < value.Length
        && value[index + 1] is >= '0' and <= '9'
        && value[index - 2] is 'G' or 'g'
        && value[index - 1] is 'H' or 'h';

    private static bool IsAsciiPunctuation(char character) =>
        character is >= '!' and <= '/'
            or >= ':' and <= '@'
            or >= '[' and <= '`'
            or >= '{' and <= '~';
}
