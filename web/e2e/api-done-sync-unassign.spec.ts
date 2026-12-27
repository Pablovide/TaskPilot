import { expect, test, type APIRequestContext } from "@playwright/test";
import {
  API, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, WORKER_CONTAINER, apiActivity, apiAssign, apiCreateTask, apiGetTask, apiMove, archiveProject, as,
  createThrowawayProject, dockerSkipReason, handledRepositoryMessages, kanbanSessions, outboundSkipReason, repositoryPath, restoreProvider, useStubProvider,
  waitAgentRun, type Json, type KanbanSessions, type ThrowawayProject,
} from "./support";

// Sync on Done (S1, ADR 0160) and unassign on Backlog / ToDo (S2, ADR 0158) against the running stack, each test in a project of its
// own. Uses the stub provider and repository syncs: suite group 1.
let s: KanbanSessions;
let provider: Json | null = null;
let noNetwork: string | null = null;
const noWorkerLog = dockerSkipReason(WORKER_CONTAINER);
const projects: ThrowawayProject[] = [];

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  s = await kanbanSessions(request);
  noNetwork = await outboundSkipReason(request);
  provider = await useStubProvider(request, s.admin);
  await request.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!s) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, s.admin, provider);
  for (const p of projects) await archiveProject(request, s.admin, p.id);
  await request.dispose();
});

type Status = "Backlog" | "ToDo" | "Doing" | "Review" | "Done";
const FORWARD: Status[] = ["ToDo", "Doing", "Review", "Done"];

async function newProject(request: APIRequestContext) {
  const project = await createThrowawayProject(request, s.admin, [s.ada, s.grace]);
  projects.push(project);
  return project;
}

/** A task assigned to Ada in `status`; the assignee is given after the promotion, which would remove it. */
async function taskIn(request: APIRequestContext, projectId: string, status: Status, title = `Unassign ${status} ${Date.now()}`) {
  const created = await apiCreateTask(request, s.ada, projectId, title);
  const id = created.task.id as string;
  let etag = created.etag;
  // Through Grace: only a reassignment stores the working branch.
  const assign = async () => {
    etag = (await apiAssign(request, s.ada, id, etag, s.grace.userId)).etag;
    etag = (await apiAssign(request, s.ada, id, etag, s.ada.userId, { workingBranch: "e2e/kept" })).etag;
  };
  if (status === "Backlog") await assign();
  for (const to of FORWARD.slice(0, FORWARD.indexOf(status) + 1)) {
    etag = (await apiMove(request, s.ada, id, etag, { to, ...(to === "ToDo" ? { score: 3 } : {}) })).etag;
    if (to === "ToDo") await assign();
  }
  return { id, etag };
}

/** The parsed `data` of the task's entries of one type, newest first. */
async function entries(request: APIRequestContext, taskId: string, type: string): Promise<Json[]> {
  return (await apiActivity(request, s.ada, taskId)).filter((e) => e.type === type).map((e) => ({ ...(JSON.parse(e.data) as Json), actor: e.actor }));
}

async function getLink(request: APIRequestContext, projectId: string) {
  const res = await request.get(repositoryPath(projectId), { headers: as(s.ada) });
  expect(res.status(), await res.text()).toBe(200);
  return (await res.json()) as Json;
}

async function syncedAfter(request: APIRequestContext, projectId: string, previous: string | null) {
  let link: Json = {};
  await expect.poll(async () => {
    link = await getLink(request, projectId);
    return link.syncStatus === "Succeeded" && link.lastSyncedAt !== previous ? "synced" : `${link.syncStatus} ${link.lastSyncError ?? ""}`;
  }, { timeout: SYNC_TIMEOUT_MS, intervals: [250, 500, 1000] }).toBe("synced");
  return link;
}

