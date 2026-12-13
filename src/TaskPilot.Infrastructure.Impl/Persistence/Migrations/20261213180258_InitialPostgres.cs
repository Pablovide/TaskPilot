using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialPostgres : Migration
{
    private static readonly string[] Columns1 = ["TaskItemId", "OccurredAt"];
    private static readonly bool[] ActivityDescending = [false, true];
    private static readonly string[] Columns3 = ["Status", "QueuedAt"];
    private static readonly string[] Columns4 = ["TaskItemId", "Status"];
    private static readonly string[] Columns5 = ["TaskItemId", "RoundNumber"];
    private static readonly string[] Columns6 = ["ProjectId", "Number"];
    private static readonly string[] Columns7 = ["ProjectId", "Status", "Position"];
    private static readonly string[] Columns8 = ["SourceTaskId", "TargetTaskId", "LinkType"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "tasks");

        migrationBuilder.EnsureSchema(
            name: "agents");

        migrationBuilder.EnsureSchema(
            name: "projects");

        migrationBuilder.EnsureSchema(
            name: "identity");

        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:CollationDefinition:case_insensitive", "und-u-ks-level2,und-u-ks-level2,icu,False");

        migrationBuilder.CreateTable(
            name: "Projects",
            schema: "projects",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                Archived = table.Column<bool>(type: "boolean", nullable: false),
                NextTaskNumber = table.Column<int>(type: "integer", nullable: false),
                Key = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "und-x-icu")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Projects", x => x.Id);
                table.CheckConstraint("CK_Projects_NextTaskNumber", "\"NextTaskNumber\" >= 1");
            });

        migrationBuilder.CreateTable(
            name: "Teams",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "case_insensitive"),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Teams", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Role = table.Column<byte>(type: "smallint", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                DisplayName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "und-x-icu"),
                PasswordHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
                table.CheckConstraint("CK_Users_Role", "\"Role\" IN (0, 1)");
            });

        migrationBuilder.CreateTable(
            name: "RepositoryLinks",
            schema: "projects",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SyncStatus = table.Column<byte>(type: "smallint", nullable: false),
                SyncStateChangedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                LastSyncedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                LastSyncError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                HeadCommit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                RepositorySizeBytes = table.Column<long>(type: "bigint", nullable: true),
                ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                CredentialCiphertext = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                DefaultBranch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                Url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryLinks", x => x.Id);
                table.CheckConstraint("CK_RepositoryLinks_SyncStatus", "\"SyncStatus\" IN (0, 1, 2, 3, 4)");
                table.ForeignKey(
                    name: "FK_RepositoryLinks_Projects_ProjectId",
                    column: x => x.ProjectId,
                    principalSchema: "projects",
                    principalTable: "Projects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AiProviderConfigs",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<byte>(type: "smallint", nullable: false),
                Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                MaxTokensPerRun = table.Column<int>(type: "integer", nullable: false),
                CredentialKind = table.Column<int>(type: "integer", nullable: true),
                MaxUsdPerCall = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                ApiKeyCiphertext = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AiProviderConfigs", x => x.Id);
                table.CheckConstraint("CK_AiProviderConfigs_CredentialKind", "\"CredentialKind\" IN (0, 1)");
                table.CheckConstraint("CK_AiProviderConfigs_Kind", "\"Kind\" IN (0, 1, 2)");
                table.CheckConstraint("CK_AiProviderConfigs_MaxTokensPerRun", "\"MaxTokensPerRun\" > 0");
                table.CheckConstraint("CK_AiProviderConfigs_Singleton", "\"Id\" = 'a1b2c3d4-0000-4000-8000-000000000001'");
                table.ForeignKey(
                    name: "FK_AiProviderConfigs_Users_UpdatedBy",
                    column: x => x.UpdatedBy,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "ProjectAccess",
            schema: "projects",
            columns: table => new
            {
                TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                GrantedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProjectAccess", x => new { x.ProjectId, x.TeamId });
                table.ForeignKey(
                    name: "FK_ProjectAccess_Projects_ProjectId",
                    column: x => x.ProjectId,
                    principalSchema: "projects",
                    principalTable: "Projects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ProjectAccess_Teams_TeamId",
                    column: x => x.TeamId,
                    principalSchema: "identity",
                    principalTable: "Teams",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ProjectAccess_Users_GrantedBy",
                    column: x => x.GrantedBy,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "RefreshTokens",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TokenHash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                ReplacedBy = table.Column<Guid>(type: "uuid", nullable: true),
                UserId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshTokens_Users_UserId",
                    column: x => x.UserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TaskItems",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                Number = table.Column<int>(type: "integer", nullable: false),
                Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "text", nullable: false),
                ReportedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                Score = table.Column<byte>(type: "smallint", nullable: true),
                Status = table.Column<byte>(type: "smallint", nullable: false),
                Position = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: false),
                ReporterUserId = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                AssigneeKind = table.Column<byte>(type: "smallint", nullable: true),
                AssigneeUserId = table.Column<Guid>(type: "uuid", nullable: true),
                BlockedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                BlockedByAgent = table.Column<bool>(type: "boolean", nullable: true),
                BlockedText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                ReporterKind = table.Column<byte>(type: "smallint", nullable: false),
                WorkingBranch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskItems", x => x.Id);
                table.CheckConstraint("CK_TaskItems_Assignee", "(\"AssigneeKind\" IS NULL AND \"AssigneeUserId\" IS NULL) OR (\"AssigneeKind\" = 0 AND \"AssigneeUserId\" IS NOT NULL) OR (\"AssigneeKind\" <> 0 AND \"AssigneeUserId\" IS NULL)");
                table.CheckConstraint("CK_TaskItems_Blocked", "(\"BlockedText\" IS NULL AND \"BlockedAt\" IS NULL) OR (\"BlockedText\" IS NOT NULL AND \"BlockedAt\" IS NOT NULL)");
                table.CheckConstraint("CK_TaskItems_Reporter", "(\"ReporterKind\" = 0 AND \"ReporterUserId\" IS NOT NULL) OR (\"ReporterKind\" <> 0 AND \"ReporterUserId\" IS NULL)");
                table.CheckConstraint("CK_TaskItems_Score", "\"Score\" IN (1, 2, 3, 5, 8, 13)");
                table.CheckConstraint("CK_TaskItems_Status", "\"Status\" IN (0, 1, 2, 3, 4)");
                table.ForeignKey(
                    name: "FK_TaskItems_Projects_ProjectId",
                    column: x => x.ProjectId,
                    principalSchema: "projects",
                    principalTable: "Projects",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_TaskItems_Users_ReporterUserId",
                    column: x => x.ReporterUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "TeamMembers",
            schema: "identity",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                JoinedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TeamMembers", x => new { x.TeamId, x.UserId });
                table.ForeignKey(
                    name: "FK_TeamMembers_Teams_TeamId",
                    column: x => x.TeamId,
                    principalSchema: "identity",
                    principalTable: "Teams",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TeamMembers_Users_UserId",
                    column: x => x.UserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "RepositoryBranches",
            schema: "projects",
            columns: table => new
            {
                Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false, collation: "C"),
                RepositoryLinkId = table.Column<Guid>(type: "uuid", nullable: false),
                HeadCommit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                LastCommitAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false)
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

        migrationBuilder.CreateTable(
            name: "ActivityEntries",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<byte>(type: "smallint", nullable: false),
                Data = table.Column<string>(type: "text", nullable: false),
                Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                EstimatedCostUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                ActorKind = table.Column<byte>(type: "smallint", nullable: false),
                TokensIn = table.Column<long>(type: "bigint", nullable: true),
                TokensOut = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ActivityEntries", x => x.Id);
                table.CheckConstraint("CK_ActivityEntries_Actor", "(\"ActorKind\" = 0 AND \"ActorUserId\" IS NOT NULL) OR (\"ActorKind\" <> 0 AND \"ActorUserId\" IS NULL)");
                table.CheckConstraint("CK_ActivityEntries_EstimatedCostUsd", "\"EstimatedCostUsd\" IS NULL OR \"EstimatedCostUsd\" >= 0");
                table.CheckConstraint("CK_ActivityEntries_Tokens", "(\"TokensIn\" IS NULL AND \"TokensOut\" IS NULL) OR (\"TokensIn\" IS NOT NULL AND \"TokensOut\" IS NOT NULL)");
                table.CheckConstraint("CK_ActivityEntries_Type", "\"Type\" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20)");
                table.ForeignKey(
                    name: "FK_ActivityEntries_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ActivityEntries_Users_ActorUserId",
                    column: x => x.ActorUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "AgentRuns",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<byte>(type: "smallint", nullable: false),
                Status = table.Column<byte>(type: "smallint", nullable: false),
                QueuedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                TokenBudget = table.Column<int>(type: "integer", nullable: false),
                ReportedCostUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                Trigger = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                RetryOf = table.Column<Guid>(type: "uuid", nullable: true),
                FailureDetail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                FinishedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                FailureReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                EscalationKind = table.Column<byte>(type: "smallint", nullable: true),
                Attempt = table.Column<int>(type: "integer", nullable: false),
                ReviewCycles = table.Column<int>(type: "integer", nullable: false),
                TestCycles = table.Column<int>(type: "integer", nullable: false),
                NextStage = table.Column<byte>(type: "smallint", nullable: true),
                BaseCommit = table.Column<string>(type: "character(40)", unicode: false, fixedLength: true, maxLength: 40, nullable: true),
                LastHeartbeatAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                PromptTemplate = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                CancellationRequestedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                CancellationRequestedBy = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                Branch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                LimitsMaxAttempts = table.Column<int>(type: "integer", nullable: false),
                LimitsMaxReviewCycles = table.Column<int>(type: "integer", nullable: false),
                LimitsMaxStageExecutions = table.Column<int>(type: "integer", nullable: false),
                LimitsMaxTestCycles = table.Column<int>(type: "integer", nullable: false),
                Limits_Profile = table.Column<byte>(type: "smallint", nullable: false),
                TokensIn = table.Column<long>(type: "bigint", nullable: false),
                TokensOut = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentRuns", x => x.Id);
                table.CheckConstraint("CK_AgentRuns_Attempt", "\"Attempt\" >= 0");
                table.CheckConstraint("CK_AgentRuns_EscalationKind", "\"EscalationKind\" IN (0, 1, 2, 3, 4, 5)");
                table.CheckConstraint("CK_AgentRuns_Kind", "\"Kind\" IN (0, 1)");
                table.CheckConstraint("CK_AgentRuns_NextStage", "\"NextStage\" IN (0, 1, 2, 3, 4)");
                table.CheckConstraint("CK_AgentRuns_Status", "\"Status\" IN (0, 1, 2, 3, 4, 5)");
                table.CheckConstraint("CK_AgentRuns_Trigger", "\"Trigger\" IN (0, 1)");
                table.ForeignKey(
                    name: "FK_AgentRuns_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_AgentRuns_Users_CancellationRequestedBy",
                    column: x => x.CancellationRequestedBy,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Attachments",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                StorageKey = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                UploadedBy = table.Column<Guid>(type: "uuid", nullable: false),
                UploadedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Attachments", x => x.Id);
                table.CheckConstraint("CK_Attachments_SizeBytes", "\"SizeBytes\" > 0");
                table.ForeignKey(
                    name: "FK_Attachments_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Attachments_Users_UploadedBy",
                    column: x => x.UploadedBy,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Checkpoints",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<byte>(type: "smallint", nullable: false),
                Note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                At = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                AuthorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                AuthorKind = table.Column<byte>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Checkpoints", x => x.Id);
                table.CheckConstraint("CK_Checkpoints_Author", "(\"AuthorKind\" = 0 AND \"AuthorUserId\" IS NOT NULL) OR (\"AuthorKind\" <> 0 AND \"AuthorUserId\" IS NULL)");
                table.CheckConstraint("CK_Checkpoints_Kind", "\"Kind\" IN (0, 1, 2)");
                table.ForeignKey(
                    name: "FK_Checkpoints_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Checkpoints_Users_AuthorUserId",
                    column: x => x.AuthorUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Comments",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Body = table.Column<string>(type: "text", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                EditedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                ReplyTo = table.Column<Guid>(type: "uuid", nullable: true),
                AuthorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                AuthorKind = table.Column<byte>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Comments", x => x.Id);
                table.CheckConstraint("CK_Comments_Author", "(\"AuthorKind\" = 0 AND \"AuthorUserId\" IS NOT NULL) OR (\"AuthorKind\" <> 0 AND \"AuthorUserId\" IS NULL)");
                table.ForeignKey(
                    name: "FK_Comments_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Comments_Users_AuthorUserId",
                    column: x => x.AuthorUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Reassignments",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ContextNote = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                Instruction = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                At = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                ByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                FromUserId = table.Column<Guid>(type: "uuid", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                ToUserId = table.Column<Guid>(type: "uuid", nullable: true),
                Branch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                ByKind = table.Column<byte>(type: "smallint", nullable: false),
                FromKind = table.Column<byte>(type: "smallint", nullable: false),
                ToKind = table.Column<byte>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Reassignments", x => x.Id);
                table.CheckConstraint("CK_Reassignments_By", "(\"ByKind\" = 0 AND \"ByUserId\" IS NOT NULL) OR (\"ByKind\" <> 0 AND \"ByUserId\" IS NULL)");
                table.CheckConstraint("CK_Reassignments_From", "(\"FromKind\" = 0 AND \"FromUserId\" IS NOT NULL) OR (\"FromKind\" <> 0 AND \"FromUserId\" IS NULL)");
                table.CheckConstraint("CK_Reassignments_To", "(\"ToKind\" = 0 AND \"ToUserId\" IS NOT NULL) OR (\"ToKind\" <> 0 AND \"ToUserId\" IS NULL)");
                table.ForeignKey(
                    name: "FK_Reassignments_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Reassignments_Users_ByUserId",
                    column: x => x.ByUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_Reassignments_Users_FromUserId",
                    column: x => x.FromUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_Reassignments_Users_ToUserId",
                    column: x => x.ToUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "TaskLinks",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TargetTaskId = table.Column<Guid>(type: "uuid", nullable: false),
                LinkType = table.Column<byte>(type: "smallint", nullable: false),
                SourceTaskId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskLinks", x => x.Id);
                table.CheckConstraint("CK_TaskLinks_LinkType", "\"LinkType\" IN (0, 1, 2)");
                table.ForeignKey(
                    name: "FK_TaskLinks_TaskItems_SourceTaskId",
                    column: x => x.SourceTaskId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TaskLinks_TaskItems_TargetTaskId",
                    column: x => x.TargetTaskId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "TaskSummaries",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                Outcome = table.Column<byte>(type: "smallint", nullable: false),
                At = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                RunId = table.Column<Guid>(type: "uuid", nullable: true),
                AuthorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                AuthorKind = table.Column<byte>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskSummaries", x => x.Id);
                table.CheckConstraint("CK_TaskSummaries_Author", "(\"AuthorKind\" = 0 AND \"AuthorUserId\" IS NOT NULL) OR (\"AuthorKind\" <> 0 AND \"AuthorUserId\" IS NULL)");
                table.CheckConstraint("CK_TaskSummaries_Outcome", "\"Outcome\" IN (0, 1, 2)");
                table.ForeignKey(
                    name: "FK_TaskSummaries_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TaskSummaries_Users_AuthorUserId",
                    column: x => x.AuthorUserId,
                    principalSchema: "identity",
                    principalTable: "Users",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "ChangeProposals",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Plan = table.Column<string>(type: "text", nullable: false),
                DesignNotes = table.Column<string>(type: "text", nullable: false),
                Patch = table.Column<string>(type: "text", nullable: false),
                TestSummary = table.Column<string>(type: "text", nullable: false),
                EditsJson = table.Column<string>(type: "text", nullable: false),
                BaseCommit = table.Column<string>(type: "character(40)", unicode: false, fixedLength: true, maxLength: 40, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                AgentRunId = table.Column<Guid>(type: "uuid", nullable: false),
                Branch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChangeProposals", x => x.Id);
                table.ForeignKey(
                    name: "FK_ChangeProposals_AgentRuns_AgentRunId",
                    column: x => x.AgentRunId,
                    principalSchema: "agents",
                    principalTable: "AgentRuns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RefinementRounds",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uuid", nullable: false),
                RoundNumber = table.Column<int>(type: "integer", nullable: false),
                ProposedScore = table.Column<byte>(type: "smallint", nullable: false),
                Outcome = table.Column<byte>(type: "smallint", nullable: false),
                ConfirmedScore = table.Column<byte>(type: "smallint", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                EvaluatedAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                SupersededAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                StartedByRetry = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                Rationale = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                ProducedByRunId = table.Column<Guid>(type: "uuid", nullable: true),
                EvaluationRationale = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                EvaluatedByRunId = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefinementRounds", x => x.Id);
                table.CheckConstraint("CK_RefinementRounds_ConfirmedScore", "\"ConfirmedScore\" IN (1, 2, 3, 5, 8, 13)");
                table.CheckConstraint("CK_RefinementRounds_Outcome", "\"Outcome\" IN (0, 1, 2)");
                table.CheckConstraint("CK_RefinementRounds_ProposedScore", "\"ProposedScore\" IN (1, 2, 3, 5, 8, 13)");
                table.CheckConstraint("CK_RefinementRounds_RoundNumber", "\"RoundNumber\" >= 1");
                table.ForeignKey(
                    name: "FK_RefinementRounds_AgentRuns_EvaluatedByRunId",
                    column: x => x.EvaluatedByRunId,
                    principalSchema: "agents",
                    principalTable: "AgentRuns",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_RefinementRounds_AgentRuns_ProducedByRunId",
                    column: x => x.ProducedByRunId,
                    principalSchema: "agents",
                    principalTable: "AgentRuns",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_RefinementRounds_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "StageExecutions",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Stage = table.Column<byte>(type: "smallint", nullable: false),
                Cycle = table.Column<int>(type: "integer", nullable: false),
                Output = table.Column<string>(type: "text", nullable: false),
                Outcome = table.Column<byte>(type: "smallint", nullable: false),
                Findings = table.Column<byte>(type: "smallint", nullable: false),
                At = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: false),
                PromptTemplate = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                AgentRunId = table.Column<Guid>(type: "uuid", nullable: false),
                TokensIn = table.Column<long>(type: "bigint", nullable: false),
                TokensOut = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StageExecutions", x => x.Id);
                table.CheckConstraint("CK_StageExecutions_Findings", "\"Findings\" BETWEEN 0 AND 7");
                table.CheckConstraint("CK_StageExecutions_Outcome", "\"Outcome\" IN (0, 1, 2, 3)");
                table.CheckConstraint("CK_StageExecutions_Stage", "\"Stage\" IN (0, 1, 2, 3, 4)");
                table.ForeignKey(
                    name: "FK_StageExecutions_AgentRuns_AgentRunId",
                    column: x => x.AgentRunId,
                    principalSchema: "agents",
                    principalTable: "AgentRuns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RefinementQuestions",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                QuestionCommentId = table.Column<Guid>(type: "uuid", nullable: false),
                AnswerCommentId = table.Column<Guid>(type: "uuid", nullable: true),
                AnsweredAt = table.Column<DateTimeOffset>(type: "timestamp(3) with time zone", precision: 3, nullable: true),
                RefinementRoundId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefinementQuestions", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefinementQuestions_Comments_AnswerCommentId",
                    column: x => x.AnswerCommentId,
                    principalSchema: "tasks",
                    principalTable: "Comments",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_RefinementQuestions_Comments_QuestionCommentId",
                    column: x => x.QuestionCommentId,
                    principalSchema: "tasks",
                    principalTable: "Comments",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_RefinementQuestions_RefinementRounds_RefinementRoundId",
                    column: x => x.RefinementRoundId,
                    principalSchema: "agents",
                    principalTable: "RefinementRounds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ActivityEntries_ActorUserId",
            schema: "tasks",
            table: "ActivityEntries",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_ActivityEntries_TaskItemId_OccurredAt",
            schema: "tasks",
            table: "ActivityEntries",
            columns: Columns1,
            descending: ActivityDescending);

        migrationBuilder.CreateIndex(
            name: "IX_AgentRuns_CancellationRequestedBy",
            schema: "agents",
            table: "AgentRuns",
            column: "CancellationRequestedBy");

        migrationBuilder.CreateIndex(
            name: "IX_AgentRuns_Status_QueuedAt",
            schema: "agents",
            table: "AgentRuns",
            columns: Columns3);

        migrationBuilder.CreateIndex(
            name: "IX_AgentRuns_TaskItemId_Status",
            schema: "agents",
            table: "AgentRuns",
            columns: Columns4);

        migrationBuilder.CreateIndex(
            name: "UX_AgentRuns_TaskItemId_Active",
            schema: "agents",
            table: "AgentRuns",
            column: "TaskItemId",
            unique: true,
            filter: "\"Status\" IN (0, 1)");

        migrationBuilder.CreateIndex(
            name: "IX_AiProviderConfigs_UpdatedBy",
            schema: "agents",
            table: "AiProviderConfigs",
            column: "UpdatedBy");

        migrationBuilder.CreateIndex(
            name: "IX_Attachments_TaskItemId",
            schema: "tasks",
            table: "Attachments",
            column: "TaskItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Attachments_UploadedBy",
            schema: "tasks",
            table: "Attachments",
            column: "UploadedBy");

        migrationBuilder.CreateIndex(
            name: "IX_ChangeProposals_AgentRunId",
            schema: "agents",
            table: "ChangeProposals",
            column: "AgentRunId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Checkpoints_AuthorUserId",
            schema: "tasks",
            table: "Checkpoints",
            column: "AuthorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Checkpoints_TaskItemId",
            schema: "tasks",
            table: "Checkpoints",
            column: "TaskItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Comments_AuthorUserId",
            schema: "tasks",
            table: "Comments",
            column: "AuthorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Comments_ReplyTo",
            schema: "tasks",
            table: "Comments",
            column: "ReplyTo");

        migrationBuilder.CreateIndex(
            name: "IX_Comments_TaskItemId",
            schema: "tasks",
            table: "Comments",
            column: "TaskItemId");

        migrationBuilder.CreateIndex(
            name: "IX_ProjectAccess_GrantedBy",
            schema: "projects",
            table: "ProjectAccess",
            column: "GrantedBy");

        migrationBuilder.CreateIndex(
            name: "IX_ProjectAccess_TeamId",
            schema: "projects",
            table: "ProjectAccess",
            column: "TeamId");

        migrationBuilder.CreateIndex(
            name: "IX_Projects_Key",
            schema: "projects",
            table: "Projects",
            column: "Key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Reassignments_ByUserId",
            schema: "tasks",
            table: "Reassignments",
            column: "ByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Reassignments_FromUserId",
            schema: "tasks",
            table: "Reassignments",
            column: "FromUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Reassignments_TaskItemId",
            schema: "tasks",
            table: "Reassignments",
            column: "TaskItemId");

        migrationBuilder.CreateIndex(
            name: "IX_Reassignments_ToUserId",
            schema: "tasks",
            table: "Reassignments",
            column: "ToUserId");

        migrationBuilder.CreateIndex(
            name: "IX_RefinementQuestions_AnswerCommentId",
            schema: "agents",
            table: "RefinementQuestions",
            column: "AnswerCommentId");

        migrationBuilder.CreateIndex(
            name: "IX_RefinementQuestions_QuestionCommentId",
            schema: "agents",
            table: "RefinementQuestions",
            column: "QuestionCommentId");

        migrationBuilder.CreateIndex(
            name: "IX_RefinementQuestions_RefinementRoundId",
            schema: "agents",
            table: "RefinementQuestions",
            column: "RefinementRoundId");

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
            name: "IX_RefinementRounds_TaskItemId_RoundNumber",
            schema: "agents",
            table: "RefinementRounds",
            columns: Columns5,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_TokenHash",
            schema: "identity",
            table: "RefreshTokens",
            column: "TokenHash");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId",
            schema: "identity",
            table: "RefreshTokens",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_RepositoryLinks_ProjectId",
            schema: "projects",
            table: "RepositoryLinks",
            column: "ProjectId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StageExecutions_AgentRunId",
            schema: "agents",
            table: "StageExecutions",
            column: "AgentRunId");

        migrationBuilder.CreateIndex(
            name: "IX_TaskItems_ProjectId_Number",
            schema: "tasks",
            table: "TaskItems",
            columns: Columns6,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TaskItems_ProjectId_Status_Position",
            schema: "tasks",
            table: "TaskItems",
            columns: Columns7);

        migrationBuilder.CreateIndex(
            name: "IX_TaskItems_ReporterUserId",
            schema: "tasks",
            table: "TaskItems",
            column: "ReporterUserId");

        migrationBuilder.CreateIndex(
            name: "IX_TaskLinks_SourceTaskId_TargetTaskId_LinkType",
            schema: "tasks",
            table: "TaskLinks",
            columns: Columns8,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TaskLinks_TargetTaskId",
            schema: "tasks",
            table: "TaskLinks",
            column: "TargetTaskId");

        migrationBuilder.CreateIndex(
            name: "IX_TaskSummaries_AuthorUserId",
            schema: "tasks",
            table: "TaskSummaries",
            column: "AuthorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_TaskSummaries_RunId",
            schema: "tasks",
            table: "TaskSummaries",
            column: "RunId");

        migrationBuilder.CreateIndex(
            name: "IX_TaskSummaries_TaskItemId",
            schema: "tasks",
            table: "TaskSummaries",
            column: "TaskItemId");

        migrationBuilder.CreateIndex(
            name: "IX_TeamMembers_UserId",
            schema: "identity",
            table: "TeamMembers",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Teams_Name",
            schema: "identity",
            table: "Teams",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            schema: "identity",
            table: "Users",
            column: "Email",
            unique: true);

        // Hand-written (carried over from the SQL Server InitialCreate): EF Core cannot model an FK on the optional Assignee actor
        // (see EntityTypeBuilderExtensions.HasActor and docs/db/schema.md). Keep it when this migration is regenerated.
        migrationBuilder.CreateIndex(
            name: "IX_TaskItems_AssigneeUserId",
            schema: "tasks",
            table: "TaskItems",
            column: "AssigneeUserId");

        migrationBuilder.AddForeignKey(
            name: "FK_TaskItems_Users_AssigneeUserId",
            schema: "tasks",
            table: "TaskItems",
            column: "AssigneeUserId",
            principalSchema: "identity",
            principalTable: "Users",
            principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_TaskItems_Users_AssigneeUserId",
            schema: "tasks",
            table: "TaskItems");

        migrationBuilder.DropIndex(
            name: "IX_TaskItems_AssigneeUserId",
            schema: "tasks",
            table: "TaskItems");

        migrationBuilder.DropTable(
            name: "ActivityEntries",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "AiProviderConfigs",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "Attachments",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "ChangeProposals",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "Checkpoints",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "ProjectAccess",
            schema: "projects");

        migrationBuilder.DropTable(
            name: "Reassignments",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "RefinementQuestions",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "RefreshTokens",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "RepositoryBranches",
            schema: "projects");

        migrationBuilder.DropTable(
            name: "StageExecutions",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "TaskLinks",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "TaskSummaries",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "TeamMembers",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "Comments",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "RefinementRounds",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "RepositoryLinks",
            schema: "projects");

        migrationBuilder.DropTable(
            name: "Teams",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "AgentRuns",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "TaskItems",
            schema: "tasks");

        migrationBuilder.DropTable(
            name: "Projects",
            schema: "projects");

        migrationBuilder.DropTable(
            name: "Users",
            schema: "identity");
    }
}
