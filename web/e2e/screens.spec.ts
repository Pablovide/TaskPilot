import path from "node:path";
import { expect, test } from "@playwright/test";
import {
  API,
  apiAddLink,
  apiAssign,
  apiBlock,
  apiCreateTask,
  apiGetTask,
  apiPatch,
  apiRemoveLink,
  apiUpload,
  as,
  apiMove,
  archiveProject,
  cardLink,
  column,
  createThrowawayProject,
  dragCard,
  gotoApp,
  kanbanSessions,
  makeBuffer,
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

// Attachments, links and timeline screens (task 3.4, A10, ADR 0093): 1440x900 PNGs in docs/orchestration/attachments-activity/screens (or ATTACHMENTS_SCREENSHOT_DIR).
// A project of its own with fixed titles, so a re-run produces the same pictures (apart from dates and the key).
const attachmentsDir = process.env.ATTACHMENTS_SCREENSHOT_DIR
  ? path.resolve(process.env.ATTACHMENTS_SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/attachments-activity/screens");

test.describe("attachments and links screenshots", () => {
  let s: KanbanSessions;
  let project: ThrowawayProject;
  const ids: Record<string, string> = {};
  const MAIN = "Rework the login redirect";

  test.beforeAll(async ({ playwright, baseURL }) => {
    test.setTimeout(150_000);
    const ctx = await playwright.request.newContext({ baseURL });
    s = await kanbanSessions(ctx);
    project = await createThrowawayProject(ctx, s.admin, [s.ada, s.grace]);
    const make = async (title: string, description?: string) => {
      const created = await apiCreateTask(ctx, s.admin, project.id, title, description);
      ids[title] = created.task.id as string;
      return created;
    };
    const main = await make(MAIN, "The redirect works locally but not behind the proxy.");
    await make("Update the session cookie settings");
    await make("Add redirect regression tests");
    await make("Provision the staging proxy");
    await make("Document the redirect rules");
    await make("Fix the proxy header handling");
    await make("Migrate the auth middleware");
    await make("Draft the release notes");

    // The main task: a rich history (create, edit, promote with score, assign, block and unblock, comment, uploads, links, one removed link).
    let etag = (await apiPatch(ctx, s.admin, ids[MAIN], main.etag, { description: "The redirect works locally but not behind the reverse proxy." })).etag;
    etag = (await apiMove(ctx, s.admin, ids[MAIN], etag, { to: "ToDo", score: 5 })).etag;
    etag = (await apiAssign(ctx, s.admin, ids[MAIN], etag, s.ada.userId, { workingBranch: "fix/login-redirect" })).etag;
    etag = (await apiBlock(ctx, s.admin, ids[MAIN], etag, "Waiting for the staging proxy.")).etag;
    const unblock = await ctx.post(`${API}/tasks/${ids[MAIN]}/unblock`, { headers: as(s.admin, { "If-Match": etag }) });
    expect(unblock.status(), await unblock.text()).toBe(200);
    const comment = await ctx.post(`${API}/tasks/${ids[MAIN]}/comments`, { headers: as(s.ada), data: { body: "Repro steps are in the first comment." } });
    expect(comment.status(), await comment.text()).toBe(201);
    const up1 = await apiUpload(ctx, s.ada, ids[MAIN], { name: "redirect-trace.har", mimeType: "application/json", buffer: makeBuffer(245_760, 3) });
    expect(up1.status(), await up1.text()).toBe(201);
    const up2 = await apiUpload(ctx, s.grace, ids[MAIN], { name: "login-error.png", mimeType: "image/png", buffer: makeBuffer(48_213, 5) });
    expect(up2.status(), await up2.text()).toBe(201);
    const links: [string, string][] = [
      ["Update the session cookie settings", "Blocks"],
      ["Add redirect regression tests", "Blocks"],
      ["Provision the staging proxy", "DependsOn"],
      ["Document the redirect rules", "RelatesTo"],
    ];
    for (const [target, type] of links) {
      const res = await apiAddLink(ctx, s.admin, ids[MAIN], ids[target], type);
      expect(res.status(), await res.text()).toBe(201);
    }
    // Incoming links, and one link that was added and removed again (a LinkRemoved line in the timeline).
    expect((await apiAddLink(ctx, s.admin, ids["Fix the proxy header handling"], ids[MAIN], "Blocks")).status()).toBe(201);
    expect((await apiAddLink(ctx, s.admin, ids["Migrate the auth middleware"], ids[MAIN], "DependsOn")).status()).toBe(201);
    const stray = (await (await apiAddLink(ctx, s.admin, ids[MAIN], ids["Draft the release notes"], "RelatesTo")).json()) as { id: string };
    const removed = await apiRemoveLink(ctx, s.admin, ids[MAIN], stray.id, (await apiGetTask(ctx, s.admin, ids[MAIN])).etag);
    expect(removed.status()).toBe(204);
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

  test("task detail with links, attachments and a rich timeline", async ({ page }) => {
    await gotoApp(page, `/projects/${project.id}/tasks/${ids[MAIN]}`);
    await expect(page.getByRole("heading", { level: 1, name: MAIN })).toBeVisible();
    const aside = page.getByRole("complementary", { name: "Task details" });
    await expect(aside.getByRole("list", { name: "Blocks", exact: true }).getByRole("listitem")).toHaveCount(2);
    await expect(aside.getByRole("list", { name: "Blocked by", exact: true })).toBeVisible();
    await expect(aside.getByRole("list", { name: "Depended on by", exact: true })).toBeVisible();
    const files = page.locator("section[aria-labelledby=attachments-heading]");
    await expect(files.getByRole("button", { name: "Download redirect-trace.har" })).toBeVisible();
    await expect(files.getByRole("button", { name: "Download login-error.png" })).toBeVisible();
    // created, edited, promoted, assigned, blocked, unblocked, comment, 2 uploads, 5 links added (4 outgoing + the removed one), 1 removed.
    await expect(page.locator("section").filter({ has: page.getByRole("heading", { level: 2, name: "Activity" }) }).locator("ol > li")).toHaveCount(15);
    // DECISION: the page scrolls inside the app shell, so fullPage would still cut at 900 px; this one shot uses a taller viewport (same 1440 width)
    // to show the links, both attachments and the whole timeline in one picture. Rejected: two shots of the same page.
    await page.setViewportSize({ width: 1440, height: 1500 });
    await expect(files.getByRole("button", { name: "Download login-error.png" })).toBeVisible();
    await page.mouse.move(0, 0);
    await page.screenshot({ path: path.join(attachmentsDir, "task-detail-links-attachments.png") });
  });

  test("link dialog with a search and the keyboard-active option", async ({ page }) => {
    await gotoApp(page, `/projects/${project.id}/tasks/${ids["Draft the release notes"]}`);
    await expect(page.getByRole("heading", { level: 1, name: "Draft the release notes" })).toBeVisible();
    await page.getByRole("button", { name: "+ Link task" }).click();
    const dialog = page.getByRole("dialog", { name: "Link a task" });
    await expect(dialog).toBeVisible();
    const search = dialog.getByRole("combobox", { name: "Search tasks" });
    await search.fill("redirect");
    await expect(dialog.getByRole("listbox", { name: "Matching tasks" }).getByRole("option")).toHaveCount(3);
    await search.press("ArrowDown");
    await search.press("ArrowDown");
    await dialog.getByLabel("Link type").selectOption("Blocks");
    await search.press("Enter");
    await expect(dialog.getByText(/^Selected: /)).toBeVisible();
    await page.mouse.move(0, 0);
    await page.screenshot({ path: path.join(attachmentsDir, "link-dialog.png") });
    await dialog.getByRole("button", { name: "Cancel" }).click();
  });

  test("board with link indicators and Blocked by tags", async ({ page }) => {
    await openProjectBoard(page, project.id);
    const mainCard = column(page, "ToDo").locator("li[data-task-id]").filter({ hasText: MAIN });
    await expect(mainCard.getByText("6 links", { exact: true })).toBeVisible();
    const blocked = column(page, "Backlog").locator("li[data-task-id]").filter({ hasText: "Update the session cookie settings" });
    await expect(blocked.getByText("Blocked by 1", { exact: true })).toBeVisible();
    await page.mouse.move(0, 0);
    await page.screenshot({ path: path.join(attachmentsDir, "board-link-indicators.png") });
  });

  test("attachments section while a file is dragged over it", async ({ page }) => {
    await gotoApp(page, `/projects/${project.id}/tasks/${ids[MAIN]}`);
    const files = page.locator("section[aria-labelledby=attachments-heading]");
    await expect(files.getByRole("button", { name: "Download login-error.png" })).toBeVisible();
    // Plain HTML drag events (A7): dispatch dragenter and dragover with a file in the data transfer, no mouse involved.
    const dataTransfer = await page.evaluateHandle(() => {
      const dt = new DataTransfer();
      dt.items.add(new File(["x"], "notes.txt", { type: "text/plain" }));
      return dt;
    });
    await files.dispatchEvent("dragenter", { dataTransfer });
    await files.dispatchEvent("dragover", { dataTransfer });
    await expect(files).toHaveAttribute("data-dragging", "");
    await expect(files.getByText("Drop the file to upload it")).toBeVisible();
    await files.scrollIntoViewIfNeeded();
    await page.screenshot({ path: path.join(attachmentsDir, "attachments-drop.png") });
    await files.dispatchEvent("dragleave", { dataTransfer });
  });
});
