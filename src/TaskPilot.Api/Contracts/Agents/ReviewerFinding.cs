using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>Reviewer output of one cycle.</summary>
public sealed record ReviewerFinding(
    [property: Range(1, int.MaxValue)] int Cycle,
    StageOutcome Outcome,
    IReadOnlyList<ReviewFindingKind> Kinds,
    string Rationale);
