import { expect, test, type APIRequestContext } from "@playwright/test";
import {
  AI_PROVIDER_PATH, API, CC_AUTH_MESSAGE, CC_BUDGET_MESSAGE, CC_VERSION_MESSAGE, MEMBER_PASSWORD, PUBLIC_REPO_URL, STUB_PROVIDER,
  SYNC_TIMEOUT_MS, apiActivity, apiAssign, apiCreateTask, apiGetTask, apiMove, apiRounds, archiveProject, as, claudeProvider,
  createThrowawayAdmin, createThrowawayProject, deactivateUser, fakeClaudeToken, outboundSkipReason, putAiProvider,
  repositoryPath, restoreOllamaProvider, sharedSession, waitAgentRun,
  type ApiSession, type Json, type ThrowawayAdmin,
} from "./support";

// API E2E of the Claude Code CLI provider (contract C10) against the e2e stack, where `claude` is the fake CLI (ADR 0153).
// The provider is an installation-wide singleton: serial mode, and the previous Ollama configuration is put back at the end.

let admin: ApiSession;
let tester: ThrowawayAdmin; // its own TestAiProvider rate limit window (3 calls, limit 5 per minute)
let previous: Json | null = null;
const credential = fakeClaudeToken();
const projects: string[] = [];

async function configure(request: APIRequestContext, extra: Json = {}) {
  return putAiProvider(request, admin, claudeProvider({ apiKey: credential, ...extra }));
}

async function runTest(request: APIRequestContext) {
  const res = await request.post(`${AI_PROVIDER_PATH}/test`, { headers: tester.session.headers, timeout: 90_000 });
  const text = await res.text();
  expect(res.status(), text).toBe(200);
  expect(text).not.toContain(credential);
  return JSON.parse(text) as Json;
}

async function project(request: APIRequestContext, members: ApiSession[]) {
  const created = await createThrowawayProject(request, admin, members);
  projects.push(created.id);
  return created;
}

/** The run's AgentRunFinished entry carries the CLI's model, the run's tokens and the cost the CLI reported. */
async function expectCliActivity(request: APIRequestContext, s: ApiSession, taskId: string, runs: Json[]) {
  const finished = ((await apiActivity(request, s, taskId)) as unknown as Json[]).filter((e) => e.type === "AgentRunFinished").reverse();
  expect(finished).toHaveLength(runs.length);
  for (const [i, entry] of finished.entries()) {
    const usage = runs[i].tokenUsage as Json;
    expect(usage.input).toBeGreaterThan(0);
    expect(usage.output).toBeGreaterThan(0);
    expect(entry.model).toBe("sonnet");
    expect(entry.tokenUsage).toMatchObject({ input: usage.input, output: usage.output, total: usage.total });
    // The fake CLI prices a call at 3 USD / 15 USD per million input / output tokens.
    expect(entry.estimatedCostUsd).toBeCloseTo((usage.input * 3 + usage.output * 15) / 1_000_000, 6);
  }
}

