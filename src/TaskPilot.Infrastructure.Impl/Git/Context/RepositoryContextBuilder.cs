using LibGit2Sharp;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>What the context needs to know about the link besides the clone.</summary>
internal sealed record RepositoryContextSource(RepositoryUrl Url, BranchName DefaultBranch);

/// <summary>
/// Builds the context of one commit (3.5b G7, ADR 0109): header, tree, README, then the files that match the query, until the
/// budget is spent. The result depends only on the commit, the link's address and the request.
/// </summary>
/// <remarks>
/// This is also the seam that takes a local repository path (G12). It is internal: only the provider, with a path from the clone
/// locator, and the tests can reach it.
/// </remarks>
internal sealed class RepositoryContextBuilder(ITokenEstimator estimator)
{
    /// <summary>The README and every file take at most one part in this many of what is left of the budget.</summary>
    public const int FileShare = 4;

    // DECISION (3.5b, ADR 0109): the tree has the same share as a file. With the 200 entry limit alone it would take most of a
    // small budget and leave no room for the README or any file. It is shortened to fit, and left out when one entry does not.
    public const int TreeShare = 4;

    // DECISION (3.5b, ADR 0109): when the per-file cap falls below this, no further file is added. The cap shrinks with each
    // file, and smaller cuts hold only a line or two; stopping also bounds how many files are read.
    public const int MinFileCapTokens = 40;

    private const string RemoteBranchPrefix = "refs/remotes/origin/";

    public Result<RepositoryContextResult> Build(
        string repositoryPath,
        RepositoryContextSource source,
        RepositoryContextRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Repository.IsValid(repositoryPath))
        {
            return Result.Failure<RepositoryContextResult>(ProjectErrors.RepositoryNotSynced);
        }

        using var repository = new Repository(repositoryPath);
        var branch = request.Branch ?? source.DefaultBranch;
        if (FindHead(repository, branch) is not { } commit)
        {
            return Result.Failure<RepositoryContextResult>(ProjectErrors.BranchNotFound);
        }

        var snapshot = RepositorySnapshot.Read(repository, commit, cancellationToken);
        var buffer = new ContextBuffer(estimator, request.TokenBudget);

        // The content has a fixed order: without room for the header, nothing else goes in.
        if (!buffer.TryAppend(ContextDelimiters.RepositoryHeader(DisplayName(source.Url), branch.Value, commit.Sha)))
        {
            buffer.Close();
        }

        AppendTree(buffer, snapshot);

        var files = new List<RepositoryContextFile>();
        var omitted = 0;
        var readme = FindReadme(snapshot);
        if (readme is not null && !TryAppendFile(buffer, snapshot, readme, files))
        {
            omitted++;
        }

        var ranking = new RepositoryRanking(request.Query, request.PathHints);
        foreach (var path in Rank(snapshot, ranking, readme, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // A file that is too large or turns out to be binary is excluded, not left out by the budget.
            if (!snapshot.IsWithinSizeLimit(path)
                || (HasRoomFor(buffer, path) && snapshot.ReadText(path) is null))
            {
                continue;
            }

            // DECISION (3.5b, ADR 0109): past the end of the budget only the size is checked, so a binary file without a known
            // extension that was never read still counts as omitted. Rejected: reading every remaining match to count it.
            if (!TryAppendFile(buffer, snapshot, path, files))
            {
                omitted++;
            }
        }

        var context = buffer.ToString();
        return Result.Success(
            new RepositoryContextResult(context, estimator.Estimate(context), commit.Sha, files.AsReadOnly(), omitted));
    }

    // DECISION (3.5b): the reference is matched by its exact name in the list. A lookup by name goes to the file system for a
    // loose reference, where Windows would answer "Main" with "main".
    private static Commit? FindHead(Repository repository, BranchName branch)
    {
        var name = RemoteBranchPrefix + branch.Value;
        var reference = repository.Refs.FirstOrDefault(r => string.Equals(r.CanonicalName, name, StringComparison.Ordinal));

        // A symbolic reference (origin/HEAD) is not a branch.
        return (reference as DirectReference)?.Target as Commit;
    }

    // "host/owner/name": no scheme and no ".git". The URL can hold neither user information nor a query (RepositoryUrl).
    private static string DisplayName(RepositoryUrl url)
    {
        var path = url.Value.AbsolutePath.Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        return path.Length == 0 ? url.Value.Authority : $"{url.Value.Authority}/{path}";
    }

