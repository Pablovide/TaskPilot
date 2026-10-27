import type { AuthSession, Board, ProjectList } from "./types";
import { getAccessToken, setAccessToken } from "./token";

export const API_BASE = "/api/v1";

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string | undefined,
    readonly title: string,
  ) {
    super(title);
    this.name = "ApiError";
  }
}

async function toApiError(res: Response): Promise<ApiError> {
  try {
    const body = (await res.json()) as { title?: string; code?: string };
    return new ApiError(res.status, body.code, body.title ?? res.statusText);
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
async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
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
export const getBoard = (projectId: string) => request<Board>(`/projects/${encodeURIComponent(projectId)}/board`);
