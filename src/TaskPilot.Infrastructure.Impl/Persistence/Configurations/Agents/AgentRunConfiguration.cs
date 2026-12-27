using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class AgentRunConfiguration : IEntityTypeConfiguration<AgentRun>
{
    /// <summary>The filtered unique index whose violation means "the task already has an active run" (C13).</summary>
    public const string ActiveRunPerTaskIndex = "UX_AgentRuns_TaskItemId_Active";

    public void Configure(EntityTypeBuilder<AgentRun> builder)
    {
        builder.ToTable("AgentRuns", "agents");
        builder.HasKey(r => r.Id);

        builder.Ignore(r => r.TotalStageExecutions);
        builder.Ignore(r => r.IsTerminal);
        builder.Ignore(r => r.IsActive);
        builder.Ignore(r => r.IsCancellationRequested);
        builder.Ignore(r => r.Duration);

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

            // C3: stored as int; Minimal = 0, so the migration's default for existing rows reads as Minimal.
            limits.Property(l => l.Profile).HasColumnName("Limits_Profile");
        });
        builder.Property(r => r.ReportedCostUsd).HasPrecision(18, 6);
        builder.Property(r => r.FailureReason).HasMaxLength(2000);
        builder.Property(r => r.FailureDetail).HasMaxLength(AgentRun.FailureDetailMaxLength);

        // ADR 0138: Normal = 0, so existing rows read as normal runs. RetryOf has no foreign key: it is history, not a relation.
        builder.Property(r => r.Trigger).HasConversion<int>().HasDefaultValue(AgentRunTrigger.Normal);
        builder.Property(r => r.RetryOf);
        builder.Property(r => r.Model).HasMaxLength(AgentRun.ModelMaxLength);
        builder.Property(r => r.PromptTemplate).HasMaxLength(AgentRun.PromptTemplateMaxLength);
        builder.Property(r => r.BaseCommit).HasMaxLength(AgentRun.BaseCommitLength).IsFixedLength().IsUnicode(false);
        builder.ComplexProperty(r => r.Branch, c =>
        {
            c.IsRequired(false);
            c.Property(b => b!.Value).HasColumnName("Branch").HasMaxLength(BranchName.MaxLength);
        });

        builder.HasOne<TaskItem>().WithMany().HasForeignKey(r => r.TaskItemId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(r => new { r.TaskItemId, r.Status });
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CancellationRequestedBy).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(r => r.CancellationRequestedBy);

        // Single active run per task (ADR 0044, R5): the race guard behind the QueueAnalystRun pre-check. The filter literal is
        // the stored smallint of Queued and Running (enums are stored as numbers by the model conventions).
        builder.HasIndex(r => r.TaskItemId)
            .IsUnique()
            .HasDatabaseName(ActiveRunPerTaskIndex)
            .HasFilter($"\"Status\" IN ({(byte)AgentRunStatus.Queued}, {(byte)AgentRunStatus.Running})");

        // The sweeper's stale query (C6): Status first, oldest QueuedAt first.
        builder.HasIndex(r => new { r.Status, r.QueuedAt });

        builder.HasMany(r => r.Stages).WithOne().HasForeignKey("AgentRunId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Stages).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne(r => r.Proposal).WithOne().HasForeignKey<ChangeProposal>("AgentRunId").IsRequired().OnDelete(DeleteBehavior.Cascade);

        builder.HasEnumCheck<AgentRun, AgentRunKind>("Kind");
        builder.HasEnumCheck<AgentRun, AgentRunStatus>("Status");
        builder.HasEnumCheck<AgentRun, PipelineStage>("NextStage");
        builder.HasEnumCheck<AgentRun, EscalationKind>("EscalationKind");
        builder.HasEnumCheck<AgentRun, AgentRunTrigger>("Trigger");
        builder.ToTable(t => t.HasCheckConstraint("CK_AgentRuns_Attempt", "\"Attempt\" >= 0"));
    }
}
