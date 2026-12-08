import fs from "node:fs/promises";
import { expect, test, type Page } from "@playwright/test";
import {
  API,
  MAX_ATTACHMENT_BYTES,
  apiCreateTask,
  archiveProject,
  as,
  column,
  createThrowawayProject,
  gotoApp,
  kanbanSessions,
  makeBuffer,
  openProjectBoard,
  sfx,
  signIn,
  type KanbanSessions,
  type ThrowawayProject,
} from "./support";

// UI E2E of attachments, links and the timeline (task 3.4, A7/A8/A10, ADR 0093). Like board.spec.ts it works in a project of its own
// (created through the admin API, archived at the end) and every test creates its own tasks with unique titles.
let s: KanbanSessions;
let project: ThrowawayProject;

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(150_000);
  const ctx = await playwright.request.newContext({ baseURL });
  s = await kanbanSessions(ctx);
  project = await createThrowawayProject(ctx, s.admin, [s.ada, s.grace]);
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

const title = (label: string) => `E2E ${label} ${sfx()}`;

async function seed(request: Parameters<typeof apiCreateTask>[0], label: string) {
  const created = await apiCreateTask(request, s.admin, project.id, title(label));
  return { id: created.task.id as string, key: created.task.key as string, title: created.task.title as string };
}

async function openTask(page: Page, t: { id: string; title: string }) {
  await gotoApp(page, `/projects/${project.id}/tasks/${t.id}`);
  await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: t.title })).toBeVisible();
}

const meta = (page: Page) => page.getByRole("complementary", { name: "Task details" });
const attachments = (page: Page) => page.getByRole("region", { name: "Attachments", exact: true });
const timeline = (page: Page) => page.locator("section").filter({ has: page.getByRole("heading", { level: 2, name: "Activity" }) }).locator("ol > li");

/** The sentence lines of the timeline, newest first, with the actor name and the relative time stripped to the sentence. */
async function timelineTexts(page: Page) {
  return (await timeline(page).allInnerTexts()).map((t) => t.replace(/\s+/g, " ").trim());
}

test("upload through the file input: final row, download with the right file name, bytes through a real download", async ({ page, request }) => {
  const t = await seed(request, "upload");
  await openTask(page, t);
  await expect(attachments(page).getByText("No attachments")).toBeVisible();

  const name = "résumé 2026.txt";
  const bytes = makeBuffer(2048);
  await page.getByLabel("Attachment file").setInputFiles({ name, mimeType: "text/plain", buffer: bytes });
  // The progress bar is too brief to wait for on a 2 KB file; the final state is the contract: status message, then the row.
  await expect(page.getByText(`Uploaded ${name}`, { exact: true })).toBeVisible();
  const row = attachments(page).getByRole("listitem").filter({ hasText: name });
  await expect(row).toBeVisible();
  await expect(row).toContainText("2 KB");
  await expect(attachments(page).getByText("No attachments")).toHaveCount(0);

  const downloadPromise = page.waitForEvent("download");
  await page.getByRole("button", { name: `Download ${name}` }).click();
  const download = await downloadPromise;
  expect(download.suggestedFilename()).toBe(name);
  const path = await download.path();
  expect(path).toBeTruthy();
  expect(Buffer.compare(await fs.readFile(path), bytes)).toBe(0);

  // The timeline got the line.
  await expect(timeline(page).first()).toContainText(`uploaded ${name} (2 KB)`);
});