test.describe("Claude Code CLI provider API", () => {
  test.describe.configure({ mode: "serial" });

  test.beforeAll(async ({ playwright, baseURL }) => {
    const request = await playwright.request.newContext({ baseURL });
    try {
      admin = await sharedSession(request, "admin");
      const got = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
      previous = got.ok() ? ((await got.json()) as Json) : null;
      tester = await createThrowawayAdmin(request, admin, "E2E CC Tester");
    } finally {
      await request.dispose();
    }
  });

  test.afterAll(async ({ playwright, baseURL }) => {
    if (!admin) return;
    const request = await playwright.request.newContext({ baseURL });
    try {
      const s = await sharedSession(request, "admin");
      await restoreOllamaProvider(request, s, previous);
      for (const id of projects) await archiveProject(request, s, id);
      if (tester) await deactivateUser(request, s, tester.session.userId);
    } finally {
      await request.dispose();
    }
  });

  test("configure claude code cli returns 200 and get hides the credential", async ({ request }) => {
    const put = await configure(request, { maxUsdPerCall: 0.5 });
    expect(await put.text()).not.toContain(credential);
    const got = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
    expect(got.status()).toBe(200);
    const text = await got.text();
    expect(text).not.toContain(credential);
    const body = JSON.parse(text) as Json;
    expect(body).toMatchObject({ kind: "ClaudeCodeCli", model: "sonnet", maxUsdPerCall: 0.5, maxTokensPerRun: 20_000 });
    expect(body.endpoint ?? null).toBeNull();
    expect(body).not.toHaveProperty("apiKey");
  });

  test("get shows credential kind and has api key", async ({ request }) => {
    const got = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
    expect(got.status()).toBe(200);
    expect(await got.json()).toMatchObject({ credentialKind: "OAuthToken", hasApiKey: true });
  });

  test("test connection is ok with the fake cli and names the cli version", async ({ request }) => {
    await configure(request);
    expect(await runTest(request)).toMatchObject({ ok: true, kind: "ClaudeCodeCli", model: "sonnet", message: CC_VERSION_MESSAGE });
  });

  test("test connection with an auth error returns ok false and the auth message", async ({ request }) => {
    await configure(request, { model: "[stub:cc-auth]" });
    expect(await runTest(request)).toMatchObject({ ok: false, message: CC_AUTH_MESSAGE });
  });

  test("test connection with a budget error returns the budget message", async ({ request }) => {
    await configure(request, { model: "[stub:cc-budget]", maxUsdPerCall: 0.01 });
    expect(await runTest(request)).toMatchObject({ ok: false, message: CC_BUDGET_MESSAGE });
  });

  test("configure with an endpoint returns 400 endpoint not allowed", async ({ request }) => {
    const res = await request.put(AI_PROVIDER_PATH, { headers: admin.headers, data: claudeProvider({ apiKey: credential, endpoint: "http://llm-stub:11434" }) });
    const text = await res.text();
    expect(res.status(), text).toBe(400);
    expect(text).not.toContain(credential);
    expect((JSON.parse(text) as Json).code).toBe("Agents.EndpointNotAllowed");
  });

  test("configure without credential kind returns 400", async ({ request }) => {
    const data = claudeProvider({ apiKey: credential });
    delete data.credentialKind;
    const res = await request.put(AI_PROVIDER_PATH, { headers: admin.headers, data });
    const text = await res.text();
    expect(res.status(), text).toBe(400);
    expect(text).not.toContain(credential);
    expect((JSON.parse(text) as Json).code).toBe("Agents.CredentialKindRequired");
  });

  test("switch back to ollama works", async ({ request }) => {
    await configure(request);
    await putAiProvider(request, admin, STUB_PROVIDER);
    const got = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
    const body = (await got.json()) as Json;
    expect(body).toMatchObject({ kind: "Ollama", model: STUB_PROVIDER.model, endpoint: expect.stringContaining("llm-stub:11434") });
    expect(body.credentialKind ?? null).toBeNull();
  });

  test("analyst ask2 then ready runs on the fake cli with model tokens and cost in the activity", async ({ request }) => {
    await configure(request);
    const { id: projectId } = await project(request, []);
    const { task } = await apiCreateTask(request, admin, projectId, `Claude analyst ${Date.now()} [stub:ask2]`, "Build a payment settings page.");
    const queued = await request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(admin) });
    expect(queued.status(), await queued.text()).toBe(202);
    const first = await waitAgentRun(request, admin, ((await queued.json()) as Json).id);
    expect(first, JSON.stringify(first)).toMatchObject({ status: "Succeeded" });
    const round = (await apiRounds(request, admin, task.id)).items.at(-1) as Json;
    expect(round).toMatchObject({ roundNumber: 1, outcome: "Open" });
    expect(round.questions).toHaveLength(2);

    let last: Json = {};
    for (const [i, body] of ["Stripe and PayPal.", "USD and EUR."].entries()) {
      const res = await request.post(`${API}/refinement-rounds/${round.id}/questions/${round.questions[i].id}/answer`, { headers: as(admin), data: { body } });
      expect(res.status(), await res.text()).toBe(200);
      last = (await res.json()) as Json;
    }
    const second = await waitAgentRun(request, admin, last.run.id);
    expect(second, JSON.stringify(second)).toMatchObject({ status: "Succeeded" });
    expect((await apiRounds(request, admin, task.id)).items.at(-1)).toMatchObject({ outcome: "Ready", confirmedScore: 5 });
    expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "ToDo", score: 5 });
    await expectCliActivity(request, admin, task.id, [first, second]);
  });

  test("pipeline pass runs end to end on the fake cli with model tokens and cost in the activity", async ({ request }) => {
    test.setTimeout(240_000);
    test.skip(!MEMBER_PASSWORD, "needs E2E_MEMBER_PASSWORD or Seed__DemoPassword");
    const offline = await outboundSkipReason(request);
    test.skip(offline !== null, offline ?? "");
    await configure(request);
    const ada = await sharedSession(request, "ada");
    const { id: projectId } = await project(request, [ada]);
    const repo = repositoryPath(projectId);
    const linked = await request.post(repo, { headers: as(ada), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
    expect(linked.status(), await linked.text()).toBe(201);
    await expect.poll(async () => ((await (await request.get(repo, { headers: as(ada) })).json()) as Json).syncStatus,
      { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");

    const handover = { workingBranch: "e2e/pipeline", contextNote: "Task context" };
    let { task, etag } = await apiCreateTask(request, ada, projectId, `Claude pipeline [stub:pipeline-pass] ${Date.now()}`);
    // Assigned after the promotion: a move into ToDo removes the assignee (ADR 0158).
    ({ task, etag } = await apiMove(request, ada, task.id, etag, { to: "ToDo", score: 5 }));
    ({ task, etag } = await apiAssign(request, ada, task.id, etag, ada.userId, handover));
    const response = await request.put(`${API}/tasks/${task.id}/assignee`, {
      headers: as(ada, { "If-Match": etag }),
      data: { ...handover, assignee: { kind: "Agent" }, instruction: "Implement the requested change [stub:pipeline-pass]." },
    });
    expect(response.status(), await response.text()).toBe(202);
    const run = await waitAgentRun(request, ada, ((await response.json()) as Json).id, 180_000);
    expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", hasProposal: true });
    expect((run.stages as Json[]).map((s) => s.stage)).toEqual(["Planner", "Implementer", "Reviewer"]);
    expect((await apiGetTask(request, ada, task.id)).task.status).toBe("Review");
    await expectCliActivity(request, ada, task.id, [run]);
  });

  test("member gets 403 on get configure and test", async ({ request }) => {
    test.skip(!MEMBER_PASSWORD, "needs E2E_MEMBER_PASSWORD or Seed__DemoPassword");
    const ada = await sharedSession(request, "ada");
    const read = async () => (await (await request.get(AI_PROVIDER_PATH, { headers: admin.headers })).json()) as Json;
    const before = await read();
    const calls = [
      await request.get(AI_PROVIDER_PATH, { headers: ada.headers }),
      await request.put(AI_PROVIDER_PATH, { headers: ada.headers, data: claudeProvider({ model: "member-must-not-write" }) }),
      await request.post(`${AI_PROVIDER_PATH}/test`, { headers: ada.headers }),
    ];
    for (const res of calls) {
      expect(res.status(), `${res.url()} ${await res.text()}`).toBe(403);
      expect(((await res.json()) as Json).code).toBe("Auth.AdminRequired");
    }
    expect(await read()).toEqual(before);
  });
});
