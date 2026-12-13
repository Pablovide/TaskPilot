using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TaskPilot.Domain.Common.Ids;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Api.Tests.Infrastructure;

/// <summary>The 3.5b mapping of RepositoryLink and RepositoryBranches, checked on the model and change tracker (no database).</summary>
public sealed class RepositoryLinkMappingTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    private static TaskPilotDbContext Context() => new(new DbContextOptionsBuilder<TaskPilotDbContext>()
        .UseNpgsql("Host=unused;Database=unused")
        .Options);

    private static RepositoryBranch Remote(string name, char head) => new(
        BranchName.Create(name).Value, CommitSha.Create(new string(head, CommitSha.Length)).Value, Now);

    [Fact]
    public void TheSchemaHasTheSyncColumnsAndTheBranchTable()
    {
        using var context = Context();

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("\"SyncStatus\" smallint NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("CK_RepositoryLinks_SyncStatus", script, StringComparison.Ordinal);
        Assert.Contains("\"LastSyncError\" character varying(500),", script, StringComparison.Ordinal);
        Assert.Contains("\"HeadCommit\" character varying(40),", script, StringComparison.Ordinal);
        Assert.Contains("\"RepositorySizeBytes\" bigint,", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE projects.\"RepositoryBranches\"", script, StringComparison.Ordinal);
        Assert.Contains("\"Name\" character varying(255) COLLATE \"C\" NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("PRIMARY KEY (\"RepositoryLinkId\", \"Name\")", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLinkHasItsOwnRowVersionAndKeepsWhenItsSyncStateBegan()
    {
        using var context = Context();
        var link = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(RepositoryLink))!;

        var version = link.FindProperty("Version")!;

        Assert.True(version.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, version.ValueGenerated);
        Assert.Equal("xmin", version.GetColumnName());
        Assert.Equal("xid", version.GetColumnType());
        Assert.NotNull(link.FindProperty(nameof(RepositoryLink.SyncStateChangedAt)));
    }

    [Fact]
    public void BranchesBelongToTheLinkAndAreDeletedWithIt()
    {
        using var context = Context();
        var model = context.GetService<IDesignTimeModel>().Model;

        var ownership = model.GetEntityTypes().Single(t => t.ClrType == typeof(RepositoryBranch)).FindOwnership()!;

        Assert.Equal(typeof(RepositoryLink), ownership.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Cascade, ownership.DeleteBehavior);
    }

    [Fact]
    public void ReplacingTheSnapshotTracksUnchangedChangedAddedAndRemovedBranches()
    {
        using var context = Context();
        var project = Project.Create(
            ProjectName.Create("TaskPilot").Value, ProjectKey.Create("TP").Value, null, false, Now).Value;
        project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value, null, Role.Admin, []);
        var linkId = project.RepositoryLink!.Id;
        Sync(project, Remote("main", 'a'), Remote("moved", 'b'), Remote("gone", 'c'));
        context.Attach(project);

        // "moved" keeps its key with a new head: the old and new instance must not collide in the tracker.
        Sync(project, Remote("main", 'a'), Remote("moved", 'd'), Remote("new", 'e'));
        context.ChangeTracker.DetectChanges();

        var states = context.ChangeTracker.Entries<RepositoryBranch>()
            .Select(entry => $"{entry.Entity.Name.Value}@{entry.Entity.HeadCommit.Value[0]}:{entry.State}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(["gone@c:Deleted", "main@a:Unchanged", "moved@b:Deleted", "moved@d:Added", "new@e:Added"], states);

        void Sync(Project target, params RepositoryBranch[] branches)
        {
            target.MarkSyncStarted(linkId, Now);
            target.RecordSyncSucceeded(linkId, branches[0].HeadCommit, 1, branches, Now);
        }
    }
}
