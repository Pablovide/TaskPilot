using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// The reviewable result of a pipeline run (ADR 0124): plan, unified diff and the structured edits it was rendered from,
/// against <see cref="BaseCommit"/>. A person applies the patch, or a delivery pushes the same change (ADR 0164).
/// </summary>
public sealed class ChangeProposal : Entity<ChangeProposalId>
{
    /// <summary>The <see cref="TestSummary"/> of a Minimal pipeline proposal (P7): tests are not executed yet (M13).</summary>
    public const string TestsNotExecuted = "Tests not executed (container test execution is a later feature)";

    /// <summary>
    /// The first line of the <see cref="TestSummary"/> of a Full pipeline proposal (ADR 0162): the tester agent only reads the change.
    /// It stands before the tester's text wherever the product shows or stores that text for people.
    /// </summary>
    public const string StaticValidationOnly = "Static validation by the tester agent. No test was executed.";

    private ChangeProposal()
    {
        Plan = string.Empty;
        DesignNotes = string.Empty;
        Patch = string.Empty;
        TestSummary = string.Empty;
        EditsJson = string.Empty;
        BaseCommit = string.Empty;
        Branch = null!;
    }

    private ChangeProposal(
        string plan,
        string designNotes,
        string patch,
        string testSummary,
        string editsJson,
        string baseCommit,
        BranchName branch,
        DateTimeOffset createdAt)
        : base(ChangeProposalId.New())
    {
        Plan = plan;
        DesignNotes = designNotes;
        Patch = patch;
        TestSummary = testSummary;
        EditsJson = editsJson;
        BaseCommit = baseCommit;
        Branch = branch;
        CreatedAt = createdAt;
    }

    public string Plan { get; private set; }

    public string DesignNotes { get; private set; }

    /// <summary>Unified diff text (<c>git apply</c> compatible); the body of the patch download, byte for byte.</summary>
    public string Patch { get; private set; }

    public string TestSummary { get; private set; }

    /// <summary>The validated implementer edits the patch was rendered from, as camelCase JSON of <c>ProposedEdit[]</c> (C10).</summary>
    public string EditsJson { get; private set; }

    /// <summary>The commit the edits were validated against (40 lowercase hex, C10).</summary>
    public string BaseCommit { get; private set; }

    /// <summary>The task's working branch: where a person applies the patch, or where a delivery pushes the commit.</summary>
    public BranchName Branch { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    // DECISION: Plan, Patch, EditsJson, BaseCommit and Branch are mandatory (C10: every proposal is a pipeline proposal);
    // DesignNotes (empty in the Minimal profile) and TestSummary may be empty.
    public static Result<ChangeProposal> Create(
        string? plan,
        string? designNotes,
        string? patch,
        string? testSummary,
        string? editsJson,
        string? baseCommit,
        BranchName? branch,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(plan) || string.IsNullOrWhiteSpace(patch) || string.IsNullOrWhiteSpace(editsJson)
            || branch is null || !IsCommit(baseCommit))
        {
            return Result.Failure<ChangeProposal>(AgentErrors.ProposalInvalid);
        }

        return Result.Success(new ChangeProposal(
            plan, designNotes ?? string.Empty, patch, testSummary ?? string.Empty, editsJson, baseCommit!.Trim().ToLowerInvariant(), branch, now));
    }

    private static bool IsCommit(string? value) =>
        value?.Trim() is { Length: AgentRun.BaseCommitLength } trimmed && trimmed.All(char.IsAsciiHexDigit);
}
