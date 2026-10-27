import { expect, type Page } from "@playwright/test";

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
