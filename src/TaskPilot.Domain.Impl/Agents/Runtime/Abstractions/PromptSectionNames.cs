namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>Well-known section names of R3, in prompt order. 3.7 fills <see cref="Memory"/>; 3.6 leaves it empty.</summary>
public static class PromptSectionNames
{
    public const string Task = "task";
    public const string Conversation = "conversation";
    public const string PreviousRounds = "previous-rounds";
    public const string RepositoryContext = "repository-context";

    /// <summary>Reserved for task memory (checkpoints and summaries, task 3.7); rendered empty when no section supplies it.</summary>
    public const string Memory = "memory";
}
