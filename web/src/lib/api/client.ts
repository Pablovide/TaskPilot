import type {
  ActivityEntry,
  AddCommentRequest,
  AssignTaskRequest,
  AuthSession,
  Board,
  BlockTaskRequest,
  Comment,
  CreateTaskRequest,
  CursorPage,
  EditCommentRequest,
  MoveTaskRequest,
  ProjectList,
  ProjectMember,
  Task,
  TaskWithEtag,
  UpdateTaskRequest,
} from "./types";
import { getAccessToken, setAccessToken } from "./token";

export const API_BASE = "/api/v1";

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | undefined,
    readonly title: string,
    /** problem+json `detail`, when the server sent one. */
    readonly detail?: string,
    /** problem+json `errors`: field (camelCase) -> messages. */
    readonly errors?: Record<string, string[]>,
  ) {
    super(title);
    this.name = "ApiError";
  }
}

async function toApiError(res: Response): Promise<ApiError> {
  try {
    const body = (await res.json()) as { title?: string; code?: string; detail?: string; errors?: Record<string, string[]> };
    return new ApiError(res.status, body.code, body.title ?? res.statusText, body.detail, body.errors);
  } catch {
    return new ApiError(res.status, undefined, res.statusText || "Request failed");
  }
}

function send(path: string, init: RequestInit = {}, token: string | null = getAccessToken()) {
  const headers = new Headers(init.headers);
  headers.set("X-Requested-With", "TaskPilot");
  headers.set("Accept", "application/json");
  // A caller-supplied Content-Type (merge patch) wins; every other body is JSON.
  if (init.body && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
  if (token) headers.set("Authorization", `Bearer ${token}`);
  return fetch(`${API_BASE}${path}`, { ...init, headers, credentials: "same-origin" });
}

// Single-flight refresh (ADR 0057): concurrent 401s share one RefreshSession call, because the refresh token rotates.
let refreshing: Promise<AuthSession | null> | null = null;

export function refreshSession(): Promise<AuthSession | null> {
  refreshing ??= (async () => {
    try {
      const res = await send("/auth/refresh", { method: "POST" }, null);
      if (!res.ok) {
        setAccessToken(null);
        return null;
      }
      const session = (await res.json()) as AuthSession;
      setAccessToken(session.accessToken);
      return session;
    } catch {
      setAccessToken(null);
      return null;
    }
  })().finally(() => {
    refreshing = null;
  });
  return refreshing;
}

function redirectToLogin() {
  if (typeof window !== "undefined" && window.location.pathname !== "/login") {
    // Full navigation on purpose: resets all client state after the session is lost.
    // eslint-disable-next-line @next/next/no-location-assign-relative-destination
    window.location.href = "/login";
  }
}

/** Sends the request; 401 -> refresh once -> retry once (same headers and body, so If-Match survives) -> else clear token and go to /login. */
async function execute(path: string, init: RequestInit): Promise<Response> {
  let res = await send(path, init);
  if (res.status === 401) {
    const session = await refreshSession();
    if (!session) {
      redirectToLogin();
      throw new ApiError(401, undefined, "Session expired");
    }
    res = await send(path, init);
    if (res.status === 401) {
      setAccessToken(null);
      redirectToLogin();
      throw new ApiError(401, undefined, "Session expired");
    }
  }
  if (!res.ok) throw await toApiError(res);
  return res;
}

async function readBody<T>(res: Response): Promise<T> {
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T);
}

/** Authenticated request (JSON in, JSON out). Existing callers are unchanged. */
export async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  return readBody<T>(await execute(path, init));
}

/** Same as `request`, plus the response `ETag` header raw (e.g. `"42"`), or "" when the response carries none. */
export async function requestWithEtag<T>(path: string, init: RequestInit = {}): Promise<{ data: T; etag: string }> {
  const res = await execute(path, init);
  return { data: await readBody<T>(res), etag: res.headers.get("ETag") ?? "" };
}

// ETag <-> board card `version` (ADR 0080, C3). The server's ETag is the quoted task version ("42"); a weak prefix is tolerated.
/** `"42"` or `W/"42"` -> 42; null when the text is not a version. */
export function versionFromEtag(etag: string | null | undefined): number | null {
  const match = /^(?:W\/)?"(\d+)"$/.exec((etag ?? "").trim());
  return match ? Number(match[1]) : null;
}

/** 42 -> `"42"`: the `If-Match` value for a board card's version. */
export const etagFromVersion = (version: number) => `"${version}"`;

export async function login(email: string, password: string): Promise<AuthSession> {
  const res = await send("/auth/login", { method: "POST", body: JSON.stringify({ email, password }) }, null);
  if (!res.ok) throw await toApiError(res);
  const session = (await res.json()) as AuthSession;
  setAccessToken(session.accessToken);
  return session;
}

