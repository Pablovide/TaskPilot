import { expect, type APIRequestContext, type Page } from "@playwright/test";

// Defaults match .env.example (dev-only placeholders).
export const ADMIN_EMAIL = process.env.E2E_ADMIN_EMAIL ?? "admin@taskpilot.local";
export const ADMIN_PASSWORD = process.env.E2E_ADMIN_PASSWORD ?? "ChangeMe_Admin!Passw0rd";

export const COLUMNS = ["Backlog", "ToDo", "Doing", "Review", "Done"] as const;
export const PROJECT_NAMES = ["TaskPilot Platform", "Mobile App", "Website Revamp"] as const;

export async function signIn(page: Page) {
  await page.goto("/login");
  await page.getByLabel("Email").fill(ADMIN_EMAIL);
  await page.getByLabel("Password").fill(ADMIN_PASSWORD);
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page).toHaveURL(/\/projects$/);
  await expect(page.getByRole("heading", { level: 1, name: "Projects" })).toBeVisible();
}

export async function openBoard(page: Page, project = "TaskPilot Platform") {
  await page.getByRole("link").filter({ has: page.getByRole("heading", { level: 2, name: project }) }).click();
  await expect(page).toHaveURL(/\/projects\/[^/]+$/);
  await expect(page.getByRole("region", { name: "Backlog" })).toBeVisible();
}

// ---- API-level helpers (api-kanban.spec.ts) ----
// The web app proxies /api/v1 to the Api, so the same baseURL as the browser specs is used.
// Member password: Seed__DemoPassword from the repo .env, passed as E2E_MEMBER_PASSWORD or Seed__DemoPassword.
export const MEMBER_PASSWORD = process.env.E2E_MEMBER_PASSWORD ?? process.env.Seed__DemoPassword ?? "";
export const ADA_EMAIL = "ada@taskpilot.example";
export const GRACE_EMAIL = "grace@taskpilot.example";
export const OUTSIDER_EMAIL = "outsider@taskpilot.example";

export type ApiSession = { token: string; userId: string; headers: { Authorization: string } };

export async function apiLogin(request: APIRequestContext, email: string, password: string): Promise<ApiSession> {
  // The login endpoint is rate limited (429); a worker restart after a failed test logs in again, so wait and retry.
  let res = await request.post("/api/v1/auth/login", { data: { email, password } });
  for (let attempt = 0; res.status() === 429 && attempt < 6; attempt++) {
    const wait = Number(res.headers()["retry-after"]);
    await new Promise((r) => setTimeout(r, (Number.isFinite(wait) && wait > 0 ? wait : 10) * 1000));
    res = await request.post("/api/v1/auth/login", { data: { email, password } });
  }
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
