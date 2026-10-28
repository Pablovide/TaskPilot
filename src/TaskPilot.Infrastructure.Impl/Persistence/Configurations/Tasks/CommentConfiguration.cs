using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> builder)
    {
        builder.ToTable("Comments", "tasks");
        builder.HasKey(c => c.Id);

        builder.HasOne<TaskItem>().WithMany(t => t.Comments)
            .HasForeignKey("TaskItemId").IsRequired().OnDelete(DeleteBehavior.Cascade);

        builder.HasActor(c => c.Author, "Author");
        builder.Property(c => c.Body);

        // ReplyTo is a plain column: same-task reply, deliberately without FK.
        builder.HasIndex(c => c.ReplyTo);
    }
}
