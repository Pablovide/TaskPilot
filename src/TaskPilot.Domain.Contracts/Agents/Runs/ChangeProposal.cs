using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class ChangeProposal : Entity<ChangeProposalId>
{
    private ChangeProposal()
    {
        Plan = string.Empty;
        DesignNotes = string.Empty;
        Patch = string.Empty;
        TestSummary = string.Empty;
    }

    private ChangeProposal(string plan, string designNotes, string patch, string testSummary, DateTimeOffset createdAt)
        : base(ChangeProposalId.New())
    {
        Plan = plan;
        DesignNotes = designNotes;
        Patch = patch;
        TestSummary = testSummary;
        CreatedAt = createdAt;
    }

    public string Plan { get; private set; }

    public string DesignNotes { get; private set; }

    /// <summary>Unified diff text.</summary>
    public string Patch { get; private set; }

    public string TestSummary { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    // DECISION: only Plan and Patch are mandatory; DesignNotes and TestSummary may be empty (spec silent).
    public static Result<ChangeProposal> Create(
        string? plan,
        string? designNotes,
        string? patch,
        string? testSummary,
        DateTimeOffset now) =>
        string.IsNullOrWhiteSpace(plan) || string.IsNullOrWhiteSpace(patch)
            ? Result.Failure<ChangeProposal>(AgentErrors.ProposalInvalid)
            : Result.Success(new ChangeProposal(plan, designNotes ?? string.Empty, patch, testSummary ?? string.Empty, now));
}
