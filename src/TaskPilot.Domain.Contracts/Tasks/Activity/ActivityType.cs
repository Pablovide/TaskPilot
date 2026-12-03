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
}
