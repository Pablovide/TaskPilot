using System.Buffers;
using System.Net;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// What one fetch gives the https transport and what the transport reports back. libgit2 creates the transport itself, so the
/// session of the running fetch is found through a thread-static slot: libgit2 calls its transport on the thread that called
/// it, and every fetch runs on a thread of its own.
/// </summary>
internal sealed class GitFetchSession(HttpMessageInvoker http, long maxBytes, CancellationToken cancellationToken)
{
    [ThreadStatic]
    private static GitFetchSession? current;

    private readonly ArrayBufferWriter<byte> advertisement = new();
    private long received;

    public static GitFetchSession? Current
    {
        get => current;
        set => current = value;
    }

    public HttpMessageInvoker Http { get; } = http;

    public CancellationToken CancellationToken { get; } = cancellationToken;

    /// <summary>The first business reason the fetch failed for, or null. It wins over whatever libgit2 then throws.</summary>
    public RepositorySyncFailure? Failure { get; private set; }

    /// <summary>The start of the remote's advertisement, for <see cref="GitAdvertisement.DefaultBranch"/>.</summary>
    public ReadOnlySpan<byte> Advertisement => advertisement.WrittenSpan;

    /// <summary>Forgets the answer of an earlier request for the advertisement.</summary>
    public void StartAdvertisement() => advertisement.ResetWrittenCount();

    /// <summary>Keeps the first <see cref="GitAdvertisement.HeadLength"/> bytes of the advertisement.</summary>
    public void KeepAdvertisement(ReadOnlySpan<byte> bytes) =>
        advertisement.Write(bytes[..Math.Min(bytes.Length, GitAdvertisement.HeadLength - advertisement.WrittenCount)]);

    public void Fail(RepositorySyncFailure failure) => Failure ??= failure;

    /// <summary>False once more has arrived than a repository may take on disk.</summary>
    // DECISION (WS2): besides the measurement after the fetch (G5), the download is cut off when the bytes received alone pass
    // the limit, so an oversized repository cannot fill the disk first.
    public bool Accept(long bytes)
    {
        received += bytes;
        return CheckSize(received);
    }

    public bool CheckSize(long bytes)
    {
        if (bytes <= maxBytes)
        {
            return true;
        }

        Fail(RepositorySyncFailure.RepositoryTooLarge);
        return false;
    }

    /// <summary>The reason an HTTP status stands for (3.5b G4).</summary>
    public static RepositorySyncFailure FailureFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => RepositorySyncFailure.AuthenticationFailed,
        HttpStatusCode.NotFound or HttpStatusCode.Gone => RepositorySyncFailure.RepositoryNotFound,
        _ => RepositorySyncFailure.NetworkError,
    };
}
