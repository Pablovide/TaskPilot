# TaskPilot domain model

Design check for `src/TaskPilot.Domain`. Source of truth for the rules is the shared domain brief
(defaults D1-D7 and the module specification). This document turns it into a folder layout, a type
inventory, per-module class diagrams and a list of ambiguities with proposed resolutions.

Status legend: **spec** = named in the brief; **proposed** = not named in the brief but required by it
(an ID type, a value object, an error catalog, a repository port...).

## 1. Folder and namespace tree

Folder = namespace, one public type per file, file-scoped namespaces. Root namespace `TaskPilot.Domain`.
Dependencies point to `Common` only. Modules never reference each other's folders.

> **Deviation from the brief (see A-1):** aggregate folders are *pluralised* (`Users`, `Teams`,
> `TaskItems`, ...) so a namespace never has the same name as the aggregate root type inside it.
> If the coordinator rejects this, rename the folders back and expect CS0118 / CS0234 at every consumer.

```text
src/TaskPilot.Domain.Contracts/   (model and ports; services live in src/TaskPilot.Domain.Impl/, ADR 0066)
├── DomainServiceCollectionExtensions.cs        (exists: AddDomain, no registrations yet)
├── Common/
│   ├── Results/            TaskPilot.Domain.Common.Results
│   │   ├── Error.cs
│   │   ├── ErrorType.cs                         (proposed)
│   │   ├── Result.cs
│   │   ├── ResultOfT.cs                         (Result<T>)
│   │   └── ResultExtensions.cs                  (Match)
│   ├── Primitives/         TaskPilot.Domain.Common.Primitives
│   │   ├── Entity.cs                            (Entity<TId>)
│   │   ├── AggregateRoot.cs                     (AggregateRoot<TId>)
│   │   ├── IDomainEvent.cs
│   │   └── IUnitOfWork.cs
│   ├── Ids/                TaskPilot.Domain.Common.Ids
│   │   └── UserId, TeamId, ProjectId, TaskItemId, CommentId, AttachmentId, TaskLinkId,
│   │       ReassignmentId, CheckpointId, TaskSummaryId, ActivityEntryId, AiProviderConfigId,
│   │       RefinementRoundId, RefinementQuestionId, AgentRunId, StageExecutionId,
│   │       ChangeProposalId, RefreshTokenId, RepositoryLinkId   (one file each)
│   └── ValueObjects/       TaskPilot.Domain.Common.ValueObjects
│       ├── Actor.cs
│       ├── ActorKind.cs
│       ├── TaskNumber.cs, BranchName.cs         (proposed, see A-3, A-6)
│       ├── Role.cs                              (proposed move, see A-4)
│       ├── Score.cs                             (proposed move, see A-5)
│       ├── ReadyRefinement.cs                   (proposed, see A-5)
│       ├── TokenUsage.cs
│       └── EncryptedSecret.cs
├── Identity/
│   ├── Users/              TaskPilot.Domain.Identity.Users
│   │   ├── User.cs, RefreshToken.cs, Email.cs, DisplayName.cs, PasswordHash.cs
│   │   ├── IUserRepository.cs
│   │   └── UserCreated.cs
│   ├── Teams/              TaskPilot.Domain.Identity.Teams
│   │   ├── Team.cs, TeamMember.cs, TeamName.cs
│   │   ├── ITeamRepository.cs
│   │   └── TeamCreated.cs
│   └── IdentityErrors.cs   TaskPilot.Domain.Identity
├── Projects/
│   ├── Projects/           TaskPilot.Domain.Projects.Projects
│   │   ├── Project.cs, ProjectAccess.cs, RepositoryLink.cs
│   │   ├── ProjectKey.cs, ProjectName.cs, RepositoryUrl.cs
│   │   ├── IProjectRepository.cs
│   │   ├── ProjectCreated.cs, ProjectAccessGranted.cs, ProjectAccessRevoked.cs
│   │   ├── SyncStatus.cs, SyncTransition.cs, CommitSha.cs, RepositoryBranch.cs      (task 3.5b)
│   │   └── RepositoryCredentialUpdate.cs, RepositorySyncFailure.cs, RepositorySyncFailures.cs
│   ├── Repositories/       TaskPilot.Domain.Projects.Repositories   (task 3.5b, ports of the repository access)
│   │   ├── IRepositoryUrlPolicy.cs
│   │   └── IRepositoryCloneStore.cs, RepositorySyncTarget.cs, RepositorySyncOutcome.cs
│   └── ProjectErrors.cs    TaskPilot.Domain.Projects
├── Tasks/
│   ├── TaskItems/          TaskPilot.Domain.Tasks.TaskItems
│   │   ├── TaskItem.cs, TaskStatus.cs, BlockReason.cs
│   │   ├── Comment.cs, TaskLink.cs, LinkType.cs, Attachment.cs, Reassignment.cs
│   │   ├── Checkpoint.cs, CheckpointKind.cs, TaskSummary.cs, SummaryOutcome.cs
│   │   ├── ITaskItemRepository.cs
│   │   └── TaskCreated.cs, TaskStatusChanged.cs, TaskReassigned.cs, TaskBlocked.cs,
│   │       TaskUnblocked.cs, CommentAdded.cs
│   ├── Activity/           TaskPilot.Domain.Tasks.Activity
│   │   ├── ActivityEntry.cs, ActivityType.cs
│   │   └── IActivityEntryRepository.cs
│   └── TaskErrors.cs       TaskPilot.Domain.Tasks
└── Agents/
    ├── Providers/          TaskPilot.Domain.Agents.Providers
    │   ├── AiProviderConfig.cs, ProviderKind.cs
    │   ├── IAiProviderConfigRepository.cs
    │   └── AiProviderConfigChanged.cs
    ├── Refinement/         TaskPilot.Domain.Agents.Refinement
    │   ├── RefinementRound.cs, RefinementQuestion.cs, RefinementOutcome.cs
    │   ├── IRefinementRoundRepository.cs
    │   └── RefinementRoundEvaluated.cs
    ├── Runs/               TaskPilot.Domain.Agents.Runs
    │   ├── AgentRun.cs, AgentRunKind.cs, AgentRunStatus.cs
    │   ├── StageExecution.cs, PipelineStage.cs, StageOutcome.cs, ReviewFindingKinds.cs
    │   ├── ChangeProposal.cs, RunLimits.cs
    │   ├── IAgentRunRepository.cs, AgentRunStaleness.cs
    │   ├── AgentRunReasons.cs, AgentRuntimeOptions.cs, AnalystOptions.cs
    │   └── AgentRunStatusChanged.cs, AgentRunQueued.cs
    ├── Deliveries/         TaskPilot.Domain.Agents.Deliveries   (ADR 0164)
    │   ├── AgentDelivery.cs, AgentDeliveryStatus.cs, AgentDeliveryFailure.cs, AgentDeliveryFailures.cs
    │   ├── AgentDeliveryStatusChanged.cs, CommitSubject.cs, PullRequestReference.cs
    │   ├── AgentDeliveryRules.cs, CiPaths.cs, AgentDeliveryStaleness.cs, AgentDeliveryTiming.cs
    │   ├── IAgentDeliveryRepository.cs, IDeliveryChangeBuilder.cs, DeliveryChange.cs
    │   ├── IRepositoryWriter.cs, RepositoryPushTarget.cs, RepositoryPushRequest.cs, RepositoryBranchHead.cs
    │   └── IPullRequestClient.cs, PullRequestRequest.cs
    ├── RefinementErrors.cs, AgentErrors.cs      TaskPilot.Domain.Agents
```

Test project mirrors this tree: `src/TaskPilot.Domain.Tests/<Module>/<Aggregate>/<Type>Tests.cs`
(the placeholder `UnitTest1.cs` is to be deleted by the test owner).

## 2. Type inventory

Kinds: root = aggregate root, entity = child entity, VO = value object (record / record struct),
id = strongly typed ID (readonly record struct over Guid), enum, event = domain event (record),
port = repository / unit-of-work interface, errors = static error catalog, infra = kernel plumbing.

