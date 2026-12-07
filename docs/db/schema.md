# TaskPilot database schema

Derived from `src/TaskPilot.Domain`. Source of truth is the EF Core Fluent API in
`src/TaskPilot.Infrastructure.Impl/Persistence`; the SQL in `db/init/010-schema.sql` is generated from it
(`dotnet ef migrations script --idempotent`). **This document is the contract the mapping workstreams build to.**

## 1. Conventions (implemented in `Persistence/Conventions`)

| Topic | Rule |
|---|---|
| Schemas | `identity`, `projects`, `tasks`, `agents`. Tables plural PascalCase, columns PascalCase, PK `Id`. |
| Strongly typed IDs | One `StronglyTypedIdConverter<TId>` registered for every `Common.Ids` type -> `uniqueidentifier`. |
| Enums | Every domain enum -> `tinyint`; each column also gets `CK_<Table>_<Column>` (`IN (...)`, `BETWEEN 0 AND 7` for the flags enum). |
| `TaskNumber` | Converter -> `int` (a converted column can carry the unique `(ProjectId, Number)` index; a complex type cannot). |
| `Score` | Converter -> `tinyint`, `CK ... IN (1,2,3,5,8,13)` (a nullable struct cannot be a complex type). |
| Timestamps | `datetimeoffset(3)` everywhere (convention). |
| Concurrency | Every aggregate root has shadow property `Version` (`rowversion`, concurrency token) via `AggregateRootConvention`; `DomainEvents` is never mapped. |
| Value objects | Complex types inline in the owner table (`Email`, `DisplayName`, `PasswordHash`, `TeamName`, `ProjectName`, `ProjectKey`, `BranchName`, `EncryptedSecret`, `RepositoryUrl`, `BlockReason`, `TokenUsage`, `RunLimits`, `TaskNumber`). Every property is mapped explicitly (EF does not map get-only properties of complex types by convention). |
| Actor | Two columns `<Name>Kind` (tinyint) + `<Name>UserId` (uniqueidentifier NULL, FK -> `identity.Users`, NO ACTION) and `CK_<Table>_<Name>`: `UserId IS NOT NULL` exactly when `Kind = 0 (Human)`. The only optional actor is `Assignee`; it allows both columns NULL. Helper: `HasActor`. **Exception:** the optional `Assignee` has no EF-modelled FK (EF Core 10.0.13 crashes in `AcceptChanges` when an optional complex property shares a column with a shadow FK property); its FK and index `IX_TaskItems_AssigneeUserId` are added by hand in the `InitialCreate` migration. |
| Cross-aggregate refs | FK columns, `ON DELETE NO ACTION`, no navigation properties. |
| Child entities | Own tables, `ON DELETE CASCADE` from the aggregate root only. |
| Strings | Explicit max lengths (below); `nvarchar(max)` for Description, comment/summary bodies, Patch, Output, Data and LLM text. |

## 2. Tables (21 + `__EFMigrationsHistory`)

`R` = aggregate root (has `Version rowversion`). `PK` primary key, `FK` foreign key, `UQ` unique index, `IX` index.

### identity (4)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **Users** R | Id, Email nvarchar(254), DisplayName nvarchar(100), PasswordHash nvarchar(512), Role tinyint, IsActive bit, CreatedAt | UQ Email; CK Role |
| RefreshTokens | Id, UserId, TokenHash nvarchar(256), ExpiresAt, RevokedAt NULL, ReplacedBy NULL (RefreshTokenId, no FK) | FK UserId -> Users CASCADE; IX UserId; IX TokenHash (lookup `GetByRefreshTokenHashAsync`) |
| **Teams** R | Id, Name nvarchar(100) | UQ Name (default CI collation = case-insensitive) |
| TeamMembers | TeamId, UserId (the entity `Id`), JoinedAt | PK (TeamId, UserId) = the required unique pair; FK TeamId -> Teams CASCADE; FK UserId -> Users NO ACTION; IX UserId |

