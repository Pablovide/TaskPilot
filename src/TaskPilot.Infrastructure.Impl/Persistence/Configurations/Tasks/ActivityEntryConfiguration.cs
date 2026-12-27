using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    public void Configure(EntityTypeBuilder<ActivityEntry> builder)
    {
        builder.ToTable("ActivityEntries", "tasks");
        builder.HasKey(e => e.Id);

        builder.HasOne<TaskItem>().WithMany().HasForeignKey(e => e.TaskItemId).OnDelete(DeleteBehavior.NoAction);

        builder.HasActor(e => e.Actor, "Actor");
        builder.HasEnumCheck<ActivityEntry, ActivityType>("Type");
        builder.Property(e => e.Data);

        builder.ComplexProperty(e => e.TokenUsage, c =>
        {
            c.IsRequired(false);
            c.Property(u => u!.Input).HasColumnName("TokensIn");
            c.Property(u => u!.Output).HasColumnName("TokensOut");
        });
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_ActivityEntries_Tokens",
            "(\"TokensIn\" IS NULL AND \"TokensOut\" IS NULL) OR (\"TokensIn\" IS NOT NULL AND \"TokensOut\" IS NOT NULL)"));

        builder.Property(e => e.Model).HasMaxLength(ActivityEntry.ModelMaxLength);
        builder.Property(e => e.EstimatedCostUsd).HasPrecision(18, 6);
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_ActivityEntries_EstimatedCostUsd",
            "\"EstimatedCostUsd\" IS NULL OR \"EstimatedCostUsd\" >= 0"));

        builder.HasIndex(e => new { e.TaskItemId, e.OccurredAt }).IsDescending(false, true);
    }
}
