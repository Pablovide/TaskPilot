import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import {
  API, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, apiActivity, apiAssign, apiBlock, apiCreateTask, apiGetTask, apiMove,
  archiveProject, as, createThrowawayProject, dockerSkipReason, expectPatchApplies, kanbanSessions, outboundSkipReason, repositoryPath,
  restartWorker, restoreProvider, stubMemoryHash, useStubProvider, waitAgentRun, STUB_CONTAINER, WORKER_CONTAINER,
  type Json, type KanbanSessions, type ThrowawayProject,
} from "./support";

// Pipeline API integration (P3-P5, P8, P12, C13, C24-C25), on throwaway projects linked to octocat/Hello-World and the
// deterministic Ollama stub (ADR 0134).
//
// Defects D1 (stub enum casing), D3 (cancellation racing the run start) and D4 (stage order) found by WS5b are fixed by the
// lead (status.md); every case runs without `test.fail`.

let sessions: KanbanSessions;
let networkSkip: string | null = null;
let previousProvider: Json | null = null;
const projects: ThrowawayProject[] = [];

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  sessions = await kanbanSessions(request);
  networkSkip = await outboundSkipReason(request);
  previousProvider = await useStubProvider(request, sessions.admin);
  await request.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!sessions) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, sessions.admin, previousProvider);
  for (const project of projects) await archiveProject(request, sessions.admin, project.id);
  await request.dispose();
});

async function throwaway(request: APIRequestContext) {
  const project = await createThrowawayProject(request, sessions.admin, [sessions.ada, sessions.grace]);
  projects.push(project);
  return project;
}

