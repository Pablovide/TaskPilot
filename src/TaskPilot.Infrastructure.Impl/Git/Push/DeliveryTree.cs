using System.Text;
using LibGit2Sharp;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Infrastructure.Git.Files;

namespace TaskPilot.Infrastructure.Git.Push;

/// <summary>
/// Builds the tree of the agent's commit from the tree of the base commit and the net changes (G4, C14), in the object database
/// only: no checkout, no filter, no attribute, no hook.
/// </summary>
internal static class DeliveryTree
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    /// The new tree, or null when a change does not fit the base exactly: another content than the reviewed one, a path that is
    /// not a plain file, or a parent that is a file, a symbolic link or a submodule.
    /// </summary>
    public static Tree? Build(Repository repository, Tree baseTree, IReadOnlyList<DeliveryChange> changes)
    {
        var paths = changes.Select(change => change.Path).ToHashSet(StringComparer.Ordinal);
        if (changes.Count == 0 || paths.Count != changes.Count)
        {
            return null;
        }

        var tree = TreeDefinition.From(baseTree);
        foreach (var change in changes)
        {
            if (!RepositoryFileReader.ValidPath(change.Path)
                || change.Path.Contains('\\', StringComparison.Ordinal)
                || !ParentsAreFolders(baseTree, change.Path, paths)
                || !Apply(repository, tree, baseTree[change.Path], change))
            {
                return null;
            }
        }

        var result = repository.ObjectDatabase.CreateTree(tree);
        return result.Id == baseTree.Id ? null : result;
    }

    private static bool Apply(Repository repository, TreeDefinition tree, TreeEntry? entry, DeliveryChange change)
    {
        switch (change)
        {
            case { Kind: EditKind.Create, OldText: null, NewText: { } text }:
                return entry is null && Write(repository, tree, change.Path, text, Mode.NonExecutableFile);
            case { Kind: EditKind.Modify, OldText: { } old, NewText: { } text }:
                return IsFileWith(entry, old) && Write(repository, tree, change.Path, text, entry!.Mode);
            case { Kind: EditKind.Delete, OldText: { } old, NewText: null }:
                if (!IsFileWith(entry, old))
                {
                    return false;
                }

                tree.Remove(change.Path);
                return true;
            default:
                return false;
        }
    }

    private static bool Write(Repository repository, TreeDefinition tree, string path, string text, Mode mode)
    {
        if (Encode(text) is not { } bytes)
        {
            return false;
        }

        // From a stream without a path: with one, libgit2 would apply the filters of the repository's attributes.
        using var content = new MemoryStream(bytes, writable: false);
        tree.Add(path, repository.ObjectDatabase.CreateBlob(content), mode);
        return true;
    }

    // Byte for byte (C14): a byte order mark or an encoding that the text does not carry must not be rewritten in silence.
    private static bool IsFileWith(TreeEntry? entry, string text)
    {
        if (entry is not { Mode: Mode.NonExecutableFile or Mode.NonExecutableGroupWritableFile or Mode.ExecutableFile, Target: Blob blob }
            || Encode(text) is not { } expected
            || blob.Size != expected.Length)
        {
            return false;
        }

        using var stream = blob.GetContentStream();
        using var actual = new MemoryStream(expected.Length);
        stream.CopyTo(actual);
        return actual.ToArray().AsSpan().SequenceEqual(expected);
    }

    // Each parent is a folder at the base or does not exist; and no other change of this commit puts a file there.
    private static bool ParentsAreFolders(Tree baseTree, string path, HashSet<string> changed)
    {
        for (var end = path.IndexOf('/', StringComparison.Ordinal); end >= 0; end = path.IndexOf('/', end + 1))
        {
            var parent = path[..end];
            if (changed.Contains(parent) || baseTree[parent] is { Mode: not Mode.Directory })
            {
                return false;
            }
        }

        return true;
    }

    // Null for a text with half a surrogate pair, which has no UTF-8 form.
    private static byte[]? Encode(string text)
    {
        try
        {
            return StrictUtf8.GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }
}
