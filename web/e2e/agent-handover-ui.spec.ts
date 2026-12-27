import fs from "node:fs";
import path from "node:path";
import { expect, test, type APIRequestContext, type Locator, type Page } from "@playwright/test";
import {
  API, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, apiAssign, apiCreateTask, apiGetTask, apiMove, archiveProject,
  as, createThrowawayProject, gotoApp, kanbanSessions, outboundSkipReason, reloadApp, repositoryPath, restoreProvider, signIn,
  useStubProvider, waitAgentRun, expandSection, type ApiSession, type Json, type KanbanSessions, type ThrowawayProject,
} from "./support";

// Hand-over UI (P10, C20-C27): dialog 05 agent step, run panel, board chip, proposal and diff, task memory. Screenshots at
// 1440x900 go to docs/orchestration/agent-pipeline/screens/.
//
// WS5b defects D1 (stub enum casing) and D2 (dialog stayed open after the hand-over) are fixed by the lead (status.md).
const SCREENS = "../docs/orchestration/agent-pipeline/screens";

let sessions: KanbanSessions;
let project: ThrowawayProject;
let admin: ApiSession;
let provider: Json | null = null;
let networkSkip: string | null = null;

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  sessions = await kanbanSessions(request);
  admin = sessions.admin;
  networkSkip = await outboundSkipReason(request);
  if (networkSkip) return request.dispose();
  project = await createThrowawayProject(request, admin, [sessions.ada]);
  provider = await useStubProvider(request, admin);
  const linked = await request.post(repositoryPath(project.id), { headers: as(admin), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
  expect(linked.status(), await linked.text()).toBe(201);
  await expect.poll(async () => {
    const response = await request.get(repositoryPath(project.id), { headers: as(admin) });
    return response.ok() ? (await response.json()).syncStatus : "error";
  }, { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");
  await request.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!admin) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, admin, provider);
  if (project?.id) await archiveProject(request, admin, project.id);
  await request.dispose();
});

/** A ToDo task assigned to the administrator (the signed-in user), ready for a hand-over. */
async function seed(request: APIRequestContext, marker: string) {
  const title = `UI [stub:${marker}] ${Date.now()}`;
  const created = await apiCreateTask(request, admin, project.id, title, "Build a payment retry helper.");
  // Assigned after the promotion: a move into ToDo removes the assignee (ADR 0158).
  const moved = await apiMove(request, admin, created.task.id, created.etag, { to: "ToDo", score: 5 });
  const assigned = await apiAssign(request, admin, created.task.id, moved.etag, admin.userId, { workingBranch: "e2e/pipeline", contextNote: "Task context" });
  return { id: created.task.id as string, key: created.task.key as string, title, etag: assigned.etag };
}

