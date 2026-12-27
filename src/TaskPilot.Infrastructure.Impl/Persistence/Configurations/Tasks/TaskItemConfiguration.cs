using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.ToTable("TaskItems", "tasks");
        builder.HasKey(t => t.Id);

        builder.HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId).OnDelete(DeleteBehavior.NoAction);

        builder.Property(t => t.Number).HasColumnName("Number");
        builder.Property(t => t.Title).HasMaxLength(200);
        builder.Property(t => t.Description);
        builder.Property(t => t.Position).HasPrecision(28, 10);

        builder.ComplexProperty(t => t.WorkingBranch, c =>
        {
            c.IsRequired(false);
            c.Property(b => b!.Value).HasColumnName("WorkingBranch").HasMaxLength(BranchName.MaxLength);
        });

        builder.ComplexProperty(t => t.Blocked, c =>
        {
            c.IsRequired(false);
            c.Property(b => b!.Text).HasColumnName("BlockedText").HasMaxLength(1000);
            c.Property(b => b!.At).HasColumnName("BlockedAt");
            c.Property(b => b!.SetByAgent).HasColumnName("BlockedByAgent");
        });

        builder.HasActor(t => t.Reporter, "Reporter");
        builder.HasActor(t => t.Assignee, "Assignee", required: false);
        builder.HasEnumCheck<TaskItem, TaskStatus>("Status");
        builder.HasScoreCheck("Score");
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_TaskItems_Blocked",
            "(\"BlockedText\" IS NULL AND \"BlockedAt\" IS NULL) OR (\"BlockedText\" IS NOT NULL AND \"BlockedAt\" IS NOT NULL)"));

        builder.HasIndex(t => new { t.ProjectId, t.Status, t.Position });
        builder.HasIndex(t => new { t.ProjectId, t.Number }).IsUnique();

        builder.Navigation(t => t.Comments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Attachments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Links).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Reassignments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Checkpoints).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(t => t.Summaries).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
