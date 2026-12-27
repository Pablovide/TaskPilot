using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Pipeline.Edits;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The domain half of a delivery (C14): the stored edits applied again to the base files with the rules of the pipeline. What a
/// person reviewed is the stored patch, so a result that renders anything else is not delivered.
/// </summary>
public sealed class DeliveryChangeBuilder(IRepositoryFileReader files, PipelineOptions options) : IDeliveryChangeBuilder
{
    public async Task<Result<IReadOnlyList<DeliveryChange>>> BuildAsync(
        AgentRun run, ProjectId projectId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Proposal is not { } proposal || ReadEdits(proposal.EditsJson) is not { } edits)
        {
            return Fail(AgentDeliveryFailure.PatchMismatch);
        }

        // Also when the run started with agent push off: the switch may have been turned on since (G6).
        if (edits.Any(edit => CiPaths.IsCiFile(edit.Path)))
        {
            return Fail(AgentDeliveryFailure.CiFileRefused);
        }

        var paths = edits.Select(edit => edit.Path).Distinct(StringComparer.Ordinal).ToList();
        var read = await files.ReadAsync(projectId, proposal.BaseCommit, paths, options.MaxFileBytes, cancellationToken);
        if (read.IsFailure)
        {
            return Fail(AgentDeliveryFailure.BaseNotAvailable);
        }

        var applied = EditSet.Apply(edits, read.Value, options.MaxEditBytes, options.WholeFileMaxBytes);
        return applied.IsValid && string.Equals(UnifiedDiffRenderer.Render(applied.Changes), proposal.Patch, StringComparison.Ordinal)
            ? Result.Success<IReadOnlyList<DeliveryChange>>(
                [.. applied.Changes.Select(change => new DeliveryChange(change.Path, change.Kind, change.OldContent, change.NewContent))])
            : Fail(AgentDeliveryFailure.PatchMismatch);
    }

    /// <summary>Null when the stored text is not a list of edits with a path each.</summary>
    private static List<ProposedEdit>? ReadEdits(string json)
    {
        try
        {
            var edits = JsonSerializer.Deserialize<List<ProposedEdit?>>(json, LlmJson.Options);
            return edits is { Count: > 0 } && edits.All(edit => edit?.Path is not null) ? edits.ConvertAll(edit => edit!) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Result<IReadOnlyList<DeliveryChange>> Fail(AgentDeliveryFailure failure) =>
        Result.Failure<IReadOnlyList<DeliveryChange>>(AgentDeliveryFailures.ToError(failure));
}
