using System.Globalization;
using Microsoft.EntityFrameworkCore;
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

        builder.Property(c => c.Model).HasMaxLength(200);
        builder.Property(c => c.Endpoint).HasMaxLength(2048);
        builder.ComplexProperty(c => c.ApiKey, secret =>
        {
            secret.IsRequired(false);
            secret.Property(s => s.Ciphertext).HasColumnName("ApiKeyCiphertext").HasMaxLength(4000);
        });

        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UpdatedBy).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(c => c.UpdatedBy);

        var singletonId = AiProviderConfigId.Instance.Value.ToString(null, CultureInfo.InvariantCulture);
        builder.ToTable(t => t.HasCheckConstraint("CK_AiProviderConfigs_Singleton", $"[Id] = '{singletonId}'"));
        builder.ToTable(t => t.HasCheckConstraint("CK_AiProviderConfigs_MaxTokensPerRun", "[MaxTokensPerRun] > 0"));
        builder.HasEnumCheck<AiProviderConfig, ProviderKind>("Kind");
    }
}
