namespace TaskPilot.Domain.Common.Messaging;

/// <summary>
/// Collects the integration messages an in-process handler wants to send (ADR 0159). A handler runs inside the unit of work, so it
/// must not publish; it adds the message here and the unit of work publishes it once the save has committed. The messages are
/// dropped when the save fails or throws, or the changes are discarded. A failed publish never reaches the caller: whoever adds a
/// message needs a way to recover a lost one (the stale rule of a repository sync, the sweeps of the agent runs and of the deliveries).
/// </summary>
public interface IPostCommitMessages
{
    void Add(SyncRepository message);

    void Add(DeleteRepositoryClone message);

    void Add(RunAgentRun message);

    void Add(DeliverAgentRun message);
}
