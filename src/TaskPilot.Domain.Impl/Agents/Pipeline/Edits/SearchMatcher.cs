using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// The tolerant search of a modify edit (C13, C14a, ADR 0140). Order: exact, entity-decoded exact, normalized line window
/// (line ends and leading / trailing whitespace ignored), then the same without copied line-number prefixes. A step that finds
/// more than one place stops the search: it never guesses.
/// </summary>
internal static partial class SearchMatcher
{
    private const int ClosestCount = 3;
    private const int ComparedSearchLines = 5;
    private const int ComparedLineLength = 200;

    internal enum Status
    {
        Applied,
        NotFound,
        Ambiguous,
    }

    internal readonly record struct Match(Status Status, string? Content);

    // A numbered line of the files section: "12| text" ("12|" when the line is blank).
    [GeneratedRegex(@"^\s*\d+\|( |$)")]
    private static partial Regex LineNumberPrefix();

    internal static Match Replace(string content, string search, string replace)
    {
        var match = Find(content, search, replace);
        // Review 1 R1-01..03: copied line numbers are stripped only when the file itself has no "n| " line (otherwise a real line
        // could be rewritten or a wrong line matched), and the replacement only when every one of its lines is numbered.
        // Review 2 R2-03: a search of blank numbered lines only would strip to a bare line end and match anywhere.
        if (match.Status != Status.NotFound || !AllNumbered(search) || HasNumberedLines(content)
            || StripNumbers(search).Trim().Length == 0)
        {
            return match;
        }

        return Find(content, StripNumbers(search), AllNumbered(replace) ? StripNumbers(replace) : replace);
    }

    /// <summary>Whether any line of the text looks like a numbered line of the files section (<c>n| text</c>).</summary>
    internal static bool HasNumberedLines(string text) => Lines(text).Any(l => LineNumberPrefix().IsMatch(l));

    /// <summary>Whether every non-blank line carries a copied line number.</summary>
    internal static bool AllNumbered(string text)
    {
        var lines = Lines(text).Where(l => l.Trim().Length > 0).ToList();
        return lines.Count > 0 && lines.All(l => LineNumberPrefix().IsMatch(l));
    }

    internal static string StripNumbers(string text) =>
        string.Join('\n', text.Split('\n').Select(l => LineNumberPrefix().Replace(l.TrimEnd('\r'), string.Empty)));

    /// <summary>The file lines most like the search text, as <c>n| line</c> (C14); ties by line number.</summary>
    internal static string ClosestLines(string content, string search)
    {
        var wanted = Lines(AllNumbered(search) ? StripNumbers(search) : search)
            .Select(Cut).Where(l => l.Length > 0).Take(ComparedSearchLines).ToList();
        var best = Lines(content)
            .Select((line, index) => (line, number: index + 1, compared: Cut(line)))
            .Where(x => x.compared.Length > 0)
            .Select(x => (x.line, x.number, score: wanted.Count == 0 ? 0 : wanted.Max(w => Similarity(x.compared, w))))
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.number)
            .Take(ClosestCount);
        var text = new StringBuilder();
        foreach (var (line, number, _) in best)
        {
            var shown = line.Length <= ComparedLineLength ? line : line[..ComparedLineLength] + "...";
            text.Append(CultureInfo.InvariantCulture, $"\n{number}| {shown}");
        }

