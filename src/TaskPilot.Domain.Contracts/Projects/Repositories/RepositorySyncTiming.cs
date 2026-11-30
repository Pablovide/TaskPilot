namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>The time limits of the repository sync flow (3.5b review 1 R1-02).</summary>
/// <param name="StaleAfter">
/// How long a link may stay <c>Queued</c> or <c>Syncing</c> before a new sync may be requested: the sync timeout plus
/// <see cref="StaleMargin"/>. Every sync attempt restarts the state, so it has to cover one attempt.
/// </param>
/// <param name="AfterRequestTimeout">
/// How long each step may take that must not end when the client disconnects: a commit that a message follows, the publish,
/// and the save that records a failed publish.
/// </param>
public sealed record RepositorySyncTiming(TimeSpan StaleAfter, TimeSpan AfterRequestTimeout)
{
    public static readonly TimeSpan StaleMargin = TimeSpan.FromSeconds(120);

    public static readonly TimeSpan DefaultAfterRequestTimeout = TimeSpan.FromSeconds(10);
}
