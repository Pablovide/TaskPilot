using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class ReassignmentConfiguration : IEntityTypeConfiguration<Reassignment>
{
    public void Configure(EntityTypeBuilder<Reassignment> builder)
    {
        builder.ToTable("Reassignments", "tasks");
        builder.HasKey(r => r.Id);

        builder.HasOne<TaskItem>().WithMany(t => t.Reassignments)
            .HasForeignKey("TaskItemId").IsRequired().OnDelete(DeleteBehavior.Cascade);

        builder.HasActor(r => r.From, "From");
        builder.HasActor(r => r.To, "To");
        builder.HasActor(r => r.By, "By");
        builder.Property(r => r.ContextNote).HasMaxLength(4000);
        builder.Property(r => r.Instruction).HasMaxLength(4000);
        builder.ComplexProperty(r => r.Branch, c => c.Property(b => b.Value).HasColumnName("Branch").HasMaxLength(BranchName.MaxLength));
    }
}
