using System.Net.Sockets;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// How the Worker reaches a Git host and its REST API (ADR 0166): the seam that the clone store, the writer and the pull request
/// adapters share, and that tests replace.
/// </summary>
internal interface IGitHostConnections
{
    /// <summary>
    /// A new handler with every rule of <see cref="PinnedConnector.CreateHandler"/>: it follows no redirect and refuses a blocked
    /// address with <see cref="HostNotAllowedException"/>. Only a test host is connected to without the address filter.
    /// </summary>
    HttpMessageHandler CreateHandler();

    /// <summary>The API of a test host; null for every other host, whose API address is a constant of its adapter.</summary>
    GitHostApi? FindTestApi(RepositoryUrl repository);
}

internal sealed class GitHostConnections(IHostAddressResolver resolver, GitTestHosts testHosts) : IGitHostConnections
{
    public HttpMessageHandler CreateHandler()
    {
        var pinned = new PinnedConnector(resolver).CreateHandler();
        return testHosts.Any ? new TestHostRouter(testHosts, pinned, CreateTestHandler()) : pinned;
    }

    public GitHostApi? FindTestApi(RepositoryUrl repository) => testHosts.FindApi(repository);

    private SocketsHttpHandler CreateTestHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        SslOptions = testHosts.CreateTlsOptions(),
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await resolver.ResolveAsync(context.DnsEndPoint.Host, cancellationToken);
            if (addresses.Count == 0)
            {
                throw new SocketException((int)SocketError.HostNotFound);
            }

            return await PinnedConnector.ConnectToAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
        },
    };

    /// <summary>Two handlers instead of one with exceptions: every other host goes through the unchanged production handler.</summary>
    private sealed class TestHostRouter(GitTestHosts testHosts, HttpMessageHandler pinned, HttpMessageHandler test) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker pinnedInvoker = new(pinned);
        private readonly HttpMessageInvoker testInvoker = new(test);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            (testHosts.Contains(request.RequestUri!) ? testInvoker : pinnedInvoker).SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pinnedInvoker.Dispose();
                testInvoker.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
