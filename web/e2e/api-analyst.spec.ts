import { expect, test, type APIRequestContext } from "@playwright/test";
import { API, as, findProjectId, MEMBER_PASSWORD, sharedSession, type ApiSession, type Json } from "./support";

const PROVIDER = `${API}/admin/ai-provider`;
const MODEL = "stub-model";
const config = { kind: "Ollama", endpoint: "http://llm-stub:11434", model: MODEL, maxTokensPerRun: 20_000 };
const unique = () => `analyst e2e ${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;

type AnalystFixture = { task: Json; round?: Json; run?: Json };
let admin: ApiSession;
let outsider: ApiSession;
let projectId: string;
let originalProvider: Json | null = null;

async function makeTask(request: APIRequestContext, marker: string) {
  const res = await request.post(`${API}/projects/${projectId}/tasks`, {
    headers: as(admin), data: { title: `${unique()} ${marker}`, description: "Build a payment settings page." },
  });
  expect(res.status(), await res.text()).toBe(201);
  return (await res.json()) as Json;
}
async function queue(request: APIRequestContext, taskId: string) {
  return request.post(`${API}/tasks/${taskId}/analyst-runs`, { headers: as(admin) });
}
async function waitRun(request: APIRequestContext, runId: string, timeout = 90_000) {
  const until = Date.now() + timeout;
  while (Date.now() < until) {
    const res = await request.get(`${API}/agent-runs/${runId}`, { headers: as(admin) });
    expect(res.status(), await res.text()).toBe(200);
    const run = (await res.json()) as Json;
    if (["Succeeded", "Failed", "Escalated", "Cancelled"].includes(run.status)) return run;
    await new Promise((resolve) => setTimeout(resolve, 750));
  }
  throw new Error(`run ${runId} did not finish within ${timeout} ms`);
}
async function fixture(request: APIRequestContext, marker: string): Promise<AnalystFixture> {
  const task = await makeTask(request, marker);
  const queued = await queue(request, task.id);
  expect(queued.status(), await queued.text()).toBe(202);
  const run = (await queued.json()) as Json;
  return { task, run: await waitRun(request, run.id) };
}
async function problem(res: Awaited<ReturnType<typeof queue>>, status: number, code: string) {
  expect(res.status(), await res.text()).toBe(status);
  expect(((await res.json()) as Json).code).toBe(code);
}

test.describe("analyst API against deterministic Ollama stub (R12)", () => {
  test.beforeAll(async ({ playwright, baseURL }) => {
    const request = await playwright.request.newContext({ baseURL });
    admin = await sharedSession(request, "admin");
      outsider = await sharedSession(request, "outsider");
    projectId = await findProjectId(request, admin, "TaskPilot Platform");
    const previous = await request.get(PROVIDER, { headers: as(admin) });
    if (previous.ok()) originalProvider = (await previous.json()) as Json;
    const configured = await request.put(PROVIDER, { headers: as(admin), data: config });
    expect([200, 201], await configured.text()).toContain(configured.status());
    await request.dispose();
  });
  test.afterAll(async ({ playwright, baseURL }) => {
    if (!admin) return;
    const request = await playwright.request.newContext({ baseURL });
    if (originalProvider) {
      const { kind, endpoint, model, maxTokensPerRun } = originalProvider;
      await request.put(PROVIDER, { headers: as(admin), data: { kind, endpoint, model, maxTokensPerRun } });
    }
    await request.dispose();
  });

  test("ask2 opens agent comments and rationale, answers both questions, re-evaluates and promotes with score 5", async ({ request }) => {
    const task = await makeTask(request, "[stub:ask2]");
    const accepted = await queue(request, task.id);
    expect(accepted.status(), await accepted.text()).toBe(202);
    const first = (await accepted.json()) as Json;
    const opened = await waitRun(request, first.id);
    expect(opened.status).toBe("Succeeded");
    const listed = await request.get(`${API}/tasks/${task.id}/refinement-rounds`, { headers: as(admin) });
    expect(listed.status()).toBe(200);
    const round = (await listed.json() as Json).items[0] as Json;
    expect(round).toMatchObject({ outcome: "Open", proposedScore: 5, rationale: expect.any(String), questions: expect.arrayContaining([expect.objectContaining({ text: expect.stringContaining("payment providers") })]) });
    const commentsRes = await request.get(`${API}/tasks/${task.id}/comments`, { headers: as(admin) });
    expect(commentsRes.status()).toBe(200);
    const comments = (await commentsRes.json() as Json).items as Json[];
    expect(comments.some((c) => c.author?.kind === "Agent" && String(c.body).startsWith("Analyst (round 1): proposed score 5."))).toBeTruthy();
    for (const [i, answer] of ["Stripe and PayPal.", "USD and EUR."].entries()) {
      const q = round.questions[i] as Json;
      const result = await request.post(`${API}/refinement-rounds/${round.id}/questions/${q.id}/answer`, { headers: as(admin), data: { body: answer } });
      expect(result.status(), await result.text()).toBe(200);
      if (i === 0) expect((await result.json()).reevaluationQueued).toBe(false);
      else {
        const body = (await result.json()) as Json;
        expect(body).toMatchObject({ reevaluationQueued: true, run: { status: "Queued" } });
        const finished = await waitRun(request, body.run.id);
        expect(finished.status).toBe("Succeeded");
      }
    }
    const final = await request.get(`${API}/refinement-rounds/${round.id}`, { headers: as(admin) });
    expect((await final.json()) as Json).toMatchObject({ outcome: "Ready", proposedScore: 5, confirmedScore: 5 });
    const taskRes = await request.get(`${API}/tasks/${task.id}`, { headers: as(admin) });
    expect((await taskRes.json()) as Json).toMatchObject({ status: "ToDo", score: 5 });
    const score = await request.put(`${API}/refinement-rounds/${round.id}/confirmed-score`, { headers: as(admin), data: { score: 8 } });
    await problem(score, 409, "Refinement.AlreadyPromoted");
    const activityRes = await request.get(`${API}/tasks/${task.id}/activity?limit=200`, { headers: as(admin) });
    const types = ((await activityRes.json()) as Json).items.map((item: Json) => item.type);
    expect(types).toEqual(expect.arrayContaining(["AgentRunQueued", "AgentRunStarted", "AgentRunFinished", "RefinementEvaluated"]));
  });

  test("invalid JSON exhausts three structured attempts and escalates with all usage recorded", async ({ request }) => {
    const { run } = await fixture(request, "[stub:garbage]");
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "Blocked", reason: "The model output was invalid after 3 attempts.", tokenUsage: { total: 480 } });
  });

  test("a running slow call records cancellation before becoming Cancelled and stays active meanwhile", async ({ request }) => {
    const task = await makeTask(request, "[stub:slow]");
    const accepted = await queue(request, task.id);
    expect(accepted.status()).toBe(202);
    const queued = (await accepted.json()) as Json;
    let active: Json | undefined;
    const until = Date.now() + 15_000;
    while (Date.now() < until) {
      const res = await request.get(`${API}/agent-runs/${queued.id}`, { headers: as(admin) });
      active = (await res.json()) as Json;
      if (active.status === "Running") break;
      await new Promise((resolve) => setTimeout(resolve, 250));
    }
    expect(active?.status).toBe("Running");
    const cancel = await request.post(`${API}/agent-runs/${queued.id}/cancellation`, { headers: as(admin) });
    expect(cancel.status()).toBe(202);
    expect(((await cancel.json()) as Json)).toMatchObject({ status: "Running", cancellationRequestedAt: expect.any(String) });
    await problem(await queue(request, task.id), 409, "Agents.RunAlreadyActive");
    expect((await waitRun(request, queued.id)).status).toBe("Cancelled");
  });

  test("a second queue while active answers RunAlreadyActive", async ({ request }) => {
    const task = await makeTask(request, "[stub:slow]");
    const first = await queue(request, task.id);
    expect(first.status()).toBe(202);
    await problem(await queue(request, task.id), 409, "Agents.RunAlreadyActive");
    const run = (await first.json()) as Json;
    await request.post(`${API}/agent-runs/${run.id}/cancellation`, { headers: as(admin) });
    await waitRun(request, run.id);
  });

  test("outsider receives 404 for all eight project-scoped analyst operations", async ({ request }) => {
    test.skip(!MEMBER_PASSWORD, "the seeded outsider needs E2E_MEMBER_PASSWORD or Seed__DemoPassword");
    const task = await makeTask(request, "[stub:ready]");
    const queued = await queue(request, task.id);
    const run = (await queued.json()) as Json;
    await waitRun(request, run.id);
    const rounds = await request.get(`${API}/tasks/${task.id}/refinement-rounds`, { headers: as(admin) });
    const roundId = ((await rounds.json()) as Json).items[0].id as string;
    const round = await request.get(`${API}/refinement-rounds/${roundId}`, { headers: as(admin) });
    const questionId = ((await round.json()) as Json).questions[0]?.id ?? "00000000-0000-0000-0000-000000000001";
    const calls = [
      request.get(`${API}/tasks/${task.id}/refinement-rounds`, { headers: as(outsider) }),
      request.get(`${API}/refinement-rounds/${roundId}`, { headers: as(outsider) }),
      request.post(`${API}/refinement-rounds/${roundId}/questions/${questionId}/answer`, { headers: as(outsider), data: { body: "x" } }),
      request.put(`${API}/refinement-rounds/${roundId}/confirmed-score`, { headers: as(outsider), data: { score: 5 } }),
      request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(outsider) }),
      request.get(`${API}/tasks/${task.id}/agent-runs`, { headers: as(outsider) }),
      request.get(`${API}/agent-runs/${run.id}`, { headers: as(outsider) }),
      request.post(`${API}/agent-runs/${run.id}/cancellation`, { headers: as(outsider) }),
    ];
    for (const result of await Promise.all(calls)) expect(result.status(), await result.text()).toBe(404);
  });
});