async function linkAndSync(request: APIRequestContext, projectId: string) {
  const repo = repositoryPath(projectId);
  const linked = await request.post(repo, { headers: as(sessions.ada), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
  expect(linked.status(), await linked.text()).toBe(201);
  await expect.poll(async () => {
    const res = await request.get(repo, { headers: as(sessions.ada) });
    return res.ok() ? (await res.json()).syncStatus : "error";
  }, { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");
}

/** A ToDo task in a synced throwaway project, assigned to Ada (or unassigned for a first assignment). */
async function readyTask(request: APIRequestContext, marker: string, assigned = true) {
  const project = await throwaway(request);
  await linkAndSync(request, project.id);
  const created = await apiCreateTask(request, sessions.ada, project.id, `Pipeline [stub:${marker}] ${Date.now()}`);
  // Assigned after the promotion: a move into ToDo removes the assignee (ADR 0158).
  let { task, etag } = await apiMove(request, sessions.ada, created.task.id, created.etag, { to: "ToDo", score: 5 });
  if (assigned) {
    ({ task, etag } = await apiAssign(request, sessions.ada, task.id, etag, sessions.ada.userId, { workingBranch: "e2e/pipeline", contextNote: "Task context" }));
  }
  return { project, task, etag };
}

const etagNow = async (request: APIRequestContext, taskId: string) => (await apiGetTask(request, sessions.ada, taskId)).etag;
const toAgent = (marker: string) => ({
  assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", contextNote: "Verified reproduction", instruction: `Implement the requested change [stub:${marker}].`,
});
const toAda = () => ({ assignee: { kind: "Human", userId: sessions.ada.userId }, workingBranch: "e2e/pipeline", contextNote: "Take this back." });
const putAssignee = (request: APIRequestContext, taskId: string, headers: Record<string, string>, data: Json) =>
  request.put(`${API}/tasks/${taskId}/assignee`, { headers, data });

async function handOver(request: APIRequestContext, taskId: string, marker: string) {
  const response = await putAssignee(request, taskId, as(sessions.ada, { "If-Match": await etagNow(request, taskId) }), toAgent(marker));
  expect(response.status(), await response.text()).toBe(202);
  expect(response.headers()["location"]).toContain("/agent-runs/");
  return (await response.json()) as Json;
}

async function problem(response: APIResponse, status: number, code?: string) {
  expect(response.status(), await response.text()).toBe(status);
  if (code) expect(((await response.json()) as Json).code).toBe(code);
}

async function summaries(request: APIRequestContext, taskId: string) {
  const response = await request.get(`${API}/tasks/${taskId}/summaries`, { headers: as(sessions.ada) });
  expect(response.status(), await response.text()).toBe(200);
  return ((await response.json()) as Json).items as Json[];
}

/** Requests cancellation and waits for the terminal state. DECISION: a 409 or 412 while the run moves Queued -> Running is
 * retried. D3: a cancellation that races the run start answers 412 Concurrency.PreconditionFailed although the request has no
 * If-Match, and is not recorded. Any other status fails the test. */
async function cancelRun(request: APIRequestContext, runId: string) {
  for (let tries = 0; ; tries++) {
    const response = await request.post(`${API}/agent-runs/${runId}/cancellation`, { headers: as(sessions.ada) });
    if (response.status() === 202 || (await waitAgentRun(request, sessions.ada, runId, 2_000, () => true)).cancellationRequestedAt) break;
    expect([409, 412].includes(response.status()) && tries < 5, `${response.status()} ${await response.text()}`).toBe(true);
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  return waitAgentRun(request, sessions.ada, runId, 60_000);
}

const stageTrail = (run: Json) => (run.stages as Json[]).map((stage) => [stage.stage, stage.outcome]);

test.describe("agent pipeline API (repository network required)", () => {
  test.beforeEach(() => test.skip(networkSkip !== null, networkSkip ?? ""));

  test("handover runs Planner, Implementer, Reviewer and records a downloadable proposal and memory summary", async ({ request }) => {
    test.setTimeout(240_000);
    const { task } = await readyTask(request, "pipeline-pass");
    const queued = await handOver(request, task.id, "pipeline-pass");
    expect(queued).toMatchObject({ kind: "Pipeline", status: "Queued", profile: "Minimal" });
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", nextStage: null, hasProposal: true, reviewCycles: 0 });
    expect(stageTrail(run)).toEqual([["Planner", "Pass"], ["Implementer", "Pass"], ["Reviewer", "Pass"]]);

    // ToDo -> Doing (run started) -> Review (run succeeded), both by the agent (P5 rows 1 and 2).
    expect((await apiGetTask(request, sessions.ada, task.id)).task).toMatchObject({ status: "Review", assignee: { kind: "Agent" }, blocked: null });
    const activity = await apiActivity(request, sessions.ada, task.id);
    const moves = activity.filter((entry) => entry.type === "StatusChanged").map((entry) => JSON.parse(entry.data).to).reverse();
    expect(moves).toEqual(["ToDo", "Doing", "Review"]);
    expect(activity.filter((entry) => entry.type === "AgentStageCompleted")).toHaveLength(3);
    expect(activity.map((entry) => entry.type)).toEqual(expect.arrayContaining(["AgentRunQueued", "AgentHandover", "AgentRunFinished", "SummaryAdded"]));

    const proposalResponse = await request.get(`${API}/agent-runs/${run.id}/proposal`, { headers: as(sessions.ada) });
    expect(proposalResponse.status(), await proposalResponse.text()).toBe(200);
    const proposal = (await proposalResponse.json()) as Json;
    expect(proposal).toMatchObject({ runId: run.id, branch: "e2e/pipeline", baseCommit: run.baseCommit });
    expect(proposal.baseCommit).toMatch(/^[0-9a-f]{40}$/);
    expect((proposal.files as Json[]).map((file) => [file.path, file.kind])).toEqual([["README", "Modify"], ["docs/taskpilot-e2e.md", "Create"]]);
    expect(proposal.diff).toContain("--- a/README");
    expect(proposal.diff).toContain("+Hello TaskPilot!");
    expect(proposal.diff).toContain("--- /dev/null");
    expect(proposal.diff).toContain("+++ b/docs/taskpilot-e2e.md");

    const patch = await request.get(`${API}/agent-runs/${run.id}/proposal/patch`, { headers: as(sessions.ada) });
    expect(patch.status(), await patch.text()).toBe(200);
    expect(patch.headers()["content-type"]).toContain("text/x-diff");
    const shortId = (run.id as string).replace(/-/g, "").slice(0, 8).toLowerCase();
    const disposition = patch.headers()["content-disposition"];
    expect(disposition).toMatch(/^attachment;/);
    expect(disposition).toContain(`${task.key}-run-${shortId}.diff`);
    const body = await patch.body();
    expect(body.subarray(0, 3).equals(Buffer.from([0xef, 0xbb, 0xbf]))).toBe(false);
    expect(body.toString("utf8")).toBe(proposal.diff);
    expectPatchApplies(body, proposal.baseCommit as string);

    const summary = (await summaries(request, task.id)).find((item) => item.runId === run.id);
    expect(summary).toMatchObject({ author: { kind: "Agent" }, outcome: "Completed" });
  });

  test("review bounce loops once through Implementer and then succeeds", async ({ request }) => {
    test.setTimeout(240_000);
    const { task } = await readyTask(request, "pipeline-bounce1");
    const queued = await handOver(request, task.id, "pipeline-bounce1");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run).toMatchObject({ status: "Succeeded", reviewCycles: 1, hasProposal: true });
    expect(stageTrail(run)).toEqual([
      ["Planner", "Pass"], ["Implementer", "Pass"], ["Reviewer", "Bounce"], ["Implementer", "Pass"], ["Reviewer", "Pass"],
    ]);
    expect((await apiGetTask(request, sessions.ada, task.id)).task.status).toBe("Review");
  });

  test("review loop escalates on the fourth bounce, flags the task blocked and keeps the agent assignee", async ({ request }) => {
    test.setTimeout(240_000);
    const { task } = await readyTask(request, "pipeline-loop");
    const queued = await handOver(request, task.id, "pipeline-loop");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "ReviewLoopLimit", reviewCycles: 3, hasProposal: false });
    expect(stageTrail(run).filter(([stage, outcome]) => stage === "Reviewer" && outcome === "Bounce")).toHaveLength(4);
    const after = (await apiGetTask(request, sessions.ada, task.id)).task;
    expect(after).toMatchObject({ status: "Doing", assignee: { kind: "Agent" } });
    expect(after.blocked).not.toBeNull();
    expect((await summaries(request, task.id)).find((item) => item.runId === run.id)).toMatchObject({ author: { kind: "Agent" }, outcome: "Partial" });
  });

  test("an invalid repository search escalates as Blocked after three Implementer attempts", async ({ request }) => {
    test.setTimeout(180_000);
    // With D1 fixed, only the bad-edit search text makes the Implementer answer invalid (P6: three attempts, then Blocked).
    const { task } = await readyTask(request, "pipeline-bad-edit");
    const queued = await handOver(request, task.id, "pipeline-bad-edit");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 120_000);
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "Blocked", attempt: 1, hasProposal: false, nextStage: "Implementer" });
    expect(stageTrail(run)).toEqual([["Planner", "Pass"]]);
    // Three Implementer attempts are counted in the run total (C5: the helper adds every attempt; the stub reports the same
    // usage per call as for the recorded Planner stage).
    const planner = (run.stages as Json[])[0].tokens as Json;
    expect(run.tokenUsage.total).toBe(planner.total * 4);
    const after = (await apiGetTask(request, sessions.ada, task.id)).task;
    expect(after).toMatchObject({ status: "Doing", assignee: { kind: "Agent" } });
    expect(after.blocked).not.toBeNull();
    expect((await summaries(request, task.id)).find((item) => item.runId === run.id)).toMatchObject({ outcome: "Partial" });
  });

  test("a running pipeline refuses reassignment until cancellation completes", async ({ request }) => {
    test.setTimeout(120_000);
    const { task } = await readyTask(request, "pipeline-slow");
    const queued = await handOver(request, task.id, "pipeline-slow");
    const running = await waitAgentRun(request, sessions.ada, queued.id as string, 30_000, (run) => run.status === "Running");
    await problem(await putAssignee(request, task.id, as(sessions.ada, { "If-Match": await etagNow(request, task.id) }), toAda()), 409, "Tasks.AgentRunActive");
    const cancellation = await request.post(`${API}/agent-runs/${running.id}/cancellation`, { headers: as(sessions.ada) });
    expect(cancellation.status(), await cancellation.text()).toBe(202);
    expect((await waitAgentRun(request, sessions.ada, queued.id as string, 60_000)).status).toBe("Cancelled");
    const returned = await putAssignee(request, task.id, as(sessions.ada, { "If-Match": await etagNow(request, task.id) }), toAda());
    expect(returned.status(), await returned.text()).toBe(200);
    expect((await returned.json()).assignee).toMatchObject({ kind: "Human", userId: sessions.ada.userId });
  });

  test("Worker restart during a slow stage resumes from NextStage", async ({ request }) => {
    test.setTimeout(300_000);
    const dockerSkip = dockerSkipReason(WORKER_CONTAINER);
    test.skip(dockerSkip !== null, dockerSkip ?? "");
    const { task } = await readyTask(request, "pipeline-slow");
    const queued = await handOver(request, task.id, "pipeline-slow");
    await waitAgentRun(request, sessions.ada, queued.id as string, 30_000, (run) => run.status === "Running");
    restartWorker();
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 240_000);
    expect(run).toMatchObject({ attempt: 2 });
    // C8: nothing recorded runs again; the resumed attempt continues at NextStage.
    expect(stageTrail(run).filter(([stage]) => stage === "Planner")).toHaveLength(1);
    expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", nextStage: null, hasProposal: true });
  });

  test("hand-over pre-checks answer in the C13 order", async ({ request }) => {
    test.setTimeout(240_000);
    test.info().annotations.push({
      type: "not covered",
      description: "Agents.ProviderNotConfigured: the provider singleton has no DELETE, so it is observable only on a fresh stack (same DECISION as api-analyst.spec.ts)",
    });
    // An archived project answers Projects.Archived although every later check would fail too (no repository, Backlog, blocked).
    const archived = await throwaway(request);
    const old = await apiCreateTask(request, sessions.ada, archived.id, `Pipeline archived ${Date.now()}`);
    const oldBlocked = await apiBlock(request, sessions.ada, old.task.id, old.etag, "Waiting for a decision.");
    await archiveProject(request, sessions.admin, archived.id);
    await problem(await putAssignee(request, old.task.id, as(sessions.ada, { "If-Match": oldBlocked.etag }), toAgent("pipeline-slow")), 409, "Projects.Archived");

    // One task with every later condition failing; each step clears the earliest one.
    const project = await throwaway(request);
    const created = await apiCreateTask(request, sessions.ada, project.id, `Pipeline [stub:pipeline-slow] order ${Date.now()}`);
    const assigned = await apiAssign(request, sessions.ada, created.task.id, created.etag, sessions.ada.userId, { workingBranch: "e2e/pipeline", contextNote: "Context" });
    let { etag } = await apiBlock(request, sessions.ada, created.task.id, assigned.etag, "Waiting for a decision.");
    const taskId = created.task.id as string;
    const body = toAgent("pipeline-slow");

    await problem(await putAssignee(request, taskId, as(sessions.outsider, { "If-Match": etag }), body), 404);
    await problem(await putAssignee(request, taskId, as(sessions.ada), body), 428);
    await problem(await putAssignee(request, taskId, as(sessions.ada, { "If-Match": '"999"' }), body), 412);
    await problem(await putAssignee(request, taskId, as(sessions.ada, { "If-Match": etag }), { ...body, instruction: undefined }), 400);
    await problem(await putAssignee(request, taskId, as(sessions.ada, { "If-Match": etag }), body), 409, "Projects.RepositoryNotSynced");

    await linkAndSync(request, project.id);
    await problem(await putAssignee(request, taskId, as(sessions.ada, { "If-Match": etag }), body), 409, "Tasks.AgentHandoverNotAllowed");

    const unblock = async () => {
      const res = await request.post(`${API}/tasks/${taskId}/unblock`, { headers: as(sessions.ada, { "If-Match": etag }) });
      expect(res.status(), await res.text()).toBe(200);
      etag = res.headers()["etag"];
    };
    await unblock();
    ({ etag } = await apiMove(request, sessions.ada, taskId, etag, { to: "ToDo", score: 5 }));
    ({ etag } = await apiBlock(request, sessions.ada, taskId, etag, "Waiting for a decision."));
    await problem(await putAssignee(request, taskId, as(sessions.ada, { "If-Match": etag }), body), 409, "Tasks.Blocked");

    await unblock();
    const queued = await putAssignee(request, taskId, as(sessions.ada, { "If-Match": etag }), body);
    expect(queued.status(), await queued.text()).toBe(202);
    const run = (await queued.json()) as Json;
    // Wait for the start (ToDo -> Doing bumps the task version), so the next If-Match is current.
    await waitAgentRun(request, sessions.ada, run.id as string, 30_000, (r) => r.status === "Running");
    // A second hand-over while the run is active: Agents.RunAlreadyActive precedes the domain's Tasks.SameAssignee.
    await problem(await putAssignee(request, taskId, as(sessions.ada, { "If-Match": await etagNow(request, taskId) }), body), 409, "Agents.RunAlreadyActive");

    expect((await cancelRun(request, run.id as string)).status).toBe("Cancelled");
  });

  test("a project outsider receives 404 for every new or changed operation", async ({ request }) => {
    test.setTimeout(120_000);
    const { task } = await readyTask(request, "pipeline-slow");
    const run = await handOver(request, task.id, "pipeline-slow");
    const etag = await etagNow(request, task.id);
    try {
      for (const [method, url, data] of [
        ["get", `${API}/tasks/${task.id}/agent-runs`, undefined],
        ["get", `${API}/agent-runs/${run.id}`, undefined],
        ["get", `${API}/agent-runs/${run.id}/proposal`, undefined],
        ["get", `${API}/agent-runs/${run.id}/proposal/patch`, undefined],
        ["post", `${API}/agent-runs/${run.id}/cancellation`, undefined],
        ["get", `${API}/tasks/${task.id}/summaries`, undefined],
        ["post", `${API}/tasks/${task.id}/summaries`, { body: "Outside note", outcome: "Partial" }],
        ["put", `${API}/tasks/${task.id}/assignee`, toAgent("pipeline-slow")],
        ["put", `${API}/tasks/${task.id}/assignee`, toAda()],
      ] as const) {
        const headers = method === "put" ? as(sessions.outsider, { "If-Match": etag }) : as(sessions.outsider);
        const response = await request[method](url, { headers, data });
        expect(response.status(), `${method.toUpperCase()} ${url}: ${await response.text()}`).toBe(404);
      }
      // The outsider's cancellation did nothing.
      expect((await waitAgentRun(request, sessions.ada, run.id as string, 5_000, () => true)).cancellationRequestedAt).toBeNull();
    } finally {
      await cancelRun(request, run.id as string);
    }
  });

  test("a missing planner context returns the task to Backlog and its delegator with the question, and the memory reaches the stub", async ({ request }) => {
    test.setTimeout(180_000);
    const dockerSkip = dockerSkipReason(STUB_CONTAINER);
    test.skip(dockerSkip !== null, dockerSkip ?? "");
    const { task } = await readyTask(request, "pipeline-missing");
    const note = await request.post(`${API}/tasks/${task.id}/summaries`, { headers: as(sessions.ada), data: { body: "Earlier hand-over note for the memory prompt.", outcome: "Partial" } });
    expect(note.status(), await note.text()).toBe(201);
    const queued = await handOver(request, task.id, "pipeline-missing");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 90_000);
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "MissingContext", hasProposal: false });
    expect(stageTrail(run)).toEqual([["Planner", "MissingContext"]]);

    const after = (await apiGetTask(request, sessions.ada, task.id)).task;
    expect(after).toMatchObject({ status: "Backlog", assignee: { kind: "Human", userId: sessions.ada.userId }, blocked: null, workingBranch: "e2e/pipeline" });
    const handBack = (after.reassignments as Json[]).at(-1)!;
    expect(handBack).toMatchObject({ from: { kind: "Agent" }, to: { kind: "Human", userId: sessions.ada.userId }, by: { kind: "Agent" } });
    expect(handBack.contextNote).toContain("Question: Which file holds the greeting text?");

    expect((await summaries(request, task.id)).find((summary) => summary.runId === queued.id)).toMatchObject({ author: { kind: "Agent" }, outcome: "Partial" });
    // C25: the memory section (the hand-over plus the earlier note) reached the model call.
    expect(stubMemoryHash(task.key as string)).toMatch(/^[0-9a-f]{16}$/);
  });

  test("a first assignment to the agent is accepted with 202 and records the assignment", async ({ request }) => {
    test.setTimeout(120_000);
    const { task } = await readyTask(request, "pipeline-slow", false);
    expect(task.assignee).toBeNull();
    const queued = await handOver(request, task.id, "pipeline-slow");
    expect(queued).toMatchObject({ kind: "Pipeline", status: "Queued" });
    const activity = await apiActivity(request, sessions.ada, task.id);
    expect(activity.map((entry) => entry.type)).toEqual(expect.arrayContaining(["Assigned", "AgentHandover", "AgentRunQueued"]));
    expect(activity.map((entry) => entry.type)).not.toContain("Reassigned");
    expect((await cancelRun(request, queued.id as string)).status).toBe("Cancelled");
  });

  const retryRun = (request: APIRequestContext, runId: string, data?: Json) =>
    request.post(`${API}/agent-runs/${runId}/retry`, { headers: as(sessions.ada), data });
  async function finished(request: APIRequestContext, marker: string, status: string) {
    const { task } = await readyTask(request, marker);
    const queued = await handOver(request, task.id, marker);
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run, JSON.stringify(run)).toMatchObject({ status });
    return { task, run };
  }
  async function blockAction(request: APIRequestContext, taskId: string, action: "block" | "unblock") {
    const res = await request.post(`${API}/tasks/${taskId}/${action}`, {
      headers: as(sessions.ada, { "If-Match": await etagNow(request, taskId) }),
      data: action === "block" ? { reason: "A person says wait." } : undefined,
    });
    expect(res.status(), await res.text()).toBe(200);
  }

  test("pipeline retry after escalation clears agent-set block and passes", async ({ request }) => {
    test.setTimeout(300_000);
    const { task, run } = await finished(request, "pipeline-retry-pass", "Escalated");
    expect((await apiGetTask(request, sessions.ada, task.id)).task.blocked).toMatchObject({ setByAgent: true });
    const response = await retryRun(request, run.id);
    expect(response.status(), await response.text()).toBe(202);
    const retried = (await response.json()) as Json;
    expect(retried).toMatchObject({ kind: "Pipeline", trigger: "Retry", retryOf: run.id });
    expect((await apiGetTask(request, sessions.ada, task.id)).task.blocked).toBeNull();
    const passed = await waitAgentRun(request, sessions.ada, retried.id as string, 180_000);
    expect(passed, JSON.stringify(passed)).toMatchObject({ status: "Succeeded", hasProposal: true });
    expect(stageTrail(passed)[0]).toEqual(["Planner", "Pass"]);
    expect((await apiGetTask(request, sessions.ada, task.id)).task.status).toBe("Review");
    expect((await apiActivity(request, sessions.ada, task.id)).filter((e) => e.type === "AgentRunRetried")).toHaveLength(1);
  });

  test("pipeline retry refused with human-set block", async ({ request }) => {
    test.setTimeout(240_000);
    const { task, run } = await finished(request, "pipeline-bad-edit", "Escalated");
    await blockAction(request, task.id, "unblock");
    await blockAction(request, task.id, "block");
    await problem(await retryRun(request, run.id), 409, "Tasks.Blocked");
    expect((await apiGetTask(request, sessions.ada, task.id)).task.blocked).toMatchObject({ setByAgent: false });
  });

  test("pipeline retry refused for a non-latest run", async ({ request }) => {
    test.setTimeout(300_000);
    const { run } = await finished(request, "pipeline-bad-edit", "Escalated");
    const second = await retryRun(request, run.id);
    expect(second.status(), await second.text()).toBe(202);
    await waitAgentRun(request, sessions.ada, (await second.json()).id, 180_000);
    await problem(await retryRun(request, run.id), 409, "Agents.RunNotRetryable");
  });

  test("retry instruction is in task memory", async ({ request }) => {
    test.setTimeout(300_000);
    const { task, run } = await finished(request, "pipeline-retry-pass", "Escalated");
    const response = await retryRun(request, run.id, { additionalInstruction: "  Match the greeting exactly.  " });
    expect(response.status(), await response.text()).toBe(202);
    await waitAgentRun(request, sessions.ada, (await response.json()).id, 180_000);
    const note = (await summaries(request, task.id)).find((s) => String(s.body).startsWith("Retry instruction:"));
    expect(note).toMatchObject({ body: "Retry instruction: Match the greeting exactly.", outcome: "Partial", author: { kind: "Human", userId: sessions.ada.userId } });
  });

  test("failed run exposes failureDetail", async ({ request }) => {
    test.setTimeout(240_000);
    const { run } = await finished(request, "pipeline-bad-edit", "Escalated");
    expect(run.failureDetail).toMatch(/^Edit #\d+ \(README\): /);
    expect(String(run.failureDetail).length).toBeLessThanOrEqual(500);
    expect(run.reason).toEqual(expect.any(String));
  });

  test("whole-file edit passes", async ({ request }) => {
    test.setTimeout(240_000);
    const { run } = await finished(request, "pipeline-whole-file", "Succeeded");
    const proposal = (await (await request.get(`${API}/agent-runs/${run.id}/proposal`, { headers: as(sessions.ada) })).json()) as Json;
    expect((proposal.files as Json[]).map((file) => file.path)).toEqual(["README"]);
    expect(proposal.diff).toContain("+TaskPilot end-to-end fixture note.");
    expect(proposal.diff).toContain("-Hello World!");
  });

  test("assign to agent without context note", async ({ request }) => {
    test.setTimeout(180_000);
    const { task } = await readyTask(request, "pipeline-slow", false);
    const response = await putAssignee(request, task.id, as(sessions.ada, { "If-Match": await etagNow(request, task.id) }),
      { assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", instruction: "Implement it [stub:pipeline-slow]." });
    expect(response.status(), await response.text()).toBe(202);
    const run = (await response.json()) as Json;
    const history = (await apiGetTask(request, sessions.ada, task.id)).task.reassignments as Json[];
    for (const entry of history) expect(entry.contextNote).toBeNull();
    await waitAgentRun(request, sessions.ada, run.id as string, 30_000, (r) => r.status === "Running");
    expect((await cancelRun(request, run.id as string)).status).toBe("Cancelled");
  });

  test("human reassign without context note", async ({ request }) => {
    const project = await throwaway(request);
    const created = await apiCreateTask(request, sessions.ada, project.id, `Reassign without note ${Date.now()}`);
    const first = await apiAssign(request, sessions.ada, created.task.id, created.etag, sessions.ada.userId, { workingBranch: "e2e/pipeline" });
    const second = await apiAssign(request, sessions.ada, created.task.id, first.etag, sessions.grace.userId, { workingBranch: "e2e/pipeline" });
    expect(second.task.assignee).toMatchObject({ userId: sessions.grace.userId });
    expect((second.task.reassignments as Json[]).at(-1)).toMatchObject({ contextNote: null });
  });
});
