namespace TaskPilot.Domain.Tests.Agents.Llm;

internal static class RepoPaths
{
    /// <summary>The repository root (the folder with <c>docs</c> and <c>src</c>), found above the test output.</summary>
    public static string Root { get; } = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "docs", "architecture")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("The repository root was not found above the test output.");
    }
}
