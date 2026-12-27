using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence.Configurations.Agents;

internal sealed class AgentDeliveryConfiguration : IEntityTypeConfiguration<AgentDelivery>
{
    // Git branch names are case-sensitive (as in RepositoryLinkConfiguration).
    private const string BranchNameCollation = "C";

    public void Configure(EntityTypeBuilder<AgentDelivery> builder)
    {
        builder.ToTable("AgentDeliveries", "agents");
        builder.HasKey(d => d.Id);
        builder.Ignore(d => d.IsOpen);

        // As RepositoryLinks.Url, so that both read back equal.
        builder.ComplexProperty(d => d.RepositoryUrl, c =>
            c.Property(u => u.Value).HasColumnName("RepositoryUrl").HasMaxLength(2048).IsRequired());

        // Converters, not complex types: the branch is part of an index and the commit is optional.
        builder.Property(d => d.Branch)
            .HasConversion(name => name.Value, value => BranchName.Create(value).Value)
            .HasMaxLength(BranchName.MaxLength)
            .UseCollation(BranchNameCollation);
        builder.Property(d => d.TargetBranch)
            .HasConversion(name => name.Value, value => BranchName.Create(value).Value)
            .HasMaxLength(BranchName.MaxLength)
            .UseCollation(BranchNameCollation);
        builder.Property(d => d.BaseCommit)
            .HasConversion(sha => sha.Value, value => CommitSha.Create(value).Value)
            .HasMaxLength(CommitSha.Length);
        builder.Property(d => d.CommitSha)
            .HasConversion(sha => sha!.Value, value => CommitSha.Create(value).Value)
            .HasMaxLength(CommitSha.Length);
        builder.Property(d => d.CommitSubject)
            .HasConversion(subject => subject.Value, value => CommitSubject.FromStored(value).Value)
            .HasMaxLength(CommitSubject.MaxLength);
        builder.Property(d => d.PullRequestUrl)
            .HasConversion(url => url!.AbsoluteUri, value => new Uri(value))
            .HasMaxLength(PullRequestReference.UrlMaxLength);

        // DECISION (ADR 0164): one delivery per run (C3). The link has no foreign key: a project can unlink or replace its repository
        // while the delivery stays as history, and the Worker compares the ids (C8).
        builder.HasOne<AgentRun>().WithMany().HasForeignKey(d => d.AgentRunId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(d => d.AgentRunId).IsUnique();
        builder.HasOne<TaskItem>().WithMany().HasForeignKey(d => d.TaskItemId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(d => new { d.TaskItemId, d.CreatedAt });
        builder.HasOne<Project>().WithMany().HasForeignKey(d => d.ProjectId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(d => d.ProjectId);

        // The last push of a branch (C6) and the sweep (C7).
        builder.HasIndex(d => new { d.RepositoryLinkId, d.Branch, d.PushedAt });
        builder.HasIndex(d => new { d.Status, d.UpdatedAt });

        builder.HasEnumCheck<AgentDelivery, AgentDeliveryStatus>(nameof(AgentDelivery.Status));
        builder.HasEnumCheck<AgentDelivery, AgentDeliveryFailure>(nameof(AgentDelivery.FailureCode));
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AgentDeliveries_Attempt", "\"Attempt\" >= 1");
            t.HasCheckConstraint(
                "CK_AgentDeliveries_AutomaticAttempts",
                $"\"AutomaticAttempts\" >= 1 AND \"AutomaticAttempts\" <= {AgentDelivery.MaxAutomaticAttempts}");
            t.HasCheckConstraint("CK_AgentDeliveries_PushedCommit", "\"PushedAt\" IS NULL OR \"CommitSha\" IS NOT NULL");
            t.HasCheckConstraint(
                "CK_AgentDeliveries_PullRequest",
                "(\"PullRequestNumber\" IS NULL AND \"PullRequestUrl\" IS NULL) OR (\"PullRequestNumber\" IS NOT NULL "
                + $"AND \"PullRequestNumber\" >= 1 AND \"PullRequestUrl\" IS NOT NULL AND \"Status\" = {(int)AgentDeliveryStatus.Delivered})");
            t.HasCheckConstraint("CK_AgentDeliveries_StatusData", StatusDataCheck());
        });
    }

    // What each status needs and forbids. A comparison with NULL is NULL, which a CHECK accepts, so every branch names IS NULL or
    // IS NOT NULL first.
    private static string StatusDataCheck()
    {
        var keepsPushed = Codes(AgentDeliveryFailures.KeepsPushed);
        var endsAsFailed = Codes(AgentDeliveryFailures.EndsAsFailed);
        return string.Join(
            " OR ",
            $"(\"Status\" = {(int)AgentDeliveryStatus.Pending} AND \"PushedAt\" IS NULL AND \"FailureCode\" IS NULL)",
            $"(\"Status\" = {(int)AgentDeliveryStatus.Pushed} AND \"PushedAt\" IS NOT NULL AND (\"FailureCode\" IS NULL OR \"FailureCode\" IN ({keepsPushed})))",
            $"(\"Status\" = {(int)AgentDeliveryStatus.Delivered} AND \"PushedAt\" IS NOT NULL AND \"FailureCode\" IS NULL)",
            $"(\"Status\" = {(int)AgentDeliveryStatus.Conflict} AND \"FailureCode\" IS NOT NULL AND \"FailureCode\" = {(int)AgentDeliveryFailure.BranchMoved})",
            $"(\"Status\" = {(int)AgentDeliveryStatus.Failed} AND \"FailureCode\" IS NOT NULL AND \"FailureCode\" IN ({endsAsFailed}))");
    }

    private static string Codes(Func<AgentDeliveryFailure, bool> belongs) =>
        string.Join(", ", Enum.GetValues<AgentDeliveryFailure>().Where(belongs).Select(code => (int)code));
}