        return text.ToString();
    }

    internal static string WithLineEnds(string text, string eol)
    {
        var lf = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        return eol == "\n" ? lf : lf.Replace("\n", eol, StringComparison.Ordinal);
    }

    private static Match Find(string content, string search, string replace)
    {
        var exact = Exact(content, search, replace);
        if (exact.Status != Status.NotFound)
        {
            return exact;
        }

        // 3.8 review 1, R1-01: sections reach the model HTML-escaped, so it may copy `&lt;` instead of `<`.
        var escaped = search.Contains("&lt;", StringComparison.Ordinal) || search.Contains("&gt;", StringComparison.Ordinal)
            || search.Contains("&amp;", StringComparison.Ordinal);
        if (escaped)
        {
            var decoded = Exact(content, EditSet.Unescape(search), EditSet.Unescape(replace));
            if (decoded.Status != Status.NotFound)
            {
                return decoded;
            }
        }

        var window = Window(content, search, replace);
        return window.Status == Status.NotFound && escaped
            ? Window(content, EditSet.Unescape(search), EditSet.Unescape(replace))
            : window;
    }

    // An LF search of a CRLF file is converted (replacement included) so the file keeps its line ends.
    private static Match Exact(string content, string search, string replace)
    {
        var count = Occurrences(content, search);
        if (count == 0 && content.Contains("\r\n", StringComparison.Ordinal) && search.Contains('\n', StringComparison.Ordinal)
            && !search.Contains('\r', StringComparison.Ordinal))
        {
            search = search.Replace("\n", "\r\n", StringComparison.Ordinal);
            replace = WithLineEnds(replace, "\r\n");
            count = Occurrences(content, search);
        }

        if (count != 1)
        {
            return new Match(count == 0 ? Status.NotFound : Status.Ambiguous, null);
        }

        // Review 2 R2-01: a CRLF file keeps CRLF even when a one-line search brings a multi-line replacement.
        if (IsCrlf(content))
        {
            replace = WithLineEnds(replace, "\r\n");
        }

        var index = content.IndexOf(search, StringComparison.Ordinal);
        return new Match(Status.Applied, string.Concat(content.AsSpan(0, index), replace, content.AsSpan(index + search.Length)));
    }

    // Every line end of the file is CRLF (a mixed file is left as the model wrote it).
    private static bool IsCrlf(string content) =>
        content.Contains("\r\n", StringComparison.Ordinal)
        && !content.Replace("\r\n", string.Empty, StringComparison.Ordinal).Contains('\n', StringComparison.Ordinal);

    // Overlapping occurrences count too ("aa" in "aaa" is ambiguous); stops at 2.
    private static int Occurrences(string content, string search)
    {
        var count = 0;
        var index = content.IndexOf(search, StringComparison.Ordinal);
        while (index >= 0 && count < 2)
        {
            count++;
            index = index + 1 < content.Length ? content.IndexOf(search, index + 1, StringComparison.Ordinal) : -1;
        }

        return count;
    }

    // C13: whole lines compared trimmed; the replaced span is the original lines of the single matching window.
    private static Match Window(string content, string search, string replace)
    {
        var wanted = Lines(search);
        var wholeLines = search.EndsWith('\n');
        var first = wanted.FindIndex(l => l.Trim().Length > 0);
        if (first < 0)
        {
            return new Match(Status.NotFound, null);
        }

        var lines = Lines(content);
        var found = -1;
        for (var start = 0; start + wanted.Count <= lines.Count; start++)
        {
            var offset = 0;
            while (offset < wanted.Count && lines[start + offset].AsSpan().Trim().SequenceEqual(wanted[offset].AsSpan().Trim()))
            {
                offset++;
            }

            if (offset < wanted.Count)
            {
                continue;
            }

            if (found >= 0)
            {
                return new Match(Status.Ambiguous, null);
            }

            found = start;
        }

        if (found < 0)
        {
            return new Match(Status.NotFound, null);
        }

        var from = 0;
        for (var i = 0; i < found; i++)
        {
            from = content.IndexOf('\n', from) + 1;
        }

        var to = from;
        for (var i = 0; i < wanted.Count; i++)
        {
            var newline = content.IndexOf('\n', to);
            if (newline < 0)
            {
                to = content.Length;
                break;
            }

            // The last line keeps its line end unless the search included one.
            if (i < wanted.Count - 1 || wholeLines)
            {
                to = newline + 1;
            }
            else
            {
                to = newline > 0 && content[newline - 1] == '\r' ? newline - 1 : newline;
            }
        }

        var eol = content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var replacement = WithLineEnds(Reindent(replace, Indent(wanted[first]), Indent(lines[found + first])), eol);
        if (wholeLines && replacement.Length > 0 && !replacement.EndsWith('\n') && content[..to].EndsWith('\n'))
        {
            replacement += eol;
        }

        return new Match(Status.Applied, string.Concat(content.AsSpan(0, from), replacement, content.AsSpan(to)));
    }

    // The model's text moved by the indentation difference between its first line and the file's.
    private static string Reindent(string text, string modelIndent, string fileIndent) =>
        modelIndent == fileIndent
            ? text
            : string.Join('\n', text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line =>
                line.Trim().Length > 0 && line.StartsWith(modelIndent, StringComparison.Ordinal)
                    ? fileIndent + line[modelIndent.Length..]
                    : line));

    private static string Indent(string line) => line[..(line.Length - line.TrimStart().Length)];

    // Lines without their line ends; a final line end adds no empty line.
    private static List<string> Lines(string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (lines.Count > 1 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static string Cut(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length <= ComparedLineLength ? trimmed : trimmed[..ComparedLineLength];
    }

    // Normalized Levenshtein ratio: 1 is equal, 0 shares nothing.
    private static double Similarity(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }

            (previous, current) = (current, previous);
        }

        return 1d - ((double)previous[b.Length] / Math.Max(a.Length, b.Length));
    }
}
