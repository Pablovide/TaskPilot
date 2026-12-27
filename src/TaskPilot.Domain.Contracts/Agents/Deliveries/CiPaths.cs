namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The files that configure a repository's CI (G6, C11). With agent push enabled the pipeline refuses to edit them and the change
/// builder and the writer check again. A superset of what the hosts read, on purpose: any depth, any case.
/// </summary>
public static class CiPaths
{
    private static readonly string[] Folders = [".github", ".gitlab"];

    private static readonly string[] Files = [".gitlab-ci.yml", "bitbucket-pipelines.yml"];

    /// <summary>True for a path with a segment <c>.github</c> or <c>.gitlab</c>, or whose file name is a CI file.</summary>
    public static bool IsCiFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // '\' never passes the edit rules; it is a separator here so that the answer does not depend on who called first.
        var segments = path.Split('/', '\\');
        return segments.Any(segment => Folders.Contains(segment, StringComparer.OrdinalIgnoreCase))
            || Files.Contains(segments[^1], StringComparer.OrdinalIgnoreCase);
    }
}
