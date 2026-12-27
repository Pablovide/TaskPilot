import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import { findProjectId, restoreProvider, sharedSession, useStubProvider, waitAgentRun, type ApiSession } from "./support";

// API-level E2E of the Kanban write API (task 3.1) against the running stack. Every test creates its own task
// in a seeded project and depends on no other test's data or order. Credentials come from the environment
// (E2E_ADMIN_*, E2E_MEMBER_PASSWORD / Seed__DemoPassword) with the documented defaults, see support.ts.
const API = "/api/v1";
const PROJECT = "TaskPilot Platform";
const MERGE_PATCH = "application/merge-patch+json";

let admin: ApiSession;
let ada: ApiSession;
let grace: ApiSession;
let outsider: ApiSession;
let projectId: string;

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(150_000); // shared logins (global-setup); a real login only if a token is about to expire, retried on 429
  const ctx = await playwright.request.newContext({ baseURL });
  admin = await sharedSession(ctx, "admin");
  ada = await sharedSession(ctx, "ada");
  grace = await sharedSession(ctx, "grace");
  outsider = await sharedSession(ctx, "outsider");
  projectId = await findProjectId(ctx, admin, PROJECT);
  await ctx.dispose();
});

// eslint-disable-next-line @typescript-eslint/no-explicit-any
type Json = Record<string, any>;
const etagOf = (r: APIResponse) => r.headers()["etag"] as string;
const as = (s: ApiSession, extra: Record<string, string> = {}) => ({ ...s.headers, ...extra });

