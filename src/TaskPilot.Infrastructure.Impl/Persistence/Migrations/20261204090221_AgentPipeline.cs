using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AgentPipeline : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_StageExecutions_Outcome",
            schema: "agents",
            table: "StageExecutions");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.AlterColumn<string>(
            name: "Body",
            schema: "tasks",
            table: "TaskSummaries",
            type: "nvarchar(4000)",
            maxLength: 4000,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(max)");

        migrationBuilder.AddColumn<Guid>(
            name: "RunId",
            schema: "tasks",
            table: "TaskSummaries",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PromptTemplate",
            schema: "agents",
            table: "StageExecutions",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "BaseCommit",
            schema: "agents",
            table: "ChangeProposals",
            type: "char(40)",
            unicode: false,
            fixedLength: true,
            maxLength: 40,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "Branch",
            schema: "agents",
            table: "ChangeProposals",
            type: "nvarchar(255)",
            maxLength: 255,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "EditsJson",
            schema: "agents",
            table: "ChangeProposals",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "BaseCommit",
            schema: "agents",
            table: "AgentRuns",
            type: "char(40)",
            unicode: false,
            fixedLength: true,
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Branch",
            schema: "agents",
            table: "AgentRuns",
            type: "nvarchar(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<byte>(
            name: "Limits_Profile",
            schema: "agents",
            table: "AgentRuns",
            type: "tinyint",
            nullable: false,
            defaultValue: (byte)0);

        migrationBuilder.CreateIndex(
            name: "IX_TaskSummaries_RunId",
            schema: "tasks",
            table: "TaskSummaries",
            column: "RunId");

        migrationBuilder.AddCheckConstraint(
            name: "CK_StageExecutions_Outcome",
            schema: "agents",
            table: "StageExecutions",
            sql: "[Outcome] IN (0, 1, 2, 3)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TaskSummaries_RunId",
            schema: "tasks",
            table: "TaskSummaries");

        migrationBuilder.DropCheckConstraint(
            name: "CK_StageExecutions_Outcome",
            schema: "agents",
            table: "StageExecutions");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.DropColumn(
            name: "RunId",
            schema: "tasks",
            table: "TaskSummaries");

        migrationBuilder.DropColumn(
            name: "PromptTemplate",
            schema: "agents",
            table: "StageExecutions");

        migrationBuilder.DropColumn(
            name: "BaseCommit",
            schema: "agents",
            table: "ChangeProposals");

        migrationBuilder.DropColumn(
            name: "Branch",
            schema: "agents",
            table: "ChangeProposals");

        migrationBuilder.DropColumn(
            name: "EditsJson",
            schema: "agents",
            table: "ChangeProposals");

        migrationBuilder.DropColumn(
            name: "BaseCommit",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "Branch",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "Limits_Profile",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.AlterColumn<string>(
            name: "Body",
            schema: "tasks",
            table: "TaskSummaries",
            type: "nvarchar(max)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(4000)",
            oldMaxLength: 4000);

        migrationBuilder.AddCheckConstraint(
            name: "CK_StageExecutions_Outcome",
            schema: "agents",
            table: "StageExecutions",
            sql: "[Outcome] IN (0, 1, 2)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)");
    }
}
