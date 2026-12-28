using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace TaskPilot.Api.Tests.Infrastructure.Git.Push;

/// <summary>The four requests of the smart HTTP protocol.</summary>
internal enum GitOperation
{
    FetchAdvertisement,
    Fetch,
    PushAdvertisement,
    Push,
    Other,
}

internal sealed record GitRequest(GitOperation Operation, string PathAndQuery, string? Authorization, byte[] Body);

/// <summary>
/// An HTTPS Git server on loopback for one test: Kestrel in front of <c>git http-backend</c>, one bare repository, a certificate
/// made in memory and Basic authentication with a fake token. Clients reach it through <see cref="CreateHandler"/>, the
/// <c>IGitHostConnections</c> seam of the clone store, under the public-looking address <see cref="Url"/>; the address filter
/// of the product is not involved and not changed.
/// </summary>
internal sealed class GitHttpServer : IAsyncDisposable
{
    public const string Host = "git.example.com";
    public const string Url = "https://" + Host + "/" + GitServerRepository.Name;
    public const string UserName = "x-access-token";
    public const string Token = "fake-push-token-0123456789";

    private readonly ConcurrentDictionary<GitOperation, Func<HttpContext, Task<bool>>> interceptors = new();
    private readonly ConcurrentDictionary<GitOperation, bool> lostAnswers = new();
    private readonly X509Certificate2 certificate = CreateCertificate();
    private readonly WebApplication app;

