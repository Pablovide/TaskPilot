namespace TaskPilot.Domain.Tasks.TaskItems;

// DECISION: the spec names an "Outcome" for a task summary without values; Completed/Partial/Failed proposed.
public enum SummaryOutcome
{
    Completed = 0,
    Partial = 1,
    Failed = 2,
}
