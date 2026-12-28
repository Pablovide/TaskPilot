using LibGit2Sharp;

namespace TaskPilot.Infrastructure.Git.Push;

/// <summary>
/// A temporary bare repository that borrows the objects of a clone (ADR 0165). New objects are written here and the push
/// starts here, so the shared clone is only read. The caller keeps the clone in place while the workspace exists.
/// </summary>
internal sealed class PushWorkspace : IDisposable
{
    public const string RemoteName = "delivery";

    private readonly string path;

    private PushWorkspace(string path)
    {
        this.path = path;
        Repository = new Repository(path);
    }

    public Repository Repository { get; }

    /// <param name="path">The folder to create; it is deleted with the workspace.</param>
    /// <param name="clonePath">The current or the previous clone, whichever has the base commit; null to only read a head.</param>
    public static PushWorkspace Create(string path, string? clonePath)
    {
        GitRuntime.Initialize();
        try
        {
            LibGit2Sharp.Repository.Init(path, isBare: true);
            CloneDirectory.Delete(Path.Combine(path, "hooks"));
            if (clonePath is not null)
            {
                Borrow(path, clonePath);
            }

            var workspace = new PushWorkspace(path);
            // Only selects the transport; the session has the address.
            workspace.Repository.Network.Remotes.Add(RemoteName, PinnedPushSubtransport.Scheme + "://" + RemoteName);
            return workspace;
        }
        catch
        {
            CloneDirectory.Delete(path);
            throw;
        }
    }

    private static void Borrow(string path, string clonePath)
    {
        File.WriteAllText(
            Path.Combine(path, "objects", "info", "alternates"),
            Path.GetFullPath(Path.Combine(clonePath, "objects")).Replace('\\', '/') + "\n");

        // Without it libgit2 looks for the parents of the base commit, which a depth-1 clone does not have.
        var shallow = Path.Combine(clonePath, "shallow");
        if (File.Exists(shallow))
        {
            File.Copy(shallow, Path.Combine(path, "shallow"));
        }
    }

    public void Dispose()
    {
        Repository.Dispose();
        CloneDirectory.Delete(path);
    }
}
