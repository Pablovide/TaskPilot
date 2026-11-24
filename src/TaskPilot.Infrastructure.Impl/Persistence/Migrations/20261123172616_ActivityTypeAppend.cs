using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ActivityTypeAppend : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9)");
    }
}
