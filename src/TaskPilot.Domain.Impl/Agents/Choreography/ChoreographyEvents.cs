namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>The fixed <c>IAgentRunLog.Warning</c> event names of the choreography handlers (C16); the detail is the error code only.</summary>
public static class ChoreographyEvents
{
    public const string ReturnToDoingNotApplied = "Choreography.ReturnToDoingNotApplied";

    public const string StartTaskNotApplied = "Choreography.StartTaskNotApplied";

    public const string SendToReviewNotApplied = "Choreography.SendToReviewNotApplied";

    public const string HandBackNotApplied = "Choreography.HandBackNotApplied";

    public const string FlagBlockedNotApplied = "Choreography.FlagBlockedNotApplied";

    public const string CancelRunNotApplied = "Choreography.CancelRunNotApplied";

    public const string SummaryNotAdded = "Choreography.SummaryNotAdded";
}
