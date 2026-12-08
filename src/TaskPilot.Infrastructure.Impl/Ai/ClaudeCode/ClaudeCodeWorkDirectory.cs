namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>
/// The temporary directories of one CLI process, under the work root: HOME, CLAUDE_CONFIG_DIR and an empty working directory, so no
/// CLAUDE.md, settings, hooks or MCP file of a repository or user can load. Deleted on dispose.
/// </summary>
internal sealed class ClaudeCodeWorkDirectory : IDisposable
{
    private readonly string _path;

    private ClaudeCodeWorkDirectory(string path) => _path = path;

    public string Home => Path.Combine(_path, "home");

    public string Config => Path.Combine(_path, "config");

    public string Work => Path.Combine(_path, "work");

    /// <summary>Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when the work root cannot be used.</summary>
    public static ClaudeCodeWorkDirectory Create(string root)
    {
        var directory = new ClaudeCodeWorkDirectory(Path.Combine(root, Guid.NewGuid().ToString("N")));
        try
        {
            foreach (var path in (string[])[directory._path, directory.Home, directory.Config, directory.Work])
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(path);
                }
                else
                {
                    Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }
        }
        catch
        {
            directory.Dispose();
            throw;
        }

        return directory;
    }

    // DECISION: a directory that cannot be deleted does not turn a paid answer into a failure; it stays under the temporary root.
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_path))
            {
                Directory.Delete(_path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
