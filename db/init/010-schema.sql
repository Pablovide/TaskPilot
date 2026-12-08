IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'tasks') IS NULL EXEC(N'CREATE SCHEMA [tasks];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'agents') IS NULL EXEC(N'CREATE SCHEMA [agents];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'projects') IS NULL EXEC(N'CREATE SCHEMA [projects];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'identity') IS NULL EXEC(N'CREATE SCHEMA [identity];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [projects].[Projects] (
        [Id] uniqueidentifier NOT NULL,
        [Description] nvarchar(4000) NOT NULL,
        [CreatedAt] datetimeoffset(3) NOT NULL,
        [Archived] bit NOT NULL,
        [NextTaskNumber] int NOT NULL,
        [Key] nvarchar(10) NOT NULL,
        [Version] rowversion NULL,
        [Name] nvarchar(100) NOT NULL,
        CONSTRAINT [PK_Projects] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Projects_NextTaskNumber] CHECK ([NextTaskNumber] >= 1)
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [identity].[Teams] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Version] rowversion NULL,
        CONSTRAINT [PK_Teams] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [identity].[Users] (
        [Id] uniqueidentifier NOT NULL,
        [Role] tinyint NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetimeoffset(3) NOT NULL,
        [Email] nvarchar(254) NOT NULL,
        [Version] rowversion NULL,
        [DisplayName] nvarchar(100) NOT NULL,
        [PasswordHash] nvarchar(512) NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Users_Role] CHECK ([Role] IN (0, 1))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [projects].[RepositoryLinks] (
        [Id] uniqueidentifier NOT NULL,
        [LastSyncedAt] datetimeoffset(3) NULL,
        [ProjectId] uniqueidentifier NOT NULL,
        [CredentialCiphertext] nvarchar(4000) NULL,
        [DefaultBranch] nvarchar(255) NOT NULL,
        [Url] nvarchar(2048) NOT NULL,
        CONSTRAINT [PK_RepositoryLinks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RepositoryLinks_Projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [projects].[Projects] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [agents].[AiProviderConfigs] (
        [Id] uniqueidentifier NOT NULL,
        [Kind] tinyint NOT NULL,
        [Model] nvarchar(200) NOT NULL,
        [Endpoint] nvarchar(2048) NULL,
        [MaxTokensPerRun] int NOT NULL,
        [UpdatedBy] uniqueidentifier NOT NULL,
        [UpdatedAt] datetimeoffset(3) NOT NULL,
        [Version] rowversion NULL,
        [ApiKeyCiphertext] nvarchar(4000) NULL,
        CONSTRAINT [PK_AiProviderConfigs] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_AiProviderConfigs_Kind] CHECK ([Kind] IN (0, 1)),
        CONSTRAINT [CK_AiProviderConfigs_MaxTokensPerRun] CHECK ([MaxTokensPerRun] > 0),
        CONSTRAINT [CK_AiProviderConfigs_Singleton] CHECK ([Id] = 'a1b2c3d4-0000-4000-8000-000000000001'),
        CONSTRAINT [FK_AiProviderConfigs_Users_UpdatedBy] FOREIGN KEY ([UpdatedBy]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [projects].[ProjectAccess] (
        [TeamId] uniqueidentifier NOT NULL,
        [ProjectId] uniqueidentifier NOT NULL,
        [GrantedBy] uniqueidentifier NOT NULL,
        [GrantedAt] datetimeoffset(3) NOT NULL,
        CONSTRAINT [PK_ProjectAccess] PRIMARY KEY ([ProjectId], [TeamId]),
        CONSTRAINT [FK_ProjectAccess_Projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [projects].[Projects] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ProjectAccess_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [identity].[Teams] ([Id]),
        CONSTRAINT [FK_ProjectAccess_Users_GrantedBy] FOREIGN KEY ([GrantedBy]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [identity].[RefreshTokens] (
        [Id] uniqueidentifier NOT NULL,
        [TokenHash] nvarchar(256) NOT NULL,
        [ExpiresAt] datetimeoffset(3) NOT NULL,
        [RevokedAt] datetimeoffset(3) NULL,
        [ReplacedBy] uniqueidentifier NULL,
        [UserId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshTokens_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[TaskItems] (
        [Id] uniqueidentifier NOT NULL,
        [ProjectId] uniqueidentifier NOT NULL,
        [Number] int NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [ReportedAt] datetimeoffset(3) NOT NULL,
        [UpdatedAt] datetimeoffset(3) NOT NULL,
        [ResolvedAt] datetimeoffset(3) NULL,
        [Score] tinyint NULL,
        [Status] tinyint NOT NULL,
        [Position] decimal(28,10) NOT NULL,
        [ReporterUserId] uniqueidentifier NULL,
        [Version] rowversion NULL,
        [AssigneeKind] tinyint NULL,
        [AssigneeUserId] uniqueidentifier NULL,
        [BlockedAt] datetimeoffset(3) NULL,
        [BlockedText] nvarchar(1000) NULL,
        [ReporterKind] tinyint NOT NULL,
        [WorkingBranch] nvarchar(255) NULL,
        CONSTRAINT [PK_TaskItems] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_TaskItems_Assignee] CHECK (([AssigneeKind] IS NULL AND [AssigneeUserId] IS NULL) OR ([AssigneeKind] = 0 AND [AssigneeUserId] IS NOT NULL) OR ([AssigneeKind] <> 0 AND [AssigneeUserId] IS NULL)),
        CONSTRAINT [CK_TaskItems_Blocked] CHECK (([BlockedText] IS NULL AND [BlockedAt] IS NULL) OR ([BlockedText] IS NOT NULL AND [BlockedAt] IS NOT NULL)),
        CONSTRAINT [CK_TaskItems_Reporter] CHECK (([ReporterKind] = 0 AND [ReporterUserId] IS NOT NULL) OR ([ReporterKind] <> 0 AND [ReporterUserId] IS NULL)),
        CONSTRAINT [CK_TaskItems_Score] CHECK ([Score] IN (1, 2, 3, 5, 8, 13)),
        CONSTRAINT [CK_TaskItems_Status] CHECK ([Status] IN (0, 1, 2, 3, 4)),
        CONSTRAINT [FK_TaskItems_Projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [projects].[Projects] ([Id]),
        CONSTRAINT [FK_TaskItems_Users_ReporterUserId] FOREIGN KEY ([ReporterUserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [identity].[TeamMembers] (
        [UserId] uniqueidentifier NOT NULL,
        [TeamId] uniqueidentifier NOT NULL,
        [JoinedAt] datetimeoffset(3) NOT NULL,
        CONSTRAINT [PK_TeamMembers] PRIMARY KEY ([TeamId], [UserId]),
        CONSTRAINT [FK_TeamMembers_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [identity].[Teams] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_TeamMembers_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[ActivityEntries] (
        [Id] uniqueidentifier NOT NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [Type] tinyint NOT NULL,
        [Data] nvarchar(max) NOT NULL,
        [OccurredAt] datetimeoffset(3) NOT NULL,
        [ActorUserId] uniqueidentifier NULL,
        [Version] rowversion NULL,
        [ActorKind] tinyint NOT NULL,
        [TokensIn] bigint NULL,
        [TokensOut] bigint NULL,
        CONSTRAINT [PK_ActivityEntries] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_ActivityEntries_Actor] CHECK (([ActorKind] = 0 AND [ActorUserId] IS NOT NULL) OR ([ActorKind] <> 0 AND [ActorUserId] IS NULL)),
        CONSTRAINT [CK_ActivityEntries_Tokens] CHECK (([TokensIn] IS NULL AND [TokensOut] IS NULL) OR ([TokensIn] IS NOT NULL AND [TokensOut] IS NOT NULL)),
        CONSTRAINT [CK_ActivityEntries_Type] CHECK ([Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9)),
        CONSTRAINT [FK_ActivityEntries_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id]),
        CONSTRAINT [FK_ActivityEntries_Users_ActorUserId] FOREIGN KEY ([ActorUserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [agents].[AgentRuns] (
        [Id] uniqueidentifier NOT NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [Kind] tinyint NOT NULL,
        [Status] tinyint NOT NULL,
        [QueuedAt] datetimeoffset(3) NOT NULL,
        [TokenBudget] int NOT NULL,
        [StartedAt] datetimeoffset(3) NULL,
        [FinishedAt] datetimeoffset(3) NULL,
        [FailureReason] nvarchar(2000) NULL,
        [ReviewCycles] int NOT NULL,
        [TestCycles] int NOT NULL,
        [NextStage] tinyint NULL,
        [Version] rowversion NULL,
        [LimitsMaxReviewCycles] int NOT NULL,
        [LimitsMaxStageExecutions] int NOT NULL,
        [LimitsMaxTestCycles] int NOT NULL,
        [TokensIn] bigint NOT NULL,
        [TokensOut] bigint NOT NULL,
        CONSTRAINT [PK_AgentRuns] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_AgentRuns_Kind] CHECK ([Kind] IN (0, 1)),
        CONSTRAINT [CK_AgentRuns_NextStage] CHECK ([NextStage] IN (0, 1, 2, 3, 4)),
        CONSTRAINT [CK_AgentRuns_Status] CHECK ([Status] IN (0, 1, 2, 3, 4, 5)),
        CONSTRAINT [FK_AgentRuns_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[Attachments] (
        [Id] uniqueidentifier NOT NULL,
        [FileName] nvarchar(255) NOT NULL,
        [ContentType] nvarchar(255) NOT NULL,
        [SizeBytes] bigint NOT NULL,
        [StorageKey] nvarchar(1024) NOT NULL,
        [UploadedBy] uniqueidentifier NOT NULL,
        [UploadedAt] datetimeoffset(3) NOT NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Attachments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Attachments_SizeBytes] CHECK ([SizeBytes] > 0),
        CONSTRAINT [FK_Attachments_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Attachments_Users_UploadedBy] FOREIGN KEY ([UploadedBy]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[Checkpoints] (
        [Id] uniqueidentifier NOT NULL,
        [Kind] tinyint NOT NULL,
        [Note] nvarchar(4000) NOT NULL,
        [At] datetimeoffset(3) NOT NULL,
        [AuthorUserId] uniqueidentifier NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [AuthorKind] tinyint NOT NULL,
        CONSTRAINT [PK_Checkpoints] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Checkpoints_Author] CHECK (([AuthorKind] = 0 AND [AuthorUserId] IS NOT NULL) OR ([AuthorKind] <> 0 AND [AuthorUserId] IS NULL)),
        CONSTRAINT [CK_Checkpoints_Kind] CHECK ([Kind] IN (0, 1, 2)),
        CONSTRAINT [FK_Checkpoints_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Checkpoints_Users_AuthorUserId] FOREIGN KEY ([AuthorUserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[Comments] (
        [Id] uniqueidentifier NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [CreatedAt] datetimeoffset(3) NOT NULL,
        [EditedAt] datetimeoffset(3) NULL,
        [ReplyTo] uniqueidentifier NULL,
        [AuthorUserId] uniqueidentifier NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [AuthorKind] tinyint NOT NULL,
        CONSTRAINT [PK_Comments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Comments_Author] CHECK (([AuthorKind] = 0 AND [AuthorUserId] IS NOT NULL) OR ([AuthorKind] <> 0 AND [AuthorUserId] IS NULL)),
        CONSTRAINT [FK_Comments_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Comments_Users_AuthorUserId] FOREIGN KEY ([AuthorUserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[Reassignments] (
        [Id] uniqueidentifier NOT NULL,
        [ContextNote] nvarchar(4000) NOT NULL,
        [Instruction] nvarchar(4000) NULL,
        [At] datetimeoffset(3) NOT NULL,
        [ByUserId] uniqueidentifier NULL,
        [FromUserId] uniqueidentifier NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [ToUserId] uniqueidentifier NULL,
        [Branch] nvarchar(255) NOT NULL,
        [ByKind] tinyint NOT NULL,
        [FromKind] tinyint NOT NULL,
        [ToKind] tinyint NOT NULL,
        CONSTRAINT [PK_Reassignments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Reassignments_By] CHECK (([ByKind] = 0 AND [ByUserId] IS NOT NULL) OR ([ByKind] <> 0 AND [ByUserId] IS NULL)),
        CONSTRAINT [CK_Reassignments_From] CHECK (([FromKind] = 0 AND [FromUserId] IS NOT NULL) OR ([FromKind] <> 0 AND [FromUserId] IS NULL)),
        CONSTRAINT [CK_Reassignments_To] CHECK (([ToKind] = 0 AND [ToUserId] IS NOT NULL) OR ([ToKind] <> 0 AND [ToUserId] IS NULL)),
        CONSTRAINT [FK_Reassignments_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Reassignments_Users_ByUserId] FOREIGN KEY ([ByUserId]) REFERENCES [identity].[Users] ([Id]),
        CONSTRAINT [FK_Reassignments_Users_FromUserId] FOREIGN KEY ([FromUserId]) REFERENCES [identity].[Users] ([Id]),
        CONSTRAINT [FK_Reassignments_Users_ToUserId] FOREIGN KEY ([ToUserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [agents].[RefinementRounds] (
        [Id] uniqueidentifier NOT NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [RoundNumber] int NOT NULL,
        [ProposedScore] tinyint NOT NULL,
        [Outcome] tinyint NOT NULL,
        [ConfirmedScore] tinyint NULL,
        [CreatedAt] datetimeoffset(3) NOT NULL,
        [EvaluatedAt] datetimeoffset(3) NULL,
        [Version] rowversion NULL,
        CONSTRAINT [PK_RefinementRounds] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_RefinementRounds_ConfirmedScore] CHECK ([ConfirmedScore] IN (1, 2, 3, 5, 8, 13)),
        CONSTRAINT [CK_RefinementRounds_Outcome] CHECK ([Outcome] IN (0, 1, 2)),
        CONSTRAINT [CK_RefinementRounds_ProposedScore] CHECK ([ProposedScore] IN (1, 2, 3, 5, 8, 13)),
        CONSTRAINT [CK_RefinementRounds_RoundNumber] CHECK ([RoundNumber] >= 1),
        CONSTRAINT [FK_RefinementRounds_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[TaskLinks] (
        [Id] uniqueidentifier NOT NULL,
        [TargetTaskId] uniqueidentifier NOT NULL,
        [LinkType] tinyint NOT NULL,
        [SourceTaskId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_TaskLinks] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_TaskLinks_LinkType] CHECK ([LinkType] IN (0, 1, 2)),
        CONSTRAINT [FK_TaskLinks_TaskItems_SourceTaskId] FOREIGN KEY ([SourceTaskId]) REFERENCES [tasks].[TaskItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_TaskLinks_TaskItems_TargetTaskId] FOREIGN KEY ([TargetTaskId]) REFERENCES [tasks].[TaskItems] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks].[TaskSummaries] (
        [Id] uniqueidentifier NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [Outcome] tinyint NOT NULL,
        [At] datetimeoffset(3) NOT NULL,
        [AuthorUserId] uniqueidentifier NULL,
        [TaskItemId] uniqueidentifier NOT NULL,
        [AuthorKind] tinyint NOT NULL,
        CONSTRAINT [PK_TaskSummaries] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_TaskSummaries_Author] CHECK (([AuthorKind] = 0 AND [AuthorUserId] IS NOT NULL) OR ([AuthorKind] <> 0 AND [AuthorUserId] IS NULL)),
        CONSTRAINT [CK_TaskSummaries_Outcome] CHECK ([Outcome] IN (0, 1, 2)),
        CONSTRAINT [FK_TaskSummaries_TaskItems_TaskItemId] FOREIGN KEY ([TaskItemId]) REFERENCES [tasks].[TaskItems] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_TaskSummaries_Users_AuthorUserId] FOREIGN KEY ([AuthorUserId]) REFERENCES [identity].[Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [agents].[ChangeProposals] (
        [Id] uniqueidentifier NOT NULL,
        [Plan] nvarchar(max) NOT NULL,
        [DesignNotes] nvarchar(max) NOT NULL,
        [Patch] nvarchar(max) NOT NULL,
        [TestSummary] nvarchar(max) NOT NULL,
        [CreatedAt] datetimeoffset(3) NOT NULL,
        [AgentRunId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_ChangeProposals] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ChangeProposals_AgentRuns_AgentRunId] FOREIGN KEY ([AgentRunId]) REFERENCES [agents].[AgentRuns] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [agents].[StageExecutions] (
        [Id] uniqueidentifier NOT NULL,
        [Stage] tinyint NOT NULL,
        [Cycle] int NOT NULL,
        [Output] nvarchar(max) NOT NULL,
        [Outcome] tinyint NOT NULL,
        [Findings] tinyint NOT NULL,
        [At] datetimeoffset(3) NOT NULL,
        [AgentRunId] uniqueidentifier NOT NULL,
        [TokensIn] bigint NOT NULL,
        [TokensOut] bigint NOT NULL,
        CONSTRAINT [PK_StageExecutions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_StageExecutions_Findings] CHECK ([Findings] BETWEEN 0 AND 7),
        CONSTRAINT [CK_StageExecutions_Outcome] CHECK ([Outcome] IN (0, 1, 2)),
        CONSTRAINT [CK_StageExecutions_Stage] CHECK ([Stage] IN (0, 1, 2, 3, 4)),
        CONSTRAINT [FK_StageExecutions_AgentRuns_AgentRunId] FOREIGN KEY ([AgentRunId]) REFERENCES [agents].[AgentRuns] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE TABLE [agents].[RefinementQuestions] (
        [Id] uniqueidentifier NOT NULL,
        [Text] nvarchar(2000) NOT NULL,
        [QuestionCommentId] uniqueidentifier NOT NULL,
        [AnswerCommentId] uniqueidentifier NULL,
        [AnsweredAt] datetimeoffset(3) NULL,
        [RefinementRoundId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_RefinementQuestions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefinementQuestions_Comments_AnswerCommentId] FOREIGN KEY ([AnswerCommentId]) REFERENCES [tasks].[Comments] ([Id]),
        CONSTRAINT [FK_RefinementQuestions_Comments_QuestionCommentId] FOREIGN KEY ([QuestionCommentId]) REFERENCES [tasks].[Comments] ([Id]),
        CONSTRAINT [FK_RefinementQuestions_RefinementRounds_RefinementRoundId] FOREIGN KEY ([RefinementRoundId]) REFERENCES [agents].[RefinementRounds] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ActivityEntries_ActorUserId] ON [tasks].[ActivityEntries] ([ActorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ActivityEntries_TaskItemId_OccurredAt] ON [tasks].[ActivityEntries] ([TaskItemId], [OccurredAt] DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AgentRuns_TaskItemId_Status] ON [agents].[AgentRuns] ([TaskItemId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AiProviderConfigs_UpdatedBy] ON [agents].[AiProviderConfigs] ([UpdatedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attachments_TaskItemId] ON [tasks].[Attachments] ([TaskItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attachments_UploadedBy] ON [tasks].[Attachments] ([UploadedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ChangeProposals_AgentRunId] ON [agents].[ChangeProposals] ([AgentRunId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Checkpoints_AuthorUserId] ON [tasks].[Checkpoints] ([AuthorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Checkpoints_TaskItemId] ON [tasks].[Checkpoints] ([TaskItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Comments_AuthorUserId] ON [tasks].[Comments] ([AuthorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Comments_ReplyTo] ON [tasks].[Comments] ([ReplyTo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Comments_TaskItemId] ON [tasks].[Comments] ([TaskItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ProjectAccess_GrantedBy] ON [projects].[ProjectAccess] ([GrantedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ProjectAccess_TeamId] ON [projects].[ProjectAccess] ([TeamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Projects_Key] ON [projects].[Projects] ([Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reassignments_ByUserId] ON [tasks].[Reassignments] ([ByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reassignments_FromUserId] ON [tasks].[Reassignments] ([FromUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reassignments_TaskItemId] ON [tasks].[Reassignments] ([TaskItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reassignments_ToUserId] ON [tasks].[Reassignments] ([ToUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefinementQuestions_AnswerCommentId] ON [agents].[RefinementQuestions] ([AnswerCommentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefinementQuestions_QuestionCommentId] ON [agents].[RefinementQuestions] ([QuestionCommentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefinementQuestions_RefinementRoundId] ON [agents].[RefinementQuestions] ([RefinementRoundId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefinementRounds_TaskItemId_RoundNumber] ON [agents].[RefinementRounds] ([TaskItemId], [RoundNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_TokenHash] ON [identity].[RefreshTokens] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_UserId] ON [identity].[RefreshTokens] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RepositoryLinks_ProjectId] ON [projects].[RepositoryLinks] ([ProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StageExecutions_AgentRunId] ON [agents].[StageExecutions] ([AgentRunId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TaskItems_ProjectId_Number] ON [tasks].[TaskItems] ([ProjectId], [Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TaskItems_ProjectId_Status_Position] ON [tasks].[TaskItems] ([ProjectId], [Status], [Position]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TaskItems_ReporterUserId] ON [tasks].[TaskItems] ([ReporterUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TaskLinks_SourceTaskId_TargetTaskId_LinkType] ON [tasks].[TaskLinks] ([SourceTaskId], [TargetTaskId], [LinkType]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TaskLinks_TargetTaskId] ON [tasks].[TaskLinks] ([TargetTaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TaskSummaries_AuthorUserId] ON [tasks].[TaskSummaries] ([AuthorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TaskSummaries_TaskItemId] ON [tasks].[TaskSummaries] ([TaskItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TeamMembers_UserId] ON [identity].[TeamMembers] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Teams_Name] ON [identity].[Teams] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [identity].[Users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TaskItems_AssigneeUserId] ON [tasks].[TaskItems] ([AssigneeUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    ALTER TABLE [tasks].[TaskItems] ADD CONSTRAINT [FK_TaskItems_Users_AssigneeUserId] FOREIGN KEY ([AssigneeUserId]) REFERENCES [identity].[Users] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261019143706_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261019143706_InitialCreate', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261020191635_AgentRunStateMachine'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [Attempt] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261020191635_AgentRunStateMachine'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [EscalationKind] tinyint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261020191635_AgentRunStateMachine'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [LimitsMaxAttempts] int NOT NULL DEFAULT 3;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261020191635_AgentRunStateMachine'
)
BEGIN
    EXEC(N'ALTER TABLE [agents].[AgentRuns] ADD CONSTRAINT [CK_AgentRuns_Attempt] CHECK ([Attempt] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261020191635_AgentRunStateMachine'
)
BEGIN
    EXEC(N'ALTER TABLE [agents].[AgentRuns] ADD CONSTRAINT [CK_AgentRuns_EscalationKind] CHECK ([EscalationKind] IN (0, 1, 2, 3, 4, 5))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261020191635_AgentRunStateMachine'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261020191635_AgentRunStateMachine', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123172616_ActivityTypeAppend'
)
BEGIN
    ALTER TABLE [tasks].[ActivityEntries] DROP CONSTRAINT [CK_ActivityEntries_Type];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123172616_ActivityTypeAppend'
)
BEGIN
    EXEC(N'ALTER TABLE [tasks].[ActivityEntries] ADD CONSTRAINT [CK_ActivityEntries_Type] CHECK ([Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123172616_ActivityTypeAppend'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123172616_ActivityTypeAppend', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124172851_ActivityModelAndCost'
)
BEGIN
    ALTER TABLE [tasks].[ActivityEntries] ADD [EstimatedCostUsd] decimal(18,6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124172851_ActivityModelAndCost'
)
BEGIN
    ALTER TABLE [tasks].[ActivityEntries] ADD [Model] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124172851_ActivityModelAndCost'
)
BEGIN
    EXEC(N'ALTER TABLE [tasks].[ActivityEntries] ADD CONSTRAINT [CK_ActivityEntries_EstimatedCostUsd] CHECK ([EstimatedCostUsd] IS NULL OR [EstimatedCostUsd] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124172851_ActivityModelAndCost'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261124172851_ActivityModelAndCost', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    ALTER TABLE [projects].[RepositoryLinks] ADD [HeadCommit] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    ALTER TABLE [projects].[RepositoryLinks] ADD [LastSyncError] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    ALTER TABLE [projects].[RepositoryLinks] ADD [RepositorySizeBytes] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    ALTER TABLE [projects].[RepositoryLinks] ADD [SyncStatus] tinyint NOT NULL DEFAULT CAST(0 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    CREATE TABLE [projects].[RepositoryBranches] (
        [Name] nvarchar(255) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [RepositoryLinkId] uniqueidentifier NOT NULL,
        [HeadCommit] nvarchar(40) NOT NULL,
        [LastCommitAt] datetimeoffset(3) NOT NULL,
        CONSTRAINT [PK_RepositoryBranches] PRIMARY KEY ([RepositoryLinkId], [Name]),
        CONSTRAINT [FK_RepositoryBranches_RepositoryLinks_RepositoryLinkId] FOREIGN KEY ([RepositoryLinkId]) REFERENCES [projects].[RepositoryLinks] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    EXEC(N'ALTER TABLE [projects].[RepositoryLinks] ADD CONSTRAINT [CK_RepositoryLinks_SyncStatus] CHECK ([SyncStatus] IN (0, 1, 2, 3, 4))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130171731_RepositorySync'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130171731_RepositorySync', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130185746_RepositorySyncConcurrency'
)
BEGIN
    ALTER TABLE [projects].[RepositoryLinks] ADD [SyncStateChangedAt] datetimeoffset(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130185746_RepositorySyncConcurrency'
)
BEGIN
    ALTER TABLE [projects].[RepositoryLinks] ADD [Version] rowversion NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130185746_RepositorySyncConcurrency'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130185746_RepositorySyncConcurrency', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [tasks].[ActivityEntries] DROP CONSTRAINT [CK_ActivityEntries_Type];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD [EvaluatedByRunId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD [EvaluationRationale] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD [ProducedByRunId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD [Rationale] nvarchar(2000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [CancellationRequestedAt] datetimeoffset(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [CancellationRequestedBy] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [LastHeartbeatAt] datetimeoffset(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [Model] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [PromptTemplate] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    CREATE INDEX [IX_RefinementRounds_EvaluatedByRunId] ON [agents].[RefinementRounds] ([EvaluatedByRunId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    CREATE INDEX [IX_RefinementRounds_ProducedByRunId] ON [agents].[RefinementRounds] ([ProducedByRunId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    CREATE INDEX [IX_AgentRuns_CancellationRequestedBy] ON [agents].[AgentRuns] ([CancellationRequestedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    CREATE INDEX [IX_AgentRuns_Status_QueuedAt] ON [agents].[AgentRuns] ([Status], [QueuedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_AgentRuns_TaskItemId_Active] ON [agents].[AgentRuns] ([TaskItemId]) WHERE [Status] IN (0, 1)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    EXEC(N'ALTER TABLE [tasks].[ActivityEntries] ADD CONSTRAINT [CK_ActivityEntries_Type] CHECK ([Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD CONSTRAINT [FK_AgentRuns_Users_CancellationRequestedBy] FOREIGN KEY ([CancellationRequestedBy]) REFERENCES [identity].[Users] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD CONSTRAINT [FK_RefinementRounds_AgentRuns_EvaluatedByRunId] FOREIGN KEY ([EvaluatedByRunId]) REFERENCES [agents].[AgentRuns] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD CONSTRAINT [FK_RefinementRounds_AgentRuns_ProducedByRunId] FOREIGN KEY ([ProducedByRunId]) REFERENCES [agents].[AgentRuns] ([Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203164352_AnalystRuntime'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203164352_AnalystRuntime', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[StageExecutions] DROP CONSTRAINT [CK_StageExecutions_Outcome];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [tasks].[ActivityEntries] DROP CONSTRAINT [CK_ActivityEntries_Type];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[tasks].[TaskSummaries]') AND [c].[name] = N'Body');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [tasks].[TaskSummaries] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [tasks].[TaskSummaries] ALTER COLUMN [Body] nvarchar(4000) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [tasks].[TaskSummaries] ADD [RunId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[StageExecutions] ADD [PromptTemplate] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[ChangeProposals] ADD [BaseCommit] char(40) NOT NULL DEFAULT '';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[ChangeProposals] ADD [Branch] nvarchar(255) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[ChangeProposals] ADD [EditsJson] nvarchar(max) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [BaseCommit] char(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [Branch] nvarchar(255) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [Limits_Profile] tinyint NOT NULL DEFAULT CAST(0 AS tinyint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    CREATE INDEX [IX_TaskSummaries_RunId] ON [tasks].[TaskSummaries] ([RunId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    EXEC(N'ALTER TABLE [agents].[StageExecutions] ADD CONSTRAINT [CK_StageExecutions_Outcome] CHECK ([Outcome] IN (0, 1, 2, 3))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    EXEC(N'ALTER TABLE [tasks].[ActivityEntries] ADD CONSTRAINT [CK_ActivityEntries_Type] CHECK ([Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204090221_AgentPipeline'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261204090221_AgentPipeline', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [tasks].[ActivityEntries] DROP CONSTRAINT [CK_ActivityEntries_Type];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [tasks].[TaskItems] ADD [BlockedByAgent] bit NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    EXEC(N'UPDATE [tasks].[TaskItems] SET [BlockedByAgent] = 0 WHERE [BlockedText] IS NOT NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD [StartedByRetry] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [agents].[RefinementRounds] ADD [SupersededAt] datetimeoffset(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[tasks].[Reassignments]') AND [c].[name] = N'ContextNote');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [tasks].[Reassignments] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [tasks].[Reassignments] ALTER COLUMN [ContextNote] nvarchar(4000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [FailureDetail] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [RetryOf] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [Trigger] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    EXEC(N'ALTER TABLE [agents].[AgentRuns] ADD CONSTRAINT [CK_AgentRuns_Trigger] CHECK ([Trigger] IN (0, 1))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    EXEC(N'ALTER TABLE [tasks].[ActivityEntries] ADD CONSTRAINT [CK_ActivityEntries_Type] CHECK ([Type] IN (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207112710_PostFixes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207112710_PostFixes', N'10.0.13');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    ALTER TABLE [agents].[AiProviderConfigs] DROP CONSTRAINT [CK_AiProviderConfigs_Kind];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    ALTER TABLE [agents].[AiProviderConfigs] ADD [CredentialKind] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    ALTER TABLE [agents].[AiProviderConfigs] ADD [MaxUsdPerCall] decimal(18,6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    ALTER TABLE [agents].[AgentRuns] ADD [ReportedCostUsd] decimal(18,6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    EXEC(N'ALTER TABLE [agents].[AiProviderConfigs] ADD CONSTRAINT [CK_AiProviderConfigs_CredentialKind] CHECK ([CredentialKind] IN (0, 1))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    EXEC(N'ALTER TABLE [agents].[AiProviderConfigs] ADD CONSTRAINT [CK_AiProviderConfigs_Kind] CHECK ([Kind] IN (0, 1, 2))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261208131336_ClaudeCodeProvider'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261208131336_ClaudeCodeProvider', N'10.0.13');
END;

COMMIT;
GO

