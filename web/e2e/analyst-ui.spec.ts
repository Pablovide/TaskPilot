import { expect, test } from "@playwright/test";
import { API, apiCreateTask, as, findProjectId, gotoApp, sharedSession, signIn, sfx, type ApiSession } from "./support";

const PROVIDER = `${API}/admin/ai-provider`;
const CONFIG = { kind: "Ollama", endpoint: "http://llm-stub:11434", model: "stub-model", maxTokensPerRun: 20_000 };
let admin: ApiSession;
let projectId: string;
let previous: Record<string, unknown> | null = null;

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  admin = await sharedSession(request, "admin");
  projectId = await findProjectId(request, admin, "TaskPilot Platform");
  const got = await request.get(PROVIDER, { headers: as(admin) });
  if (got.ok()) previous = await got.json();
  const put = await request.put(PROVIDER, { headers: as(admin), data: CONFIG });
  expect([200, 201]).toContain(put.status());
  await request.dispose();
});
test.afterAll(async ({ playwright, baseURL }) => {
  if (!admin || !previous) return;
  const request = await playwright.request.newContext({ baseURL });
  const { kind, endpoint, model, maxTokensPerRun } = previous;
  await request.put(PROVIDER, { headers: as(admin), data: { kind, endpoint, model, maxTokensPerRun } });
  await request.dispose();
});

async function seed(request: Parameters<typeof apiCreateTask>[0], marker: string) {
  const title = `Analyst UI ${marker} ${sfx()}`;
  const created = await apiCreateTask(request, admin, projectId, title, "Build a payment settings page.");
  return { id: created.task.id as string, title };
}
async function open(page: Parameters<typeof gotoApp>[0], id: string, title: string) {
  await gotoApp(page, `/projects/${projectId}/tasks/${id}`);
  await expect(page.getByRole("heading", { level: 1, name: title })).toBeVisible();
  await expect(page.getByRole("region", { name: "Refinement" })).toBeVisible();
}
async function screenshot(page: Parameters<typeof gotoApp>[0], name: string) {
  await page.screenshot({ path: `../docs/orchestration/analyst-agent/screens/${name}.png`, fullPage: true });
}

test.describe("analyst refinement UI (R11/R12)", () => {
  test.beforeEach(async ({ page }) => signIn(page));

  test("ask, show an open question, answer it and watch re-evaluation", async ({ page, request }) => {
    const task = await seed(request, "[stub:ask1]");
    await open(page, task.id, task.title);
    await page.getByRole("button", { name: "Ask analyst" }).click();
    await expect(page.getByText(/Which acceptance detail should be fixed/).first()).toBeVisible({ timeout: 60_000 });
    await screenshot(page, "open-questions");
    const question1 = page.getByLabel("Answer to question 1");
    await question1.fill("The settings page must work on mobile.");
    await page.getByRole("button", { name: "Send answer" }).click();
    await expect(page.getByText("The analyst is re-evaluating.")).toBeVisible();
    await expect(page.getByText(/Which acceptance detail should be fixed/).first()).toBeVisible({ timeout: 90_000 });
  });

  test("show a ready score and promoted ToDo task", async ({ page, request }) => {
    const task = await seed(request, "[stub:ready]");
    await open(page, task.id, task.title);
    await page.getByRole("button", { name: "Ask analyst" }).click();
    await expect(page.getByText(/ready for ToDo with score 5/i)).toBeVisible({ timeout: 60_000 });
    await expect(page.getByRole("heading", { level: 1, name: task.title })).toBeVisible();
    await expect(page.getByText("ToDo", { exact: true }).first()).toBeVisible();
    await screenshot(page, "ready-promoted");
  });

  test("show a running state and let the user cancel a slow run", async ({ page, request }) => {
    const task = await seed(request, "[stub:slow]");
    await open(page, task.id, task.title);
    await page.getByRole("button", { name: "Ask analyst" }).click();
    await expect(page.getByText("Running", { exact: true })).toBeVisible({ timeout: 30_000 });
    await screenshot(page, "running");
    await page.getByRole("button", { name: "Cancel run" }).click();
    await expect(page.getByRole("region", { name: "Refinement" }).getByText("Cancelled", { exact: true }).first()).toBeVisible({ timeout: 30_000 });
  });

  test("disable queueing with the max rounds reason", async ({ page, request }) => {
    const task = await seed(request, "[stub:maxrounds]");
    const response = await request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(admin) });
    expect(response.status(), await response.text()).toBe(202);
    let activeRun = (await response.json()).id as string;
    for (let roundNumber = 1; roundNumber <= 3; roundNumber++) {
      await expect.poll(async () => {
        const run = await request.get(`${API}/agent-runs/${activeRun}`, { headers: as(admin) });
        return (await run.json()).status;
      }, { timeout: 90_000 }).toBe("Succeeded");
      const listed = await request.get(`${API}/tasks/${task.id}/refinement-rounds`, { headers: as(admin) });
      const round = ((await listed.json()).items as { id: string; questions: { id: string; answerCommentId?: string | null }[] }[])[0];
      const question = round.questions.find((item) => !item.answerCommentId);
      if (!question) break;
      const answered = await request.post(`${API}/refinement-rounds/${round.id}/questions/${question.id}/answer`, {
        headers: as(admin), data: { body: `Decision for round ${roundNumber}.` },
      });
      expect(answered.status(), await answered.text()).toBe(200);
      const result = await answered.json();
      if (!result.reevaluationQueued) break;
      activeRun = result.run.id as string;
    }
    await open(page, task.id, task.title);
    await expect(page.getByText("The maximum number of refinement rounds was reached. A human has to decide.")).toBeVisible({ timeout: 90_000 });
    await expect(page.getByRole("button", { name: "Ask analyst" })).toHaveAttribute("aria-disabled", "true");
    await screenshot(page, "max-rounds");
  });
});