test("client-side refusals: over 10 MiB and empty files are refused without a request", async ({ page, request }) => {
  const t = await seed(request, "refusal");
  await openTask(page, t);
  const uploads: string[] = [];
  page.on("request", (r) => {
    if (r.method() === "POST" && r.url().includes("/attachments")) uploads.push(r.url());
  });

  await page.getByLabel("Attachment file").setInputFiles({ name: "big.bin", mimeType: "application/octet-stream", buffer: makeBuffer(MAX_ATTACHMENT_BYTES + 1) });
  await expect(page.getByText("big.bin: The attachment exceeds the maximum allowed size of 10485760 bytes.")).toBeVisible();
  await page.getByLabel("Attachment file").setInputFiles({ name: "empty.txt", mimeType: "text/plain", buffer: Buffer.alloc(0) });
  await expect(page.getByText("empty.txt: The attachment is empty. Choose a file with content.")).toBeVisible();
  await expect(attachments(page).getByText("No attachments")).toBeVisible();
  expect(uploads).toEqual([]);
});

test("link two tasks with the keyboard only, see both directions, the board indicators, remove the link, timeline order", async ({ page, request }) => {
  const a = await seed(request, "blocker");
  const b = await seed(request, "blocked");

  // ---- add the link from A (A blocks B) with the keyboard only ----
  await openTask(page, a);
  await expect(meta(page).getByText("No linked tasks")).toBeVisible();
  const open = page.getByRole("button", { name: "+ Link task" });
  await open.focus();
  await page.keyboard.press("Enter");
  const dialog = page.getByRole("dialog", { name: "Link a task" });
  await expect(dialog).toBeVisible();

  const search = dialog.getByRole("combobox", { name: "Search tasks" });
  // Review 1 R1-06: the dialog opens with focus in the search, so typing starts searching.
  await expect(search).toBeFocused();
  await page.keyboard.type(b.title);
  const listbox = dialog.getByRole("listbox", { name: "Matching tasks" });
  await expect(listbox.getByRole("option")).toHaveCount(1);
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press("Enter");
  await expect(dialog.getByText(`Selected: ${b.key} ${b.title}`)).toBeVisible();
  // Enter selected the option; it did not submit the dialog.
  await expect(dialog).toBeVisible();

  const type = dialog.getByLabel("Link type");
  await type.focus();
  await page.keyboard.press("ArrowDown"); // Relates to -> Blocks
  await expect(type).toHaveValue("Blocks");
  const add = dialog.getByRole("button", { name: "Add link" });
  await expect(add).toBeEnabled();
  await add.focus();
  await page.keyboard.press("Enter");
  await expect(dialog).toBeHidden();
  await expect(page.getByText(`Linked ${b.key} (blocks)`, { exact: true })).toBeVisible();

  // Source side: the "Blocks" group with the target.
  const blocks = meta(page).getByRole("list", { name: "Blocks", exact: true });
  await expect(blocks.getByRole("link", { name: b.key })).toBeVisible();
  await expect(blocks).toContainText(b.title);
  await expect(blocks).toContainText("Backlog");

  // Target side: "Blocked by" with the source, no remove button there.
  await page.getByRole("link", { name: b.key }).click();
  await expect(page.getByRole("heading", { level: 1, name: b.title })).toBeVisible();
  const blockedBy = meta(page).getByRole("list", { name: "Blocked by", exact: true });
  await expect(blockedBy.getByRole("link", { name: a.key })).toBeVisible();
  await expect(blockedBy).toContainText(a.title);
  await expect(meta(page).getByRole("button", { name: /^Remove link to/ })).toHaveCount(0);

  // ---- the board: indicator on both cards, "Blocked by 1" on the target only ----
  await openProjectBoard(page, project.id);
  const cardA = column(page, "Backlog").locator("li[data-task-id]").filter({ hasText: a.title });
  const cardB = column(page, "Backlog").locator("li[data-task-id]").filter({ hasText: b.title });
  await expect(cardA.getByText("1 link", { exact: true })).toBeVisible();
  await expect(cardB.getByText("1 link", { exact: true })).toBeVisible();
  await expect(cardB.getByText("Blocked by 1", { exact: true })).toBeVisible();
  await expect(cardA.getByText(/^Blocked by/)).toHaveCount(0);

  // ---- remove the link from A, with the confirmation ----
  await cardA.getByRole("link", { name: a.title, exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name: a.title })).toBeVisible();
  await meta(page).getByRole("button", { name: `Remove link to ${b.key} (blocks)` }).click();
  const confirm = page.getByRole("dialog", { name: "Remove link" });
  await expect(confirm).toBeVisible();
  await expect(confirm).toContainText(`${a.key} blocks ${b.key}`);
  await confirm.getByRole("button", { name: "Remove link" }).click();
  await expect(confirm).toBeHidden();
  await expect(page.getByText(`Removed the link to ${b.key}`, { exact: true })).toBeVisible();
  await expect(meta(page).getByText("No linked tasks")).toBeVisible();

  // ---- the indicators and the tag are gone ----
  await openProjectBoard(page, project.id);
  await expect(cardA).toBeVisible();
  await expect(cardB).toBeVisible();
  await expect(column(page, "Backlog").getByText(/^\d+ links?$/)).toHaveCount(0);
  await expect(column(page, "Backlog").getByText(/^Blocked by/)).toHaveCount(0);

  // ---- the timeline of A, newest first: removed, linked, created ----
  await cardA.getByRole("link", { name: a.title, exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name: a.title })).toBeVisible();
  await expect(timeline(page)).toHaveCount(3);
  const lines = await timelineTexts(page);
  expect(lines[0]).toContain(`removed the link to ${b.key} (blocks)`);
  expect(lines[1]).toContain(`linked ${b.key} (blocks)`);
  expect(lines[2]).toContain(`created ${a.key}`);
  // The target's timeline has no line of its own for the link written on the source.
  const bLines = await (async () => {
    await page.goto(`/projects/${project.id}/tasks/${b.id}`);
    await expect(page.getByRole("heading", { level: 1, name: b.title })).toBeVisible();
    await expect(timeline(page)).toHaveCount(1);
    return timelineTexts(page);
  })();
  expect(bLines[0]).toContain(`created ${b.key}`);
});

