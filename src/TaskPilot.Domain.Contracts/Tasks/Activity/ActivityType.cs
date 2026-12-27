namespace TaskPilot.Domain.Tasks.Activity;

// DECISION: the full value list is a proposal (A-10); the spec only lists examples.
public enum ActivityType
{
    TaskCreated = 0,
    StatusChanged = 1,
    Assigned = 2,
    Reassigned = 3,
    Blocked = 4,
    Unblocked = 5,
    CommentAdded = 6,
    RefinementEvaluated = 7,
    AgentRunStarted = 8,
    AgentRunFinished = 9,
    DetailsEdited = 10,
    CommentEdited = 11,
    AttachmentAdded = 12,
    LinkAdded = 13,
    LinkRemoved = 14,

    /// <summary>A run was queued (3.6, R2/C16); the actor is the human who asked for it.</summary>
    AgentRunQueued = 15,

    /// <summary>A pipeline stage was recorded (3.8, C14), from <c>AgentStageRecorded</c>; actor Agent, model and usage set.</summary>
    AgentStageCompleted = 16,

    /// <summary>A human handed the task over to the agent (3.7, C14); replaces <see cref="Reassigned"/> for that path.</summary>
    AgentHandover = 17,

    /// <summary>A summary was added to the task's memory (3.7, C14), from <c>TaskSummaryAdded</c>.</summary>
    SummaryAdded = 18,

    /// <summary>An attachment was removed (ADR 0136), from <c>AttachmentRemoved</c>.</summary>
    AttachmentRemoved = 19,

    /// <summary>A human retried an agent (ADR 0138): written instead of <see cref="AgentRunQueued"/> or <see cref="AgentHandover"/>.</summary>
    AgentRunRetried = 20,

    /// <summary>A move into Backlog or ToDo removed the assignee (ADR 0158), from <c>TaskUnassigned</c>.</summary>
    Unassigned = 21,

    /// <summary>A move to Done asked for a repository sync (ADR 0160); <c>coalesced</c> says that one was already pending.</summary>
    RepositorySyncRequested = 22,

    /// <summary>The agent's commit was delivered to the repository (ADR 0164), from <c>AgentDeliveryStatusChanged</c>.</summary>
    AgentChangesDelivered = 23,

    /// <summary>An attempt to deliver the agent's commit ended in a conflict or a failure (ADR 0164).</summary>
    AgentDeliveryFailed = 24,
}