    private static void AppendTree(ContextBuffer buffer, RepositorySnapshot snapshot)
    {
        if (snapshot.Paths.Count == 0)
        {
            return;
        }

        var cap = buffer.Remaining / TreeShare;
        var block = TreeBlock(snapshot, RepositoryTreeRenderer.MaxEntries);
        if (buffer.Estimate(block) > cap)
        {
            string? fitting = null;
            var low = 1;
            var high = RepositoryTreeRenderer.MaxEntries - 1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                var candidate = TreeBlock(snapshot, middle);
                if (buffer.Estimate(candidate) <= cap)
                {
                    fitting = candidate;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            if (fitting is null)
            {
                return;
            }

            block = fitting;
        }

        buffer.TryAppend(block);
    }

    private static string TreeBlock(RepositorySnapshot snapshot, int maxEntries) =>
        ContextDelimiters.TreeOpen
        + RepositoryTreeRenderer.Render(snapshot.Paths, maxEntries)
        + (snapshot.Incomplete ? "... (listing incomplete: repository too big to list)\n" : string.Empty)
        + ContextDelimiters.TreeClose;

    // DECISION (3.5b, ADR 0109): "the first README.* at the root" is README.md when there is one, else the first README.* in
    // ordinal order (so README.es.md does not win over README.md), else a plain README, which many repositories use. A
    // candidate that is binary or too large is skipped.
    private static string? FindReadme(RepositorySnapshot snapshot) =>
        snapshot.Paths
            .Where(path => !path.Contains('/')
                && (path.Equals("README", StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith("README.", StringComparison.OrdinalIgnoreCase)))
            .OrderBy(path => path.Equals("README.md", StringComparison.OrdinalIgnoreCase) ? 0 : path.Contains('.') ? 1 : 2)
            .ThenBy(path => path, StringComparer.Ordinal)
            .FirstOrDefault(path => snapshot.ReadText(path) is not null);

    // The best path matches also have their content searched. Files that match neither way are not relevant and stay out.
    private static List<string> Rank(
        RepositorySnapshot snapshot, RepositoryRanking ranking, string? readme, CancellationToken cancellationToken)
    {
        var byPath = Order(snapshot.Paths
            .Where(path => path != readme)
            .Select(path => (Path: path, Score: ranking.ScorePath(path))))
            .ToList();

        var scored = new List<(string Path, int Score)>();
        foreach (var (path, score) in byPath.Take(RepositoryRanking.ContentCandidates))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (snapshot.ReadText(path) is { } content)
            {
                scored.Add((path, score + ranking.ScoreContent(content)));
            }
        }

        scored.AddRange(byPath.Skip(RepositoryRanking.ContentCandidates));
        return Order(scored.Where(file => file.Score > 0)).Select(file => file.Path).ToList();
    }

    private static IOrderedEnumerable<(string Path, int Score)> Order(IEnumerable<(string Path, int Score)> files) =>
        files.OrderByDescending(file => file.Score)
            .ThenBy(file => file.Path.Length)
            .ThenBy(file => file.Path, StringComparer.Ordinal);

    // False when the budget is spent, or not even the delimiters of a cut file fit in the cap: then the file need not be read.
    private static bool HasRoomFor(ContextBuffer buffer, string path)
    {
        var cap = buffer.Remaining / FileShare;
        return cap >= MinFileCapTokens
            && buffer.Estimate(ContextDelimiters.FileBlock(path, string.Empty, truncated: true)) <= cap;
    }

    // Appends the whole file when it fits in its cap, else as much of its start as fits, marked as cut. False when the budget
    // leaves no room for it.
    private static bool TryAppendFile(
        ContextBuffer buffer, RepositorySnapshot snapshot, string path, List<RepositoryContextFile> files)
    {
        if (!HasRoomFor(buffer, path) || snapshot.ReadText(path) is not { } content)
        {
            return false;
        }

        var cap = buffer.Remaining / FileShare;
        var truncated = false;
        var block = ContextDelimiters.FileBlock(path, content, truncated: false);
        if (buffer.Estimate(block) > cap)
        {
            var length = LongestFittingPrefix(buffer, path, content, cap);
            if (length == 0)
            {
                return false;
            }

            truncated = true;
            block = ContextDelimiters.FileBlock(path, content[..length], truncated: true);
        }

        var tokens = buffer.Estimate(block);
        if (!buffer.TryAppend(block))
        {
            return false;
        }

        files.Add(new RepositoryContextFile(path, tokens, truncated));
        return true;
    }

    // The cut moves back to the end of a line when that keeps at least half of what fits, and never splits a surrogate pair.
    private static int LongestFittingPrefix(ContextBuffer buffer, string path, string content, int cap)
    {
        var low = 1;
        var high = content.Length - 1;
        var best = 0;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var length = WholeCharacters(content, middle);
            if (buffer.Estimate(ContextDelimiters.FileBlock(path, content[..length], truncated: true)) <= cap)
            {
                best = length;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (best == 0)
        {
            return 0;
        }

        var lineEnd = content.LastIndexOf('\n', best - 1) + 1;
        var cut = lineEnd >= (best + 1) / 2 ? lineEnd : best;

        // A shorter text can read as a delimiter where the longer one did not ("<files" is not, but is cut to "<file"), and
        // escaping it makes the block longer, so the final cut is measured again.
        return buffer.Estimate(ContextDelimiters.FileBlock(path, content[..cut], truncated: true)) <= cap ? cut : best;
    }

    private static int WholeCharacters(string content, int length) =>
        length > 0 && char.IsHighSurrogate(content[length - 1]) ? length - 1 : length;
}