### projects (4)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **Projects** R | Id, Name nvarchar(100), Key nvarchar(10), Description nvarchar(4000), CreatedAt, Archived bit, NextTaskNumber int | UQ Key; CK NextTaskNumber >= 1 |
| ProjectAccess | ProjectId, TeamId (the entity `Id`), GrantedBy, GrantedAt | PK (ProjectId, TeamId) = required unique pair; FK ProjectId -> Projects CASCADE; FK TeamId -> Teams NO ACTION; FK GrantedBy -> Users NO ACTION; IX TeamId, IX GrantedBy |
| RepositoryLinks | Id, ProjectId, Url nvarchar(2048), DefaultBranch nvarchar(255), CredentialCiphertext nvarchar(4000) NULL, SyncStatus tinyint (default 0 NeverSynced for existing rows), LastSyncedAt NULL, LastSyncError nvarchar(500) NULL, HeadCommit nvarchar(40) NULL, RepositorySizeBytes bigint NULL (task 3.5b), SyncStateChangedAt datetimeoffset(3) NULL (when Queued/Syncing began; stale detection), Version rowversion (concurrency token; review 1 R1-02, R1-05) | FK ProjectId -> Projects CASCADE; UQ ProjectId (one link per project); CK SyncStatus |
| RepositoryBranches | RepositoryLinkId, Name nvarchar(255) COLLATE Latin1_General_100_BIN2 (git names are case-sensitive), HeadCommit nvarchar(40), LastCommitAt (task 3.5b, ADR 0103; owned by RepositoryLinks, replaced on every successful sync, at most 500 per link) | PK (RepositoryLinkId, Name) = the required unique pair; FK RepositoryLinkId -> RepositoryLinks CASCADE |

### tasks (8)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **TaskItems** R | Id, ProjectId, Number int, Title nvarchar(200), Description nvarchar(max), Reporter (ReporterKind, ReporterUserId), Assignee (AssigneeKind NULL, AssigneeUserId NULL), ReportedAt, UpdatedAt, ResolvedAt NULL, Score tinyint NULL, WorkingBranch nvarchar(255) NULL, Status tinyint, Position decimal(28,10), BlockedText nvarchar(1000) NULL, BlockedAt NULL, BlockedByAgent bit NULL (ADR 0138: NULL when not blocked; the migration sets 0 on existing blocks) | FK ProjectId -> Projects NO ACTION; UQ (ProjectId, Number); IX (ProjectId, Status, Position); IX ReporterUserId, AssigneeUserId; CK Status, Score, Reporter, Assignee; CK Blocked pair (`BlockedText` and `BlockedAt` both NULL or both set) |
| Comments | Id, TaskItemId, Author (AuthorKind, AuthorUserId), Body nvarchar(max), CreatedAt, EditedAt NULL, ReplyTo NULL (CommentId, same task, no FK) | FK TaskItemId -> TaskItems CASCADE; IX TaskItemId, AuthorUserId, ReplyTo; CK Author |
| TaskLinks | Id, SourceTaskId (owning task), TargetTaskId, LinkType tinyint | FK SourceTaskId -> TaskItems CASCADE; FK TargetTaskId -> TaskItems NO ACTION; UQ (SourceTaskId, TargetTaskId, LinkType); IX TargetTaskId; CK LinkType |
| Attachments | Id, TaskItemId, FileName nvarchar(255), ContentType nvarchar(255), SizeBytes bigint, StorageKey nvarchar(1024), UploadedBy, UploadedAt | FK TaskItemId CASCADE; FK UploadedBy -> Users NO ACTION; IX TaskItemId, UploadedBy; CK SizeBytes > 0 |
| Reassignments | Id, TaskItemId, From (FromKind, FromUserId), To (ToKind, ToUserId), ContextNote nvarchar(4000) NULL (ADR 0137), Instruction nvarchar(4000) NULL, Branch nvarchar(255), By (ByKind, ByUserId), At | FK TaskItemId CASCADE; IX TaskItemId, FromUserId, ToUserId, ByUserId; CK From, To, By |
| Checkpoints | Id, TaskItemId, Kind tinyint, Note nvarchar(4000), Author (AuthorKind, AuthorUserId), At | FK TaskItemId CASCADE; IX TaskItemId, AuthorUserId; CK Kind, Author |
| TaskSummaries | Id, TaskItemId, Author (AuthorKind, AuthorUserId), Body nvarchar(4000) (3.7, was max), Outcome tinyint, At, RunId uniqueidentifier NULL (3.7, C15: the pipeline run the summary closes; no FK, Tasks never references the Agents tables) | FK TaskItemId CASCADE; IX TaskItemId, AuthorUserId, RunId; CK Outcome, Author |
| **ActivityEntries** R (append-only) | Id, TaskItemId, Actor (ActorKind, ActorUserId), Type tinyint, Data nvarchar(max), TokensIn bigint NULL, TokensOut bigint NULL, Model nvarchar(200) NULL, EstimatedCostUsd decimal(18,6) NULL (R12, task 3.5a), OccurredAt | FK TaskItemId -> TaskItems NO ACTION; IX (TaskItemId, OccurredAt DESC); IX ActorUserId; CK Type (0..14: ActivityType, migration `ActivityTypeAppend`, task 3.4), Actor; CK tokens both NULL or both set; CK EstimatedCostUsd NULL or >= 0 |

