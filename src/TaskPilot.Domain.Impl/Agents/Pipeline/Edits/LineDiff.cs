namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>One step of a line edit script; <see cref="OldIndex"/> / <see cref="NewIndex"/> are the 0-based positions before the step.</summary>
internal readonly record struct DiffOp(DiffOpKind Kind, int OldIndex, int NewIndex);

internal enum DiffOpKind
{
    Equal,
    Delete,
    Insert,
}

/// <summary>
/// Line diff of two texts (Myers' O((N+M)D) algorithm after trimming the common prefix and suffix). A line keeps its terminator
/// (<c>\n</c> or <c>\r\n</c>), so a changed line end is a changed line and CRLF survives the round trip; the last line may have none.
/// </summary>
internal static class LineDiff
{
    /// <summary>Above this many differences the middle part is rendered as removed then added (still a valid diff, not minimal).</summary>
    public const int MaxDifferences = 2000;

    public static List<string> SplitLines(string? text)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text))
        {
            return lines;
        }

        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            lines.Add(text[start..]);
        }

        return lines;
    }

    public static List<DiffOp> Compute(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var prefix = 0;
        while (prefix < a.Count && prefix < b.Count && string.Equals(a[prefix], b[prefix], StringComparison.Ordinal))
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < a.Count - prefix && suffix < b.Count - prefix
            && string.Equals(a[a.Count - 1 - suffix], b[b.Count - 1 - suffix], StringComparison.Ordinal))
        {
            suffix++;
        }

        var ops = new List<DiffOp>(a.Count + b.Count);
        for (var i = 0; i < prefix; i++)
        {
            ops.Add(new DiffOp(DiffOpKind.Equal, i, i));
        }

        var n = a.Count - prefix - suffix;
        var m = b.Count - prefix - suffix;
        var middle = Myers(a, b, prefix, n, m) ?? ReplaceAll(n, m);
        foreach (var op in middle)
        {
            ops.Add(op with { OldIndex = op.OldIndex + prefix, NewIndex = op.NewIndex + prefix });
        }

        for (var i = 0; i < suffix; i++)
        {
            ops.Add(new DiffOp(DiffOpKind.Equal, a.Count - suffix + i, b.Count - suffix + i));
        }

        return ops;
    }

    private static List<DiffOp> ReplaceAll(int n, int m)
    {
        var ops = new List<DiffOp>(n + m);
        for (var i = 0; i < n; i++)
        {
            ops.Add(new DiffOp(DiffOpKind.Delete, i, 0));
        }

        for (var j = 0; j < m; j++)
        {
            ops.Add(new DiffOp(DiffOpKind.Insert, n, j));
        }

        return ops;
    }

    // Myers with a per-step snapshot of the V array (indices k = -d-1 .. d+1); null when D exceeds MaxDifferences.
    private static List<DiffOp>? Myers(IReadOnlyList<string> a, IReadOnlyList<string> b, int offset, int n, int m)
    {
        if (n == 0 || m == 0)
        {
            return ReplaceAll(n, m);
        }

        bool Same(int x, int y) => string.Equals(a[offset + x], b[offset + y], StringComparison.Ordinal);

        var max = n + m;
        var v = new int[(2 * max) + 3];
        var center = max + 1;
        var trace = new List<int[]>();
        for (var d = 0; d <= Math.Min(max, MaxDifferences); d++)
        {
            var snapshot = new int[(2 * d) + 3];
            Array.Copy(v, center - d - 1, snapshot, 0, snapshot.Length);
            trace.Add(snapshot);

            for (var k = -d; k <= d; k += 2)
            {
                var down = k == -d || (k != d && v[center + k - 1] < v[center + k + 1]);
                var x = down ? v[center + k + 1] : v[center + k - 1] + 1;
                var y = x - k;
                while (x < n && y < m && Same(x, y))
                {
                    x++;
                    y++;
                }

                v[center + k] = x;
                if (x >= n && y >= m)
                {
                    return Backtrack(trace, n, m);
                }
            }
        }

        return null;
    }

    private static List<DiffOp> Backtrack(List<int[]> trace, int n, int m)
    {
        var ops = new List<DiffOp>();
        var x = n;
        var y = m;
        for (var d = trace.Count - 1; d > 0; d--)
        {
            var v = trace[d];
            int At(int k) => v[k + d + 1];
            var k = x - y;
            var down = k == -d || (k != d && At(k - 1) < At(k + 1));
            var previousK = down ? k + 1 : k - 1;
            var previousX = At(previousK);
            var previousY = previousX - previousK;
            while (x > previousX && y > previousY)
            {
                x--;
                y--;
                ops.Add(new DiffOp(DiffOpKind.Equal, x, y));
            }

            if (down)
            {
                y--;
                ops.Add(new DiffOp(DiffOpKind.Insert, x, y));
            }
            else
            {
                x--;
                ops.Add(new DiffOp(DiffOpKind.Delete, x, y));
            }
        }

        while (x > 0 && y > 0)
        {
            x--;
            y--;
            ops.Add(new DiffOp(DiffOpKind.Equal, x, y));
        }

        ops.Reverse();
        return ops;
    }
}
