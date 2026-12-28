using System.Net;
using System.Text;
using LibGit2Sharp;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Git.Push;
using static TaskPilot.Api.Tests.Infrastructure.Git.Push.PushHarness;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>
/// The last line of defence (G6) with a hostile caller: code in this process that has a push session and calls libgit2 directly,
/// without the writer and its checks. Nothing but the one allowed command may leave.
/// </summary>
public sealed class PushTransportTests : IAsyncLifetime
{
    private const string OldBranch = "refs/heads/old";

    private PushHarness harness = null!;

    public async Task InitializeAsync()
    {
        harness = await PushHarness.StartAsync();
        harness.Remote.Git("update-ref", OldBranch, harness.Base.Value);
    }

    public async Task DisposeAsync() => await harness.DisposeAsync();

    private static UsernamePasswordCredentials Credentials(string url, string user, SupportedCredentialTypes types) =>
        new() { Username = GitHttpServer.UserName, Password = GitHttpServer.Token };

    /// <summary>A commit that the session allows on <see cref="PushHarness.AgentRef"/>, and what the caller asks for instead.</summary>
    private void AssertRefused(Func<string, string[]> refSpecs)
    {
        var refs = harness.Remote.Git("for-each-ref");
        using var workspace = Workspace();
        var commit = CommitIn(workspace);
        using var http = new HttpMessageInvoker(harness.Server.CreateHandler());
        var session = new GitPushSession(
            http, new GitPushTarget(new Uri(GitHttpServer.Url), AgentRef, harness.Base.Value, commit), 1024 * 1024, CancellationToken.None);

        GitPushSession.Current = session;
        try
        {
            Assert.NotNull(Record.Exception(() => workspace.Repository.Network.Push(
                workspace.Repository.Network.Remotes[PushWorkspace.RemoteName],
                refSpecs(commit),
                new PushOptions { CredentialsProvider = Credentials })));
        }
        finally
        {
            GitPushSession.Current = null;
        }

        Assert.Equal(GitPushFailure.NotAllowed, session.Failure);
        Assert.Equal(0, harness.Count(GitOperation.Push));
        Assert.Equal(refs, harness.Remote.Git("for-each-ref"));
    }

    private PushWorkspace Workspace() => PushWorkspace.Create(harness.WorkspacePath, harness.Clones.PathOf(harness.SyncTarget));

    private string CommitIn(PushWorkspace workspace)
    {
        var parent = workspace.Repository.Lookup<Commit>(harness.Base.Value);
        var author = new Signature("x", "x@example.invalid", DateTimeOffset.UnixEpoch);
        return workspace.Repository.ObjectDatabase
            .CreateCommit(author, author, "x\n", parent.Tree, [parent], prettifyMessage: false).Sha;
    }

    [Fact]
    public void AFetchSessionCannotPush()
    {
        using var workspace = Workspace();
        var commit = CommitIn(workspace);
        workspace.Repository.Network.Remotes.Add("https", GitHttpServer.Url);
        using var http = new HttpMessageInvoker(harness.Server.CreateHandler());
        var before = harness.Server.Requests.Count;

        foreach (var remote in new[] { "https", PushWorkspace.RemoteName })
        {
            GitFetchSession.Current = new GitFetchSession(http, long.MaxValue, CancellationToken.None);
            try
            {
                Assert.NotNull(Record.Exception(() => workspace.Repository.Network.Push(
                    workspace.Repository.Network.Remotes[remote], commit, AgentRef, new PushOptions { CredentialsProvider = Credentials })));
            }
            finally
            {
                GitFetchSession.Current = null;
            }
        }

        Assert.Equal(before, harness.Server.Requests.Count);
    }

    [Fact]
    public void AnotherRefIsRefused() => AssertRefused(commit => [$"{commit}:refs/heads/other"]);

    [Fact]
    public void TheDefaultBranchIsRefused() => AssertRefused(commit => [$"{commit}:{Main}"]);

    [Fact]
    public void ADeleteIsRefused() => AssertRefused(_ => [":" + OldBranch]);

    [Fact]
    public void ATagIsRefused() => AssertRefused(commit => [$"{commit}:refs/tags/v1"]);

    [Fact]
    public void TwoCommandsAreRefused() => AssertRefused(commit => [$"{commit}:{AgentRef}", $"{commit}:refs/heads/second"]);

