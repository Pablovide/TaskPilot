using TaskPilot.Domain.Agents.Refinement;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Settings of the analyst run (C9, R7/R8), bound from <c>Agents__Analyst__*</c> by the Worker (handler) and the Api
/// (<see cref="MaxRounds"/> for the pre-checks and the availability of C14).
/// </summary>
public sealed record AnalystOptions
{
    public const float DefaultTemperature = 0.2f;
    public const int DefaultMaxOutputTokens = 1024;
    public const int DefaultMaxQuestionsPerRound = 5;
    public const int DefaultMaxRounds = RefinementRound.DefaultMaxRounds;
    public const double DefaultRepositoryContextShare = 0.4;

    public const int DefaultMaxManualRounds = 10;

    /// <summary>Upper bound of <see cref="MaxManualRounds"/>.</summary>
    public const int MaxManualRoundsLimit = 50;

    /// <summary>Upper bound of <see cref="MaxRounds"/>.</summary>
    public const int MaxRoundsLimit = 10;

    /// <summary>Upper bound of <see cref="Temperature"/>, the usual provider range.</summary>
    public const float MaxTemperature = 2f;

    public static AnalystOptions Default { get; } = new();

    public float Temperature { get; init; } = DefaultTemperature;

    public int MaxOutputTokens { get; init; } = DefaultMaxOutputTokens;

    public int MaxQuestionsPerRound { get; init; } = DefaultMaxQuestionsPerRound;

    public int MaxRounds { get; init; } = DefaultMaxRounds;

    /// <summary>Total rounds a task may have, manual retries included (ADR 0138); at least <see cref="MaxRounds"/>.</summary>
    public int MaxManualRounds { get; init; } = DefaultMaxManualRounds;

    /// <summary>Share of the call budget given to the repository-context section, strictly between 0 and 1.</summary>
    public double RepositoryContextShare { get; init; } = DefaultRepositoryContextShare;

    /// <summary>Every problem of the configuration (empty when valid).</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        // DECISION: 0 is a valid temperature (deterministic sampling); the range is 0..2 inclusive.
        if (float.IsNaN(Temperature) || Temperature < 0 || Temperature > MaxTemperature)
        {
            problems.Add($"{nameof(Temperature)} must be between 0 and {MaxTemperature}.");
        }

        if (MaxOutputTokens <= 0)
        {
            problems.Add($"{nameof(MaxOutputTokens)} must be greater than zero.");
        }

        if (MaxQuestionsPerRound <= 0)
        {
            problems.Add($"{nameof(MaxQuestionsPerRound)} must be greater than zero.");
        }

        if (MaxRounds is < 1 or > MaxRoundsLimit)
        {
            problems.Add($"{nameof(MaxRounds)} must be between 1 and {MaxRoundsLimit}.");
        }

        if (MaxManualRounds < MaxRounds || MaxManualRounds > MaxManualRoundsLimit)
        {
            problems.Add($"{nameof(MaxManualRounds)} must be between {nameof(MaxRounds)} and {MaxManualRoundsLimit}.");
        }

        if (double.IsNaN(RepositoryContextShare) || RepositoryContextShare <= 0 || RepositoryContextShare >= 1)
        {
            problems.Add($"{nameof(RepositoryContextShare)} must be greater than 0 and less than 1.");
        }

        return problems;
    }
}