| Type | Kind | Module | Origin |
|---|---|---|---|
| Error | VO (record) | Common | spec |
| ErrorType | enum | Common | proposed |
| Result | infra | Common | spec |
| Result&lt;T&gt; | infra | Common | spec |
| ResultExtensions (Match) | infra | Common | spec |
| Entity&lt;TId&gt; | infra | Common | spec |
| AggregateRoot&lt;TId&gt; | infra | Common | spec |
| IDomainEvent | infra | Common | spec |
| IUnitOfWork | port | Common | spec |
| UserId, TeamId, ProjectId, TaskItemId, CommentId | id | Common | spec (named) |
| AttachmentId, TaskLinkId, ReassignmentId, CheckpointId, TaskSummaryId, ActivityEntryId | id | Common | proposed |
| AiProviderConfigId, RefinementRoundId, RefinementQuestionId, AgentRunId, StageExecutionId, ChangeProposalId | id | Common | proposed |
| RefreshTokenId, RepositoryLinkId | id | Common | proposed |
| Actor | VO | Common | spec |
| ActorKind (Human, Agent) | enum | Common | spec |
| TokenUsage | VO | Common | spec |
| EncryptedSecret | VO | Common | spec |
| Role (Admin, Member) | enum | Common | proposed placement (spec puts it in Identity) |
| Score ({1,2,3,5,8,13}) | VO | Common | proposed placement (D7 names it, no module) |
| ReadyRefinement | VO | Common | proposed (A-5) |
| User | root | Identity | spec |
| RefreshToken | entity | Identity | spec |
| Email | VO | Identity | spec |
| DisplayName | VO | Identity | proposed |
| PasswordHash | VO | Identity | spec (Common conventions section) |
| IUserRepository | port | Identity | spec |
| UserCreated | event | Identity | spec |
| Team | root | Identity | spec |
| TeamMember | entity | Identity | spec |
| TeamName | VO | Identity | proposed |
| ITeamRepository | port | Identity | spec |
| TeamCreated | event | Identity | proposed |
| IdentityErrors | errors | Identity | spec |
| Project | root | Projects | spec |
| ProjectAccess | entity | Projects | spec |
| RepositoryLink | entity | Projects | spec |
| ProjectKey | VO | Projects | spec (rule only) |
| ProjectName | VO | Projects | proposed |
| TaskNumber | VO | Common | proposed (A-3) |
| RepositoryUrl | VO | Projects | proposed |
| BranchName | VO | Common | proposed (used by Projects and Tasks, A-6) |
| IProjectRepository | port | Projects | spec |
| ProjectCreated, ProjectAccessGranted, ProjectAccessRevoked | event | Projects | proposed |
| ProjectErrors | errors | Projects | spec |
| SyncStatus (NeverSynced, Queued, Syncing, Succeeded, Failed) | enum | Projects | task 3.5b |
| SyncTransition (Applied, Stale) | enum | Projects | task 3.5b |
| CommitSha, RepositoryBranch, RepositoryCredentialUpdate | VO | Projects | task 3.5b |
| RepositorySyncFailure / RepositorySyncFailures | enum / errors | Projects | task 3.5b |
| IRepositoryUrlPolicy, IRepositoryCloneStore (RepositorySyncTarget, RepositorySyncOutcome) | port | Projects | task 3.5b |
| IRepositorySyncDispatcher (SyncRepository, DeleteRepositoryClone, RepositoryMessaging) | port | Common | task 3.5b |
| IRepositoryContextProvider (RepositoryContextRequest, RepositoryContextResult, RepositoryContextFile), ITokenEstimator (CharacterTokenEstimator) | port | Agents (`Agents/Llm`) | task 3.5b |
| TaskItem | root | Tasks | spec |
| TaskStatus | enum | Tasks | spec (clash, A-7) |
| BlockReason | VO | Tasks | spec |
| Comment | entity | Tasks | spec |
| TaskLink | entity | Tasks | spec |
| LinkType (RelatesTo, Blocks, DependsOn) | enum | Tasks | spec |
| Attachment | entity | Tasks | spec |
| Reassignment | entity | Tasks | spec |
| Checkpoint | entity | Tasks | spec |
| CheckpointKind (Decision, Progress, Blocker) | enum | Tasks | spec |
| TaskSummary | entity | Tasks | spec |
| SummaryOutcome | enum | Tasks | proposed (spec says "Outcome", no values) |
| ITaskItemRepository | port | Tasks | spec |
| TaskCreated, TaskStatusChanged, TaskReassigned, TaskBlocked, CommentAdded | event | Tasks | spec |
| TaskUnblocked | event | Tasks | proposed |
| TaskUnassigned, UnassignReason (MovedToBacklog, MovedToToDo) | event, enum | Tasks | ADR 0158 |
| ActivityEntry | root | Tasks | spec |
| ActivityType | enum | Tasks | spec |
| IActivityEntryRepository | port | Tasks | proposed |
| TaskErrors | errors | Tasks | spec |
| AiProviderConfig | root | Agents | spec |
| ProviderKind (Commercial, Ollama) | enum | Agents | spec |
| IAiProviderConfigRepository | port | Agents | proposed (A-8) |
| AiProviderConfigChanged | event | Agents | proposed |
| RefinementRound | root | Agents | spec |
| RefinementQuestion | entity | Agents | spec |
| RefinementOutcome (Open, Ready, NeedsAnotherRound) | enum | Agents | spec |
| IRefinementRoundRepository | port | Agents | proposed |
| RefinementRoundEvaluated | event | Agents | spec |
| RefinementErrors | errors | Agents | spec |
| AgentRun | root | Agents | spec |
| AgentRunKind (Analyst, Pipeline) | enum | Agents | spec |
| AgentRunStatus | enum | Agents | spec |
| StageExecution | entity | Agents | spec |
| PipelineStage (Planner, Architect, Implementer, Reviewer, Tester) | enum | Agents | spec |
| StageOutcome (Pass, Bounce, Blocked, MissingContext) | enum | Agents | spec; MissingContext 3.8 (C4, ADR 0123) |
| PipelineProfile (Minimal, Full) | enum | Agents | 3.8 (C3, ADR 0123): on `RunLimits.Profile`, default Minimal; Full configurable since 9b (ADR 0162) |
| AgentStageRecorded | event | Agents | 3.8 (C6, ADR 0124): raised by `RecordStage` for every stored stage |
| PlannerOutput, ImplementerOutput (ProposedEdit, EditKind), ReviewerOutput (ReviewComment) | stage records | Agents.Llm | 3.8 (C9, ADR 0124) |
| IRepositoryFileReader (RepositoryBase, RepositoryFileState, FileStatus) | port | Agents.Llm | 3.8 (C11, ADR 0126): read-only blobs at a commit |
| PipelineOptions | options record | Agents | 3.8 (C18), 9b (ADR 0162): `Agents__Pipeline__*`; both profiles accepted, output limits for architect and tester |
| TaskSummaryAdded | event | Tasks | 3.7 (C14, ADR 0125): raised by `TaskItem.AddSummary` |
| ReviewFindingKinds | enum (flags) | Agents | proposed (A-9) |
| ChangeProposal | entity | Agents | spec; `TestsNotExecuted` is the Minimal test summary, `StaticValidationOnly` the first line of the Full one (ADR 0162) |
| RunLimits | VO | Agents | proposed (A-9) |
| IAgentRunRepository | port | Agents | proposed |
| AgentRunStatusChanged | event | Agents | spec |
| AgentRunQueued | event | Agents | 3.6 (C6, ADR 0113): raised by `Queue` with the queuing actor |
| AgentDeliveryId | id | Common | ADR 0164 |
| AgentDelivery | root | Agents (`Agents/Deliveries`) | ADR 0164: the commit and pull request of one succeeded pipeline run |
| AgentDeliveryStatus, AgentDeliveryFailure / AgentDeliveryFailures | enum / errors | Agents | ADR 0164 (C12): the fixed texts and the typed port errors |
| AgentDeliveryStatusChanged | event | Agents | ADR 0164: created, and every change of status or failure code |
| CommitSubject, PullRequestReference | VO | Agents | ADR 0164 (C4, G7) |
| AgentDeliveryRules, CiPaths, AgentDeliveryStaleness, AgentDeliveryTiming | pure rules | Agents | ADR 0164 (C6 to C9, C11) |
| IAgentDeliveryRepository | port | Agents | ADR 0164 |
| IDeliveryChangeBuilder (DeliveryChange), IRepositoryWriter (RepositoryPushTarget, RepositoryPushRequest, RepositoryBranchHead), IPullRequestClient (PullRequestRequest) | port | Agents | ADR 0164 (C14, C15, G5) |
| IAgentDeliveryDispatcher (DeliverAgentRun, AgentDeliveryMessaging) | port | Common | ADR 0164 |
| AgentRunReasons | constants | Agents | 3.6 (C4): the fixed sanitized failure / escalation reasons |
| AgentRunStaleness | query predicate | Agents | 3.6 (C6): Queued older than a threshold, or Running with a stale `coalesce(LastHeartbeatAt, StartedAt)` |
| AgentRuntimeOptions, AnalystOptions | options records | Agents | 3.6 (C9), with defaults and `Validate()` |
| AgentErrors | errors | Agents | proposed (spec only names RefinementErrors) |

## 3. Class diagrams

Notation: `Entity~TId~` is `Entity<TId>`. Types from Common are drawn once per diagram with only the
members that matter. Event classes are listed with their payload.

### 3.1 Common

```mermaid
classDiagram
    class Error {
        <<record>>
        +string Code
        +string Description
        +ErrorType Type
        +None Error$
    }
    class Result {
        +bool IsSuccess
        +bool IsFailure
        +Error Error
        +Success() Result$
        +Failure(Error) Result$
    }
    class ResultOfT {
        <<Result~T~>>
        +T Value
        +Failure(Error) Result~T~$
    }
    class ResultExtensions {
        <<static>>
        +Match(onSuccess, onFailure) TOut
    }
    class IDomainEvent {
        <<interface>>
        +DateTimeOffset OccurredAt
    }
    class Entity~TId~ {
        <<abstract>>
        +TId Id
    }
    class AggregateRoot~TId~ {
        <<abstract>>
        +IReadOnlyList~IDomainEvent~ DomainEvents
        #Raise(IDomainEvent)
        +ClearDomainEvents()
    }
    class IUnitOfWork {
        <<interface>>
        +SaveChangesAsync(CancellationToken) Task~int~
    }
    class Actor {
        <<record>>
        +ActorKind Kind
        +UserId? UserId
        +Human(UserId) Actor$
        +Agent() Actor$
    }
    class ActorKind {
        <<enum>>
        Human
        Agent
    }
    class Role {
        <<enum>>
        Member
        Admin
    }
    class Score {
        <<record struct>>
        +int Value
        +Create(int) Result~Score~$
    }
    class TokenUsage {
        <<record>>
        +long Input
        +long Output
        +long Total
        +Create(long, long) Result~TokenUsage~$
        +Add(TokenUsage) TokenUsage
    }
    class EncryptedSecret {
        <<record>>
        +string Ciphertext
    }
    class ReadyRefinement {
        <<record>>
        +RefinementRoundId RoundId
        +TaskItemId TaskItemId
        +Score ConfirmedScore
    }
    class TypedIds {
        <<readonly record struct over Guid>>
        UserId TeamId ProjectId TaskItemId CommentId
        AttachmentId TaskLinkId ReassignmentId CheckpointId TaskSummaryId
        ActivityEntryId AiProviderConfigId RefinementRoundId RefinementQuestionId
        AgentRunId StageExecutionId ChangeProposalId RefreshTokenId RepositoryLinkId
    }
    Result <|-- ResultOfT
    Entity~TId~ <|-- AggregateRoot~TId~
    AggregateRoot~TId~ o-- IDomainEvent : collects
    Result --> Error
    Actor --> ActorKind
    Actor --> TypedIds : UserId
    ReadyRefinement --> Score
    ReadyRefinement --> TypedIds
```

