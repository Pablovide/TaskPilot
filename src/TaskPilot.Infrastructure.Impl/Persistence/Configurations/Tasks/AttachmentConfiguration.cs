using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Tasks;

internal sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("Attachments", "tasks", t => t.HasCheckConstraint("CK_Attachments_SizeBytes", "\"SizeBytes\" > 0"));
        builder.HasKey(a => a.Id);

        builder.HasOne<TaskItem>().WithMany(t => t.Attachments)
            .HasForeignKey("TaskItemId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UploadedBy).OnDelete(DeleteBehavior.NoAction);

        builder.Property(a => a.FileName).HasMaxLength(255);
        builder.Property(a => a.ContentType).HasMaxLength(255);
        builder.Property(a => a.StorageKey).HasMaxLength(1024);
    }
}
