using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Identity;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens", "identity");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.TokenHash).HasMaxLength(256).IsRequired();
        builder.Property(t => t.ExpiresAt);
        builder.Property(t => t.RevokedAt);

        // DECISION: ReplacedBy is a plain column without FK (same-aggregate reference, schema.md decision 4).
        builder.Property(t => t.ReplacedBy);

        builder.Property<UserId>("UserId");
        builder.HasIndex("UserId");
        builder.HasIndex(t => t.TokenHash);
    }
}
