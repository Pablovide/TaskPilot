using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Identity;

internal sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> builder)
    {
        builder.ToTable("TeamMembers", "identity");

        // DECISION: the entity Id is the member's UserId, so the key is (TeamId, UserId) and doubles as the unique pair.
        builder.Property<TeamId>("TeamId");
        builder.Property(m => m.Id).HasColumnName("UserId");
        builder.HasKey("TeamId", nameof(TeamMember.Id));

        builder.Property(m => m.JoinedAt);

        builder.HasOne<User>().WithMany().HasForeignKey(m => m.Id).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(m => m.Id);
    }
}
