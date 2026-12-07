using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class StageExecutionConfiguration : IEntityTypeConfiguration<StageExecution>
{
    public void Configure(EntityTypeBuilder<StageExecution> builder)
    {
        builder.ToTable("StageExecutions", "agents");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Output).HasColumnType("nvarchar(max)");
        builder.Property(s => s.PromptTemplate).HasMaxLength(AgentRun.PromptTemplateMaxLength);
        builder.ComplexProperty(s => s.TokenUsage, usage =>
        {
            usage.Property(u => u.Input).HasColumnName("TokensIn");
            usage.Property(u => u.Output).HasColumnName("TokensOut");
        });

        builder.Property<AgentRunId>("AgentRunId");
        builder.HasIndex("AgentRunId");

        builder.HasEnumCheck<StageExecution, PipelineStage>("Stage");
        builder.HasEnumCheck<StageExecution, StageOutcome>("Outcome");
        builder.HasEnumCheck<StageExecution, ReviewFindingKinds>("Findings");
    }
}
