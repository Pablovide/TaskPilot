# TaskPilot database schema

Derived from `src/TaskPilot.Domain`. Source of truth is the EF Core Fluent API in
`src/TaskPilot.Infrastructure.Impl/Persistence`; the SQL in `db/init/010-schema.sql` is generated from it
(`dotnet ef migrations script --idempotent`). **This document is the contract the mapping workstreams build to.**

Known gaps, found during the PostgreSQL migration and pre-dating it (unrelated to the database engine; not fixed by that batch,
see `docs/orchestration/postgres-migration/status.md` DECISION L8): missing columns `AiProviderConfigs.CredentialKind`,
`AiProviderConfigs.MaxUsdPerCall`, `AgentRuns.ReportedCostUsd`.

## 1. Conventions (implemented in `Persistence/Conventions`)

| Topic | Rule |
|---|---|
| Schemas | `identity`, `projects`, `tasks`, `agents`. Tables plural PascalCase, columns PascalCase, PK `Id`. |
| Strongly typed IDs | One `StronglyTypedIdConverter<TId>` registered for every `Common.Ids` type -> `uuid`. |
| Enums | Every domain enum -> `smallint`; each column also gets `CK_<Table>_<Column>` (`IN (...)`, `BETWEEN 0 AND 7` for the flags enum). |
| `TaskNumber` | Converter -> `int` (a converted column can carry the unique `(ProjectId, Number)` index; a complex type cannot). |
| `Score` | Converter -> `smallint`, `CK ... IN (1,2,3,5,8,13)` (a nullable struct cannot be a complex type). |
| Timestamps | `timestamp(3) with time zone` everywhere (convention), always written in UTC ([ADR 0155](../adr/0155-postgresql-types-and-collations.md)). Written `timestamptz` in the diagram. |
| Concurrency | Every aggregate root has the shadow property `Version` (`uint`, concurrency token) via `AggregateRootConvention`. It reads PostgreSQL's system column `xmin`, so no table has a version column of its own ([ADR 0154](../adr/0154-postgresql-xmin-concurrency.md)); `DomainEvents` is never mapped. |
| Value objects | Complex types inline in the owner table (`Email`, `DisplayName`, `PasswordHash`, `TeamName`, `ProjectName`, `ProjectKey`, `BranchName`, `EncryptedSecret`, `RepositoryUrl`, `BlockReason`, `TokenUsage`, `RunLimits`, `TaskNumber`). Every property is mapped explicitly (EF does not map get-only properties of complex types by convention). |
| Actor | Two columns `<Name>Kind` (smallint) + `<Name>UserId` (uuid NULL, FK -> `identity.Users`, NO ACTION) and `CK_<Table>_<Name>`: `UserId IS NOT NULL` exactly when `Kind = 0 (Human)`. The only optional actor is `Assignee`; it allows both columns NULL. Helper: `HasActor`. **Exception:** the optional `Assignee` has no EF-modelled FK (EF Core 10.0.13 crashes in `AcceptChanges` when an optional complex property shares a column with a shadow FK property); its FK and index `IX_TaskItems_AssigneeUserId` are added by hand in the `InitialPostgres` migration. |
| Cross-aggregate refs | FK columns, `ON DELETE NO ACTION`, no navigation properties. |
| Child entities | Own tables, `ON DELETE CASCADE` from the aggregate root only. |
| Strings | Explicit max lengths (below); `text` for Description, comment/summary bodies, Patch, Output, Data and LLM text. |

## 2. Tables (23 + `__EFMigrationsHistory`)

`R` = aggregate root (version from the system column `xmin`, ADR 0154). `PK` primary key, `FK` foreign key, `UQ` unique index, `IX` index.

The database is PostgreSQL 17 ([ADR 0157](../adr/0157-postgresql-instead-of-sql-server.md)). Notes below about "existing rows" or a named
migration are history: the migrations they describe were replaced by the single `InitialPostgres` (ADR 0155).