    [Fact]
    public void AMalformedCommandListIsRefused()
    {
        var (oldId, newId, missing) = (new string('a', 40), new string('b', 40), GitPushTarget.MissingId);
        var target = new GitPushTarget(new Uri(GitHttpServer.Url), AgentRef, oldId, newId);
        static string Line(string text) => (text.Length + 4).ToString("x4", System.Globalization.CultureInfo.InvariantCulture) + text;
        static bool Allowed(string request, GitPushTarget target) => ReceivePackRequest.IsAllowed(Encoding.Latin1.GetBytes(request), target);
        var good = $"{oldId} {newId} {AgentRef}";

        // What is allowed, so that the refusals below are about their one difference.
        Assert.True(Allowed(Line(good + "\0report-status") + "0000PACK...", target));
        Assert.True(Allowed(Line($"{missing} {newId} {AgentRef}") + "0000PACK...", target));

        Assert.All(
            [
                "",
                "0",
                "00zz" + good,
                "0000PACK",
                "0004PACK",
                "ffff" + good + "0000PACK",
                "+06a" + good + "0000PACK",
                Line(good),
                Line(good) + "0000",
                Line(good) + "PACK",
                Line(good) + "00000000PACK",
                Line(good) + Line(good) + "0000PACK",
                Line("shallow " + oldId) + Line(good) + "0000PACK",
                Line(good + "\n") + "0000PACK",
                Line(" " + good) + "0000PACK",
                Line(good + " ") + "0000PACK",
                Line(good + "x") + "0000PACK",
                Line("push-cert\0") + Line(good) + "0000PACK",
                Line(good.ToUpperInvariant()) + "0000PACK",
                Line($"{newId} {newId} {AgentRef}") + "0000PACK",
                Line($"{oldId} {missing} {AgentRef}") + "0000PACK",
            ],
            request => Assert.False(Allowed(request, target), request));

        // A session that only reads a head can send nothing at all.
        Assert.False(Allowed(Line($"{oldId} {missing} {AgentRef}") + "0000PACK", target with { NewCommit = missing }));
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task APushNeverFollowsARedirect(HttpStatusCode status)
    {
        foreach (var (operation, location) in new[]
        {
            (GitOperation.PushAdvertisement, "/moved.git/info/refs?service=git-receive-pack"),
            (GitOperation.PushAdvertisement, "https://other.example.com/repo.git/info/refs?service=git-receive-pack"),
            (GitOperation.Push, "/moved.git/git-receive-pack"),
            (GitOperation.Push, "https://other.example.com/repo.git/git-receive-pack"),
        })
        {
            harness.Server.Refuse(operation, status, location);
            Assert.True((await harness.PushAsync()).IsFailure);
            harness.Server.Reset(operation);
        }

        Assert.All(harness.Server.Requests, r => Assert.StartsWith("/" + GitServerRepository.Name + "/", r.PathAndQuery, StringComparison.Ordinal));
        Assert.Null(harness.Remote.Head(AgentRef));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("169.254.169.254")]
    [InlineData("::1")]
    [InlineData("::ffff:192.168.1.1")]
    public async Task ABlockedAddressIsRefusedForAPush(string address)
    {
        // The product's own connections; one public address beside the blocked one does not help.
        harness.Clones.Resolver.Answer = _ => [IPAddress.Parse("93.184.216.34"), IPAddress.Parse(address)];
        var (before, unprotected) = (harness.Server.Requests.Count, harness.Clones.Protector.Unprotected);
        var writer = harness.Writer(harness.Clones.Connections());

        AssertFailure(AgentDeliveryFailure.HostNotAllowed, await harness.PushAsync(writer: writer));
        AssertFailure(AgentDeliveryFailure.HostNotAllowed, await writer.ReadHeadAsync(harness.Target(), CancellationToken.None));

        // One resolution per operation: a refusal is not retried.
        Assert.Equal([GitHttpServer.Host, GitHttpServer.Host], harness.Clones.Resolver.Asked);
        Assert.Equal(before, harness.Server.Requests.Count);
        Assert.Equal(unprotected, harness.Clones.Protector.Unprotected);
    }

    [Theory]
    [InlineData(GitOperation.PushAdvertisement)]
    [InlineData(GitOperation.Push)]
    internal async Task AnOversizedAnswerIsRefused(GitOperation operation)
    {
        var read = 0L;
        harness.Server.Intercept(operation, async context =>
        {
            var chunk = new byte[1024 * 1024];
            for (var i = 0; i < 64; i++)
            {
                await context.Response.Body.WriteAsync(chunk, context.RequestAborted);
            }

            return true;
        });

        var connections = harness.Clones.Connections(() => new CountingHandler(harness.Server.CreateHandler(), count => read += count));
        AssertFailure(AgentDeliveryFailure.RepositoryTooLarge, await harness.PushAsync(writer: harness.Writer(connections)));

        // It stops reading at the limit: beyond it are only the chunk that crosses it and the small answers before this one.
        // Counted here and not in the server, where writes still succeed for a while after the client has gone.
        Assert.InRange(read, GitPushSession.MaxAnswerBytes, GitPushSession.MaxAnswerBytes + (128 * 1024));
    }

    /// <summary>Reports how many bytes of the answers are read.</summary>
    private sealed class CountingHandler(HttpMessageHandler inner, Action<int> onRead) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            response.Content = new StreamContent(new CountingStream(await response.Content.ReadAsStreamAsync(cancellationToken), onRead));
            return response;
        }
    }

    private sealed class CountingStream(Stream inner, Action<int> onRead) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            onRead(read);
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            onRead(read);
            return read;
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