export async function logout(): Promise<void> {
  try {
    await send("/auth/logout", { method: "POST" });
  } finally {
    setAccessToken(null);
  }
}

export const listProjects = () => request<ProjectList>("/projects");
/** Admin Projects tab: archived projects too, so they can be unarchived (review 1 #1). */
export const listAllProjects = () => request<ProjectList>("/projects?includeArchived=true");
export const getBoard = (projectId: string) => request<Board>(`/projects/${encodeURIComponent(projectId)}/board`);

const taskPath = (taskId: string) => `/tasks/${encodeURIComponent(taskId)}`;

async function taskRequest(path: string, init: RequestInit = {}): Promise<TaskWithEtag> {
  const { data, etag } = await requestWithEtag<Task>(path, init);
  return { ...data, etag };
}

/** GetTask. The ETag (the `If-Match` of every write) rides along as the client-only `etag` field (C3). */
export const getTask = (taskId: string) => taskRequest(taskPath(taskId)); // GetTask

// Follows nextCursor so the detail page shows the whole history (limit 200 is the contract maximum).
export async function allPages<T>(path: string): Promise<T[]> {
  const items: T[] = [];
  let cursor: string | null = null;
  do {
    const page: CursorPage<T> = await request(`${path}?limit=200${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ""}`);
    items.push(...page.items);
    cursor = page.nextCursor;
  } while (cursor);
  return items;
}

export const listComments = (taskId: string) => allPages<Comment>(`${taskPath(taskId)}/comments`);
export const listTaskActivity = (taskId: string) =>
  allPages<ActivityEntry>(`${taskPath(taskId)}/activity`);

// ---- Writes (docs/api/modules/tasks.yaml). Task-returning writes give `Task & { etag }` (C3); `ifMatch` is the raw ETag text. ----

const MERGE_PATCH = "application/merge-patch+json";

function writeInit(method: string, body: unknown, ifMatch?: string, contentType?: string): RequestInit {
  const headers: Record<string, string> = {};
  if (ifMatch) headers["If-Match"] = ifMatch;
  if (contentType) headers["Content-Type"] = contentType;
  return { method, headers, body: body === undefined ? undefined : JSON.stringify(body) };
}

/** 201; the server appends the task to the end of Backlog. */
export const createTask = (projectId: string, body: CreateTaskRequest) =>
  taskRequest(`/projects/${encodeURIComponent(projectId)}/tasks`, writeInit("POST", body)); // CreateTask

/** JSON merge patch over title, description, position; If-Match required. */
export const updateTask = (taskId: string, patch: UpdateTaskRequest, ifMatch: string) =>
  taskRequest(taskPath(taskId), writeInit("PATCH", patch, ifMatch, MERGE_PATCH)); // UpdateTask

/** The single status-change endpoint; If-Match required. */
export const moveTask = (taskId: string, body: MoveTaskRequest, ifMatch: string) =>
  taskRequest(`${taskPath(taskId)}/moves`, writeInit("POST", body, ifMatch)); // MoveTask

/** First assignment `{ assignee }`, or reassign with `workingBranch` + `contextNote`; If-Match required. Human assignees only (F1). */
export const assignTask = (taskId: string, body: AssignTaskRequest, ifMatch: string) =>
  taskRequest(`${taskPath(taskId)}/assignee`, writeInit("PUT", body, ifMatch)); // AssignTask

export const blockTask = (taskId: string, body: BlockTaskRequest, ifMatch: string) =>
  taskRequest(`${taskPath(taskId)}/block`, writeInit("POST", body, ifMatch)); // BlockTask

/** No body. */
export const unblockTask = (taskId: string, ifMatch: string) =>
  taskRequest(`${taskPath(taskId)}/unblock`, writeInit("POST", undefined, ifMatch)); // UnblockTask

/** 201, no If-Match. It bumps the task version: refetch the task before the next If-Match write. */
export const addComment = (taskId: string, body: AddCommentRequest) =>
  request<Comment>(`${taskPath(taskId)}/comments`, writeInit("POST", body)); // AddComment

/** Merge patch with the TASK's ETag as If-Match (ADR 0039). The response has no ETag: refetch the task afterwards. */
export const editComment = (taskId: string, commentId: string, body: EditCommentRequest, ifMatch: string) =>
  request<Comment>(
    `${taskPath(taskId)}/comments/${encodeURIComponent(commentId)}`,
    writeInit("PATCH", body, ifMatch, MERGE_PATCH),
  ); // EditComment

/** Every page of members; inactive ones are included and flagged `isActive`. */
export const listProjectMembers = (projectId: string) =>
  allPages<ProjectMember>(`/projects/${encodeURIComponent(projectId)}/members`); // ListProjectMembers