### identity (4)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **Users** R | Id, Email varchar(254), DisplayName varchar(100) COLLATE "und-x-icu" (list order only), PasswordHash varchar(512), Role smallint, IsActive boolean, CreatedAt | UQ Email; CK Role |
| RefreshTokens | Id, UserId, TokenHash varchar(256), ExpiresAt, RevokedAt NULL, ReplacedBy NULL (RefreshTokenId, no FK) | FK UserId -> Users CASCADE; IX UserId; IX TokenHash (lookup `GetByRefreshTokenHashAsync`) |
| **Teams** R | Id, Name varchar(100) | UQ Name (nondeterministic ICU `case_insensitive` collation, ADR 0155) |
| TeamMembers | TeamId, UserId (the entity `Id`), JoinedAt | PK (TeamId, UserId) = the required unique pair; FK TeamId -> Teams CASCADE; FK UserId -> Users NO ACTION; IX UserId |

### projects (4)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **Projects** R | Id, Name varchar(100) COLLATE "und-x-icu" (list order only), Key varchar(10), Description varchar(4000), CreatedAt, Archived boolean, NextTaskNumber int | UQ Key; CK NextTaskNumber >= 1 |
| ProjectAccess | ProjectId, TeamId (the entity `Id`), GrantedBy, GrantedAt | PK (ProjectId, TeamId) = required unique pair; FK ProjectId -> Projects CASCADE; FK TeamId -> Teams NO ACTION; FK GrantedBy -> Users NO ACTION; IX TeamId, IX GrantedBy |
| RepositoryLinks | Id, ProjectId, Url varchar(2048), DefaultBranch varchar(255), CredentialCiphertext varchar(4000) NULL, SyncStatus smallint (default 0 NeverSynced for existing rows), LastSyncedAt NULL, LastSyncError varchar(500) NULL, HeadCommit varchar(40) NULL, RepositorySizeBytes bigint NULL (task 3.5b), SyncStateChangedAt timestamp(3) with time zone NULL (when Queued/Syncing began; stale detection), AllowAgentPush boolean default false (ADR 0164), RemoteDefaultBranch varchar(255) NULL (named by the remote at the last successful sync, ADR 0168), version of its own from `xmin` (concurrency token, ADR 0154; review 1 R1-02, R1-05) | FK ProjectId -> Projects CASCADE; UQ ProjectId (one link per project); CK SyncStatus |
| RepositoryBranches | RepositoryLinkId, Name varchar(255) COLLATE "C" (git names are case-sensitive), HeadCommit varchar(40), LastCommitAt (task 3.5b, ADR 0103; owned by RepositoryLinks, replaced on every successful sync, at most 500 per link) | PK (RepositoryLinkId, Name) = the required unique pair; FK RepositoryLinkId -> RepositoryLinks CASCADE |

