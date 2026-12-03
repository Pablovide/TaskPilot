import { expect, test, type APIRequestContext, type Page } from "@playwright/test";
import {
  API, archiveProject, createThrowawayProject, apiCreateTask, apiRounds, as, gotoApp, restoreProvider, sharedSession, sfx, signIn, useStubProvider, waitAgentRun,
  type ApiSession, type Json,
} from "./support";

// Analyst refinement UI against the deterministic Ollama stub (task 3.6 R11/R12, ADR 0122). Screenshots 1440x900 (config viewport).
const SCREENS = "../docs/orchestration/analyst-agent/screens";
let admin: ApiSession;
let projectId: string;
let previous: Json | null = null;

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  admin = await sharedSession(request, "admin");
  // DECISION: a throwaway project keeps analyst tasks off the seeded boards other specs count.
  projectId = (await createThrowawayProject(request, admin, [])).id;
  previous = await useStubProvider(request, admin);
  await request.dispose();
});
test.afterAll(async ({ playwright, baseURL }) => {
  if (!admin) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, admin, previous);
  if (projectId) await archiveProject(request, admin, projectId);
  await request.dispose();
});

async function seed(request: APIRequestContext, marker: string) {
  const title = `Analyst UI ${marker} ${sfx()}`;
  const created = await apiCreateTask(request, admin, projectId, title, "Build a payment settings page.");
  return { id: created.task.id as string, title };
}
async function open(page: Page, id: string, title: string) {
  await gotoApp(page, `/projects/${projectId}/tasks/${id}`);
  await expect(page.getByRole("heading", { level: 1, name: title })).toBeVisible();
  await expect(refinement(page)).toBeVisible();
}
const refinement = (page: Page) => page.getByRole("region", { name: "Refinement" });
const askButton = (page: Page) => refinement(page).getByRole("button", { name: /Ask analyst|Asking…/ });
async function screenshot(page: Page, name: string) {
  // The pointer stays over the button it last clicked; move it off so hover styles do not hide the disabled look.
  await page.mouse.move(0, 0);
  await page.screenshot({ path: `${SCREENS}/${name}.png`, fullPage: true });
}