### 3.2 Identity

```mermaid
classDiagram
    class AggregateRoot~TId~ {
        <<abstract, Common>>
    }
    class Entity~TId~ {
        <<abstract, Common>>
    }
    class User {
        <<aggregate root>>
        +UserId Id
        +Email Email
        +DisplayName DisplayName
        +PasswordHash PasswordHash
        +Role Role
        +bool IsActive
        +DateTimeOffset CreatedAt
        +IReadOnlyList~RefreshToken~ RefreshTokens
        +Create(User creator, Email, DisplayName, PasswordHash, Role, bool emailTaken, DateTimeOffset now) Result~User~$
        +Deactivate(DateTimeOffset now) Result
        +Reactivate() Result
        +ChangeRole(Role newRole, int activeAdminCount) Result
        +ChangePassword(PasswordHash) Result
        +IssueRefreshToken(TokenHash, ExpiresAt, now) Result~RefreshToken~
        +RotateRefreshToken(RefreshTokenId, newHash, newExpiry, now) Result~RefreshToken~
        +RevokeAllRefreshTokens(DateTimeOffset now)
    }
    class RefreshToken {
        <<entity>>
        +RefreshTokenId Id
        +string TokenHash
        +DateTimeOffset ExpiresAt
        +DateTimeOffset? RevokedAt
        +RefreshTokenId? ReplacedBy
        +IsActive(DateTimeOffset now) bool
    }
    class Email {
        <<value object>>
        +string Value
        +Create(string) Result~Email~$
    }
    class DisplayName {
        <<value object>>
        +string Value
    }
    class PasswordHash {
        <<value object>>
        +string Value
    }
    class Team {
        <<aggregate root>>
        +TeamId Id
        +TeamName Name
        +IReadOnlyList~TeamMember~ Members
        +Create(TeamName, bool nameTaken, DateTimeOffset now) Result~Team~$
        +AddMember(UserId, DateTimeOffset now) Result
        +RemoveMember(UserId) Result
    }
    class TeamMember {
        <<entity>>
        +UserId Id
        +DateTimeOffset JoinedAt
    }
    class TeamName {
        <<value object>>
        +string Value
    }
    class IUserRepository {
        <<port>>
        +GetByIdAsync(UserId) Task~User?~
        +AddAsync(User) Task
        +GetByEmailAsync(Email) Task~User?~
        +ExistsByEmailAsync(Email) Task~bool~
        +CountActiveAdminsAsync() Task~int~
        +GetByRefreshTokenHashAsync(string) Task~User?~
    }
    class ITeamRepository {
        <<port>>
        +GetByIdAsync(TeamId) Task~Team?~
        +AddAsync(Team) Task
        +ExistsByNameAsync(TeamName) Task~bool~
        +GetTeamIdsForUserAsync(UserId) Task~IReadOnlyList~TeamId~~
    }
    class IdentityErrors {
        <<static errors>>
        +EmailInvalid
        +EmailTaken
        +CreatorNotAdmin
        +UserInactive
        +LastAdmin
        +TokenExpired
        +TokenRevoked
        +TeamNameTaken
        +MemberAlreadyInTeam
        +MemberNotInTeam
    }
    class UserCreated {
        <<event>>
        +UserId UserId
        +UserId CreatedBy
        +Role Role
        +DateTimeOffset OccurredAt
    }
    class TeamCreated {
        <<event>>
        +TeamId TeamId
        +DateTimeOffset OccurredAt
    }
    AggregateRoot~TId~ <|-- User
    AggregateRoot~TId~ <|-- Team
    Entity~TId~ <|-- RefreshToken
    Entity~TId~ <|-- TeamMember
    User *-- "0..*" RefreshToken
    User *-- Email
    User *-- DisplayName
    User *-- PasswordHash
    Team *-- "0..*" TeamMember
    Team *-- TeamName
    User ..> UserCreated : raises
    Team ..> TeamCreated : raises
    IUserRepository ..> User
    ITeamRepository ..> Team
    User ..> IdentityErrors
    Team ..> IdentityErrors
```

### 3.3 Projects

```mermaid
classDiagram
    class AggregateRoot~TId~ {
        <<abstract, Common>>
    }
    class Entity~TId~ {
        <<abstract, Common>>
    }
    class Project {
        <<aggregate root>>
        +ProjectId Id
        +ProjectName Name
        +ProjectKey Key
        +string Description
        +DateTimeOffset CreatedAt
        +bool Archived
        +int NextTaskNumber
        +IReadOnlyList~ProjectAccess~ Accesses
        +RepositoryLink? RepositoryLink
        +Create(ProjectName, ProjectKey, string description, bool keyTaken, DateTimeOffset now) Result~Project~$
        +Archive() Result
        +Unarchive() Result
        +GrantAccess(TeamId, UserId actor, Role actorRole, DateTimeOffset now) Result
        +RevokeAccess(TeamId, Role actorRole) Result
        +HasAccess(IReadOnlyCollection~TeamId~ userTeams) bool
        +LinkRepository(RepositoryUrl, BranchName, EncryptedSecret?, Role actorRole, IReadOnlyCollection~TeamId~ actorTeams, bool allowAgentPush) Result
        +UpdateRepositoryLink(RepositoryUrl, BranchName, RepositoryCredentialUpdate, Role actorRole, IReadOnlyCollection~TeamId~ actorTeams, bool? allowAgentPush) Result~bool~
        +UnlinkRepository(Role actorRole, IReadOnlyCollection~TeamId~ actorTeams) Result
        +MarkSyncQueued(RepositoryLinkId) SyncTransition
        +MarkSyncStarted(RepositoryLinkId) SyncTransition
        +RecordSyncSucceeded(RepositoryLinkId, CommitSha head, long sizeBytes, IReadOnlyCollection~RepositoryBranch~ branches, DateTimeOffset now) SyncTransition
        +RecordSyncFailed(RepositoryLinkId, RepositorySyncFailure reason, DateTimeOffset now) SyncTransition
        +ReserveTaskNumber() Result~TaskNumber~
    }
    class ProjectAccess {
        <<entity, id = TeamId>>
        +TeamId Id
        +UserId GrantedBy
        +DateTimeOffset GrantedAt
    }
    class RepositoryLink {
        <<entity>>
        +RepositoryLinkId Id
        +RepositoryUrl Url
        +BranchName DefaultBranch
        +EncryptedSecret? Credential
        +bool AllowAgentPush
        +BranchName? RemoteDefaultBranch
        +SyncStatus SyncStatus
        +DateTimeOffset? LastSyncedAt
        +string? LastSyncError
        +CommitSha? HeadCommit
        +long? RepositorySizeBytes
        +IReadOnlyList~RepositoryBranch~ Branches
        +bool HasSuccessfulSync
    }
    class RepositoryBranch {
        <<value object>>
        +BranchName Name
        +CommitSha HeadCommit
        +DateTimeOffset LastCommitAt
    }
    class CommitSha {
        <<value object>>
        +string Value
        +Create(string) Result~CommitSha~$
    }
    class ProjectKey {
        <<value object>>
        +string Value
        +Create(string) Result~ProjectKey~$
    }
    class ProjectName {
        <<value object>>
        +string Value
    }
    class TaskNumber {
        <<value object, Common>>
        +int Value
    }
    class RepositoryUrl {
        <<value object>>
        +Uri Value
    }
    class BranchName {
        <<value object, Common>>
        +string Value
    }
    class IProjectRepository {
        <<port>>
        +GetByIdAsync(ProjectId) Task~Project?~
        +AddAsync(Project) Task
        +ExistsByKeyAsync(ProjectKey) Task~bool~
        +GetAccessibleToTeamsAsync(IReadOnlyCollection~TeamId~) Task~IReadOnlyList~Project~~
    }
    class ProjectErrors {
        <<static errors>>
        +KeyInvalid
        +KeyTaken
        +NotAdmin
        +NoAccess
        +AccessAlreadyGranted
        +AccessNotFound
        +RepositoryNotLinked
        +RepositoryAlreadyLinked
        +RepositoryUrlInvalid
        +RepositoryUrlSchemeNotAllowed
        +RepositoryHostNotAllowed
        +RepositoryNotSynced
        +BranchNotFound
        +CommitShaInvalid
        +AgentPushNeedsCredential
        +Archived
    }
    class ProjectCreated {
        <<event>>
        +ProjectId ProjectId
        +DateTimeOffset OccurredAt
    }
    class ProjectAccessGranted {
        <<event>>
        +ProjectId ProjectId
        +TeamId TeamId
        +UserId GrantedBy
        +DateTimeOffset OccurredAt
    }
    class ProjectAccessRevoked {
        <<event>>
        +ProjectId ProjectId
        +TeamId TeamId
        +DateTimeOffset OccurredAt
    }
    AggregateRoot~TId~ <|-- Project
    Entity~TId~ <|-- ProjectAccess
    Entity~TId~ <|-- RepositoryLink
    Project *-- "0..*" ProjectAccess
    Project *-- "0..1" RepositoryLink
    Project *-- ProjectKey
    Project *-- ProjectName
    RepositoryLink *-- RepositoryUrl
    RepositoryLink *-- BranchName
    RepositoryLink *-- "0..500" RepositoryBranch
    RepositoryLink *-- "0..1" CommitSha
    RepositoryBranch *-- BranchName
    RepositoryBranch *-- CommitSha
    Project ..> TaskNumber : reserves
    Project ..> ProjectCreated : raises
    Project ..> ProjectAccessGranted : raises
    Project ..> ProjectAccessRevoked : raises
    IProjectRepository ..> Project
    Project ..> ProjectErrors
```

