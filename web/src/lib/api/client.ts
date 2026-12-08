import type {
  ActivityEntry,
  AddCommentRequest,
  AddLinkRequest,
  Attachment,
  AttachmentList,
  AssignTaskRequest,
  AuthSession,
  Board,
  BlockTaskRequest,
  Comment,
  CreateTaskRequest,
  CursorPage,
  EditCommentRequest,
  MoveTaskRequest,
  PromoteTaskRequest,
  ProjectList,
  ProjectMember,
  Task,
  TaskLink,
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
  if (!headers.has("Accept")) headers.set("Accept", "application/json");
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

/** Authenticated binary GET through the shared wrapper (bearer, 401 refresh + one retry, problem+json errors). */
export async function requestBlob(path: string): Promise<{ blob: Blob; disposition: string | null }> {
  const res = await execute(path, { headers: { Accept: "*/*" } });
  return { blob: await res.blob(), disposition: res.headers.get("Content-Disposition") };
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

/** Same as `request`, plus the HTTP status (ConfigureAiProvider: 201 created vs 200 updated). */
export async function requestWithStatus<T>(path: string, init: RequestInit = {}): Promise<{ data: T; status: number }> {
  const res = await execute(path, init);
  return { data: await readBody<T>(res), status: res.status };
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

/** Refinement-based Backlog -> ToDo (manual retry when the analyst's automatic promotion failed); If-Match required. */
export const promoteTask = (taskId: string, body: PromoteTaskRequest, ifMatch: string) =>
  taskRequest(`${taskPath(taskId)}/promotion`, writeInit("POST", body, ifMatch)); // PromoteTask

/** First assignment `{ assignee }`, or reassign with `workingBranch`; If-Match required. Human assignees only (F1). */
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

// ---- Links (AddLink has no If-Match, RemoveLink requires the task ETag; ADR 0039) ----

/** 201; append-only, no If-Match. The task version moves: callers refetch the task. */
export const addLink = (taskId: string, body: AddLinkRequest) =>
  request<TaskLink>(`${taskPath(taskId)}/links`, writeInit("POST", body)); // AddLink

/** 204; If-Match required (the task ETag). */
export const removeAttachment = (taskId: string, attachmentId: string, ifMatch: string) =>
  request<void>(`${taskPath(taskId)}/attachments/${encodeURIComponent(attachmentId)}`, writeInit("DELETE", undefined, ifMatch)); // RemoveAttachment

/** 204; If-Match required (the task ETag). */
export const removeLink = (taskId: string, linkId: string, ifMatch: string) =>
  request<void>(`${taskPath(taskId)}/links/${encodeURIComponent(linkId)}`, writeInit("DELETE", undefined, ifMatch)); // RemoveLink

// ---- Attachments ----

/** Oldest first; not paginated (`AttachmentList`). */
export const listAttachments = async (taskId: string) =>
  (await request<AttachmentList>(`${taskPath(taskId)}/attachments`)).items; // ListAttachments

/** `filename*=UTF-8''...` wins over `filename="..."` (RFC 6266); null when the header carries neither. */
export function fileNameFromDisposition(header: string | null): string | null {
  if (!header) return null;
  const star = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/.exec(header);
  if (star?.[1]) {
    try {
      return decodeURIComponent(star[1].trim());
    } catch {
      /* fall through to the ASCII fallback */
    }
  }
  const plain = /filename\s*=\s*"((?:[^"\\]|\\.)*)"/.exec(header) ?? /filename\s*=\s*([^;]+)/.exec(header);
  return plain?.[1] ? plain[1].replace(/\\(.)/g, "$1").trim() : null;
}

/** The file as a Blob plus the name the server sent (null when the header is missing: the caller uses the list's name). */
export async function downloadAttachment(taskId: string, attachmentId: string) {
  const { blob, disposition } = await requestBlob(`${taskPath(taskId)}/attachments/${encodeURIComponent(attachmentId)}/content`); // DownloadAttachment
  return { blob, fileName: fileNameFromDisposition(disposition) };
}

interface XhrResult {
  status: number;
  statusText: string;
  text: string;
}

function xhrUpload(path: string, form: FormData, token: string | null, onProgress: (fraction: number) => void): Promise<XhrResult> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("POST", `${API_BASE}${path}`);
    xhr.setRequestHeader("X-Requested-With", "TaskPilot");
    xhr.setRequestHeader("Accept", "application/json");
    if (token) xhr.setRequestHeader("Authorization", `Bearer ${token}`);
    xhr.withCredentials = false; // same-origin proxy: cookies are sent anyway
    xhr.upload.onprogress = (e) => {
      if (e.lengthComputable && e.total > 0) onProgress(Math.min(1, e.loaded / e.total));
    };
    xhr.onload = () => resolve({ status: xhr.status, statusText: xhr.statusText, text: xhr.responseText });
    // Same shape fetch uses for a network failure, so describeWriteError says "Could not reach the server".
    xhr.onerror = () => reject(new TypeError("Network error"));
    xhr.onabort = () => reject(new TypeError("Upload aborted"));
    xhr.send(form);
  });
}

function xhrToApiError(r: XhrResult): ApiError {
  try {
    const body = JSON.parse(r.text) as { title?: string; code?: string; detail?: string; errors?: Record<string, string[]> };
    return new ApiError(r.status, body.code, body.title ?? r.statusText, body.detail, body.errors);
  } catch {
    return new ApiError(r.status, undefined, r.statusText || "Request failed");
  }
}

/**
 * UploadAttachment (multipart, one `file` part) over XHR, because fetch has no upload progress (ADR 0092). Same auth behaviour as
 * `execute`: bearer token; on 401 one single-flight refresh and one retry (the FormData is reusable); else clear token + /login.
 * `onProgress` gets 0..1 (restarts at 0 on the retry). No Content-Type header: the browser sets the multipart boundary.
 */
export async function uploadAttachment(taskId: string, file: File, onProgress: (fraction: number) => void = () => {}): Promise<Attachment> {
  const path = `${taskPath(taskId)}/attachments`; // UploadAttachment
  const form = new FormData();
  form.append("file", file, file.name);
  let res = await xhrUpload(path, form, getAccessToken(), onProgress);
  if (res.status === 401) {
    const session = await refreshSession();
    if (!session) {
      redirectToLogin();
      throw new ApiError(401, undefined, "Session expired");
    }
    onProgress(0);
    res = await xhrUpload(path, form, session.accessToken, onProgress);
    if (res.status === 401) {
      setAccessToken(null);
      redirectToLogin();
      throw new ApiError(401, undefined, "Session expired");
    }
  }
  if (res.status < 200 || res.status >= 300) throw xhrToApiError(res);
  return JSON.parse(res.text) as Attachment;
}
