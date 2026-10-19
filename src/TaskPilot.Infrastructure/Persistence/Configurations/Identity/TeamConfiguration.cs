using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Identity.Teams;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Identity;

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("Teams", "identity");
        builder.HasKey(t => t.Id);

        builder.ComplexProperty(t => t.Name, c =>
            c.Property(n => n.Value).HasColumnName("Name").HasMaxLength(TeamName.MaxLength).IsRequired());
        // DECISION: EF cannot index a complex-type property, so a required shadow property shares the column and carries the unique index.
        builder.Property<string>("NameKey").IsRequired().HasColumnName("Name").HasMaxLength(TeamName.MaxLength);
        builder.HasIndex("NameKey").IsUnique();

        builder.HasMany(t => t.Members)
            .WithOne()
            .HasForeignKey("TeamId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
