using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ClaudeCodeProvider : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_AiProviderConfigs_Kind",
            schema: "agents",
            table: "AiProviderConfigs");

        migrationBuilder.AddColumn<int>(
            name: "CredentialKind",
            schema: "agents",
            table: "AiProviderConfigs",
            type: "int",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "MaxUsdPerCall",
            schema: "agents",
            table: "AiProviderConfigs",
            type: "decimal(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "ReportedCostUsd",
            schema: "agents",
            table: "AgentRuns",
            type: "decimal(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_AiProviderConfigs_CredentialKind",
            schema: "agents",
            table: "AiProviderConfigs",
            sql: "[CredentialKind] IN (0, 1)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_AiProviderConfigs_Kind",
            schema: "agents",
            table: "AiProviderConfigs",
            sql: "[Kind] IN (0, 1, 2)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_AiProviderConfigs_CredentialKind",
            schema: "agents",
            table: "AiProviderConfigs");

        migrationBuilder.DropCheckConstraint(
            name: "CK_AiProviderConfigs_Kind",
            schema: "agents",
            table: "AiProviderConfigs");

        migrationBuilder.DropColumn(
            name: "CredentialKind",
            schema: "agents",
            table: "AiProviderConfigs");

        migrationBuilder.DropColumn(
            name: "MaxUsdPerCall",
            schema: "agents",
            table: "AiProviderConfigs");

        migrationBuilder.DropColumn(
            name: "ReportedCostUsd",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.AddCheckConstraint(
            name: "CK_AiProviderConfigs_Kind",
            schema: "agents",
            table: "AiProviderConfigs",
            sql: "[Kind] IN (0, 1)");
    }
}
