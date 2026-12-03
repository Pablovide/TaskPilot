// Hand-written mirror of src/TaskPilot.Api/Contracts (JSON is camelCase, enums are strings).
export type Role = "Member" | "Admin";
export type ActorKind = "Human" | "Agent";
export type TaskStatus = "Backlog" | "ToDo" | "Doing" | "Review" | "Done";

export interface Me {
  id: string;
  email: string;
  displayName: string;
  role: Role;
  isActive: boolean;
  createdAt: string;
}

export interface AuthSession {
  accessToken: string;
  tokenType: string;
  expiresIn: number;
  user: Me;
}

export interface Project {
  id: string;
  name: string;
  key: string;
  description: string;
  createdAt: string;
  archived: boolean;
  hasRepository: boolean;
  // Additive fields of the read API (WS2); optional so the client degrades if absent.
  role?: Role;
  memberCount?: number;
  openTaskCount?: number;
  totalTaskCount?: number;
  lastActivityAt?: string | null;
}

export interface ProjectList {
  items: Project[];
}

export interface Actor {
  kind: ActorKind;
  userId: string | null;
}

export interface BlockInfo {
  text: string;
  at: string;
}

export interface TaskCard {
  id: string;
  key: string;
  number: number;
  title: string;
  status: TaskStatus;
  position: number;
  reporter: Actor;
  assignee: Actor | null;
  score: number | null;
  blocked: BlockInfo | null;
  updatedAt: string;
  version: number;
  commentCount: number;
  attachmentCount: number;
  assigneeDisplayName?: string | null;
  /** Outgoing + incoming links (C9). */
  linkCount: number;
  /** Incoming `Blocks` links whose source task is not Done (C9). */
  blockedByOpen: number;
  /**
   * DECISION (task 3.6 WS4): NOT in the contract yet; requested from the lead (ws4-report.md). The board card shows the
   * "Analysing" chip only when the server sends it; absent = no chip. The client never asks per card (no N+1 GetAgentRun).
   */
  activeRun?: BoardActiveRun | null;
}

/** Requested board-card field (task 3.6 WS4): the Queued or Running run of the task. */
export interface BoardActiveRun {
  id: string;
  kind: AgentRunKind;
  status: AgentRunStatus;
}

export interface BoardColumn {
  status: TaskStatus;
  tasks: TaskCard[];
}

export interface Board {
  projectId: string;
  columns: BoardColumn[];
  projectName?: string;
  projectKey?: string;
}

export type LinkType = "RelatesTo" | "Blocks" | "DependsOn";

export interface TaskLink {
  id: string;
  targetTaskId: string;
  linkType: LinkType;
  targetKey: string;
  targetTitle: string;
  targetStatus: TaskStatus;
}

/** Another task that links to this one (`Task.linkedFrom`, C9). `id` is the link id on the source task. */
export interface IncomingTaskLink {
  id: string;
  sourceTaskId: string;
  sourceKey: string;
  sourceTitle: string;
  sourceStatus: TaskStatus;
  linkType: LinkType;
}

export interface AddLinkRequest {
  targetTaskId: string;
  /** Omitted: the server uses RelatesTo. */
  linkType?: LinkType;
}

export interface Attachment {
  id: string;
  taskId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadedBy: string;
  uploadedAt: string;
  /** The server resolves it ("Unknown user" when the account is gone). */
  uploaderDisplayName: string;
}

export interface AttachmentList {
  items: Attachment[];
}

export interface Reassignment {
  id: string;
  from: Actor;
  to: Actor;
  contextNote: string;
  instruction: string | null;
  branch: string;
  by: Actor;
  at: string;
}

export interface Task {
  id: string;
  projectId: string;
  key: string;
  number: number;
  title: string;
  description: string;
  status: TaskStatus;
  position: number;
  reporter: Actor;
  assignee: Actor | null;
  score: number | null;
  workingBranch: string | null;
  blocked: BlockInfo | null;
  reportedAt: string;
  updatedAt: string;
  resolvedAt: string | null;
  links: TaskLink[];
  /** Incoming links (C9). */
  linkedFrom: IncomingTaskLink[];
  reassignments: Reassignment[];
  projectName: string;
  projectKey: string;
  reporterDisplayName: string;
  /** Null when unassigned, "AI Agent" for the agent. */
  assigneeDisplayName: string | null;
}

/** Client-only: a Task plus the raw ETag of the response it came from (`"42"`), the `If-Match` of the next write (C3). */
export type TaskWithEtag = Task & { etag: string };

export interface CursorPage<T> {
  items: T[];
  nextCursor: string | null;
}

export interface Comment {
  id: string;
  taskId: string;
  author: Actor;
  body: string;
  createdAt: string;
  editedAt: string | null;
  replyTo: string | null;
  authorDisplayName: string;
}

