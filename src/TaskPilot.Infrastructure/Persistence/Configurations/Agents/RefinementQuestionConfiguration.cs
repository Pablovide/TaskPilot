using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class RefinementQuestionConfiguration : IEntityTypeConfiguration<RefinementQuestion>
{
    public void Configure(EntityTypeBuilder<RefinementQuestion> builder)
    {
        builder.ToTable("RefinementQuestions", "agents");
        builder.HasKey(q => q.Id);

        builder.Property(q => q.Text).HasMaxLength(2000);

        builder.HasOne<Comment>().WithMany().HasForeignKey(q => q.QuestionCommentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Comment>().WithMany().HasForeignKey(q => q.AnswerCommentId).OnDelete(DeleteBehavior.NoAction);

        builder.Property<RefinementRoundId>("RefinementRoundId");
        builder.HasIndex("RefinementRoundId");
        builder.HasIndex(q => q.QuestionCommentId);
        builder.HasIndex(q => q.AnswerCommentId);
    }
}
