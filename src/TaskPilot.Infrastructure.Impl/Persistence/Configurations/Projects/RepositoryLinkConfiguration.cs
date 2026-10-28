using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Projects;

internal sealed class RepositoryLinkConfiguration : IEntityTypeConfiguration<RepositoryLink>
{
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
        builder.Property(l => l.LastSyncedAt);

        builder.Property<ProjectId>("ProjectId");
        builder.HasIndex("ProjectId").IsUnique();
    }
}
