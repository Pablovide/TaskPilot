using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ActivityModelAndCost : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "EstimatedCostUsd",
            schema: "tasks",
            table: "ActivityEntries",
            type: "decimal(18,6)",
            precision: 18,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Model",
            schema: "tasks",
            table: "ActivityEntries",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_EstimatedCostUsd",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[EstimatedCostUsd] IS NULL OR [EstimatedCostUsd] >= 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_EstimatedCostUsd",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.DropColumn(
            name: "EstimatedCostUsd",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.DropColumn(
            name: "Model",
            schema: "tasks",
            table: "ActivityEntries");
    }
}
