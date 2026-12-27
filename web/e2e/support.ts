import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { expect, type APIRequestContext, type APIResponse, type Page, type PlaywrightWorkerArgs } from "@playwright/test";

// Defaults match .env.example (dev-only placeholders).
export const ADMIN_EMAIL = process.env.E2E_ADMIN_EMAIL ?? "admin@taskpilot.local";
export const ADMIN_PASSWORD = process.env.E2E_ADMIN_PASSWORD ?? "ChangeMe_Admin!Passw0rd";

export const COLUMNS = ["Backlog", "ToDo", "Doing", "Review", "Done"] as const;
export const PROJECT_NAMES = ["TaskPilot Platform", "Mobile App", "Website Revamp"] as const;

// Fills the login form and submits it, waiting and resubmitting while the login endpoint answers 429 (rate limited, U9).
export async function submitLoginForm(page: Page, email: string, password: string) {
  await page.goto("/login");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(password);
  for (let attempt = 0; attempt < 6; attempt++) {
    const [response] = await Promise.all([
      page.waitForResponse((r) => r.url().includes("/api/v1/auth/login") && r.request().method() === "POST"),
      page.getByRole("button", { name: "Sign in" }).click(),
    ]);
    if (response.status() !== 429) return;
    const wait = Number(response.headers()["retry-after"]);
    await page.waitForTimeout((Number.isFinite(wait) && wait > 0 ? wait : 10) * 1000);
  }
}

// Real login form (used by the tests that cover the form itself). Other specs use signIn, which logs in through the API.
export async function signInViaForm(page: Page, email = ADMIN_EMAIL, password = ADMIN_PASSWORD) {
  await submitLoginForm(page, email, password);
  await expect(page).toHaveURL(/\/projects$/);
  await expect(page.getByRole("heading", { level: 1, name: "Projects" })).toBeVisible();
}

// Every full page load of the app boots the session with POST /auth/refresh, which is limited to 60 per minute per IP (AuthServiceCollectionExtensions,
// DefaultRefreshPermitLimit). A long run of UI specs can reach that; the app then answers 429 and bounces to /login. These helpers load a page
// (or reload it) and, when the boot refresh was answered 429, wait for the limiter window and load it again (ADR 0085). The 429 does not use up the cookie.
async function withRefreshRetry(page: Page, load: () => Promise<unknown>) {
  for (let attempt = 0; attempt < 6; attempt++) {
    const refresh = page.waitForResponse((r) => r.url().includes("/api/v1/auth/refresh") && r.request().method() === "POST", { timeout: 15_000 }).catch(() => null);
    await load();
    const res = await refresh;
    if (!res || res.status() !== 429) return;
    const wait = Number(res.headers()["retry-after"]);
    await page.waitForTimeout((Number.isFinite(wait) && wait > 0 ? wait : 10) * 1000 + 500);
  }
}

/** page.goto for a page of the signed-in app, surviving the refresh rate limit. */
export async function gotoApp(page: Page, url: string) {
  await withRefreshRetry(page, () => page.goto(url));
}

/** page.reload for a page of the signed-in app, surviving the refresh rate limit. */
export async function reloadApp(page: Page) {
  const url = page.url();
  let first = true;
  // A retry loads the URL again: after a 429 the app has moved on to /login, so reloading would reload that.
  await withRefreshRetry(page, () => {
    if (first) {
      first = false;
      return page.reload();
    }
    return page.goto(url);
  });
}

// Fast sign-in: the login goes through the API (page.request shares the browser cookie jar, so tp_refresh lands in the
// browser context) with the 429 retry of loginRaw, then /projects boots the session from the refresh cookie. Keeps the
// suite under the login rate limit (U9); the form itself is covered by signInViaForm.
export async function signIn(page: Page, email = ADMIN_EMAIL, password = ADMIN_PASSWORD) {
  const res = await loginRaw(page.request, email, password);
  expect(res.status(), `login ${email}`).toBe(200);
  await gotoApp(page, "/projects");
  await expect(page).toHaveURL(/\/projects$/);
  await expect(page.getByRole("heading", { level: 1, name: "Projects" })).toBeVisible();
}

export async function openBoard(page: Page, project = "TaskPilot Platform") {
  await page.getByRole("link").filter({ has: page.getByRole("heading", { level: 2, name: project }) }).click();
  await expect(page).toHaveURL(/\/projects\/[^/]+$/);
  await expect(page.getByRole("region", { name: "Backlog" })).toBeVisible();
}

// ---- API-level helpers (api-kanban.spec.ts, api-admin.spec.ts) ----
// The web app proxies /api/v1 to the Api, so the same baseURL as the browser specs is used.
// Member password: Seed__DemoPassword from the repo .env, passed as E2E_MEMBER_PASSWORD or Seed__DemoPassword.
export const MEMBER_PASSWORD = process.env.E2E_MEMBER_PASSWORD ?? process.env.Seed__DemoPassword ?? "";
export const ADA_EMAIL = "ada@taskpilot.example";
export const GRACE_EMAIL = "grace@taskpilot.example";
export const OUTSIDER_EMAIL = "outsider@taskpilot.example";

