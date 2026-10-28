using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Projects;

public sealed class RepositoryLink : Entity<RepositoryLinkId>
{
    private RepositoryLink()
    {
        Url = null!;
        DefaultBranch = null!;
    }

    private RepositoryLink(RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential)
        : base(RepositoryLinkId.New())
    {
        Url = url;
        DefaultBranch = defaultBranch;
        Credential = credential;
    }

    public RepositoryUrl Url { get; private set; }

    public BranchName DefaultBranch { get; private set; }

    public EncryptedSecret? Credential { get; private set; }

    public DateTimeOffset? LastSyncedAt { get; private set; }

    internal static RepositoryLink Create(RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential) =>
        new(url, defaultBranch, credential);

    internal void Update(RepositoryUrl url, BranchName defaultBranch, EncryptedSecret? credential)
    {
        // DECISION: a different URL is a different repository, so the previous sync time no longer applies.
        if (url != Url)
        {
            LastSyncedAt = null;
        }

        Url = url;
        DefaultBranch = defaultBranch;
        Credential = credential;
    }

    internal void RecordSync(DateTimeOffset now) => LastSyncedAt = now;
}