### agents (6)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **AiProviderConfigs** R (single row) | Id, Kind tinyint, Model nvarchar(200), Endpoint nvarchar(2048) NULL, ApiKeyCiphertext nvarchar(4000) NULL, MaxTokensPerRun int, UpdatedBy, UpdatedAt | CK `Id = 'a1b2c3d4-0000-4000-8000-000000000001'` (AiProviderConfigId.Instance); FK UpdatedBy -> Users NO ACTION; IX UpdatedBy; CK Kind, MaxTokensPerRun > 0 |
| **RefinementRounds** R | Id, TaskItemId, RoundNumber int, ProposedScore tinyint, Outcome tinyint, ConfirmedScore tinyint NULL, CreatedAt, EvaluatedAt NULL, Rationale nvarchar(2000) (3.6; existing rows get ''), EvaluationRationale nvarchar(2000) NULL, ProducedByRunId NULL, EvaluatedByRunId NULL, SupersededAt NULL, StartedByRetry bit default 0 (ADR 0138) | FK TaskItemId -> TaskItems NO ACTION; FK ProducedByRunId, EvaluatedByRunId -> AgentRuns NO ACTION (each indexed); UQ (TaskItemId, RoundNumber); CK Outcome, ProposedScore, ConfirmedScore, RoundNumber >= 1 |
| RefinementQuestions | Id, RefinementRoundId, Text nvarchar(2000), QuestionCommentId, AnswerCommentId NULL, AnsweredAt NULL | FK RefinementRoundId CASCADE; FK QuestionCommentId, AnswerCommentId -> tasks.Comments NO ACTION; IX RefinementRoundId, QuestionCommentId, AnswerCommentId |
| **AgentRuns** R | Id, TaskItemId, Kind tinyint, Status tinyint, QueuedAt, StartedAt NULL, FinishedAt NULL, TokensIn bigint, TokensOut bigint, TokenBudget int, FailureReason nvarchar(2000) NULL, LimitsMaxReviewCycles / LimitsMaxTestCycles / LimitsMaxStageExecutions / LimitsMaxAttempts int, Limits_Profile int (3.8, C3: PipelineProfile, Minimal = 0 for existing rows), ReviewCycles int, TestCycles int, NextStage tinyint NULL, Attempt int, EscalationKind tinyint NULL, LastHeartbeatAt NULL, Model nvarchar(200) NULL, PromptTemplate nvarchar(100) NULL, CancellationRequestedAt NULL, CancellationRequestedBy NULL (3.6), BaseCommit char(40) NULL, Branch nvarchar(255) NULL (3.8, C10), Trigger int default 0, RetryOf uniqueidentifier NULL (no FK), FailureDetail nvarchar(500) NULL (ADR 0138) | FK TaskItemId -> TaskItems NO ACTION; FK CancellationRequestedBy -> Users NO ACTION (indexed); IX (TaskItemId, Status) (active runs, runs of a task); UX_AgentRuns_TaskItemId_Active UNIQUE (TaskItemId) WHERE [Status] IN (0, 1) (single active run, ADR 0044; violation -> `Agents.RunAlreadyActive`); IX (Status, QueuedAt) (sweeper stale query); CK Kind, Status, NextStage, EscalationKind (0..5), Attempt >= 0, Trigger (0, 1) |
| StageExecutions | Id, AgentRunId, Stage tinyint, Cycle int, Output nvarchar(max) (3.8: camelCase JSON of the stage record, C6), Outcome tinyint, Findings tinyint, TokensIn bigint, TokensOut bigint, At, PromptTemplate nvarchar(100) NULL (3.8, C6) | FK AgentRunId CASCADE; IX AgentRunId; CK Stage, Outcome (0..3, MissingContext added in 3.8), Findings (0..7) |
| ChangeProposals | Id, AgentRunId, Plan, DesignNotes, Patch, TestSummary, EditsJson (all nvarchar(max); EditsJson 3.8), BaseCommit char(40), Branch nvarchar(255) (3.8, C10), CreatedAt | FK AgentRunId CASCADE; UQ AgentRunId (0..1 per run) |

