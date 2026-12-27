using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Projects;

internal sealed class RepositoryLinkConfiguration : IEntityTypeConfiguration<RepositoryLink>
{
    private const string RepositoryLinkKey = "RepositoryLinkId";
    private const string BranchNameCollation = "C";

    public void Configure(EntityTypeBuilder<RepositoryLink> builder)
    {
        builder.ToTable("RepositoryLinks", "projects");
        builder.HasKey(l => l.Id);

        builder.ComplexProperty(l => l.Url, c =>
            c.Property(u => u.Value).HasColumnName("Url").HasMaxLength(2048).IsRequired());
        builder.ComplexProperty(l => l.DefaultBranch, c =>
            c.Property(b => b.Value).HasColumnName("DefaultBranch").HasMaxLength(BranchName.MaxLength).IsRequired());
        builder.ComplexProperty(l => l.Credential, c =>
        {
            c.IsRequired(false);
            c.Property(s => s.Ciphertext).HasColumnName("CredentialCiphertext").HasMaxLength(4000);
        });
        // ADR 0164: false for every link from before the column.
        builder.Property(l => l.AllowAgentPush).HasDefaultValue(false);
        builder.Property(l => l.LastSyncedAt);
        builder.Property(l => l.SyncStatus);
        builder.HasEnumCheck<RepositoryLink, SyncStatus>(nameof(RepositoryLink.SyncStatus));
        builder.Property(l => l.LastSyncError).HasMaxLength(RepositoryLink.LastSyncErrorMaxLength);
        // A converter, not a complex type: the column is optional and EF applies a converter only to non-null values.
        builder.Property(l => l.HeadCommit)
            .HasConversion(sha => sha!.Value, value => CommitSha.Create(value).Value)
            .HasMaxLength(CommitSha.Length);
        // SA-2: null for every link from before the column, until its next sync.
        builder.Property(l => l.RemoteDefaultBranch)
            .HasConversion(name => name!.Value, value => BranchName.Create(value).Value)
            .HasMaxLength(BranchName.MaxLength);
        builder.Property(l => l.RepositorySizeBytes);
        builder.Property(l => l.SyncStateChangedAt);
        // DECISION (review 1 R1-05, ADR 0103): the link has its own version (xmin, ADR 0154), because a change to it does not bump the
        // project's. The Api and the Worker both write it.
        builder.Property<uint>(AggregateRootConvention.VersionPropertyName).IsRowVersion();
        builder.Ignore(l => l.HasSuccessfulSync);

        // Owned, so every load of the link brings the snapshot with it: replacing it on a sync then deletes the old rows too.
        builder.OwnsMany(l => l.Branches, branches =>
        {
            branches.ToTable("RepositoryBranches", "projects");
            branches.WithOwner().HasForeignKey(RepositoryLinkKey);
            branches.Property<RepositoryLinkId>(RepositoryLinkKey);
            // DECISION (3.5b, ADR 0103): git branch names are case-sensitive ("Fix" and "fix" can both exist), so the column
            // has the byte-order "C" collation: equality and order never depend on the locale of the database.
            branches.Property(b => b.Name)
                .HasConversion(name => name.Value, value => BranchName.Create(value).Value)
                .HasMaxLength(BranchName.MaxLength)
                .UseCollation(BranchNameCollation);
            branches.Property(b => b.HeadCommit)
                .HasConversion(sha => sha.Value, value => CommitSha.Create(value).Value)
                .HasMaxLength(CommitSha.Length)
                .IsRequired();
            branches.Property(b => b.LastCommitAt);
            // The primary key is the unique (RepositoryLinkId, Name) pair of C7.
            branches.HasKey(RepositoryLinkKey, nameof(RepositoryBranch.Name));
        });
        builder.Navigation(l => l.Branches).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property<ProjectId>("ProjectId");
        builder.HasIndex("ProjectId").IsUnique();
    }
}
