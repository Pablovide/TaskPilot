using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class RepositorySync : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "HeadCommit",
            schema: "projects",
            table: "RepositoryLinks",
            type: "nvarchar(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastSyncError",
            schema: "projects",
            table: "RepositoryLinks",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "RepositorySizeBytes",
            schema: "projects",
            table: "RepositoryLinks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<byte>(
            name: "SyncStatus",
            schema: "projects",
            table: "RepositoryLinks",
            type: "tinyint",
            nullable: false,
            defaultValue: (byte)0);

        migrationBuilder.CreateTable(
            name: "RepositoryBranches",
            schema: "projects",
            columns: table => new
            {
                Name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false, collation: "Latin1_General_100_BIN2"),
                RepositoryLinkId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HeadCommit = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                LastCommitAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryBranches", x => new { x.RepositoryLinkId, x.Name });
                table.ForeignKey(
                    name: "FK_RepositoryBranches_RepositoryLinks_RepositoryLinkId",
                    column: x => x.RepositoryLinkId,
                    principalSchema: "projects",
                    principalTable: "RepositoryLinks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_RepositoryLinks_SyncStatus",
            schema: "projects",
            table: "RepositoryLinks",
            sql: "[SyncStatus] IN (0, 1, 2, 3, 4)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RepositoryBranches",
            schema: "projects");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RepositoryLinks_SyncStatus",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.DropColumn(
            name: "HeadCommit",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.DropColumn(
            name: "LastSyncError",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.DropColumn(
            name: "RepositorySizeBytes",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.DropColumn(
            name: "SyncStatus",
            schema: "projects",
            table: "RepositoryLinks");
    }
}
