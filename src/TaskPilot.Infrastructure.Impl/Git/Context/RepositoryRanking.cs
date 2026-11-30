using System.Text;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>
/// Keyword relevance of files for a query (3.5b G7, ADR 0109). Words are compared whole and in lower case after splitting
/// identifiers on camelCase, '_', '-', path separators and any other character that is not a letter or a digit.
/// </summary>
internal sealed class RepositoryRanking
{
    /// <summary>The "top-N path candidates" whose content is searched too.</summary>
    public const int ContentCandidates = 50;

    // DECISION (3.5b, ADR 0109): the weights. A word in the file name beats the same word in a folder, which beats the word in
    // the content (counted once per word, so a long file does not win by repetition). A path hint outranks any keyword score.
    private const int FileNameScore = 10;
    private const int DirectoryScore = 3;
    private const int ContentScore = 1;
    private const int HintScore = 1000;

    // DECISION: single characters match noise, and the query has no length limit, so only the first 32 distinct words count.
    private const int MinTermLength = 2;
    private const int MaxTerms = 32;

    private readonly HashSet<string> _terms;
    private readonly string[] _hints;

    public RepositoryRanking(string query, IReadOnlyList<string> pathHints)
    {
        _terms = Words(query).Where(word => word.Length >= MinTermLength)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxTerms)
            .ToHashSet(StringComparer.Ordinal);
        _hints = pathHints.Select(NormalizeHint).Where(hint => hint.Length > 0).ToArray();
    }

    /// <summary>Score from the path alone: name and folder matches plus the hint boost.</summary>
    public int ScorePath(string path)
    {
        var slash = path.LastIndexOf('/');
        var nameWords = PathWords(path[(slash + 1)..]);
        var directoryWords = slash < 0 ? [] : PathWords(path[..slash]);

        var score = 0;
        foreach (var term in _terms)
        {
            if (nameWords.Contains(term))
            {
                score += FileNameScore;
            }
            else if (directoryWords.Contains(term))
            {
                score += DirectoryScore;
            }
        }

        // A hint names a file or a folder; it is compared exactly (git paths are case-sensitive).
        return _hints.Any(hint => path == hint || path.StartsWith(hint + "/", StringComparison.Ordinal))
            ? score + HintScore
            : score;
    }

    /// <summary>One point for each query word the content contains.</summary>
    public int ScoreContent(string content)
    {
        var missing = new HashSet<string>(_terms, StringComparer.Ordinal);
        foreach (var word in Words(content))
        {
            if (missing.Count == 0)
            {
                break;
            }

            missing.Remove(word);
        }

        return (_terms.Count - missing.Count) * ContentScore;
    }

    /// <summary>Lower-case words of a text, with identifiers split: "HTTPServer_v2-api" gives http, server, v2, api.</summary>
    public static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var current = text[i];
            if (!char.IsLetterOrDigit(current))
            {
                if (word.Length > 0)
                {
                    yield return Take(word);
                }

                continue;
            }

            if (word.Length > 0 && char.IsUpper(current)
                // "taskId" splits before 'I'; "HTTPServer" splits before the 'S' that starts "Server".
                && (!char.IsUpper(text[i - 1]) || (i + 1 < text.Length && char.IsLower(text[i + 1]))))
            {
                yield return Take(word);
            }

            word.Append(char.ToLowerInvariant(current));
        }

        if (word.Length > 0)
        {
            yield return Take(word);
        }

        static string Take(StringBuilder builder)
        {
            var value = builder.ToString();
            builder.Clear();
            return value;
        }
    }

    // Also keeps each run of letters and digits unsplit, so a query typed in lower case ("readme", "dbcontext") still matches
    // "ReadMe" or "DbContext".
    private static HashSet<string> PathWords(string path)
    {
        var words = Words(path).ToHashSet(StringComparer.Ordinal);
        foreach (var segment in path.Split('/'))
        {
            var dot = segment.LastIndexOf('.');
            var stem = dot > 0 ? segment[..dot] : segment;
            words.Add(string.Concat(stem.Where(char.IsLetterOrDigit)).ToLowerInvariant());
        }

        return words;
    }

    private static string NormalizeHint(string hint)
    {
        var normalized = hint.StartsWith("./", StringComparison.Ordinal) ? hint[2..] : hint;
        return normalized.TrimEnd('/');
    }
}
