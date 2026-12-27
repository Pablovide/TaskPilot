import path from "node:path";
import { expect, test, type APIRequestContext, type Locator, type Page } from "@playwright/test";
import {
  API, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, apiCreateTask, apiGetTask, apiMove, archiveProject, as, column, createThrowawayProject,
  expandSection, gotoApp, kanbanSessions, outboundSkipReason, repositoryPath, restoreProvider, signIn, useStubProvider, waitAgentRun,
  type ApiSession, type Json, type ThrowawayProject,
} from "./support";

// Fixed app shell (S5): inside the (app) layout the document never scrolls, only the content region does, and the side navigation
// stays in place. The defect needs `position: absolute` content (sr-only text) far down the page, so the task has a real proposal
// diff: a long page alone passes also on the code before the fix. Uses the stub provider and a repository sync (suite group 1).
const SCREENS = "../docs/orchestration/done-sync-unassign/screens";
const VIEWPORTS = [
  { width: 1440, height: 900 },
  { width: 1280, height: 800 },
] as const;

let admin: ApiSession;
let project: ThrowawayProject;
let taskId = "";
let provider: Json | null = null;
let networkSkip: string | null = null;

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(300_000);
  const request = await playwright.request.newContext({ baseURL });
  const sessions = await kanbanSessions(request);
  admin = sessions.admin;
  project = await createThrowawayProject(request, admin, [sessions.ada, sessions.grace]);
  networkSkip = await outboundSkipReason(request);
  if (!networkSkip) {
    provider = await useStubProvider(request, admin);
    taskId = await seedTaskWithProposal(request);
  }
  // More cards than a column can show, in the column that has no other card.
  for (let i = 1; i <= 14; i++) await apiCreateTask(request, admin, project.id, `E2E long column ${i}`);
  await request.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!admin) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, admin, provider);
  if (project) await archiveProject(request, admin, project.id);
  await request.dispose();
});

