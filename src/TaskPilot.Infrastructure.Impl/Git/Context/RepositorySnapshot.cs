using System.Text;
using LibGit2Sharp;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>
/// The files of one commit, read from the object database only: a tree walk and blob reads, never a checkout, a working tree or
/// a filter, and nothing from the repository is run (3.5b G5). Excluded paths are never listed, so they cannot be read.
/// </summary>
internal sealed class RepositorySnapshot
{
    // DECISION (3.5b, ADR 0109): hard limits on the walk. A few small tree objects that reference each other many times expand
    // into billions of paths, so the size limit of a clone does not bound a listing. The walk is breadth first and in ordinal
    // order, so what is left out is always the same, and the deepest.
    public const int MaxFiles = 50_000;
    public const int MaxEntries = 200_000;
    public const int MaxPathLength = 1024;

    private readonly Repository _repository;
    private readonly Dictionary<string, ObjectId> _files;
    private readonly Dictionary<string, string?> _contents = new(StringComparer.Ordinal);

    private RepositorySnapshot(Repository repository, Dictionary<string, ObjectId> files, bool incomplete)
    {
        _repository = repository;
        _files = files;
        Incomplete = incomplete;
    }

    /// <summary>The paths that pass the path rules, in no particular order.</summary>
    public IReadOnlyCollection<string> Paths => _files.Keys;

    /// <summary>True when a limit of the walk left files out.</summary>
    public bool Incomplete { get; }

    public static RepositorySnapshot Read(Repository repository, Commit commit, CancellationToken cancellationToken)
    {
        var files = new Dictionary<string, ObjectId>(StringComparer.Ordinal);
        var folders = new Queue<(Tree Tree, string Prefix)>();
        folders.Enqueue((commit.Tree, string.Empty));
        var visited = 0;
        var incomplete = false;

        while (folders.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (tree, prefix) = folders.Dequeue();
            foreach (var entry in tree.OrderBy(entry => entry.Name, StringComparer.Ordinal))
            {
                if (++visited > MaxEntries || files.Count >= MaxFiles)
                {
                    return new RepositorySnapshot(repository, files, incomplete: true);
                }

                var path = prefix + entry.Name;
                if (path.Length > MaxPathLength)
                {
                    incomplete = true;
                    continue;
                }

                // Submodules (git links) have no content here, and a symbolic link's blob is only a path: both are skipped.
                if (entry.TargetType == TreeEntryTargetType.Tree)
                {
                    if (!RepositoryExclusions.IsExcludedDirectory(entry.Name))
                    {
                        folders.Enqueue(((Tree)entry.Target, path + "/"));
                    }
                }
                else if (entry.TargetType == TreeEntryTargetType.Blob && entry.Mode != Mode.SymbolicLink
                    && !RepositoryExclusions.IsExcludedFileName(entry.Name))
                {
                    files.TryAdd(path, entry.Target.Id);
                }
            }
        }

        return new RepositorySnapshot(repository, files, incomplete);
    }

    /// <summary>True when the file is small enough to be read. Only the object's header is looked at.</summary>
    public bool IsWithinSizeLimit(string path) =>
        !RepositoryExclusions.IsTooLarge(_repository.ObjectDatabase.RetrieveObjectMetadata(_files[path]).Size);

    /// <summary>
    /// The text of a listed file with '\n' line ends, or null when it is too large or binary. A file over the size limit is not
    /// loaded; a binary one is read no further than the binary check.
    /// </summary>
    public string? ReadText(string path)
    {
        if (!_contents.TryGetValue(path, out var content))
        {
            content = IsWithinSizeLimit(path) ? Load(_files[path]) : null;
            _contents.Add(path, content);
        }

        return content;
    }

    private string? Load(ObjectId id)
    {
        var blob = _repository.Lookup<Blob>(id)
            ?? throw new InvalidOperationException("The clone is missing an object that its tree names.");

        // No FilteringOptions: the bytes as stored, so no filter (LFS, line endings) is ever involved.
        using var stream = blob.GetContentStream();
        var start = new byte[RepositoryExclusions.BinaryProbeBytes];
        var read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        if (RepositoryExclusions.LooksBinary(start.AsSpan(0, read)))
        {
            return null;
        }

        using var all = new MemoryStream();
        all.Write(start, 0, read);
        stream.CopyTo(all);

        // Invalid UTF-8 becomes replacement characters; a byte order mark is not content.
        var text = Encoding.UTF8.GetString(all.GetBuffer(), 0, (int)all.Length);
        return (text.StartsWith('﻿') ? text[1..] : text).Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
