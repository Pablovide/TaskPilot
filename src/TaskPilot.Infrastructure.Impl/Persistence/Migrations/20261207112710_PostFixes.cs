using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class PostFixes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.AddColumn<bool>(
            name: "BlockedByAgent",
            schema: "tasks",
            table: "TaskItems",
            type: "bit",
            nullable: true);

        // Lead (C7, WS0 request): existing blocks read as human-set; a NULL flag on a blocked row would not load.
        migrationBuilder.Sql("EXEC(N'UPDATE [tasks].[TaskItems] SET [BlockedByAgent] = 0 WHERE [BlockedText] IS NOT NULL;');");

        migrationBuilder.AddColumn<bool>(
            name: "StartedByRetry",
            schema: "agents",
            table: "RefinementRounds",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "SupersededAt",
            schema: "agents",
            table: "RefinementRounds",
            type: "datetimeoffset(3)",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ContextNote",
            schema: "tasks",
            table: "Reassignments",
            type: "nvarchar(4000)",
            maxLength: 4000,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(4000)",
            oldMaxLength: 4000);

        migrationBuilder.AddColumn<string>(
            name: "FailureDetail",
            schema: "agents",
            table: "AgentRuns",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "RetryOf",
            schema: "agents",
            table: "AgentRuns",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Trigger",
            schema: "agents",
            table: "AgentRuns",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddCheckConstraint(
            name: "CK_AgentRuns_Trigger",
            schema: "agents",
            table: "AgentRuns",
            sql: "[Trigger] IN (0, 1)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_AgentRuns_Trigger",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.DropColumn(
            name: "BlockedByAgent",
            schema: "tasks",
            table: "TaskItems");

        migrationBuilder.DropColumn(
            name: "StartedByRetry",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropColumn(
            name: "SupersededAt",
            schema: "agents",
            table: "RefinementRounds");

        migrationBuilder.DropColumn(
            name: "FailureDetail",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "RetryOf",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.DropColumn(
            name: "Trigger",
            schema: "agents",
            table: "AgentRuns");

        migrationBuilder.AlterColumn<string>(
            name: "ContextNote",
            schema: "tasks",
            table: "Reassignments",
            type: "nvarchar(4000)",
            maxLength: 4000,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "nvarchar(4000)",
            oldMaxLength: 4000,
            oldNullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18)");
    }
}