test.describe("analyst refinement UI (R11/R12)", () => {
  test.beforeEach(async ({ page }) => signIn(page));

  test("ask the analyst, see the open question and the disabled reason, answer it in the checklist, watch the re-evaluation", async ({ page, request }) => {
    const task = await seed(request, "[stub:ask1]");
    await open(page, task.id, task.title);
    await expect(refinement(page).getByText("The analyst has not reviewed this task yet.")).toBeVisible();
    await askButton(page).click();
    const question = refinement(page).getByText(/Which acceptance detail should be fixed for refinement round 2\?/).first();
    await expect(question).toBeVisible({ timeout: 60_000 });
    await expect(refinement(page).getByText("Rounds 1/3")).toBeVisible();
    // R11: "Ask analyst" stays visible but disabled, with the C11 reason as its description.
    await expect(askButton(page)).toHaveAttribute("aria-disabled", "true");
    await expect(refinement(page).getByText("Answer the open questions first.")).toBeVisible();
    await screenshot(page, "open-questions");
    await page.getByLabel("Answer to question 1").fill("The settings page must work on mobile.");
    await refinement(page).getByRole("button", { name: "Send answer" }).click();
    await expect(refinement(page).getByText("The analyst is re-evaluating.")).toBeVisible();
  });

  test("two questions answered in the checklist trigger a re-evaluation that promotes the task to ToDo", async ({ page, request }) => {
    // DECISION: expected to fail until the WS5a stub's ask2 detector is fixed (it answers Ready on the first call, see
    // api-analyst.spec.ts and ws5b-report.md). Rejected: editing the stub (WS5a-owned).
    test.fail(true, "WS5a stub: [stub:ask2] answers Ready on the first call (see ws5b-report.md)");
    const task = await seed(request, "[stub:ask2]");
    await open(page, task.id, task.title);
    await askButton(page).click();
    await expect(page.getByLabel("Answer to question 2")).toBeVisible({ timeout: 60_000 });
    await page.getByLabel("Answer to question 1").fill("Stripe and PayPal.");
    await refinement(page).getByRole("button", { name: "Send answer" }).first().click();
    await page.getByLabel("Answer to question 2").fill("USD and EUR.");
    await refinement(page).getByRole("button", { name: "Send answer" }).first().click();
    await expect(refinement(page).getByText("The analyst is re-evaluating.")).toBeVisible();
    await expect(page.getByText(/ready for ToDo with score 5/i).first()).toBeVisible({ timeout: 90_000 });
  });

  test("a ready verdict shows the score and the task promoted to ToDo", async ({ page, request }) => {
    const task = await seed(request, "[stub:ready]");
    await open(page, task.id, task.title);
    await askButton(page).click();
    await expect(page.getByText(/ready for ToDo with score 5/i).first()).toBeVisible({ timeout: 60_000 });
    await expect(page.getByText("ToDo", { exact: true }).first()).toBeVisible();
    // A promoted task is no longer Backlog: the "Ask analyst" control is gone.
    await expect(askButton(page)).toHaveCount(0);
    await screenshot(page, "ready-promoted");
  });

  test("a slow run shows Running and can be cancelled", async ({ page, request }) => {
    const task = await seed(request, "[stub:slow]");
    await open(page, task.id, task.title);
    await askButton(page).click();
    await expect(refinement(page).getByText("Running", { exact: true })).toBeVisible({ timeout: 30_000 });
    await expect(askButton(page)).toHaveAttribute("aria-disabled", "true");
    await screenshot(page, "running");
    await refinement(page).getByRole("button", { name: "Cancel run" }).click();
    await expect(refinement(page).getByText("Cancelled", { exact: true }).first()).toBeVisible({ timeout: 30_000 });
  });

  test("max rounds reached: Ask analyst is disabled with the reason (round list mocked)", async ({ page, request }) => {
    // DECISION: the real max-rounds state cannot be reached on this build (a re-evaluation to NeedsAnotherRound ends Failed in
    // the Worker, see api-analyst.spec.ts), so this UI test takes a real Open round from [stub:ask1] and serves the C14 list as
    // three closed rounds with `reason: Refinement.MaxRoundsReached` through page.route. It checks the rendering of the reason
    // (R11) and captures the screenshot; the API test covers the real path. Rejected: skipping the screen.
    const task = await seed(request, "[stub:ask1]");
    const run = await request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(admin) });
    expect(run.status(), await run.text()).toBe(202);
    expect((await waitAgentRun(request, admin, (await run.json()).id)).status).toBe("Succeeded");
    const real = await apiRounds(request, admin, task.id);
    const base = real.items[0];
    const rounds = [1, 2, 3].map((n) => ({
      ...base,
      id: n === 1 ? base.id : `${base.id.slice(0, -1)}${n}`,
      roundNumber: n,
      outcome: "NeedsAnotherRound",
      evaluationRationale: `One new decision remains for refinement round ${n + 1}.`,
      questions: (base.questions as Json[]).map((q) => ({ ...q, id: `${q.id.slice(0, -1)}${n}`, text: `Which acceptance detail should be fixed for refinement round ${n + 1}?` })),
    }));
    const analyst = { canQueue: false, reason: "Refinement.MaxRoundsReached", activeRunId: null, roundsUsed: 3, maxRounds: 3 };
    await page.route(`**/api/v1/tasks/${task.id}/refinement-rounds`, (route) =>
      route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ items: rounds, analyst }) }));
    await open(page, task.id, task.title);
    await expect(refinement(page).getByText("The maximum number of refinement rounds was reached. A human has to decide.")).toBeVisible({ timeout: 30_000 });
    await expect(askButton(page)).toHaveAttribute("aria-disabled", "true");
    await expect(refinement(page).getByText("Rounds 3/3")).toBeVisible();
    await screenshot(page, "max-rounds");
  });
});
