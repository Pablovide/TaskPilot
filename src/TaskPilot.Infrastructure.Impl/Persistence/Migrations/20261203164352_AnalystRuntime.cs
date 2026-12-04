using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AnalystRuntime : Migration
{
    private static readonly string[] StatusQueuedAtColumns = ["Status", "QueuedAt"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.AddColumn<Guid>(
            name: "EvaluatedByRunId",
            schema: "agents",
            table: "RefinementRounds",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EvaluationRationale",
            schema: "agents",
            table: "RefinementRounds",
            type: "nvarchar(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ProducedByRunId",
            schema: "agents",
            table: "RefinementRounds",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Rationale",
            schema: "agents",
            table: "RefinementRounds",
            type: "nvarchar(2000)",
            maxLength: 2000,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "CancellationRequestedAt",
            schema: "agents",
            table: "AgentRuns",
            type: "datetimeoffset(3)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastHeartbeatAt",
            schema: "agents",
            table: "AgentRuns",
            type: "datetimeoffset(3)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Model",
            schema: "agents",
            table: "AgentRuns",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PromptTemplate",
            schema: "agents",
            table: "AgentRuns",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefinementRounds_EvaluatedByRunId",
            schema: "agents",
            table: "RefinementRounds",
            column: "EvaluatedByRunId");

        migrationBuilder.CreateIndex(
            name: "IX_RefinementRounds_ProducedByRunId",
            schema: "agents",
            table: "RefinementRounds",
            column: "ProducedByRunId");

        migrationBuilder.CreateIndex(
            name: "IX_AgentRuns_CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns",
            column: "CancellationRequestedBy");

        migrationBuilder.CreateIndex(
            name: "IX_AgentRuns_Status_QueuedAt",
            schema: "agents",
            table: "AgentRuns",
            columns: StatusQueuedAtColumns);

        migrationBuilder.CreateIndex(
            name: "UX_AgentRuns_TaskItemId_Active",
            schema: "agents",
            table: "AgentRuns",
            column: "TaskItemId",
            unique: true,
            filter: "[Status] IN (0, 1)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)");

        migrationBuilder.AddForeignKey(
            name: "FK_AgentRuns_Users_CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns",
            column: "CancellationRequestedBy",
            principalSchema: "identity",
            principalTable: "Users",
            principalColumn: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_RefinementRounds_AgentRuns_EvaluatedByRunId",
            schema: "agents",
            table: "RefinementRounds",
            column: "EvaluatedByRunId",
            principalSchema: "agents",
            principalTable: "AgentRuns",
            principalColumn: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_RefinementRounds_AgentRuns_ProducedByRunId",
            schema: "agents",
            table: "RefinementRounds",
            column: "ProducedByRunId",
            principalSchema: "agents",
            principalTable: "AgentRuns",
            principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AgentRuns_Users_CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropForeignKey(
            name: "FK_RefinementRounds_AgentRuns_EvaluatedByRunId",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropForeignKey(
            name: "FK_RefinementRounds_AgentRuns_ProducedByRunId",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropIndex(
            name: "IX_RefinementRounds_EvaluatedByRunId",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropIndex(
            name: "IX_RefinementRounds_ProducedByRunId",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropIndex(
            name: "IX_AgentRuns_CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropIndex(
            name: "IX_AgentRuns_Status_QueuedAt",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropIndex(
            name: "UX_AgentRuns_TaskItemId_Active",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.DropColumn(
            name: "EvaluatedByRunId",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropColumn(
            name: "EvaluationRationale",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropColumn(
            name: "ProducedByRunId",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropColumn(
            name: "Rationale",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropColumn(
            name: "CancellationRequestedAt",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "LastHeartbeatAt",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "Model",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "PromptTemplate",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14)");
    }
}
