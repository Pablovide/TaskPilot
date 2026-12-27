using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// Turns the stored proposal of a run into the net changes of its commit (G4, C14): reads the base files, applies the stored edits
/// with the rules of the pipeline and checks that the rendered diff is the stored patch, so what was reviewed is what is delivered.
/// </summary>
public interface IDeliveryChangeBuilder
{
    /// <summary>
    /// The changes in the order of the patch, never empty. A business failure is a failed result made by
    /// <see cref="AgentDeliveryFailures.ToError"/>: <see cref="AgentDeliveryFailure.BaseNotAvailable"/> (the base commit is in no
    /// clone), <see cref="AgentDeliveryFailure.PatchMismatch"/> (the edits do not apply or render another patch, or the run has no
    /// proposal) or <see cref="AgentDeliveryFailure.CiFileRefused"/> (<see cref="CiPaths"/>).
    /// </summary>
    Task<Result<IReadOnlyList<DeliveryChange>>> BuildAsync(AgentRun run, ProjectId projectId, CancellationToken cancellationToken);
}
