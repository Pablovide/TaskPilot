import { expect, test, type APIRequestContext } from "@playwright/test";
import {
  API, FULL_ENABLED, FULL_SKIP_REASON, STATIC_LINE, WORKER_CONTAINER, apiActivity, apiGetTask, archiveProject, as, createThrowawayProject,
  dockerSkipReason, expectPatchApplies, handOverNewTask, kanbanSessions, linkPublicRepository, outboundSkipReason, restartWorker,
  restoreProvider, useStubProvider, waitAgentRun, type ApiSession, type Json, type ThrowawayProject,
} from "./support";

// Full pipeline profile through the API (9b, F8) with the deterministic stub. Opt-in: start api and worker with
// docker-compose.e2e-full.yml and set E2E_PIPELINE_FULL=1. Restarts the Worker, so nothing else may run beside it.
const RUN_TIMEOUT_MS = 120_000;
const FIRST_NOTES = "Update the README greeting in place and create the TaskPilot E2E note.";
const REVISED_NOTES = "Use the existing README greeting and add the fixture note as a separate documentation file.";
const TEST_PASS = "The changed README and fixture note match the requested content and paths.";
const TEST_BOUNCE = "The README edit does not yet include the required reworked greeting text.";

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
    await linkPublicRepository(request, ada, project.id);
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

test.beforeEach(() => {
  test.setTimeout(240_000);
  test.skip(networkSkip !== null, networkSkip ?? "");
});

const trail = (run: Json) => (run.stages as Json[]).map((s) => `${s.stage}:${s.outcome}`);
const details = (run: Json, stage: string) => (run.stages as Json[]).filter((s) => s.stage === stage).map((s) => s.detail as Json);

async function runScenario(request: APIRequestContext, marker: string) {
  const task = await handOverNewTask(request, ada, project!.id, marker);
  expect(task.run, "api and worker run with docker-compose.e2e-full.yml").toMatchObject({ kind: "Pipeline", profile: "Full" });
  const run = await waitAgentRun(request, ada, task.run.id as string, RUN_TIMEOUT_MS);
  return { task, run };
}

async function getProposal(request: APIRequestContext, runId: string) {
  const res = await request.get(`${API}/agent-runs/${runId}/proposal`, { headers: as(ada) });
  expect(res.status(), await res.text()).toBe(200);
  return (await res.json()) as Json;
}

/** The parsed data of the task's entries of one type, oldest first. */
const entries = async (request: APIRequestContext, taskId: string, type: string) =>
  (await apiActivity(request, ada, taskId)).filter((e) => e.type === type).map((e) => JSON.parse(e.data) as Json).reverse();

test("the pass path runs the five stages and its proposal has the design notes and the static line", async ({ request }) => {
  const { task, run } = await runScenario(request, "pipeline-full-pass");
  expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", profile: "Full", nextStage: null, hasProposal: true, reviewCycles: 0, testCycles: 0 });
  expect(trail(run)).toEqual(["Planner:Pass", "Architect:Pass", "Implementer:Pass", "Reviewer:Pass", "Tester:Pass"]);
  expect((run.stages as Json[]).map((s) => s.promptTemplate)).toEqual(["planner.v1", "architect.v1", "implementer.v3", "reviewer.v2", "tester.v1"]);
  expect(details(run, "Architect")).toMatchObject([{ architect: { designNotes: FIRST_NOTES } }]);
  // C8: the stage detail is the tester's own text; only the proposal has the fixed line.
  expect(details(run, "Tester")).toMatchObject([{ tester: { outcome: "Pass", testSummary: TEST_PASS } }]);
  expect((await apiGetTask(request, ada, task.id)).task).toMatchObject({ status: "Review", assignee: { kind: "Agent" }, blocked: null });

  const proposal = await getProposal(request, run.id);
  expect(proposal).toMatchObject({ designNotes: FIRST_NOTES, testSummary: `${STATIC_LINE}\n\n${TEST_PASS}`, baseCommit: run.baseCommit });
  const patch = await request.get(`${API}/agent-runs/${run.id}/proposal/patch`, { headers: as(ada) });
  expect(patch.status(), await patch.text()).toBe(200);
  const body = await patch.body();
  expect(body.toString("utf8")).toBe(proposal.diff);
  expectPatchApplies(body, proposal.baseCommit);

  expect((await entries(request, task.id, "AgentStageCompleted")).map((d) => d.stage)).toEqual(["Planner", "Architect", "Implementer", "Reviewer", "Tester"]);
  expect(await entries(request, task.id, "AgentRunFinished")).toMatchObject([{ testCycles: 0 }]);
  const summaries = await request.get(`${API}/tasks/${task.id}/summaries`, { headers: as(ada) });
  const summary = ((await summaries.json()) as Json).items.find((s: Json) => s.runId === run.id) as Json;
  expect(summary).toMatchObject({ outcome: "Completed", author: { kind: "Agent" } });
  expect(summary.body).toContain(`Design: ${FIRST_NOTES}`);
  expect(summary.body).toContain(STATIC_LINE);
});