**Repository link (task 3.5b, ADR 0103).** `RepositoryUrl` accepts only an absolute `https` URL with a host and no user
information, query or fragment; which hosts are allowed is the `IRepositoryUrlPolicy` port. `UpdateRepositoryLink` takes a
`RepositoryCredentialUpdate` (`Keep`, `Clear`, `Replace`) and returns whether the URL, the default branch or the credential
changed. A new URL drops everything the last sync reported; a new default branch drops `HeadCommit` only. `Keep` becomes `Clear`
when the URL's authority (IDN host and effective port) changes, so a stored token never follows the URL to another host (review 1
R1-03, narrows G3). `MarkSyncQueued` / `MarkSyncStarted` take `now` and set `SyncStateChangedAt`; `IsSyncStale(now, staleAfter)`
is true for a `Queued` / `Syncing` state older than the sync timeout plus a margin, and Sync then queues again (R1-02). The link
carries its own `xmin` concurrency token (R1-05).

| Command | Applies when | Effect |
|---|---|---|
| `MarkSyncQueued` | any state of the current link | `Queued`, error cleared |
| `MarkSyncStarted` | any state of the current link (redelivery, duplicate) | `Syncing`, error cleared |
| `RecordSyncSucceeded` | current link, `Syncing` | `Succeeded`; head, size, `LastSyncedAt`, branch snapshot replaced |
| `RecordSyncFailed` | current link, `Syncing` | `Failed` with the fixed message; the last success is kept |

Anything else returns `SyncTransition.Stale` and changes nothing. A sync queued again while one is running therefore makes the
running one's report stale. The snapshot has one entry per case-sensitive name, newest commit first, at most 500, always
including the default branch.

### 3.4 Tasks

```mermaid
classDiagram
    class AggregateRoot~TId~ {
        <<abstract, Common>>
    }
    class Entity~TId~ {
        <<abstract, Common>>
    }
    class TaskItem {
        <<aggregate root>>
        +TaskItemId Id
        +ProjectId ProjectId
        +TaskNumber Number
        +string Title
        +string Description
        +Actor Reporter
        +Actor? Assignee
        +DateTimeOffset ReportedAt
        +DateTimeOffset UpdatedAt
        +DateTimeOffset? ResolvedAt
        +Score? Score
        +BranchName? WorkingBranch
        +TaskStatus Status
        +decimal Position
        +BlockReason? Blocked
        +IReadOnlyList~Comment~ Comments
        +IReadOnlyList~Attachment~ Attachments
        +IReadOnlyList~TaskLink~ Links
        +IReadOnlyList~Reassignment~ Reassignments
        +IReadOnlyList~Checkpoint~ Checkpoints
        +IReadOnlyList~TaskSummary~ Summaries
        +Create(ProjectId, TaskNumber, title, description, Actor reporter, decimal position, now) Result~TaskItem~$
        +PromoteToToDo(ReadyRefinement, now) Result
        +PromoteManually(Score?, Actor, now) Result
        +ReturnToToDo(Actor, now) Result
        +RemoveAttachment(AttachmentId, Actor, now) Result~Attachment~
        +EditDetails(title, description, now) Result
        +StartDoing(now) Result
        +SendToReview(now) Result
        +ReturnToDoing(now) Result
        +Complete(now) Result
        +ReturnToBacklog(now) Result
        +Assign(Actor, now) Result
        +Reassign(Actor to, Actor by, string? contextNote, string? instruction, BranchName? branch, now) Result
        +FlagBlocked(BlockReason, now) Result
        +ClearBlock(now) Result
        +EscalateForMissingContext(now) Result
        +AddComment(Actor, body, ReplyTo, now) Result~Comment~
        +EditComment(CommentId, Actor, body, now) Result
        +AddLink(TaskItemId target, LinkType, now) Result
        +RemoveLink(TaskLinkId) Result
        +AddAttachment(fileName, contentType, sizeBytes, maxSizeBytes, storageKey, UserId, now) Result~Attachment~
        +AddCheckpoint(CheckpointKind, note, Actor, now) Result
        +AddSummary(Actor, body, SummaryOutcome, now, AgentRunId? runId) Result~TaskSummary~
    }
    class TaskStatus {
        <<enum>>
        Backlog
        ToDo
        Doing
        Review
        Done
    }
    class BlockReason {
        <<value object>>
        +string Text
        +DateTimeOffset At
    }
    class Comment {
        <<entity>>
        +CommentId Id
        +Actor Author
        +string Body
        +DateTimeOffset CreatedAt
        +DateTimeOffset? EditedAt
        +CommentId? ReplyTo
    }
    class TaskLink {
        <<entity>>
        +TaskLinkId Id
        +TaskItemId TargetTaskId
        +LinkType LinkType
    }
    class LinkType {
        <<enum>>
        RelatesTo
        Blocks
        DependsOn
    }
    class Attachment {
        <<entity>>
        +AttachmentId Id
        +string FileName
        +string ContentType
        +long SizeBytes
        +string StorageKey
        +UserId UploadedBy
        +DateTimeOffset UploadedAt
    }
    class Reassignment {
        <<entity>>
        +ReassignmentId Id
        +Actor? From
        +Actor To
        +string? ContextNote
        +string? Instruction
        +BranchName Branch
        +Actor By
        +DateTimeOffset At
    }
    class Checkpoint {
        <<entity>>
        +CheckpointId Id
        +CheckpointKind Kind
        +string Note
        +Actor Author
        +DateTimeOffset At
    }
    class CheckpointKind {
        <<enum>>
        Decision
        Progress
        Blocker
    }
    class TaskSummary {
        <<entity>>
        +TaskSummaryId Id
        +Actor Author
        +string Body
        +SummaryOutcome Outcome
        +DateTimeOffset At
        +AgentRunId? RunId
    }
    class SummaryOutcome {
        <<enum>>
        Completed
        Partial
        Failed
    }
    class ActivityEntry {
        <<aggregate root, append-only>>
        +ActivityEntryId Id
        +TaskItemId TaskItemId
        +Actor Actor
        +ActivityType Type
        +string Data
        +TokenUsage? TokenUsage
        +DateTimeOffset OccurredAt
        +Create(TaskItemId, Actor, ActivityType, data, TokenUsage?, now) Result~ActivityEntry~$
    }
    class ActivityType {
        <<enum>>
        TaskCreated
        StatusChanged
        Assigned
        Reassigned
        Blocked
        Unblocked
        CommentAdded
        RefinementEvaluated
        AgentRunStarted
        AgentRunFinished
        DetailsEdited
        CommentEdited
        AttachmentAdded
        LinkAdded
        LinkRemoved
        AgentRunQueued
        AgentStageCompleted
        AgentHandover
        SummaryAdded
        AttachmentRemoved
        AgentRunRetried
        Unassigned
        RepositorySyncRequested
    }
    class ITaskItemRepository {
        <<port>>
        +GetByIdAsync(TaskItemId) Task~TaskItem?~
        +AddAsync(TaskItem) Task
        +GetByProjectAsync(ProjectId, TaskStatus?) Task~IReadOnlyList~TaskItem~~
        +GetByNumberAsync(ProjectId, TaskNumber) Task~TaskItem?~
    }
    class IActivityEntryRepository {
        <<port>>
        +AddAsync(ActivityEntry) Task
        +GetByTaskAsync(TaskItemId) Task~IReadOnlyList~ActivityEntry~~
    }
    class TaskErrors {
        <<static errors>>
        +InvalidTransition
        +AssigneeRequired
        +AgentNotAssigned
        +InstructionRequired
        +WorkingBranchRequired
        +RoundMismatch
        +SelfLink
        +DuplicateLink
        +CommentNotFound
        +NotCommentAuthor
        +AgentCommentImmutable
        +AttachmentTooLarge
        +AlreadyBlocked
        +NotBlocked
    }
    class TaskCreated {
        <<event>>
        +TaskItemId TaskItemId
        +ProjectId ProjectId
        +TaskNumber Number
        +Actor Reporter
        +DateTimeOffset OccurredAt
    }
    class TaskStatusChanged {
        <<event>>
        +TaskItemId TaskItemId
        +TaskStatus From
        +TaskStatus To
        +DateTimeOffset OccurredAt
    }
    class TaskReassigned {
        <<event>>
        +TaskItemId TaskItemId
        +Actor? From
        +Actor To
        +DateTimeOffset OccurredAt
    }
    class TaskUnassigned {
        <<event>>
        +TaskItemId TaskItemId
        +Actor From
        +Actor By
        +UnassignReason Reason
        +DateTimeOffset OccurredAt
    }
    class TaskBlocked {
        <<event>>
        +TaskItemId TaskItemId
        +string Reason
        +DateTimeOffset OccurredAt
    }
    class TaskUnblocked {
        <<event>>
        +TaskItemId TaskItemId
        +DateTimeOffset OccurredAt
    }
    class CommentAdded {
        <<event>>
        +TaskItemId TaskItemId
        +CommentId CommentId
        +Actor Author
        +DateTimeOffset OccurredAt
    }
    AggregateRoot~TId~ <|-- TaskItem
    AggregateRoot~TId~ <|-- ActivityEntry
    Entity~TId~ <|-- Comment
    Entity~TId~ <|-- TaskLink
    Entity~TId~ <|-- Attachment
    Entity~TId~ <|-- Reassignment
    Entity~TId~ <|-- Checkpoint
    Entity~TId~ <|-- TaskSummary
    TaskItem *-- "0..*" Comment
    TaskItem *-- "0..*" TaskLink
    TaskItem *-- "0..*" Attachment
    TaskItem *-- "0..*" Reassignment
    TaskItem *-- "0..*" Checkpoint
    TaskItem *-- "0..*" TaskSummary
    TaskItem *-- "0..1" BlockReason
    TaskItem --> TaskStatus
    TaskLink --> LinkType
    Checkpoint --> CheckpointKind
    TaskSummary --> SummaryOutcome
    ActivityEntry --> ActivityType
    ActivityEntry ..> TaskItem : by TaskItemId
    TaskItem ..> TaskCreated : raises
    TaskItem ..> TaskStatusChanged : raises
    TaskItem ..> TaskReassigned : raises
    TaskItem ..> TaskUnassigned : raises
    TaskItem ..> TaskBlocked : raises
    TaskItem ..> TaskUnblocked : raises
    TaskItem ..> CommentAdded : raises
    ITaskItemRepository ..> TaskItem
    IActivityEntryRepository ..> ActivityEntry
    TaskItem ..> TaskErrors
```

