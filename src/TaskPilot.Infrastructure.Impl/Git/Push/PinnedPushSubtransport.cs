using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using LibGit2Sharp;

namespace TaskPilot.Infrastructure.Git.Push;

/// <summary>
/// The receive-pack half of the smart HTTP protocol (ADR 0165). It has a scheme of its own, which only a
/// <see cref="PushWorkspace"/> uses, so the <c>https</c> transport of the clones stays unable to push. The address comes from the
/// session, never from a repository's config. It follows no redirect at all, and it sends the request only after
/// <see cref="ReceivePackRequest"/> has found exactly the one allowed command in it.
/// </summary>
internal sealed class PinnedPushSubtransport : RpcSmartSubtransport
{
    public const string Scheme = "taskpilot-push";

    private AuthenticationHeaderValue? authorization;

    protected override SmartSubtransportStream Action(string url, GitSmartSubtransportAction action)
    {
        // Fail closed: without a push session there is nothing to connect to.
        var session = GitPushSession.Current ?? throw new InvalidOperationException("No push session.");
        return action switch
        {
            GitSmartSubtransportAction.ReceivePackList => new Exchange(this, session, advertisement: true),
            GitSmartSubtransportAction.ReceivePack => new Exchange(this, session, advertisement: false),
            _ => throw new NotSupportedException("Only pushing is supported."),
        };
    }

    private HttpResponseMessage Send(GitPushSession session, bool advertisement, ReadOnlyMemory<byte> body)
    {
        if (!advertisement && !ReceivePackRequest.IsAllowed(body.Span, session.Target))
        {
            throw Failed(session, GitPushFailure.NotAllowed);
        }

        var challenged = false;
        while (true)
        {
            var response = SendOnce(session, advertisement, body);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return response;
            }

            var status = response.StatusCode;
            response.Dispose();
            if (status == HttpStatusCode.Unauthorized && !challenged)
            {
                challenged = true;
                authorization = Authenticate(session);
                continue;
            }

            throw Failed(session, GitPushSession.FailureFor(status));
        }
    }

    private HttpResponseMessage SendOnce(GitPushSession session, bool advertisement, ReadOnlyMemory<byte> body)
    {
        var address = session.Target.Remote.AbsoluteUri.TrimEnd('/')
            + (advertisement ? "/info/refs?service=git-receive-pack" : "/git-receive-pack");
        using var request = new HttpRequestMessage(advertisement ? HttpMethod.Get : HttpMethod.Post, address);
        request.Headers.TryAddWithoutValidation("User-Agent", "git/2.0 (libgit2)");
        request.Headers.Authorization = authorization;
        if (!advertisement)
        {
            request.Headers.TryAddWithoutValidation("Accept", "application/x-git-receive-pack-result");
            request.Content = new ReadOnlyMemoryContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-git-receive-pack-request");
        }

        try
        {
            return session.Http.SendAsync(request, session.CancellationToken).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw Failed(
                session,
                PinnedHttpsSubtransport.IsHostRefusal(exception) ? GitPushFailure.HostNotAllowed : GitPushFailure.NetworkError);
        }
    }

    // As in the fetch transport: the token exists in clear only from the callback to this transport's header.
    private AuthenticationHeaderValue Authenticate(GitPushSession session)
    {
        var result = AcquireCredentials(out var credentials, string.Empty, typeof(UsernamePasswordCredentials));
        return result == 0 && credentials is UsernamePasswordCredentials { Password.Length: > 0 } basic
            ? new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(basic.Username + ":" + basic.Password)))
            : throw Failed(session, GitPushFailure.AuthenticationFailed);
    }

    // The message is fixed: whatever libgit2 repeats of it carries no address and no credential.
    private static InvalidOperationException Failed(GitPushSession session, GitPushFailure failure)
    {
        session.Fail(failure);
        return new InvalidOperationException("The push failed.");
    }

    /// <summary>One request and its response. The whole request is here before the first byte of it leaves.</summary>
    private sealed class Exchange(PinnedPushSubtransport transport, GitPushSession session, bool advertisement)
        : SmartSubtransportStream(transport)
    {
        private const int ChunkSize = 64 * 1024;

        private static ReadOnlySpan<byte> Flush => "0000"u8;

        private readonly ArrayBufferWriter<byte> request = new();
        private MemoryStream? answer;

        public override int Write(Stream dataStream, long length)
        {
            if (request.WrittenCount + length > session.MaxRequestBytes)
            {
                throw Failed(session, GitPushFailure.TooLarge);
            }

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
            answer ??= Receive();
            var buffer = new byte[(int)Math.Min(length, ChunkSize)];
            var read = answer.Read(buffer);
            dataStream.Write(buffer, 0, read);
            bytesRead = read;
            return 0;
        }

        private MemoryStream Receive()
        {
            var content = new MemoryStream();
            try
            {
                using var response = transport.Send(session, advertisement, request.WrittenMemory);
                using var stream = response.Content.ReadAsStream(session.CancellationToken);
                var buffer = new byte[ChunkSize];
                int read;
                while ((read = stream.ReadAsync(buffer, session.CancellationToken).AsTask().GetAwaiter().GetResult()) > 0)
                {
                    if (content.Length + read > GitPushSession.MaxAnswerBytes)
                    {
                        throw Failed(session, GitPushFailure.TooLarge);
                    }

                    content.Write(buffer, 0, read);
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            {
                throw Failed(session, GitPushFailure.NetworkError);
            }

            if (!advertisement)
            {
                session.Answered = true;
            }
            else if (GitAdvertisement.IsValid(content.GetBuffer().AsSpan(0, (int)content.Length), "git-receive-pack"))
            {
                AddBase(content);
            }
            else
            {
                // libgit2 would report it like a problem of this machine.
                throw Failed(session, GitPushFailure.NetworkError);
            }

            content.Position = 0;
            return content;
        }

        // DECISION (ADR 0165): libgit2 leaves out of the pack only what the advertised tips have. When the base commit is no
        // longer a tip it would send every file of it again. The base came from this remote, so it is added as a ".have" line,
        // the protocol's own form for "I have this commit under no ref". If the remote has lost it, its connectivity check
        // refuses the ref, as it would with the files too, because their history is not in a depth-1 clone.
        private void AddBase(MemoryStream content)
        {
            var end = content.Length - Flush.Length;
            if (end < 0 || !content.GetBuffer().AsSpan((int)end, Flush.Length).SequenceEqual(Flush))
            {
                return;
            }

            var line = $"{session.Target.BaseCommit} .have\n";
            content.Position = end;
            content.Write(Encoding.ASCII.GetBytes((line.Length + Flush.Length).ToString("x4", CultureInfo.InvariantCulture) + line));
            content.Write(Flush);
        }
    }
}