export type ActivityType =
  | "TaskCreated"
  | "StatusChanged"
  | "Assigned"
  | "Reassigned"
  | "Blocked"
  | "Unblocked"
  | "CommentAdded"
  | "RefinementEvaluated"
  | "AgentRunStarted"
  | "AgentRunFinished"
  | "DetailsEdited"
  | "CommentEdited"
  | "AttachmentAdded"
  | "LinkAdded"
  | "LinkRemoved"
  | "AgentRunQueued";

/** common.yaml TokenUsage. */
export interface TokenUsage {
  input: number;
  output: number;
  total: number;
}

export interface ActivityEntry {
  id: string;
  taskId: string;
  actor: Actor;
  /** Contract names; `lib/activity.ts` still tolerates any string at runtime (unknown future types). */
  type: ActivityType;
  data: string;
  tokenUsage: TokenUsage | null;
  /** R12: set only on agent entries written by an LLM stage; older payloads may omit it, so readers tolerate absence. */
  model?: string | null;
  /** R12: estimated USD (never billed); 0 for local inference; absent/null when unknown. */
  estimatedCostUsd?: number | null;
  occurredAt: string;
  actorDisplayName: string;
}

export type CommentPage = CursorPage<Comment>;
export type ActivityPage = CursorPage<ActivityEntry>;

// Admin area (docs/api/modules/admin.yaml, projects.yaml, identity.yaml). Names follow the contract's schema names.
export interface User {
  id: string;
  email: string;
  displayName: string;
  role: Role;
  isActive: boolean;
  createdAt: string;
}

export type UserPage = CursorPage<User>;

export interface CreateUserRequest {
  email: string;
  displayName: string;
  password: string;
  role: Role;
}

