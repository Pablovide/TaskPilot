namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The files that configure a repository's CI (G6, C11). With agent push enabled the pipeline refuses to edit them and the change
/// builder and the writer check again. A superset of what the hosts read, on purpose: any depth, any case.
/// </summary>
public static class CiPaths
{
    private static readonly string[] Folders = [".github", ".gitlab", ".circleci", ".buildkite", ".woodpecker"];

    // The three hosts first, then the well-known files of other services that build on a push (SA-6).
    // DECISION: with the .yaml spelling where the service has one; without it the rule would be passed by renaming.
    private static readonly string[] Files =
    [
        ".gitlab-ci.yml", "bitbucket-pipelines.yml",
        ".travis.yml", "Jenkinsfile", "azure-pipelines.yml", "azure-pipelines.yaml", ".drone.yml", ".drone.yaml",
        ".woodpecker.yml", ".woodpecker.yaml", "appveyor.yml", ".appveyor.yml",
    ];

    /// <summary>True for a path with a segment that is a CI folder, or whose file name is a CI file.</summary>
    public static bool IsCiFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // '\' never passes the edit rules; it is a separator here so that the answer does not depend on who called first.
        var segments = path.Split('/', '\\');
        return segments.Any(segment => Folders.Contains(segment, StringComparer.OrdinalIgnoreCase))
            || Files.Contains(segments[^1], StringComparer.OrdinalIgnoreCase);
    }
}