async function linkedProject(request: APIRequestContext) {
  const project = await newProject(request);
  const linked = await request.post(repositoryPath(project.id), { headers: as(s.ada), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
  expect(linked.status(), await linked.text()).toBe(201);
  return { id: project.id, first: await syncedAfter(request, project.id, null) };
}

test.describe("repository sync on Done (needs outbound network)", () => {
  test.beforeEach(() => {
    test.setTimeout(3 * SYNC_TIMEOUT_MS);
    test.skip(noNetwork !== null, noNetwork ?? "");
  });

  test("Review to Done queues a sync that succeeds", async ({ request }) => {
    const project = await linkedProject(request);
    const task = await taskIn(request, project.id, "Review");
    // The way to Review queued nothing.
    expect(await getLink(request, project.id)).toMatchObject({ syncStatus: "Succeeded", lastSyncedAt: project.first.lastSyncedAt });
    const done = await apiMove(request, s.ada, task.id, task.etag, { to: "Done" });
    expect(done.task).toMatchObject({ status: "Done", assignee: { userId: s.ada.userId } });
    const link = await syncedAfter(request, project.id, project.first.lastSyncedAt);
    expect(Date.parse(link.lastSyncedAt)).toBeGreaterThan(Date.parse(project.first.lastSyncedAt));
    expect(link).toMatchObject({ headCommit: project.first.headCommit, lastSyncError: null });
    expect(await entries(request, task.id, "RepositorySyncRequested")).toEqual([
      { v: 1, coalesced: false, actor: expect.objectContaining({ userId: s.ada.userId }) },
    ]);
  });

  test("two quick Done moves produce one sync", async ({ request }) => {
    test.skip(noWorkerLog !== null, noWorkerLog ?? "");
    const project = await linkedProject(request);
    const a = await taskIn(request, project.id, "Review", "Coalesce A");
    const b = await taskIn(request, project.id, "Review", "Coalesce B");
    // C12: messages are counted in the Worker log; the timeline shows the requests, coalesced ones included.
    expect(handledRepositoryMessages(project.id), "only the sync of the new link").toHaveLength(1);
    const moves = await Promise.all([a, b].map((t) => apiMove(request, s.ada, t.id, t.etag, { to: "Done" })));
    for (const m of moves) expect(m.task.status).toBe("Done");
    await syncedAfter(request, project.id, project.first.lastSyncedAt);
    // A second message would follow at once: the queue is drained before the count.
    await new Promise((resolve) => setTimeout(resolve, 5_000));
    expect(handledRepositoryMessages(project.id)).toHaveLength(2);
    const requested = (await Promise.all([a, b].map((t) => entries(request, t.id, "RepositorySyncRequested")))).flat();
    expect(requested.map((r) => r.coalesced).sort()).toEqual([false, true]);
  });

  test("reopening a Done task queues no sync", async ({ request }) => {
    const project = await linkedProject(request);
    let synced = project.first;
    const done: { to: "ToDo" | "Backlog"; id: string; etag: string }[] = [];
    for (const to of ["ToDo", "Backlog"] as const) {
      done.push({ to, ...(await taskIn(request, project.id, "Done")) });
      synced = await syncedAfter(request, project.id, synced.lastSyncedAt);
    }
    for (const { to, id, etag } of done) expect((await apiMove(request, s.ada, id, etag, { to })).task.status).toBe(to);
    // A queued sync would be visible at once, and would change lastSyncedAt later.
    for (let i = 0; i < 8; i++) {
      expect(await getLink(request, project.id)).toMatchObject({ syncStatus: "Succeeded", lastSyncedAt: synced.lastSyncedAt });
      await new Promise((resolve) => setTimeout(resolve, 500));
    }
  });
});

test("Done without a repository works and syncs nothing", async ({ request }) => {
  const project = await newProject(request);
  const task = await taskIn(request, project.id, "Review");
  expect((await apiMove(request, s.ada, task.id, task.etag, { to: "Done" })).task.status).toBe("Done");
  const res = await request.get(repositoryPath(project.id), { headers: as(s.ada) });
  expect(res.status()).toBe(404);
  expect(((await res.json()) as Json).code).toBe("Projects.RepositoryNotLinked");
  expect(await entries(request, task.id, "RepositorySyncRequested")).toEqual([]);
  if (noWorkerLog === null) {
    await new Promise((resolve) => setTimeout(resolve, 3_000));
    expect(handledRepositoryMessages(project.id)).toEqual([]);
  }
});

test("every move into Backlog or ToDo unassigns the task", async ({ request }) => {
  const project = await newProject(request);
  const pairs: [Status, Status][] = [
    ["Backlog", "ToDo"], ["ToDo", "Backlog"], ["Doing", "Backlog"], ["Doing", "ToDo"],
    ["Review", "Backlog"], ["Review", "ToDo"], ["Done", "Backlog"], ["Done", "ToDo"],
  ];
  for (const [from, to] of pairs) {
    const task = await taskIn(request, project.id, from);
    const before = (await apiGetTask(request, s.ada, task.id)).task;
    expect(before, `${from} before`).toMatchObject({ assignee: { userId: s.ada.userId }, workingBranch: "e2e/kept" });
    const moved = await apiMove(request, s.ada, task.id, task.etag, { to, ...(from === "Backlog" ? { score: 5 } : {}) });
    // The branch stays, and the unassignment is not a hand-over.
    const expected = { status: to, assignee: null, assigneeDisplayName: null, workingBranch: "e2e/kept", reassignments: before.reassignments };
    expect(moved.task, `${from} -> ${to}`).toMatchObject(expected);
    expect((await apiGetTask(request, s.ada, task.id)).task, `${from} -> ${to}, read again`).toMatchObject(expected);
    // The unassignment follows its move, although both have the same time.
    const [last, previous] = await apiActivity(request, s.ada, task.id);
    expect([last.type, previous.type], `${from} -> ${to}, timeline`).toEqual(["Unassigned", "StatusChanged"]);
    expect(last.occurredAt).toBe(previous.occurredAt);
    expect(JSON.parse(last.data)).toMatchObject({ v: 1, from: { kind: "Human", id: s.ada.userId }, reason: to === "ToDo" ? "MovedToToDo" : "MovedToBacklog" });
  }
});

test("the analyst's promotion to ToDo unassigns the task", async ({ request }) => {
  test.setTimeout(120_000);
  const project = await newProject(request);
  const task = await taskIn(request, project.id, "Backlog", `Promotion [stub:ready] ${Date.now()}`);
  const queued = await request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(s.ada) });
  expect(queued.status(), await queued.text()).toBe(202);
  expect((await waitAgentRun(request, s.ada, ((await queued.json()) as Json).id)).status).toBe("Succeeded");
  await expect.poll(async () => (await apiGetTask(request, s.ada, task.id)).task).toMatchObject({ status: "ToDo", score: 5, assignee: null });
  expect(await entries(request, task.id, "Unassigned")).toMatchObject([{ from: { id: s.ada.userId }, reason: "MovedToToDo", actor: { kind: "Agent" } }]);
});

