using System.Text.RegularExpressions;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Projects;

/// <summary>
/// The syntax of a repository address (3.5b G2): an absolute https URL with a host and no user information, query or fragment.
/// Which hosts are allowed is not decided here but by <c>IRepositoryUrlPolicy</c>, so trailing-dot and IP-literal hosts pass.
/// </summary>
public sealed partial record RepositoryUrl
{
    private RepositoryUrl(Uri value)
    {
        Value = value;
    }

    public Uri Value { get; }

    public static Result<RepositoryUrl> Create(string? value)
    {
        // DECISION: the ':' test keeps the answer the same on every OS (on Unix "/srv/repo" would parse as a file URI).
        if (value is null || !value.Contains(':', StringComparison.Ordinal))
        {
            return Result.Failure<RepositoryUrl>(ProjectErrors.RepositoryUrlInvalid);
        }

        // An scp-like address (git@host:org/repo.git) is ssh transport written without a scheme.
        if (ScpLikeAddress().IsMatch(value))
        {
            return Result.Failure<RepositoryUrl>(ProjectErrors.RepositoryUrlSchemeNotAllowed);
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return Result.Failure<RepositoryUrl>(ProjectErrors.RepositoryUrlInvalid);
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            return Result.Failure<RepositoryUrl>(ProjectErrors.RepositoryUrlSchemeNotAllowed);
        }

        // DECISION (3.5b): user information, a query and a fragment are refused as Projects.RepositoryUrlInvalid (no new code).
        // User information would put a credential in the URL; it is looked for in the typed text too, because Uri reports an
        // empty one ("https://@host") as absent. Rejected: stripping them silently, which would store another URL than typed.
        return string.IsNullOrEmpty(uri.Host)
            || uri.UserInfo.Length > 0
            || AuthorityWithUserInfo().IsMatch(value)
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
                ? Result.Failure<RepositoryUrl>(ProjectErrors.RepositoryUrlInvalid)
                : Result.Success(new RepositoryUrl(uri));
    }

    /// <summary>True when both addresses name the same server: the same host (IDN form, any case) and effective port.</summary>
    public bool HasSameAuthority(RepositoryUrl other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Value.Port == other.Value.Port
            && string.Equals(Value.IdnHost, other.Value.IdnHost, StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() => Value.ToString();

    [GeneratedRegex(@"^\s*[A-Za-z0-9._-]+@[A-Za-z0-9._\[\]-]+:")]
    private static partial Regex ScpLikeAddress();

    [GeneratedRegex(@"^\s*[A-Za-z]+:[/\\]*[^/\\?#]*@")]
    private static partial Regex AuthorityWithUserInfo();
}