### 3.5 Agents

```mermaid
classDiagram
    class AggregateRoot~TId~ {
        <<abstract, Common>>
    }
    class Entity~TId~ {
        <<abstract, Common>>
    }
    class AiProviderConfig {
        <<aggregate root, singleton>>
        +AiProviderConfigId Id
        +ProviderKind Kind
        +string Model
        +Uri? Endpoint
        +EncryptedSecret? ApiKey
        +int MaxTokensPerRun
        +UserId UpdatedBy
        +DateTimeOffset UpdatedAt
        +Configure(ProviderKind, model, endpoint, apiKey, maxTokensPerRun, UserId actor, Role actorRole, now) Result~AiProviderConfig~$
        +Update(ProviderKind, model, endpoint, apiKey, maxTokensPerRun, UserId actor, Role actorRole, now) Result
    }
    class ProviderKind {
        <<enum>>
        Commercial
        Ollama
    }
    class RefinementRound {
        <<aggregate root>>
        +RefinementRoundId Id
        +TaskItemId TaskItemId
        +int RoundNumber
        +Score ProposedScore
        +RefinementOutcome Outcome
        +Score? ConfirmedScore
        +IReadOnlyList~RefinementQuestion~ Questions
        +Create(TaskItemId, int existingRounds, int maxRounds, Score proposed, IReadOnlyList~QuestionDraft~, now) Result~RefinementRound~$
        +AnswerQuestion(RefinementQuestionId, CommentId answer, now) Result
        +Evaluate(RefinementOutcome verdict, now) Result
        +ConfirmScore(Score, UserId human) Result
        +ToReadyRefinement() Result~ReadyRefinement~
    }
    class RefinementQuestion {
        <<entity>>
        +RefinementQuestionId Id
        +string Text
        +CommentId QuestionCommentId
        +CommentId? AnswerCommentId
        +DateTimeOffset? AnsweredAt
    }
    class RefinementOutcome {
        <<enum>>
        Open
        Ready
        NeedsAnotherRound
    }
    class AgentRun {
        <<aggregate root>>
        +AgentRunId Id
        +TaskItemId TaskItemId
        +AgentRunKind Kind
        +AgentRunStatus Status
        +TokenUsage TokenUsage
        +int TokenBudget
        +DateTimeOffset? StartedAt
        +DateTimeOffset? FinishedAt
        +string? FailureReason
        +RunLimits Limits
        +int ReviewCycles
        +int TestCycles
        +int TotalStageExecutions
        +PipelineStage? NextStage
        +string? BaseCommit
        +BranchName? Branch
        +IReadOnlyList~StageExecution~ Stages
        +ChangeProposal? Proposal
        +Queue(TaskItemId, AgentRunKind, int tokenBudget, RunLimits, now) Result~AgentRun~$
        +Start(now) Result
        +AddUsage(TokenUsage) Result
        +RecordStage(PipelineStage, output, StageOutcome, ReviewFindingKinds, TokenUsage, now, promptTemplate?, countUsage = true) Result
        +RecordBase(baseCommit, BranchName?) Result
        +Succeed(ChangeProposal?, now) Result
        +Fail(reason, now) Result
        +Cancel(Actor by, now) Result
        +Escalate(reason, now) Result
    }
    class AgentRunKind {
        <<enum>>
        Analyst
        Pipeline
    }
    class AgentRunStatus {
        <<enum>>
        Queued
        Running
        Succeeded
        Failed
        Escalated
        Cancelled
    }
    class StageExecution {
        <<entity>>
        +StageExecutionId Id
        +PipelineStage Stage
        +int Cycle
        +string Output
        +StageOutcome Outcome
        +ReviewFindingKinds Findings
        +TokenUsage TokenUsage
        +DateTimeOffset At
        +string? PromptTemplate
    }
    class PipelineStage {
        <<enum>>
        Planner
        Architect
        Implementer
        Reviewer
        Tester
    }
    class StageOutcome {
        <<enum>>
        Pass
        Bounce
        Blocked
        MissingContext
    }
    class ReviewFindingKinds {
        <<flags enum>>
        None
        Design
        Pattern
        Other
    }
    class ChangeProposal {
        <<entity>>
        +ChangeProposalId Id
        +string Plan
        +string DesignNotes
        +string Patch
        +string TestSummary
        +string EditsJson
        +string BaseCommit
        +BranchName Branch
        +DateTimeOffset CreatedAt
    }
    class RunLimits {
        <<value object>>
        +int MaxReviewCycles
        +int MaxTestCycles
        +int MaxStageExecutions
        +int MaxAttempts
        +PipelineProfile Profile
    }
    class PipelineProfile {
        <<enum>>
        Minimal
        Full
    }
    class IAiProviderConfigRepository {
        <<port>>
        +GetAsync() Task~AiProviderConfig?~
        +AddAsync(AiProviderConfig) Task
    }
    class IRefinementRoundRepository {
        <<port>>
        +GetByIdAsync(RefinementRoundId) Task~RefinementRound?~
        +AddAsync(RefinementRound) Task
        +CountByTaskAsync(TaskItemId) Task~int~
        +GetByTaskAsync(TaskItemId) Task~IReadOnlyList~RefinementRound~~
    }
    class IAgentRunRepository {
        <<port>>
        +GetByIdAsync(AgentRunId) Task~AgentRun?~
        +AddAsync(AgentRun) Task
        +GetActiveByTaskAsync(TaskItemId) Task~IReadOnlyList~AgentRun~~
    }
    class RefinementErrors {
        <<static errors>>
        +MaxRoundsReached
        +QuestionsUnanswered
        +QuestionNotFound
        +AlreadyAnswered
        +NotOpen
        +NotReady
        +HumanRequired
    }
    class AgentErrors {
        <<static errors>>
        +NotAdmin
        +ApiKeyRequired
        +EndpointRequired
        +InvalidTransition
        +TokenBudgetExceeded
        +NotPipelineRun
        +ProposalNotAllowed
    }
    class RefinementRoundEvaluated {
        <<event>>
        +RefinementRoundId RoundId
        +TaskItemId TaskItemId
        +RefinementOutcome Outcome
        +DateTimeOffset OccurredAt
    }
    class AgentRunStatusChanged {
        <<event>>
        +AgentRunId RunId
        +TaskItemId TaskItemId
        +AgentRunStatus From
        +AgentRunStatus To
        +DateTimeOffset OccurredAt
    }
    class AiProviderConfigChanged {
        <<event>>
        +UserId UpdatedBy
        +Actor Actor
        +DateTimeOffset OccurredAt
    }
    AggregateRoot~TId~ <|-- AiProviderConfig
    AggregateRoot~TId~ <|-- RefinementRound
    AggregateRoot~TId~ <|-- AgentRun
    Entity~TId~ <|-- RefinementQuestion
    Entity~TId~ <|-- StageExecution
    Entity~TId~ <|-- ChangeProposal
    AiProviderConfig --> ProviderKind
    RefinementRound *-- "1..*" RefinementQuestion
    RefinementRound --> RefinementOutcome
    AgentRun *-- "0..*" StageExecution
    AgentRun *-- "0..1" ChangeProposal
    AgentRun *-- RunLimits
    AgentRun --> AgentRunKind
    AgentRun --> AgentRunStatus
    StageExecution --> PipelineStage
    StageExecution --> StageOutcome
    StageExecution --> ReviewFindingKinds
    RefinementRound ..> RefinementRoundEvaluated : raises
    AgentRun ..> AgentRunStatusChanged : raises
    AiProviderConfig ..> AiProviderConfigChanged : raises
    IAiProviderConfigRepository ..> AiProviderConfig
    IRefinementRoundRepository ..> RefinementRound
    IAgentRunRepository ..> AgentRun
    RefinementRound ..> RefinementErrors
    AgentRun ..> AgentErrors
```

