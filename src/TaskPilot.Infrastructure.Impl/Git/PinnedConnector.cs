using System.Net;
using System.Net.Sockets;

namespace TaskPilot.Infrastructure.Git;

/// <summary>The host resolved to at least one address the filter refuses.</summary>
internal sealed class HostNotAllowedException() : Exception("The host resolves to an address that is not allowed.");

/// <summary>
/// Resolves a host once, refuses it when ANY address is blocked, and connects to one of the checked addresses (3.5b G2). The
/// same resolution is checked and used, so a DNS answer cannot change in between (no rebinding window). TLS still verifies the
/// certificate against the host name, because the handler runs it over the returned stream.
/// </summary>
internal sealed class PinnedConnector(IHostAddressResolver resolver)
{
    public async Task<IReadOnlyList<IPAddress>> ResolveAllowedAsync(string host, CancellationToken cancellationToken)
    {
        var addresses = await resolver.ResolveAsync(host, cancellationToken);
        if (addresses.Count == 0)
        {
            throw new SocketException((int)SocketError.HostNotFound);
        }

        return addresses.Any(HostAddressFilter.IsBlocked) ? throw new HostNotAllowedException() : addresses;
    }

    public async ValueTask<Stream> ConnectAsync(DnsEndPoint endPoint, CancellationToken cancellationToken)
    {
        var addresses = await ResolveAllowedAsync(endPoint.Host, cancellationToken);
        return await ConnectToAsync(addresses, endPoint.Port, cancellationToken);
    }

    internal static async ValueTask<Stream> ConnectToAsync(
        IReadOnlyList<IPAddress> addresses, int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync([.. addresses], port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The handler of every https request to a remote: pinned connections, no redirects, no cookies and no proxy.
    /// </summary>
    // DECISION (WS2): no proxy, because through a proxy the proxy resolves the host and the filter would check nothing.
    // An installation that can only reach its Git host through a proxy cannot sync.
    public SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = (context, cancellationToken) => ConnectAsync(context.DnsEndPoint, cancellationToken),
    };
}
