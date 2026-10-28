using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class CheckpointConfiguration : IEntityTypeConfiguration<Checkpoint>
{
    public void Configure(EntityTypeBuilder<Checkpoint> builder)
    {
        builder.ToTable("Checkpoints", "tasks");
        builder.HasKey(c => c.Id);

        builder.HasOne<TaskItem>().WithMany(t => t.Checkpoints)
            .HasForeignKey("TaskItemId").IsRequired().OnDelete(DeleteBehavior.Cascade);

        builder.HasActor(c => c.Author, "Author");
        builder.HasEnumCheck<Checkpoint, CheckpointKind>("Kind");
        builder.Property(c => c.Note).HasMaxLength(4000);
    }
}
