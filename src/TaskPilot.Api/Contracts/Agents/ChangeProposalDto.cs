namespace TaskPilot.Api.Contracts.Agents;

/// <summary>Read-only pipeline proposal, from the change proposal plus the Reviewer stage executions.</summary>
public sealed record ChangeProposalDto(
    Guid RunId,
    string Plan,
    string DesignNotes,
    string Patch,
    string TestSummary,
    IReadOnlyList<ReviewerFinding> ReviewerFindings,
    DateTimeOffset CreatedAt,
    ProposalApproval? Approval);
