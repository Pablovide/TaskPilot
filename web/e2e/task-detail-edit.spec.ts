import { expect, test, type Page } from "@playwright/test";
import {
  API,
  apiAssign,
  apiCreateTask,
  apiGetTask,
  apiPatch,
  archiveProject,
  as,
  createThrowawayProject,
  gotoApp,
  reloadApp,
  kanbanSessions,
  sfx,
  signIn,
  type KanbanSessions,
  type ThrowawayProject,
  expandSection,
  sectionToggle,
} from "./support";

// UI E2E of the task detail writes (task 3.3, F13, ADR 0085). Like board.spec.ts it runs in a project of its own (created through
// the admin API, ada and grace as members, archived at the end); every test creates its own task with a unique title.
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

const title = (label: string) => `E2E ${label} ${sfx()}`;
const PRECONDITION = "This task changed since you opened it. Review the latest version and try again.";

async function seed(request: Parameters<typeof apiCreateTask>[0], label: string, description = "Original description.") {
  const created = await apiCreateTask(request, s.admin, project.id, title(label), description);
  return { id: created.task.id as string, key: created.task.key as string, title: created.task.title as string, etag: created.etag };
}

async function openTask(page: Page, id: string, heading: string) {
  await gotoApp(page, `/projects/${project.id}/tasks/${id}`);
  await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
  await expect(page.getByRole("heading", { level: 1, name: heading })).toBeVisible();
}

const descriptionSection = (page: Page) => page.getByRole("region", { name: "Description" });
const metaPanel = (page: Page) => page.getByRole("complementary", { name: "Task details" });

async function addCommentApi(request: Parameters<typeof apiCreateTask>[0], who: typeof s.admin, taskId: string, body: string) {
  const res = await request.post(`${API}/tasks/${taskId}/comments`, { headers: as(who), data: { body } });
  expect(res.status(), await res.text()).toBe(201);
}

