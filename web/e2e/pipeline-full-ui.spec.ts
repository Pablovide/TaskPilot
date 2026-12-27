import fs from "node:fs";
import path from "node:path";
import { expect, test, type Page } from "@playwright/test";
import {
  FULL_ENABLED, FULL_SKIP_REASON, STATIC_LINE, apiAssign, apiCreateTask, apiGetTask, apiMove, archiveProject, createThrowawayProject, endAgentRun,
  expandSection, expectPatchApplies, gotoApp, handOverNewTask, kanbanSessions, linkPublicRepository, outboundSkipReason, reloadApp, restoreProvider,
  sfx, signIn, useStubProvider, waitAgentRun, type ApiSession, type Json, type ThrowawayProject,
} from "./support";

// Full pipeline profile in the UI (9b, F7, F8) with the deterministic stub. Opt-in like api-pipeline-full.spec.ts. Screenshots at
// 1440x900 (and the panel at 1280 wide) go to docs/orchestration/full-pipeline/screens.
const SCREENS = "../docs/orchestration/full-pipeline/screens";
const STAGES = ["Planner", "Architect", "Implementer", "Reviewer", "Tester"];

let admin: ApiSession;
let ada: ApiSession;
let project: ThrowawayProject | null = null;
let provider: Json | null = null;
let networkSkip: string | null = null;

test.skip(!FULL_ENABLED, FULL_SKIP_REASON);

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(240_000);
  const request = await playwright.request.newContext({ baseURL });
  ({ admin, ada } = await kanbanSessions(request));
  networkSkip = await outboundSkipReason(request);
  if (!networkSkip) {
    provider = await useStubProvider(request, admin);
    project = await createThrowawayProject(request, admin, [ada]);
    await linkPublicRepository(request, admin, project.id);
  }
  await request.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!project) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, admin, provider);
  await archiveProject(request, admin, project.id);
  await request.dispose();
});

test.beforeEach(async ({ page }) => {
  test.setTimeout(240_000);
  test.skip(networkSkip !== null, networkSkip ?? "");
  await signIn(page);
});

const runPanel = (page: Page) => page.getByRole("region", { name: "Agent run" });
const chips = (page: Page) => runPanel(page).getByRole("list", { name: "Pipeline stages" }).getByRole("listitem");
const chip = (page: Page, stage: string) => chips(page).filter({ hasText: stage });
const openTask = (page: Page, taskId: string) => gotoApp(page, `/projects/${project!.id}/tasks/${taskId}`);

async function expectFiveChips(page: Page) {
  await expect(chips(page)).toHaveCount(5);
  for (const [i, stage] of STAGES.entries()) await expect(chips(page).nth(i)).toContainText(stage);
}

/** Neither the document nor the scrolling `main` of the shell is wider than its box. */
async function expectNoHorizontalScroll(page: Page) {
  const overflow = await page.evaluate(() =>
    [document.documentElement, document.querySelector("main")!].map((e) => e.scrollWidth - e.clientWidth));
  expect(overflow, "horizontal overflow of the document and of main, in px").toEqual([0, 0]);
}

