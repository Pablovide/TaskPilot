using System.Text;
using LibGit2Sharp;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git.Context;
using FileReadStatus = TaskPilot.Domain.Agents.Llm.FileStatus;

namespace TaskPilot.Infrastructure.Git.Files;

/// <summary>Reads bounded UTF-8 blobs from the Worker clone without changing its object database.</summary>
internal sealed class RepositoryFileReader(IProjectRepository projects, IRepositoryCloneLocator clones) : IRepositoryFileReader
{
    private const string RemotePrefix = "refs/remotes/origin/";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task<Result<RepositoryBase>> ResolveBaseAsync(ProjectId project, BranchName? workingBranch, CancellationToken cancellationToken)
    {
        var link = (await projects.GetByIdAsync(project, cancellationToken))?.RepositoryLink;
        if (link is not { HasSuccessfulSync: true } || !clones.TryGetClonePath(project, link.Id, out var path))
            return Result.Failure<RepositoryBase>(ProjectErrors.RepositoryNotSynced);
        try
        {
            using var repo = new Repository(path);
            var defaultName = RemotePrefix + link.DefaultBranch.Value;
            var defaultRef = repo.Refs.FirstOrDefault(r => r.CanonicalName == defaultName) as DirectReference;
            if (defaultRef?.Target is not Commit defaultCommit) return Result.Failure<RepositoryBase>(ProjectErrors.RepositoryNotSynced);
            var selected = workingBranch is null ? null : repo.Refs.FirstOrDefault(r => r.CanonicalName == RemotePrefix + workingBranch.Value) as DirectReference;
            var commit = selected?.Target as Commit ?? defaultCommit;
            var branch = selected?.Target is Commit ? workingBranch!.Value : link.DefaultBranch.Value;
            return Result.Success(new RepositoryBase(commit.Sha.ToLowerInvariant(), branch, link.DefaultBranch.Value));
        }
        catch (LibGit2SharpException) { return Result.Failure<RepositoryBase>(ProjectErrors.RepositoryNotSynced); }
    }

    public async Task<Result<IReadOnlyList<RepositoryFileState>>> ReadAsync(ProjectId project, string commit,
        IReadOnlyList<string> paths, int maxBytesPerFile, CancellationToken cancellationToken)
    {
        var link = (await projects.GetByIdAsync(project, cancellationToken))?.RepositoryLink;
        var notSynced = Result.Failure<IReadOnlyList<RepositoryFileState>>(ProjectErrors.RepositoryNotSynced);
        if (link is not { HasSuccessfulSync: true }) return notSynced;
        // A sync during the run replaces the clone; the commit the run is based on is then in the previous one (ADR 0160).
        var result = clones.TryGetClonePath(project, link.Id, out var current)
            ? await ReadFromAsync(current, commit, paths, maxBytesPerFile, cancellationToken) : notSynced;
        return result.IsFailure && clones.TryGetPreviousClonePath(project, link.Id, out var previous)
            ? await ReadFromAsync(previous, commit, paths, maxBytesPerFile, cancellationToken) : result;
    }

    private static async Task<Result<IReadOnlyList<RepositoryFileState>>> ReadFromAsync(string path, string commit,
        IReadOnlyList<string> paths, int maxBytesPerFile, CancellationToken cancellationToken)
    {
        try
        {
            using var repo = new Repository(path);
            if (repo.Lookup<Commit>(commit) is not { } target) return Result.Failure<IReadOnlyList<RepositoryFileState>>(ProjectErrors.RepositoryNotSynced);
            var result = new List<RepositoryFileState>(paths.Count);
            foreach (var requested in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!ValidPath(requested)) { result.Add(new(requested, FileReadStatus.Invalid, null)); continue; }
                var normalized = requested.Replace('\\', '/');
                if (RepositoryExclusions.IsExcludedPath(normalized)) { result.Add(new(requested, FileReadStatus.Excluded, null)); continue; }
                var entry = Find(target.Tree, normalized);
                if (entry?.Target is not Blob blob) { result.Add(new(requested, FileReadStatus.Missing, null)); continue; }
                if (blob.Size > maxBytesPerFile) { result.Add(new(requested, FileReadStatus.TooLarge, null)); continue; }
                using var stream = blob.GetContentStream();
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory, cancellationToken);
                var bytes = memory.ToArray();
                if (RepositoryExclusions.LooksBinary(bytes)) { result.Add(new(requested, FileReadStatus.Binary, null)); continue; }
                try { result.Add(new(requested, FileReadStatus.Present, StrictUtf8.GetString(bytes))); }
                catch (DecoderFallbackException) { result.Add(new(requested, FileReadStatus.Binary, null)); }
            }
            return Result.Success<IReadOnlyList<RepositoryFileState>>(result);
        }
        catch (LibGit2SharpException) { return Result.Failure<IReadOnlyList<RepositoryFileState>>(ProjectErrors.RepositoryNotSynced); }
    }

    private static TreeEntry? Find(Tree tree, string path)
    {
        var parts = path.Split('/');
        Tree current = tree;
        for (var i = 0; i < parts.Length; i++)
        {
            var entry = current[parts[i]];
            if (entry is null) return null;
            if (i == parts.Length - 1) return entry;
            if (entry.Target is not Tree child) return null;
            current = child;
        }
        return null;
    }

    internal static bool ValidPath(string? path) => !string.IsNullOrWhiteSpace(path)
        && !Path.IsPathRooted(path) && !path.StartsWith('/') && !path.StartsWith('\\')
        // Path.IsPathRooted knows drive letters only on Windows; the Worker runs on Linux.
        && !(path.Length > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        && path.Split(['/', '\\'], StringSplitOptions.None).All(p => p.Length > 0 && p != "." && p != "..")
        && !path.Replace('\\', '/').Split('/').Any(p => p.Equals(".git", StringComparison.OrdinalIgnoreCase));
}
