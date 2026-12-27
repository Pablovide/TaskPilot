using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Identity;

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("Teams", "identity");
        builder.HasKey(t => t.Id);

        // DECISION (D5, ADR 0155): "Core" and "core" are one team name, for the unique index and for ExistsByNameAsync. The collation
        // keeps that in the column. Lower-casing in TeamName would change the names people see, and an index on lower("Name") cannot
        // be modelled by EF (hand-written SQL) and would need every query on the name to repeat lower().
        builder.ComplexProperty(t => t.Name, c =>
            c.Property(n => n.Value).HasColumnName("Name").HasMaxLength(TeamName.MaxLength).IsRequired()
                .UseCollation(ModelConfigurationBuilderExtensions.CaseInsensitiveCollation));
        // DECISION: EF cannot index a complex-type property, so a required shadow property shares the column and carries the unique index.
        builder.Property<string>("NameKey").IsRequired().HasColumnName("Name").HasMaxLength(TeamName.MaxLength)
            .UseCollation(ModelConfigurationBuilderExtensions.CaseInsensitiveCollation);
        builder.HasIndex("NameKey").IsUnique();

        builder.HasMany(t => t.Members)
            .WithOne()
            .HasForeignKey("TeamId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
