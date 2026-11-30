using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

/// <summary>
/// The https path of the clone store, through libgit2 and the registered transport, with no network: either the remote is a
/// fake message handler, or the real pinned handler meets a resolver that gets the connection refused before a socket opens.
/// </summary>
public sealed class HttpsTransportTests : IDisposable
{
    private const string Url = "https://git.example.com/org/repo.git";
    private const string Token = "fake-token-0123456789";

    private readonly CloneStoreHarness harness = new();

    public void Dispose() => harness.Dispose();

    private sealed record Sent(HttpMethod Method, Uri Address, string? Authorization);

    private sealed class FakeRemote(Func<Sent, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public ConcurrentQueue<Sent> Requests { get; } = new();

        public static FakeRemote Always(HttpStatusCode status) => new((_, _) => Task.FromResult(new HttpResponseMessage(status)));

        public static FakeRemote Respond(Func<Sent, HttpResponseMessage> answer) => new((sent, _) => Task.FromResult(answer(sent)));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sent = new Sent(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString());
            Requests.Enqueue(sent);
            return answer(sent, cancellationToken);
        }

    }

    private static HttpResponseMessage Redirect(string location) =>
        new(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };

    private async Task<RepositorySyncFailure> SyncAgainst(FakeRemote remote, string? ciphertext = null, int maxSizeMB = 100)
    {
        var store = harness.Store(maxSizeMB: maxSizeMB, http: () => remote);
        return CloneStoreHarness.FailureOf(
            await store.SyncAsync(harness.Target(url: Url, ciphertext: ciphertext), CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, RepositorySyncFailure.AuthenticationFailed)]
    [InlineData(HttpStatusCode.Forbidden, RepositorySyncFailure.AuthenticationFailed)]
    [InlineData(HttpStatusCode.NotFound, RepositorySyncFailure.RepositoryNotFound)]
    [InlineData(HttpStatusCode.Gone, RepositorySyncFailure.RepositoryNotFound)]
    [InlineData(HttpStatusCode.InternalServerError, RepositorySyncFailure.NetworkError)]
    public async Task AStatusBecomesAFixedReason(HttpStatusCode status, RepositorySyncFailure expected)
    {
        var remote = FakeRemote.Always(status);

        Assert.Equal(expected, await SyncAgainst(remote));

        var request = Assert.Single(remote.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(Url + "/info/refs?service=git-upload-pack", request.Address.AbsoluteUri);
        Assert.Null(request.Authorization);
        Assert.Equal(0, harness.Protector.Unprotected);
    }

    [Theory]
    [InlineData("github.com", "x-access-token")]
    [InlineData("GitHub.com", "x-access-token")]
    [InlineData("gitlab.com", "oauth2")]
    [InlineData("bitbucket.org", "x-token-auth")]
    [InlineData("git.example.com", "x-access-token")]
    public void EachHostGetsItsUserName(string host, string user) =>
        Assert.Equal(user, RepositoryCloneStore.UsernameFor(host));

    [Fact]
    public async Task AChallengeIsAnsweredWithTheTokenInTheHeaderOnly()
    {
        harness.Protector.Clear = Token;
        var remote = FakeRemote.Always(HttpStatusCode.Unauthorized);

        Assert.Equal(RepositorySyncFailure.AuthenticationFailed, await SyncAgainst(remote, ciphertext: "cipher"));

        var requests = remote.Requests.ToList();
        Assert.Equal(2, requests.Count);
        Assert.Null(requests[0].Authorization);
        Assert.Equal(
            "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + Token)), requests[1].Authorization);
        Assert.All(requests, request => Assert.DoesNotContain(Token, request.Address.AbsoluteUri));
        Assert.Equal(1, harness.Protector.Unprotected);
        Assert.NotEmpty(harness.Logger.Lines);
        Assert.DoesNotContain(harness.Logger.Lines, line => line.Contains(Token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATokenThatCannotBeDecryptedIsAnAuthenticationFailure()
    {
        var remote = FakeRemote.Always(HttpStatusCode.Unauthorized);

        Assert.Equal(RepositorySyncFailure.AuthenticationFailed, await SyncAgainst(remote, ciphertext: "cipher"));

        Assert.Single(remote.Requests);
        Assert.Equal(1, harness.Protector.Unprotected);
    }

    [Theory]
    [InlineData("https://evil.example.net/org/repo.git/info/refs?service=git-upload-pack")]
    [InlineData("http://git.example.com/org/repo.git/info/refs?service=git-upload-pack")]
    [InlineData("https://git.example.com:8443/org/repo.git/info/refs?service=git-upload-pack")]
    [InlineData("https://user@git.example.com/org/repo.git/info/refs?service=git-upload-pack")]
    public async Task ARedirectAwayFromTheOriginIsNotFollowed(string location)
    {
        harness.Protector.Clear = Token;
        var remote = FakeRemote.Respond(_ => Redirect(location));

        Assert.Equal(RepositorySyncFailure.HostNotAllowed, await SyncAgainst(remote, ciphertext: "cipher"));

        Assert.Single(remote.Requests);
    }

    [Fact]
    public async Task ARedirectOnTheSameHostIsFollowed()
    {
        const string moved = "https://git.example.com/org/renamed.git/info/refs?service=git-upload-pack";
        var remote = FakeRemote.Respond(sent =>
            sent.Address.AbsolutePath.Contains("renamed", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : Redirect(moved));

        Assert.Equal(RepositorySyncFailure.RepositoryNotFound, await SyncAgainst(remote));

        Assert.Equal([Url + "/info/refs?service=git-upload-pack", moved], remote.Requests.Select(r => r.Address.AbsoluteUri));
    }

    [Fact]
    public async Task ARedirectLoopEnds()
    {
        var remote = FakeRemote.Respond(sent => Redirect(sent.Address.AbsoluteUri));

        Assert.Equal(RepositorySyncFailure.NetworkError, await SyncAgainst(remote));

        Assert.Equal(6, remote.Requests.Count);
    }

    [Fact]
    public async Task AFailedRequestIsANetworkError()
    {
        var remote = new FakeRemote((_, _) => throw new HttpRequestException("name or service not known"));

        Assert.Equal(RepositorySyncFailure.NetworkError, await SyncAgainst(remote));
    }

    [Fact]
    public async Task AnAnswerThatIsNotGitIsANetworkError()
    {
        var remote = FakeRemote.Respond(_ => new HttpResponseMessage { Content = new StringContent("<html>hello</html>") });

        Assert.Equal(RepositorySyncFailure.NetworkError, await SyncAgainst(remote));
    }

    [Fact]
    public async Task TheDownloadStopsWhenItPassesTheSizeLimit()
    {
        // A well-formed ref advertisement of about 3 MB.
        var advertisement = new StringBuilder(Packet("# service=git-upload-pack\n")).Append("0000");
        for (var i = 0; advertisement.Length < 3 * 1024 * 1024; i++)
        {
            var capabilities = i == 0 ? "\0side-band-64k ofs-delta" : string.Empty;
            advertisement.Append(Packet($"{new string('a', 40)} refs/heads/branch-{i:D7}{capabilities}\n"));
        }

        var body = Encoding.ASCII.GetBytes(advertisement.Append("0000").ToString());
        var remote = FakeRemote.Respond(_ => new HttpResponseMessage { Content = new ByteArrayContent(body) });

        Assert.Equal(RepositorySyncFailure.RepositoryTooLarge, await SyncAgainst(remote, maxSizeMB: 1));

        static string Packet(string line) => (line.Length + 4).ToString("x4", CultureInfo.InvariantCulture) + line;
    }

    [Fact]
    public async Task ARemoteThatNeverAnswersTimesOut()
    {
        var remote = new FakeRemote(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        });
        var store = harness.Store(timeoutSeconds: 1, http: () => remote);

        var result = await store.SyncAsync(harness.Target(url: Url), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(RepositorySyncFailure.TimedOut, CloneStoreHarness.FailureOf(result));
        Assert.False(Directory.Exists(harness.PathOf(harness.Target(url: Url))));
    }

    [Fact]
    public async Task ACallerCanCancelASyncThatIsWaiting()
    {
        using var cancellation = new CancellationTokenSource();
        var remote = new FakeRemote(async (_, token) =>
        {
            await cancellation.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        });
        var store = harness.Store(http: () => remote);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => store.SyncAsync(harness.Target(url: Url), cancellation.Token).WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task OneLinkRunsOneOperationAtATime()
    {
        var release = new TaskCompletionSource();
        var arrived = new TaskCompletionSource();
        var remote = new FakeRemote(async (_, _) =>
        {
            arrived.TrySetResult();
            await release.Task;
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var store = harness.Store(http: () => remote);
        var target = harness.Target(url: Url);

        var first = store.SyncAsync(target, CancellationToken.None);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var second = store.SyncAsync(target, CancellationToken.None);
        var delete = store.DeleteAsync(target.ProjectId, target.RepositoryLinkId, CancellationToken.None);
        await Task.Delay(500);

        Assert.Single(remote.Requests);
        Assert.False(second.IsCompleted);
        Assert.False(delete.IsCompleted);

        // Another link does not wait for this one.
        var other = FakeRemote.Always(HttpStatusCode.NotFound);
        var otherStore = harness.Store(http: () => other);
        await otherStore.SyncAsync(harness.Target(RepositoryLinkId.New(), Url), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(30));

        release.SetResult();
        await Task.WhenAll(first, second, delete).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(2, remote.Requests.Count);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.17.0.2")]
    [InlineData("169.254.169.254")]
    [InlineData("::1")]
    [InlineData("fd00::1")]
    public async Task TheRealTransportRefusesAHostThatResolvesInward(string address)
    {
        harness.Resolver.Answer = _ => [IPAddress.Parse(address)];

        var result = await harness.Store().SyncAsync(harness.Target(url: Url), CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.HostNotAllowed, CloneStoreHarness.FailureOf(result));
        Assert.Equal(RepositorySyncFailures.HostNotAllowed, result.Error.Description);
        Assert.Equal("git.example.com", Assert.Single(harness.Resolver.Asked));
    }

    [Fact]
    public async Task OneInwardAddressAmongPublicOnesIsEnoughToRefuse()
    {
        harness.Resolver.Answer = _ => [IPAddress.Parse("93.184.216.34"), IPAddress.Parse("192.168.1.1")];

        var result = await harness.Store().SyncAsync(harness.Target(url: Url), CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.HostNotAllowed, CloneStoreHarness.FailureOf(result));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHostThatDoesNotResolveIsANetworkError(bool throws)
    {
        harness.Resolver.Answer = _ => throws ? throw new SocketException((int)SocketError.HostNotFound) : [];

        var result = await harness.Store().SyncAsync(harness.Target(url: Url), CancellationToken.None);

        Assert.Equal(RepositorySyncFailure.NetworkError, CloneStoreHarness.FailureOf(result));
    }

    [Fact]
    public void TheHandlerFollowsNoRedirectAndUsesNoProxyOrCookies()
    {
        using var handler = new PinnedConnector(harness.Resolver).CreateHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.False(handler.UseCookies);
        Assert.NotNull(handler.ConnectCallback);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
    }
}