## 4. Ambiguities and contradictions

Each item: the issue, then **Proposal**. Items marked **needs coordinator** change something the brief
states as authoritative or touch files other agents own. Items marked `DECISION` should become a
`// DECISION:` comment in code and appear in the implementer's report.

### A-1. Namespace equals aggregate type name (contradiction with convention) - needs coordinator
Brief: namespace `TaskPilot.Domain.<Module>.<Aggregate>`. For `Identity.User`, `Identity.Team`,
`Projects.Project`, `Tasks.TaskItem`, `Agents.RefinementRound`, `Agents.AgentRun` the namespace and the
root type would have the same simple name. Inside the namespace it works, but from the parent namespace
or any `using TaskPilot.Domain.Identity;` the identifier `User` binds to the *namespace* (CS0118 /
CS0234), and `TaskPilot.Domain.Tasks.TaskItem.TaskItem` becomes the only unambiguous spelling.
**Proposal:** pluralise aggregate folders (`Users`, `Teams`, `Projects`, `TaskItems`, `Activity`,
`Providers`, `Refinement`, `Runs`), as in the tree above. Singular spec names remain the type names.
`Projects.Projects` is slightly awkward but legal; if CA1724 fires under `latest-recommended` it must be
fixed by renaming, not suppressed.

### A-2. How uniqueness of Name / Key / Email reaches the factory
Brief: Team Name "enforced by port query in factory signature"; Project Key "unique". Domain factories
are synchronous and I/O free, but a port query is async. Email uniqueness is not mentioned at all, yet
the repository obviously needs a lookup by email.
**Proposal:** the application layer calls `ITeamRepository.ExistsByNameAsync` /
`IProjectRepository.ExistsByKeyAsync` / `IUserRepository.ExistsByEmailAsync` first and passes the
answer as a plain `bool nameTaken` (`keyTaken`, `emailTaken`) into the synchronous `Create`, which returns
`IdentityErrors.TeamNameTaken` etc. This keeps the domain free of `Task` and mocking. The race window
is closed by a unique index in infrastructure (out of scope here); a violation maps to the same error.
Alternative rejected: `static async Task<Result<T>> CreateAsync(..., IRepo repo, CancellationToken)`,
because it makes every factory test async and hides the dependency. Email uniqueness: `DECISION` flag,
implement as above.

