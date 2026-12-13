using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class AiProviderConfigConfiguration : IEntityTypeConfiguration<AiProviderConfig>
{
    public void Configure(EntityTypeBuilder<AiProviderConfig> builder)
    {
        builder.ToTable("AiProviderConfigs", "agents");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Model).HasMaxLength(AiProviderConfig.ModelMaxLength);
        builder.Property(c => c.CredentialKind).HasConversion<int>();
        builder.Property(c => c.MaxUsdPerCall).HasPrecision(18, 6);
        // The text as typed is stored: the default Uri converter uses ToString(), which unescapes. The comparer is ordinal on that text
        // too, because Uri equality ignores differences (host case, escaping) that still have to be saved.
        builder.Property(c => c.Endpoint)
            .HasMaxLength(2048)
            .HasConversion(
                uri => uri!.OriginalString,
                text => new Uri(text, UriKind.RelativeOrAbsolute),
                new ValueComparer<Uri?>(
                    (left, right) => string.Equals(
                        left == null ? null : left.OriginalString, right == null ? null : right.OriginalString, StringComparison.Ordinal),
                    uri => uri == null ? 0 : StringComparer.Ordinal.GetHashCode(uri.OriginalString),
                    uri => uri));
        builder.ComplexProperty(c => c.ApiKey, secret =>
        {
            secret.IsRequired(false);
            secret.Property(s => s.Ciphertext).HasColumnName("ApiKeyCiphertext").HasMaxLength(4000);
        });

        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UpdatedBy).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(c => c.UpdatedBy);

        var singletonId = AiProviderConfigId.Instance.Value.ToString(null, CultureInfo.InvariantCulture);
        builder.ToTable(t => t.HasCheckConstraint("CK_AiProviderConfigs_Singleton", $"\"Id\" = '{singletonId}'"));
        builder.ToTable(t => t.HasCheckConstraint("CK_AiProviderConfigs_MaxTokensPerRun", "\"MaxTokensPerRun\" > 0"));
        builder.HasEnumCheck<AiProviderConfig, ProviderKind>("Kind");
        builder.HasEnumCheck<AiProviderConfig, CredentialKind>("CredentialKind");
    }
}
