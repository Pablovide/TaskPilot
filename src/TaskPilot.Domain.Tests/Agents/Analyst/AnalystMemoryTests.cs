using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using static TaskPilot.Domain.Tests.Agents.Analyst.AnalystHarness;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

/// <summary>
/// C17 (ADR 0128): the analyst prompt carries the task memory section when the task has history, and is exactly the 3.6 prompt
/// (no memory section, golden unchanged) when it has none.
/// </summary>
public sealed class AnalystMemoryTests
{
    [Fact]
    public async Task AnalystPromptIncludesMemoryWhenTaskHasHistory()
    {
        var h = new AnalystHarness();
        var grace = Actor.Human(h.Reporter);
        Ok(h.Task.Assign(grace, grace, Created));
        Ok(h.Task.Reassign(Actor.Agent(), grace, "Back from the design review", "Add the CSV export button.", TaskPilot.Domain.Tests.Tasks.TaskItems.TaskTestData.Branch("tp-7-csv"), Created.AddMinutes(5)));
        Ok(h.Task.AddSummary(grace, "Agreed with finance: columns date, number, total.", SummaryOutcome.Completed, Created.AddMinutes(10)));
        h.Calls.Outputs.Add(Ready());

        Assert.True((await h.RunAsync()).IsSuccess);

        var memory = Assert.Single(h.Plan.Sections, s => s.Name == PromptSectionNames.Memory);
        Assert.True(memory.IsUntrusted);
        Assert.Equal(TaskPilot.Domain.Agents.Memory.TaskMemoryProvider.MemoryShrinkOrder, memory.ShrinkOrder);
        Assert.True(memory.TokenBudget > 0);
        Assert.Contains("Instruction: Add the CSV export button.", memory.Content, StringComparison.Ordinal);
        Assert.Contains("Context note: Back from the design review", memory.Content, StringComparison.Ordinal);
        Assert.Contains("Agreed with finance: columns date, number, total.", memory.Content, StringComparison.Ordinal);
        Assert.Equal(PromptSectionNames.Memory, h.Plan.Sections[^1].Name);
    }

    [Fact]
    public async Task AnalystNoMemoryPromptUnchanged()
    {
        var h = new AnalystHarness();
        h.Calls.Outputs.Add(Ready());

        Assert.True((await h.RunAsync()).IsSuccess);

        // No reassignment and no summary: no memory section, so the 3.6 prompt and its golden (AnalystPromptTests) are unchanged.
        Assert.DoesNotContain(h.Plan.Sections, s => s.Name == PromptSectionNames.Memory);
        Assert.Equal(0, h.Task.Reassignments.Count + h.Task.Summaries.Count);
    }
}
