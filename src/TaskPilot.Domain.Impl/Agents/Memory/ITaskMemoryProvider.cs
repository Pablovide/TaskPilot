using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>
/// Builds the reserved <c>memory</c> prompt section of a task (P4, C17): the latest hand-over to the agent, the newest run summaries
/// and earlier reassignment notes, newest first, within <c>tokenBudget</c>. Pure; null when the task has no memory yet. The section
/// is untrusted data (escaped and delimited by the prompt builder).
/// </summary>
// DECISION (3.8 WS2): WS1 owns this folder and implements the provider; this port is declared here with C17's exact signature only
// so the pipeline handler compiles against the interface before WS1 is merged. On integration WS1's file of the same path wins.
public interface ITaskMemoryProvider
{
    PromptSection? Build(TaskItem task, int tokenBudget);
}