test("an incoming link of a task the user created is listed as read-only and the API agrees", async ({ page, request }) => {
  const a = await seed(request, "src");
  const b = await seed(request, "dst");
  const res = await request.post(`${API}/tasks/${a.id}/links`, { headers: as(s.admin), data: { targetTaskId: b.id, linkType: "DependsOn" } });
  expect(res.status(), await res.text()).toBe(201);
  await openTask(page, b);
  const depended = meta(page).getByRole("list", { name: "Depended on by", exact: true });
  await expect(depended.getByRole("link", { name: a.key })).toBeVisible();
  await expect(meta(page).getByText("Links from other tasks are removed on the task that created them.")).toBeVisible();
});

test("remove attachment with confirmation", async ({ page, request }) => {
  const t = await seed(request, "remove-file");
  await openTask(page, t);
  await page.getByLabel("Attachment file").setInputFiles({ name: "obsolete.txt", mimeType: "text/plain", buffer: makeBuffer(64) });
  const row = attachments(page).getByRole("listitem").filter({ hasText: "obsolete.txt" });
  await expect(row).toBeVisible();
  // F2: attachments live in the main column, not in the side panel.
  await expect(meta(page).getByRole("region", { name: "Attachments" })).toHaveCount(0);

  const remove = page.getByRole("button", { name: "Remove obsolete.txt" });
  await remove.click();
  const dialog = page.getByRole("dialog", { name: "Remove attachment" });
  await expect(dialog).toContainText("obsolete.txt");
  await dialog.getByRole("button", { name: "Cancel" }).click();
  await expect(row).toBeVisible();

  await remove.click();
  await dialog.getByRole("button", { name: "Remove attachment" }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText("Removed obsolete.txt", { exact: true })).toBeVisible();
  await expect(attachments(page).getByText("No attachments")).toBeVisible();
  await expect(timeline(page).first()).toContainText("removed the attachment obsolete.txt");
});