async function screenshot(page: Page, name: string) {
  await page.mouse.move(0, 0);
  const file = path.resolve(process.cwd(), SCREENS, `${name}.png`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  await page.screenshot({ path: file });
}

test("a Full run in progress shows five chips, fits at 1280 and names its stage on the board", async ({ page, request }) => {
  const task = await handOverNewTask(request, admin, project!.id, "pipeline-slow");
  try {
    expect(task.run.profile, "api and worker run with docker-compose.e2e-full.yml").toBe("Full");
    await openTask(page, task.id);
    await expectFiveChips(page);
    await expect(chip(page, "Architect")).toContainText("running", { timeout: 30_000 });
    await expect(chip(page, "Planner")).toContainText("done");
    await expect(chip(page, "Tester")).toContainText("pending");
    await runPanel(page).scrollIntoViewIfNeeded();
    await screenshot(page, "full-run-in-progress");
    await expectNoHorizontalScroll(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await expectFiveChips(page);
    for (const stage of STAGES) await expect(chip(page, stage)).toBeInViewport({ ratio: 1 });
    await expectNoHorizontalScroll(page);
    await screenshot(page, "panel-1280");

    await page.getByRole("link", { name: "Back to board" }).click();
    const card = page.getByRole("region", { name: "Doing", exact: true }).getByRole("listitem").filter({ hasText: task.title });
    await expect(card.getByText("Designing", { exact: true })).toBeVisible();
    // The board does not poll: it is loaded again once the run is at the tester.
    await waitAgentRun(request, admin, task.run.id as string, 60_000, (run) => run.nextStage === "Tester");
    await reloadApp(page);
    await expect(card.getByText("Testing", { exact: true })).toBeVisible();
  } finally {
    await endAgentRun(request, admin, task.run.id as string);
  }
});

test("a tester bounce shows both test loops with the tester's words", async ({ page, request }) => {
  const task = await handOverNewTask(request, admin, project!.id, "pipeline-full-test-bounce");
  expect((await waitAgentRun(request, admin, task.run.id as string)).status).toBe("Succeeded");
  await openTask(page, task.id);
  await expandSection(page, "Agent run"); // a finished run starts collapsed
  const panel = runPanel(page);
  await expectFiveChips(page);
  await expect(panel.getByText(/Review 1\/3 · Test 2\/3 · /)).toBeVisible();
  await expect(chip(page, "Tester")).toContainText("passed · Test 2/3");
  const bounced = panel.locator("details").filter({ hasText: "Tester · bounced" });
  await bounced.locator("summary").click();
  await expect(bounced.getByText("Static validation, no test was executed")).toBeVisible();
  await expect(bounced.getByText("The README edit does not yet include the required reworked greeting text.")).toBeVisible();
  await panel.locator("details").filter({ hasText: "Architect · passed" }).locator("summary").click();
  await expect(panel.getByText("Update the README greeting in place and create the TaskPilot E2E note.")).toBeVisible();
  await panel.scrollIntoViewIfNeeded();
  await screenshot(page, "tester-bounce");
});

test("the proposal shows the design notes and the static line, and its patch applies", async ({ page, request }) => {
  const task = await handOverNewTask(request, admin, project!.id, "pipeline-full-design");
  const run = await waitAgentRun(request, admin, task.run.id as string);
  expect(run.status).toBe("Succeeded");
  await openTask(page, task.id);
  await expandSection(page, "Change proposal");
  const proposal = page.getByRole("region", { name: "Change proposal" });
  const notes = proposal.getByRole("heading", { name: "Design notes", exact: true });
  await expect(notes).toBeVisible();
  await expect(proposal.getByText("Use the existing README greeting and add the fixture note as a separate documentation file.")).toBeVisible();
  await expect(proposal.getByRole("heading", { name: "Validation", exact: true })).toBeVisible();
  await expect(proposal.getByText(STATIC_LINE, { exact: true })).toBeVisible();
  await expect(proposal.getByText("The changed README and fixture note match the requested content and paths.")).toBeVisible();
  await proposal.evaluate((element) => element.scrollIntoView({ block: "start" }));
  await expect(notes).toBeInViewport();
  await expect(proposal.getByText(STATIC_LINE, { exact: true })).toBeInViewport();
  await screenshot(page, "proposal-design-notes");

  const [download] = await Promise.all([page.waitForEvent("download"), proposal.getByRole("button", { name: "Download patch" }).click()]);
  expectPatchApplies(fs.readFileSync((await download.path())!), run.baseCommit as string);
});

test("TestLoopLimit explains itself and the retry button starts a new run", async ({ page, request }) => {
  const task = await handOverNewTask(request, admin, project!.id, "pipeline-full-test-loop");
  expect(await waitAgentRun(request, admin, task.run.id as string)).toMatchObject({ status: "Escalated", escalationKind: "TestLoopLimit" });
  await openTask(page, task.id);
  await expandSection(page, "Agent run");
  const panel = runPanel(page);
  await expect(panel.getByText("Escalated: TestLoopLimit")).toBeVisible();
  await expect(panel.getByText("The tester bounced the change too many times. The task is flagged blocked and stays with the agent.")).toBeVisible();
  await expect(chip(page, "Tester")).toContainText("bounced");
  await screenshot(page, "test-loop-limit");
  const [response] = await Promise.all([
    page.waitForResponse((r) => r.url().endsWith(`/agent-runs/${task.run.id}/retry`) && r.request().method() === "POST"),
    panel.getByRole("button", { name: "Retry", exact: true }).click(),
  ]);
  expect(response.status()).toBe(202);
  const retried = (await response.json()) as Json;
  await expect(panel.getByText(/manual retry/)).toBeVisible();
  // The scenario bounces for ever, so the retry ends in the same way.
  expect(await waitAgentRun(request, admin, retried.id as string)).toMatchObject({ profile: "Full", escalationKind: "TestLoopLimit", testCycles: 3 });
});

test("the timeline shows the unassignment and the repository sync request", async ({ page, request }) => {
  const created = await apiCreateTask(request, admin, project!.id, `Timeline ${sfx()}`);
  const id = created.task.id as string;
  const move = async (to: string, extra: Json = {}) => apiMove(request, admin, id, (await apiGetTask(request, admin, id)).etag, { to, ...extra });
  const assign = async () => apiAssign(request, admin, id, (await apiGetTask(request, admin, id)).etag, ada.userId);
  await move("ToDo", { score: 3 });
  await assign();
  await move("Doing");
  await move("ToDo"); // removes Ada
  await assign();
  for (const to of ["Doing", "Review", "Done"]) await move(to);
  await openTask(page, id);
  await expandSection(page, "Activity");
  const unassigned = page.getByText("unassigned Ada Lovelace (moved to ToDo)");
  const sync = page.getByText(/requested a repository sync/);
  await expect(sync).toBeVisible();
  await unassigned.scrollIntoViewIfNeeded();
  await expect(unassigned).toBeInViewport();
  await expect(sync).toBeInViewport();
  await screenshot(page, "timeline-unassigned-sync");
});