export type ApiSession = { token: string; userId: string; headers: { Authorization: string } };

// POST /auth/login, waiting and retrying while the login endpoint answers 429 (rate limited per IP). Returns the last response.
export async function loginRaw(request: APIRequestContext, email: string, password: string): Promise<APIResponse> {
  let res = await request.post("/api/v1/auth/login", { data: { email, password } });
  for (let attempt = 0; res.status() === 429 && attempt < 6; attempt++) {
    const wait = Number(res.headers()["retry-after"]);
    await new Promise((r) => setTimeout(r, (Number.isFinite(wait) && wait > 0 ? wait : 10) * 1000));
    res = await request.post("/api/v1/auth/login", { data: { email, password } });
  }
  return res;
}

export async function apiLogin(request: APIRequestContext, email: string, password: string): Promise<ApiSession> {
  const res = await loginRaw(request, email, password);
  expect(res.status(), `login ${email}`).toBe(200);
  const body = await res.json();
  return { token: body.accessToken, userId: body.user.id, headers: { Authorization: `Bearer ${body.accessToken}` } };
}

export async function findProjectId(request: APIRequestContext, s: ApiSession, name: string): Promise<string> {
  const res = await request.get("/api/v1/projects", { headers: s.headers });
  expect(res.status()).toBe(200);
  const item = (await res.json()).items.find((p: { name: string }) => p.name === name);
  expect(item, `project ${name}`).toBeTruthy();
  return item.id;
}

// ---- Shared logins (global-setup.ts) ----
// The global setup logs in once per seeded user and stores the access tokens (15 min) in e2e/.auth/sessions.json, so API
// specs do not spend the login rate limit. Refresh tokens are NOT shared: they rotate and reuse revokes the family.
export const SESSIONS_FILE = path.resolve(__dirname, ".auth/sessions.json");
export type SeededUser = "admin" | "ada" | "grace" | "outsider";
export const SEEDED: Record<SeededUser, () => { email: string; password: string }> = {
  admin: () => ({ email: ADMIN_EMAIL, password: ADMIN_PASSWORD }),
  ada: () => ({ email: ADA_EMAIL, password: MEMBER_PASSWORD }),
  grace: () => ({ email: GRACE_EMAIL, password: MEMBER_PASSWORD }),
  outsider: () => ({ email: OUTSIDER_EMAIL, password: MEMBER_PASSWORD }),
};

function tokenExpiresInSeconds(token: string): number {
  const payload = JSON.parse(Buffer.from(token.split(".")[1], "base64url").toString("utf8")) as { exp: number };
  return payload.exp - Date.now() / 1000;
}

/** The seeded user's shared session; logs in again only if the file is missing or the token expires within 2 minutes. */
export async function sharedSession(request: APIRequestContext, who: SeededUser): Promise<ApiSession> {
  try {
    const all = JSON.parse(fs.readFileSync(SESSIONS_FILE, "utf8")) as Record<string, ApiSession>;
    const s = all[who];
    if (s && tokenExpiresInSeconds(s.token) > 120) return s;
  } catch {
    // no file yet: fall through to a real login
  }
  const { email, password } = SEEDED[who]();
  return apiLogin(request, email, password);
}

// ---- Refresh-cookie helpers (api-admin.spec.ts) ----
export type Login = { session: ApiSession; refreshToken: string; role: string };

export function refreshCookieOf(res: APIResponse): string | undefined {
  for (const h of res.headersArray()) {
    if (h.name.toLowerCase() !== "set-cookie") continue;
    const m = /^tp_refresh=([^;]*)/.exec(h.value);
    if (m) return m[1];
  }
  return undefined;
}

export async function loginWithRefresh(request: APIRequestContext, email: string, password: string): Promise<Login> {
  const res = await loginRaw(request, email, password);
  expect(res.status(), `login ${email}`).toBe(200);
  const body = await res.json();
  const refreshToken = refreshCookieOf(res);
  expect(refreshToken, "tp_refresh cookie on login").toBeTruthy();
  return {
    session: { token: body.accessToken, userId: body.user.id, headers: { Authorization: `Bearer ${body.accessToken}` } },
    refreshToken: refreshToken as string,
    role: body.user.role,
  };
}

/** POST /auth/refresh with the given token in a context of its own (so no cookie jar interferes with the explicit Cookie). */
export async function refreshWith(playwright: PlaywrightWorkerArgs["playwright"], baseURL: string | undefined, token: string) {
  const ctx = await playwright.request.newContext({ baseURL });
  try {
    const res = await ctx.post("/api/v1/auth/refresh", { headers: { Cookie: `tp_refresh=${token}`, "X-Requested-With": "TaskPilot" } });
    const text = await res.text();
    return {
      status: res.status(),
      contentType: res.headers()["content-type"] ?? "",
      body: text ? JSON.parse(text) : null,
      refreshToken: refreshCookieOf(res),
    };
  } finally {
    await ctx.dispose();
  }
}