    private GitHttpServer()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Limits.MaxRequestBodySize = null;
            kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate));
        });
        app = builder.Build();
        app.Run(HandleAsync);
    }

    public GitServerRepository Repository { get; } = new();

    /// <summary>The loopback port, for the tests that connect without <see cref="CreateHandler"/>.</summary>
    public int Port => new Uri(app.Urls.Single()).Port;

    /// <summary>The certificate, which is its own authority, without its key.</summary>
    public string CertificatePem => certificate.ExportCertificatePem();

    /// <summary>Every request in order, refused ones included.</summary>
    public ConcurrentQueue<GitRequest> Requests { get; } = new();

    public static async Task<GitHttpServer> StartAsync()
    {
        var server = new GitHttpServer();
        await server.app.StartAsync();
        return server;
    }

    /// <summary>Connects any host name to this server and trusts its certificate only. Otherwise as the product's handler.</summary>
    public HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = async (_, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(IPAddress.Loopback, Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
        SslOptions = new SslClientAuthenticationOptions
        {
            RemoteCertificateValidationCallback = (_, presented, _, _) =>
                presented is not null && presented.GetRawCertData().AsSpan().SequenceEqual(certificate.RawData),
        },
    };

    /// <summary>Answers an operation with a status, after authentication, instead of running it.</summary>
    public void Refuse(GitOperation operation, HttpStatusCode status, string? location = null) =>
        interceptors[operation] = context =>
        {
            context.Response.StatusCode = (int)status;
            if (location is not null)
            {
                context.Response.Headers.Location = location;
            }

            return Task.FromResult(true);
        };

    /// <summary>Waits before an operation runs, or until the client goes away.</summary>
    public void Delay(GitOperation operation, TimeSpan delay) =>
        interceptors[operation] = async context =>
        {
            await Task.Delay(delay, context.RequestAborted);
            return false;
        };

    /// <summary>
    /// Runs something once before an operation. On <see cref="GitOperation.Push"/> it runs between the advertisement and the
    /// push, so moving a branch in it is a lost race.
    /// </summary>
    public void Before(GitOperation operation, Action action) =>
        interceptors[operation] = _ =>
        {
            interceptors.TryRemove(operation, out var _);
            action();
            return Task.FromResult(false);
        };

    /// <summary>Answers an operation itself when it returns true; otherwise the operation runs.</summary>
    public void Intercept(GitOperation operation, Func<HttpContext, Task<bool>> answer) => interceptors[operation] = answer;

    /// <summary>Runs the next operation of this kind completely and then drops the connection instead of answering.</summary>
    public void LoseAnswer(GitOperation operation) => lostAnswers[operation] = true;

    /// <summary>Forgets what <see cref="Refuse"/>, <see cref="Delay"/> or <see cref="Before"/> set for an operation.</summary>
    public void Reset(GitOperation operation) => interceptors.TryRemove(operation, out _);

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
        certificate.Dispose();
        Repository.Dispose();
    }

    private async Task HandleAsync(HttpContext context)
    {
        try
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            var authorization = context.Request.Headers.Authorization.ToString();
            var operation = OperationOf(context.Request);
            Requests.Enqueue(new GitRequest(
                operation,
                context.Request.Path + context.Request.QueryString.ToString(),
                authorization.Length == 0 ? null : authorization,
                body.ToArray()));

            var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(UserName + ":" + Token));
            if (authorization != expected)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Basic realm=\"git\"";
                return;
            }

            if (interceptors.TryGetValue(operation, out var intercept) && await intercept(context))
            {
                return;
            }

            await RunBackendAsync(context, body.ToArray(), lostAnswers.TryRemove(operation, out _));
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client gave up: that is what the test asked for.
        }
    }

    private static GitOperation OperationOf(HttpRequest request)
    {
        var path = request.Path.Value ?? string.Empty;
        return path.EndsWith("/info/refs", StringComparison.Ordinal)
            ? request.Query["service"].ToString() switch
            {
                "git-upload-pack" => GitOperation.FetchAdvertisement,
                "git-receive-pack" => GitOperation.PushAdvertisement,
                _ => GitOperation.Other,
            }
            : path.EndsWith("/git-upload-pack", StringComparison.Ordinal) ? GitOperation.Fetch
            : path.EndsWith("/git-receive-pack", StringComparison.Ordinal) ? GitOperation.Push
            : GitOperation.Other;
    }

    /// <summary>One CGI exchange with <c>git http-backend</c>.</summary>
    private async Task RunBackendAsync(HttpContext context, byte[] body, bool loseAnswer)
    {
        var start = Repository.StartInfo("http-backend");
        start.Environment["GIT_PROJECT_ROOT"] = Repository.Root;
        start.Environment["GIT_HTTP_EXPORT_ALL"] = "1";
        start.Environment["REQUEST_METHOD"] = context.Request.Method;
        start.Environment["PATH_INFO"] = context.Request.Path;
        start.Environment["QUERY_STRING"] = context.Request.QueryString.ToString().TrimStart('?');
        start.Environment["CONTENT_TYPE"] = context.Request.ContentType ?? string.Empty;
        start.Environment["CONTENT_LENGTH"] = body.Length.ToString(CultureInfo.InvariantCulture);
        start.Environment["REMOTE_USER"] = UserName;
        start.Environment["REMOTE_ADDR"] = "127.0.0.1";
        if (context.Request.Headers["Git-Protocol"].ToString() is { Length: > 0 } protocol)
        {
            start.Environment["GIT_PROTOCOL"] = protocol;
        }

        using var process = Process.Start(start)!;
        using var answer = new MemoryStream();
        var output = process.StandardOutput.BaseStream.CopyToAsync(answer);
        var error = process.StandardError.ReadToEndAsync();
        try
        {
            await process.StandardInput.BaseStream.WriteAsync(body);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // It answered without reading the request.
        }

        await Task.WhenAll(output, error);
        await process.WaitForExitAsync();

        if (loseAnswer)
        {
            context.Abort();
            return;
        }

        var bytes = answer.ToArray();
        var headerEnd = bytes.AsSpan().IndexOf("\r\n\r\n"u8);
        if (headerEnd < 0)
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsync(await error);
            return;
        }

        foreach (var line in Encoding.ASCII.GetString(bytes, 0, headerEnd).Split("\r\n"))
        {
            var separator = line.IndexOf(':', StringComparison.Ordinal);
            var (name, value) = (line[..separator], line[(separator + 1)..].Trim());
            if (name.Equals("Status", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = int.Parse(value.Split(' ')[0], CultureInfo.InvariantCulture);
            }
            else
            {
                context.Response.Headers[name] = value;
            }
        }

        await context.Response.Body.WriteAsync(bytes.AsMemory(headerEnd + 4));
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + Host, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(Host);
        request.CertificateExtensions.Add(names.Build());
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // SChannel cannot use the ephemeral key of a created certificate; one loaded from PKCS#12 works everywhere.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
    }
}
