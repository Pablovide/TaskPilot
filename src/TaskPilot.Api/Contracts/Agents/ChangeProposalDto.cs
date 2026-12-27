using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>The reviewable result of a Succeeded pipeline run (C20). Read-only; never applied by TaskPilot (ADR 0009).</summary>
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
