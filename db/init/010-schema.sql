CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'tasks') THEN
            CREATE SCHEMA tasks;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'agents') THEN
            CREATE SCHEMA agents;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'projects') THEN
            CREATE SCHEMA projects;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'identity') THEN
            CREATE SCHEMA identity;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE COLLATION case_insensitive (LOCALE = 'und-u-ks-level2',
        PROVIDER = icu,
        DETERMINISTIC = False
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE projects."Projects" (
        "Id" uuid NOT NULL,
        "Description" character varying(4000) NOT NULL,
        "CreatedAt" timestamp(3) with time zone NOT NULL,
        "Archived" boolean NOT NULL,
        "NextTaskNumber" integer NOT NULL,
        "Key" character varying(10) NOT NULL,
        "Name" character varying(100) COLLATE "und-x-icu" NOT NULL,
        CONSTRAINT "PK_Projects" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Projects_NextTaskNumber" CHECK ("NextTaskNumber" >= 1)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE identity."Teams" (
        "Id" uuid NOT NULL,
        "Name" character varying(100) COLLATE case_insensitive NOT NULL,
        CONSTRAINT "PK_Teams" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE identity."Users" (
        "Id" uuid NOT NULL,
        "Role" smallint NOT NULL,
        "IsActive" boolean NOT NULL,
        "CreatedAt" timestamp(3) with time zone NOT NULL,
        "Email" character varying(254) NOT NULL,
        "DisplayName" character varying(100) COLLATE "und-x-icu" NOT NULL,
        "PasswordHash" character varying(512) NOT NULL,
        CONSTRAINT "PK_Users" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Users_Role" CHECK ("Role" IN (0, 1))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE projects."RepositoryLinks" (
        "Id" uuid NOT NULL,
        "SyncStatus" smallint NOT NULL,
        "SyncStateChangedAt" timestamp(3) with time zone,
        "LastSyncedAt" timestamp(3) with time zone,
        "LastSyncError" character varying(500),
        "HeadCommit" character varying(40),
        "RepositorySizeBytes" bigint,
        "ProjectId" uuid NOT NULL,
        "CredentialCiphertext" character varying(4000),
        "DefaultBranch" character varying(255) NOT NULL,
        "Url" character varying(2048) NOT NULL,
        CONSTRAINT "PK_RepositoryLinks" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_RepositoryLinks_SyncStatus" CHECK ("SyncStatus" IN (0, 1, 2, 3, 4)),
        CONSTRAINT "FK_RepositoryLinks_Projects_ProjectId" FOREIGN KEY ("ProjectId") REFERENCES projects."Projects" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE agents."AiProviderConfigs" (
        "Id" uuid NOT NULL,
        "Kind" smallint NOT NULL,
        "Model" character varying(200) NOT NULL,
        "Endpoint" character varying(2048),
        "MaxTokensPerRun" integer NOT NULL,
        "CredentialKind" integer,
        "MaxUsdPerCall" numeric(18,6),
        "UpdatedBy" uuid NOT NULL,
        "UpdatedAt" timestamp(3) with time zone NOT NULL,
        "ApiKeyCiphertext" character varying(4000),
        CONSTRAINT "PK_AiProviderConfigs" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_AiProviderConfigs_CredentialKind" CHECK ("CredentialKind" IN (0, 1)),
        CONSTRAINT "CK_AiProviderConfigs_Kind" CHECK ("Kind" IN (0, 1, 2)),
        CONSTRAINT "CK_AiProviderConfigs_MaxTokensPerRun" CHECK ("MaxTokensPerRun" > 0),
        CONSTRAINT "CK_AiProviderConfigs_Singleton" CHECK ("Id" = 'a1b2c3d4-0000-4000-8000-000000000001'),
        CONSTRAINT "FK_AiProviderConfigs_Users_UpdatedBy" FOREIGN KEY ("UpdatedBy") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE projects."ProjectAccess" (
        "TeamId" uuid NOT NULL,
        "ProjectId" uuid NOT NULL,
        "GrantedBy" uuid NOT NULL,
        "GrantedAt" timestamp(3) with time zone NOT NULL,
        CONSTRAINT "PK_ProjectAccess" PRIMARY KEY ("ProjectId", "TeamId"),
        CONSTRAINT "FK_ProjectAccess_Projects_ProjectId" FOREIGN KEY ("ProjectId") REFERENCES projects."Projects" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_ProjectAccess_Teams_TeamId" FOREIGN KEY ("TeamId") REFERENCES identity."Teams" ("Id"),
        CONSTRAINT "FK_ProjectAccess_Users_GrantedBy" FOREIGN KEY ("GrantedBy") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE identity."RefreshTokens" (
        "Id" uuid NOT NULL,
        "TokenHash" character varying(256) NOT NULL,
        "ExpiresAt" timestamp(3) with time zone NOT NULL,
        "RevokedAt" timestamp(3) with time zone,
        "ReplacedBy" uuid,
        "UserId" uuid NOT NULL,
        CONSTRAINT "PK_RefreshTokens" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_RefreshTokens_Users_UserId" FOREIGN KEY ("UserId") REFERENCES identity."Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."TaskItems" (
        "Id" uuid NOT NULL,
        "ProjectId" uuid NOT NULL,
        "Number" integer NOT NULL,
        "Title" character varying(200) NOT NULL,
        "Description" text NOT NULL,
        "ReportedAt" timestamp(3) with time zone NOT NULL,
        "UpdatedAt" timestamp(3) with time zone NOT NULL,
        "ResolvedAt" timestamp(3) with time zone,
        "Score" smallint,
        "Status" smallint NOT NULL,
        "Position" numeric(28,10) NOT NULL,
        "ReporterUserId" uuid,
        "AssigneeKind" smallint,
        "AssigneeUserId" uuid,
        "BlockedAt" timestamp(3) with time zone,
        "BlockedByAgent" boolean,
        "BlockedText" character varying(1000),
        "ReporterKind" smallint NOT NULL,
        "WorkingBranch" character varying(255),
        CONSTRAINT "PK_TaskItems" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_TaskItems_Assignee" CHECK (("AssigneeKind" IS NULL AND "AssigneeUserId" IS NULL) OR ("AssigneeKind" = 0 AND "AssigneeUserId" IS NOT NULL) OR ("AssigneeKind" <> 0 AND "AssigneeUserId" IS NULL)),
        CONSTRAINT "CK_TaskItems_Blocked" CHECK (("BlockedText" IS NULL AND "BlockedAt" IS NULL) OR ("BlockedText" IS NOT NULL AND "BlockedAt" IS NOT NULL)),
        CONSTRAINT "CK_TaskItems_Reporter" CHECK (("ReporterKind" = 0 AND "ReporterUserId" IS NOT NULL) OR ("ReporterKind" <> 0 AND "ReporterUserId" IS NULL)),
        CONSTRAINT "CK_TaskItems_Score" CHECK ("Score" IN (1, 2, 3, 5, 8, 13)),
        CONSTRAINT "CK_TaskItems_Status" CHECK ("Status" IN (0, 1, 2, 3, 4)),
        CONSTRAINT "FK_TaskItems_Projects_ProjectId" FOREIGN KEY ("ProjectId") REFERENCES projects."Projects" ("Id"),
        CONSTRAINT "FK_TaskItems_Users_ReporterUserId" FOREIGN KEY ("ReporterUserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE identity."TeamMembers" (
        "UserId" uuid NOT NULL,
        "TeamId" uuid NOT NULL,
        "JoinedAt" timestamp(3) with time zone NOT NULL,
        CONSTRAINT "PK_TeamMembers" PRIMARY KEY ("TeamId", "UserId"),
        CONSTRAINT "FK_TeamMembers_Teams_TeamId" FOREIGN KEY ("TeamId") REFERENCES identity."Teams" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_TeamMembers_Users_UserId" FOREIGN KEY ("UserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE projects."RepositoryBranches" (
        "Name" character varying(255) COLLATE "C" NOT NULL,
        "RepositoryLinkId" uuid NOT NULL,
        "HeadCommit" character varying(40) NOT NULL,
        "LastCommitAt" timestamp(3) with time zone NOT NULL,
        CONSTRAINT "PK_RepositoryBranches" PRIMARY KEY ("RepositoryLinkId", "Name"),
        CONSTRAINT "FK_RepositoryBranches_RepositoryLinks_RepositoryLinkId" FOREIGN KEY ("RepositoryLinkId") REFERENCES projects."RepositoryLinks" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."ActivityEntries" (
        "Id" uuid NOT NULL,
        "TaskItemId" uuid NOT NULL,
        "Type" smallint NOT NULL,
        "Data" text NOT NULL,
        "Model" character varying(200),
        "EstimatedCostUsd" numeric(18,6),
        "OccurredAt" timestamp(3) with time zone NOT NULL,
        "ActorUserId" uuid,
        "ActorKind" smallint NOT NULL,
        "TokensIn" bigint,
        "TokensOut" bigint,
        CONSTRAINT "PK_ActivityEntries" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_ActivityEntries_Actor" CHECK (("ActorKind" = 0 AND "ActorUserId" IS NOT NULL) OR ("ActorKind" <> 0 AND "ActorUserId" IS NULL)),
        CONSTRAINT "CK_ActivityEntries_EstimatedCostUsd" CHECK ("EstimatedCostUsd" IS NULL OR "EstimatedCostUsd" >= 0),
        CONSTRAINT "CK_ActivityEntries_Tokens" CHECK (("TokensIn" IS NULL AND "TokensOut" IS NULL) OR ("TokensIn" IS NOT NULL AND "TokensOut" IS NOT NULL)),
        CONSTRAINT "CK_ActivityEntries_Type" CHECK ("Type" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20)),
        CONSTRAINT "FK_ActivityEntries_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id"),
        CONSTRAINT "FK_ActivityEntries_Users_ActorUserId" FOREIGN KEY ("ActorUserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE agents."AgentRuns" (
        "Id" uuid NOT NULL,
        "TaskItemId" uuid NOT NULL,
        "Kind" smallint NOT NULL,
        "Status" smallint NOT NULL,
        "QueuedAt" timestamp(3) with time zone NOT NULL,
        "TokenBudget" integer NOT NULL,
        "ReportedCostUsd" numeric(18,6),
        "Trigger" integer NOT NULL DEFAULT 0,
        "RetryOf" uuid,
        "FailureDetail" character varying(500),
        "StartedAt" timestamp(3) with time zone,
        "FinishedAt" timestamp(3) with time zone,
        "FailureReason" character varying(2000),
        "EscalationKind" smallint,
        "Attempt" integer NOT NULL,
        "ReviewCycles" integer NOT NULL,
        "TestCycles" integer NOT NULL,
        "NextStage" smallint,
        "BaseCommit" character(40),
        "LastHeartbeatAt" timestamp(3) with time zone,
        "Model" character varying(200),
        "PromptTemplate" character varying(100),
        "CancellationRequestedAt" timestamp(3) with time zone,
        "CancellationRequestedBy" uuid,
        "Branch" character varying(255),
        "LimitsMaxAttempts" integer NOT NULL,
        "LimitsMaxReviewCycles" integer NOT NULL,
        "LimitsMaxStageExecutions" integer NOT NULL,
        "LimitsMaxTestCycles" integer NOT NULL,
        "Limits_Profile" smallint NOT NULL,
        "TokensIn" bigint NOT NULL,
        "TokensOut" bigint NOT NULL,
        CONSTRAINT "PK_AgentRuns" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_AgentRuns_Attempt" CHECK ("Attempt" >= 0),
        CONSTRAINT "CK_AgentRuns_EscalationKind" CHECK ("EscalationKind" IN (0, 1, 2, 3, 4, 5)),
        CONSTRAINT "CK_AgentRuns_Kind" CHECK ("Kind" IN (0, 1)),
        CONSTRAINT "CK_AgentRuns_NextStage" CHECK ("NextStage" IN (0, 1, 2, 3, 4)),
        CONSTRAINT "CK_AgentRuns_Status" CHECK ("Status" IN (0, 1, 2, 3, 4, 5)),
        CONSTRAINT "CK_AgentRuns_Trigger" CHECK ("Trigger" IN (0, 1)),
        CONSTRAINT "FK_AgentRuns_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id"),
        CONSTRAINT "FK_AgentRuns_Users_CancellationRequestedBy" FOREIGN KEY ("CancellationRequestedBy") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."Attachments" (
        "Id" uuid NOT NULL,
        "FileName" character varying(255) NOT NULL,
        "ContentType" character varying(255) NOT NULL,
        "SizeBytes" bigint NOT NULL,
        "StorageKey" character varying(1024) NOT NULL,
        "UploadedBy" uuid NOT NULL,
        "UploadedAt" timestamp(3) with time zone NOT NULL,
        "TaskItemId" uuid NOT NULL,
        CONSTRAINT "PK_Attachments" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Attachments_SizeBytes" CHECK ("SizeBytes" > 0),
        CONSTRAINT "FK_Attachments_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_Attachments_Users_UploadedBy" FOREIGN KEY ("UploadedBy") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."Checkpoints" (
        "Id" uuid NOT NULL,
        "Kind" smallint NOT NULL,
        "Note" character varying(4000) NOT NULL,
        "At" timestamp(3) with time zone NOT NULL,
        "AuthorUserId" uuid,
        "TaskItemId" uuid NOT NULL,
        "AuthorKind" smallint NOT NULL,
        CONSTRAINT "PK_Checkpoints" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Checkpoints_Author" CHECK (("AuthorKind" = 0 AND "AuthorUserId" IS NOT NULL) OR ("AuthorKind" <> 0 AND "AuthorUserId" IS NULL)),
        CONSTRAINT "CK_Checkpoints_Kind" CHECK ("Kind" IN (0, 1, 2)),
        CONSTRAINT "FK_Checkpoints_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_Checkpoints_Users_AuthorUserId" FOREIGN KEY ("AuthorUserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."Comments" (
        "Id" uuid NOT NULL,
        "Body" text NOT NULL,
        "CreatedAt" timestamp(3) with time zone NOT NULL,
        "EditedAt" timestamp(3) with time zone,
        "ReplyTo" uuid,
        "AuthorUserId" uuid,
        "TaskItemId" uuid NOT NULL,
        "AuthorKind" smallint NOT NULL,
        CONSTRAINT "PK_Comments" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Comments_Author" CHECK (("AuthorKind" = 0 AND "AuthorUserId" IS NOT NULL) OR ("AuthorKind" <> 0 AND "AuthorUserId" IS NULL)),
        CONSTRAINT "FK_Comments_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_Comments_Users_AuthorUserId" FOREIGN KEY ("AuthorUserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."Reassignments" (
        "Id" uuid NOT NULL,
        "ContextNote" character varying(4000),
        "Instruction" character varying(4000),
        "At" timestamp(3) with time zone NOT NULL,
        "ByUserId" uuid,
        "FromUserId" uuid,
        "TaskItemId" uuid NOT NULL,
        "ToUserId" uuid,
        "Branch" character varying(255) NOT NULL,
        "ByKind" smallint NOT NULL,
        "FromKind" smallint NOT NULL,
        "ToKind" smallint NOT NULL,
        CONSTRAINT "PK_Reassignments" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Reassignments_By" CHECK (("ByKind" = 0 AND "ByUserId" IS NOT NULL) OR ("ByKind" <> 0 AND "ByUserId" IS NULL)),
        CONSTRAINT "CK_Reassignments_From" CHECK (("FromKind" = 0 AND "FromUserId" IS NOT NULL) OR ("FromKind" <> 0 AND "FromUserId" IS NULL)),
        CONSTRAINT "CK_Reassignments_To" CHECK (("ToKind" = 0 AND "ToUserId" IS NOT NULL) OR ("ToKind" <> 0 AND "ToUserId" IS NULL)),
        CONSTRAINT "FK_Reassignments_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_Reassignments_Users_ByUserId" FOREIGN KEY ("ByUserId") REFERENCES identity."Users" ("Id"),
        CONSTRAINT "FK_Reassignments_Users_FromUserId" FOREIGN KEY ("FromUserId") REFERENCES identity."Users" ("Id"),
        CONSTRAINT "FK_Reassignments_Users_ToUserId" FOREIGN KEY ("ToUserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."TaskLinks" (
        "Id" uuid NOT NULL,
        "TargetTaskId" uuid NOT NULL,
        "LinkType" smallint NOT NULL,
        "SourceTaskId" uuid NOT NULL,
        CONSTRAINT "PK_TaskLinks" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_TaskLinks_LinkType" CHECK ("LinkType" IN (0, 1, 2)),
        CONSTRAINT "FK_TaskLinks_TaskItems_SourceTaskId" FOREIGN KEY ("SourceTaskId") REFERENCES tasks."TaskItems" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_TaskLinks_TaskItems_TargetTaskId" FOREIGN KEY ("TargetTaskId") REFERENCES tasks."TaskItems" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE tasks."TaskSummaries" (
        "Id" uuid NOT NULL,
        "Body" character varying(4000) NOT NULL,
        "Outcome" smallint NOT NULL,
        "At" timestamp(3) with time zone NOT NULL,
        "RunId" uuid,
        "AuthorUserId" uuid,
        "TaskItemId" uuid NOT NULL,
        "AuthorKind" smallint NOT NULL,
        CONSTRAINT "PK_TaskSummaries" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_TaskSummaries_Author" CHECK (("AuthorKind" = 0 AND "AuthorUserId" IS NOT NULL) OR ("AuthorKind" <> 0 AND "AuthorUserId" IS NULL)),
        CONSTRAINT "CK_TaskSummaries_Outcome" CHECK ("Outcome" IN (0, 1, 2)),
        CONSTRAINT "FK_TaskSummaries_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_TaskSummaries_Users_AuthorUserId" FOREIGN KEY ("AuthorUserId") REFERENCES identity."Users" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE agents."ChangeProposals" (
        "Id" uuid NOT NULL,
        "Plan" text NOT NULL,
        "DesignNotes" text NOT NULL,
        "Patch" text NOT NULL,
        "TestSummary" text NOT NULL,
        "EditsJson" text NOT NULL,
        "BaseCommit" character(40) NOT NULL,
        "CreatedAt" timestamp(3) with time zone NOT NULL,
        "AgentRunId" uuid NOT NULL,
        "Branch" character varying(255) NOT NULL,
        CONSTRAINT "PK_ChangeProposals" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ChangeProposals_AgentRuns_AgentRunId" FOREIGN KEY ("AgentRunId") REFERENCES agents."AgentRuns" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE agents."RefinementRounds" (
        "Id" uuid NOT NULL,
        "TaskItemId" uuid NOT NULL,
        "RoundNumber" integer NOT NULL,
        "ProposedScore" smallint NOT NULL,
        "Outcome" smallint NOT NULL,
        "ConfirmedScore" smallint,
        "CreatedAt" timestamp(3) with time zone NOT NULL,
        "EvaluatedAt" timestamp(3) with time zone,
        "SupersededAt" timestamp(3) with time zone,
        "StartedByRetry" boolean NOT NULL DEFAULT FALSE,
        "Rationale" character varying(2000) NOT NULL,
        "ProducedByRunId" uuid,
        "EvaluationRationale" character varying(2000),
        "EvaluatedByRunId" uuid,
        CONSTRAINT "PK_RefinementRounds" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_RefinementRounds_ConfirmedScore" CHECK ("ConfirmedScore" IN (1, 2, 3, 5, 8, 13)),
        CONSTRAINT "CK_RefinementRounds_Outcome" CHECK ("Outcome" IN (0, 1, 2)),
        CONSTRAINT "CK_RefinementRounds_ProposedScore" CHECK ("ProposedScore" IN (1, 2, 3, 5, 8, 13)),
        CONSTRAINT "CK_RefinementRounds_RoundNumber" CHECK ("RoundNumber" >= 1),
        CONSTRAINT "FK_RefinementRounds_AgentRuns_EvaluatedByRunId" FOREIGN KEY ("EvaluatedByRunId") REFERENCES agents."AgentRuns" ("Id"),
        CONSTRAINT "FK_RefinementRounds_AgentRuns_ProducedByRunId" FOREIGN KEY ("ProducedByRunId") REFERENCES agents."AgentRuns" ("Id"),
        CONSTRAINT "FK_RefinementRounds_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE agents."StageExecutions" (
        "Id" uuid NOT NULL,
        "Stage" smallint NOT NULL,
        "Cycle" integer NOT NULL,
        "Output" text NOT NULL,
        "Outcome" smallint NOT NULL,
        "Findings" smallint NOT NULL,
        "At" timestamp(3) with time zone NOT NULL,
        "PromptTemplate" character varying(100),
        "AgentRunId" uuid NOT NULL,
        "TokensIn" bigint NOT NULL,
        "TokensOut" bigint NOT NULL,
        CONSTRAINT "PK_StageExecutions" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_StageExecutions_Findings" CHECK ("Findings" BETWEEN 0 AND 7),
        CONSTRAINT "CK_StageExecutions_Outcome" CHECK ("Outcome" IN (0, 1, 2, 3)),
        CONSTRAINT "CK_StageExecutions_Stage" CHECK ("Stage" IN (0, 1, 2, 3, 4)),
        CONSTRAINT "FK_StageExecutions_AgentRuns_AgentRunId" FOREIGN KEY ("AgentRunId") REFERENCES agents."AgentRuns" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE TABLE agents."RefinementQuestions" (
        "Id" uuid NOT NULL,
        "Text" character varying(2000) NOT NULL,
        "QuestionCommentId" uuid NOT NULL,
        "AnswerCommentId" uuid,
        "AnsweredAt" timestamp(3) with time zone,
        "RefinementRoundId" uuid NOT NULL,
        CONSTRAINT "PK_RefinementQuestions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_RefinementQuestions_Comments_AnswerCommentId" FOREIGN KEY ("AnswerCommentId") REFERENCES tasks."Comments" ("Id"),
        CONSTRAINT "FK_RefinementQuestions_Comments_QuestionCommentId" FOREIGN KEY ("QuestionCommentId") REFERENCES tasks."Comments" ("Id"),
        CONSTRAINT "FK_RefinementQuestions_RefinementRounds_RefinementRoundId" FOREIGN KEY ("RefinementRoundId") REFERENCES agents."RefinementRounds" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_ActivityEntries_ActorUserId" ON tasks."ActivityEntries" ("ActorUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_ActivityEntries_TaskItemId_OccurredAt" ON tasks."ActivityEntries" ("TaskItemId", "OccurredAt" DESC);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_AgentRuns_CancellationRequestedBy" ON agents."AgentRuns" ("CancellationRequestedBy");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_AgentRuns_Status_QueuedAt" ON agents."AgentRuns" ("Status", "QueuedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_AgentRuns_TaskItemId_Status" ON agents."AgentRuns" ("TaskItemId", "Status");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "UX_AgentRuns_TaskItemId_Active" ON agents."AgentRuns" ("TaskItemId") WHERE "Status" IN (0, 1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_AiProviderConfigs_UpdatedBy" ON agents."AiProviderConfigs" ("UpdatedBy");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Attachments_TaskItemId" ON tasks."Attachments" ("TaskItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Attachments_UploadedBy" ON tasks."Attachments" ("UploadedBy");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_ChangeProposals_AgentRunId" ON agents."ChangeProposals" ("AgentRunId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Checkpoints_AuthorUserId" ON tasks."Checkpoints" ("AuthorUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Checkpoints_TaskItemId" ON tasks."Checkpoints" ("TaskItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Comments_AuthorUserId" ON tasks."Comments" ("AuthorUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Comments_ReplyTo" ON tasks."Comments" ("ReplyTo");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Comments_TaskItemId" ON tasks."Comments" ("TaskItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_ProjectAccess_GrantedBy" ON projects."ProjectAccess" ("GrantedBy");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_ProjectAccess_TeamId" ON projects."ProjectAccess" ("TeamId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_Projects_Key" ON projects."Projects" ("Key");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Reassignments_ByUserId" ON tasks."Reassignments" ("ByUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Reassignments_FromUserId" ON tasks."Reassignments" ("FromUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Reassignments_TaskItemId" ON tasks."Reassignments" ("TaskItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_Reassignments_ToUserId" ON tasks."Reassignments" ("ToUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefinementQuestions_AnswerCommentId" ON agents."RefinementQuestions" ("AnswerCommentId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefinementQuestions_QuestionCommentId" ON agents."RefinementQuestions" ("QuestionCommentId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefinementQuestions_RefinementRoundId" ON agents."RefinementQuestions" ("RefinementRoundId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefinementRounds_EvaluatedByRunId" ON agents."RefinementRounds" ("EvaluatedByRunId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefinementRounds_ProducedByRunId" ON agents."RefinementRounds" ("ProducedByRunId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_RefinementRounds_TaskItemId_RoundNumber" ON agents."RefinementRounds" ("TaskItemId", "RoundNumber");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefreshTokens_TokenHash" ON identity."RefreshTokens" ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_RefreshTokens_UserId" ON identity."RefreshTokens" ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_RepositoryLinks_ProjectId" ON projects."RepositoryLinks" ("ProjectId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_StageExecutions_AgentRunId" ON agents."StageExecutions" ("AgentRunId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_TaskItems_ProjectId_Number" ON tasks."TaskItems" ("ProjectId", "Number");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskItems_ProjectId_Status_Position" ON tasks."TaskItems" ("ProjectId", "Status", "Position");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskItems_ReporterUserId" ON tasks."TaskItems" ("ReporterUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_TaskLinks_SourceTaskId_TargetTaskId_LinkType" ON tasks."TaskLinks" ("SourceTaskId", "TargetTaskId", "LinkType");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskLinks_TargetTaskId" ON tasks."TaskLinks" ("TargetTaskId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskSummaries_AuthorUserId" ON tasks."TaskSummaries" ("AuthorUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskSummaries_RunId" ON tasks."TaskSummaries" ("RunId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskSummaries_TaskItemId" ON tasks."TaskSummaries" ("TaskItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TeamMembers_UserId" ON identity."TeamMembers" ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_Teams_Name" ON identity."Teams" ("Name");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE UNIQUE INDEX "IX_Users_Email" ON identity."Users" ("Email");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    CREATE INDEX "IX_TaskItems_AssigneeUserId" ON tasks."TaskItems" ("AssigneeUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    ALTER TABLE tasks."TaskItems" ADD CONSTRAINT "FK_TaskItems_Users_AssigneeUserId" FOREIGN KEY ("AssigneeUserId") REFERENCES identity."Users" ("Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213180258_InitialPostgres') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261213180258_InitialPostgres', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227160048_ActivityTypeUnassignedAndSyncRequested') THEN
    ALTER TABLE tasks."ActivityEntries" DROP CONSTRAINT "CK_ActivityEntries_Type";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227160048_ActivityTypeUnassignedAndSyncRequested') THEN
    ALTER TABLE tasks."ActivityEntries" ADD CONSTRAINT "CK_ActivityEntries_Type" CHECK ("Type" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227160048_ActivityTypeUnassignedAndSyncRequested') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227160048_ActivityTypeUnassignedAndSyncRequested', '10.0.15');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    ALTER TABLE tasks."ActivityEntries" DROP CONSTRAINT "CK_ActivityEntries_Type";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    ALTER TABLE projects."RepositoryLinks" ADD "AllowAgentPush" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    ALTER TABLE projects."RepositoryLinks" ADD "RemoteDefaultBranch" character varying(255);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    CREATE TABLE agents."AgentDeliveries" (
        "Id" uuid NOT NULL,
        "AgentRunId" uuid NOT NULL,
        "TaskItemId" uuid NOT NULL,
        "ProjectId" uuid NOT NULL,
        "RepositoryLinkId" uuid NOT NULL,
        "Branch" character varying(255) COLLATE "C" NOT NULL,
        "TargetBranch" character varying(255) COLLATE "C" NOT NULL,
        "BaseCommit" character varying(40) NOT NULL,
        "CommitSubject" character varying(72) NOT NULL,
        "CommitSha" character varying(40),
        "PullRequestNumber" integer,
        "PullRequestUrl" character varying(2048),
        "Status" smallint NOT NULL,
        "FailureCode" smallint,
        "Attempt" integer NOT NULL,
        "AutomaticAttempts" integer NOT NULL,
        "AttemptStartedAt" timestamp(3) with time zone,
        "CreatedAt" timestamp(3) with time zone NOT NULL,
        "UpdatedAt" timestamp(3) with time zone NOT NULL,
        "PushedAt" timestamp(3) with time zone,
        "RepositoryUrl" character varying(2048) NOT NULL,
        CONSTRAINT "PK_AgentDeliveries" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_AgentDeliveries_Attempt" CHECK ("Attempt" >= 1),
        CONSTRAINT "CK_AgentDeliveries_AutomaticAttempts" CHECK ("AutomaticAttempts" >= 1 AND "AutomaticAttempts" <= 3),
        CONSTRAINT "CK_AgentDeliveries_FailureCode" CHECK ("FailureCode" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19)),
        CONSTRAINT "CK_AgentDeliveries_PullRequest" CHECK (("PullRequestNumber" IS NULL AND "PullRequestUrl" IS NULL) OR ("PullRequestNumber" IS NOT NULL AND "PullRequestNumber" >= 1 AND "PullRequestUrl" IS NOT NULL AND "Status" = 2)),
        CONSTRAINT "CK_AgentDeliveries_PushedCommit" CHECK ("PushedAt" IS NULL OR "CommitSha" IS NOT NULL),
        CONSTRAINT "CK_AgentDeliveries_Status" CHECK ("Status" IN (0, 1, 2, 3, 4)),
        CONSTRAINT "CK_AgentDeliveries_StatusData" CHECK (("Status" = 0 AND "PushedAt" IS NULL AND "FailureCode" IS NULL) OR ("Status" = 1 AND "PushedAt" IS NOT NULL AND ("FailureCode" IS NULL OR "FailureCode" IN (14, 15, 16, 17, 18, 19))) OR ("Status" = 2 AND "PushedAt" IS NOT NULL AND "FailureCode" IS NULL) OR ("Status" = 3 AND "FailureCode" IS NOT NULL AND "FailureCode" = 0) OR ("Status" = 4 AND "FailureCode" IS NOT NULL AND "FailureCode" IN (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 19))),
        CONSTRAINT "FK_AgentDeliveries_AgentRuns_AgentRunId" FOREIGN KEY ("AgentRunId") REFERENCES agents."AgentRuns" ("Id"),
        CONSTRAINT "FK_AgentDeliveries_Projects_ProjectId" FOREIGN KEY ("ProjectId") REFERENCES projects."Projects" ("Id"),
        CONSTRAINT "FK_AgentDeliveries_TaskItems_TaskItemId" FOREIGN KEY ("TaskItemId") REFERENCES tasks."TaskItems" ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    ALTER TABLE tasks."ActivityEntries" ADD CONSTRAINT "CK_ActivityEntries_Type" CHECK ("Type" IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    CREATE UNIQUE INDEX "IX_AgentDeliveries_AgentRunId" ON agents."AgentDeliveries" ("AgentRunId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    CREATE INDEX "IX_AgentDeliveries_ProjectId" ON agents."AgentDeliveries" ("ProjectId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    CREATE INDEX "IX_AgentDeliveries_RepositoryLinkId_Branch_PushedAt" ON agents."AgentDeliveries" ("RepositoryLinkId", "Branch", "PushedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    CREATE INDEX "IX_AgentDeliveries_Status_UpdatedAt" ON agents."AgentDeliveries" ("Status", "UpdatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    CREATE INDEX "IX_AgentDeliveries_TaskItemId_CreatedAt" ON agents."AgentDeliveries" ("TaskItemId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230950_AgentDeliveries') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227230950_AgentDeliveries', '10.0.15');
    END IF;
END $EF$;
COMMIT;

