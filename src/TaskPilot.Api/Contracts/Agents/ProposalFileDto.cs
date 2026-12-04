using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>One edited path of a proposal with its kind and the diff's added / removed line counts (C20).</summary>
public sealed record ProposalFileDto(
    string Path,
    EditKind Kind,
    [property: Range(0, int.MaxValue)] int Added,
    [property: Range(0, int.MaxValue)] int Removed);
