using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// What a pull request of a delivery is made from (G5). The texts are raw data of users and of the model: the client builds the body
/// from its fixed template and makes them harmless. The credential stays encrypted until the request is sent.
/// </summary>
/// <param name="Repository">The address of the link; its host chooses the adapter.</param>
/// <param name="Credential">The stored token of the link.</param>
/// <param name="SourceBranch">The working branch.</param>
/// <param name="TargetBranch">The target branch of the delivery.</param>
/// <param name="Title">The commit subject.</param>
/// <param name="ProjectId">For the link to the task.</param>
/// <param name="TaskItemId">For the link to the task.</param>
/// <param name="TaskKey">For the text of that link, like <c>TP-42</c>.</param>
/// <param name="AgentRunId">Named in the body and in the comment, so a repeated attempt finds its own (C10).</param>
/// <param name="Plan">The plan of the proposal.</param>
/// <param name="DesignNotes">The design notes of the proposal; empty in a Minimal run.</param>
/// <param name="TestSummary">The validation line(s), exactly as the proposal has them.</param>
/// <param name="Model">The model of the run, when known.</param>
/// <param name="Usage">The tokens of the run.</param>
/// <param name="ReportedCostUsd">The cost the provider reported, when it did.</param>
public sealed record PullRequestRequest(
    RepositoryUrl Repository,
    EncryptedSecret Credential,
    BranchName SourceBranch,
    BranchName TargetBranch,
    CommitSubject Title,
    ProjectId ProjectId,
    TaskItemId TaskItemId,
    string TaskKey,
    AgentRunId AgentRunId,
    string Plan,
    string DesignNotes,
    string TestSummary,
    string? Model,
    TokenUsage Usage,
    decimal? ReportedCostUsd);
