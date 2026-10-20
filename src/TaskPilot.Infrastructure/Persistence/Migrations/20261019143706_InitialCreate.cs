using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskPilot.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    private static readonly string[] Columns1 = ["TaskItemId", "OccurredAt"];
    private static readonly string[] Columns2 = ["TaskItemId", "Status"];
    private static readonly string[] Columns3 = ["TaskItemId", "RoundNumber"];
    private static readonly string[] Columns4 = ["ProjectId", "Number"];
    private static readonly string[] Columns5 = ["ProjectId", "Status", "Position"];
    private static readonly string[] Columns6 = ["SourceTaskId", "TargetTaskId", "LinkType"];
    private static readonly bool[] Descending7 = [false, true];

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

        migrationBuilder.CreateTable(
            name: "Projects",
            schema: "projects",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Description = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                Archived = table.Column<bool>(type: "bit", nullable: false),
                NextTaskNumber = table.Column<int>(type: "int", nullable: false),
                Key = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Projects", x => x.Id);
                table.CheckConstraint("CK_Projects_NextTaskNumber", "[NextTaskNumber] >= 1");
            });

        migrationBuilder.CreateTable(
            name: "Teams",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Role = table.Column<byte>(type: "tinyint", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
                table.CheckConstraint("CK_Users_Role", "[Role] IN (0, 1)");
            });

        migrationBuilder.CreateTable(
            name: "RepositoryLinks",
            schema: "projects",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LastSyncedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CredentialCiphertext = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                DefaultBranch = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                Url = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RepositoryLinks", x => x.Id);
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                Model = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Endpoint = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                MaxTokensPerRun = table.Column<int>(type: "int", nullable: false),
                UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                ApiKeyCiphertext = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AiProviderConfigs", x => x.Id);
                table.CheckConstraint("CK_AiProviderConfigs_Kind", "[Kind] IN (0, 1)");
                table.CheckConstraint("CK_AiProviderConfigs_MaxTokensPerRun", "[MaxTokensPerRun] > 0");
                table.CheckConstraint("CK_AiProviderConfigs_Singleton", "[Id] = 'a1b2c3d4-0000-4000-8000-000000000001'");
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
                TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GrantedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false)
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenHash = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                ReplacedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Number = table.Column<int>(type: "int", nullable: false),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ReportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                ResolvedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                Score = table.Column<byte>(type: "tinyint", nullable: true),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                Position = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                ReporterUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                AssigneeKind = table.Column<byte>(type: "tinyint", nullable: true),
                AssigneeUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                BlockedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                BlockedText = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                ReporterKind = table.Column<byte>(type: "tinyint", nullable: false),
                WorkingBranch = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskItems", x => x.Id);
                table.CheckConstraint("CK_TaskItems_Assignee", "([AssigneeKind] IS NULL AND [AssigneeUserId] IS NULL) OR ([AssigneeKind] = 0 AND [AssigneeUserId] IS NOT NULL) OR ([AssigneeKind] <> 0 AND [AssigneeUserId] IS NULL)");
                table.CheckConstraint("CK_TaskItems_Blocked", "([BlockedText] IS NULL AND [BlockedAt] IS NULL) OR ([BlockedText] IS NOT NULL AND [BlockedAt] IS NOT NULL)");
                table.CheckConstraint("CK_TaskItems_Reporter", "([ReporterKind] = 0 AND [ReporterUserId] IS NOT NULL) OR ([ReporterKind] <> 0 AND [ReporterUserId] IS NULL)");
                table.CheckConstraint("CK_TaskItems_Score", "[Score] IN (1, 2, 3, 5, 8, 13)");
                table.CheckConstraint("CK_TaskItems_Status", "[Status] IN (0, 1, 2, 3, 4)");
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
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                JoinedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false)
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
            name: "ActivityEntries",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Type = table.Column<byte>(type: "tinyint", nullable: false),
                Data = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                ActorKind = table.Column<byte>(type: "tinyint", nullable: false),
                TokensIn = table.Column<long>(type: "bigint", nullable: true),
                TokensOut = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ActivityEntries", x => x.Id);
                table.CheckConstraint("CK_ActivityEntries_Actor", "([ActorKind] = 0 AND [ActorUserId] IS NOT NULL) OR ([ActorKind] <> 0 AND [ActorUserId] IS NULL)");
                table.CheckConstraint("CK_ActivityEntries_Tokens", "([TokensIn] IS NULL AND [TokensOut] IS NULL) OR ([TokensIn] IS NOT NULL AND [TokensOut] IS NOT NULL)");
                table.CheckConstraint("CK_ActivityEntries_Type", "[Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9)");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                QueuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                TokenBudget = table.Column<int>(type: "int", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                FinishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                FailureReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                ReviewCycles = table.Column<int>(type: "int", nullable: false),
                TestCycles = table.Column<int>(type: "int", nullable: false),
                NextStage = table.Column<byte>(type: "tinyint", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                LimitsMaxReviewCycles = table.Column<int>(type: "int", nullable: false),
                LimitsMaxStageExecutions = table.Column<int>(type: "int", nullable: false),
                LimitsMaxTestCycles = table.Column<int>(type: "int", nullable: false),
                TokensIn = table.Column<long>(type: "bigint", nullable: false),
                TokensOut = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentRuns", x => x.Id);
                table.CheckConstraint("CK_AgentRuns_Kind", "[Kind] IN (0, 1)");
                table.CheckConstraint("CK_AgentRuns_NextStage", "[NextStage] IN (0, 1, 2, 3, 4)");
                table.CheckConstraint("CK_AgentRuns_Status", "[Status] IN (0, 1, 2, 3, 4, 5)");
                table.ForeignKey(
                    name: "FK_AgentRuns_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "Attachments",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                StorageKey = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                UploadedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Attachments", x => x.Id);
                table.CheckConstraint("CK_Attachments_SizeBytes", "[SizeBytes] > 0");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                Note = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                At = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                AuthorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AuthorKind = table.Column<byte>(type: "tinyint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Checkpoints", x => x.Id);
                table.CheckConstraint("CK_Checkpoints_Author", "([AuthorKind] = 0 AND [AuthorUserId] IS NOT NULL) OR ([AuthorKind] <> 0 AND [AuthorUserId] IS NULL)");
                table.CheckConstraint("CK_Checkpoints_Kind", "[Kind] IN (0, 1, 2)");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                EditedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                ReplyTo = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AuthorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AuthorKind = table.Column<byte>(type: "tinyint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Comments", x => x.Id);
                table.CheckConstraint("CK_Comments_Author", "([AuthorKind] = 0 AND [AuthorUserId] IS NOT NULL) OR ([AuthorKind] <> 0 AND [AuthorUserId] IS NULL)");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ContextNote = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                Instruction = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                At = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                ByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                FromUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ToUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Branch = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                ByKind = table.Column<byte>(type: "tinyint", nullable: false),
                FromKind = table.Column<byte>(type: "tinyint", nullable: false),
                ToKind = table.Column<byte>(type: "tinyint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Reassignments", x => x.Id);
                table.CheckConstraint("CK_Reassignments_By", "([ByKind] = 0 AND [ByUserId] IS NOT NULL) OR ([ByKind] <> 0 AND [ByUserId] IS NULL)");
                table.CheckConstraint("CK_Reassignments_From", "([FromKind] = 0 AND [FromUserId] IS NOT NULL) OR ([FromKind] <> 0 AND [FromUserId] IS NULL)");
                table.CheckConstraint("CK_Reassignments_To", "([ToKind] = 0 AND [ToUserId] IS NOT NULL) OR ([ToKind] <> 0 AND [ToUserId] IS NULL)");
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
            name: "RefinementRounds",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoundNumber = table.Column<int>(type: "int", nullable: false),
                ProposedScore = table.Column<byte>(type: "tinyint", nullable: false),
                Outcome = table.Column<byte>(type: "tinyint", nullable: false),
                ConfirmedScore = table.Column<byte>(type: "tinyint", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                EvaluatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefinementRounds", x => x.Id);
                table.CheckConstraint("CK_RefinementRounds_ConfirmedScore", "[ConfirmedScore] IN (1, 2, 3, 5, 8, 13)");
                table.CheckConstraint("CK_RefinementRounds_Outcome", "[Outcome] IN (0, 1, 2)");
                table.CheckConstraint("CK_RefinementRounds_ProposedScore", "[ProposedScore] IN (1, 2, 3, 5, 8, 13)");
                table.CheckConstraint("CK_RefinementRounds_RoundNumber", "[RoundNumber] >= 1");
                table.ForeignKey(
                    name: "FK_RefinementRounds_TaskItems_TaskItemId",
                    column: x => x.TaskItemId,
                    principalSchema: "tasks",
                    principalTable: "TaskItems",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "TaskLinks",
            schema: "tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TargetTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LinkType = table.Column<byte>(type: "tinyint", nullable: false),
                SourceTaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskLinks", x => x.Id);
                table.CheckConstraint("CK_TaskLinks_LinkType", "[LinkType] IN (0, 1, 2)");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Outcome = table.Column<byte>(type: "tinyint", nullable: false),
                At = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                AuthorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                TaskItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AuthorKind = table.Column<byte>(type: "tinyint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TaskSummaries", x => x.Id);
                table.CheckConstraint("CK_TaskSummaries_Author", "([AuthorKind] = 0 AND [AuthorUserId] IS NOT NULL) OR ([AuthorKind] <> 0 AND [AuthorUserId] IS NULL)");
                table.CheckConstraint("CK_TaskSummaries_Outcome", "[Outcome] IN (0, 1, 2)");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Plan = table.Column<string>(type: "nvarchar(max)", nullable: false),
                DesignNotes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Patch = table.Column<string>(type: "nvarchar(max)", nullable: false),
                TestSummary = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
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
            name: "StageExecutions",
            schema: "agents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Stage = table.Column<byte>(type: "tinyint", nullable: false),
                Cycle = table.Column<int>(type: "int", nullable: false),
                Output = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Outcome = table.Column<byte>(type: "tinyint", nullable: false),
                Findings = table.Column<byte>(type: "tinyint", nullable: false),
                At = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokensIn = table.Column<long>(type: "bigint", nullable: false),
                TokensOut = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StageExecutions", x => x.Id);
                table.CheckConstraint("CK_StageExecutions_Findings", "[Findings] BETWEEN 0 AND 7");
                table.CheckConstraint("CK_StageExecutions_Outcome", "[Outcome] IN (0, 1, 2)");
                table.CheckConstraint("CK_StageExecutions_Stage", "[Stage] IN (0, 1, 2, 3, 4)");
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
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                QuestionCommentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AnswerCommentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AnsweredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                RefinementRoundId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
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
            descending: Descending7);

        migrationBuilder.CreateIndex(
            name: "IX_AgentRuns_TaskItemId_Status",
            schema: "agents",
            table: "AgentRuns",
            columns: Columns2);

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
            name: "IX_RefinementRounds_TaskItemId_RoundNumber",
            schema: "agents",
            table: "RefinementRounds",
            columns: Columns3,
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
            columns: Columns4,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TaskItems_ProjectId_Status_Position",
            schema: "tasks",
            table: "TaskItems",
            columns: Columns5);

        migrationBuilder.CreateIndex(
            name: "IX_TaskItems_ReporterUserId",
            schema: "tasks",
            table: "TaskItems",
            column: "ReporterUserId");

        migrationBuilder.CreateIndex(
            name: "IX_TaskLinks_SourceTaskId_TargetTaskId_LinkType",
            schema: "tasks",
            table: "TaskLinks",
            columns: Columns6,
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

        // Hand-written: EF Core 10.0.13 cannot model an FK on the optional Assignee actor (see docs/db/schema.md).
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
            name: "RepositoryLinks",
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
            name: "AgentRuns",
            schema: "agents");

        migrationBuilder.DropTable(
            name: "Teams",
            schema: "identity");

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