test.describe("task detail edit", () => {
  test.beforeEach(async ({ page }) => {
    await signIn(page);
  });

  test("edit the title and the description, Cancel discards, Save persists", async ({ page, request }) => {
    const t = await seed(request, "edit");
    await openTask(page, t.id, t.title);
    const edited = `${t.title} edited`;

    // Cancel (and Escape) discard.
    await descriptionSection(page).getByRole("button", { name: "Edit" }).click();
    await page.getByRole("textbox", { name: "Title" }).fill("discarded title");
    await page.getByRole("button", { name: "Cancel" }).click();
    await expect(page.getByRole("heading", { level: 1, name: t.title })).toBeVisible();
    await descriptionSection(page).getByRole("button", { name: "Edit" }).click();
    await page.getByRole("textbox", { name: "Title" }).fill("discarded again");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("heading", { level: 1, name: t.title })).toBeVisible();

    // An empty title is refused on the client.
    await descriptionSection(page).getByRole("button", { name: "Edit" }).click();
    await page.getByRole("textbox", { name: "Title" }).fill("");
    await page.getByRole("button", { name: "Save" }).click();
    await expect(page.getByText("Title must be 1 to 200 characters.")).toBeVisible();

    await page.getByRole("textbox", { name: "Title" }).fill(edited);
    await page.getByRole("textbox", { name: "Description" }).fill("A new description\nwith two lines.");
    await page.getByRole("button", { name: "Save" }).click();
    await expect(page.getByRole("heading", { level: 1, name: edited })).toBeVisible();
    await expect(descriptionSection(page)).toContainText("A new description");
    await expect(page.getByRole("textbox", { name: "Title" })).toHaveCount(0);
    // Review 1 #8: focus returns to the Edit button after Save.
    await expect(descriptionSection(page).getByRole("button", { name: "Edit" })).toBeFocused();

    const task = (await apiGetTask(request, s.admin, t.id)).task;
    expect(task.title).toBe(edited);
    expect(task.description).toBe("A new description\nwith two lines.");
    await reloadApp(page);
    await expect(page.getByRole("heading", { level: 1, name: edited })).toBeVisible();
  });

  test("412: the task changed through the API first -> message, the user's text kept, the second Save succeeds", async ({ page, request }) => {
    const t = await seed(request, "412");
    await openTask(page, t.id, t.title);
    const mine = `${t.title} mine`;

    await descriptionSection(page).getByRole("button", { name: "Edit" }).click();
    await page.getByRole("textbox", { name: "Title" }).fill(mine);

    // Someone else edits the description while the form is open: the page's ETag is now stale.
    const theirs = await apiPatch(request, s.admin, t.id, t.etag, { description: "Their description." });
    expect(theirs.etag).not.toBe(t.etag);

    await page.getByRole("button", { name: "Save" }).click();
    await expect(page.getByRole("alert").filter({ hasText: PRECONDITION })).toBeVisible();
    // The user's text is still in the form; the server did not take it.
    await expect(page.getByRole("textbox", { name: "Title" })).toHaveValue(mine);
    expect((await apiGetTask(request, s.admin, t.id)).task.title).toBe(t.title);

    // After the refetch the second Save carries the fresh ETag and succeeds (the other person's description is kept).
    await page.getByRole("button", { name: "Save" }).click();
    await expect(page.getByRole("heading", { level: 1, name: mine })).toBeVisible();
    await expect(page.getByRole("textbox", { name: "Title" })).toHaveCount(0);
    const task = (await apiGetTask(request, s.admin, t.id)).task;
    expect(task.title).toBe(mine);
    // FINDING (stale-untouched-field), fixed by the lead (status N10): the untouched description follows the refetched task and is
    // not sent, so the second Save keeps the other person's change instead of writing the opened copy back.
    expect(task.description).toBe("Their description.");
  });

  test("comments: add, reply, edit your own; another member's comment has no Edit", async ({ page, request }) => {
    const t = await seed(request, "comments");
    const theirs = `Ada says ${sfx()}`;
    await addCommentApi(request, s.ada, t.id, theirs);
    await openTask(page, t.id, t.title);
    const mine = `My comment ${sfx()}`;
    const article = (text: string) => page.getByRole("article").filter({ hasText: text });

    // Add.
    const send = page.getByRole("button", { name: "Comment", exact: true });
    await expect(send).toBeDisabled();
    await page.getByRole("textbox", { name: "Write a comment" }).fill(mine);
    await expect(send).toBeEnabled();
    await send.click();
    await expect(article(mine)).toBeVisible();
    await expect(page.getByRole("textbox", { name: "Write a comment" })).toHaveValue("");

    // Another member's comment: no Edit (EditComment is author-only, ADR 0039), but it can be replied to.
    await expect(article(theirs)).toBeVisible();
    await expect(article(theirs).getByRole("button", { name: "Edit" })).toHaveCount(0);
    await expect(article(theirs).getByRole("button", { name: "Reply" })).toBeVisible();
    // Own comment: Edit is there.
    await expect(article(mine).getByRole("button", { name: "Edit" })).toBeVisible();

    // Reply to Ada's comment.
    const reply = `Reply ${sfx()}`;
    await article(theirs).getByRole("button", { name: "Reply" }).click();
    await page.getByRole("textbox", { name: /^Reply to / }).fill(reply);
    await page.getByRole("button", { name: "Send reply" }).click();
    await expect(article(reply)).toBeVisible();
    await expect(page.getByRole("list", { name: /^Replies to / }).getByText(reply)).toBeVisible();
    // Replies are not replied to again (one level), and the reply is the admin's own, so it can be edited.
    await expect(article(reply).getByRole("button", { name: "Reply" })).toHaveCount(0);

    // Edit your own comment: Save is disabled until the text changes.
    const edited = `${mine} (edited)`;
    await article(mine).getByRole("button", { name: "Edit" }).click();
    const box = page.getByRole("textbox", { name: "Edit comment" });
    await expect(box).toHaveValue(mine);
    await expect(page.getByRole("button", { name: "Save", exact: true })).toBeDisabled();
    await box.fill(edited);
    await page.getByRole("button", { name: "Save", exact: true }).click();
    await expect(article(edited)).toBeVisible();
    await expect(page.getByRole("textbox", { name: "Edit comment" })).toHaveCount(0);

    // Persisted, oldest first, with the reply linked.
    await reloadApp(page);
    await expect(article(edited)).toBeVisible();
    await expect(article(reply)).toBeVisible();
    const res = await request.get(`${API}/tasks/${t.id}/comments`, { headers: as(s.admin) });
    const bodies = ((await res.json()).items as { body: string; replyTo: string | null }[]).map((c) => c.body);
    expect(bodies).toEqual(expect.arrayContaining([theirs, edited, reply]));
  });

  test("assign an unassigned task to ada", async ({ page, request }) => {
    const t = await seed(request, "assign");
    await openTask(page, t.id, t.title);
    await expect(metaPanel(page)).toContainText("Unassigned");

    await metaPanel(page).getByRole("button", { name: "Assign", exact: true }).click();
    const dialog = page.getByRole("dialog", { name: `Assign ${t.key}` });
    await expect(dialog).toBeVisible();
    await dialog.getByRole("combobox", { name: "Assignee" }).click();
    await dialog.getByRole("option", { name: /Ada/ }).click();
    await dialog.getByRole("button", { name: "Assign", exact: true }).click();

    await expect(metaPanel(page)).toContainText("Ada");
    await expect(metaPanel(page)).not.toContainText("Unassigned");
    await expect(page.locator('button[type="button"]', { hasText: "Reassign" })).toBeVisible();
    const task = (await apiGetTask(request, s.admin, t.id)).task;
    expect(task.assignee).toMatchObject({ kind: "Human", userId: s.ada.userId });
  });

  // FINDING (assign-dialog-stays-open), fixed by the lead (status N10): after "Assign" succeeds the dialog does not close; it turns into the
  // "Reassign TP-n" form. AssignForm hands onClose to mutate({ onSuccess }), but the cache update that makes the task assigned
  // swaps the form for ReassignForm before the mutate-level callback runs, and that callback is dropped with the unmounted form.
  // Expected: the dialog closes (F10). Evidence: this test fails at toBeHidden with the dialog still open and titled "Reassign ...".
  test("the assign dialog closes after a successful assignment (finding assign-dialog-stays-open)", async ({ page, request }) => {
    const t = await seed(request, "assign-closes");
    await openTask(page, t.id, t.title);
    await metaPanel(page).getByRole("button", { name: "Assign", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await dialog.getByRole("combobox", { name: "Assignee" }).click();
    await dialog.getByRole("option", { name: /Ada/ }).click();
    await dialog.getByRole("button", { name: "Assign", exact: true }).click();
    await expect(dialog).toBeHidden();
  });

  test("reassign from ada to grace with a branch and a note", async ({ page, request }) => {
    const t = await seed(request, "reassign");
    await apiAssign(request, s.admin, t.id, t.etag, s.ada.userId, { workingBranch: "feat/e2e-ada" });
    await openTask(page, t.id, t.title);
    await expect(metaPanel(page)).toContainText("Ada");

    await metaPanel(page).getByRole("button", { name: "Reassign" }).click();
    const dialog = page.getByRole("dialog", { name: `Reassign ${t.key}` });
    await expect(dialog).toBeVisible();
    // The branch is prefilled (the task has none, so the suggested tp-<number>-<slug>); there is no note field (F7).
    await expect(dialog.getByRole("textbox", { name: "Working branch" })).toHaveValue(/^tp-\d+-e2e-reassign-/);
    await dialog.getByRole("combobox", { name: "Assignee" }).click();
    await dialog.getByRole("option", { name: /Grace/ }).click();
    await dialog.getByRole("textbox", { name: "Working branch" }).fill("feat/e2e-grace");
    const submit = dialog.getByRole("button", { name: "Reassign", exact: true });
    await expect(dialog.getByRole("textbox", { name: "Context note" })).toHaveCount(0);
    await submit.click();
    await expect(dialog).toBeHidden();

    await expect(metaPanel(page)).toContainText("Grace");
    await expect(metaPanel(page)).toContainText("feat/e2e-grace");
    const task = (await apiGetTask(request, s.admin, t.id)).task;
    expect(task.assignee).toMatchObject({ kind: "Human", userId: s.grace.userId });
    expect(task.workingBranch).toBe("feat/e2e-grace");
    await expandSection(page, "Task memory");
    await expect(page.getByRole("region", { name: "Reassignment history" })).toContainText("Grace");
  });

  test("block with a reason, then clear the block", async ({ page, request }) => {
    const t = await seed(request, "block");
    await openTask(page, t.id, t.title);

    await page.getByRole("button", { name: "Flag as blocked" }).click();
    const dialog = page.getByRole("dialog", { name: `Flag ${t.key} as blocked` });
    await expect(dialog).toBeVisible();
    const submit = dialog.getByRole("button", { name: "Flag as blocked" });
    await expect(submit).toBeDisabled(); // the reason is mandatory
    await dialog.getByRole("textbox", { name: "Reason" }).fill("Waiting for the staging database.");
    await submit.click();
    await expect(dialog).toBeHidden();

    const banner = page.getByRole("alert").filter({ hasText: "Waiting for the staging database." });
    await expect(banner).toBeVisible();
    await expect(banner).toContainText("Blocked");
    await expect(page.getByRole("button", { name: "Clear block" })).toBeVisible();
    // Review 1 #1: the dialog closes and focus lands on the same control, now "Clear block".
    await expect(dialog).toBeHidden();
    await expect(page.getByRole("button", { name: "Clear block" })).toBeFocused();
    expect((await apiGetTask(request, s.admin, t.id)).task.blocked).toBeTruthy();

    await page.getByRole("button", { name: "Clear block" }).click();
    await expect(banner).toHaveCount(0);
    await expect(page.locator('button[type="button"]', { hasText: "Flag as blocked" })).toBeVisible();
    // Review 1 #1: clearing the block never reopens the "Flag as blocked" dialog.
    await page.waitForTimeout(300);
    await expect(page.getByRole("dialog")).toHaveCount(0);
    expect((await apiGetTask(request, s.admin, t.id)).task.blocked).toBeNull();
  });

  test("assignee picker has no AI Agent option", async ({ page, request }) => {
    const t = await seed(request, "picker");
    await openTask(page, t.id, t.title);
    await metaPanel(page).getByRole("button", { name: "Assign", exact: true }).click();
    const dialog = page.getByRole("dialog", { name: `Assign ${t.key}` });
    await dialog.getByRole("combobox", { name: "Assignee" }).click();
    await expect(dialog.getByRole("option", { name: /Ada/ })).toBeVisible();
    await expect(dialog.getByRole("option", { name: /AI Agent/ })).toHaveCount(0);
    await expect(dialog.getByText(/later iteration/)).toHaveCount(0);
  });

  test("collapsible sections toggle with keyboard and aria-expanded", async ({ page, request }) => {
    const t = await seed(request, "sections");
    await openTask(page, t.id, t.title);
    for (const name of ["Description", "Attachments", "Refinement", "Comments", "Activity", "Links", "Task memory"]) {
      const toggle = sectionToggle(page, name);
      await expect(toggle, name).toHaveAttribute("aria-expanded", "true");
      const content = page.locator(`[id="${await toggle.getAttribute("aria-controls")}"]`);
      await toggle.focus();
      await page.keyboard.press("Enter");
      await expect(toggle, name).toHaveAttribute("aria-expanded", "false");
      await expect(content, name).toBeHidden();
      await expect(content.locator("*"), `${name} content is not rendered`).toHaveCount(0);
      await page.keyboard.press("Space");
      await expect(toggle, name).toHaveAttribute("aria-expanded", "true");
      await expect(content, name).toBeVisible();
    }
  });

  test("collapsed state persists after reload", async ({ page, request }) => {
    const t = await seed(request, "persist");
    await openTask(page, t.id, t.title);
    await sectionToggle(page, "Description").click();
    await expect(sectionToggle(page, "Description")).toHaveAttribute("aria-expanded", "false");
    await reloadApp(page);
    await expect(sectionToggle(page, "Description")).toHaveAttribute("aria-expanded", "false");
    await expect(sectionToggle(page, "Attachments")).toHaveAttribute("aria-expanded", "true");
  });

  test("comment deep link expands Comments", async ({ page, request }) => {
    const t = await seed(request, "deeplink");
    let commentId = "";
    for (let n = 1; n <= 4; n++) {
      const res = await request.post(`${API}/tasks/${t.id}/comments`, { headers: as(s.admin), data: { body: `Deep link comment ${n}` } });
      expect(res.status(), await res.text()).toBe(201);
      commentId ||= (await res.json()).id;
    }
    await openTask(page, t.id, t.title);
    await expect(sectionToggle(page, "Comments")).toContainText("(4)");
    await expect(sectionToggle(page, "Comments")).toHaveAttribute("aria-expanded", "false");
    await expandSection(page, "Activity");
    await page.locator(`a[href="#comment-${commentId}"]`).click();
    await expect(sectionToggle(page, "Comments")).toHaveAttribute("aria-expanded", "true");
    await expect(page.locator(`[id="comment-${commentId}"]`)).toBeInViewport();
  });
});