### tasks (8)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **TaskItems** R | Id, ProjectId, Number int, Title varchar(200), Description text, Reporter (ReporterKind, ReporterUserId), Assignee (AssigneeKind NULL, AssigneeUserId NULL), ReportedAt, UpdatedAt, ResolvedAt NULL, Score smallint NULL, WorkingBranch varchar(255) NULL, Status smallint, Position numeric(28,10), BlockedText varchar(1000) NULL, BlockedAt NULL, BlockedByAgent boolean NULL (ADR 0138: NULL when not blocked; the migration set false on existing blocks) | FK ProjectId -> Projects NO ACTION; UQ (ProjectId, Number); IX (ProjectId, Status, Position); IX ReporterUserId, AssigneeUserId; CK Status, Score, Reporter, Assignee; CK Blocked pair (`BlockedText` and `BlockedAt` both NULL or both set) |
| Comments | Id, TaskItemId, Author (AuthorKind, AuthorUserId), Body text, CreatedAt, EditedAt NULL, ReplyTo NULL (CommentId, same task, no FK) | FK TaskItemId -> TaskItems CASCADE; IX TaskItemId, AuthorUserId, ReplyTo; CK Author |
| TaskLinks | Id, SourceTaskId (owning task), TargetTaskId, LinkType smallint | FK SourceTaskId -> TaskItems CASCADE; FK TargetTaskId -> TaskItems NO ACTION; UQ (SourceTaskId, TargetTaskId, LinkType); IX TargetTaskId; CK LinkType |
| Attachments | Id, TaskItemId, FileName varchar(255), ContentType varchar(255), SizeBytes bigint, StorageKey varchar(1024), UploadedBy, UploadedAt | FK TaskItemId CASCADE; FK UploadedBy -> Users NO ACTION; IX TaskItemId, UploadedBy; CK SizeBytes > 0 |
| Reassignments | Id, TaskItemId, From (FromKind, FromUserId), To (ToKind, ToUserId), ContextNote varchar(4000) NULL (ADR 0137), Instruction varchar(4000) NULL, Branch varchar(255), By (ByKind, ByUserId), At | FK TaskItemId CASCADE; IX TaskItemId, FromUserId, ToUserId, ByUserId; CK From, To, By |
| Checkpoints | Id, TaskItemId, Kind smallint, Note varchar(4000), Author (AuthorKind, AuthorUserId), At | FK TaskItemId CASCADE; IX TaskItemId, AuthorUserId; CK Kind, Author |
| TaskSummaries | Id, TaskItemId, Author (AuthorKind, AuthorUserId), Body varchar(4000) (3.7, was unlimited), Outcome smallint, At, RunId uuid NULL (3.7, C15: the pipeline run the summary closes; no FK, Tasks never references the Agents tables) | FK TaskItemId CASCADE; IX TaskItemId, AuthorUserId, RunId; CK Outcome, Author |
| **ActivityEntries** R (append-only) | Id, TaskItemId, Actor (ActorKind, ActorUserId), Type smallint, Data text, TokensIn bigint NULL, TokensOut bigint NULL, Model varchar(200) NULL, EstimatedCostUsd numeric(18,6) NULL (R12, task 3.5a), OccurredAt | FK TaskItemId -> TaskItems NO ACTION; IX (TaskItemId, OccurredAt DESC); IX ActorUserId; CK Type (0..24: ActivityType, last widened by the migration `AgentDeliveries`, ADR 0164), Actor; CK tokens both NULL or both set; CK EstimatedCostUsd NULL or >= 0 |

### agents (7)

