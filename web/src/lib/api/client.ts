import type { ActivityEntry, AuthSession, Board, Comment, CursorPage, ProjectList, Task } from "./types";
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
  if (init.body) headers.set("Content-Type", "application/json");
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

/** Authenticated request: 401 -> refresh once -> retry once -> else clear token and go to /login. */
export async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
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
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T);
}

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
export const getTask = (taskId: string) => request<Task>(taskPath(taskId));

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
