import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import {
  API, archiveProject, createThrowawayProject, apiActivity, apiBlock, apiGetTask, apiMove, apiRounds, as, dockerSkipReason, MEMBER_PASSWORD, restartWorker,
  restoreProvider, sharedSession, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, SQL_CONTAINER, forceTaskToToDoInDatabase, outboundSkipReason, repositoryPath, STUB_CONTAINER, stubCalls, useStubProvider, waitAgentRun, WORKER_CONTAINER, type ApiSession, type Json,
} from "./support";

// Analyst API against the deterministic Ollama stub (task 3.6 R12, ADR 0122). The stub picks its answer from a `[stub:<scenario>]`
// marker in the task title and reports usage prompt_eval_count = 100 + 10 x (highest "round N" in the prompt), eval_count = 50.
const MODEL = "stub-model";
const unique = () => `analyst e2e ${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;

let admin: ApiSession;
let outsider: ApiSession;
let projectId: string;
let previousProvider: Json | null = null;
// C11 "provider configured" can only be observed before this spec configures the singleton (there is no DELETE for it).
let noProviderResponse: { status: number; code: string } | null = null;

async function makeTask(request: APIRequestContext, marker: string, inProject: string = projectId) {
  const res = await request.post(`${API}/projects/${inProject}/tasks`, {
    headers: as(admin), data: { title: `${unique()} ${marker}`, description: "Build a payment settings page." },
  });
  expect(res.status(), await res.text()).toBe(201);
  return (await res.json()) as Json;
}
const queue = (request: APIRequestContext, taskId: string) => request.post(`${API}/tasks/${taskId}/analyst-runs`, { headers: as(admin) });
async function queued(request: APIRequestContext, taskId: string) {
  const res = await queue(request, taskId);
  expect(res.status(), await res.text()).toBe(202);
  return (await res.json()) as Json;
}
async function problem(res: APIResponse, status: number, code: string) {
  expect(res.status(), await res.text()).toBe(status);
  expect(((await res.json()) as Json).code).toBe(code);
}
const lastRound = async (request: APIRequestContext, taskId: string) => (await apiRounds(request, admin, taskId)).items.at(-1) as Json;
async function answer(request: APIRequestContext, roundId: string, questionId: string, body: string) {
  const res = await request.post(`${API}/refinement-rounds/${roundId}/questions/${questionId}/answer`, { headers: as(admin), data: { body } });
  expect(res.status(), await res.text()).toBe(200);
  return (await res.json()) as Json;
}
async function waitRunning(request: APIRequestContext, runId: string) {
  return waitAgentRun(request, admin, runId, 30_000, (run) => run.status === "Running");
}
/** Waits until the run is Running, then 3 s more, so the slow stub call (about 20 s) is in flight. */
async function intoSlowCall(request: APIRequestContext, runId: string) {
  expect(await waitRunning(request, runId)).toMatchObject({ attempt: 1 });
  await new Promise((resolve) => setTimeout(resolve, 3_000));
}
const agentComments = async (request: APIRequestContext, taskId: string) =>
  (((await (await request.get(`${API}/tasks/${taskId}/comments`, { headers: as(admin) })).json()) as Json).items as Json[])
    .filter((c) => c.author?.kind === "Agent");

test.describe("analyst API against the deterministic Ollama stub (R12)", () => {
  test.beforeAll(async ({ playwright, baseURL }) => {
    const request = await playwright.request.newContext({ baseURL });
    admin = await sharedSession(request, "admin");
    if (MEMBER_PASSWORD) outsider = await sharedSession(request, "outsider");
    // DECISION: a throwaway project keeps analyst tasks (blocked, promoted) off the seeded boards other specs count.
    projectId = (await createThrowawayProject(request, admin, [])).id;
    const existing = await request.get(`${API}/admin/ai-provider`, { headers: as(admin) });
    if (existing.status() === 404) {
      const probe = await makeTask(request, "[stub:ready]");
      const res = await queue(request, probe.id);
      noProviderResponse = { status: res.status(), code: ((await res.json()) as Json).code };
    }
    previousProvider = await useStubProvider(request, admin);
    await request.dispose();
  });
  test.afterAll(async ({ playwright, baseURL }) => {
    if (!admin) return;
    const request = await playwright.request.newContext({ baseURL });
    await restoreProvider(request, admin, previousProvider);
    if (projectId) await archiveProject(request, admin, projectId);
    await request.dispose();
  });

  test("ask2 opens agent comments and rationale, answers both questions, re-evaluates and promotes with score 5", async ({ request }) => {
    // DECISION: expected to fail until the WS5a stub is fixed. Its ask2 "two answers" detector splits the prompt at "previous
    // refinement rounds" in the analyst.v1 system text and then counts the two "Answer:" lines of the template's examples, so the
    // first call already answers Ready with no questions. The assertions stay strict; when the stub is fixed Playwright reports
    // this test as "expected to fail but passed" and the marker comes off. Rejected: editing the stub (WS5a-owned).
    const task = await makeTask(request, "[stub:ask2]");
    const first = await queued(request, task.id);
    expect((await waitAgentRun(request, admin, first.id)).status).toBe("Succeeded");
    const round = await lastRound(request, task.id);
    expect(round).toMatchObject({ roundNumber: 1, outcome: "Open", proposedScore: 5, rationale: expect.any(String) });
    expect(round.questions).toHaveLength(2);
    const comments = ((await (await request.get(`${API}/tasks/${task.id}/comments`, { headers: as(admin) })).json()) as Json).items as Json[];
    const agent = comments.filter((c) => c.author?.kind === "Agent").map((c) => String(c.body));
    expect(agent.some((b) => b.startsWith("Analyst (round 1): proposed score 5."))).toBeTruthy();
    expect(agent.filter((b) => /^Question \d\/2: /.test(b))).toHaveLength(2);

    const one = await answer(request, round.id, round.questions[0].id, "Stripe and PayPal.");
    expect(one).toMatchObject({ reevaluationQueued: false, run: null });
    const two = await answer(request, round.id, round.questions[1].id, "USD and EUR.");
    expect(two).toMatchObject({ reevaluationQueued: true, run: { status: "Queued" } });
    expect((await waitAgentRun(request, admin, two.run.id)).status).toBe("Succeeded");

    expect((await apiRounds(request, admin, task.id)).items.at(-1)).toMatchObject({ roundNumber: 1, outcome: "Ready", confirmedScore: 5 });
    expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "ToDo", score: 5 });
  });

  test("invalid JSON exhausts three structured attempts and escalates Blocked with all usage recorded", async ({ request }) => {
    const dockerReason = dockerSkipReason(STUB_CONTAINER);
    const before = dockerReason ? null : stubCalls().garbage;
    const task = await makeTask(request, "[stub:garbage]");
    const run = await waitAgentRun(request, admin, (await queued(request, task.id)).id);
    // Every call of this run carries "round 1" in its prompt: usage per call is 110 in + 50 out = 160.
    expect(run).toMatchObject({
      status: "Escalated", escalationKind: "Blocked", reason: "The model output was invalid after 3 attempts.",
      tokenUsage: { input: 3 * 110, output: 3 * 50, total: 3 * 160 },
    });
    if (before === null) test.info().annotations.push({ type: "skipped-assertion", description: `stub call count: ${dockerReason}` });
    else expect(stubCalls().garbage - before).toBe(3);
  });

  test("a running slow call records cancellation first, then ends Cancelled", async ({ request }) => {
    const task = await makeTask(request, "[stub:slow]");
    const run = await queued(request, task.id);
    await waitRunning(request, run.id);
    const cancel = await request.post(`${API}/agent-runs/${run.id}/cancellation`, { headers: as(admin) });
    expect(cancel.status(), await cancel.text()).toBe(202);
    expect((await cancel.json()) as Json).toMatchObject({ status: "Running", cancellationRequestedAt: expect.any(String) });
    expect((await waitAgentRun(request, admin, run.id)).status).toBe("Cancelled");
  });

  test("a second queue while a run is active answers 409 Agents.RunAlreadyActive", async ({ request }) => {
    const task = await makeTask(request, "[stub:slow]");
    const run = await queued(request, task.id);
    await problem(await queue(request, task.id), 409, "Agents.RunAlreadyActive");
    await request.post(`${API}/agent-runs/${run.id}/cancellation`, { headers: as(admin) });
    expect((await waitAgentRun(request, admin, run.id)).status).toBe("Cancelled");
  });

  test.describe("C11 pre-checks answer 409 in order", () => {
    test("no provider configured answers 409 Agents.ProviderNotConfigured", async () => {
      // DECISION: observable only on a stack where no spec configured the singleton yet (fresh volumes, this file first); the
      // API has no DELETE for the provider config, so the test skips otherwise. Rejected: writing an invalid config to fake it.
      test.skip(!noProviderResponse, "an AI provider was already configured before this spec ran (no DELETE to remove it)");
      expect(noProviderResponse).toEqual({ status: 409, code: "Agents.ProviderNotConfigured" });
    });

    test("a task outside Backlog answers 409 Tasks.InvalidTransition", async ({ request }) => {
      const task = await makeTask(request, "[stub:ready]");
      const { etag } = await apiGetTask(request, admin, task.id);
      await apiMove(request, admin, task.id, etag, { to: "ToDo", score: 3 });
      await problem(await queue(request, task.id), 409, "Tasks.InvalidTransition");
    });

    test("a blocked Backlog task answers 409 Tasks.InvalidTransition", async ({ request }) => {
      const task = await makeTask(request, "[stub:ready]");
      const { etag } = await apiGetTask(request, admin, task.id);
      await apiBlock(request, admin, task.id, etag, "Waiting for the payment provider contract.");
      await problem(await queue(request, task.id), 409, "Tasks.InvalidTransition");
    });

    test("unanswered questions answer 409 Refinement.QuestionsUnanswered, before the blocked check", async ({ request }) => {
      const task = await makeTask(request, "[stub:ask1]");
      expect((await waitAgentRun(request, admin, (await queued(request, task.id)).id)).status).toBe("Succeeded");
      const listed = await apiRounds(request, admin, task.id);
      expect(listed.items.at(-1)).toMatchObject({ outcome: "Open", questions: [expect.objectContaining({ text: expect.any(String) })] });
      expect(listed.analyst).toMatchObject({ canQueue: false, reason: "Refinement.QuestionsUnanswered", roundsUsed: 1 });
      await problem(await queue(request, task.id), 409, "Refinement.QuestionsUnanswered");
      const { etag } = await apiGetTask(request, admin, task.id);
      await apiBlock(request, admin, task.id, etag, "Blocked while questions are open.");
      await problem(await queue(request, task.id), 409, "Refinement.QuestionsUnanswered");
    });

    test("max rounds via [stub:ask1] answers 409 Refinement.MaxRoundsReached, before the blocked check", async ({ request }) => {
      test.setTimeout(240_000);
      const task = await makeTask(request, "[stub:ask1]");
      let run = await queued(request, task.id);
      for (let n = 1; n <= 3; n++) {
        expect((await waitAgentRun(request, admin, run.id)).status).toBe("Succeeded");
        const round = await lastRound(request, task.id);
        expect(round).toMatchObject({ roundNumber: n, outcome: "Open" });
        const result = await answer(request, round.id, round.questions[0].id, `Decision for round ${n}.`);
        expect(result.reevaluationQueued).toBe(true);
        run = result.run;
      }
      expect((await waitAgentRun(request, admin, run.id)).status).toBe("Succeeded");
      const listed = await apiRounds(request, admin, task.id);
      expect(listed.items.map((r) => r.outcome)).toEqual(["NeedsAnotherRound", "NeedsAnotherRound", "NeedsAnotherRound"]);
      expect(listed.analyst).toMatchObject({ canQueue: false, reason: "Refinement.MaxRoundsReached", roundsUsed: 3, maxRounds: 3 });
      await problem(await queue(request, task.id), 409, "Refinement.MaxRoundsReached");
      const { etag } = await apiGetTask(request, admin, task.id);
      await apiBlock(request, admin, task.id, etag, "Blocked after the last round.");
      await problem(await queue(request, task.id), 409, "Refinement.MaxRoundsReached");
    });
  });

  test("a ready verdict promotes at once; confirming the score afterwards answers 409 Refinement.AlreadyPromoted", async ({ request }) => {
    const task = await makeTask(request, "[stub:ready]");
    expect((await waitAgentRun(request, admin, (await queued(request, task.id)).id)).status).toBe("Succeeded");
    const round = await lastRound(request, task.id);
    expect(round).toMatchObject({ roundNumber: 1, outcome: "Ready", proposedScore: 5, questions: [] });
    expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "ToDo", score: 5 });
    const comments = ((await (await request.get(`${API}/tasks/${task.id}/comments`, { headers: as(admin) })).json()) as Json).items as Json[];
    expect(comments.some((c) => c.author?.kind === "Agent" && String(c.body).startsWith("Analyst (round 1): ready for ToDo with score 5."))).toBeTruthy();
    const confirm = await request.put(`${API}/refinement-rounds/${round.id}/confirmed-score`, { headers: as(admin), data: { score: 8 } });
    await problem(confirm, 409, "Refinement.AlreadyPromoted");
  });

  test("activity records queued, started, finished (model and tokens) and refinement evaluated", async ({ request }) => {
    const task = await makeTask(request, "[stub:ready]");
    expect((await waitAgentRun(request, admin, (await queued(request, task.id)).id)).status).toBe("Succeeded");
    const items = await apiActivity(request, admin, task.id);
    const of = (type: string) => items.filter((i) => i.type === type);
    expect(of("AgentRunQueued")).toHaveLength(1);
    expect(JSON.parse(of("AgentRunQueued")[0].data)).toMatchObject({ kind: "Analyst", tokenBudget: 20_000 });
    expect(JSON.parse(of("AgentRunStarted")[0].data)).toMatchObject({ kind: "Analyst", attempt: 1 });
    const finished = of("AgentRunFinished");
    expect(finished).toHaveLength(1);
    expect(finished[0]).toMatchObject({ model: MODEL, tokenUsage: { input: 110, output: 50, total: 160 } });
    expect(JSON.parse(finished[0].data)).toMatchObject({ kind: "Analyst", status: "Succeeded", tokens: { total: 160 }, promptTemplate: "analyst.v1" });
    expect(JSON.parse(of("RefinementEvaluated")[0].data)).toMatchObject({ roundNumber: 1, outcome: "Ready", proposedScore: 5 });
  });

  test("outsider receives 404 for all eight project-scoped analyst operations", async ({ request }) => {
    test.skip(!MEMBER_PASSWORD, "the seeded outsider needs E2E_MEMBER_PASSWORD or Seed__DemoPassword");
    const task = await makeTask(request, "[stub:ask1]");
    const run = await queued(request, task.id);
    await waitAgentRun(request, admin, run.id);
    const round = await lastRound(request, task.id);
    const questionId = round.questions[0].id as string;
    const calls = [
      request.get(`${API}/tasks/${task.id}/refinement-rounds`, { headers: as(outsider) }),
      request.get(`${API}/refinement-rounds/${round.id}`, { headers: as(outsider) }),
      request.post(`${API}/refinement-rounds/${round.id}/questions/${questionId}/answer`, { headers: as(outsider), data: { body: "An answer." } }),
      request.put(`${API}/refinement-rounds/${round.id}/confirmed-score`, { headers: as(outsider), data: { score: 5 } }),
      request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(outsider) }),
      request.get(`${API}/tasks/${task.id}/agent-runs`, { headers: as(outsider) }),
      request.get(`${API}/agent-runs/${run.id}`, { headers: as(outsider) }),
      request.post(`${API}/agent-runs/${run.id}/cancellation`, { headers: as(outsider) }),
    ];
    for (const result of await Promise.all(calls)) expect(result.status(), `${result.url()} ${await result.text()}`).toBe(404);
    // Nothing leaked: the question is still unanswered.
    expect((await lastRound(request, task.id)).questions[0].answerCommentId ?? null).toBeNull();
  });

  // 3.6 review 1 R1-01/R1-02/R1-03: writes by humans while the model answers. The validated output is applied on fresh state
  // after the call (never a second call), a blocked task keeps its Ready round, an archived project takes nothing.
  test.describe("human writes during a slow call (review 1)", () => {
    test("a comment during the call: the run succeeds on attempt 1 with the usage of one call", async ({ request }) => {
      test.setTimeout(120_000);
      const task = await makeTask(request, "[stub:slow]");
      const run = await queued(request, task.id);
      await intoSlowCall(request, run.id);
      const comment = await request.post(`${API}/tasks/${task.id}/comments`, { headers: as(admin), data: { body: "Also support refunds." } });
      expect(comment.status(), await comment.text()).toBe(201);

      const finished = await waitAgentRun(request, admin, run.id);
      expect(finished).toMatchObject({ status: "Succeeded", attempt: 1, tokenUsage: { input: 110, output: 50, total: 160 } });
      expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "ToDo", score: 5 });
      const started = (await apiActivity(request, admin, task.id)).filter((i) => i.type === "AgentRunStarted");
      expect(started).toHaveLength(1);
    });

    test("a block during the call: the run succeeds, the round stays Ready and one entry says the promotion failed", async ({ request }) => {
      test.setTimeout(120_000);
      const task = await makeTask(request, "[stub:slow]");
      const run = await queued(request, task.id);
      await intoSlowCall(request, run.id);
      const { etag } = await apiGetTask(request, admin, task.id);
      await apiBlock(request, admin, task.id, etag, "Waiting for the payment provider contract.");

      const finished = await waitAgentRun(request, admin, run.id);
      expect(finished).toMatchObject({ status: "Succeeded", attempt: 1, tokenUsage: { total: 160 } });
      expect(await lastRound(request, task.id)).toMatchObject({ roundNumber: 1, outcome: "Ready", confirmedScore: 5 });
      const after = (await apiGetTask(request, admin, task.id)).task;
      expect(after.status).toBe("Backlog");
      expect(after.blocked).toBeTruthy();
      const evaluated = (await apiActivity(request, admin, task.id)).filter((i) => i.type === "RefinementEvaluated");
      expect(evaluated).toHaveLength(1);
      expect(JSON.parse(evaluated[0].data)).toMatchObject({ roundNumber: 1, outcome: "Ready", promotion: "Failed", error: "Tasks.Blocked" });
    });

    test("archiving the project during the call: the run fails with the archived reason and nothing is posted", async ({ request }) => {
      test.setTimeout(120_000);
      const own = (await createThrowawayProject(request, admin, [])).id;
      const task = await makeTask(request, "[stub:slow]", own);
      const run = await queued(request, task.id);
      await intoSlowCall(request, run.id);
      await archiveProject(request, admin, own);

      const finished = await waitAgentRun(request, admin, run.id);
      expect(finished).toMatchObject({ status: "Failed", reason: "The project is archived.", attempt: 1 });
      expect(await agentComments(request, task.id)).toHaveLength(0);
      expect((await apiRounds(request, admin, task.id)).items).toHaveLength(0);
      expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "Backlog" });
    });
  });

  test("a Worker restart during a slow call: the sweeper re-queues the run and it finishes with attempt 2", async ({ request }) => {
    const reason = dockerSkipReason(WORKER_CONTAINER);
    test.skip(reason !== null, reason ?? "");
    test.setTimeout(300_000);
    const task = await makeTask(request, "[stub:slow]");
    const run = await queued(request, task.id);
    expect(await waitRunning(request, run.id)).toMatchObject({ attempt: 1 });
    restartWorker();
    // Heartbeat timeout 20 s + sweep every 5 s (docker-compose.e2e.yml), then a fresh 20 s stub call.
    const finished = await waitAgentRun(request, admin, run.id, 240_000);
    expect(finished).toMatchObject({ status: "Succeeded", attempt: 2 });
    expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "ToDo", score: 5 });
    const started = (await apiActivity(request, admin, task.id)).filter((i) => i.type === "AgentRunStarted").map((i) => JSON.parse(i.data).attempt);
    expect(started.sort()).toEqual([1, 2]);
  });

  const retry = (request: APIRequestContext, taskId: string) => request.post(`${API}/tasks/${taskId}/analyst-runs`, { headers: as(admin), data: { mode: "retry" } });
  async function retried(request: APIRequestContext, taskId: string) {
    const res = await retry(request, taskId);
    expect(res.status(), await res.text()).toBe(202);
    return (await res.json()) as Json;
  }
  async function succeeded(request: APIRequestContext, runId: string) {
    expect((await waitAgentRun(request, admin, runId)).status).toBe("Succeeded");
  }
  async function moveTo(request: APIRequestContext, taskId: string, data: Json) {
    await apiMove(request, admin, taskId, (await apiGetTask(request, admin, taskId)).etag, data);
  }

  test("F6 regression: late analyst run after task left Backlog creates no round", async ({ request }) => {
    const dockerReason = dockerSkipReason(SQL_CONTAINER);
    test.skip(dockerReason !== null, dockerReason ?? "");
    const task = await makeTask(request, "[stub:analyst-late]");
    const run = await queued(request, task.id);
    await waitRunning(request, run.id);
    // A human cannot move it any more while the run is active (C4) ...
    const { etag } = await apiGetTask(request, admin, task.id);
    await problem(await request.post(`${API}/tasks/${task.id}/moves`, { headers: as(admin, { "If-Match": etag }), data: { to: "ToDo", score: 3 } }), 409, "Tasks.AgentRunActive");
    // ... so the guard of the effects (C11) is exercised by changing the status underneath the run.
    forceTaskToToDoInDatabase(task.id);

    expect(await waitAgentRun(request, admin, run.id)).toMatchObject({ status: "Cancelled", reason: "Task left Backlog." });
    expect((await apiRounds(request, admin, task.id)).items).toHaveLength(0);
    expect(await agentComments(request, task.id)).toHaveLength(0);
    expect((await apiGetTask(request, admin, task.id)).task).toMatchObject({ status: "ToDo", score: null });
  });

  test("F6 regression: promoted task moved to Doing and handed over has exactly the analyst rounds it had", async ({ request }) => {
    test.setTimeout(240_000);
    const skip = await outboundSkipReason(request);
    test.skip(skip !== null, skip ?? "");
    const own = (await createThrowawayProject(request, admin, [])).id;
    try {
      const repo = repositoryPath(own);
      const linked = await request.post(repo, { headers: as(admin), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
      expect(linked.status(), await linked.text()).toBe(201);
      await expect.poll(async () => (await (await request.get(repo, { headers: as(admin) })).json()).syncStatus,
        { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");
      const task = await makeTask(request, "[stub:ask1] [stub:pipeline-pass]", own);
      await succeeded(request, (await queued(request, task.id)).id);
      const round = await lastRound(request, task.id);
      const result = await answer(request, round.id, round.questions[0].id, "Mobile too.");
      await succeeded(request, result.run.id);
      const before = (await apiRounds(request, admin, task.id)).items.map((r) => [r.id, r.outcome]);

      await moveTo(request, task.id, { to: "ToDo", score: 5 });
      const assigned = await request.put(`${API}/tasks/${task.id}/assignee`, {
        headers: as(admin, { "If-Match": (await apiGetTask(request, admin, task.id)).etag }),
        data: { assignee: { kind: "Human", userId: admin.userId }, workingBranch: "e2e/f6" },
      });
      expect(assigned.status(), await assigned.text()).toBe(200);
      await moveTo(request, task.id, { to: "Doing" });
      const handover = await request.put(`${API}/tasks/${task.id}/assignee`, {
        headers: as(admin, { "If-Match": (await apiGetTask(request, admin, task.id)).etag }),
        data: { assignee: { kind: "Agent" }, workingBranch: "e2e/f6", instruction: "Implement the change." },
      });
      expect(handover.status(), await handover.text()).toBe(202);
      await waitAgentRun(request, admin, (await handover.json()).id, 180_000);

      expect((await apiRounds(request, admin, task.id)).items.map((r) => [r.id, r.outcome])).toEqual(before);
      const runs = (await (await request.get(`${API}/tasks/${task.id}/agent-runs`, { headers: as(admin) })).json()).items as Json[];
      expect(runs.filter((r) => r.kind === "Analyst")).toHaveLength(2);
    } finally {
      await archiveProject(request, admin, own);
    }
  });

  test("analyst retry after Ready queues a retry run", async ({ request }) => {
    const task = await makeTask(request, "[stub:ready]");
    const first = await queued(request, task.id);
    await succeeded(request, first.id);
    await moveTo(request, task.id, { to: "Backlog" });
    const run = await retried(request, task.id);
    expect(run).toMatchObject({ kind: "Analyst", trigger: "Retry", retryOf: first.id });
    await succeeded(request, run.id);
    expect((await apiRounds(request, admin, task.id)).items).toHaveLength(2);
    expect((await apiActivity(request, admin, task.id)).filter((i) => i.type === "AgentRunRetried")).toHaveLength(1);
  });

  test("analyst retry supersedes an open round", async ({ request }) => {
    const task = await makeTask(request, "[stub:ask1]");
    await succeeded(request, (await queued(request, task.id)).id);
    const open = await lastRound(request, task.id);
    expect(open).toMatchObject({ outcome: "Open" });
    await succeeded(request, (await retried(request, task.id)).id);
    const rounds = (await apiRounds(request, admin, task.id)).items;
    expect(rounds.map((r) => r.outcome)).toEqual(["NeedsAnotherRound", "Open"]);
    expect(rounds[0].id).toBe(open.id);
    const stale = await request.post(`${API}/refinement-rounds/${open.id}/questions/${open.questions[0].id}/answer`, { headers: as(admin), data: { body: "Late." } });
    await problem(stale, 409, "Refinement.NotOpen");
  });

  test("analyst retry beyond MaxManualRounds is 409", async ({ request }) => {
    test.setTimeout(300_000);
    const task = await makeTask(request, "[stub:ask1]");
    await succeeded(request, (await queued(request, task.id)).id);
    // Agents:Analyst:MaxManualRounds defaults to 10 rounds in total.
    for (let n = 2; n <= 10; n++) await succeeded(request, (await retried(request, task.id)).id);
    expect((await apiRounds(request, admin, task.id)).items).toHaveLength(10);
    await problem(await retry(request, task.id), 409, "Refinement.MaxRoundsReached");
  });
});