test("a design bounce goes back through the architect and the proposal has the revised notes", async ({ request }) => {
  const { task, run } = await runScenario(request, "pipeline-full-design");
  expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", hasProposal: true, reviewCycles: 1, testCycles: 0 });
  expect(trail(run)).toEqual([
    "Planner:Pass", "Architect:Pass", "Implementer:Pass", "Reviewer:Bounce", "Architect:Pass", "Implementer:Pass", "Reviewer:Pass", "Tester:Pass",
  ]);
  expect(details(run, "Architect").map((d) => d.architect.designNotes)).toEqual([FIRST_NOTES, REVISED_NOTES]);
  const proposal = await getProposal(request, run.id);
  expect(proposal.designNotes).toBe(REVISED_NOTES);
  expect(proposal.diff).toContain("+TaskPilot reworked greeting.");
  expect((await apiGetTask(request, ada, task.id)).task.status).toBe("Review");
});

test("a tester bounce goes to the implementer, then the reviewer and the tester again", async ({ request }) => {
  const { task, run } = await runScenario(request, "pipeline-full-test-bounce");
  expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", hasProposal: true, reviewCycles: 0, testCycles: 1 });
  expect(trail(run)).toEqual([
    "Planner:Pass", "Architect:Pass", "Implementer:Pass", "Reviewer:Pass", "Tester:Bounce", "Implementer:Pass", "Reviewer:Pass", "Tester:Pass",
  ]);
  expect(details(run, "Tester").map((d) => d.tester)).toMatchObject([
    { outcome: "Bounce", testSummary: TEST_BOUNCE }, { outcome: "Pass", testSummary: TEST_PASS },
  ]);
  const proposal = await getProposal(request, run.id);
  expect(proposal.testSummary).toBe(`${STATIC_LINE}\n\n${TEST_PASS}`);
  expect(proposal.diff).toContain("+TaskPilot reworked greeting.");
  expect(await entries(request, task.id, "AgentRunFinished")).toMatchObject([{ testCycles: 1 }]);
  expect((await apiGetTask(request, ada, task.id)).task.status).toBe("Review");
});

test("the fourth tester bounce escalates TestLoopLimit, blocks the task and can be retried", async ({ request }) => {
  const { task, run } = await runScenario(request, "pipeline-full-test-loop");
  const loop = ["Implementer:Pass", "Reviewer:Pass", "Tester:Bounce"];
  const expected = { status: "Escalated", escalationKind: "TestLoopLimit", hasProposal: false, reviewCycles: 0, testCycles: 3 };
  expect(run, JSON.stringify(run)).toMatchObject(expected);
  expect(trail(run)).toEqual(["Planner:Pass", "Architect:Pass", ...loop, ...loop, ...loop, ...loop]);
  // The model's text never reaches the reason (C11).
  expect(run.reason).toEqual(expect.any(String));
  expect(run.reason).not.toContain(TEST_BOUNCE);
  const blocked = (await apiGetTask(request, ada, task.id)).task;
  expect(blocked).toMatchObject({ status: "Doing", assignee: { kind: "Agent" }, blocked: { setByAgent: true } });

  const retry = await request.post(`${API}/agent-runs/${run.id}/retry`, { headers: as(ada) });
  expect(retry.status(), await retry.text()).toBe(202);
  const queued = (await retry.json()) as Json;
  expect(queued).toMatchObject({ profile: "Full", trigger: "Retry", retryOf: run.id, reviewCycles: 0, testCycles: 0 });
  // The scenario bounces for ever: the new run starts from the planner with counters of its own and ends in the same way.
  const second = await waitAgentRun(request, ada, queued.id as string, RUN_TIMEOUT_MS);
  expect(second, JSON.stringify(second)).toMatchObject(expected);
  expect(trail(second)).toEqual(trail(run));
});

test("a Worker restart in the middle of a run resumes at the next stage", async ({ request }) => {
  test.setTimeout(300_000);
  const dockerSkip = dockerSkipReason(WORKER_CONTAINER);
  test.skip(dockerSkip !== null, dockerSkip ?? "");
  // Every stage of this scenario takes 8 s, so the restart falls inside the implementer's call.
  const task = await handOverNewTask(request, ada, project!.id, "pipeline-slow");
  const before = await waitAgentRun(request, ada, task.run.id as string, 60_000, (run) => run.nextStage === "Implementer");
  expect(before).toMatchObject({ status: "Running", profile: "Full", attempt: 1 });
  expect(trail(before)).toEqual(["Planner:Pass", "Architect:Pass"]);
  restartWorker();
  const run = await waitAgentRun(request, ada, task.run.id as string, 240_000);
  expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", attempt: 2, nextStage: null, hasProposal: true });
  // Nothing recorded runs again, and the recorded stages are the same rows.
  expect(trail(run)).toEqual(["Planner:Pass", "Architect:Pass", "Implementer:Pass", "Reviewer:Pass", "Tester:Pass"]);
  expect((run.stages as Json[]).slice(0, 2)).toEqual(before.stages);
  expect((await getProposal(request, run.id)).designNotes).toBe(FIRST_NOTES);
});