export interface ChangeRoleRequest {
  role: Role;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface TeamMember {
  userId: string;
  joinedAt: string;
}

export interface Team {
  id: string;
  name: string;
  members: TeamMember[];
}

export interface TeamList {
  items: Team[];
}

export interface CreateTeamRequest {
  name: string;
}

export interface AddTeamMemberRequest {
  userId: string;
}

export interface CreateProjectRequest {
  name: string;
  key: string;
  description?: string | null;
}

export interface ProjectAccess {
  teamId: string;
  grantedBy: string;
  grantedAt: string;
}

export interface ProjectAccessList {
  items: ProjectAccess[];
}

export interface GrantProjectAccessRequest {
  teamId: string;
}

// Task writes (docs/api/modules/tasks.yaml; schema names as in the contract).
export interface CreateTaskRequest {
  title: string;
  description?: string;
}

/** JSON merge patch: absent = unchanged; `description: null` clears it; `title: null` is a 400. */
export interface UpdateTaskRequest {
  title?: string;
  description?: string | null;
  position?: number | null;
}

export type TaskScore = 1 | 2 | 3 | 5 | 8 | 13;

export interface MoveTaskRequest {
  to: TaskStatus;
  /** Omitted: the server appends to the end of the target column. Ignored by the server when `to` is Done. */
  position?: number;
  /** Required for Backlog -> ToDo, rejected on every other move. */
  score?: TaskScore;
}

export interface BlockTaskRequest {
  reason: string;
}

/** The contract's Actor of a human: `{ kind: "Human", userId }`. */
export interface HumanActor {
  kind: "Human";
  userId: string;
}

export interface AssignTaskRequest {
  assignee: HumanActor;
  /** Required unless the task already has one. */
  workingBranch?: string;
  /** Required when the task already has an assignee (reassignment). */
  contextNote?: string;
}

export interface AddCommentRequest {
  body: string;
  replyTo?: string;
}

export interface EditCommentRequest {
  body: string;
}

/** projects.yaml ProjectMember: id, displayName and isActive only (never the email). */
export interface ProjectMember {
  id: string;
  displayName: string;
  isActive: boolean;
}

export type ProjectMemberPage = CursorPage<ProjectMember>;

// AI provider (docs/api/modules/admin.yaml: GetAiProvider, ConfigureAiProvider, TestAiProvider).
export type ProviderKind = "Ollama" | "Commercial";

export interface AiProvider {
  kind: ProviderKind;
  model: string;
  endpoint: string | null;
  hasApiKey: boolean;
  maxTokensPerRun: number;
  updatedBy: string;
  updatedAt: string;
}

export interface ConfigureAiProviderRequest {
  kind: ProviderKind;
  model: string;
  endpoint?: string | null;
  /** Write-only; omitted keeps the stored key. */
  apiKey?: string;
  maxTokensPerRun: number;
}

export interface AiProviderTestResult {
  ok: boolean;
  kind: ProviderKind;
  model: string;
  latencyMs: number;
  /** Fixed sanitized text; present only when `ok` is false. */
  message?: string;
}

// Repository link (docs/api/modules/projects.yaml: RepositoryLink, RepositoryLinkRequest, RepositoryBranch).
export type RepositorySyncStatus = "NeverSynced" | "Queued" | "Syncing" | "Succeeded" | "Failed";

/** The credential is write-only: only `hasCredentials` comes back. */
export interface RepositoryLink {
  id: string;
  url: string;
  defaultBranch: string;
  hasCredentials: boolean;
  syncStatus: RepositorySyncStatus;
  /** True while a `Queued` / `Syncing` state has lasted longer than one sync may take: it can be requested again. */
  syncStale: boolean;
  /** Last successful sync of the current URL. */
  lastSyncedAt: string | null;
  /** One of the server's fixed messages; set only while `syncStatus` is `Failed`. */
  lastSyncError: string | null;
  headCommit: string | null;
  repositorySizeBytes: number | null;
}

export interface RepositoryLinkRequest {
  url: string;
  defaultBranch: string;
  /**
   * Link: omitted = none. Update: omitted keeps the stored token unless the URL's host or port changes, `null` removes it, a
   * value replaces it.
   */
  credentials?: string | null;
}

export interface RepositoryBranch {
  name: string;
  headCommit: string;
  lastCommitAt: string;
  isDefault: boolean;
}

export interface RepositoryBranchList {
  items: RepositoryBranch[];
}

// Agents (docs/api/modules/agents.yaml, task 3.6: C5, C14-C16).
export type AgentRunKind = "Analyst" | "Pipeline";
export type AgentRunStatus = "Queued" | "Running" | "Succeeded" | "Failed" | "Escalated" | "Cancelled";
export type EscalationKind = "MissingContext" | "Blocked" | "ReviewLoopLimit" | "TestLoopLimit" | "StageLimit" | "TokenBudget";

export interface RunLimits {
  maxReviewCycles: number;
  maxTestCycles: number;
  maxStageExecutions: number;
  maxAttempts: number;
}

/** The run resource. Analyst runs have no stages. */
export interface AgentRun {
  id: string;
  taskId: string;
  kind: AgentRunKind;
  status: AgentRunStatus;
  queuedAt: string;
  startedAt?: string | null;
  finishedAt?: string | null;
  /** Sanitized reason of a Failed / Escalated run (C4 texts). */
  reason?: string | null;
  escalationKind?: EscalationKind | null;
  attempt: number;
  tokenBudget: number;
  tokenUsage: TokenUsage;
  limits: RunLimits;
  reviewCycles: number;
  testCycles: number;
  totalStageExecutions: number;
  nextStage?: string | null;
  stages: unknown[];
  hasProposal: boolean;
  model: string | null;
  promptTemplate: string | null;
  /** C5: set while a Running run is finishing its current call after a cancel request. */
  cancellationRequestedAt: string | null;
  lastHeartbeatAt: string | null;
}

export type AgentRunPage = CursorPage<AgentRun>;

export interface RefinementQuestion {
  id: string;
  text: string;
  questionCommentId: string;
  answerCommentId?: string | null;
  answeredAt?: string | null;
}

export type RefinementOutcome = "Open" | "Ready" | "NeedsAnotherRound";

export interface RefinementRound {
  id: string;
  taskId: string;
  roundNumber: number;
  proposedScore: TaskScore;
  confirmedScore?: TaskScore | null;
  outcome: RefinementOutcome;
  isReady: boolean;
  createdAt: string;
  evaluatedAt?: string | null;
  questions: RefinementQuestion[];
  /** Analyst reasoning when the round opened; empty for rounds older than task 3.6. */
  rationale: string;
  evaluationRationale: string | null;
  producedByRunId: string | null;
  evaluatedByRunId: string | null;
}

/** The 409 code QueueAnalystRun would answer first (C11 order). */
export type AnalystQueueBlocker =
  | "Projects.Archived"
  | "Agents.ProviderNotConfigured"
  | "Refinement.MaxRoundsReached"
  | "Refinement.QuestionsUnanswered"
  | "Tasks.InvalidTransition"
  | "Agents.RunAlreadyActive";

/** C14. */
export interface AnalystAvailability {
  canQueue: boolean;
  reason: AnalystQueueBlocker | null;
  activeRunId: string | null;
  roundsUsed: number;
  maxRounds: number;
}

export interface RefinementRoundList {
  items: RefinementRound[];
  analyst: AnalystAvailability;
}

/** C15: response of AnswerRefinementQuestion. */
export interface RefinementAnswerResult {
  round: RefinementRound;
  reevaluationQueued: boolean;
  reevaluationNotQueuedReason: AnalystQueueBlocker | null;
  run: AgentRun | null;
}

export interface PromoteTaskRequest {
  refinementRoundId: string;
}
