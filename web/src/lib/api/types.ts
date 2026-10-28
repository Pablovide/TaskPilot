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
