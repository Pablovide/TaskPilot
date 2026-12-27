using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The number and web address of a pull request (G7). The address is https and on the host of the linked repository, so a URL that
/// a response made up is never stored or shown.
/// </summary>
public sealed record PullRequestReference
{
    public const int UrlMaxLength = 2048;

    private PullRequestReference(int number, Uri url)
    {
        Number = number;
        Url = url;
    }

    public int Number { get; }

    public Uri Url { get; }

    public static Result<PullRequestReference> Create(int number, string? url, RepositoryUrl repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        // RepositoryUrl holds the rules (https, no user information, query or fragment); a pull request address needs none of them.
        var address = RepositoryUrl.Create(url);
        return number >= 1
            && address.IsSuccess
            && address.Value.Value.AbsoluteUri.Length <= UrlMaxLength
            && address.Value.HasSameAuthority(repository)
                ? Result.Success(new PullRequestReference(number, address.Value.Value))
                : Result.Failure<PullRequestReference>(AgentErrors.PullRequestReferenceInvalid);
    }
}
