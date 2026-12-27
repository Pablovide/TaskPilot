using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class ChangeProposalConfiguration : IEntityTypeConfiguration<ChangeProposal>
{
    public void Configure(EntityTypeBuilder<ChangeProposal> builder)
    {
        builder.ToTable("ChangeProposals", "agents");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Plan).HasColumnType("text");
        builder.Property(p => p.DesignNotes).HasColumnType("text");
        builder.Property(p => p.Patch).HasColumnType("text");
        builder.Property(p => p.TestSummary).HasColumnType("text");
        builder.Property(p => p.EditsJson).HasColumnType("text");
        builder.Property(p => p.BaseCommit).HasMaxLength(AgentRun.BaseCommitLength).IsFixedLength().IsUnicode(false);
        builder.ComplexProperty(p => p.Branch, c => c.Property(b => b.Value).HasColumnName("Branch").HasMaxLength(BranchName.MaxLength));

        builder.Property<AgentRunId>("AgentRunId");
        builder.HasIndex("AgentRunId").IsUnique();
    }
}
