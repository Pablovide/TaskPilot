using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Projects;

internal sealed class ProjectAccessConfiguration : IEntityTypeConfiguration<ProjectAccess>
{
    public void Configure(EntityTypeBuilder<ProjectAccess> builder)
    {
        builder.ToTable("ProjectAccess", "projects");

        // DECISION: the entity Id is the granted TeamId, so the key is (ProjectId, TeamId) and doubles as the unique pair.
        builder.Property<ProjectId>("ProjectId");
        builder.Property(a => a.Id).HasColumnName("TeamId");
        builder.HasKey("ProjectId", nameof(ProjectAccess.Id));

        builder.Property(a => a.GrantedBy);
        builder.Property(a => a.GrantedAt);

        builder.HasOne<Team>().WithMany().HasForeignKey(a => a.Id).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.GrantedBy).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(a => a.Id);
        builder.HasIndex(a => a.GrantedBy);
    }
}
