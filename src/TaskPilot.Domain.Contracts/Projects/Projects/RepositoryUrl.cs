using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Projects;

public sealed record RepositoryUrl
{
    private static readonly string[] AllowedSchemes = [Uri.UriSchemeHttps, Uri.UriSchemeHttp, "ssh", "git"];

    private RepositoryUrl(Uri value)
    {
        Value = value;
    }

    public Uri Value { get; }

    // DECISION: scp-like addresses (git@host:org/repo.git) are not absolute URIs and are rejected.
    public static Result<RepositoryUrl> Create(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && AllowedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(uri.Host)
            ? Result.Success(new RepositoryUrl(uri))
            : Result.Failure<RepositoryUrl>(ProjectErrors.RepositoryUrlInvalid);

    public override string ToString() => Value.ToString();
}