| Table | Columns | Keys / indexes / checks |
|---|---|---|
| **AiProviderConfigs** R (single row) | Id, Kind smallint, Model varchar(200), Endpoint varchar(2048) NULL, ApiKeyCiphertext varchar(4000) NULL, MaxTokensPerRun int, UpdatedBy, UpdatedAt | CK `Id = 'a1b2c3d4-0000-4000-8000-000000000001'` (AiProviderConfigId.Instance); FK UpdatedBy -> Users NO ACTION; IX UpdatedBy; CK Kind, MaxTokensPerRun > 0 |
| **RefinementRounds** R | Id, TaskItemId, RoundNumber int, ProposedScore smallint, Outcome smallint, ConfirmedScore smallint NULL, CreatedAt, EvaluatedAt NULL, Rationale varchar(2000) (3.6; existing rows get ''), EvaluationRationale varchar(2000) NULL, ProducedByRunId NULL, EvaluatedByRunId NULL, SupersededAt NULL, StartedByRetry boolean default false (ADR 0138) | FK TaskItemId -> TaskItems NO ACTION; FK ProducedByRunId, EvaluatedByRunId -> AgentRuns NO ACTION (each indexed); UQ (TaskItemId, RoundNumber); CK Outcome, ProposedScore, ConfirmedScore, RoundNumber >= 1 |
| RefinementQuestions | Id, RefinementRoundId, Text varchar(2000), QuestionCommentId, AnswerCommentId NULL, AnsweredAt NULL | FK RefinementRoundId CASCADE; FK QuestionCommentId, AnswerCommentId -> tasks.Comments NO ACTION; IX RefinementRoundId, QuestionCommentId, AnswerCommentId |
| **AgentRuns** R | Id, TaskItemId, Kind smallint, Status smallint, QueuedAt, StartedAt NULL, FinishedAt NULL, TokensIn bigint, TokensOut bigint, TokenBudget int, FailureReason varchar(2000) NULL, LimitsMaxReviewCycles / LimitsMaxTestCycles / LimitsMaxStageExecutions / LimitsMaxAttempts int, Limits_Profile smallint (3.8, C3: PipelineProfile, Minimal = 0 for existing rows), ReviewCycles int, TestCycles int, NextStage smallint NULL, Attempt int, EscalationKind smallint NULL, LastHeartbeatAt NULL, Model varchar(200) NULL, PromptTemplate varchar(100) NULL, CancellationRequestedAt NULL, CancellationRequestedBy NULL (3.6), BaseCommit char(40) NULL, Branch varchar(255) NULL (3.8, C10), Trigger int default 0, RetryOf uuid NULL (no FK), FailureDetail varchar(500) NULL (ADR 0138) | FK TaskItemId -> TaskItems NO ACTION; FK CancellationRequestedBy -> Users NO ACTION (indexed); IX (TaskItemId, Status) (active runs, runs of a task); UX_AgentRuns_TaskItemId_Active UNIQUE (TaskItemId) WHERE "Status" IN (0, 1) (single active run, ADR 0044; violation -> `Agents.RunAlreadyActive`); IX (Status, QueuedAt) (sweeper stale query); CK Kind, Status, NextStage, EscalationKind (0..5), Attempt >= 0, Trigger (0, 1) |
| StageExecutions | Id, AgentRunId, Stage smallint, Cycle int, Output text (3.8: camelCase JSON of the stage record, C6), Outcome smallint, Findings smallint, TokensIn bigint, TokensOut bigint, At, PromptTemplate varchar(100) NULL (3.8, C6) | FK AgentRunId CASCADE; IX AgentRunId; CK Stage, Outcome (0..3, MissingContext added in 3.8), Findings (0..7) |
| ChangeProposals | Id, AgentRunId, Plan, DesignNotes, Patch, TestSummary, EditsJson (all text; EditsJson 3.8), BaseCommit char(40), Branch varchar(255) (3.8, C10), CreatedAt | FK AgentRunId CASCADE; UQ AgentRunId (0..1 per run) |
| **AgentDeliveries** R (ADR 0164) | Id, AgentRunId, TaskItemId, ProjectId, RepositoryLinkId (no FK: the delivery outlives the link), RepositoryUrl varchar(2048) (the URL of the link when the run succeeded, ADR 0168), Branch / TargetBranch varchar(255) COLLATE "C", BaseCommit varchar(40), CommitSubject varchar(72), CommitSha varchar(40) NULL (saved before the push), PullRequestNumber int NULL, PullRequestUrl varchar(2048) NULL, Status smallint, FailureCode smallint NULL, Attempt int, AutomaticAttempts int, AttemptStartedAt NULL, CreatedAt, UpdatedAt, PushedAt NULL | FK AgentRunId -> AgentRuns, TaskItemId -> TaskItems, ProjectId -> Projects, all NO ACTION; UQ AgentRunId (one per run); IX (TaskItemId, CreatedAt), ProjectId, (RepositoryLinkId, Branch, PushedAt) (last push of a branch), (Status, UpdatedAt) (sweep); CK Status (0..4), FailureCode (0..19), Attempt >= 1, AutomaticAttempts 1..3; CK PushedCommit (PushedAt needs CommitSha); CK PullRequest (number and URL together, number >= 1, only Delivered); CK StatusData (Pending: not pushed, no failure; Pushed: pushed, failure NULL or 14..19; Delivered: pushed, no failure; Conflict: failure 0; Failed: failure 1..13, 18 or 19) |

Totals: identity 4, projects 4, tasks 8, agents 7 = **23 tables** (+ `__EFMigrationsHistory`).

## 3. Entity-relationship diagram

