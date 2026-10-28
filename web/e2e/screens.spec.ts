import path from "node:path";
import { expect, test } from "@playwright/test";
import { openBoard, signIn } from "./support";

// Review artifacts (ADR 0064): one PNG per screen at 1440x900. The default resolves from the repo root.
const dir = process.env.SCREENSHOT_DIR
  ? path.resolve(process.env.SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/walking-skeleton/screens");

test("screenshots: login, projects, board, task detail", async ({ page }) => {
  await page.goto("/login");
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  await page.screenshot({ path: path.join(dir, "login.png") });

  await signIn(page);
  await expect(page.getByRole("heading", { level: 2, name: "TaskPilot Platform" })).toBeVisible();
  await page.screenshot({ path: path.join(dir, "projects.png") });

  await openBoard(page);
  await expect(page.getByRole("heading", { level: 3 }).first()).toBeVisible();
  await page.screenshot({ path: path.join(dir, "board.png") });

  await page.getByRole("link", { name: "Implement rate limiting on public endpoints" }).click();
  await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
  await page.screenshot({ path: path.join(dir, "task-detail.png"), fullPage: true });
});
