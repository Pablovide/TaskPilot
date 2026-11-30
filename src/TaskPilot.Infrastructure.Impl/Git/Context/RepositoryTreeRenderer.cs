using System.Text;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>
/// The compact file tree of a context (3.5b G7, ADR 0109). Entries down to <see cref="MaxDepth"/> are listed and at most
/// <see cref="MaxEntries"/> in total; a folder that is not opened shows how many files it holds. Folders are opened breadth
/// first, so a large repository keeps its top-level shape. Entries are in ordinal order.
/// </summary>
internal static class RepositoryTreeRenderer
{
    public const int MaxDepth = 4;

    public const int MaxEntries = 200;

    private const string Indent = "  ";

    /// <summary>The tree lines (without the delimiters) for these file paths; empty when there is no file.</summary>
    public static string Render(IEnumerable<string> paths, int maxEntries = MaxEntries)
    {
        var root = new Node();
        foreach (var path in paths)
        {
            var node = root;
            var segments = path.Split('/');
            for (var i = 0; i < segments.Length; i++)
            {
                node.FileCount++;
                if (!node.Children.TryGetValue(segments[i], out var child))
                {
                    child = new Node();
                    node.Children.Add(segments[i], child);
                }

                node = child;
            }
        }

        var listed = Open(root, maxEntries);
        var text = new StringBuilder();
        Write(text, root, listed, depth: 0);
        return text.ToString();
    }

    // Decides which folders are opened and how many of their children are shown, spending the entry limit level by level.
    private static Dictionary<Node, int> Open(Node root, int maxEntries)
    {
        var listed = new Dictionary<Node, int>();
        var remaining = maxEntries;
        var queue = new Queue<(Node Node, int Depth)>();
        queue.Enqueue((root, 0));

        while (queue.Count > 0)
        {
            var (node, depth) = queue.Dequeue();
            // The root is always opened, cut at the limit; another folder is opened only when all its children fit.
            if (node != root && (depth >= MaxDepth || node.Children.Count > remaining))
            {
                continue;
            }

            var count = Math.Min(node.Children.Count, remaining);
            listed.Add(node, count);
            remaining -= count;
            foreach (var child in node.Children.Values.Take(count).Where(child => child.IsDirectory))
            {
                queue.Enqueue((child, depth + 1));
            }
        }

        return listed;
    }

    // Recursion is bounded by MaxDepth: nothing below it is ever opened.
    private static void Write(StringBuilder text, Node node, Dictionary<Node, int> listed, int depth)
    {
        var count = listed[node];
        foreach (var (name, child) in node.Children.Take(count))
        {
            for (var i = 0; i < depth; i++)
            {
                text.Append(Indent);
            }

            text.Append(ContextDelimiters.EscapeName(name));
            if (!child.IsDirectory)
            {
                text.Append('\n');
            }
            else if (listed.ContainsKey(child))
            {
                text.Append("/\n");
                Write(text, child, listed, depth + 1);
            }
            else
            {
                text.Append("/ (").Append(Files(child.FileCount)).Append(")\n");
            }
        }

        var hidden = node.Children.Values.Skip(count).ToList();
        if (hidden.Count > 0)
        {
            for (var i = 0; i < depth; i++)
            {
                text.Append(Indent);
            }

            var files = hidden.Sum(child => child.IsDirectory ? child.FileCount : 1);
            text.Append("... (").Append(hidden.Count).Append(hidden.Count == 1 ? " more entry, " : " more entries, ")
                .Append(Files(files)).Append(")\n");
        }
    }

    private static string Files(int count) => count == 1 ? "1 file" : FormattableString.Invariant($"{count} files");

    private sealed class Node
    {
        public SortedDictionary<string, Node> Children { get; } = new(StringComparer.Ordinal);

        /// <summary>Files anywhere below this folder; 0 for a file.</summary>
        public int FileCount { get; set; }

        public bool IsDirectory => Children.Count > 0;
    }
}
