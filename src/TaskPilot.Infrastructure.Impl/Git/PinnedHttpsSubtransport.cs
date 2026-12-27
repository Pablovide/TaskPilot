using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using LibGit2Sharp;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// The smart HTTP protocol of git over <see cref="HttpClient"/>, registered for <c>https</c> in place of libgit2's own
/// transport (3.5b G2, ADR 0108), because libgit2 would resolve the host again and LibGit2Sharp 0.32.0 does not expose its
/// redirect option. It implements fetch only: a push has no implementation here, so a fetch can never write to a remote (ADR 0165).
/// </summary>
internal sealed class PinnedHttpsSubtransport : RpcSmartSubtransport
{
    private const string AdvertisementSuffix = "/info/refs?service=git-upload-pack";
    private const int MaxRedirects = 5;

    private AuthenticationHeaderValue? authorization;
    private Uri? redirectedBase;

    protected override SmartSubtransportStream Action(string url, GitSmartSubtransportAction action)
    {
        // Fail closed: https is only ever used by the clone store, inside a session.
        var session = GitFetchSession.Current ?? throw new InvalidOperationException("No fetch session.");
        var remote = new Uri(url.TrimEnd('/'), UriKind.Absolute);
        var baseAddress = redirectedBase ?? remote;
        return action switch
        {
            GitSmartSubtransportAction.UploadPackList => new Exchange(this, session, remote, baseAddress, advertisement: true),
            GitSmartSubtransportAction.UploadPack => new Exchange(this, session, remote, baseAddress, advertisement: false),
            _ => throw new NotSupportedException("Only fetching is supported."),
        };
    }

    private HttpResponseMessage Send(GitFetchSession session, Uri remote, Uri baseAddress, bool advertisement, byte[] body)
    {
        var address = new Uri(baseAddress.AbsoluteUri.TrimEnd('/') + (advertisement ? AdvertisementSuffix : "/git-upload-pack"));
        var redirects = 0;
        var challenged = false;
        while (true)
        {
            var response = SendOnce(session, address, advertisement, body);
            var status = response.StatusCode;
            if (status == HttpStatusCode.OK)
            {
                return response;
            }

            var location = response.Headers.Location;
            response.Dispose();

            if (status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect && location is not null)
            {
                var target = new Uri(address, location);
                if (!IsSameOrigin(remote, target))
                {
                    throw Failed(session, RepositorySyncFailure.HostNotAllowed);
                }

                // DECISION (WS2): a redirect is followed only on the same https host and port, and only for the first request
                // (what git itself does by default; hosts redirect a renamed repository or a URL without ".git"). Anything else
                // that points to another host is "Host not allowed".
                if (!advertisement || ++redirects > MaxRedirects
                    || !target.AbsoluteUri.EndsWith(AdvertisementSuffix, StringComparison.Ordinal))
                {
                    throw Failed(session, RepositorySyncFailure.NetworkError);
                }

                redirectedBase = new Uri(target.AbsoluteUri[..^AdvertisementSuffix.Length]);
                address = target;
                continue;
            }

            if (status == HttpStatusCode.Unauthorized && !challenged)
            {
                challenged = true;
                authorization = Authenticate(session);
                continue;
            }

            throw Failed(session, GitFetchSession.FailureFor(status));
        }
    }

    private HttpResponseMessage SendOnce(GitFetchSession session, Uri address, bool advertisement, byte[] body)
    {
        using var request = new HttpRequestMessage(advertisement ? HttpMethod.Get : HttpMethod.Post, address);
        // Hosts answer clients that call themselves git; the product and version of this installation are not sent.
        request.Headers.TryAddWithoutValidation("User-Agent", "git/2.0 (libgit2)");
        request.Headers.Authorization = authorization;
        if (!advertisement)
        {
            request.Headers.TryAddWithoutValidation("Accept", "application/x-git-upload-pack-result");
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-git-upload-pack-request");
        }

        try
        {
            return session.Http.SendAsync(request, session.CancellationToken).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw Failed(
                session,
                IsHostRefusal(exception) ? RepositorySyncFailure.HostNotAllowed : RepositorySyncFailure.NetworkError);
        }
    }

    // The token exists in clear only here, from the credentials callback to the Authorization header of this transport, which
    // is dropped with the fetch. It is never part of an address, so it cannot reach the clone's config.
    private AuthenticationHeaderValue Authenticate(GitFetchSession session)
    {
        var result = AcquireCredentials(out var credentials, string.Empty, typeof(UsernamePasswordCredentials));
        return result == 0 && credentials is UsernamePasswordCredentials { Password.Length: > 0 } basic
            ? new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(basic.Username + ":" + basic.Password)))
            : throw Failed(session, RepositorySyncFailure.AuthenticationFailed);
    }

    private static bool IsSameOrigin(Uri remote, Uri target) =>
        target.Scheme == Uri.UriSchemeHttps
        && target.UserInfo.Length == 0
        && target.Port == remote.Port
        && string.Equals(target.IdnHost, remote.IdnHost, StringComparison.OrdinalIgnoreCase);

    internal static bool IsHostRefusal(Exception? exception)
    {
        while (exception is not null and not HostNotAllowedException)
        {
            exception = exception.InnerException;
        }

        return exception is not null;
    }

    // The message is fixed: whatever libgit2 repeats of it carries no address and no credential.
    private static InvalidOperationException Failed(GitFetchSession session, RepositorySyncFailure failure)
    {
        session.Fail(failure);
        return new InvalidOperationException(RepositorySyncFailures.MessageFor(failure));
    }

    /// <summary>One request and its response: libgit2 writes the request, then reads the answer.</summary>
    private sealed class Exchange(
        PinnedHttpsSubtransport transport, GitFetchSession session, Uri remote, Uri baseAddress, bool advertisement)
        : SmartSubtransportStream(transport)
    {
        private const int ChunkSize = 64 * 1024;

        private readonly ArrayBufferWriter<byte> request = new();
        private HttpResponseMessage? response;
        private Stream? answer;

        public override int Write(Stream dataStream, long length)
        {
            var buffer = new byte[ChunkSize];
            while (length > 0)
            {
                var read = dataStream.Read(buffer, 0, (int)Math.Min(length, buffer.Length));
                if (read == 0)
                {
                    break;
                }

                request.Write(buffer.AsSpan(0, read));
                length -= read;
            }

            return 0;
        }

        public override int Read(Stream dataStream, long length, out long bytesRead)
        {
            bytesRead = 0;
            if (answer is null)
            {
                response = transport.Send(session, remote, baseAddress, advertisement, request.WrittenSpan.ToArray());
                answer = response.Content.ReadAsStream(session.CancellationToken);
                if (advertisement)
                {
                    session.StartAdvertisement();
                }
            }

            var buffer = new byte[(int)Math.Min(length, ChunkSize)];
            int read;
            try
            {
                read = answer.ReadAsync(buffer, session.CancellationToken).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            {
                throw Failed(session, RepositorySyncFailure.NetworkError);
            }

            if (!session.Accept(read))
            {
                throw new InvalidOperationException(RepositorySyncFailures.RepositoryTooLarge);
            }

            if (advertisement)
            {
                session.KeepAdvertisement(buffer.AsSpan(0, read));
            }

            dataStream.Write(buffer, 0, read);
            bytesRead = read;
            return 0;
        }

        protected override void Free()
        {
            response?.Dispose();
            base.Free();
        }
    }
}
