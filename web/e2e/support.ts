import fs from "node:fs";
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

// Fast sign-in: the login goes through the API (page.request shares the browser cookie jar, so tp_refresh lands in the
// browser context) with the 429 retry of loginRaw, then /projects boots the session from the refresh cookie. Keeps the
// suite under the login rate limit (U9); the form itself is covered by signInViaForm.
export async function signIn(page: Page, email = ADMIN_EMAIL, password = ADMIN_PASSWORD) {
  const res = await loginRaw(page.request, email, password);
  expect(res.status(), `login ${email}`).toBe(200);
  await page.goto("/projects");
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
