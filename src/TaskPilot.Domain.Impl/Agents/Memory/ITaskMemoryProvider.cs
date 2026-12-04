using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>
/// Builds the reserved <c>memory</c> prompt section of a task (P4, C17, ADR 0128): provider neutral, pure, shared by the analyst
/// and the pipeline handlers. The section is untrusted (the builder escapes and delimits it) and shrinks after the repository
/// context and the conversation.
/// </summary>
public interface ITaskMemoryProvider
{
    /// <summary>
    /// The memory section of <paramref name="task"/> within <paramref name="tokenBudget"/> tokens, or null when the task has no
    /// reassignment and no summary (the prompt then stays exactly as without memory).
    /// </summary>
    PromptSection? Build(TaskItem task, int tokenBudget);

    /// <summary>The memory share (<c>Agents__Memory__Share</c>, default 15%) of a call budget, in tokens.</summary>
    int BudgetFor(int callBudget);
}
