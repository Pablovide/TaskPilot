using System.Text;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace TaskPilot.Infrastructure.Git.Push;

/// <summary>
/// Puts one commit of an agent on one branch of the linked repository (G4, G6, ADR 0165, 0166). It checks again what the domain
/// checked, builds the commit in a <see cref="PushWorkspace"/> on top of the clone, and holds the link for as long as it does.
/// </summary>
internal sealed partial class RepositoryWriter(
    RepositoryCloneStore clones,
    IGitHostConnections connections,
    IRepositoryUrlPolicy urlPolicy,
    ISecretProtector secretProtector,
    IOptions<GitOptions> options,
    ILogger<RepositoryWriter> logger) : IRepositoryWriter
{
    public const string AuthorName = "TaskPilot Agent";

    private const int MaxModelLength = 200;
    private const int MaxLoggedLength = 500;

    private readonly ILogger<RepositoryWriter> logger = logger;
    private readonly GitOptions settings = options.Value;
    private readonly IGitHostConnections connections = connections;
    private readonly ISecretProtector secretProtector = secretProtector;

    /// <summary>The wait before each retry of a network error; tests shorten it.</summary>
    internal TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    public async Task<Result<RepositoryBranchHead>> ReadHeadAsync(RepositoryPushTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (urlPolicy.EnsureAllowed(target.Url).IsFailure)
        {
            return Fail<RepositoryBranchHead>(target, AgentDeliveryFailure.HostNotAllowed);
        }

        using var hold = await clones.HoldAsync(target.RepositoryLinkId, cancellationToken);
        using var workspace = PushWorkspace.Create(clones.PreparePushPath(target.ProjectId, target.RepositoryLinkId), clonePath: null);
        using var exchange = new Exchange(this, target, cancellationToken);
        var (head, failure) = await exchange.ReadHeadAsync(workspace);
        return failure is { } reason
            ? Fail<RepositoryBranchHead>(target, reason)
            : Result.Success(new RepositoryBranchHead(head is null ? null : CommitSha.Create(head).Value));
    }

    public async Task<Result<CommitSha>> PushAsync(
        RepositoryPushRequest request, Func<CommitSha, CancellationToken, Task> saveCommit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(saveCommit);

        var target = request.Target;
        if (Refusal(request) is { } refused)
        {
            return Fail<CommitSha>(target, refused);
        }

        using var hold = await clones.HoldAsync(target.RepositoryLinkId, cancellationToken);
        if (FindCloneWith(target, request.BaseCommit) is not { } clone)
        {
            return Fail<CommitSha>(target, AgentDeliveryFailure.BaseNotAvailable);
        }

        using var workspace = PushWorkspace.Create(clones.PreparePushPath(target.ProjectId, target.RepositoryLinkId), clone);
        if (CreateCommit(workspace.Repository, request) is not { } commit)
        {
            return Fail<CommitSha>(target, AgentDeliveryFailure.PatchMismatch);
        }

        // C4: known before anything is sent, so an attempt after a crash recognises its own commit. A failed save ends here.
        // SA-3: under the lock and with nothing slow after it, so the caller can check here that the push is still allowed.
        await saveCommit(commit, cancellationToken);

        using var exchange = new Exchange(this, target, cancellationToken);
        if (await exchange.PushAsync(workspace, request.BaseCommit, commit) is { } failure)
        {
            return Fail<CommitSha>(target, failure);
        }

        LogPushed(commit, target.ProjectId, target.RepositoryLinkId);
        return Result.Success(commit);
    }

    // The rules of the domain once more, on what really arrives here (G3, G6).
    private AgentDeliveryFailure? Refusal(RepositoryPushRequest request) =>
        request.Target.Branch == request.Target.DefaultBranch || request.Target.Branch == request.Target.RemoteDefaultBranch
            ? AgentDeliveryFailure.DefaultBranchRefused
        : request.Changes.Any(change => CiPaths.IsCiFile(change.Path)) ? AgentDeliveryFailure.CiFileRefused
        : urlPolicy.EnsureAllowed(request.Target.Url).IsFailure ? AgentDeliveryFailure.HostNotAllowed
        : null;

    private string? FindCloneWith(RepositoryPushTarget target, CommitSha commit)
    {
        return clones.TryGetClonePath(target.ProjectId, target.RepositoryLinkId, out var current) && Has(current) ? current
            : clones.TryGetPreviousClonePath(target.ProjectId, target.RepositoryLinkId, out var previous) && Has(previous) ? previous
            : null;

        bool Has(string path)
        {
            using var repository = new Repository(path);
            return repository.Lookup<Commit>(commit.Value) is not null;
        }
    }

    private CommitSha? CreateCommit(Repository repository, RepositoryPushRequest request)
    {
        var parent = repository.Lookup<Commit>(request.BaseCommit.Value);
        if (DeliveryTree.Build(repository, parent.Tree, request.Changes) is not { } tree)
        {
            return null;
        }

        // UTC, because the offset is part of the commit and so of its id (C2).
        var author = new Signature(AuthorName, settings.CommitEmail, request.CommittedAt.ToUniversalTime());
        var commit = repository.ObjectDatabase.CreateCommit(author, author, MessageOf(request), tree, [parent], prettifyMessage: false);
        return CommitSha.Create(commit.Sha).Value;
    }

    private static string MessageOf(RepositoryPushRequest request)
    {
        var message = $"{request.Subject.Value}\n\nAgent run: {request.AgentRunId.Value:D}\n";
        // The name comes from the answer of the model endpoint, so it is data like the title.
        var model = CommitSubject.BreakHostCommands(OneLine(request.Model ?? string.Empty, MaxModelLength));
        return model.Length == 0 ? message : $"{message}Model: {model}\n";
    }

    private static string OneLine(string text, int maxLength)
    {
        var clean = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > maxLength)
            {
                break;
            }

            clean.Append(Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029 ? " " : rune.ToString());
        }

        return clean.ToString().Trim();
    }

    private Result<T> Fail<T>(RepositoryPushTarget target, AgentDeliveryFailure failure)
    {
        LogFailed(failure, target.ProjectId, target.RepositoryLinkId);
        return Result.Failure<T>(AgentDeliveryFailures.ToError(failure));
    }

    private static AgentDeliveryFailure CodeOf(GitPushFailure failure) => failure switch
    {
        GitPushFailure.AuthenticationFailed => AgentDeliveryFailure.AuthenticationFailed,
        GitPushFailure.PermissionDenied => AgentDeliveryFailure.PermissionDenied,
        GitPushFailure.RepositoryNotFound => AgentDeliveryFailure.RepositoryNotFound,
        GitPushFailure.HostNotAllowed => AgentDeliveryFailure.HostNotAllowed,
        GitPushFailure.NetworkError => AgentDeliveryFailure.NetworkError,
        GitPushFailure.TimedOut => AgentDeliveryFailure.TimedOut,
        GitPushFailure.TooLarge => AgentDeliveryFailure.RepositoryTooLarge,
        // The transport refused the command that this class asked for: a bug, not a state of the repository.
        GitPushFailure.NotAllowed => AgentDeliveryFailure.Unexpected,
        // The port throws for the machine's own problems. The text of libgit2 may hold a path, so it is not repeated.
        _ => throw new IOException("The push failed on this machine."),
    };

    /// <summary>
    /// The network part of one operation: one HTTP handler, one time limit for every request and retry, and the only place
    /// where the token is unprotected.
    /// </summary>
    private sealed class Exchange : IDisposable
    {
        private const int Tries = 3;

        private readonly RepositoryWriter writer;
        private readonly RepositoryPushTarget target;
        private readonly CancellationToken caller;
        private readonly CancellationTokenSource timeout;
        private readonly HttpMessageInvoker http;
        private string? secret;

        public Exchange(RepositoryWriter writer, RepositoryPushTarget target, CancellationToken cancellationToken)
        {
            this.writer = writer;
            this.target = target;
            caller = cancellationToken;
            timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(writer.settings.PushTimeout);
            http = new HttpMessageInvoker(writer.connections.CreateHandler(), disposeHandler: true);
        }

        /// <summary>Null when the commit is at the head of the branch.</summary>
        public async Task<AgentDeliveryFailure?> PushAsync(PushWorkspace workspace, CommitSha baseCommit, CommitSha commit)
        {
            var result = await RetryAsync(async () =>
            {
                var session = Session(baseCommit.Value, commit.Value);
                var pushed = await GitPushRunner.PushAsync(workspace, session, Credentials(session));
                return (Value: pushed, pushed.Failure);
            });
            if (result.Refusal is { } text && writer.logger.IsEnabled(LogLevel.Debug))
            {
                var answer = Redact(text);
                writer.LogRefusal(answer, target.ProjectId, target.RepositoryLinkId);
            }

            return result.Outcome switch
            {
                GitPushOutcome.Pushed or GitPushOutcome.AlreadyPushed => null,
                GitPushOutcome.Conflict => AgentDeliveryFailure.BranchMoved,
                GitPushOutcome.Refused => await ExplainRefusalAsync(workspace, commit, result.RemoteHead),
                _ => CodeOf(result.Failure!.Value),
            };
        }

        public async Task<(string? Head, AgentDeliveryFailure? Failure)> ReadHeadAsync(PushWorkspace workspace)
        {
            var local = AnyCommit(workspace.Repository);
            var (head, failure) = await RetryAsync(async () =>
            {
                var session = Session(local, GitPushTarget.MissingId);
                var read = await GitPushRunner.ReadHeadAsync(workspace, session, Credentials(session), local);
                return (Value: read, read.Failure);
            });
            return (head, failure is { } reason ? CodeOf(reason) : null);
        }

        public void Dispose()
        {
            http.Dispose();
            timeout.Dispose();
        }

        // C2: the server's text is not a contract, the head is. Moved means that somebody else was faster.
        private async Task<AgentDeliveryFailure?> ExplainRefusalAsync(PushWorkspace workspace, CommitSha commit, string? before)
        {
            var (head, failure) = await ReadHeadAsync(workspace);
            return failure is not null ? failure
                : head == commit.Value ? null
                : head == before ? AgentDeliveryFailure.PushRejected
                : AgentDeliveryFailure.BranchMoved;
        }

        // A retry after a lost answer is safe: when the commit did arrive, the next try finds it at the head.
        private async Task<T> RetryAsync<T>(Func<Task<(T Value, GitPushFailure? Failure)>> run)
        {
            for (var attempt = 1; ; attempt++)
            {
                var (value, failure) = await run();
                if (failure is null)
                {
                    return value;
                }

                // A shutdown is not a timeout: it throws, and the delivery starts another attempt later.
                caller.ThrowIfCancellationRequested();
                if (failure != GitPushFailure.NetworkError || attempt == Tries || timeout.IsCancellationRequested)
                {
                    return value;
                }

                try
                {
                    await Task.Delay(writer.RetryDelay * attempt, timeout.Token);
                }
                catch (OperationCanceledException) when (!caller.IsCancellationRequested)
                {
                    return value;
                }
            }
        }

        private GitPushSession Session(string baseCommit, string newCommit) => new(
            http,
            // AbsoluteUri, not ToString(): the escaped form is the one to connect to.
            new GitPushTarget(new Uri(target.Url.Value.AbsoluteUri), "refs/heads/" + target.Branch.Value, baseCommit, newCommit),
            writer.settings.MaxRepositorySizeBytes,
            timeout.Token);

        private CredentialsHandler Credentials(GitPushSession session) => (_, _, _) =>
        {
            if (writer.secretProtector.Unprotect(target.Credential) is not { IsSuccess: true } clear)
            {
                // This installation can no longer decrypt it: its key changed.
                session.Fail(GitPushFailure.AuthenticationFailed);
                throw new InvalidOperationException("No credential.");
            }

            secret = clear.Value;
            return new UsernamePasswordCredentials
            {
                Username = RepositoryCloneStore.UsernameFor(target.Url.Value.IdnHost),
                Password = clear.Value,
            };
        };

        private static string AnyCommit(Repository repository)
        {
            var nobody = new Signature(AuthorName, GitOptions.DefaultCommitEmail, DateTimeOffset.UnixEpoch);
            var tree = repository.ObjectDatabase.CreateTree(new TreeDefinition());
            return repository.ObjectDatabase.CreateCommit(nobody, nobody, "never sent\n", tree, [], prettifyMessage: false).Sha;
        }

        // A server could repeat the header it received. The text is for the Debug log, without the token in either form.
        private string Redact(string text)
        {
            if (secret is { Length: > 0 } token)
            {
                var user = RepositoryCloneStore.UsernameFor(target.Url.Value.IdnHost);
                text = text
                    .Replace(token, "***", StringComparison.OrdinalIgnoreCase)
                    .Replace(Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + token)), "***", StringComparison.OrdinalIgnoreCase);
            }

            return OneLine(text, MaxLoggedLength);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent commit {Commit} is on the remote, project {ProjectId} link {LinkId}")]
    private partial void LogPushed(CommitSha commit, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent push failed: {Failure}, project {ProjectId} link {LinkId}")]
    private partial void LogFailed(
        AgentDeliveryFailure failure, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The Git host answered: {Answer}, project {ProjectId} link {LinkId}")]
    private partial void LogRefusal(string answer, ProjectId projectId, RepositoryLinkId linkId);
}
