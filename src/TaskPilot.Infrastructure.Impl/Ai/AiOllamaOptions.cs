namespace TaskPilot.Infrastructure.Ai;

/// <summary>Timeouts of the Ollama provider (<c>Ai__Ollama__*</c>, ADR 0098). CPU inference is slow, so the request timeout is generous and the connect timeout short.</summary>
public sealed class AiOllamaOptions
{
    public const string SectionName = "Ai:Ollama";

    public const int DefaultRequestTimeoutSeconds = 300;

    public const int DefaultConnectTimeoutSeconds = 5;

    /// <summary>Whole-call cap enforced by the per-call linked cancellation token (not by <c>HttpClient.Timeout</c>, which stays infinite).</summary>
    public int RequestTimeoutSeconds { get; set; } = DefaultRequestTimeoutSeconds;

    /// <summary>TCP connect timeout of the <c>SocketsHttpHandler</c>, so a dead host fails fast.</summary>
    public int ConnectTimeoutSeconds { get; set; } = DefaultConnectTimeoutSeconds;

    public TimeSpan RequestTimeout =>
        TimeSpan.FromSeconds(RequestTimeoutSeconds > 0 ? RequestTimeoutSeconds : DefaultRequestTimeoutSeconds);

    public TimeSpan ConnectTimeout =>
        TimeSpan.FromSeconds(ConnectTimeoutSeconds > 0 ? ConnectTimeoutSeconds : DefaultConnectTimeoutSeconds);
}
