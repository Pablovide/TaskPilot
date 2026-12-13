using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Projects;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("Projects", "projects", t =>
            t.HasCheckConstraint("CK_Projects_NextTaskNumber", "\"NextTaskNumber\" >= 1"));
        builder.HasKey(p => p.Id);

        // DECISION (D5, ADR 0155): lists are ordered by this column; the collation keeps that order alphabetical.
        builder.ComplexProperty(p => p.Name, c =>
            c.Property(n => n.Value).HasColumnName("Name").HasMaxLength(ProjectName.MaxLength).IsRequired()
                .UseCollation(ModelConfigurationBuilderExtensions.AlphabeticalCollation));
        builder.ComplexProperty(p => p.Key, c =>
            c.Property(k => k.Value).HasColumnName("Key").HasMaxLength(ProjectKey.MaxLength).IsRequired());
        // DECISION: EF cannot index a complex-type property, so a required shadow property shares the column and carries the unique index.
        builder.Property<string>("KeyKey").IsRequired().HasColumnName("Key").HasMaxLength(ProjectKey.MaxLength);
        builder.HasIndex("KeyKey").IsUnique();

        builder.Property(p => p.Description).HasMaxLength(Project.DescriptionMaxLength).IsRequired();
        builder.Property(p => p.CreatedAt);
        builder.Property(p => p.Archived);
        builder.Property(p => p.NextTaskNumber);

        builder.HasMany(p => p.Accesses)
            .WithOne()
            .HasForeignKey("ProjectId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Accesses).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne(p => p.RepositoryLink)
            .WithOne()
            .HasForeignKey<RepositoryLink>("ProjectId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
    }
}
