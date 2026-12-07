using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Refinement;

/// <summary>
/// The two round limits of ADR 0138/0139. The automatic chain is the rounds since, and including, the latest round opened by a
/// manual retry (all of them without one) and is limited by <c>MaxRounds</c>; all rounds of a task by <c>MaxManualRounds</c>.
/// </summary>
internal static class RefinementChain
{
    /// <summary>The rounds of the current chain; a <see cref="AgentRunTrigger.Retry"/> starts a new one, so it counts none.</summary>
    public static int Count(IReadOnlyList<RefinementRound> rounds, AgentRunTrigger trigger)
    {
        if (trigger == AgentRunTrigger.Retry)
        {
            return 0;
        }

        var from = rounds.Where(r => r.StartedByRetry).Select(r => r.RoundNumber).DefaultIfEmpty(0).Max();
        return rounds.Count(r => r.RoundNumber >= from);
    }

    public static bool CanOpenRound(int chainRounds, int totalRounds, AgentRunTrigger trigger, AnalystOptions options) =>
        totalRounds < options.MaxManualRounds && (trigger == AgentRunTrigger.Retry || chainRounds < options.MaxRounds);
}
