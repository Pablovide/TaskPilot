using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class ChangeProposalConfiguration : IEntityTypeConfiguration<ChangeProposal>
{
    public void Configure(EntityTypeBuilder<ChangeProposal> builder)
    {
        builder.ToTable("ChangeProposals", "agents");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Plan).HasColumnType("nvarchar(max)");
        builder.Property(p => p.DesignNotes).HasColumnType("nvarchar(max)");
        builder.Property(p => p.Patch).HasColumnType("nvarchar(max)");
        builder.Property(p => p.TestSummary).HasColumnType("nvarchar(max)");

        builder.Property<AgentRunId>("AgentRunId");
        builder.HasIndex("AgentRunId").IsUnique();
    }
}
