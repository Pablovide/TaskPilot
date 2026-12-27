using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>The reviewable result of a Succeeded pipeline run (C20). Read-only; with agent push enabled the same change is delivered as a commit (ADR 0164).</summary>
public sealed record ChangeProposalDto(
    Guid RunId,
    string Plan,
    string DesignNotes,
    IReadOnlyList<string> Steps,
    IReadOnlyList<ProposalFileDto> Files,
    string Diff,
    [property: StringLength(40, MinimumLength = 40)] string BaseCommit,
    [property: StringLength(255)] string Branch,
    string TestSummary,
    DateTimeOffset CreatedAt);
