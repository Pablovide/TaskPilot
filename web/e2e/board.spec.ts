import path from "node:path";
import { expect, test, type Page } from "@playwright/test";
import {
  API,
  apiAssign,
  apiBlock,
  apiBoardTitles,
  apiCreateTask,
  apiGetTask,
  apiMove,
  archiveProject,
  as,
  cardLink,
  column,
  createThrowawayProject,
  dragCard,
  expandSection,
  reloadApp,
  kanbanSessions,
  openProjectBoard,
  settleAfterDrag,
  sfx,
  signIn,
  trackTaskWrites,
  type ApiSession,
  type KanbanSessions,
  type ThrowawayProject,
} from "./support";

// UI E2E of the board (task 3.3, F13, ADR 0085) against the running stack. The whole describe runs in a project of its own
// (created through the admin API, ada and grace as members, archived at the end) so tests share no cards with the seeded data;
// every test creates its own cards with unique titles and depends on no other test or on the order.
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
const SCREENS = "../docs/orchestration/done-sync-unassign/screens";
const cardIn = (page: Page, status: Parameters<typeof column>[1], name: string) =>
  column(page, status).locator("li[data-task-id]").filter({ has: cardLink(page, name) });
const statusMessage = (page: Page) => page.getByRole("status");

/** A card in `status` created through the API: Backlog stays, ToDo needs a score, Doing and Review also need an assignee. */
async function seedCard(request: Parameters<typeof apiCreateTask>[0], label: string, status: "Backlog" | "ToDo" | "Doing" | "Review", opts: { blocked?: string } = {}) {
  const t = title(label);
  const created = await apiCreateTask(request, s.admin, project.id, t);
  const id = created.task.id as string;
  let etag = created.etag;
  if (status !== "Backlog") etag = (await apiMove(request, s.admin, id, etag, { to: "ToDo", score: 3 })).etag;
  if (status === "Doing" || status === "Review") {
    etag = (await apiAssign(request, s.admin, id, etag, s.ada.userId, { workingBranch: "feat/e2e" })).etag;
    etag = (await apiMove(request, s.admin, id, etag, { to: "Doing" })).etag;
  }
  if (status === "Review") etag = (await apiMove(request, s.admin, id, etag, { to: "Review" })).etag;
  if (opts.blocked) etag = (await apiBlock(request, s.admin, id, etag, opts.blocked)).etag;
  return { title: t, id, etag };
}

/**
 * Opens the "Move to…" menu of a card. The menu closes on any scroll (it is fixed-positioned), and the click scrolls a card that is
 * below the fold into view, so the card is scrolled to first and the opening is retried until the menu stays open.
 */
async function openMoveMenu(page: Page, name: string | RegExp) {
  const button = page.getByRole("button", { name });
  await button.scrollIntoViewIfNeeded();
  await page.waitForTimeout(250);
  await expect(async () => {
    if (!(await page.getByRole("menu").isVisible())) await button.click();
    await page.waitForTimeout(250);
    await expect(page.getByRole("menu")).toBeVisible();
  }).toPass({ timeout: 10_000 });
  return page.getByRole("menu");
}

async function statusOf(request: Parameters<typeof apiCreateTask>[0], id: string, who: ApiSession = s.admin) {
  return (await apiGetTask(request, who, id)).task.status as string;
}

