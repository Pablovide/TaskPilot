using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class RefinementRoundConfiguration : IEntityTypeConfiguration<RefinementRound>
{
    public void Configure(EntityTypeBuilder<RefinementRound> builder)
    {
        builder.ToTable("RefinementRounds", "agents");
        builder.HasKey(r => r.Id);

        builder.HasOne<TaskItem>().WithMany().HasForeignKey(r => r.TaskItemId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(r => new { r.TaskItemId, r.RoundNumber }).IsUnique();

        // 3.6 (C7): the analyst's reasoning and the runs that opened and evaluated the round. Rationale is required for new
        // rounds; rows that predate the column get an empty string from the migration.
        builder.Property(r => r.Rationale).HasMaxLength(RefinementRound.RationaleMaxLength).IsRequired();
        builder.Property(r => r.EvaluationRationale).HasMaxLength(RefinementRound.RationaleMaxLength);
        builder.Property(r => r.SupersededAt);
        builder.Property(r => r.StartedByRetry).HasDefaultValue(false);
        builder.HasOne<AgentRun>().WithMany().HasForeignKey(r => r.ProducedByRunId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<AgentRun>().WithMany().HasForeignKey(r => r.EvaluatedByRunId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(r => r.ProducedByRunId);
        builder.HasIndex(r => r.EvaluatedByRunId);

        builder.HasMany(r => r.Questions).WithOne().HasForeignKey("RefinementRoundId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Questions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.ToTable(t => t.HasCheckConstraint("CK_RefinementRounds_RoundNumber", "\"RoundNumber\" >= 1"));
        builder.HasEnumCheck<RefinementRound, RefinementOutcome>("Outcome");
        builder.HasScoreCheck("ProposedScore");
        builder.HasScoreCheck("ConfirmedScore");
    }
}
