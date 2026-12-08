namespace TaskPilot.Domain.Agents.Llm;

/// <summary>What a <see cref="ProposedEdit"/> does to its path (P6, C9).</summary>
public enum EditKind
{
    /// <summary>Replace the single occurrence of <see cref="ProposedEdit.Search"/> in an existing file with <see cref="ProposedEdit.Replace"/>.</summary>
    Modify = 0,

    /// <summary>Create a file that does not exist with <see cref="ProposedEdit.Content"/>.</summary>
    Create = 1,

    /// <summary>Delete an existing file.</summary>
    Delete = 2,

    /// <summary>Replace the whole content of a small existing file with <see cref="ProposedEdit.Content"/> (C12).</summary>
    ReplaceFile = 3,
}
