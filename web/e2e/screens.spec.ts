import path from "node:path";
import { expect, test } from "@playwright/test";
import {
  apiAssign,
  apiBlock,
  apiCreateTask,
  apiMove,
  archiveProject,
  cardLink,
  column,
  createThrowawayProject,
  dragCard,
  gotoApp,
  kanbanSessions,
  openBoard,
  openProjectBoard,
  settleAfterDrag,
  signIn,
  type KanbanSessions,
  type ThrowawayProject,
} from "./support";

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
  // The board is writable since 3.3: New task is enabled, Settings (06 is not built) is not, the drag hint is back.
  await expect(page.getByRole("button", { name: "+ New task" })).toBeEnabled();
  await expect(page.getByRole("button", { name: "Settings" })).toBeDisabled();
  await expect(page.getByText(/Drag & drop/)).toBeVisible();
  await page.screenshot({ path: path.join(dir, "board.png") });

  await page.getByRole("link", { name: "Implement rate limiting on public endpoints" }).click();
  await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
  await page.screenshot({ path: path.join(dir, "task-detail.png"), fullPage: true });
});

// Kanban frontend screens (task 3.3, F13): 1440x900 PNGs in docs/orchestration/kanban-frontend/screens (or KANBAN_SCREENSHOT_DIR).
// The data is a project of its own with fixed card titles, so a re-run produces the same pictures (apart from dates and the key).
const kanbanDir = process.env.KANBAN_SCREENSHOT_DIR
  ? path.resolve(process.env.KANBAN_SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/kanban-frontend/screens");

type Seed = { score?: number; assignee?: { userId: string }; blocked?: string; description?: string };

test.describe("kanban screenshots", () => {
  let s: KanbanSessions;
  let project: ThrowawayProject;
  const ids: Record<string, string> = {};

  test.beforeAll(async ({ playwright, baseURL }) => {
    test.setTimeout(150_000);
    const ctx = await playwright.request.newContext({ baseURL });
    s = await kanbanSessions(ctx);
    project = await createThrowawayProject(ctx, s.admin, [s.ada, s.grace]);
    const make = async (title: string, status: "Backlog" | "ToDo" | "Doing" | "Review" | "Done", opts: Seed = {}) => {
      const created = await apiCreateTask(ctx, s.admin, project.id, title, opts.description);
      const id = created.task.id as string;
      let etag = created.etag;
      if (status !== "Backlog") etag = (await apiMove(ctx, s.admin, id, etag, { to: "ToDo", score: opts.score ?? 3 })).etag;
      if (opts.assignee) etag = (await apiAssign(ctx, s.admin, id, etag, opts.assignee.userId)).etag;
      if (status === "Doing" || status === "Review" || status === "Done") etag = (await apiMove(ctx, s.admin, id, etag, { to: "Doing" })).etag;
      if (status === "Review" || status === "Done") etag = (await apiMove(ctx, s.admin, id, etag, { to: "Review" })).etag;
      if (status === "Done") etag = (await apiMove(ctx, s.admin, id, etag, { to: "Done" })).etag;
      if (opts.blocked) await apiBlock(ctx, s.admin, id, etag, opts.blocked);
      ids[title] = id;
    };
    await make("Draft the onboarding email sequence", "Backlog", { description: "Three emails over the first week: welcome, first project, invite the team." });
    await make("Investigate slow board loading", "Backlog");
    await make("Add CSV export to the activity log", "Backlog");
    await make("Design the empty states", "ToDo", { score: 2, assignee: s.ada });
    await make("Migrate the settings page to the new form components", "ToDo", { score: 5 });
    await make("Implement rate limiting on login", "Doing", { score: 8, assignee: s.grace });
    await make("Fix the avatar upload crash", "Doing", { score: 3, assignee: s.ada, blocked: "Waiting for the storage bucket to be provisioned." });
    await make("Review the notification copy", "Review", { score: 2, assignee: s.grace });
    await make("Set up the CI cache", "Done", { score: 3, assignee: s.ada });
    await ctx.dispose();
  });

  test.afterAll(async ({ playwright, baseURL }) => {
    const ctx = await playwright.request.newContext({ baseURL });
    await archiveProject(ctx, s.admin, project.id);
    await ctx.dispose();
  });

  test.beforeEach(async ({ page }) => {
    await signIn(page);
  });

  test("board idle", async ({ page }) => {
    await openProjectBoard(page, project.id);
    await expect(cardLink(page, "Set up the CI cache")).toBeVisible();
    await expect(page.getByText(/Drag & drop/)).toBeVisible();
    await page.mouse.move(0, 0);
    await page.screenshot({ path: path.join(kanbanDir, "board-idle.png") });
  });

  test("board mid-drag and score dialog", async ({ page }) => {
    await openProjectBoard(page, project.id);
    // Mid-drag: a Backlog card held over ToDo; Doing, Review and Done are marked as not droppable with their reason.
    await dragCard(page, "Investigate slow board loading", { column: "ToDo" }, { release: false });
    await expect(column(page, "Doing")).toHaveAttribute("data-drop-state", "blocked");
    await expect(column(page, "ToDo")).toHaveAttribute("data-drop-state", "valid");
    // Review 1 #4: the valid target under the pointer is visibly highlighted (focus border, not the transparent idle border).
    await expect(column(page, "ToDo")).not.toHaveCSS("border-top-color", "rgba(0, 0, 0, 0)");
    await page.screenshot({ path: path.join(kanbanDir, "board-drag.png") });
    await page.mouse.up();

    const dialog = page.getByRole("dialog", { name: /^Score / });
    await expect(dialog).toBeVisible();
    await settleAfterDrag(page);
    await dialog.getByRole("radio", { name: "5", exact: true }).check();
    await expect(dialog.getByRole("button", { name: "Move to ToDo" })).toBeEnabled();
    await page.screenshot({ path: path.join(kanbanDir, "score-dialog.png") });
    await dialog.getByRole("button", { name: "Cancel" }).click(); // nothing is moved: the board stays as seeded
    await expect(dialog).toBeHidden();
  });

  test("new task dialog", async ({ page }) => {
    await openProjectBoard(page, project.id);
    await page.getByRole("button", { name: "+ New task" }).click();
    const dialog = page.getByRole("dialog", { name: "New task" });
    await expect(dialog).toBeVisible();
    await dialog.getByLabel("Title").fill("Write the release notes for 0.3");
    await dialog.getByLabel("Description (optional)").fill("Highlights: drag and drop board, task editing, assignment.");
    await page.screenshot({ path: path.join(kanbanDir, "new-task-dialog.png") });
    await dialog.getByRole("button", { name: "Cancel" }).click();
    await expect(dialog).toBeHidden();
  });

  test("task detail in edit mode", async ({ page }) => {
    await gotoApp(page, `/projects/${project.id}/tasks/${ids["Migrate the settings page to the new form components"]}`);
    await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
    await page.getByRole("region", { name: "Description" }).getByRole("button", { name: "Edit" }).click();
    await page.getByRole("textbox", { name: "Title" }).fill("Migrate the settings page to the shared form components");
    await page.getByRole("textbox", { name: "Description" }).fill("Replace the hand-rolled inputs with Input, Select and Textarea; keep the validation messages.");
    await expect(page.getByRole("button", { name: "Save" })).toBeVisible();
    await page.screenshot({ path: path.join(kanbanDir, "task-detail-edit.png"), fullPage: true });
  });

  test("reassign dialog", async ({ page }) => {
    await gotoApp(page, `/projects/${project.id}/tasks/${ids["Implement rate limiting on login"]}`);
    await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
    await page.getByRole("complementary", { name: "Task details" }).getByRole("button", { name: "Reassign" }).click();
    const dialog = page.getByRole("dialog", { name: /^Reassign / });
    await expect(dialog).toBeVisible();
    await dialog.getByRole("combobox", { name: "Assignee" }).click();
    await dialog.getByRole("option", { name: /Ada/ }).click();
    await dialog.getByRole("textbox", { name: "Working branch" }).fill("feat/login-rate-limit");
    await dialog.getByRole("textbox", { name: "Context note" }).fill("Grace is out until Monday. The limiter middleware is done, the tests still need writing.");
    await expect(dialog.getByRole("button", { name: "Reassign", exact: true })).toBeEnabled();
    await page.screenshot({ path: path.join(kanbanDir, "reassign-dialog.png") });
    await dialog.getByRole("button", { name: "Cancel" }).click();
  });

  test("blocked task", async ({ page }) => {
    await gotoApp(page, `/projects/${project.id}/tasks/${ids["Fix the avatar upload crash"]}`);
    await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
    await expect(page.getByRole("alert").filter({ hasText: "Waiting for the storage bucket" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Clear block" })).toBeVisible();
    await page.screenshot({ path: path.join(kanbanDir, "task-blocked.png"), fullPage: true });
  });
});
