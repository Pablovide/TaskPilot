using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Identity;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", "identity");
        builder.HasKey(u => u.Id);

        builder.ComplexProperty(u => u.Email, c =>
            c.Property(e => e.Value).HasColumnName("Email").HasMaxLength(Email.MaxLength).IsRequired());
        // DECISION: EF cannot index a complex-type property, so a required shadow property shares the column and carries the unique index.
        builder.Property<string>("EmailKey").IsRequired().HasColumnName("Email").HasMaxLength(Email.MaxLength);
        builder.HasIndex("EmailKey").IsUnique();

        // DECISION (D5, ADR 0155): lists are ordered by this column; the collation keeps that order alphabetical.
        builder.ComplexProperty(u => u.DisplayName, c =>
            c.Property(d => d.Value).HasColumnName("DisplayName").HasMaxLength(DisplayName.MaxLength).IsRequired()
                .UseCollation(ModelConfigurationBuilderExtensions.AlphabeticalCollation));
        builder.ComplexProperty(u => u.PasswordHash, c =>
            c.Property(p => p.Value).HasColumnName("PasswordHash").HasMaxLength(512).IsRequired());

        builder.Property(u => u.Role);
        builder.Property(u => u.IsActive);
        builder.Property(u => u.CreatedAt);

        builder.HasMany(u => u.RefreshTokens)
            .WithOne()
            .HasForeignKey("UserId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.RefreshTokens).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasEnumCheck<User, Role>("Role");
    }
}