function uniq(label: string) {
  return `e2e ${label} ${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

async function expectProblem(res: APIResponse, status: number, code: string, withErrors = false) {
  expect(res.status(), await res.text()).toBe(status);
  expect(res.headers()["content-type"]).toContain("application/problem+json");
  const body = (await res.json()) as Json;
  expect(body.code).toBe(code);
  if (withErrors) expect(typeof body.errors).toBe("object");
  return body;
}

async function createTask(request: APIRequestContext, title = uniq("task")) {
  const res = await request.post(`${API}/projects/${projectId}/tasks`, { headers: as(admin), data: { title, description: "d" } });
  expect(res.status(), await res.text()).toBe(201);
  return { task: (await res.json()) as Json, etag: etagOf(res), res };
}

async function getTask(request: APIRequestContext, id: string, s = admin) {
  const res = await request.get(`${API}/tasks/${id}`, { headers: as(s) });
  expect(res.status()).toBe(200);
  return { task: (await res.json()) as Json, etag: etagOf(res) };
}

async function boardCard(request: APIRequestContext, id: string) {
  const res = await request.get(`${API}/projects/${projectId}/board`, { headers: as(admin) });
  expect(res.status()).toBe(200);
  const board = await res.json();
  for (const col of board.columns) {
    const card = col.tasks.find((t: Json) => t.id === id);
    if (card) return { card: card as Json, column: col.status as string };
  }
  throw new Error(`task ${id} not on the board`);
}

// GET task and the project board must both reflect a write: status/column, title, assignee, position, version == ETag.
async function expectConsistent(request: APIRequestContext, id: string, writeEtag: string, expected: Json) {
  const { task, etag } = await getTask(request, id);
  expect(etag).toBe(writeEtag);
  for (const [k, v] of Object.entries(expected)) expect(task[k], `task.${k}`).toEqual(v);
  const { card, column } = await boardCard(request, id);
  expect(`"${card.version}"`).toBe(writeEtag);
  expect(column).toBe(task.status);
  expect(card.status).toBe(task.status);
  expect(card.title).toBe(task.title);
  expect(card.position).toBe(task.position);
  expect(card.assignee).toEqual(task.assignee);
  return task;
}

const move = (request: APIRequestContext, id: string, etag: string, data: Json, s = admin) =>
  request.post(`${API}/tasks/${id}/moves`, { headers: as(s, { "If-Match": etag }), data });

const patchTask = (request: APIRequestContext, id: string, etag: string, data: Json) =>
  request.patch(`${API}/tasks/${id}`, { headers: as(admin, { "If-Match": etag, "Content-Type": MERGE_PATCH }), data });

const assignAda = (request: APIRequestContext, id: string, etag: string) =>
  request.put(`${API}/tasks/${id}/assignee`, {
    headers: as(admin, { "If-Match": etag }),
    data: { assignee: { kind: "Human", userId: ada.userId }, workingBranch: "feat/e2e" },
  });

test.describe("Kanban write API", () => {
  test("full lifecycle: create, edit, reorder, assign, Backlog to Done", async ({ request }) => {
    const title = uniq("life");
    const created = await createTask(request, title);
    expect(created.res.headers()["location"]).toContain(`/tasks/${created.task.id}`);
    expect(created.task.status).toBe("Backlog");
    const id = created.task.id as string;
    let etag = created.etag;
    await expectConsistent(request, id, etag, { title, status: "Backlog" });

    const edit = await patchTask(request, id, etag, { title: `${title} edited`, description: "new description" });
    expect(edit.status(), await edit.text()).toBe(200);
    expect(etagOf(edit)).not.toBe(etag);
    etag = etagOf(edit);
    await expectConsistent(request, id, etag, { title: `${title} edited`, description: "new description" });

    const reorder = await patchTask(request, id, etag, { position: 0.5 });
    expect(reorder.status(), await reorder.text()).toBe(200);
    expect(etagOf(reorder)).not.toBe(etag);
    etag = etagOf(reorder);
    await expectConsistent(request, id, etag, { position: 0.5 });

    const assign = await assignAda(request, id, etag);
    expect(assign.status(), await assign.text()).toBe(200);
    expect(etagOf(assign)).not.toBe(etag);
    etag = etagOf(assign);
    await expectConsistent(request, id, etag, { assignee: { kind: "Human", userId: ada.userId } });

    const steps: Array<[string, Json]> = [
      ["ToDo", { to: "ToDo", score: 5 }],
      ["Doing", { to: "Doing" }],
      ["Review", { to: "Review" }],
      ["Done", { to: "Done" }],
    ];
    for (const [status, data] of steps) {
      const res = await move(request, id, etag, data);
      expect(res.status(), `${status}: ${await res.text()}`).toBe(200);
      expect(etagOf(res)).not.toBe(etag);
      etag = etagOf(res);
      expect((await res.json()).status).toBe(status);
      const t = await expectConsistent(request, id, etag, { status });
      if (status !== "ToDo") {
        expect(t.assignee).toEqual({ kind: "Human", userId: ada.userId });
        continue;
      }
      expect(t.score).toBe(5);
      // The promotion removed the assignee (ADR 0158); Doing needs one again.
      expect(t.assignee).toBeNull();
      const again = await assignAda(request, id, etag);
      expect(again.status(), await again.text()).toBe(200);
      etag = etagOf(again);
    }
  });

  test("invalid transitions answer 409, a missing score 400, Done does not go to Doing or Review", async ({ request }) => {
    const { task, etag } = await createTask(request);
    await expectProblem(await move(request, task.id, etag, { to: "Doing" }), 409, "Tasks.InvalidTransition");
    await expectProblem(await move(request, task.id, etag, { to: "ToDo" }), 400, "Tasks.ScoreRequired", true);

    const done = await taskIn(request, "Done");
    for (const to of ["Doing", "Review"]) {
      await expectProblem(await move(request, done.id, done.etag, { to }), 409, "Tasks.InvalidTransition");
    }
  });

  test("optimistic concurrency: 412 stale, 428 missing, 400 malformed", async ({ request }) => {
    const { task, etag } = await createTask(request);
    const url = `${API}/tasks/${task.id}/moves`;
    const ok = await request.post(url, { headers: as(admin, { "If-Match": etag }), data: { to: "ToDo", score: 2 } });
    expect(ok.status(), await ok.text()).toBe(200);

    await expectProblem(
      await request.post(url, { headers: as(admin, { "If-Match": etag }), data: { to: "Doing" } }),
      412,
      "Concurrency.PreconditionFailed",
    );
    await expectProblem(await request.post(url, { headers: as(admin), data: { to: "Doing" } }), 428, "Concurrency.PreconditionRequired");
    for (const bad of ["abc", 'W/"1"', "*", '"1", "2"']) {
      const p = await expectProblem(
        await request.post(url, { headers: as(admin, { "If-Match": bad }), data: { to: "Doing" } }),
        400,
        "Validation.Failed",
        true,
      );
      expect(Object.keys(p.errors)).toContain("If-Match");
    }
    const { task: after, etag: afterEtag } = await getTask(request, task.id);
    expect(after.status).toBe("ToDo");
    expect(afterEtag).toBe(etagOf(ok));
  });

  test("parallel creates never answer 500 and never share a number", async ({ request }) => {
    // Review 1 #1: concurrent CreateTask calls race on Project.NextTaskNumber; the loser retries, then 409 Concurrency.Conflict.
    const results = await Promise.all(
      Array.from({ length: 6 }, (_, i) =>
        request.post(`${API}/projects/${projectId}/tasks`, { headers: as(admin), data: { title: uniq(`parallel-${i}`) } }),
      ),
    );
    const created: Json[] = [];
    for (const res of results) {
      expect([201, 409], await res.text()).toContain(res.status());
      if (res.status() === 201) created.push(await res.json());
      else await expectProblem(res, 409, "Concurrency.Conflict");
    }
    expect(created.length).toBeGreaterThan(0);
    const numbers = created.map((t) => t.number);
    expect(new Set(numbers).size).toBe(numbers.length);
  });

  test("validation errors carry code and errors", async ({ request }) => {
    const { task, etag } = await createTask(request);
    await expectProblem(await request.post(`${API}/projects/${projectId}/tasks`, { headers: as(admin), data: { title: "" } }), 400, "Validation.Failed", true);
    await expectProblem(await patchTask(request, task.id, etag, {}), 400, "Validation.Failed", true);
  });

  test("blocked task: forward move 409, back allowed, unblock 200", async ({ request }) => {
    const { task, etag } = await createTask(request);
    const id = task.id as string;
    // Assigned after the promotion: a move into ToDo removes the assignee (ADR 0158).
    const todo = await move(request, id, etag, { to: "ToDo", score: 3 });
    expect(todo.status(), await todo.text()).toBe(200);
    const a = await assignAda(request, id, etagOf(todo));
    expect(a.status(), await a.text()).toBe(200);
    let e = etagOf(a);

    const block = await request.post(`${API}/tasks/${id}/block`, { headers: as(admin, { "If-Match": e }), data: { reason: "waiting for upstream" } });
    expect(block.status(), await block.text()).toBe(200);
    e = etagOf(block);
    expect((await expectConsistent(request, id, e, {})).blocked).toBeTruthy();

    await expectProblem(await move(request, id, e, { to: "Doing" }), 409, "Tasks.Blocked");

    const back = await move(request, id, e, { to: "Backlog" });
    expect(back.status(), await back.text()).toBe(200);
    e = etagOf(back);
    await expectConsistent(request, id, e, { status: "Backlog" });

    const unblock = await request.post(`${API}/tasks/${id}/unblock`, { headers: as(admin, { "If-Match": e }) });
    expect(unblock.status(), await unblock.text()).toBe(200);
    e = etagOf(unblock);
    expect((await expectConsistent(request, id, e, {})).blocked).toBeNull();
  });

  test("comments: add, reply, edit own, other author 403, listed oldest first", async ({ request }) => {
    const { task } = await createTask(request);
    const id = task.id as string;

    const first = await request.post(`${API}/tasks/${id}/comments`, { headers: as(ada), data: { body: "first" } });
    expect(first.status(), await first.text()).toBe(201);
    const c1 = (await first.json()) as Json;
    expect(first.headers()["location"]).toContain(`/tasks/${id}/comments/${c1.id}`);
    expect(c1.body).toBe("first");
    expect(c1.author).toEqual({ kind: "Human", userId: ada.userId });

    const reply = await request.post(`${API}/tasks/${id}/comments`, { headers: as(ada), data: { body: "second", replyTo: c1.id } });
    expect(reply.status(), await reply.text()).toBe(201);
    const c2 = (await reply.json()) as Json;
    expect(c2.replyTo).toBe(c1.id);

    const { etag } = await getTask(request, id, ada);
    const edit = await request.patch(`${API}/tasks/${id}/comments/${c1.id}`, {
      headers: as(ada, { "If-Match": etag, "Content-Type": MERGE_PATCH }),
      data: { body: "first (edited)" },
    });
    expect(edit.status(), await edit.text()).toBe(200);
    const edited = (await edit.json()) as Json;
    expect(edited.body).toBe("first (edited)");
    expect(edited.editedAt).not.toBeNull();

    const { etag: graceEtag } = await getTask(request, id, grace);
    await expectProblem(
      await request.patch(`${API}/tasks/${id}/comments/${c1.id}`, {
        headers: as(grace, { "If-Match": graceEtag, "Content-Type": MERGE_PATCH }),
        data: { body: "hijack" },
      }),
      403,
      "Tasks.NotCommentAuthor",
    );

    const list = await request.get(`${API}/tasks/${id}/comments`, { headers: as(grace) });
    expect(list.status()).toBe(200);
    const items = (await list.json()).items as Json[];
    expect(items.map((c) => c.id)).toEqual([c1.id, c2.id]);
    expect(items[0].body).toBe("first (edited)");
    expect((await boardCard(request, id)).card.commentCount).toBe(2);
  });

  test("member without project access gets 404 everywhere", async ({ request }) => {
    const { task, etag } = await createTask(request);
    const id = task.id as string;
    await expectProblem(await request.get(`${API}/tasks/${id}`, { headers: as(outsider) }), 404, "Tasks.NotFound");
    await expectProblem(await move(request, id, etag, { to: "ToDo", score: 3 }, outsider), 404, "Tasks.NotFound");
    await expectProblem(await request.post(`${API}/tasks/${id}/comments`, { headers: as(outsider), data: { body: "hi" } }), 404, "Tasks.NotFound");
    await expectProblem(
      await request.post(`${API}/projects/${projectId}/tasks`, { headers: as(outsider), data: { title: uniq("nope") } }),
      404,
      "Projects.NotFound",
    );
    const { task: after, etag: afterEtag } = await getTask(request, id);
    expect(after.status).toBe("Backlog");
    expect(afterEtag).toBe(etag);
  });

  /** A scored task assigned to Ada in ToDo (a move into ToDo removes an earlier assignee, ADR 0158), walked forward to `status`. */
  async function taskIn(request: APIRequestContext, status: "ToDo" | "Doing" | "Review" | "Done") {
    const created = await createTask(request);
    let etag = created.etag;
    for (const to of ["ToDo", "Doing", "Review", "Done"]) {
      const res = await move(request, created.task.id, etag, { to, ...(to === "ToDo" ? { score: 3 } : {}) });
      expect(res.status(), await res.text()).toBe(200);
      etag = etagOf(res);
      if (to === "ToDo") {
        const assigned = await assignAda(request, created.task.id, etag);
        expect(assigned.status(), await assigned.text()).toBe(200);
        etag = etagOf(assigned);
      }
      if (to === status) break;
    }
    return { id: created.task.id as string, etag };
  }
  async function moved(request: APIRequestContext, id: string, etag: string, data: Json) {
    const res = await move(request, id, etag, data);
    expect(res.status(), await res.text()).toBe(200);
    return { task: (await res.json()) as Json, etag: etagOf(res) };
  }

  test("every new move pair succeeds", async ({ request }) => {
    for (const [from, to] of [["Doing", "ToDo"], ["Review", "ToDo"], ["Done", "ToDo"], ["Done", "Backlog"]] as const) {
      const t = await taskIn(request, from);
      const result = await moved(request, t.id, t.etag, { to });
      expect(result.task, `${from}>${to}`).toMatchObject({ status: to, score: 3, assignee: null });
      await expectConsistent(request, t.id, result.etag, { status: to });
    }
  });

  test("Done reopen clears resolvedAt", async ({ request }) => {
    for (const to of ["ToDo", "Backlog"]) {
      const t = await taskIn(request, "Done");
      expect((await getTask(request, t.id)).task.resolvedAt).toEqual(expect.any(String));
      expect((await moved(request, t.id, t.etag, { to })).task.resolvedAt).toBeNull();
    }
  });

  test("Backlog to ToDo without score keeps existing score", async ({ request }) => {
    const t = await taskIn(request, "ToDo");
    const back = await moved(request, t.id, t.etag, { to: "Backlog" });
    expect((await moved(request, t.id, back.etag, { to: "ToDo" })).task).toMatchObject({ status: "ToDo", score: 3 });
  });

  test("blocked task can move back to ToDo and Backlog", async ({ request }) => {
    const t = await taskIn(request, "Review");
    const block = await request.post(`${API}/tasks/${t.id}/block`, { headers: as(admin, { "If-Match": t.etag }), data: { reason: "waiting" } });
    expect(block.status(), await block.text()).toBe(200);
    const todo = await moved(request, t.id, etagOf(block), { to: "ToDo" });
    expect(todo.task.blocked).toBeTruthy();
    const backlog = await moved(request, t.id, todo.etag, { to: "Backlog" });
    expect(backlog.task.blocked).toBeTruthy();
    // The task lives in a seeded project: leave no blocked card behind (smoke.spec counts them).
    const unblock = await request.post(`${API}/tasks/${t.id}/unblock`, { headers: as(admin, { "If-Match": backlog.etag }) });
    expect(unblock.status(), await unblock.text()).toBe(200);
  });

  test("move refused with AgentRunActive while a run is active", async ({ request }) => {
    const previous = await useStubProvider(request, admin);
    try {
      const { task } = await createTask(request, `${uniq("active-run")} [stub:slow]`);
      const queued = await request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(admin) });
      expect(queued.status(), await queued.text()).toBe(202);
      const runId = (await queued.json()).id as string;
      await waitAgentRun(request, admin, runId, 30_000, (run) => run.status === "Running");
      const { etag } = await getTask(request, task.id);
      await expectProblem(await move(request, task.id, etag, { to: "ToDo", score: 3 }), 409, "Tasks.AgentRunActive");
      expect((await getTask(request, task.id)).task.status).toBe("Backlog");
      await request.post(`${API}/agent-runs/${runId}/cancellation`, { headers: as(admin) });
      await waitAgentRun(request, admin, runId, 60_000);
      await moved(request, task.id, (await getTask(request, task.id)).etag, { to: "ToDo", score: 3 });
    } finally {
      await restoreProvider(request, admin, previous);
    }
  });
});
