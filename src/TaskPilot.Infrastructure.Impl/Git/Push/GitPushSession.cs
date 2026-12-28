using System.Net;

namespace TaskPilot.Infrastructure.Git.Push;

/// <summary>Why a push did not reach a decision of the server about the branch.</summary>
internal enum GitPushFailure
{
    AuthenticationFailed,
    PermissionDenied,
    RepositoryNotFound,
    HostNotAllowed,
    NetworkError,
    TimedOut,
    TooLarge,

    /// <summary>The caller asked for something that the session does not allow; nothing was sent.</summary>
    NotAllowed,

    /// <summary>libgit2 failed on this machine (a file, the object database), not in the exchange with the remote.</summary>
    Local,
}

/// <summary>The one update a push may ask for: <paramref name="Reference"/> from missing or the base commit to the new commit.</summary>
internal sealed record GitPushTarget(Uri Remote, string Reference, string BaseCommit, string NewCommit)
{
    /// <summary>The id git uses for "no commit". As <see cref="NewCommit"/> it makes a session that can send no command at all.</summary>
    public const string MissingId = "0000000000000000000000000000000000000000";
}

/// <summary>
/// What one push gives its transport and what the transport reports back (ADR 0165). It is another type than
/// <see cref="GitFetchSession"/> on purpose: a fetch has no way to reach the push transport. Like there, libgit2 creates the
/// transport itself, so the session is found through a thread-static slot and every push runs on a thread of its own.
/// </summary>
internal sealed class GitPushSession(HttpMessageInvoker http, GitPushTarget target, long maxRequestBytes, CancellationToken cancellationToken)
{
    /// <summary>
    /// Limit of each answer (C16). Answers are buffered in memory and hold ids and ref names, never content, so they do not get
    /// the limit of a repository.
    /// </summary>
    public const long MaxAnswerBytes = 16 * 1024 * 1024;

    [ThreadStatic]
    private static GitPushSession? current;

    public static GitPushSession? Current
    {
        get => current;
        set => current = value;
    }

    public HttpMessageInvoker Http { get; } = http;

    public GitPushTarget Target { get; } = target;

    /// <summary>Limit of the request, which is buffered in memory.</summary>
    public long MaxRequestBytes { get; } = maxRequestBytes;

    public CancellationToken CancellationToken { get; } = cancellationToken;

    /// <summary>The first reason the push failed for, or null. It wins over whatever libgit2 then throws.</summary>
    public GitPushFailure? Failure { get; private set; }

    /// <summary>The remote took the pack and answered: what fails after that is about its answer, not about this machine.</summary>
    public bool Answered { get; set; }

    public void Fail(GitPushFailure failure) => Failure ??= failure;

    public static GitPushFailure FailureFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => GitPushFailure.AuthenticationFailed,
        HttpStatusCode.Forbidden => GitPushFailure.PermissionDenied,
        HttpStatusCode.NotFound or HttpStatusCode.Gone => GitPushFailure.RepositoryNotFound,
        HttpStatusCode.RequestEntityTooLarge => GitPushFailure.TooLarge,
        _ => GitPushFailure.NetworkError,
    };
}
