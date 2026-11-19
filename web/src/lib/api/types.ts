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
  | "AgentRunFinished";

export interface ActivityEntry {
  id: string;
  taskId: string;
  actor: Actor;
  type: ActivityType;
  data: string;
  tokenUsage: unknown;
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