```mermaid
erDiagram
    identity_Users {
        uuid Id PK
        varchar254 Email UK
        varchar100 DisplayName
        varchar512 PasswordHash
        smallint Role
        boolean IsActive
        timestamptz CreatedAt
        xid Version "system column xmin"
    }
    identity_RefreshTokens {
        uuid Id PK
        uuid UserId FK
        varchar256 TokenHash
        timestamptz ExpiresAt
        timestamptz RevokedAt
        uuid ReplacedBy
    }
    identity_Teams {
        uuid Id PK
        varchar100 Name UK
        xid Version "system column xmin"
    }
    identity_TeamMembers {
        uuid TeamId PK, FK
        uuid UserId PK, FK
        timestamptz JoinedAt
    }
    projects_Projects {
        uuid Id PK
        varchar100 Name
        varchar10 Key UK
        varchar4000 Description
        timestamptz CreatedAt
        boolean Archived
        int NextTaskNumber
        xid Version "system column xmin"
    }
    projects_ProjectAccess {
        uuid ProjectId PK, FK
        uuid TeamId PK, FK
        uuid GrantedBy FK
        timestamptz GrantedAt
    }
    projects_RepositoryLinks {
        uuid Id PK
        uuid ProjectId FK, UK
        varchar2048 Url
        varchar255 DefaultBranch
        varchar4000 CredentialCiphertext
        smallint SyncStatus
        timestamptz LastSyncedAt
        varchar500 LastSyncError
        varchar40 HeadCommit
        bigint RepositorySizeBytes
        boolean AllowAgentPush
        varchar255 RemoteDefaultBranch
    }
    projects_RepositoryBranches {
        uuid RepositoryLinkId PK, FK
        varchar255 Name PK
        varchar40 HeadCommit
        timestamptz LastCommitAt
    }
    tasks_TaskItems {
        uuid Id PK
        uuid ProjectId FK
        int Number
        varchar200 Title
        text Description
        smallint ReporterKind
        uuid ReporterUserId FK
        smallint AssigneeKind
        uuid AssigneeUserId FK
        smallint Status
        smallint Score
        numeric Position
        varchar255 WorkingBranch
        varchar1000 BlockedText
        timestamptz BlockedAt
        boolean BlockedByAgent "null"
        timestamptz ReportedAt
        timestamptz UpdatedAt
        timestamptz ResolvedAt
        xid Version "system column xmin"
    }
    tasks_Comments {
        uuid Id PK
        uuid TaskItemId FK
        smallint AuthorKind
        uuid AuthorUserId FK
        text Body
        timestamptz CreatedAt
        timestamptz EditedAt
        uuid ReplyTo
    }
    tasks_TaskLinks {
        uuid Id PK
        uuid SourceTaskId FK
        uuid TargetTaskId FK
        smallint LinkType
    }
    tasks_Attachments {
        uuid Id PK
        uuid TaskItemId FK
        varchar255 FileName
        varchar255 ContentType
        bigint SizeBytes
        varchar1024 StorageKey
        uuid UploadedBy FK
        timestamptz UploadedAt
    }
    tasks_Reassignments {
        uuid Id PK
        uuid TaskItemId FK
        smallint FromKind
        uuid FromUserId FK
        smallint ToKind
        uuid ToUserId FK
        smallint ByKind
        uuid ByUserId FK
        varchar4000 ContextNote "null"
        varchar4000 Instruction
        varchar255 Branch
        timestamptz At
    }
    tasks_Checkpoints {
        uuid Id PK
        uuid TaskItemId FK
        smallint Kind
        varchar4000 Note
        smallint AuthorKind
        uuid AuthorUserId FK
        timestamptz At
    }
    tasks_TaskSummaries {
        uuid Id PK
        uuid TaskItemId FK
        smallint AuthorKind
        uuid AuthorUserId FK
        varchar4000 Body
        smallint Outcome
        timestamptz At
        uuid RunId
    }
    tasks_ActivityEntries {
        uuid Id PK
        uuid TaskItemId FK
        smallint ActorKind
        uuid ActorUserId FK
        smallint Type
        text Data
        bigint TokensIn
        bigint TokensOut
        timestamptz OccurredAt
        xid Version "system column xmin"
    }
    agents_AiProviderConfigs {
        uuid Id PK
        smallint Kind
        varchar200 Model
        varchar2048 Endpoint
        varchar4000 ApiKeyCiphertext
        int MaxTokensPerRun
        uuid UpdatedBy FK
        timestamptz UpdatedAt
        xid Version "system column xmin"
    }
    agents_RefinementRounds {
        uuid Id PK
        uuid TaskItemId FK
        int RoundNumber
        smallint ProposedScore
        smallint Outcome
        smallint ConfirmedScore
        timestamptz CreatedAt
        timestamptz EvaluatedAt
        varchar2000 Rationale
        varchar2000 EvaluationRationale
        uuid ProducedByRunId FK
        uuid EvaluatedByRunId FK
        xid Version "system column xmin"
        timestamptz SupersededAt "null"
        boolean StartedByRetry
    }
    agents_RefinementQuestions {
        uuid Id PK
        uuid RefinementRoundId FK
        varchar2000 Text
        uuid QuestionCommentId FK
        uuid AnswerCommentId FK
        timestamptz AnsweredAt
    }
    agents_AgentRuns {
        uuid Id PK
        uuid TaskItemId FK
        smallint Kind
        smallint Status
        timestamptz QueuedAt
        timestamptz StartedAt
        timestamptz FinishedAt
        bigint TokensIn
        bigint TokensOut
        int TokenBudget
        varchar2000 FailureReason
        int ReviewCycles
        int TestCycles
        smallint NextStage
        int Attempt
        int LimitsMaxAttempts
        smallint EscalationKind
        timestamptz LastHeartbeatAt
        varchar200 Model
        varchar100 PromptTemplate
        timestamptz CancellationRequestedAt
        uuid CancellationRequestedBy FK
        smallint Limits_Profile
        char40 BaseCommit
        varchar255 Branch
        xid Version "system column xmin"
        int Trigger
        uuid RetryOf "null"
        varchar500 FailureDetail "null"
    }
    agents_StageExecutions {
        uuid Id PK
        uuid AgentRunId FK
        smallint Stage
        int Cycle
        text Output
        smallint Outcome
        smallint Findings
        bigint TokensIn
        bigint TokensOut
        timestamptz At
        varchar100 PromptTemplate
    }
    agents_ChangeProposals {
        uuid Id PK
        uuid AgentRunId FK, UK
        text Plan
        text DesignNotes
        text Patch
        text TestSummary
        text EditsJson
        char40 BaseCommit
        varchar255 Branch
        timestamptz CreatedAt
    }
    agents_AgentDeliveries {
        uuid Id PK
        uuid AgentRunId FK, UK
        uuid TaskItemId FK
        uuid ProjectId FK
        uuid RepositoryLinkId
        varchar2048 RepositoryUrl
        varchar255 Branch
        varchar255 TargetBranch
        varchar40 BaseCommit
        varchar72 CommitSubject
        varchar40 CommitSha
        int PullRequestNumber
        varchar2048 PullRequestUrl
        smallint Status
        smallint FailureCode
        int Attempt
        int AutomaticAttempts
        timestamptz AttemptStartedAt
        timestamptz CreatedAt
        timestamptz UpdatedAt
        timestamptz PushedAt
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
    agents_AgentRuns ||--o| agents_AgentDeliveries : "no action"
    tasks_TaskItems ||--o{ agents_AgentDeliveries : "no action"
    projects_Projects ||--o{ agents_AgentDeliveries : "no action"
```

