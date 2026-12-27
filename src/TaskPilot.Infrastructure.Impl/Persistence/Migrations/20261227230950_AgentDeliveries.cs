using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AgentDeliveries : Migration
{
    private static readonly string[] LastPushColumns = ["RepositoryLinkId", "Branch", "PushedAt"];
    private static readonly string[] StaleColumns = ["Status", "UpdatedAt"];
    private static readonly string[] TaskColumns = ["TaskItemId", "CreatedAt"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.AddColumn<bool>(
            name: "AllowAgentPush",
            schema: "projects",
            table: "RepositoryLinks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "RemoteDefaultBranch",
            schema: "projects",
            table: "RepositoryLinks",
            type: "character varying(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "AgentDeliveries",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uuid", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                RepositoryLinkId = table.Column<Guid>(type: "uuid", nullable: false),
                Branch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false, collation: "C"),
                TargetBranch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false, collation: "C"),
                BaseCommit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                CommitSubject = table.Column<string>(type: "character varying(72)", maxLength: 72, nullable: false),
                CommitSha = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                PullRequestNumber = table.Column<int>(type: "integer", nullable: true),
                PullRequestUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                Status = table.Column<byte>(type: "smallint", nullable: false),
                FailureCode = table.Column<byte>(type: "smallint", nullable: true),
                Attempt = table.Column<int>(type: "integer", nullable: false),
                AutomaticAttempts = table.Column<int>(type: "integer", nullable: false),
                AttemptStartedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                PushedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                RepositoryUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentDeliveries", x => x.Id);
                table.CheckConstraint("CK_AgentDeliveries_Attempt", "\"Attempt\" >= 1");
                table.CheckConstraint("CK_AgentDeliveries_AutomaticAttempts", "\"AutomaticAttempts\" >= 1 AND \"AutomaticAttempts\" <= 3");
                table.CheckConstraint("CK_AgentDeliveries_FailureCode", "\"FailureCode\" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19)");
                table.CheckConstraint("CK_AgentDeliveries_PullRequest", "(\"PullRequestNumber\" IS NULL AND \"PullRequestUrl\" IS NULL) OR (\"PullRequestNumber\" IS NOT NULL AND \"PullRequestNumber\" >= 1 AND \"PullRequestUrl\" IS NOT NULL AND \"Status\" = 2)");
                table.CheckConstraint("CK_AgentDeliveries_PushedCommit", "\"PushedAt\" IS NULL OR \"CommitSha\" IS NOT NULL");
                table.CheckConstraint("CK_AgentDeliveries_Status", "\"Status\" IN (0, 1, 2, 3, 4)");
                table.CheckConstraint("CK_AgentDeliveries_StatusData", "(\"Status\" = 0 AND \"PushedAt\" IS NULL AND \"FailureCode\" IS NULL) OR (\"Status\" = 1 AND \"PushedAt\" IS NOT NULL AND (\"FailureCode\" IS NULL OR \"FailureCode\" IN (14, 15, 16, 17, 18, 19))) OR (\"Status\" = 2 AND \"PushedAt\" IS NOT NULL AND \"FailureCode\" IS NULL) OR (\"Status\" = 3 AND \"FailureCode\" IS NOT NULL AND \"FailureCode\" = 0) OR (\"Status\" = 4 AND \"FailureCode\" IS NOT NULL AND \"FailureCode\" IN (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 19))");
                table.ForeignKey(
                    name: "FK_AgentDeliveries_AgentRuns_AgentRunId",
                    column: x => x.AgentRunId,
                    principalSchema: "agents",
                    principalTable: "AgentRuns",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_AgentDeliveries_Projects_ProjectId",
                    column: x => x.ProjectId,
                    principalSchema: "projects",
                    principalTable: "Projects",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_AgentDeliveries_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "\"Type\" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24)");

        migrationBuilder.CreateIndex(
            name: "IX_AgentDeliveries_AgentRunId",
            schema: "agents",
            table: "AgentDeliveries",
            column: "AgentRunId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AgentDeliveries_ProjectId",
            schema: "agents",
            table: "AgentDeliveries",
            column: "ProjectId");

        migrationBuilder.CreateIndex(
            name: "IX_AgentDeliveries_RepositoryLinkId_Branch_PushedAt",
            schema: "agents",
            table: "AgentDeliveries",
            columns: LastPushColumns);

        migrationBuilder.CreateIndex(
            name: "IX_AgentDeliveries_Status_UpdatedAt",
            schema: "agents",
            table: "AgentDeliveries",
            columns: StaleColumns);

        migrationBuilder.CreateIndex(
            name: "IX_AgentDeliveries_TaskItemId_CreatedAt",
            schema: "agents",
            table: "AgentDeliveries",
            columns: TaskColumns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AgentDeliveries",
            schema: "agents");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries");

        migrationBuilder.DropColumn(
            name: "AllowAgentPush",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.DropColumn(
            name: "RemoteDefaultBranch",
            schema: "projects",
            table: "RepositoryLinks");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ActivityEntries_Type",
            schema: "tasks",
            table: "ActivityEntries",
            sql: "\"Type\" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22)");
    }
}
