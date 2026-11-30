using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class RepositorySyncConcurrency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "SyncStateChangedAt",
            schema: "projects",
            table: "RepositoryLinks",
            type: "datetimeoffset(3)",
            nullable: true);

        migrationBuilder.AddColumn<byte[]>(
            name: "Version",
            schema: "projects",
            table: "RepositoryLinks",
            type: "rowversion",
            rowVersion: true,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SyncStateChangedAt",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.DropColumn(
            name: "Version",
            schema: "projects",
            table: "RepositoryLinks");
    }
}