## 4. Decisions to confirm at the gate

These are not fixed by the brief. Defaults below are what the workstreams will build unless told otherwise.

1. **Child PKs equal to a foreign key**: `TeamMembers` and `ProjectAccess` use the domain's entity `Id` (a `UserId` / `TeamId`), so the PK is the composite (parent, Id) and doubles as the required unique index.
2. **String lengths without a domain limit**: PasswordHash 512, TokenHash 256, Title 200, Url 2048, ciphertexts 4000, notes/instructions/questions 2000-4000, BlockedText 1000, Model 200. Project.Description is `varchar(4000)` (domain limit 4000), not `text`.
3. **LLM text** (`ChangeProposal.Plan/DesignNotes/TestSummary`, `TaskSummary.Body`) is `text` although the brief lists only Description, comment bodies, Patch, Output and Data.
4. **`Comments.ReplyTo` and `RefreshTokens.ReplacedBy`** are plain columns without an FK (same-aggregate references; avoids self-referencing cascade restrictions).
5. **`RefinementQuestions.QuestionCommentId/AnswerCommentId`** are FKs to `tasks.Comments` (NO ACTION) because the domain stores real comment ids; this is a cross-module FK.
6. **Extra CHECKs** beyond the brief: `NextTaskNumber >= 1`, `SizeBytes > 0`, `RoundNumber >= 1`, `MaxTokensPerRun > 0`, block pair and token pair consistency.
7. **`ProjectAccess`** keeps its singular name (uncountable, as written in the brief's index list); the single-row table is `AiProviderConfigs` (plural rule) with the CHECK on `Id`.
8. **`Actor` FK columns** are shared between the complex property and a shadow FK property (verified to generate one column with FK + CHECK).
9. **TaskItem hard delete** is not implemented (D3): the port has no delete.
