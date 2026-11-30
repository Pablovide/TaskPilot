namespace TaskPilot.Domain.Common.Messaging;

/// <summary>
/// Names of the repository queue (3.5b G4, ADR 0104). It hangs from the same direct exchange and dead-letter exchange as the
/// agent runs. Both message kinds travel through it; the AMQP <c>type</c> property says which one a body is.
/// </summary>
public static class RepositoryMessaging
{
    public const string Exchange = AgentMessaging.Exchange;
    public const string Queue = "repository-sync";
    public const string DeadLetterQueue = "repository-sync.dlq";
    public const string RoutingKey = "repository-sync";

    public const string SyncRepositoryType = nameof(SyncRepository);
    public const string DeleteRepositoryCloneType = nameof(DeleteRepositoryClone);
}
