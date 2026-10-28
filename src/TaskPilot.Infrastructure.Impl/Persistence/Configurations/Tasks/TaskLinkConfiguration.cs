using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class TaskLinkConfiguration : IEntityTypeConfiguration<TaskLink>
{
    public void Configure(EntityTypeBuilder<TaskLink> builder)
    {
        builder.ToTable("TaskLinks", "tasks");
        builder.HasKey(l => l.Id);

        builder.HasOne<TaskItem>().WithMany(t => t.Links)
            .HasForeignKey("SourceTaskId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TaskItem>().WithMany()
            .HasForeignKey(l => l.TargetTaskId).OnDelete(DeleteBehavior.NoAction);

        builder.HasEnumCheck<TaskLink, LinkType>("LinkType");
        builder.HasIndex("SourceTaskId", nameof(TaskLink.TargetTaskId), nameof(TaskLink.LinkType)).IsUnique();
    }
}