Totals: identity 4, projects 3, tasks 8, agents 6 = **21 tables** (+ `__EFMigrationsHistory`).

## 3. Entity-relationship diagram

```mermaid
erDiagram
    identity_Users {
        uniqueidentifier Id PK
        nvarchar254 Email UK
        nvarchar100 DisplayName
        nvarchar512 PasswordHash
        tinyint Role
        bit IsActive
        datetimeoffset CreatedAt
        rowversion Version
    }
    identity_RefreshTokens {
        uniqueidentifier Id PK
        uniqueidentifier UserId FK
        nvarchar256 TokenHash
        datetimeoffset ExpiresAt
        datetimeoffset RevokedAt
        uniqueidentifier ReplacedBy
    }
    identity_Teams {
        uniqueidentifier Id PK
        nvarchar100 Name UK
        rowversion Version
    }
    identity_TeamMembers {
        uniqueidentifier TeamId PK, FK
        uniqueidentifier UserId PK, FK
        datetimeoffset JoinedAt
    }
    projects_Projects {
        uniqueidentifier Id PK
        nvarchar100 Name
        nvarchar10 Key UK
        nvarchar4000 Description
        datetimeoffset CreatedAt
        bit Archived
        int NextTaskNumber
        rowversion Version
    }
    projects_ProjectAccess {
        uniqueidentifier ProjectId PK, FK
        uniqueidentifier TeamId PK, FK
        uniqueidentifier GrantedBy FK
        datetimeoffset GrantedAt
    }
    projects_RepositoryLinks {
        uniqueidentifier Id PK
        uniqueidentifier ProjectId FK, UK
        nvarchar2048 Url
        nvarchar255 DefaultBranch
        nvarchar4000 CredentialCiphertext
        tinyint SyncStatus
        datetimeoffset LastSyncedAt
        nvarchar500 LastSyncError
        nvarchar40 HeadCommit
        bigint RepositorySizeBytes
    }
    projects_RepositoryBranches {
        uniqueidentifier RepositoryLinkId PK, FK
        nvarchar255 Name PK
        nvarchar40 HeadCommit
        datetimeoffset LastCommitAt
    }
    tasks_TaskItems {
        uniqueidentifier Id PK
        uniqueidentifier ProjectId FK
        int Number
        nvarchar200 Title
        nvarchar_max Description
        tinyint ReporterKind
        uniqueidentifier ReporterUserId FK
        tinyint AssigneeKind
        uniqueidentifier AssigneeUserId FK
        tinyint Status
        tinyint Score
        decimal Position
        nvarchar255 WorkingBranch
        nvarchar1000 BlockedText
        datetimeoffset BlockedAt
        bit BlockedByAgent "null"
        datetimeoffset ReportedAt
        datetimeoffset UpdatedAt
        datetimeoffset ResolvedAt
        rowversion Version
    }
    tasks_Comments {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        tinyint AuthorKind
        uniqueidentifier AuthorUserId FK
        nvarchar_max Body
        datetimeoffset CreatedAt
        datetimeoffset EditedAt
        uniqueidentifier ReplyTo
    }
    tasks_TaskLinks {
        uniqueidentifier Id PK
        uniqueidentifier SourceTaskId FK
        uniqueidentifier TargetTaskId FK
        tinyint LinkType
    }
    tasks_Attachments {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        nvarchar255 FileName
        nvarchar255 ContentType
        bigint SizeBytes
        nvarchar1024 StorageKey
        uniqueidentifier UploadedBy FK
        datetimeoffset UploadedAt
    }
    tasks_Reassignments {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        tinyint FromKind
        uniqueidentifier FromUserId FK
        tinyint ToKind
        uniqueidentifier ToUserId FK
        tinyint ByKind
        uniqueidentifier ByUserId FK
        nvarchar4000 ContextNote "null"
        nvarchar4000 Instruction
        nvarchar255 Branch
        datetimeoffset At
    }
    tasks_Checkpoints {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        tinyint Kind
        nvarchar4000 Note
        tinyint AuthorKind
        uniqueidentifier AuthorUserId FK
        datetimeoffset At
    }
    tasks_TaskSummaries {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        tinyint AuthorKind
        uniqueidentifier AuthorUserId FK
        nvarchar4000 Body
        tinyint Outcome
        datetimeoffset At
        uniqueidentifier RunId
    }
    tasks_ActivityEntries {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        tinyint ActorKind
        uniqueidentifier ActorUserId FK
        tinyint Type
        nvarchar_max Data
        bigint TokensIn
        bigint TokensOut
        datetimeoffset OccurredAt
        rowversion Version
    }
    agents_AiProviderConfigs {
        uniqueidentifier Id PK
        tinyint Kind
        nvarchar200 Model
        nvarchar2048 Endpoint
        nvarchar4000 ApiKeyCiphertext
        int MaxTokensPerRun
        uniqueidentifier UpdatedBy FK
        datetimeoffset UpdatedAt
        rowversion Version
    }
    agents_RefinementRounds {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        int RoundNumber
        tinyint ProposedScore
        tinyint Outcome
        tinyint ConfirmedScore
        datetimeoffset CreatedAt
        datetimeoffset EvaluatedAt
        nvarchar2000 Rationale
        nvarchar2000 EvaluationRationale
        uniqueidentifier ProducedByRunId FK
        uniqueidentifier EvaluatedByRunId FK
        rowversion Version
        datetimeoffset SupersededAt "null"
        bit StartedByRetry
    }
    agents_RefinementQuestions {
        uniqueidentifier Id PK
        uniqueidentifier RefinementRoundId FK
        nvarchar2000 Text
        uniqueidentifier QuestionCommentId FK
        uniqueidentifier AnswerCommentId FK
        datetimeoffset AnsweredAt
    }
    agents_AgentRuns {
        uniqueidentifier Id PK
        uniqueidentifier TaskItemId FK
        tinyint Kind
        tinyint Status
        datetimeoffset QueuedAt
        datetimeoffset StartedAt
        datetimeoffset FinishedAt
        bigint TokensIn
        bigint TokensOut
        int TokenBudget
        nvarchar2000 FailureReason
        int ReviewCycles
        int TestCycles
        tinyint NextStage
        int Attempt
        int LimitsMaxAttempts
        tinyint EscalationKind
        datetimeoffset LastHeartbeatAt
        nvarchar200 Model
        nvarchar100 PromptTemplate
        datetimeoffset CancellationRequestedAt
        uniqueidentifier CancellationRequestedBy FK
        int Limits_Profile
        char40 BaseCommit
        nvarchar255 Branch
        rowversion Version
        int Trigger
        uniqueidentifier RetryOf "null"
        nvarchar500 FailureDetail "null"
    }
    agents_StageExecutions {
        uniqueidentifier Id PK
        uniqueidentifier AgentRunId FK
        tinyint Stage
        int Cycle
        nvarchar_max Output
        tinyint Outcome
        tinyint Findings
        bigint TokensIn
        bigint TokensOut
        datetimeoffset At
        nvarchar100 PromptTemplate
    }
    agents_ChangeProposals {
        uniqueidentifier Id PK
        uniqueidentifier AgentRunId FK, UK
        nvarchar_max Plan
        nvarchar_max DesignNotes
        nvarchar_max Patch
        nvarchar_max TestSummary
        nvarchar_max EditsJson
        char40 BaseCommit
        nvarchar255 Branch
        datetimeoffset CreatedAt
    }

    identity_Users ||--o{ identity_RefreshTokens : "cascade"
    identity_Teams ||--o{ identity_TeamMembers : "cascade"
    identity_Users ||--o{ identity_TeamMembers : "member"
    projects_Projects ||--o{ projects_ProjectAccess : "cascade"
    identity_Teams ||--o{ projects_ProjectAccess : "granted to"
    identity_Users ||--o{ projects_ProjectAccess : "granted by"
    projects_Projects ||--o| projects_RepositoryLinks : "cascade"
    projects_RepositoryLinks ||--o{ projects_RepositoryBranches : "cascade"
    projects_Projects ||--o{ tasks_TaskItems : "no action"
    identity_Users ||--o{ tasks_TaskItems : "reporter / assignee"
    tasks_TaskItems ||--o{ tasks_Comments : "cascade"
    tasks_TaskItems ||--o{ tasks_TaskLinks : "source, cascade"
    tasks_TaskItems ||--o{ tasks_TaskLinks : "target, no action"
    tasks_TaskItems ||--o{ tasks_Attachments : "cascade"
    tasks_TaskItems ||--o{ tasks_Reassignments : "cascade"
    tasks_TaskItems ||--o{ tasks_Checkpoints : "cascade"
    tasks_TaskItems ||--o{ tasks_TaskSummaries : "cascade"
    tasks_TaskItems ||--o{ tasks_ActivityEntries : "no action"
    identity_Users ||--o{ tasks_Comments : "author"
    identity_Users ||--o{ tasks_Attachments : "uploaded by"
    identity_Users ||--o{ tasks_Reassignments : "from / to / by"
    identity_Users ||--o{ tasks_Checkpoints : "author"
    identity_Users ||--o{ tasks_TaskSummaries : "author"
    identity_Users ||--o{ tasks_ActivityEntries : "actor"
    identity_Users ||--o| agents_AiProviderConfigs : "updated by"
    tasks_TaskItems ||--o{ agents_RefinementRounds : "no action"
    agents_RefinementRounds ||--o{ agents_RefinementQuestions : "cascade"
    tasks_Comments ||--o{ agents_RefinementQuestions : "question / answer, no action"
    tasks_TaskItems ||--o{ agents_AgentRuns : "no action"
    agents_AgentRuns ||--o{ agents_StageExecutions : "cascade"
    agents_AgentRuns ||--o| agents_ChangeProposals : "cascade"
```