/** A task in Review with a succeeded pipeline run (its proposal has a diff) and twelve comments. */
async function seedTaskWithProposal(request: APIRequestContext) {
  const linked = await request.post(repositoryPath(project.id), { headers: as(admin), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
  expect(linked.status(), await linked.text()).toBe(201);
  await expect.poll(async () => {
    const res = await request.get(repositoryPath(project.id), { headers: as(admin) });
    return res.ok() ? (await res.json()).syncStatus : "error";
  }, { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");

  const created = await apiCreateTask(request, admin, project.id, `Long detail [stub:pipeline-pass] ${Date.now()}`, "A task with a long page.");
  const id = created.task.id as string;
  const { etag } = await apiMove(request, admin, id, created.etag, { to: "ToDo", score: 5 });
  const handover = await request.put(`${API}/tasks/${id}/assignee`, {
    headers: as(admin, { "If-Match": etag }),
    data: { assignee: { kind: "Agent" }, workingBranch: "e2e/shell", instruction: "Implement the greeting." },
  });
  expect(handover.status(), await handover.text()).toBe(202);
  expect((await waitAgentRun(request, admin, ((await handover.json()) as Json).id as string, 120_000)).status).toBe("Succeeded");
  // The hand-back moves the task right after the run ends.
  await expect.poll(async () => (await apiGetTask(request, admin, id)).task.status).toBe("Review");
  for (let i = 1; i <= 12; i++) {
    const comment = await request.post(`${API}/tasks/${id}/comments`, { headers: as(admin), data: { body: `Comment ${i}.\n\nSecond paragraph.` } });
    expect(comment.status(), await comment.text()).toBe(201);
  }
  return id;
}

const content = (page: Page) => page.getByRole("main");
const sidebar = (page: Page) => page.locator("aside").filter({ has: page.getByRole("navigation", { name: "Main" }) });

/** Scrolls the document AND the given region as far as they go, then checks that only the region moved. */
async function expectOnlyRegionScrolls(page: Page, region: Locator) {
  await page.evaluate(() => window.scrollTo(0, 1_000_000));
  const regionTop = await region.evaluate((el) => {
    el.scrollTop = el.scrollHeight;
    return el.scrollTop;
  });
  expect(regionTop, "the content region scrolls").toBeGreaterThan(0);
  await expectShellInPlace(page);
}

async function expectShellInPlace(page: Page) {
  const shell = await page.evaluate(() => {
    const root = document.scrollingElement!;
    return { scrollTop: root.scrollTop, scrollHeight: root.scrollHeight, scrollWidth: root.scrollWidth };
  });
  const viewport = page.viewportSize()!;
  expect(shell, "the document is one viewport and does not scroll").toEqual({
    scrollTop: 0, scrollHeight: viewport.height, scrollWidth: viewport.width,
  });
  expect(await sidebar(page).boundingBox()).toMatchObject({ x: 0, y: 0, height: viewport.height });
  await expect(sidebar(page).getByRole("link", { name: "Admin", exact: true })).toBeInViewport({ ratio: 1 });
  await expect(sidebar(page).getByRole("button").last()).toBeInViewport({ ratio: 1 });
}

/** DECISION: the list answer is padded in the browser, so the page is long on any stack and no users are left behind. */
async function padList(page: Page, url: RegExp, key: string) {
  await page.route(url, async (route) => {
    const response = await route.fetch();
    const body = (await response.json()) as Json;
    const items = body.items as Json[];
    const padded = Array.from({ length: 40 }, (_, i) => ({ ...items[i % items.length], [key]: `padding-${i}` }));
    await route.fulfill({ response, json: { ...body, items: padded, nextCursor: null } });
  });
}

async function openLongTask(page: Page) {
  await gotoApp(page, `/projects/${project.id}/tasks/${taskId}`);
  for (const title of ["Agent run", "Change proposal", "Task memory", "Comments", "Activity"]) await expandSection(page, title);
  await expect(page.getByRole("region", { name: "Change proposal" }).getByRole("table").first()).toBeVisible();
}

for (const viewport of VIEWPORTS) {
  test.describe(`fixed shell at ${viewport.width}x${viewport.height}`, () => {
    test.use({ viewport });
    test.beforeEach(async ({ page }) => {
      await signIn(page);
    });

    test("task detail with an expanded diff and long lists", async ({ page }) => {
      test.skip(networkSkip !== null, networkSkip ?? "");
      await openLongTask(page);
      await expectOnlyRegionScrolls(page, content(page));
      if (viewport.width === 1440) await page.screenshot({ path: path.resolve(process.cwd(), SCREENS, "task-detail-scrolled.png") });
    });

    test("an activity link brings its comment into view", async ({ page }) => {
      test.skip(networkSkip !== null, networkSkip ?? "");
      await openLongTask(page);
      // Newest first: the last link belongs to the oldest comment, far above the timeline.
      const link = page.getByRole("region", { name: "Activity", exact: true }).locator('a[href^="#comment-"]').last();
      const target = page.locator((await link.getAttribute("href"))!);
      await link.scrollIntoViewIfNeeded();
      await expect(target).not.toBeInViewport();
      await link.click();
      await expect(target).toBeInViewport({ ratio: 1 });
      await expectShellInPlace(page);
    });

    test("keyboard focus on an off-screen control scrolls the content region", async ({ page }) => {
      test.skip(networkSkip !== null, networkSkip ?? "");
      await openLongTask(page);
      const toggle = page.getByRole("region", { name: "Activity", exact: true }).getByRole("heading", { level: 2 }).getByRole("button");
      await content(page).evaluate((el) => el.scrollTo(0, 0)); // expanding the sections scrolled down to the last one
      await expect(toggle).not.toBeInViewport();
      await toggle.blur(); // the click that expanded the section left the focus on it
      await toggle.focus();
      await expect(toggle).toBeInViewport({ ratio: 1 });
      await expectShellInPlace(page);
    });

    test("board with a long column", async ({ page }) => {
      await gotoApp(page, `/projects/${project.id}`);
      await expect(column(page, "Backlog").locator("li[data-task-id]")).toHaveCount(14);
      await expectOnlyRegionScrolls(page, column(page, "Backlog"));
      expect(await content(page).evaluate((el) => el.scrollHeight - el.clientHeight), "the board fits the content region").toBe(0);
    });

    test("project settings with a long member list", async ({ page }) => {
      await padList(page, new RegExp(`/projects/${project.id}/members`), "id");
      await gotoApp(page, `/projects/${project.id}/settings`);
      await expect(page.getByRole("heading", { level: 2, name: /repository/i }).first()).toBeAttached();
      await expect(content(page).getByText("Ada Lovelace").nth(5)).toBeAttached();
      await expectOnlyRegionScrolls(page, content(page));
    });

    test("admin with a long user list", async ({ page }) => {
      await padList(page, /\/admin\/users/, "id");
      await gotoApp(page, "/admin");
      await expect(content(page).getByRole("row")).toHaveCount(41);
      await expectOnlyRegionScrolls(page, content(page));
    });
  });
}