/** The API hand-over for the cases that are not about the dialog. */
async function apiHandOver(request: APIRequestContext, task: { id: string; etag: string }) {
  const response = await request.put(`${API}/tasks/${task.id}/assignee`, {
    headers: as(admin, { "If-Match": task.etag }),
    data: { assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", contextNote: "Payment retries must only cover transient errors.", instruction: "Implement the retry helper." },
  });
  expect(response.status(), await response.text()).toBe(202);
  return (await response.json()) as Json;
}

/** Opens dialog 05 on the task page, switches to AI Agent and fills the agent step. */
async function fillAgentStep(page: Page) {
  await page.getByRole("button", { name: "Reassign", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("group", { name: "New assignee" }).getByText("AI Agent", { exact: true }).click();
  await dialog.getByLabel("Instruction for the AI Agent").fill("Implement the retry helper.");
  await dialog.getByLabel("Working branch").fill("e2e/pipeline");
  const submit = dialog.getByRole("button", { name: "Reassign to AI Agent" });
  await expect(submit).toBeEnabled();
  await expect(submit).not.toHaveAttribute("aria-disabled", "true");
  return { dialog, submit };
}

async function screenshot(page: Page, name: string) {
  await page.mouse.move(0, 0);
  const file = path.resolve(process.cwd(), SCREENS, `${name}.png`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  await page.screenshot({ path: file });
}

const runPanel = (page: Page) => page.getByRole("region", { name: "Agent run" });
const chip = (panel: Locator, stage: string) => panel.getByRole("list", { name: "Pipeline stages" }).getByRole("listitem").filter({ hasText: stage });

test.describe("agent hand-over UI (P10, C20-C27)", () => {
  test.beforeEach(async ({ page }) => {
    test.skip(networkSkip !== null, networkSkip ?? "");
    await signIn(page);
  });

  test("dialog 05 hands over to the agent, the chips progress, the board shows the agent chip, and a cancelled run goes back to a human", async ({ page, request }) => {
    test.setTimeout(180_000);
    const task = await seed(request, "pipeline-slow");
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    await expect(page.getByRole("heading", { level: 1, name: task.title })).toBeVisible();

    const { dialog, submit } = await fillAgentStep(page);
    await expect(dialog.getByText("Task memory", { exact: false }).first()).toBeVisible();
    await screenshot(page, "handover-dialog");
    await submit.click();
    await expect(dialog).toBeHidden({ timeout: 15_000 });

    const panel = runPanel(page);
    await expect(panel).toBeVisible({ timeout: 30_000 });
    await expect(panel.getByText("Running", { exact: true })).toBeVisible({ timeout: 30_000 });
    await expect(chip(panel, "Planner")).toContainText("running", { timeout: 30_000 });
    await expect(page.getByText("Cancel the agent run first.")).toBeVisible();
    await expect(page.getByRole("button", { name: "Reassign", exact: true })).toHaveAttribute("aria-disabled", "true");
    await screenshot(page, "run-panel-running");
    // The slow Planner answers after ~8 s: its chip is done and the Implementer runs.
    await expect(chip(panel, "Planner")).toContainText("done", { timeout: 30_000 });
    await expect(chip(panel, "Implementer")).toContainText("running", { timeout: 30_000 });

    await page.getByRole("link", { name: "Back to board" }).click();
    const card = page.getByRole("region", { name: "Doing", exact: true }).getByRole("listitem").filter({ hasText: task.title });
    await expect(card).toBeVisible();
    await expect(card.getByText(/^(Planning|Implementing|Reviewing \d\/3)$/)).toBeVisible({ timeout: 15_000 });
    await screenshot(page, "board-agent-card");

    await page.getByRole("link", { name: task.title, exact: true }).click();
    await panel.getByRole("button", { name: "Cancel run" }).click();
    await expect(panel.getByText("Cancelled", { exact: true }).first()).toBeVisible({ timeout: 60_000 });

    // Agent -> human once no run is active; Ada (the picker hides the current assignee, the agent) takes it back.
    await expect(page.getByRole("button", { name: "Reassign", exact: true })).not.toHaveAttribute("aria-disabled", "true");
    await page.getByRole("button", { name: "Reassign", exact: true }).click();
    const humanDialog = page.getByRole("dialog");
    await humanDialog.getByRole("option", { name: /Ada Lovelace/ }).click();
    await humanDialog.getByLabel("Working branch").fill("e2e/pipeline");
    await humanDialog.getByRole("button", { name: "Reassign", exact: true }).click();
    await expect(humanDialog).toBeHidden();
    await expect.poll(async () => (await apiGetTask(request, admin, task.id)).task.assignee).toMatchObject({ kind: "Human", userId: sessions.ada.userId });
  });

  test("the hand-over dialog closes once the agent run is queued", async ({ page, request }) => {
    test.setTimeout(120_000);
    const task = await seed(request, "pipeline-slow");
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    const { dialog, submit } = await fillAgentStep(page);
    await submit.click();
    try {
      await expect(runPanel(page)).toBeVisible({ timeout: 30_000 });
      await expect(dialog).toBeHidden({ timeout: 10_000 });
    } finally {
      const runs = await request.get(`${API}/tasks/${task.id}/agent-runs`, { headers: as(admin) });
      for (const run of ((await runs.json()).items ?? []) as Json[]) {
        await request.post(`${API}/agent-runs/${run.id}/cancellation`, { headers: as(admin) });
        await waitAgentRun(request, admin, run.id as string, 60_000);
      }
    }
  });

  test("a missing-context run shows its question and its summary in Task memory", async ({ page, request }) => {
    test.setTimeout(120_000);
    const task = await seed(request, "pipeline-missing");
    const run = await apiHandOver(request, task);
    expect((await waitAgentRun(request, admin, run.id as string, 60_000)).status).toBe("Escalated");
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    const panel = runPanel(page);
    // A finished run starts collapsed (F1).
    await expandSection(page, "Agent run");
    await expect(panel.getByText("Escalated", { exact: true })).toBeVisible({ timeout: 30_000 });
    await expect(panel.getByText("Question for a human: Which file holds the greeting text?").first()).toBeVisible();
    const memory = page.getByRole("region", { name: "Task memory" });
    const summaries = memory.getByRole("list", { name: "Summaries, newest first" });
    await expect(summaries.getByRole("listitem").first()).toContainText("Pipeline run escalated (MissingContext)");
    await expect(memory.getByRole("region", { name: "Reassignment history" })).toContainText("Question: Which file holds the greeting text?");
    await memory.scrollIntoViewIfNeeded();
    await screenshot(page, "task-memory");
  });

  test("a successful run shows the proposal and its diff, downloads the patch and adds the summary to Task memory", async ({ page, request }) => {
    test.setTimeout(180_000);
    const task = await seed(request, "pipeline-pass");
    const run = await apiHandOver(request, task);
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    const panel = runPanel(page);
    // Expanded while the run is active, collapsed if it had already finished (F1).
    await expandSection(page, "Agent run");
    await expect(panel.getByText("Succeeded", { exact: true })).toBeVisible({ timeout: 120_000 });
    for (const stage of ["Planner", "Implementer"]) await expect(chip(panel, stage)).toContainText("done");
    await expect(chip(panel, "Reviewer")).toContainText("passed");

    const proposal = page.getByRole("region", { name: "Change proposal" });
    await expect(proposal).toBeVisible();
    const diff = proposal.getByRole("group", { name: `Diff of the proposal for ${task.key}` });
    await expect(diff).toContainText("README");
    await expect(diff).toContainText("Hello TaskPilot!");
    await expect(diff).toContainText("docs/taskpilot-e2e.md");
    // F0: a Minimal proposal keeps its fixed sentence, now in the "Validation" block, and has no design notes.
    await expect(proposal.getByRole("heading", { name: "Validation", exact: true })).toBeVisible();
    await expect(proposal.getByText("Tests not executed", { exact: false })).toBeVisible();
    await expect(proposal.getByRole("heading", { name: "Design notes", exact: true })).toHaveCount(0);
    await proposal.scrollIntoViewIfNeeded();
    await screenshot(page, "proposal-diff");

    const shortId = (run.id as string).replace(/-/g, "").slice(0, 8).toLowerCase();
    const [download] = await Promise.all([page.waitForEvent("download"), proposal.getByRole("button", { name: "Download patch" }).click()]);
    expect(download.suggestedFilename()).toBe(`${task.key}-run-${shortId}.diff`);
    const patch = fs.readFileSync((await download.path())!, "utf8");
    expect(patch).toContain("+Hello TaskPilot!");

    const memory = page.getByRole("region", { name: "Task memory" });
    await expect(memory.getByRole("list", { name: "Summaries, newest first" }).getByRole("listitem").first()).toContainText("Completed");
  });

  test("a run that ends while the page loads still refreshes the task", async ({ page, request }) => {
    test.setTimeout(180_000);
    const task = await seed(request, "pipeline-pass");
    const run = await apiHandOver(request, task);
    expect((await waitAgentRun(request, admin, run.id as string, 120_000)).status).toBe("Succeeded");
    // The page reads the run list just before the run ends, and the run itself just after.
    let lists = 0;
    await page.route(`**/api/v1/tasks/${task.id}/agent-runs*`, async (route) => {
      const response = await route.fetch();
      const body = (await response.json()) as { items: Json[] };
      if (lists++ === 0) body.items = body.items.map((r) => (r.id === run.id ? { ...r, status: "Running" } : r));
      await route.fulfill({ response, json: body });
    });
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    await expandSection(page, "Agent run");
    await expect(runPanel(page).getByText("Succeeded", { exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "Reassign", exact: true })).toBeEnabled();
    expect(lists).toBeGreaterThan(1);
  });

  test("reassign dialog and hand-over dialog have no context note textbox", async ({ page, request }) => {
    const task = await seed(request, "pipeline-slow");
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    await page.getByRole("button", { name: "Reassign", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByLabel("Working branch")).toBeVisible();
    await expect(dialog.getByRole("textbox", { name: /context note/i })).toHaveCount(0);
    await dialog.getByRole("group", { name: "New assignee" }).getByText("AI Agent", { exact: true }).click();
    await expect(dialog.getByLabel("Instruction for the AI Agent")).toBeVisible();
    await expect(dialog.getByRole("textbox", { name: /context note/i })).toHaveCount(0);
  });

  test("retry button on escalated run with instruction", async ({ page, request }) => {
    test.setTimeout(240_000);
    const task = await seed(request, "pipeline-retry-pass");
    const first = await apiHandOver(request, task);
    expect((await waitAgentRun(request, admin, first.id as string, 120_000)).status).toBe("Escalated");
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    await expandSection(page, "Agent run");
    const panel = runPanel(page);
    await expect(panel.getByText("Escalated: Blocked")).toBeVisible();
    await expect(panel.getByText(/^Reason: /)).toBeVisible();
    await expect(panel.getByText(/^Detail: Edit #\d+ \(README\)/)).toBeVisible();
    await panel.getByRole("textbox", { name: "Additional instruction" }).fill("Copy the greeting exactly.");
    const retry = panel.getByRole("button", { name: "Retry", exact: true });
    await expect(retry).not.toHaveAttribute("aria-disabled", "true");
    await retry.click();
    await expect(panel.getByText("Succeeded", { exact: true })).toBeVisible({ timeout: 120_000 });
    await expandSection(page, "Task memory");
    await expect(page.getByRole("region", { name: "Task memory" })).toContainText("Retry instruction: Copy the greeting exactly.");
  });

  test("retry is disabled with its reason once a person moved the agent's task back to ToDo", async ({ page, request }) => {
    test.setTimeout(240_000);
    const task = await seed(request, "pipeline-bad-edit");
    const run = await apiHandOver(request, task);
    expect((await waitAgentRun(request, admin, run.id as string, 120_000)).status).toBe("Escalated");
    await gotoApp(page, `/projects/${project.id}/tasks/${task.id}`);
    await expandSection(page, "Agent run");
    const retry = runPanel(page).getByRole("button", { name: "Retry", exact: true });
    await expect(retry).not.toHaveAttribute("aria-disabled", "true");

    await apiMove(request, admin, task.id, (await apiGetTask(request, admin, task.id)).etag, { to: "ToDo" });
    await reloadApp(page);
    await expandSection(page, "Agent run");
    await expect(retry).toHaveAttribute("aria-disabled", "true");
    await expect(retry).toHaveAccessibleDescription("The task is no longer assigned to the AI Agent.");
    await expect(page.getByRole("complementary", { name: "Task details" }).getByRole("img", { name: "Unassigned" })).toBeVisible();
  });
});