// ---- Kanban UI helpers (board.spec.ts, task-detail-edit.spec.ts, screens.spec.ts, ADR 0085) ----
export const API = "/api/v1";
export const MERGE_PATCH = "application/merge-patch+json";
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export type Json = Record<string, any>;

/** Unique suffix: timestamp + random, so a re-run never collides with data of an earlier run (shared dev database). */
export function sfx() {
  return `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

export function letters(n: number) {
  return Array.from({ length: n }, () => String.fromCharCode(65 + Math.floor(Math.random() * 26))).join("");
}

export const etagOf = (r: APIResponse) => r.headers()["etag"] as string;
export const as = (s: ApiSession, extra: Record<string, string> = {}) => ({ ...s.headers, ...extra });

export type KanbanSessions = { admin: ApiSession; ada: ApiSession; grace: ApiSession; outsider: ApiSession };

export async function kanbanSessions(request: APIRequestContext): Promise<KanbanSessions> {
  return {
    admin: await sharedSession(request, "admin"),
    ada: await sharedSession(request, "ada"),
    grace: await sharedSession(request, "grace"),
    outsider: await sharedSession(request, "outsider"),
  };
}

export type ThrowawayProject = { id: string; name: string; key: string; teamId: string };

/**
 * A project of its own for a spec (empty board, the given users as members through a team): tests never share cards with the
 * seeded projects or with earlier runs. Nothing is deleted; `archiveProject` takes it out of the way after the run.
 */
export async function createThrowawayProject(request: APIRequestContext, admin: ApiSession, members: ApiSession[]): Promise<ThrowawayProject> {
  const s = sfx();
  const team = await request.post(`${API}/teams`, { headers: admin.headers, data: { name: `E2E Board Team ${s}` } });
  expect(team.status(), await team.text()).toBe(201);
  const teamId = ((await team.json()) as Json).id as string;
  for (const m of members) {
    const added = await request.post(`${API}/teams/${teamId}/members`, { headers: admin.headers, data: { userId: m.userId } });
    expect(added.status(), await added.text()).toBe(201);
  }
  const key = letters(8);
  const name = `E2E Board ${s}`;
  const project = await request.post(`${API}/projects`, { headers: admin.headers, data: { name, key } });
  expect(project.status(), await project.text()).toBe(201);
  const id = ((await project.json()) as Json).id as string;
  const grant = await request.post(`${API}/projects/${id}/access`, { headers: admin.headers, data: { teamId } });
  expect(grant.status(), await grant.text()).toBe(201);
  return { id, name, key, teamId };
}

export async function archiveProject(request: APIRequestContext, admin: ApiSession, projectId: string) {
  await request.post(`${API}/projects/${projectId}/archival`, { headers: admin.headers });
}

export async function apiCreateTask(request: APIRequestContext, s: ApiSession, projectId: string, title: string, description = "Created by an E2E test.") {
  const res = await request.post(`${API}/projects/${projectId}/tasks`, { headers: as(s), data: { title, description } });
  expect(res.status(), await res.text()).toBe(201);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

export async function apiGetTask(request: APIRequestContext, s: ApiSession, taskId: string) {
  const res = await request.get(`${API}/tasks/${taskId}`, { headers: as(s) });
  expect(res.status(), await res.text()).toBe(200);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

export async function apiMove(request: APIRequestContext, s: ApiSession, taskId: string, etag: string, data: Json) {
  const res = await request.post(`${API}/tasks/${taskId}/moves`, { headers: as(s, { "If-Match": etag }), data });
  expect(res.status(), await res.text()).toBe(200);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

export async function apiAssign(request: APIRequestContext, s: ApiSession, taskId: string, etag: string, userId: string, extra: Json = {}) {
  const res = await request.put(`${API}/tasks/${taskId}/assignee`, {
    headers: as(s, { "If-Match": etag }),
    data: { assignee: { kind: "Human", userId }, ...extra },
  });
  expect(res.status(), await res.text()).toBe(200);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

export async function apiBlock(request: APIRequestContext, s: ApiSession, taskId: string, etag: string, reason: string) {
  const res = await request.post(`${API}/tasks/${taskId}/block`, { headers: as(s, { "If-Match": etag }), data: { reason } });
  expect(res.status(), await res.text()).toBe(200);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

export async function apiPatch(request: APIRequestContext, s: ApiSession, taskId: string, etag: string, data: Json) {
  const res = await request.patch(`${API}/tasks/${taskId}`, { headers: as(s, { "If-Match": etag, "Content-Type": MERGE_PATCH }), data });
  expect(res.status(), await res.text()).toBe(200);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

/** The board as the API serves it: column status -> card titles in order. */
export async function apiBoardTitles(request: APIRequestContext, s: ApiSession, projectId: string): Promise<Record<string, string[]>> {
  const res = await request.get(`${API}/projects/${projectId}/board`, { headers: as(s) });
  expect(res.status()).toBe(200);
  const out: Record<string, string[]> = {};
  for (const col of (await res.json()).columns) out[col.status] = col.tasks.map((t: Json) => t.title);
  return out;
}

export const column = (page: Page, status: (typeof COLUMNS)[number]) => page.getByRole("region", { name: status, exact: true });
export const cardLink = (page: Page, title: string) => page.getByRole("link", { name: title, exact: true });

/**
 * Opens a project board. Inside the app (after signIn) it follows the sidebar link, a client-side navigation that does not boot the
 * session again (saves one refresh of the rate limit); otherwise it loads the URL.
 */
export async function openProjectBoard(page: Page, projectId: string) {
  const link = page.locator(`nav[aria-label="Main"] a[href="/projects/${projectId}"]`);
  if (await link.first().waitFor({ timeout: 4000 }).then(() => true, () => false)) await link.first().click();
  else await gotoApp(page, `/projects/${projectId}`);
  await expect(page.getByRole("region", { name: "Backlog", exact: true })).toBeVisible();
}

export type DragTarget = { column: (typeof COLUMNS)[number]; before?: string };

/**
 * Mouse drag of a card (ADR 0085): press, a small move past the 5 px activation distance, a stepped move to the target, release.
 * `before` drops the card on that card (it lands before it); without it the card is dropped on the column background below its
 * last card (end of the column). With `release: false` the mouse stays down (mid-drag screenshot); the caller releases it.
 * Do not click inside a dialog opened by the drop right away: dnd-kit swallows a click shortly after a drag, so the caller
 * waits for the dialog to be visible and then calls `settleAfterDrag`.
 */
export async function dragCard(page: Page, title: string, target: DragTarget, opts: { release?: boolean } = {}) {
  const source = cardLink(page, title);
  // The overlay of the previous drop (the only card outside a list item) lands on the card during its 250 ms animation and would
  // take the press.
  await expect(page.locator("article:not(li article)"), "the previous drop animation is over").toHaveCount(0);
  // A card with a move in flight (F5, data-pending) is not draggable: the press would start nothing. The previous drop is shown
  // optimistically before its response, so a chained drag waits here for that move to finish.
  await expect(page.locator("li[data-task-id]").filter({ has: source })).not.toHaveAttribute("data-pending", "");
  await source.scrollIntoViewIfNeeded();
  const from = await source.boundingBox();
  expect(from, `card "${title}" is visible`).toBeTruthy();
  const sx = from!.x + from!.width / 2;
  const sy = from!.y + from!.height / 2;
  await page.mouse.move(sx, sy);
  await page.mouse.down();
  await page.mouse.move(sx + 10, sy + 10, { steps: 3 });

  let tx: number;
  let ty: number;
  if (target.before) {
    const over = await cardLink(page, target.before).boundingBox();
    expect(over, `card "${target.before}" is visible`).toBeTruthy();
    tx = over!.x + over!.width / 2;
    ty = over!.y + over!.height / 3;
  } else {
    const region = await column(page, target.column).boundingBox();
    expect(region, `column ${target.column} is visible`).toBeTruthy();
    const cards = column(page, target.column).locator("li[data-task-id]");
    const count = await cards.count();
    tx = region!.x + region!.width / 2;
    ty = region!.y + region!.height - 40;
    if (count > 0) {
      const last = await cards.nth(count - 1).boundingBox();
      if (last && last.y + last.height + 24 < region!.y + region!.height) ty = last.y + last.height + 24;
    }
  }
  await page.mouse.move(tx, ty, { steps: 14 });
  await page.waitForTimeout(150);
  if (opts.release !== false) await page.mouse.up();
}

/** dnd-kit swallows a click that follows a pointer drag for a short moment; call before clicking inside a dialog the drop opened. */
export async function settleAfterDrag(page: Page) {
  await page.waitForTimeout(500);
}

/** Records every write the page sends to the task endpoints (moves, patches, assignments), to assert "no request" or a body. */
export function trackTaskWrites(page: Page) {
  const writes: { method: string; url: string; body: string | null }[] = [];
  page.on("request", (r) => {
    const m = r.method();
    if ((m === "POST" || m === "PATCH" || m === "PUT") && /\/api\/v1\/tasks\//.test(r.url())) writes.push({ method: m, url: r.url(), body: r.postData() });
  });
  return writes;
}

// ---- Attachments, links and activity helpers (api-attachments-links.spec.ts, task-attachments-links.spec.ts, task 3.4, ADR 0093) ----
export const MAX_ATTACHMENT_BYTES = 10 * 1024 * 1024;

/** A generated buffer of `size` bytes with a repeating, non-constant pattern (so a truncated or shifted copy is detected). */
export function makeBuffer(size: number, seed = 7): Buffer {
  const buf = Buffer.alloc(size);
  for (let i = 0; i < size; i++) buf[i] = (i * 31 + seed + (i >> 8)) & 0xff;
  return buf;
}

/** POST /tasks/{id}/attachments (multipart, one `file` part). `part` is the form field name (default `file`). */
export async function apiUpload(
  request: APIRequestContext,
  s: ApiSession,
  taskId: string,
  file: { name: string; mimeType?: string; buffer: Buffer },
  part = "file",
): Promise<APIResponse> {
  return request.post(`${API}/tasks/${taskId}/attachments`, {
    headers: as(s),
    multipart: { [part]: { name: file.name, mimeType: file.mimeType ?? "application/octet-stream", buffer: file.buffer } },
    timeout: 120_000,
  });
}

/** POST /tasks/{id}/links (append-only, no If-Match). */
export async function apiAddLink(request: APIRequestContext, s: ApiSession, taskId: string, targetTaskId: string, linkType?: string): Promise<APIResponse> {
  return request.post(`${API}/tasks/${taskId}/links`, { headers: as(s), data: linkType ? { targetTaskId, linkType } : { targetTaskId } });
}

/** DELETE /tasks/{id}/links/{linkId}; `etag` undefined sends no If-Match. */
export async function apiRemoveLink(request: APIRequestContext, s: ApiSession, taskId: string, linkId: string, etag?: string): Promise<APIResponse> {
  return request.delete(`${API}/tasks/${taskId}/links/${linkId}`, { headers: as(s, etag ? { "If-Match": etag } : {}) });
}

export type ActivityItem = { id: string; type: string; data: string; actor: Json; actorDisplayName: string; occurredAt: string; tokenUsage: Json | null };

/** GET /tasks/{id}/activity: newest first (as the API serves it). */
export async function apiActivity(request: APIRequestContext, s: ApiSession, taskId: string): Promise<ActivityItem[]> {
  const res = await request.get(`${API}/tasks/${taskId}/activity?limit=200`, { headers: as(s) });
  expect(res.status(), await res.text()).toBe(200);
  return ((await res.json()) as { items: ActivityItem[] }).items;
}

/** The current ETag of a task (a fresh GET). */
export async function currentEtag(request: APIRequestContext, s: ApiSession, taskId: string): Promise<string> {
  return (await apiGetTask(request, s, taskId)).etag;
}

// ---- AI provider helpers (api-ai-provider.spec.ts, admin-ai-provider.spec.ts, task 3.5a, ADR 0102) ----
// DECISION: the AI specs are opt-in through E2E_AI=1 (compose profile `ai`). Without it they skip, so the rest of the suite stays
// green without Ollama; with it an unreachable Ollama fails the run instead of hiding behind a skip. Rejected: probing with
// TestAiProvider at the start, which has to write the singleton config on a stack without Ollama and spends the limiter budget.
export const AI_ENABLED = process.env.E2E_AI === "1";
export const AI_SKIP_REASON = "AI provider specs need the compose profile `ai`: set E2E_AI=1 to run them (ADR 0102)";
export const AI_MODEL = process.env.E2E_OLLAMA_MODEL || process.env.OLLAMA_TEST_MODEL || "qwen2.5:0.5b";
/** The Ollama address as the Api sees it (inside the compose network). */
export const AI_ENDPOINT = process.env.E2E_OLLAMA_ENDPOINT || "http://ollama:11434";
export const AI_WRONG_MODEL = "taskpilot-e2e-no-such-model:1b";
export const AI_PROVIDER_PATH = `${API}/admin/ai-provider`;
export const workingOllama = () => ({ kind: "Ollama", model: AI_MODEL, endpoint: AI_ENDPOINT, maxTokensPerRun: 100_000 });

export type ThrowawayAdmin = { email: string; password: string; session: ApiSession };

/**
 * An administrator of its own. TestAiProvider is rate limited per administrator (5 per minute), so a spec that calls it never
 * shares a window with another spec, an earlier run or a retry. Take it out with `deactivateUser` after the run.
 */
export async function createThrowawayAdmin(request: APIRequestContext, admin: ApiSession, label: string): Promise<ThrowawayAdmin> {
  const s = sfx();
  const email = `ai.${s}@taskpilot.example`;
  const password = `Passw0rd-${s}-long`;
  const created = await request.post(`${API}/admin/users`, { headers: admin.headers, data: { email, displayName: `${label} ${s}`, password, role: "Admin" } });
  expect(created.status(), await created.text()).toBe(201);
  return { email, password, session: await apiLogin(request, email, password) };
}

export async function deactivateUser(request: APIRequestContext, admin: ApiSession, userId: string) {
  const res = await request.post(`${API}/admin/users/${userId}/deactivation`, { headers: admin.headers });
  expect(res.status(), await res.text()).toBe(200);
}

/** PUT the singleton configuration; 201 the very first time on a stack, 200 afterwards. */
export async function putAiProvider(request: APIRequestContext, s: ApiSession, data: Json): Promise<APIResponse> {
  const res = await request.put(AI_PROVIDER_PATH, { headers: s.headers, data });
  expect([200, 201], await res.text()).toContain(res.status());
  return res;
}

// ---- Git repository helpers (api-repository.spec.ts, project-settings.spec.ts, task 3.5b, ADR 0112) ----
/** A tiny public repository, read without credentials. Default branch `master`; it also has the branches below. */
export const PUBLIC_REPO_URL = "https://github.com/octocat/Hello-World";
export const PUBLIC_REPO_BRANCHES = ["master", "octocat-patch-1", "test"] as const;
/** GitHub answers 401 for a repository that does not exist, so its sync ends as "Authentication failed." (WS2). */
export const MISSING_REPO_URL = "https://github.com/octocat/taskpilot-e2e-no-such-repository";
export const SYNC_TIMEOUT_MS = 120_000;

/** A made-up token in the shape of a GitHub one, so a leak is easy to search for. Never a real credential. */
export const fakeRepositoryToken = () => `ghp_E2eFake${sfx()}${letters(12)}`;

export const repositoryPath = (projectId: string) => `${API}/projects/${projectId}/repository`;

/**
 * Why a sync of a public repository cannot work from here, or null when it can. Probed from the test host, not from the Worker:
 * a Worker without network on a host with network fails the run, so a broken stack never hides behind a skip (ADR 0112).
 */
export async function outboundSkipReason(request: APIRequestContext): Promise<string | null> {
  try {
    const res = await request.get(`${PUBLIC_REPO_URL}.git/info/refs?service=git-upload-pack`, { timeout: 15_000 });
    return res.ok() ? null : `no outbound access to ${PUBLIC_REPO_URL} (HTTP ${res.status()})`;
  } catch (error) {
    return `no outbound network to ${PUBLIC_REPO_URL}: ${(error as Error).message.split("\n")[0]}`;
  }
}

// ---- Analyst agent helpers (api-analyst.spec.ts, analyst-ui.spec.ts, task 3.6 WS5b, ADR 0122) ----
// DECISION: the LLM stub's port is not published (C19), so its call counters are read inside its container with `docker exec`,
// and the Worker restart test restarts its container the same way. Both need the Docker CLI on the test host; without it the
// count assertion and the restart test skip with the reason. Rejected: publishing port 11434 (changes the compose contract).
export const STUB_CONTAINER = process.env.E2E_STUB_CONTAINER ?? "taskpilot-llm-stub-1";
export const WORKER_CONTAINER = process.env.E2E_WORKER_CONTAINER ?? "taskpilot-worker-1";
export const STUB_PROVIDER = { kind: "Ollama", endpoint: "http://llm-stub:11434", model: "stub-model", maxTokensPerRun: 20_000 };
export const TERMINAL_RUN = ["Succeeded", "Failed", "Escalated", "Cancelled"];

function docker(args: string[], timeout = 60_000): string {
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { execFileSync } = require("node:child_process") as typeof import("node:child_process");
  return execFileSync("docker", args, { encoding: "utf8", timeout, stdio: ["ignore", "pipe", "pipe"] });
}

/** Null when the Docker CLI can reach the given container, else why not. */
export function dockerSkipReason(container: string): string | null {
  try {
    return docker(["inspect", "-f", "{{.State.Running}}", container], 15_000).trim() === "true" ? null : `${container} is not running`;
  } catch (error) {
    return `docker cannot reach ${container}: ${(error as Error).message.split("\n")[0]}`;
  }
}

/** The stub's per-scenario call counters (GET /__stub/calls inside its container). */
export function stubCalls(): Record<string, number> {
  const script = "fetch('http://127.0.0.1:11434/__stub/calls').then(r=>r.text()).then(t=>process.stdout.write(t))";
  return JSON.parse(docker(["exec", STUB_CONTAINER, "node", "-e", script])) as Record<string, number>;
}

/** The most recent memory-section hash for a task key, captured by the deterministic stub. */
export function stubMemoryHash(taskKey: string): string | null {
  const script = "fetch('http://127.0.0.1:11434/__stub/last-memory-hash?taskKey='+encodeURIComponent(process.argv[1])).then(r=>r.text()).then(t=>process.stdout.write(t))";
  return (JSON.parse(docker(["exec", STUB_CONTAINER, "node", "-e", script, taskKey])) as { hash: string | null }).hash;
}

/** The repository messages the Worker handled for a project, from its log of the last ten minutes. */
export function handledRepositoryMessages(projectId: string): string[] {
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { execFileSync } = require("node:child_process") as typeof import("node:child_process");
  const log = execFileSync("docker", ["logs", "--since", "10m", WORKER_CONTAINER], { encoding: "utf8", timeout: 60_000, maxBuffer: 512 * 1024 * 1024, stdio: ["ignore", "pipe", "ignore"] });
  return log.split("\n").filter((line) => line.includes("Handled ") && line.includes(projectId));
}

/** Restarts the Worker container (the lead's override shortens the sweep: interval 5 s, heartbeat timeout 20 s). */
export function restartWorker() {
  // The pipeline E2E restart is scoped to the taskpilot compose project and its e2e override.
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { execFileSync } = require("node:child_process") as typeof import("node:child_process");
  const project = docker(["inspect", "-f", "{{ index .Config.Labels \"com.docker.compose.project\" }}", WORKER_CONTAINER]).trim();
  execFileSync("docker", ["compose", "--project-name", project, "-f", "docker-compose.yml", "-f", "docker-compose.e2e.yml", "restart", "worker"], {
    cwd: path.resolve(__dirname, "../.."), encoding: "utf8", timeout: 120_000, stdio: ["ignore", "pipe", "pipe"],
  });
}

/** PUT the deterministic stub as the provider; returns the previous config (null when none) for `restoreProvider`. */
export async function useStubProvider(request: APIRequestContext, admin: ApiSession): Promise<Json | null> {
  const got = await request.get(`${API}/admin/ai-provider`, { headers: as(admin) });
  const previous = got.ok() ? ((await got.json()) as Json) : null;
  const put = await request.put(`${API}/admin/ai-provider`, { headers: as(admin), data: STUB_PROVIDER });
  expect([200, 201], await put.text()).toContain(put.status());
  return previous;
}

export async function restoreProvider(request: APIRequestContext, admin: ApiSession, previous: Json | null) {
  if (!previous) return;
  const { kind, endpoint, model, maxTokensPerRun } = previous;
  await request.put(`${API}/admin/ai-provider`, { headers: as(admin), data: { kind, endpoint, model, maxTokensPerRun } });
}

/** GET /agent-runs/{id} until `done` holds (default: a terminal status). */
export async function waitAgentRun(request: APIRequestContext, s: ApiSession, runId: string, timeout = 90_000,
  done: (run: Json) => boolean = (run) => TERMINAL_RUN.includes(run.status)): Promise<Json> {
  const until = Date.now() + timeout;
  let run: Json = {};
  while (Date.now() < until) {
    const res = await request.get(`${API}/agent-runs/${runId}`, { headers: as(s) });
    expect(res.status(), await res.text()).toBe(200);
    run = (await res.json()) as Json;
    if (done(run)) return run;
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  throw new Error(`run ${runId} did not reach the expected state within ${timeout} ms (last: ${run.status})`);
}

/** The task's refinement rounds and the C14 availability, newest round first as the API serves it. */
export async function apiRounds(request: APIRequestContext, s: ApiSession, taskId: string): Promise<{ items: Json[]; analyst: Json }> {
  const res = await request.get(`${API}/tasks/${taskId}/refinement-rounds`, { headers: as(s) });
  expect(res.status(), await res.text()).toBe(200);
  return (await res.json()) as { items: Json[]; analyst: Json };
}

// ---- Post-3.8 helpers (collapsible sections F1, attachment removal F2) ----
export const sectionToggle = (page: Page, title: string) =>
  page.getByRole("region", { name: title, exact: true }).getByRole("heading", { level: 2 }).getByRole("button");

/** Expands a task detail section if it is collapsed. List sections are waited for until their count is known (the default depends on it). */
export async function expandSection(page: Page, title: string) {
  const toggle = sectionToggle(page, title);
  if (["Comments", "Activity", "Links", "Task memory"].includes(title)) await expect(toggle).toContainText(/\(\d+\)/);
  if ((await toggle.getAttribute("aria-expanded")) === "false") await toggle.click();
  await expect(toggle).toHaveAttribute("aria-expanded", "true");
}

export async function apiRemoveAttachment(request: APIRequestContext, s: ApiSession, taskId: string, attachmentId: string, etag?: string): Promise<APIResponse> {
  return request.delete(`${API}/tasks/${taskId}/attachments/${attachmentId}`, { headers: as(s, etag ? { "If-Match": etag } : {}) });
}

export const SQL_CONTAINER = process.env.E2E_SQL_CONTAINER ?? "taskpilot-postgres-1";

/**
 * Test-only: writes ToDo straight into the database of the compose stack. The API refuses a Move while an agent run is active
 * (C4), so this is the only way to make a task leave Backlog during an analyst call (F6). Inside the
 * container psql uses the local socket, which needs no password.
 */
export function forceTaskToToDoInDatabase(taskId: string) {
  if (!/^[0-9a-f-]{36}$/i.test(taskId)) throw new Error("not a task id");
  const sql = `UPDATE tasks."TaskItems" SET "Status" = 1 WHERE "Id" = '${taskId}'`;
  // DECISION: psql is executed directly, without a shell, so the quoted identifiers need no escaping. An UPDATE that matches no
  // row still exits 0, so the command tag is checked: the fixture must fail loudly.
  const tag = docker(["exec", SQL_CONTAINER, "psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", "taskpilot", "-d", "taskpilot", "-c", sql]).trim();
  if (tag !== "UPDATE 1") throw new Error(`forcing task ${taskId} to ToDo answered "${tag}"`);
}

// ---- Claude Code CLI provider helpers (api-ai-claude-code.spec.ts, admin-ai-claude-code.spec.ts, WS5b, ADR 0153) ----
export const CC_VERSION_MESSAGE = "Connection OK (Claude Code CLI 2.1.339).";
export const CC_AUTH_MESSAGE = "The AI provider rejected the credential. Check it or create a new one.";
export const CC_BUDGET_MESSAGE = "The call reached the configured maximum USD per call.";

/** Made-up credentials for the fake CLI, unique per call so a leak is easy to search for. Never a real one. */
export const fakeClaudeToken = () => `fake-oauth-token-${sfx()}`;
export const fakeClaudeApiKey = () => `sk-ant-fake-${sfx()}`;

export const claudeProvider = (extra: Json = {}): Json => ({
  kind: "ClaudeCodeCli", model: "sonnet", credentialKind: "OAuthToken", apiKey: fakeClaudeToken(), maxTokensPerRun: 20_000, ...extra,
});

/** Puts back the Ollama configuration found before the spec; the deterministic stub when there was none (or not an Ollama one). */
export async function restoreOllamaProvider(request: APIRequestContext, admin: ApiSession, previous: Json | null) {
  const { kind, endpoint, model, maxTokensPerRun } = previous ?? {};
  await putAiProvider(request, admin, kind === "Ollama" ? { kind, endpoint, model, maxTokensPerRun } : STUB_PROVIDER);
}

// ---- Full pipeline profile helpers (9b, api-pipeline-full.spec.ts, pipeline-full-ui.spec.ts) ----
/** The specs need api and worker started with docker-compose.e2e-full.yml, so they are opt-in like the AI specs. */
export const FULL_ENABLED = process.env.E2E_PIPELINE_FULL === "1";
export const FULL_SKIP_REASON = "Full profile specs need docker-compose.e2e-full.yml on api and worker: set E2E_PIPELINE_FULL=1 to run them";
/** `ChangeProposal.StaticValidationOnly` (F4, C6). */
export const STATIC_LINE = "Static validation by the tester agent. No test was executed.";

/** Links the public repository to a project and waits for its first sync. */
export async function linkPublicRepository(request: APIRequestContext, s: ApiSession, projectId: string) {
  const linked = await request.post(repositoryPath(projectId), { headers: as(s), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
  expect(linked.status(), await linked.text()).toBe(201);
  await expect.poll(async () => {
    const res = await request.get(repositoryPath(projectId), { headers: as(s) });
    return res.ok() ? (await res.json()).syncStatus : "error";
  }, { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");
}

/** A new ToDo task handed to the agent with a stub scenario; returns the task and its queued run. */
export async function handOverNewTask(request: APIRequestContext, s: ApiSession, projectId: string, marker: string, label = "Full") {
  const title = `${label} [stub:${marker}] ${sfx()}`;
  const created = await apiCreateTask(request, s, projectId, title, "Change the greeting of the README.");
  const id = created.task.id as string;
  const { etag } = await apiMove(request, s, id, created.etag, { to: "ToDo", score: 5 });
  const response = await request.put(`${API}/tasks/${id}/assignee`, {
    headers: as(s, { "If-Match": etag }),
    data: { assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", instruction: `Implement the requested change [stub:${marker}].` },
  });
  expect(response.status(), await response.text()).toBe(202);
  return { id, key: created.task.key as string, title, run: (await response.json()) as Json };
}

/** Cancels a run that is still active and waits for its end; a run that already ended is left alone. */
export async function endAgentRun(request: APIRequestContext, s: ApiSession, runId: string) {
  // The request can lose a race against a stage commit (409 / 412), so it is repeated until the run records it or ends.
  await expect.poll(async () => {
    const run = (await (await request.get(`${API}/agent-runs/${runId}`, { headers: as(s) })).json()) as Json;
    if (TERMINAL_RUN.includes(run.status) || run.cancellationRequestedAt) return true;
    return (await request.post(`${API}/agent-runs/${runId}/cancellation`, { headers: as(s) })).status() === 202;
  }, { timeout: 30_000 }).toBe(true);
  return waitAgentRun(request, s, runId, 60_000);
}

/**
 * `git apply --check` of a downloaded patch on the base commit of its run, in a temporary clone of the public repository. Only Git
 * reads the files; nothing of the repository runs.
 */
export function expectPatchApplies(patch: Buffer | string, baseCommit: string) {
  expect(baseCommit).toMatch(/^[0-9a-f]{40}$/);
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { execFileSync } = require("node:child_process") as typeof import("node:child_process");
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "taskpilot-patch-"));
  try {
    const repo = path.join(dir, "repo");
    const file = path.join(dir, "proposal.diff");
    fs.writeFileSync(file, patch);
    const git = (...args: string[]) => execFileSync("git", args, { encoding: "utf8", timeout: 60_000, stdio: ["ignore", "pipe", "pipe"] });
    git("init", "--quiet", repo);
    git("-C", repo, "config", "core.autocrlf", "false");
    git("-C", repo, "fetch", "--quiet", "--depth", "1", `${PUBLIC_REPO_URL}.git`, baseCommit);
    git("-C", repo, "checkout", "--quiet", "--detach", "FETCH_HEAD");
    git("-C", repo, "apply", "--check", file); // throws with Git's message when the patch does not apply
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
}
