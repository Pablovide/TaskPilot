using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class AgentRunConfiguration : IEntityTypeConfiguration<AgentRun>
{
    public void Configure(EntityTypeBuilder<AgentRun> builder)
    {
        builder.ToTable("AgentRuns", "agents");
        builder.HasKey(r => r.Id);

        builder.Ignore(r => r.TotalStageExecutions);
        builder.Ignore(r => r.IsTerminal);

        builder.ComplexProperty(r => r.TokenUsage, usage =>
        {
            usage.Property(u => u.Input).HasColumnName("TokensIn");
            usage.Property(u => u.Output).HasColumnName("TokensOut");
        });
        builder.ComplexProperty(r => r.Limits, limits =>
        {
            limits.Property(l => l.MaxReviewCycles).HasColumnName("LimitsMaxReviewCycles");
            limits.Property(l => l.MaxTestCycles).HasColumnName("LimitsMaxTestCycles");
            limits.Property(l => l.MaxStageExecutions).HasColumnName("LimitsMaxStageExecutions");
            limits.Property(l => l.MaxAttempts).HasColumnName("LimitsMaxAttempts");
        });
        builder.Property(r => r.FailureReason).HasMaxLength(2000);

        builder.HasOne<TaskItem>().WithMany().HasForeignKey(r => r.TaskItemId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(r => new { r.TaskItemId, r.Status });

        builder.HasMany(r => r.Stages).WithOne().HasForeignKey("AgentRunId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Stages).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne(r => r.Proposal).WithOne().HasForeignKey<ChangeProposal>("AgentRunId").IsRequired().OnDelete(DeleteBehavior.Cascade);

        builder.HasEnumCheck<AgentRun, AgentRunKind>("Kind");
        builder.HasEnumCheck<AgentRun, AgentRunStatus>("Status");
        builder.HasEnumCheck<AgentRun, PipelineStage>("NextStage");
        builder.HasEnumCheck<AgentRun, EscalationKind>("EscalationKind");
        builder.ToTable(t => t.HasCheckConstraint("CK_AgentRuns_Attempt", "[Attempt] >= 0"));
    }
}
