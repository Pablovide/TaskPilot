using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class TaskSummaryConfiguration : IEntityTypeConfiguration<TaskSummary>
{
    public void Configure(EntityTypeBuilder<TaskSummary> builder)
    {
        builder.ToTable("TaskSummaries", "tasks");
        builder.HasKey(s => s.Id);

        builder.HasOne<TaskItem>().WithMany(t => t.Summaries)
            .HasForeignKey("TaskItemId").IsRequired().OnDelete(DeleteBehavior.Cascade);

        builder.HasActor(s => s.Author, "Author");
        builder.Property(s => s.Body);
        builder.HasEnumCheck<TaskSummary, SummaryOutcome>("Outcome");
    }
}
