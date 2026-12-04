namespace TaskPilot.Domain.Agents.Llm;

/// <summary>What <see cref="IRepositoryFileReader.ReadAsync"/> found for one path (C11).</summary>
public enum FileStatus
{
    /// <summary>The blob exists at the commit and its UTF-8 text is in <see cref="RepositoryFileState.Content"/>.</summary>
    Present = 0,

    /// <summary>No blob at the path (a Create may target it).</summary>
    Missing = 1,

    /// <summary>The path matches the exclusion list (secrets, vendored, generated); never read.</summary>
    Excluded = 2,

    /// <summary>The blob exceeds the per-file byte cap.</summary>
    TooLarge = 3,

    /// <summary>The blob is not text.</summary>
    Binary = 4,

    /// <summary>The path is absolute, contains <c>..</c>, points into <c>.git/</c> or escapes the repository after normalising backslashes.</summary>
    Invalid = 5,
}
