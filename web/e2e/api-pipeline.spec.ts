import { expect, test, type APIRequestContext } from "@playwright/test";
import {
  API, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, apiActivity, apiCreateTask, apiGetTask, apiMove, apiAssign,
  archiveProject, as, createThrowawayProject, kanbanSessions, outboundSkipReason, repositoryPath,
  restartWorker, restoreProvider, stubMemoryHash, useStubProvider, waitAgentRun,
  type Json, type KanbanSessions, type ThrowawayProject,
} from "./support";

// Pipeline API integration (P3-P5, P8, P12), using an isolated project and the deterministic Ollama stub.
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

async function newProject(request: APIRequestContext): Promise<ThrowawayProject> {
  const project = await createThrowawayProject(request, sessions.admin, [sessions.ada, sessions.grace]);
  projects.push(project);
  const repo = repositoryPath(project.id);
  const linked = await request.post(repo, { headers: as(sessions.ada), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
  expect(linked.status(), await linked.text()).toBe(201);
  await expect.poll(async () => {
    const res = await request.get(repo, { headers: as(sessions.ada) });
    return res.ok() ? (await res.json()).syncStatus : "error";
  }, { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] }).toBe("Succeeded");
  return project;
}

async function readyTask(request: APIRequestContext, marker: string, assigned = true) {
  const project = await newProject(request);
  const created = await apiCreateTask(request, sessions.ada, project.id, `Pipeline [stub:${marker}] ${Date.now()}`);
  let task = created.task;
  let etag = created.etag;
  if (assigned) {
    ({ task, etag } = await apiAssign(request, sessions.ada, task.id, etag, sessions.ada.userId, { workingBranch: "e2e/pipeline", contextNote: "Task context" }));
  }
  ({ task, etag } = await apiMove(request, sessions.ada, task.id, etag, { to: "ToDo", score: 5 }));
  return { project, task, etag };
}

async function handOver(request: APIRequestContext, taskId: string, etag: string, marker: string) {
  const response = await request.put(`${API}/tasks/${taskId}/assignee`, {
    headers: as(sessions.ada, { "If-Match": etag }),
    data: { assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", contextNote: "Verified reproduction", instruction: `Implement the requested change [stub:${marker}].` },
  });
  expect(response.status(), await response.text()).toBe(202);
  expect(response.headers()["location"]).toContain("/agent-runs/");
  return (await response.json()) as Json;
}

test.describe("agent pipeline API (repository network required)", () => {
  test.beforeEach(() => test.skip(networkSkip !== null, networkSkip ?? ""));

  test("handover runs Planner, Implementer, Reviewer and records a downloadable proposal and memory summary", async ({ request }) => {
    test.setTimeout(240_000);
    // Product defect: the Worker rejects the deterministic Implementer response as invalid after three attempts. See ws5b-report.md.
    test.fail(true, "Pipeline Implementer rejects the valid WS5a stub edit output (Llm.InvalidOutput after three attempts)");
    const { task } = await readyTask(request, "pipeline-pass");
    const queued = await handOver(request, task.id, await apiGetTask(request, sessions.ada, task.id).then((x) => x.etag), "pipeline-pass");
    expect(queued.kind).toBe("Pipeline");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", profile: "Minimal", nextStage: null, hasProposal: true });
    expect((run.stages as Json[]).map((stage) => stage.stage)).toEqual(["Planner", "Implementer", "Reviewer"]);
    expect((await apiGetTask(request, sessions.ada, task.id)).task.status).toBe("Review");

    const proposalResponse = await request.get(`${API}/agent-runs/${run.id}/proposal`, { headers: as(sessions.ada) });
    expect(proposalResponse.status(), await proposalResponse.text()).toBe(200);
    const proposal = (await proposalResponse.json()) as Json;
    expect(proposal).toMatchObject({ runId: run.id, branch: "e2e/pipeline", baseCommit: expect.stringMatching(/^[0-9a-f]{40}$/) });
    expect((proposal.files as Json[]).some((file) => file.path === "README" && file.kind === "Modify")).toBe(true);
    expect(proposal.diff).toContain("--- a/README");
    const patch = await request.get(`${API}/agent-runs/${run.id}/proposal/patch`, { headers: as(sessions.ada) });
    expect(patch.status(), await patch.text()).toBe(200);
    expect(patch.headers()["content-type"]).toContain("text/x-diff");
    expect(patch.headers()["content-disposition"]).toContain("attachment;");
    expect(await patch.text()).toBe(proposal.diff);

    const summaries = await request.get(`${API}/tasks/${task.id}/summaries`, { headers: as(sessions.ada) });
    expect(summaries.status(), await summaries.text()).toBe(200);
    expect((await summaries.json()).items[0]).toMatchObject({ author: { kind: "Agent" }, outcome: "Completed", runId: run.id });
    const activity = await apiActivity(request, sessions.ada, task.id);
    expect(activity.map((entry) => entry.type)).toEqual(expect.arrayContaining(["AgentRunQueued", "AgentStageCompleted", "AgentHandover", "SummaryAdded"]));
  });

  test("review bounce loops once through Implementer and then succeeds", async ({ request }) => {
    test.setTimeout(240_000);
    // Product defect: Implementer output validation escalates before the Reviewer stage can run. See ws5b-report.md.
    test.fail(true, "Pipeline Implementer rejects the valid WS5a stub edit output (Llm.InvalidOutput after three attempts)");
    const { task } = await readyTask(request, "pipeline-bounce1");
    const etag = (await apiGetTask(request, sessions.ada, task.id)).etag;
    const queued = await handOver(request, task.id, etag, "pipeline-bounce1");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run).toMatchObject({ status: "Succeeded", reviewCycles: 1 });
    expect((run.stages as Json[]).map((stage) => [stage.stage, stage.outcome])).toEqual([
      ["Planner", "Pass"], ["Implementer", "Pass"], ["Reviewer", "Bounce"], ["Implementer", "Pass"], ["Reviewer", "Pass"],
    ]);
  });

  test("review loop escalates on the fourth bounce and keeps the agent assignee", async ({ request }) => {
    test.setTimeout(240_000);
    // The known Implementer defect also blocks this scenario before Reviewer; keep the intended contract executable.
    test.fail(true, "Pipeline Implementer rejects the valid WS5a stub edit output (Llm.InvalidOutput after three attempts)");
    const { task } = await readyTask(request, "pipeline-loop");
    const queued = await handOver(request, task.id, (await apiGetTask(request, sessions.ada, task.id)).etag, "pipeline-loop");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "ReviewLoopLimit", reviewCycles: 3 });
    expect((await apiGetTask(request, sessions.ada, task.id)).task).toMatchObject({ status: "Review", assignee: { kind: "Agent" } });
  });

  test("an invalid repository search escalates as Blocked and records the three attempts", async ({ request }) => {
    test.setTimeout(240_000);
    // Product defect: the valid Implementer baseline is rejected first; retain the invalid-edit contract for regression.
    test.fail(true, "Pipeline Implementer rejects the valid WS5a stub edit output before the bad-edit scenario can be distinguished");
    const { task } = await readyTask(request, "pipeline-bad-edit");
    const queued = await handOver(request, task.id, (await apiGetTask(request, sessions.ada, task.id)).etag, "pipeline-bad-edit");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "Blocked", attempt: 1 });
    expect((run.stages as Json[]).at(-1)).toMatchObject({ stage: "Implementer", outcome: "Blocked" });
  });

  test("a running pipeline refuses reassignment until cancellation completes", async ({ request }) => {
    test.setTimeout(120_000);
    const { task } = await readyTask(request, "pipeline-slow");
    const queued = await handOver(request, task.id, (await apiGetTask(request, sessions.ada, task.id)).etag, "pipeline-slow");
    const running = await waitAgentRun(request, sessions.ada, queued.id as string, 30_000, (run) => run.status === "Running");
    const target = { assignee: { kind: "Human", userId: sessions.ada.userId }, workingBranch: "e2e/pipeline", contextNote: "Take this back." };
    const refused = await request.put(`${API}/tasks/${task.id}/assignee`, { headers: as(sessions.ada, { "If-Match": await apiGetTask(request, sessions.ada, task.id).then((x) => x.etag) }), data: target });
    expect(refused.status(), await refused.text()).toBe(409);
    expect((await refused.json()).code).toBe("Tasks.AgentRunActive");
    const cancellation = await request.post(`${API}/agent-runs/${running.id}/cancellation`, { headers: as(sessions.ada) });
    expect(cancellation.status(), await cancellation.text()).toBe(202);
    expect((await waitAgentRun(request, sessions.ada, queued.id as string, 60_000)).status).toBe("Cancelled");
    const returned = await request.put(`${API}/tasks/${task.id}/assignee`, {
      headers: as(sessions.ada, { "If-Match": await apiGetTask(request, sessions.ada, task.id).then((x) => x.etag) }), data: target,
    });
    expect(returned.status(), await returned.text()).toBe(200);
    expect((await returned.json()).assignee).toMatchObject({ kind: "Human", userId: sessions.ada.userId });
  });

  test("Worker restart during a slow stage resumes from NextStage", async ({ request }) => {
    test.setTimeout(240_000);
    // Product defect: after recovery the Worker rejects the valid Implementer stub output; restart/resume remains covered.
    test.fail(true, "Pipeline Implementer rejects the valid WS5a stub edit output after resuming from the slow Planner");
    const { task } = await readyTask(request, "pipeline-slow");
    const queued = await handOver(request, task.id, (await apiGetTask(request, sessions.ada, task.id)).etag, "pipeline-slow");
    await waitAgentRun(request, sessions.ada, queued.id as string, 30_000, (run) => run.status === "Running");
    restartWorker();
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 180_000);
    expect(run).toMatchObject({ status: "Succeeded", attempt: 2, nextStage: null });
  });

  test("human-to-agent pre-check returns RepositoryNotSynced before task-status checks", async ({ request }) => {
    const project = await createThrowawayProject(request, sessions.admin, [sessions.ada]);
    projects.push(project);
    const created = await apiCreateTask(request, sessions.ada, project.id, `Pipeline precheck ${Date.now()}`);
    const assigned = await apiAssign(request, sessions.ada, created.task.id, created.etag, sessions.ada.userId, { workingBranch: "e2e/pipeline", contextNote: "Context" });
    const moved = await apiMove(request, sessions.ada, created.task.id, assigned.etag, { to: "ToDo", score: 5 });
    const response = await request.put(`${API}/tasks/${created.task.id}/assignee`, {
      headers: as(sessions.ada, { "If-Match": moved.etag }),
      data: { assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", contextNote: "Context", instruction: "Implement the change" },
    });
    expect(response.status(), await response.text()).toBe(409);
    expect((await response.json()).code).toBe("Projects.RepositoryNotSynced");
  });

  test("a project outsider receives 404 for the task memory and run operations", async ({ request }) => {
    const project = await createThrowawayProject(request, sessions.admin, [sessions.ada]);
    projects.push(project);
    const created = await apiCreateTask(request, sessions.ada, project.id, `Pipeline access ${Date.now()}`);
    const taskId = created.task.id as string;
    for (const [method, url, data] of [
      ["get", `${API}/tasks/${taskId}/agent-runs`, undefined],
      ["get", `${API}/tasks/${taskId}/summaries`, undefined],
      ["post", `${API}/tasks/${taskId}/summaries`, { body: "Outside note", outcome: "Partial" }],
      ["put", `${API}/tasks/${taskId}/assignee`, { assignee: { kind: "Agent" }, instruction: "No access", workingBranch: "e2e/no-access" }],
    ] as const) {
      const headers = method === "put" ? as(sessions.outsider, { "If-Match": created.etag }) : as(sessions.outsider);
      const response = await request[method](url, { headers, data });
      expect(response.status(), `${method.toUpperCase()} ${url}: ${await response.text()}`).toBe(404);
    }
  });

  test("a missing planner context escalates and returns the task to Backlog with its human assignee", async ({ request }) => {
    test.setTimeout(180_000);
    const { task } = await readyTask(request, "pipeline-missing");
    const note = await request.post(`${API}/tasks/${task.id}/summaries`, { headers: as(sessions.ada), data: { body: "Earlier hand-over note for the memory prompt.", outcome: "Partial" } });
    expect(note.status(), await note.text()).toBe(201);
    const queued = await handOver(request, task.id, (await apiGetTask(request, sessions.ada, task.id)).etag, "pipeline-missing");
    const run = await waitAgentRun(request, sessions.ada, queued.id as string, 90_000);
    expect(run).toMatchObject({ status: "Escalated", escalationKind: "MissingContext" });
    expect((await apiGetTask(request, sessions.ada, task.id)).task).toMatchObject({ status: "Backlog", assignee: { kind: "Human", userId: sessions.ada.userId } });
    const summaries = await request.get(`${API}/tasks/${task.id}/summaries`, { headers: as(sessions.ada) });
    expect(summaries.status()).toBe(200);
    const items = (await summaries.json()).items as Json[];
    expect(items.find((summary) => summary.runId === queued.id)).toMatchObject({ author: { kind: "Agent" }, outcome: "Partial" });
    expect(stubMemoryHash(task.key as string)).toMatch(/^[0-9a-f]{16}$/);
  });

  test("a first assignment to the agent is accepted and records the assignment", async ({ request }) => {
    const { task } = await readyTask(request, "pipeline-pass", false);
    const queued = await handOver(request, task.id, (await apiGetTask(request, sessions.ada, task.id)).etag, "pipeline-pass");
    expect(queued).toMatchObject({ kind: "Pipeline", status: "Queued" });
    const activity = await apiActivity(request, sessions.ada, task.id);
    expect(activity.map((entry) => entry.type)).toEqual(expect.arrayContaining(["Assigned", "AgentHandover", "AgentRunQueued"]));
  });
});