test.describe("agent tasks (needs outbound network)", () => {
  test.beforeEach(() => {
    test.setTimeout(240_000);
    test.skip(noNetwork !== null, noNetwork ?? "");
  });

  /** An unassigned ToDo task that Ada hands to the agent, once its run ended as Escalated. */
  async function escalated(request: APIRequestContext, marker: string) {
    const project = await linkedProject(request);
    const created = await apiCreateTask(request, s.ada, project.id, `Escalated [stub:${marker}] ${Date.now()}`);
    const id = created.task.id as string;
    const { etag } = await apiMove(request, s.ada, id, created.etag, { to: "ToDo", score: 3 });
    const handover = await request.put(`${API}/tasks/${id}/assignee`, {
      headers: as(s.ada, { "If-Match": etag }),
      data: { assignee: { kind: "Agent" }, workingBranch: "e2e/pipeline", instruction: `Implement it [stub:${marker}].` },
    });
    expect(handover.status(), await handover.text()).toBe(202);
    const run = await waitAgentRun(request, s.ada, ((await handover.json()) as Json).id, 120_000);
    expect(run.status, JSON.stringify(run)).toBe("Escalated");
    return { id, run };
  }

  test("missing context hands the task back to the delegator", async ({ request }) => {
    const { id, run } = await escalated(request, "pipeline-missing");
    expect(run.escalationKind).toBe("MissingContext");
    const { task } = await apiGetTask(request, s.ada, id);
    expect(task).toMatchObject({ status: "Backlog", assignee: { kind: "Human", userId: s.ada.userId } });
    expect((task.reassignments as Json[]).at(-1)).toMatchObject({ from: { kind: "Agent" }, to: { kind: "Human", userId: s.ada.userId } });
    expect(await entries(request, id, "Unassigned"), "the escalation is the exception").toEqual([]);
    expect((task.reassignments as Json[]).at(-1)!.contextNote).toContain("Question: Which file holds the greeting text?");
  });

  test("a run cannot be retried after a person moved the agent's task back", async ({ request }) => {
    const { id, run } = await escalated(request, "pipeline-bad-edit");
    const back = await apiMove(request, s.ada, id, (await apiGetTask(request, s.ada, id)).etag, { to: "ToDo" });
    expect(back.task.assignee).toBeNull();
    const retry = await request.post(`${API}/agent-runs/${run.id}/retry`, { headers: as(s.ada) });
    expect(retry.status(), await retry.text()).toBe(409);
    expect(((await retry.json()) as Json).code).toBe("Tasks.AgentNotAssigned");
  });
});
