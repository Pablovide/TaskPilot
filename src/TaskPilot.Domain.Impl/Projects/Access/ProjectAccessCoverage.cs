namespace TaskPilot.Domain.Projects.Access;

/// <summary>
/// The operations whose <c>x-authz: ProjectAccess</c> is really enforced (U3, B4), keyed by operationId. The Api authorization
/// parity test requires every ProjectAccess operation of the contract to be here or in its explicit "pending" list, so an
/// operation cannot be implemented without the guard unnoticed.
/// </summary>
/// <remarks>
/// To cover a newly implemented operation: add its operationId below with the way it is enforced, and remove it from the
/// pending list in <c>AuthorizationParityTests</c>. Only list an operation whose service goes through the guard.
/// </remarks>
public static class ProjectAccessCoverage
{
    public static IReadOnlyDictionary<string, AccessEnforcement> Operations { get; } = new Dictionary<string, AccessEnforcement>(StringComparer.Ordinal)
    {
        // 3.1 writes: TaskCommands / CommentCommands run through TaskWriteGuard, which uses ProjectAccessGuard.
        ["CreateTask"] = AccessEnforcement.Guard,
        ["UpdateTask"] = AccessEnforcement.Guard,
        ["MoveTask"] = AccessEnforcement.Guard,
        ["PromoteTask"] = AccessEnforcement.Guard,
        ["BlockTask"] = AccessEnforcement.Guard,
        ["UnblockTask"] = AccessEnforcement.Guard,
        ["AssignTask"] = AccessEnforcement.Guard,
        ["AddComment"] = AccessEnforcement.Guard,
        ["EditComment"] = AccessEnforcement.Guard,

        // 3.4: AttachmentCommands and LinkCommands run through TaskWriteGuard; the download opens the task through ProjectAccessGuard.
        ["UploadAttachment"] = AccessEnforcement.Guard,
        ["DownloadAttachment"] = AccessEnforcement.Guard,
        ["RemoveAttachment"] = AccessEnforcement.Guard,
        ["AddLink"] = AccessEnforcement.Guard,
        ["RemoveLink"] = AccessEnforcement.Guard,

        // 3.2 teams and projects: ProjectCommands / ProjectDetailQueries load the project through ProjectAccessGuard.
        ["GetProject"] = AccessEnforcement.Guard,
        ["ListProjectAccess"] = AccessEnforcement.Guard,
        ["ListProjectMembers"] = AccessEnforcement.Guard,
        ["GetProjectRepository"] = AccessEnforcement.Guard,
        ["LinkProjectRepository"] = AccessEnforcement.Guard,
        ["UpdateProjectRepository"] = AccessEnforcement.Guard,
        ["UnlinkProjectRepository"] = AccessEnforcement.Guard,
        ["SyncProjectRepository"] = AccessEnforcement.Guard,
        ["ListProjectRepositoryBranches"] = AccessEnforcement.Guard,

        // Reads: the stores apply ProjectVisibility in SQL; the truth table is pinned to the guard by a test (B4).
        ["GetBoard"] = AccessEnforcement.VisibilityFilter,
        ["GetTask"] = AccessEnforcement.VisibilityFilter,
        ["ListComments"] = AccessEnforcement.VisibilityFilter,
        ["ListTaskActivity"] = AccessEnforcement.VisibilityFilter,
        ["ListAttachments"] = AccessEnforcement.VisibilityFilter,

        // 3.6 WS3: all agent run and refinement application services resolve the task through ProjectAccessGuard.
        ["QueueAnalystRun"] = AccessEnforcement.Guard,
        ["ListTaskAgentRuns"] = AccessEnforcement.Guard,
        ["GetAgentRun"] = AccessEnforcement.Guard,
        ["CancelAgentRun"] = AccessEnforcement.Guard,
        ["RetryAgentRun"] = AccessEnforcement.Guard,
        ["RetryAgentRunDelivery"] = AccessEnforcement.Guard,
        ["GetAgentRunProposal"] = AccessEnforcement.Guard,
        ["DownloadAgentRunProposalPatch"] = AccessEnforcement.Guard,
        ["ListTaskSummaries"] = AccessEnforcement.Guard,
        ["AddTaskSummary"] = AccessEnforcement.Guard,
        ["ListRefinementRounds"] = AccessEnforcement.Guard,
        ["GetRefinementRound"] = AccessEnforcement.Guard,
        ["AnswerRefinementQuestion"] = AccessEnforcement.Guard,
        ["ConfirmRefinementScore"] = AccessEnforcement.Guard,
    };
}