test.describe("board", () => {
  test.beforeEach(async ({ page }) => {
    await signIn(page);
  });

  test("create a task, then Backlog to ToDo with a score, to Doing with an assignee, to Review and to Done", async ({ page, request }) => {
    const t = title("life");
    await openProjectBoard(page, project.id);
    const writes = trackTaskWrites(page);

    // --- create through the UI: the card is the last of Backlog and receives focus ---
    await page.getByRole("button", { name: "+ New task" }).click();
    const dialog = page.getByRole("dialog", { name: "New task" });
    await expect(dialog).toBeVisible();
    await dialog.getByLabel("Title").fill(t);
    await dialog.getByLabel("Description (optional)").fill("Moved through every column by the E2E.");
    await dialog.getByRole("button", { name: "Create task" }).click();
    await expect(dialog).toBeHidden();
    await expect(column(page, "Backlog").getByRole("link", { name: t, exact: true })).toBeVisible();
    await expect(cardLink(page, t)).toBeFocused();

    // --- Backlog -> ToDo: the score dialog (cancel leaves the card, confirm sends the score) ---
    await dragCard(page, t, { column: "ToDo" });
    const scoreDialog = page.getByRole("dialog", { name: /^Score / });
    await expect(scoreDialog).toBeVisible();
    await settleAfterDrag(page);
    await expect(scoreDialog.getByRole("button", { name: "Move to ToDo" })).toBeDisabled();
    await scoreDialog.getByRole("button", { name: "Cancel" }).click();
    await expect(scoreDialog).toBeHidden();
    await expect(column(page, "Backlog").getByRole("link", { name: t, exact: true })).toBeVisible();
    expect(writes).toHaveLength(0);

    await dragCard(page, t, { column: "ToDo" });
    await expect(scoreDialog).toBeVisible();
    await settleAfterDrag(page);
    await scoreDialog.getByRole("radio", { name: "5", exact: true }).check();
    await scoreDialog.getByRole("button", { name: "Move to ToDo" }).click();
    await expect(column(page, "ToDo").getByRole("link", { name: t, exact: true })).toBeVisible();
    await expect.poll(() => writes.length).toBe(1);
    expect(writes[0].method).toBe("POST");
    expect(writes[0].url).toContain("/moves");
    expect(JSON.parse(writes[0].body ?? "{}")).toMatchObject({ to: "ToDo", score: 5 });

    // --- ToDo -> Doing without an assignee: the assign dialog opens and the move continues after assigning ---
    await dragCard(page, t, { column: "Doing" });
    const assignDialog = page.getByRole("dialog", { name: /^Assign / });
    await expect(assignDialog).toBeVisible();
    await settleAfterDrag(page);
    await assignDialog.getByRole("combobox", { name: "Assignee" }).click();
    await assignDialog.getByRole("option", { name: /Ada/ }).click();
    await assignDialog.getByRole("button", { name: "Assign and move to Doing" }).click();
    await expect(column(page, "Doing").getByRole("link", { name: t, exact: true })).toBeVisible();
    await expect(assignDialog).toBeHidden();

    // --- Doing -> Review -> Done ---
    await dragCard(page, t, { column: "Review" });
    await expect(column(page, "Review").getByRole("link", { name: t, exact: true })).toBeVisible();
    await dragCard(page, t, { column: "Done" });
    await expect(column(page, "Done").getByRole("link", { name: t, exact: true })).toBeVisible();

    // The server agrees, also after a reload; the assignee and score survived the trip.
    // The card is shown in Done optimistically, before the MoveTask response; since 3.4 each write also runs the activity handlers,
    // so the server is polled instead of read once (it was a race: about 1 run in 4 read the board before the commit).
    await expect.poll(async () => (await apiBoardTitles(request, s.admin, project.id)).Done.includes(t)).toBe(true);
    const id = await findId(request, t);
    expect(id).not.toBe("");
    const task = (await apiGetTask(request, s.admin, id)).task;
    expect(task.status).toBe("Done");
    expect(task.score).toBe(5);
    expect(task.assignee).toMatchObject({ kind: "Human", userId: s.ada.userId });
    await reloadApp(page);
    await expect(column(page, "Done").getByRole("link", { name: t, exact: true })).toBeVisible();
    // Done can be reopened (F3): the card is draggable.
    await expect(cardLink(page, t)).toHaveAttribute("aria-roledescription", "sortable task");
  });

  test("an invalid drop (Backlog to Done, Backlog to Doing) sends no request and the card stays", async ({ page, request }) => {
    const card = await seedCard(request, "invalid", "Backlog");
    await openProjectBoard(page, project.id);
    const writes = trackTaskWrites(page);

    await dragCard(page, card.title, { column: "Done" }, { release: false });
    // While dragging, the refused column says why and is marked blocked (token-based state, text for screen readers).
    await expect(column(page, "Done")).toHaveAttribute("data-drop-state", "blocked");
    await expect(column(page, "Done")).toContainText("Not an allowed move");
    await page.mouse.up();
    await expect(page.getByText(/cannot move from Backlog to Done/).first()).toBeAttached();
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toBeVisible();

    await dragCard(page, card.title, { column: "Doing" });
    await page.waitForTimeout(600);
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    expect(writes, "no write request was sent").toEqual([]);
    expect(await statusOf(request, card.id)).toBe("Backlog");
  });

  test("reordering inside a column persists after a reload", async ({ page, request }) => {
    const a = await seedCard(request, "order-a", "Backlog");
    const b = await seedCard(request, "order-b", "Backlog");
    const c = await seedCard(request, "order-c", "Backlog");
    await openProjectBoard(page, project.id);
    const writes = trackTaskWrites(page);
    const order = async () => (await column(page, "Backlog").getByRole("link").allInnerTexts()).filter((x) => [a.title, b.title, c.title].includes(x.trim()));
    // The throwaway board may hold cards of other tests; compare the relative order of these three.
    const relative = (all: string[]) => all.map((x) => x.trim()).filter((x) => [a.title, b.title, c.title].includes(x));

    expect(relative(await order())).toEqual([a.title, b.title, c.title]);
    // The answer, not only the request: a reload while the write is in flight cancels it.
    const saved = page.waitForResponse((r) => r.request().method() === "PATCH" && r.url().includes("/tasks/"));
    await dragCard(page, c.title, { column: "Backlog", before: a.title });
    await expect.poll(async () => relative(await order())).toEqual([c.title, a.title, b.title]);
    expect((await saved).status()).toBe(200);
    expect(writes).toHaveLength(1);
    expect(writes[0].method).toBe("PATCH");
    expect(JSON.parse(writes[0].body ?? "{}")).toHaveProperty("position");

    await reloadApp(page);
    await expect(column(page, "Backlog")).toBeVisible();
    await expect.poll(async () => relative(await order())).toEqual([c.title, a.title, b.title]);
    const api = (await apiBoardTitles(request, s.admin, project.id)).Backlog.filter((x) => [a.title, b.title, c.title].includes(x));
    expect(api).toEqual([c.title, a.title, b.title]);
  });

  test("keyboard drag: focus the card, Space, arrow, Space moves it; Enter opens it", async ({ page, request }) => {
    const card = await seedCard(request, "keyboard", "Doing");
    await seedCard(request, "kbd-neighbour", "Review"); // the target column holds a card (see the fixme below for an empty one)
    const key = (await apiGetTask(request, s.admin, card.id)).task.key as string;
    await openProjectBoard(page, project.id);
    const link = cardLink(page, card.title);
    await link.focus();
    await expect(link).toBeFocused();
    await page.keyboard.press("Space");
    await expect(page.getByText(`Picked up ${key} in Doing.`)).toBeAttached();
    await page.waitForTimeout(200);
    await page.keyboard.press("ArrowRight");
    await expect(page.getByText(/^Moved to Review, position \d+ of \d+\.$/)).toBeAttached();
    await page.keyboard.press("Space");
    await expect(column(page, "Review").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    await expect.poll(() => statusOf(request, card.id)).toBe("Review");
    await expect(cardLink(page, card.title)).toBeFocused();
    // Review 1 #3: the drop announcement names the position the card really has.
    const reviewCards = column(page, "Review").locator("li[data-task-id]");
    const ids = await reviewCards.evaluateAll((els) => els.map((el) => el.getAttribute("data-task-id")));
    await expect(
      page.getByText(`Dropped ${key} in Review, position ${ids.indexOf(card.id) + 1} of ${ids.length}.`),
    ).toBeAttached();

    // Enter is the plain link: it opens the task.
    await page.keyboard.press("Enter");
    await expect(page).toHaveURL(new RegExp(`/projects/${project.id}/tasks/${card.id}$`));
  });

  // FINDING (kbd-empty-column), fixed by the lead (status N10): with the keyboard, ArrowRight/ArrowLeft never moves a card into an EMPTY column;
  // no "Moved to ..." announcement, the card stays where it is, and Space drops it in place. The same drag into a column that
  // holds a card works (test above). Expected by F10: the keyboard drag reaches every column. Evidence: board with one card in
  // Doing and an empty Review, Space, ArrowRight, Space -> still in Doing.
  test("keyboard drag into an empty column moves the card (finding kbd-empty-column)", async ({ page, request }) => {
    // A project of its own: Review must be empty, which the shared describe project cannot guarantee.
    const own = await createThrowawayProject(request, s.admin, [s.ada]);
    const created = await apiCreateTask(request, s.admin, own.id, title("kbd-empty"));
    let etag = (await apiMove(request, s.admin, created.task.id, created.etag, { to: "ToDo", score: 3 })).etag;
    etag = (await apiAssign(request, s.admin, created.task.id, etag, s.ada.userId)).etag;
    await apiMove(request, s.admin, created.task.id, etag, { to: "Doing" });
    const card = { id: created.task.id as string, title: created.task.title as string };
    await openProjectBoard(page, own.id);
    const link = cardLink(page, card.title);
    await link.focus();
    await page.keyboard.press("Space");
    await page.waitForTimeout(200);
    await page.keyboard.press("ArrowRight");
    await page.waitForTimeout(300);
    await page.keyboard.press("Space");
    await expect.poll(() => statusOf(request, card.id)).toBe("Review");
    await expect(page.getByText(`Dropped ${created.task.key} in Review, position 1 of 1.`)).toBeAttached();
    await archiveProject(request, s.admin, own.id);
  });

  // Review 1 #2: a card low in the viewport opens its "Move to..." menu inside the window (it flips above the button).
  test('the "Move to…" menu of a low card stays inside the viewport', async ({ page, request }) => {
    const own = await createThrowawayProject(request, s.admin, [s.ada]);
    const created = await apiCreateTask(request, s.admin, own.id, title("menu-low"));
    await page.setViewportSize({ width: 1440, height: 460 });
    await openProjectBoard(page, own.id);
    const button = page.getByRole("button", { name: `Move ${created.task.key} to…` });
    const buttonBox = await button.boundingBox();
    expect(buttonBox).not.toBeNull();
    await button.click();
    const menu = page.getByRole("menu", { name: `Move ${created.task.key} to` });
    await expect(menu).toBeVisible();
    await expect(menu.getByRole("menuitem", { name: "ToDo" })).toBeFocused();
    const box = await menu.boundingBox();
    expect(box).not.toBeNull();
    expect(box!.y).toBeGreaterThanOrEqual(0);
    expect(box!.y + box!.height).toBeLessThanOrEqual(460);
    // Every item is reachable with the mouse.
    await expect(menu.getByRole("menuitem", { name: /^Done/ })).toBeInViewport();
    await archiveProject(request, s.admin, own.id);
  });

  test("keyboard drag: Escape cancels and a refused column sends nothing", async ({ page, request }) => {
    const card = await seedCard(request, "kbd-cancel", "Backlog");
    await openProjectBoard(page, project.id);
    const writes = trackTaskWrites(page);
    const link = cardLink(page, card.title);
    await link.focus();
    await page.keyboard.press("Space");
    await page.waitForTimeout(200);
    await page.keyboard.press("ArrowRight");
    await page.waitForTimeout(300);
    await page.keyboard.press("Escape");
    await expect(page.getByText(/Move cancelled/).first()).toBeAttached();
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    expect(writes).toEqual([]);
  });

  test('the "Move to…" menu moves a card, and shows refused targets as disabled', async ({ page, request }) => {
    const card = await seedCard(request, "menu", "Backlog");
    await openProjectBoard(page, project.id);
    const writes = trackTaskWrites(page);
    const key = (await apiGetTask(request, s.admin, card.id)).task.key as string;

    const menu = await openMoveMenu(page, `Move ${key} to…`);
    const done = menu.getByRole("menuitem", { name: /^Done/ });
    await expect(done).toHaveAttribute("aria-disabled", "true");
    await expect(done).toContainText("Not an allowed move");
    await done.dispatchEvent("click"); // aria-disabled: Playwright would wait for it to be enabled; the menu also closes on scroll
    await expect(menu).toBeVisible(); // a refused item does nothing but say why (review 1 #7c)
    await expect(page.getByText(`${key} cannot move to Done: Not an allowed move.`)).toBeVisible();
    expect(writes).toEqual([]);

    // Keyboard: the first item (ToDo) has the focus; Enter chooses it and opens the score dialog.
    await expect(menu.getByRole("menuitem", { name: "ToDo" })).toBeFocused();
    await page.keyboard.press("Enter");
    const scoreDialog = page.getByRole("dialog", { name: /^Score / });
    await expect(scoreDialog).toBeVisible();
    await scoreDialog.getByRole("radio", { name: "8", exact: true }).check();
    await scoreDialog.getByRole("button", { name: "Move to ToDo" }).click();
    await expect(column(page, "ToDo").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    await expect.poll(async () => (await apiGetTask(request, s.admin, card.id)).task).toMatchObject({ status: "ToDo", score: 8 });
  });

  test("a blocked card cannot go forward but can go back", async ({ page, request }) => {
    const card = await seedCard(request, "blocked", "Doing", { blocked: "waiting for the vendor" });
    await openProjectBoard(page, project.id);
    const writes = trackTaskWrites(page);
    const key = (await apiGetTask(request, s.admin, card.id)).task.key as string;
    await expect(page.locator("li[data-task-id]").filter({ has: cardLink(page, card.title) })).toContainText("Blocked");

    // The menu: Review (forward) is refused with "Blocked", Backlog (back) is offered.
    const menu = await openMoveMenu(page, `Move ${key} to…`);
    const review = menu.getByRole("menuitem", { name: /^Review/ });
    await expect(review).toHaveAttribute("aria-disabled", "true");
    await expect(review).toContainText("Blocked");
    await expect(menu.getByRole("menuitem", { name: "Backlog" })).not.toHaveAttribute("aria-disabled", "true");
    await page.keyboard.press("Escape");
    await expect(menu).toBeHidden();

    // Dragging forward: the column is marked blocked with the reason, and nothing is sent.
    await dragCard(page, card.title, { column: "Review" }, { release: false });
    await expect(column(page, "Review")).toHaveAttribute("data-drop-state", "blocked");
    await expect(column(page, "Review")).toContainText("Blocked");
    await page.mouse.up();
    await page.waitForTimeout(500);
    await expect(column(page, "Doing").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    expect(writes).toEqual([]);
    expect(await statusOf(request, card.id)).toBe("Doing");

    // Backwards is allowed.
    await dragCard(page, card.title, { column: "Backlog" });
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    await expect.poll(() => statusOf(request, card.id)).toBe("Backlog");
  });

  test("concurrent edit: the card changed through the API first, then dragged in the UI -> rollback, message, fresh board", async ({ page, request }) => {
    const card = await seedCard(request, "concurrent", "Backlog");
    await openProjectBoard(page, project.id);
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toBeVisible();

    // Someone else moves the card (and scores it 3) while this page still shows it in Backlog with the old version.
    await apiMove(request, s.admin, card.id, card.etag, { to: "ToDo", score: 3 });

    await dragCard(page, card.title, { column: "ToDo" });
    const scoreDialog = page.getByRole("dialog", { name: /^Score / });
    await expect(scoreDialog).toBeVisible();
    await settleAfterDrag(page);
    await scoreDialog.getByRole("radio", { name: "13", exact: true }).check();
    await scoreDialog.getByRole("button", { name: "Move to ToDo" }).click();

    await expect(statusMessage(page).filter({ hasText: "This task changed since you opened it. Review the latest version and try again." })).toBeVisible();
    // Fresh board: the card is where the server has it, with the other person's score.
    await expect(column(page, "ToDo").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toHaveCount(0);
    const task = (await apiGetTask(request, s.admin, card.id)).task;
    expect(task.status).toBe("ToDo");
    expect(task.score).toBe(3);
    // And the board accepts the next drag of the same card (fresh version).
    await dragCard(page, card.title, { column: "Backlog" });
    await expect.poll(() => statusOf(request, card.id)).toBe("Backlog");
  });

  test("a member who loses access is sent to /projects with a message", async ({ page, request }) => {
    // The member, the team and the project are created here (nothing shared); the grant is revoked, nothing else is undone.
    const u = sfx();
    const user = { email: `e2e.board.${u}@taskpilot.example`, password: `Passw0rd-${u}-long`, displayName: `E2E Board User ${u}` };
    const created = await request.post(`${API}/admin/users`, { headers: s.admin.headers, data: { ...user, role: "Member" } });
    expect(created.status(), await created.text()).toBe(201);
    const userId = ((await created.json()) as { id: string }).id;
    const own = await createThrowawayProject(request, s.admin, []);
    const added = await request.post(`${API}/teams/${own.teamId}/members`, { headers: s.admin.headers, data: { userId } });
    expect(added.status(), await added.text()).toBe(201);
    const t = title("revoked");
    await apiCreateTask(request, s.admin, own.id, t);

    // Sign in as that member in the same page (a fresh login replaces the admin cookie).
    await page.context().clearCookies();
    await signIn(page, user.email, user.password);
    await openProjectBoard(page, own.id);
    await expect(column(page, "Backlog").getByRole("link", { name: t, exact: true })).toBeVisible();

    const revoke = await request.delete(`${API}/projects/${own.id}/access/${own.teamId}`, { headers: s.admin.headers });
    expect(revoke.status(), await revoke.text()).toBe(204);

    // The next write answers 404 (access is evaluated per request): redirect to /projects with the message.
    const key = own.key;
    await page.getByRole("button", { name: new RegExp(`^Move ${key}-\\d+ to…$`) }).click();
    await expect(page.getByRole("menuitem", { name: "ToDo" })).toBeFocused();
    await page.keyboard.press("Enter");
    const scoreDialog = page.getByRole("dialog", { name: /^Score / });
    await expect(scoreDialog).toBeVisible();
    await scoreDialog.getByRole("radio", { name: "2", exact: true }).check();
    await scoreDialog.getByRole("button", { name: "Move to ToDo" }).click();

    await expect(page).toHaveURL(/\/projects$/);
    // Danger messages go to the role="alert" region of the shared StatusMessage.
    await expect(page.getByRole("alert").filter({ hasText: "This task or project was not found, or you no longer have access to it." })).toBeVisible();
    // The list is the server's after a reload: the project is gone for this member.
    await reloadApp(page);
    await expect(page.getByRole("heading", { level: 1, name: "Projects" })).toBeVisible();
    await expect(page.getByRole("heading", { level: 2, name: own.name })).toHaveCount(0);
    await archiveProject(request, s.admin, own.id);
  });

  test("drag Done card to ToDo", async ({ page, request }) => {
    const card = await seedCard(request, "reopen", "Review");
    await apiMove(request, s.admin, card.id, (await apiGetTask(request, s.admin, card.id)).etag, { to: "Done" });
    await openProjectBoard(page, project.id);
    await dragCard(page, card.title, { column: "ToDo" });
    await expect(column(page, "ToDo").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    await expect.poll(async () => (await apiGetTask(request, s.admin, card.id)).task).toMatchObject({ status: "ToDo", resolvedAt: null, score: 3 });
  });

  test("drag Doing card to Backlog", async ({ page, request }) => {
    const card = await seedCard(request, "back", "Doing");
    await openProjectBoard(page, project.id);
    await dragCard(page, card.title, { column: "Backlog" });
    await expect(column(page, "Backlog").getByRole("link", { name: card.title, exact: true })).toBeVisible();
    await expect.poll(async () => (await apiGetTask(request, s.admin, card.id)).task.status).toBe("Backlog");
  });

  // S2 (ADR 0158): a move into Backlog or ToDo removes the assignee.
  test("dragging an assigned card to ToDo shows Unassigned at once and after reload", async ({ page, request }) => {
    const card = await seedCard(request, "unassign", "Doing");
    await openProjectBoard(page, project.id);
    await expect(cardIn(page, "Doing", card.title)).toContainText("Ada Lovelace");
    // The answer is held back, so what the card shows is the optimistic state.
    let release = () => {};
    const held = new Promise<void>((resolve) => (release = resolve));
    await page.route(`**/api/v1/tasks/${card.id}/moves`, async (route) => {
      await held;
      await route.continue();
    });
    await dragCard(page, card.title, { column: "ToDo" });
    await expect(cardIn(page, "ToDo", card.title)).toHaveAttribute("data-pending", "");
    await expect(cardIn(page, "ToDo", card.title).getByRole("img", { name: "Unassigned" })).toBeVisible();
    release();
    await expect.poll(async () => (await apiGetTask(request, s.admin, card.id)).task).toMatchObject({ status: "ToDo", assignee: null });

    // The detail page agrees without a reload, and so does the board after one.
    await cardLink(page, card.title).click();
    await expect(page.getByRole("complementary", { name: "Task details" }).getByRole("img", { name: "Unassigned" })).toBeVisible();
    await expandSection(page, "Activity");
    const line = page.getByText("unassigned Ada Lovelace (moved to ToDo)");
    await line.scrollIntoViewIfNeeded();
    await expect(line).toBeVisible();
    await page.screenshot({ path: path.resolve(process.cwd(), SCREENS, "timeline-unassigned.png") });
    await page.getByRole("link", { name: "Back to board" }).click();
    await expect(cardIn(page, "ToDo", card.title)).toBeVisible(); // the navigation is over: reload the board, not the task
    await reloadApp(page);
    await expect(cardIn(page, "ToDo", card.title).getByRole("img", { name: "Unassigned" })).toBeVisible();
    await cardLink(page, card.title).scrollIntoViewIfNeeded();
    await page.mouse.move(0, 0);
    await page.screenshot({ path: path.resolve(process.cwd(), SCREENS, "card-unassigned.png") });
  });

  test("a failed move puts the assignee back", async ({ page, request }) => {
    const card = await seedCard(request, "unassign-fail", "Doing");
    await openProjectBoard(page, project.id);
    let release = () => {};
    const held = new Promise<void>((resolve) => (release = resolve));
    await page.route(`**/api/v1/tasks/${card.id}/moves`, async (route) => {
      await held;
      await route.fulfill({ status: 409, contentType: "application/problem+json", json: { title: "Refused by the test.", status: 409, code: "Tasks.InvalidTransition" } });
    });
    await dragCard(page, card.title, { column: "ToDo" });
    await expect(cardIn(page, "ToDo", card.title).getByRole("img", { name: "Unassigned" })).toBeVisible();
    // The board refetch after the failure never answers: only the rollback can bring the assignee back.
    await page.route(`**/api/v1/projects/${project.id}/board`, () => {});
    release();
    await expect(cardIn(page, "Doing", card.title)).toContainText("Ada Lovelace");
    await expect(cardIn(page, "Doing", card.title).getByRole("img", { name: "Unassigned" })).toHaveCount(0);
  });

  test("dragging the unassigned card to Doing opens the assign dialog", async ({ page, request }) => {
    const card = await seedCard(request, "unassign-again", "Doing");
    await openProjectBoard(page, project.id);
    await dragCard(page, card.title, { column: "ToDo" });
    await expect.poll(async () => (await apiGetTask(request, s.admin, card.id)).task).toMatchObject({ status: "ToDo", assignee: null });
    await dragCard(page, card.title, { column: "Doing" });
    const dialog = page.getByRole("dialog", { name: /^Assign / });
    await expect(dialog).toBeVisible();
    await settleAfterDrag(page);
    await dialog.getByRole("combobox", { name: "Assignee" }).click();
    await dialog.getByRole("option", { name: /Grace/ }).click();
    await dialog.getByRole("button", { name: "Assign and move to Doing" }).click();
    await expect.poll(async () => (await apiGetTask(request, s.admin, card.id)).task).toMatchObject({ status: "Doing", assignee: { userId: s.grace.userId } });
  });

  test("score dialog says the assignee will be removed", async ({ page, request }) => {
    const assigned = await seedCard(request, "score-assigned", "Backlog");
    await apiAssign(request, s.admin, assigned.id, assigned.etag, s.ada.userId);
    const free = await seedCard(request, "score-free", "Backlog");
    await openProjectBoard(page, project.id);
    for (const [card, says] of [[assigned, true], [free, false]] as const) {
      const key = (await apiGetTask(request, s.admin, card.id)).task.key as string;
      const menu = await openMoveMenu(page, `Move ${key} to…`);
      await menu.getByRole("menuitem", { name: "ToDo" }).press("Enter");
      const dialog = page.getByRole("dialog", { name: `Score ${key}` });
      await expect(dialog).toBeVisible();
      await expect(dialog.getByText("The assignee will be removed.")).toHaveCount(says ? 1 : 0);
      await dialog.getByRole("button", { name: "Cancel" }).click();
      await expect(dialog).toBeHidden();
    }
  });
});

async function findId(request: Parameters<typeof apiCreateTask>[0], t: string): Promise<string> {
  const res = await request.get(`${API}/projects/${project.id}/board`, { headers: as(s.admin) });
  for (const col of (await res.json()).columns) {
    const hit = col.tasks.find((x: { title: string }) => x.title === t);
    if (hit) return hit.id as string;
  }
  return "";
}