## 4. Decisions to confirm at the gate

These are not fixed by the brief. Defaults below are what the workstreams will build unless told otherwise.

1. **Child PKs equal to a foreign key**: `TeamMembers` and `ProjectAccess` use the domain's entity `Id` (a `UserId` / `TeamId`), so the PK is the composite (parent, Id) and doubles as the required unique index.
2. **String lengths without a domain limit**: PasswordHash 512, TokenHash 256, Title 200, Url 2048, ciphertexts 4000, notes/instructions/questions 2000-4000, BlockedText 1000, Model 200. Project.Description is `nvarchar(4000)` (domain limit 4000), not `max`.
3. **LLM text** (`ChangeProposal.Plan/DesignNotes/TestSummary`, `TaskSummary.Body`) is `nvarchar(max)` although the brief lists only Description, comment bodies, Patch, Output and Data.
4. **`Comments.ReplyTo` and `RefreshTokens.ReplacedBy`** are plain columns without an FK (same-aggregate references; avoids self-referencing cascade restrictions).
5. **`RefinementQuestions.QuestionCommentId/AnswerCommentId`** are FKs to `tasks.Comments` (NO ACTION) because the domain stores real comment ids; this is a cross-module FK.
6. **Extra CHECKs** beyond the brief: `NextTaskNumber >= 1`, `SizeBytes > 0`, `RoundNumber >= 1`, `MaxTokensPerRun > 0`, block pair and token pair consistency.
7. **`ProjectAccess`** keeps its singular name (uncountable, as written in the brief's index list); the single-row table is `AiProviderConfigs` (plural rule) with the CHECK on `Id`.
8. **`Actor` FK columns** are shared between the complex property and a shadow FK property (verified to generate one column with FK + CHECK).
9. **TaskItem hard delete** is not implemented (D3): the port has no delete.
