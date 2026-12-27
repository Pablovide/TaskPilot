namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Settings of the pipeline run (C18), bound from <c>Agents__Pipeline__*</c> by the Api (the profile copied into a run at queue
/// time) and the Worker (handler). <see cref="Validate"/> runs at startup of both hosts.
/// </summary>
public sealed record PipelineOptions
{
    public const float DefaultTemperature = 0.2f;
    public const int DefaultPlannerMaxOutputTokens = 1500;
    public const int DefaultImplementerMaxOutputTokens = 4096;
    public const int DefaultReviewerMaxOutputTokens = 1024;

    /// <summary>Output cap of the architect call, used by the Full profile only (ADR 0162).</summary>
    public const int DefaultArchitectMaxOutputTokens = 1500;

    /// <summary>Output cap of the tester call, used by the Full profile only (ADR 0162).</summary>
    public const int DefaultTesterMaxOutputTokens = 1024;

    /// <summary>Cap of one file read through <c>IRepositoryFileReader</c> (C11): 64 KiB.</summary>
    public const int DefaultMaxFileBytes = 65_536;

    /// <summary>Cap of the total content one implementer attempt may edit (P6): 200 KiB.</summary>
    public const int DefaultMaxEditBytes = 204_800;

    public const double DefaultRepositoryContextShare = 0.4;

    /// <summary>Largest existing file a whole-file edit may replace (C12): 8 KiB.</summary>
    public const int DefaultWholeFileMaxBytes = 8192;

    public const int DefaultImplementerTimeoutSeconds = 600;

    /// <summary>Upper bound of <see cref="Temperature"/>, the usual provider range (as <see cref="AnalystOptions"/>).</summary>
    public const float MaxTemperature = 2f;

    public static PipelineOptions Default { get; } = new();

    /// <summary>The profile of newly queued runs only; a queued run keeps its own <see cref="RunLimits.Profile"/> (ADR 0162).</summary>
    public PipelineProfile Profile { get; init; } = PipelineProfile.Minimal;

    public float Temperature { get; init; } = DefaultTemperature;

    public int PlannerMaxOutputTokens { get; init; } = DefaultPlannerMaxOutputTokens;

    public int ImplementerMaxOutputTokens { get; init; } = DefaultImplementerMaxOutputTokens;

    public int ReviewerMaxOutputTokens { get; init; } = DefaultReviewerMaxOutputTokens;

    public int ArchitectMaxOutputTokens { get; init; } = DefaultArchitectMaxOutputTokens;

    public int TesterMaxOutputTokens { get; init; } = DefaultTesterMaxOutputTokens;

    public int MaxFileBytes { get; init; } = DefaultMaxFileBytes;

    public int MaxEditBytes { get; init; } = DefaultMaxEditBytes;

    public int WholeFileMaxBytes { get; init; } = DefaultWholeFileMaxBytes;

    /// <summary>Timeout of the implementer call (C16); other calls keep the provider's request timeout.</summary>
    public int ImplementerTimeoutSeconds { get; init; } = DefaultImplementerTimeoutSeconds;

    /// <summary>Share of each call budget given to the repository-context section, strictly between 0 and 1.</summary>
    public double RepositoryContextShare { get; init; } = DefaultRepositoryContextShare;

    /// <summary>Every problem of the configuration (empty when valid).</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enum.IsDefined(Profile))
        {
            problems.Add($"{nameof(Profile)} must be {nameof(PipelineProfile.Minimal)} or {nameof(PipelineProfile.Full)}.");
        }

        if (float.IsNaN(Temperature) || Temperature < 0 || Temperature > MaxTemperature)
        {
            problems.Add($"{nameof(Temperature)} must be between 0 and {MaxTemperature}.");
        }

        RequirePositive(problems, PlannerMaxOutputTokens, nameof(PlannerMaxOutputTokens));
        RequirePositive(problems, ImplementerMaxOutputTokens, nameof(ImplementerMaxOutputTokens));
        RequirePositive(problems, ReviewerMaxOutputTokens, nameof(ReviewerMaxOutputTokens));
        RequirePositive(problems, ArchitectMaxOutputTokens, nameof(ArchitectMaxOutputTokens));
        RequirePositive(problems, TesterMaxOutputTokens, nameof(TesterMaxOutputTokens));
        RequirePositive(problems, MaxFileBytes, nameof(MaxFileBytes));
        RequirePositive(problems, MaxEditBytes, nameof(MaxEditBytes));
        RequirePositive(problems, WholeFileMaxBytes, nameof(WholeFileMaxBytes));
        RequirePositive(problems, ImplementerTimeoutSeconds, nameof(ImplementerTimeoutSeconds));

        if (double.IsNaN(RepositoryContextShare) || RepositoryContextShare <= 0 || RepositoryContextShare >= 1)
        {
            problems.Add($"{nameof(RepositoryContextShare)} must be greater than 0 and less than 1.");
        }

        return problems;
    }

    private static void RequirePositive(List<string> problems, int value, string name)
    {
        if (value <= 0)
        {
            problems.Add($"{name} must be greater than zero.");
        }
    }
}