### A-3. NextTaskNumber consumed by TaskItem.Create without cross-aggregate dependency
`Project` owns the counter, `TaskItem` needs the number, and neither may reference the other.
**Proposal:** `Project.ReserveTaskNumber() : Result<TaskNumber>` increments `NextTaskNumber` and returns
the reserved `TaskNumber` VO (fails with `ProjectErrors.Archived` when archived). The application
service calls it, then `TaskItem.Create(project.Id, number, ...)`, both inside one `IUnitOfWork`
commit. `Project` needs an optimistic concurrency token in infrastructure so two creators cannot
reserve the same number; `(ProjectId, Number)` is also a unique index. `TaskItem` never learns the
`ProjectKey`; the display key `TP-42` is composed on read (`ProjectKey` + `TaskNumber`).
`TaskNumber` placed in Projects (it is the Project's counter) but referenced by `TaskItem` => this is a
**cross-module type reference**. **Proposal within the proposal:** move `TaskNumber` to Common (like
`Score`), so `Tasks` does not reference the `Projects` folder. Same for `BranchName` (A-6).
Project key immutability is assumed (no rename method), otherwise stored keys drift: `DECISION`.

### A-4. Who checks "Admin / has access" for RepositoryLink and ProjectAccess
Brief: "pass acting user's role and access check". It is unclear who computes access and whether the
Project may trust a caller-supplied boolean. Also `Role` is declared in Identity but Projects and
Agents need it for Admin checks, which forbids a Projects -> Identity reference.
**Proposal:** (a) `Role` moves to Common. (b) `Project` owns the grants, so it computes access itself:
`LinkRepository/UpdateRepositoryLink/UnlinkRepository(..., Role actorRole, IReadOnlyCollection<TeamId>
actorTeams)` succeeds if `actorRole == Admin` or any team in `actorTeams` has a `ProjectAccess`.
The application layer fetches `actorTeams` with `ITeamRepository.GetTeamIdsForUserAsync`. This avoids a
trusted `bool hasAccess`. (c) `GrantAccess` / `RevokeAccess` require `Role.Admin`
(`ProjectErrors.NotAdmin`). (d) `Project.Create` is not specified as Admin-only: `DECISION` (suggest
Admin-only for symmetry with D1, but spec silent, so the factory does not take a role until decided).
(e) Inactive actors are the application's concern (the domain is passed a role, not a User).
`RecordSync(now)` for `LastSyncedAt` is called by the worker and takes no actor.

### A-5. RefinementRound / TaskItem coupling in PromoteToToDo
Brief: `PromoteToToDo(RefinementRound readyRound, now)` where `TaskItem` is in Tasks and
`RefinementRound` in Agents, while "modules never depend on each other's folders". Also "applies the
confirmed Score" implies `Ready` carries a `ConfirmedScore`, but `Evaluate` sets the outcome and
`ConfirmScore` sets the score and their order is unspecified.
**Proposal:** a Common value object `ReadyRefinement(RefinementRoundId RoundId, TaskItemId TaskItemId,
Score ConfirmedScore)` produced by `RefinementRound.ToReadyRefinement()` (fails with
`RefinementErrors.NotReady` unless `Outcome == Ready` and `ConfirmedScore` is set).
`TaskItem.PromoteToToDo(ReadyRefinement, now)` checks `TaskItemId == Id` (`TaskErrors.RoundMismatch`)
and status `Backlog` (`InvalidTransition`), sets `Score`, moves to `ToDo`. Neither aggregate sees the
other. Trade-off: the VO could be forged by a careless caller; acceptable because the VO has no
public constructor and its `Create` factory is `internal` (no `InternalsVisibleTo`; tests build it
through a real ready round via `ToReadyRefinement()`). Rejected alternative: `Tasks`
referencing `Agents` (breaks the rule); `Score` moves to Common for the same reason.
State machine for the round (`DECISION`, flagged because spec silent): `Open` -> `Evaluate(verdict)`
(only if all questions answered) -> `Ready` | `NeedsAnotherRound`; `Ready` copies `ProposedScore` into
`ConfirmedScore`; a human `ConfirmScore` may overwrite while `Outcome == Ready` and nothing has been
promoted. Only a Human actor may confirm (`RefinementErrors.HumanRequired`). A round with zero
questions can be evaluated immediately. Max rounds: `RefinementRound.Create(taskId, existingRounds,
maxRounds = 3, ...)` where `existingRounds` comes from `CountByTaskAsync`; `existingRounds >= maxRounds`
fails with `RefinementErrors.MaxRoundsReached`. `RoundNumber = existingRounds + 1`. Also unspecified:
whether a new round is allowed while the previous is `Open` (`DECISION`; suggest no) and whether
`AnswerQuestion` checks that the answer comment belongs to the task and is human (the round only
holds the `CommentId`; the application must check, `DECISION`).

### A-6. Reassignment, working branch and Assign vs Reassign
Brief: reassigning "in either direction" requires a context note and a working branch (the note requirement is removed by ADR 0137, post-3.8: the task itself is the context); Human -> Agent
also needs an instruction. Unclear points:
- Human -> Human reassign: is it covered? Agent -> Agent does not exist (a single `Agent` actor).
  **Proposal:** the note/branch rules apply to any change of `Assignee` once one is set; instruction
  only on Human -> Agent. `DECISION`.
- `Assign` vs `Reassign`: **Proposal:** `Assign` only when `Assignee is null` (no note/branch needed,
  records no `Reassignment` and raises no `TaskReassigned`; `DECISION`: confirm a first assignment
  needs no event).
- `WorkingBranch` is a Tasks field but the provided branch name type is also used in Projects
  (`DefaultBranch`). **Proposal:** `BranchName` VO in Common.
- Which statuses allow reassignment (Done?) is unspecified: `DECISION`; proposed: not in `Done`.
- `Reassignment.From` is null for the first assignment only if first assignments are recorded; the
  proposal above says they are not, so `From` is non-null. Reflect in the entity.
- `By` actor: who performs the reassignment is a parameter, not derived from state.

### A-7. `TaskStatus` clashes with `System.Threading.Tasks.TaskStatus`
`ImplicitUsings` is enabled and adds `global using System.Threading.Tasks;`. Inside
`TaskPilot.Domain.Tasks.*` the domain type wins (namespace members precede compilation-unit usings), but
any file elsewhere (Agents, tests, later Application/API) that has `using
TaskPilot.Domain.Tasks.TaskItems;` gets CS0104 ambiguity on `TaskStatus`. The module name `Tasks`
adds the same risk for the namespace `System.Threading.Tasks` vs `TaskPilot.Domain.Tasks` when both are
written relative.
**Proposal:** keep the name `TaskStatus` for Phase 1 (the brief fixes it and parallel workers code to it)
and resolve per consumer with `using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;`.
Record an ADR in `docs/adr/` and revisit a rename (`WorkflowStatus` / `TaskItemStatus`) before the
Application layer exists, when the rename is still mechanical. Do not suppress the diagnostic.
Domain event `TaskStatusChanged` and `ITaskItemRepository.GetByProjectAsync(ProjectId, TaskStatus?)` use
the type, so that file also needs the alias if it stops living in the same namespace.

### A-8. Single-instance AiProviderConfig identity
Brief: global, one per installation (D6), yet it is an aggregate root with a typed ID and the repository
convention is `GetByIdAsync` / `AddAsync`.
**Proposal:** give it a well-known ID, `AiProviderConfigId.Instance` (a fixed constant GUID), and
define `IAiProviderConfigRepository` with `GetAsync()` (no id) and `AddAsync`. `Configure` is the factory
(first-time set up, Admin only), `Update` mutates. A second `AddAsync` is prevented by the fixed ID/primary key.
`GetByIdAsync` is intentionally omitted: it would invite fake ids. Validation: Commercial => `ApiKey`
required (`AgentErrors.ApiKeyRequired`); Ollama => `Endpoint` required (`DECISION`, spec says
"Endpoint?" and does not say Ollama needs one; proposed because Ollama has no default URL in the
domain); `Model` non-empty; `MaxTokensPerRun > 0`. Never exposes the key: `EncryptedSecret` only.
Whether `Update` may omit `ApiKey` to keep the existing one: `DECISION`; proposed: null means "keep"
is an application concern, the domain method takes the final value.

### A-9. Reviewer bounce: design/pattern flag representation and loop counters
Brief: "Reviewer bounce with any design/pattern item -> restart at architect, otherwise implementer;
tester bounce -> implementer; each loop counter max N (default 3) and a global cap ... -> Escalated".
Unspecified: how a "design/pattern item" is represented, what the global cap default is, what
`Blocked` does, and which counter a bounce increments.
**Proposal:**
- `StageExecution.Findings : ReviewFindingKinds` (`[Flags] None, Design, Pattern, Other`). Reviewer
  bounce with `Findings & (Design | Pattern) != 0` => next stage Architect; else Implementer. The agent
  passes the classification when calling `RecordStage`; the domain does not parse free text.
  A bounce with `Findings == None` from the Reviewer is treated as "other" (back to Implementer).
- Pass path (Full profile): Planner -> Architect -> Implementer -> Reviewer -> Tester -> (all pass) completed.
  Minimal profile: Planner -> Implementer -> Reviewer -> completed (ADR 0123).
  `AgentRun.NextStage` exposes the computed next stage so callers need not duplicate this.
- `ReviewCycles` counts Reviewer bounces; `TestCycles` counts Tester bounces; a bounce that would make
  the counter exceed `MaxReviewCycles` / `MaxTestCycles` (`RunLimits`, default 3) instead sets
  `Status = Escalated`. `TotalStageExecutions` counts every recorded stage; exceeding
  `MaxStageExecutions` escalates. Default global cap not in the spec: `DECISION`, proposed 20.
- `Cycle` on `StageExecution` is the iteration number of that stage kind (1-based).
- `StageOutcome.Blocked` effect not specified: `DECISION`, proposed => run `Escalated`.
- Analyst runs have no stages (`RecordStage` fails with `AgentErrors.NotPipelineRun`).
- `Succeed(ChangeProposal)` is accepted only on Pipeline runs after the last stage of the profile passed; Analyst runs
  succeed with no proposal (`AgentErrors.ProposalNotAllowed`).
- Token budget: `AddUsage` that would exceed the budget returns `AgentErrors.TokenBudgetExceeded` and
  leaves state unchanged; whether the run then auto-fails is the caller's choice (`DECISION`).
  Budget comes from `AiProviderConfig.MaxTokensPerRun`, copied at run creation (a later config
  change does not affect running runs).
- State machine: `Queued -> Running | Cancelled`, `Running -> Succeeded | Failed | Escalated |
  Cancelled`; terminal states final; every change raises `AgentRunStatusChanged`.

### A-10. ActivityEntry vs domain events
Both record "what happened". The spec makes `ActivityEntry` a separate aggregate (not a child of
`TaskItem`), so `TaskItem` cannot append to it.
**Proposal:** aggregates raise domain events only. An application-layer event handler maps each event
to an `ActivityEntry.Create(...)` in the same unit of work. Events therefore must carry the `Actor`
and any `TokenUsage` the entry needs (add `Actor` to `TaskStatusChanged`, `TaskBlocked`,
`TaskUnblocked`, `AgentRunStatusChanged`'s token usage on finish...). `ActivityEntry.Data` stays an
opaque string (JSON built by the handler). `ActivityType` covers the events plus refinement/agent run
events; the full value list is a proposal (see diagram). Events are transient, entries are the audit log;
there is no domain link between them. `DECISION`: the spec lacks `Actor` on several events - the
inventory above adds it.

### A-11. Other gaps found while reviewing
1. **First Admin bootstrap:** `User.Create` requires an active Admin creator, so the first user cannot
   exist. Proposal: a second factory `User.CreateInitialAdmin(...)` used only by a seeding step, guarded
   by the application (only when no users exist). `DECISION`.
2. **Last-admin guard:** only `ChangeRole` is guarded by `activeAdminCount`. `Deactivate` can also
   remove the last Admin. Proposal: same parameter on `Deactivate`. `DECISION`.
3. **Refresh tokens inside `User`:** `Rotate` needs the old token's id; reuse of an already-rotated
   token should revoke the whole chain (security). Proposal: presenting a revoked token returns
   `IdentityErrors.TokenRevoked` and the caller invokes `RevokeAllRefreshTokens`. `Deactivate` also
   revokes all. Old tokens accumulate on the aggregate (needs pruning in infra). `IUserRepository`
   has `GetByRefreshTokenHashAsync` because the token is a child.
4. **`ChangePassword`:** domain cannot verify the current password (no hashing); the application
   verifies and passes the new `PasswordHash`.
5. **`Position` ordering:** spec says "ordering within column" without a representation. Proposal:
   `decimal` fractional index supplied by the caller (`Create(..., position, ...)`, a `Move(position)`
   method on reorder); status changes do not auto-compute position. `DECISION`.
6. **Blocked and transitions:** can a blocked task change status? `FlagBlocked` "stops agent work" but
   the domain cannot cancel an `AgentRun`: `TaskBlocked` event lets a handler call `AgentRun.Cancel`.
   Proposal: blocked tasks may not move forward (`ToDo->Doing`, `Doing->Review`) but may return to
   Backlog. `DECISION`.
7. **`EscalateForMissingContext`:** moves to Backlog keeping the Assignee (already `// DECISION` in the
   brief); also unspecified whether `Score` stays (proposed: kept) and whether it is allowed from
   `Backlog`/`Done` (proposed: only `ToDo`, `Doing`, `Review`). It is the only move into Backlog or ToDo that keeps the
   Assignee; every other one unassigns the task (ADR 0158).
8. **Reopening Done** (ADR 0135, supersedes ADR 0016): `ReturnToToDo` and `ReturnToBacklog` reopen a Done task and clear
   `ResolvedAt`; every other command still refuses it.
   `Backlog -> Backlog` is `InvalidTransition`.
9. **Links:** "no duplicates" is ambiguous (same target, or same target+type). Proposal: same target +
   type. Target must be in the same project? Cycles in `DependsOn`/`Blocks`? Not specified (`DECISION`);
   domain only checks self-link and duplicates because other tasks are not loadable.
10. **Comments:** "Only author edits a human comment" - agent comments immutable
    (`TaskErrors.AgentCommentImmutable`). `ReplyTo` must reference a comment in the same task.
    `RefinementQuestion.QuestionCommentId/AnswerCommentId` point into another aggregate; validated by
    the application.
11. **Attachment size:** `maxSizeBytes` is a method parameter; spec gives no default; none is invented.
12. **Aggregate size:** `TaskItem` holds comments, reassignments, checkpoints and summaries, which can
    grow unbounded. Spec-compliant; flag for infrastructure (split loading) rather than changing the model.
13. **`IDomainEvent`** exposes only `OccurredAt`; whether it also has an event id is unspecified
    (`DECISION`; proposed: no).
14. **`Error` shape:** the brief says "Milan Jovanovic style", whose `Error` has `Code`, `Description`
    and `ErrorType`. Proposal: include `ErrorType` (`Failure`, `Validation`, `NotFound`, `Conflict`,
    `Forbidden`) so the API can map statuses later; codes use the `Module.Reason` form.
15. **Archived projects:** no rule says tasks cannot be created in archived projects; proposed:
    `ReserveTaskNumber` fails when archived (A-3). `DECISION`.
16. **Test/doc location mismatch:** README's structure lists `src/` with "tests"; the brief confirms
    tests live in `src/TaskPilot.Domain.Tests`. No conflict, noted for completeness. `docs/adr/` is
    empty (`.gitkeep`); A-1, A-5, A-7 deserve ADRs.
17. **Build constraints:** `TreatWarningsAsErrors` + `AnalysisLevel latest-recommended` means unused
    parameters, missing `ConfigureAwait`-style rules, `CA1051/CA1002` (public fields, `List<T>`
    exposure) apply. All collections are `IReadOnlyList<T>` over private lists; no new packages; the
    lock files must stay valid (`dotnet restore --locked-mode`).

## 5. Summary of changes proposed to the brief

| ID | Change | Affects |
|---|---|---|
| A-1 | Pluralised aggregate folders/namespaces | every module |
| A-3 | `TaskNumber`, `BranchName` live in Common | Common, Projects, Tasks |
| A-4 | `Role` lives in Common; access check via `actorTeams` | Common, Identity, Projects, Agents |
| A-5 | `Score`, `ReadyRefinement` in Common; `PromoteToToDo(ReadyRefinement, now)` | Common, Tasks, Agents |
| A-8 | `AiProviderConfigId.Instance`, repository `GetAsync()` | Common, Agents |
| A-10 | Events carry `Actor` for ActivityEntry mapping | Tasks, Agents |

## Review cycle 1 rulings

Coordinator rulings applied after the first review of the implementation:

- **`ReadyRefinement.Create` is `internal`:** outside the assembly the proof is obtainable only through
  `RefinementRound.ToReadyRefinement()`. Tests get one from a real Ready round; there is no
  `InternalsVisibleTo`.
- **Collections:** every exposed collection (`DomainEvents`, `RefreshTokens`, `Members`, `Accesses`,
  `Questions`, `Stages`) is `_list.AsReadOnly()`, so callers cannot cast it back to `List<T>`.
- **`User`:** `Create` and `ChangeRole` throw `ArgumentOutOfRangeException` for an undefined `Role`.
- **`AgentRun`:** `RecordStage` throws for undefined `ReviewFindingKinds` bits. `Cancel(Actor by, now)`
  puts the cancelling actor on the event; `Start`/`Succeed`/`Fail` are runner-driven and keep
  `Actor.Agent()` (`// DECISION`). New public `Escalate(reason, now)` works from `Running` for any run
  kind and sets `Escalated` with the reason (`// DECISION`).
- **`RefinementRound.ConfirmScore(Score, UserId human)`:** the unused `now` parameter is gone.
- **`TaskErrors.RoundNotReady`** was removed (the Ready check is `RefinementErrors.NotReady`).
- **`TaskItem.Move`** fails with `TaskErrors.TaskClosed` on a Done task.
- **`AiProviderConfigChanged`** carries `Actor` as a positional record parameter.

## Task 3.6 additions (WS0, ADRs 0113-0115)

- **AgentRun.** `Queue(taskId, kind, budget, limits, Actor queuedBy, now)` raises `AgentRunQueued(RunId, TaskItemId, Kind, Actor,
  TokenBudget, OccurredAt)`. New state: `LastHeartbeatAt` (set by `Start` and `Heartbeat(now)`, Running only, cleared when an
  interruption re-queues the run), `Model` (max 200, `AddUsage(usage, model, now)`, last non-blank model wins; the old
  `AddUsage(usage, now)` delegates with null), `PromptTemplate` (max 100, `RecordPromptTemplate(id)` while Running),
  `CancellationRequestedAt` / `CancellationRequestedBy` (`RequestCancellation(UserId, now)`: Queued -> Cancelled at once by
  that human; Running -> request recorded, idempotent; terminal -> `Agents.RunNotActive`). Computed: `IsActive`,
  `IsCancellationRequested`, `Duration = FinishedAt - StartedAt`. An overrunning `AddUsage` / `RecordStage` adds the usage and
  escalates with `TokenBudget` (C3; the overrunning stage is not recorded). `Interrupt` fails with "Worker interrupted too many
  times." and cancels (never re-queues) a run with a pending cancellation request.
- **RefinementRound.** `Create(..., string rationale, AgentRunId? producedBy, now)` stores `Rationale` (1-2000, trimmed) and
  `ProducedByRunId`; `Evaluate(verdict, Score proposedScore, string rationale, AgentRunId? evaluatedBy, now)` replaces the old
  overload, updates `ProposedScore`, sets `ConfirmedScore` to it when Ready, and stores `EvaluationRationale` and
  `EvaluatedByRunId`. `RefinementRoundEvaluated` carries `RoundNumber`, `ProposedScore`, `ConfirmedScore` and `QuestionCount`.
- **Errors.** `Agents.RunAlreadyActive` (409), `Agents.RunNotActive` (409), `AgentErrors.ProviderNotConfiguredConflict` (409
  copy of `Agents.ProviderNotConfigured`, a property so codes stay unique), `Refinement.RationaleRequired` (400),
  `Refinement.AlreadyPromoted` (409).
- **Port.** `IAgentRunRepository.GetStaleAsync(queuedBefore, heartbeatBefore, max, ct)` (oldest `QueuedAt` first, tracked).
- **ActivityType.** `AgentRunQueued = 15` appended.
- **Runtime abstractions (Domain.Impl, `TaskPilot.Domain.Agents.Runtime.Abstractions`).** `IAgentRunHandler`, `AgentRunOutcome`
  (+ `AgentRunOutcomeKind`), `AgentRunContext`, `IPromptBuilder`, `PromptPlan`, `RenderedPrompt`, `PromptSection`,
  `PromptSectionNames`, `PromptTemplateId`, `IPromptTemplateStore`, `IStructuredCallHelper`, `StructuredCallResult<T>`
  (ADR 0115).

## Post-3.8 additions (WS0, ADRs 0135-0138)

- **TaskItem.** `ReturnToToDo` (Doing, Review, Done), `ReturnToBacklog` also from Done, `PromoteManually(Score?)`,
  `RemoveAttachment` (raises `AttachmentRemoved`), optional reassignment context note, `BlockReason.SetByAgent`.
  `BoardDragCommand.ReturnToToDo`. `TaskErrors.ContextNoteRequired` removed; `TaskErrors.AgentNotAssigned` added.
- **AgentRun.** `AgentRunTrigger` (`Normal`, `Retry`), `RetryOf`, both on `Queue` (optional) and `AgentRunQueued`; a pipeline retry
  needs `RetryOf` (`AgentErrors.RunNotRetryable`). `FailureDetail` (at most 500) through `RecordFailureDetail`.
- **RefinementRound.** `Supersede(now)`, `SupersededAt`, `StartedByRetry`, chain and total caps on `Create`.
- **Options.** `AnalystOptions.MaxManualRounds` (10), `PipelineOptions.WholeFileMaxBytes` (8192) and
  `ImplementerTimeoutSeconds` (600).
- **Ports.** `IAttachmentStorage.ListKeysAsync` returns `StoredAttachmentKey(Key, StoredAt)`.

## Done sync and unassign additions (ADRs 0158, 0159)

- **TaskItem.** Every transition into Backlog or ToDo clears `Assignee` and raises `TaskUnassigned(TaskItemId, From, By, Reason,
  OccurredAt)` after `TaskStatusChanged`; nothing is raised when there was no assignee. `EscalateForMissingContext` is the exception.
- **Port.** `IPostCommitMessages` (`Common/Messaging`): `Add` for `SyncRepository`, `DeleteRepositoryClone`, `RunAgentRun` and (ADR 0164) `DeliverAgentRun`; used by
  in-process handlers, published by the unit of work after the commit.

## Git delivery additions (ADR 0164)

- **RepositoryLink.** `AllowAgentPush`, off by default. `UpdateRepositoryLink(..., allowAgentPush)`: null leaves it; a new URL and a missing
  credential turn it off; turning it on without a credential fails with `Projects.AgentPushNeedsCredential` and changes nothing. The
  returned "needs a sync" value ignores the switch.
- **Rules.** `AgentDeliveryRules.ShouldDeliver`, `CheckBranch`, `CheckNewRun` (hand-over and run retry) and `CheckRetry` (delivery retry);
  `CiPaths.IsCiFile`.
- **ActivityType.** `AgentChangesDelivered = 23`, `AgentDeliveryFailed = 24` appended.
- **AgentDelivery.** One per run. Every method returns `Result`; a step that the state does not allow fails with
  `Agents.DeliveryInvalidTransition` and changes nothing. "Open" below means `Pending` or `Pushed` without a failure code. `IsStale`,
  `IsInProgress` and `CanBeRetried` take `now` and `AgentDeliveryTiming.StaleAfter`.

| Command | From | Effect |
|---|---|---|
| `Create` | - | `Pending`, attempt 1, frozen `CommitSubject`; event with `From` null |
| `StartAttempt` | open, attempt not begun | `AttemptStartedAt` |
| `RecordCommit` | `Pending` | `CommitSha`, before the push |
| `MarkPushed` | `Pending` with a commit | `Pushed`, `PushedAt` |
| `MarkDelivered` | `Pushed` without a code | `Delivered`; a pull request exactly when the host supports it |
| `MarkConflict` | open | `Conflict`, `BranchMoved` |
| `Fail` | open | `Failed`; not with the conflict or a pull request code |
| `FailPullRequest` | `Pushed` without a code | stays `Pushed`, with the code |
| `Interrupt` | open | next attempt; after three in a row `Failed` or `Pushed` with `Interrupted` |
| `Retry` | `Failed`, `Pushed` with a code, or stale | `Pushed` when `PushedAt` is set, else `Pending`; attempt + 1, automatic count 1 |
