namespace TaskPilot.Infrastructure.Ai.ClaudeCode;

/// <summary>Settings of the Claude Code CLI provider (<c>Ai__ClaudeCode__*</c>, ADR 0148). A value that is not usable falls back to its default.</summary>
public sealed class ClaudeCodeOptions
{
    public const string SectionName = "Ai:ClaudeCode";

    public const string DefaultExecutablePath = "claude";

    public const string DefaultWorkRoot = "/tmp/taskpilot-claude";

    public const int DefaultMaxTurns = 3;

    public const int DefaultRequestTimeoutSeconds = 600;

    public const int DefaultMaxConcurrency = 2;

    public const int DefaultMaxOutputBytes = 4 * 1024 * 1024;

    public string ExecutablePath { get; set; } = DefaultExecutablePath;

    public string WorkRoot { get; set; } = DefaultWorkRoot;

    public int MaxTurns { get; set; } = DefaultMaxTurns;

    public int RequestTimeoutSeconds { get; set; } = DefaultRequestTimeoutSeconds;

    public int MaxConcurrency { get; set; } = DefaultMaxConcurrency;

    public int MaxOutputBytes { get; set; } = DefaultMaxOutputBytes;

    public string Executable => string.IsNullOrWhiteSpace(ExecutablePath) ? DefaultExecutablePath : ExecutablePath;

    public string Root => Path.GetFullPath(string.IsNullOrWhiteSpace(WorkRoot) ? DefaultWorkRoot : WorkRoot);

    public int Turns => MaxTurns > 0 ? MaxTurns : DefaultMaxTurns;

    public TimeSpan RequestTimeout => TimeSpan.FromSeconds(RequestTimeoutSeconds > 0 ? RequestTimeoutSeconds : DefaultRequestTimeoutSeconds);

    public int Concurrency => MaxConcurrency > 0 ? MaxConcurrency : DefaultMaxConcurrency;

    public int OutputBytes => MaxOutputBytes > 0 ? MaxOutputBytes : DefaultMaxOutputBytes;
}
