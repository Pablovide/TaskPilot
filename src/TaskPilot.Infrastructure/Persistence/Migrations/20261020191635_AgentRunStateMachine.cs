using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AgentRunStateMachine : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Attempt",
            schema: "agents",
            table: "AgentRuns",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<byte>(
            name: "EscalationKind",
            schema: "agents",
            table: "AgentRuns",
            type: "tinyint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "LimitsMaxAttempts",
            schema: "agents",
            table: "AgentRuns",
            type: "int",
            nullable: false,
            defaultValue: 3);

        migrationBuilder.AddCheckConstraint(
            name: "CK_AgentRuns_Attempt",
            schema: "agents",
            table: "AgentRuns",
            sql: "[Attempt] >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_AgentRuns_EscalationKind",
            schema: "agents",
            table: "AgentRuns",
            sql: "[EscalationKind] IN (0, 1, 2, 3, 4, 5)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_AgentRuns_Attempt",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropCheckConstraint(
            name: "CK_AgentRuns_EscalationKind",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "Attempt",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "EscalationKind",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "LimitsMaxAttempts",
            schema: "agents",
            table: "AgentRuns");
    }
}
