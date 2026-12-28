import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import {
  DELIVERY_DLQ, DELIVERY_ENABLED, DELIVERY_QUEUE, DELIVERY_SKIP_REASON, GIT_TOKEN, GitRepository, broker, deliveryRow, expectTokenNowhere, getRepository,
  killWorker, linkedProject, peekQueue, publishDelivery, putRepository, readyTask, requestHandOver, requestRetry, requestSync, retryDelivery, runAgent, sql, startWorker, stopWorker,
  takeBack, waitDelivery, waitSynced, workerLog, type GitHostName,
} from "./delivery-support";
import {
  API, FULL_ENABLED, STATIC_LINE, apiActivity, apiGetTask, archiveProject, as, kanbanSessions, repositoryPath, restoreProvider, sfx, useStubProvider,
  waitAgentRun, type Json, type KanbanSessions, type ThrowawayProject,
} from "./support";

// Delivery of succeeded runs to a Git host (git delivery G9, ADR 0164 to 0168), end to end: real broker, real Worker, real push over
// HTTPS to `git http-backend`. What the API says is always checked against the Git server itself.
const BRANCH = "agent/greeting";
const AGENT_REF = `refs/heads/${BRANCH}`;

test.skip(!DELIVERY_ENABLED, DELIVERY_SKIP_REASON);

let sessions: KanbanSessions;
let previousProvider: Json | null = null;
const projects: ThrowawayProject[] = [];
const repositories: GitRepository[] = [];

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  sessions = await kanbanSessions(request);
  previousProvider = await useStubProvider(request, sessions.admin);
  await request.dispose();
});

test.afterEach(async ({ request }) => {
  for (const repository of repositories.splice(0)) await repository.remove();
  for (const project of projects.splice(0)) await archiveProject(request, sessions.admin, project.id);
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!sessions) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, sessions.admin, previousProvider);
  await request.dispose();
});

/** A closing keyword with an issue after it, as GitHub and GitLab read them: an optional colon, then #1, owner/name#1 or an address. */
const CLOSES_AN_ISSUE = /\b(clos(e[sd]?|ing)|fix(e[sd]|ing)?|resolv(e[sd]?|ing)|implement(s|ed|ing)?):?\s+(issues?\s+)?(([\w.-]+\/)*[\w.-]*#\d|https?:\/\/\S+\/issues\/\d)/i;

type Setup = { host?: GitHostName; marker?: string; allow?: boolean; title?: string; options?: Json };

/** A repository on the simulated host, a project linked to it and a ToDo task for the agent. */
async function setUp(request: APIRequestContext, { host = "github.e2e.test", marker = "pipeline-delivery", allow = true, title, options }: Setup = {}) {
  const repository = await GitRepository.create(host, options);
  repositories.push(repository);
  const project = await linkedProject(request, sessions.admin, [sessions.ada], repository, allow);
  projects.push(project);
  const task = await readyTask(request, sessions.ada, project.id, title ?? `Greeting [stub:${marker}] ${sfx()}`);
  return { repository, project, task };
}

const run = (request: APIRequestContext, taskId: string, branch = BRANCH) => runAgent(request, sessions.ada, taskId, branch);
const delivered = (request: APIRequestContext, runId: string) => waitDelivery(request, sessions.ada, runId);

async function problem(response: APIResponse, status: number, code: string) {
  expect(response.status(), await response.text()).toBe(status);
  expect(((await response.json()) as Json).code).toBe(code);
}

/** The branch has exactly this commit on `parent`, `main` is where it was and nothing else exists on the host. */
async function expectOneCommit(repository: GitRepository, parent: string, commitSha: string, others: Record<string, string> = {}) {
  const { refs } = await repository.state();
  expect(refs).toEqual({ "refs/heads/main": repository.main, [AGENT_REF]: commitSha, ...others });
  const commit = await repository.commit(BRANCH);
  expect(commit.parents).toEqual([parent]);
  return commit;
}

async function expectUntouched(repository: GitRepository, refs: Record<string, string> = { "refs/heads/main": repository.main }) {
  const state = await repository.state();
  expect(state.refs).toEqual(refs);
  expect(state.requests.filter((entry) => entry.step === "push"), "no push reached the host").toEqual([]);
  expect(state.pullRequests).toEqual([]);
}

/** The text a reader sees: users' and the model's punctuation is escaped for Markdown, references are broken by U+200B (ADR 0167). */
const asRead = (body: string) => body.replace(/\\([!-/:-@[-`{-~])/g, "$1").replaceAll("\u200B", "");

test("a succeeded run becomes one commit and a pull request", async ({ request }) => {
  const { repository, project, task } = await setUp(request);
  const before = (await getRepository(request, sessions.ada, project.id)).lastSyncedAt as string;
  const done = await run(request, task.id);
  const delivery = await delivered(request, done.id);
  const url = `${repository.url}/pull/1`;
  expect(delivery).toMatchObject({ status: "Delivered", branch: BRANCH, targetBranch: "main", pullRequestNumber: 1, pullRequestUrl: url, failureCode: null });

  // The commit on the host: one, on the base, with the agent as author, the reviewed files and the time of the proposal.
  const proposal = (await (await request.get(`${API}/agent-runs/${done.id}/proposal`, { headers: as(sessions.ada) })).json()) as Json;
  const commit = await expectOneCommit(repository, repository.main, delivery.commitSha);
  expect(done.baseCommit).toBe(repository.main);
  const signature = { name: "TaskPilot Agent", email: "agent@taskpilot.invalid", seconds: Math.floor(Date.parse(proposal.createdAt) / 1000), zone: "+0000" };
  expect(commit.author).toEqual(signature);
  expect(commit.committer).toEqual(signature);
  const subject = `${task.key}: ${task.title}`;
  expect(commit.message).toBe(`${subject}\n\nAgent run: ${done.id}\nModel: ${done.model}\n`);
  expect(commit.changes).toEqual([
    { path: "README", status: "M", mode: "100644", content: "Hello TaskPilot!\n" },
    { path: "docs/taskpilot-e2e.md", status: "A", mode: "100644", content: "TaskPilot end-to-end fixture note." },
  ]);
  const log = await repository.log(BRANCH);
  expect(log).toEqual({ commits: [commit.sha, repository.main], fsck: "" });

  // The pull request on the host.
  const state = await repository.state();
  expect(state.pullRequests).toHaveLength(1);
  const [pull] = state.pullRequests;
  expect(pull).toMatchObject({ number: 1, state: "open", title: subject, source: BRANCH, target: "main", sha: commit.sha });
  for (const part of [`https://taskpilot.e2e.test/projects/${project.id}/tasks/${task.id}`, "Update the greeting and add the TaskPilot E2E note.",
    done.id, done.model, "Created by the TaskPilot agent. Review it before merging."]) expect(asRead(pull.body)).toContain(part);
  // The host makes a link of the address only when it is not escaped.
  expect(pull.body).toContain(`\nhttps://taskpilot.e2e.test/projects/${project.id}/tasks/${task.id}\n`);
  if (FULL_ENABLED) expect(asRead(pull.body)).toContain(STATIC_LINE);
  expect(state.comments).toEqual([]);
  expect(state.requests.filter((entry) => entry.step === "push")).toHaveLength(1);
  // Git asks once without a credential before it sends one; everything else carries the right one from the start.
  for (const entry of state.requests) expect(entry.authorization === "valid" || (entry.authorization === "none" && entry.status === 401 && entry.kind === "git"), JSON.stringify(entry)).toBe(true);

  // The task: Review as before, one timeline entry, the card data, and no new attempt.
  expect((await apiGetTask(request, sessions.ada, task.id)).task.status).toBe("Review");
  const entries = (await apiActivity(request, sessions.ada, task.id)).filter((entry) => entry.type.startsWith("AgentChanges") || entry.type.startsWith("AgentDelivery"));
  expect(entries.map((entry) => [entry.type, JSON.parse(entry.data)])).toMatchObject([["AgentChangesDelivered",
    { runId: done.id, branch: BRANCH, commit: commit.sha.slice(0, JSON.parse(entries[0].data).commit.length), pullRequestNumber: 1, pullRequestUrl: url }]]);
  const board = (await (await request.get(`${API}/projects/${project.id}/board`, { headers: as(sessions.ada) })).json()) as Json;
  const card = (board.columns as Json[]).flatMap((column) => column.tasks as Json[]).find((item) => item.id === task.id)!;
  expect(card.delivery).toMatchObject({ status: "Delivered", pullRequestNumber: 1, pullRequestUrl: url });
  expect(deliveryRow(done.id)).toMatchObject({ attempt: 1, commit: commit.sha });

  // The push queued a sync, so the clone knows the branch now (C5), and the patch is still there.
  await expect.poll(async () => (await getRepository(request, sessions.ada, project.id)).lastSyncedAt, { timeout: 60_000 }).not.toBe(before);
  const branches = (await (await request.get(`${repositoryPath(project.id)}/branches`, { headers: as(sessions.ada) })).json()) as Json;
  expect(JSON.stringify(branches)).toContain(commit.sha);
  const patch = await request.get(`${API}/agent-runs/${done.id}/proposal/patch`, { headers: as(sessions.ada) });
  expect(await patch.text()).toBe(proposal.diff);

  // No answer of the API has the token.
  for (const path of [`/agent-runs/${done.id}`, `/tasks/${task.id}/agent-runs`, `/projects/${project.id}/repository`, `/tasks/${task.id}/activity`]) {
    expect(await (await request.get(`${API}${path}`, { headers: as(sessions.ada) })).text()).not.toContain(GIT_TOKEN);
  }
});

for (const [host, web] of [["github.e2e.test", "/pull/1"], ["gitlab.e2e.test", "/-/merge_requests/1"], ["bitbucket.e2e.test", "/pull-requests/1"]] as const) {
  test(`${host}: a second run waits for the sync, adds a commit and reuses the pull request with one comment`, async ({ request }) => {
    const { repository, project, task } = await setUp(request, { host });
    // The sync after the push will stand still, so the clone does not have the commit yet (G3).
    await repository.set({ hold: "fetch-advertisement" });
    const first = await run(request, task.id);
    const one = await delivered(request, first.id);
    expect(one).toMatchObject({ status: "Delivered", pullRequestNumber: 1, pullRequestUrl: `${repository.url}${web}` });
    await takeBack(request, sessions.ada, task.id);
    await repository.waitHeld("fetch-advertisement");
    await problem(await requestHandOver(request, sessions.ada, task.id, BRANCH), 409, "Agents.DeliveredCommitNotSynced");
    await repository.release();
    await waitSynced(request, sessions.ada, project.id);

    const second = await run(request, task.id);
    expect(second.baseCommit).toBe(one.commitSha);
    const two = await delivered(request, second.id);
    expect(two).toMatchObject({ status: "Delivered", pullRequestNumber: 1, pullRequestUrl: `${repository.url}${web}` });
    const commit = await expectOneCommit(repository, one.commitSha, two.commitSha);
    expect(commit.changes).toEqual([{ path: "README", status: "M", mode: "100644", content: "Hello again, TaskPilot!\n" }]);
    expect((await repository.log(BRANCH)).commits).toEqual([two.commitSha, one.commitSha, repository.main]);
    const { pullRequests, comments } = await repository.state();
    expect(pullRequests).toHaveLength(1);
    expect(comments).toHaveLength(1);
    expect(comments[0]).toMatchObject({ number: 1, body: expect.stringContaining(second.id) });
    expect(comments[0].body).not.toContain(first.id);
  });
}

test("a host without an adapter gets the commit and no pull request", async ({ request }) => {
  const { repository, task } = await setUp(request, { host: "plain.e2e.test" });
  const done = await run(request, task.id);
  const delivery = await delivered(request, done.id);
  expect(delivery).toMatchObject({ status: "Delivered", pullRequestNumber: null, pullRequestUrl: null, failureCode: null });
  await expectOneCommit(repository, repository.main, delivery.commitSha);
});

test("closed pull requests and those of a fork are left alone and a new one is opened", async ({ request }) => {
  const { repository, task } = await setUp(request, { options: { branches: [BRANCH] } });
  for (const input of [{ state: "closed" }, { state: "merged" }, { fork: true }]) await repository.addPullRequest({ title: "Older", source: BRANCH, ...input });
  const before = (await repository.state()).pullRequests;
  const done = await run(request, task.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Delivered", pullRequestNumber: 4 });
  const { pullRequests, comments } = await repository.state();
  expect(pullRequests.slice(0, 3)).toEqual(before);
  expect(pullRequests).toHaveLength(4);
  expect(comments).toEqual([]);
});

test("a branch that moved is a conflict: nothing is pushed, the server syncs by itself, and a new run waits for that and then delivers on the new commit", async ({ request }) => {
  const { repository, project, task } = await setUp(request, { options: { branches: [BRANCH] } });
  const person = await repository.commitAs({ branch: BRANCH, files: { "notes.txt": "by a person\n" } });
  await repository.set({ hold: "fetch-advertisement" }); // the sync that follows the conflict stands still
  const done = await run(request, task.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Conflict", failureCode: "BranchMoved", commitSha: null, pullRequestNumber: null });
  await expectUntouched(repository, { "refs/heads/main": repository.main, [AGENT_REF]: person });
  await problem(await requestRetry(request, sessions.ada, done.id), 409, "Agents.DeliveryNotRetryable");
  expect((await apiActivity(request, sessions.ada, task.id)).filter((entry) => entry.type === "AgentDeliveryFailed").map((entry) => JSON.parse(entry.data)))
    .toMatchObject([{ status: "Conflict", failureCode: "BranchMoved" }]);

  // Nobody asks for a sync here.
  await repository.waitHeld("fetch-advertisement");
  await takeBack(request, sessions.ada, task.id);
  await problem(await requestHandOver(request, sessions.ada, task.id, BRANCH), 409, "Agents.DeliveredCommitNotSynced");
  await repository.release();
  await waitSynced(request, sessions.ada, project.id);
  const again = await run(request, task.id);
  expect(again.baseCommit).toBe(person);
  const delivery = await delivered(request, again.id);
  expect(delivery.status).toBe("Delivered");
  await expectOneCommit(repository, person, delivery.commitSha);
});

test("a branch that moves between the look at its head and the push is a conflict too", async ({ request }) => {
  const { repository, task } = await setUp(request, { options: { branches: [BRANCH] } });
  await repository.set({ moveBeforePush: { branch: BRANCH, files: { "notes.txt": "by a person\n" } } });
  const done = await run(request, task.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Conflict", failureCode: "BranchMoved" });
  const commit = await repository.commit(BRANCH);
  expect(commit.author.name).toBe("A Person");
  expect((await repository.log(BRANCH)).commits).toEqual([commit.sha, repository.main]);
  expect(await repository.steps("push")).toBe(1);
});

test("a missing write permission is named, and the retry delivers once it is granted", async ({ request }) => {
  const { repository, task } = await setUp(request);
  await repository.set({ permissions: { write: false } });
  const done = await run(request, task.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Failed", failureCode: "PermissionDenied", commitSha: null });
  await expectUntouched(repository);

  // A token that the host no longer knows is another code.
  await repository.set({ permissions: { token: false } });
  await retryDelivery(request, sessions.ada, done.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Failed", failureCode: "AuthenticationFailed" });

  await repository.set({ permissions: { token: true, write: true } });
  await retryDelivery(request, sessions.ada, done.id);
  const delivery = await delivered(request, done.id);
  expect(delivery).toMatchObject({ status: "Delivered", pullRequestNumber: 1 });
  await expectOneCommit(repository, repository.main, delivery.commitSha);
  expect(deliveryRow(done.id).attempt).toBe(3);
});

test("a failing pull request keeps the push, and the retry only does the pull request", async ({ request }) => {
  const { repository, task } = await setUp(request);
  await repository.set({ permissions: { pullRequests: false } });
  const done = await run(request, task.id);
  const pushed = await delivered(request, done.id);
  expect(pushed).toMatchObject({ status: "Pushed", failureCode: "PullRequestPermissionDenied", pullRequestNumber: null });
  await expectOneCommit(repository, repository.main, pushed.commitSha);

  await repository.set({ permissions: { pullRequests: true }, apiFailure: { method: "POST", status: 503 } });
  await retryDelivery(request, sessions.ada, done.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Pushed", failureCode: "PullRequestUnavailable", commitSha: pushed.commitSha });

  // The host asks to wait two seconds: that fits in the attempt.
  await repository.set({ apiFailure: { method: "POST", status: 429, headers: { "retry-after": "2" }, times: 1 } });
  await retryDelivery(request, sessions.ada, done.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Delivered", pullRequestNumber: 1, commitSha: pushed.commitSha });
  await expectOneCommit(repository, repository.main, pushed.commitSha);
  const { pullRequests, requests } = await repository.state();
  expect(pullRequests).toHaveLength(1);
  expect(requests.filter((entry) => entry.step === "push"), "one push for all attempts").toHaveLength(1);
});

test("a Worker that dies between the push and the pull request ends with one of each", async ({ request }) => {
  const { repository, task } = await setUp(request);
  await repository.set({ hold: "api" });
  const done = await run(request, task.id);
  try {
    await repository.waitHeld("api");
    expect((await waitDelivery(request, sessions.ada, done.id, (value) => value.status === "Pushed")).commitSha).toMatch(/^[0-9a-f]{40}$/);
    killWorker();
    await repository.release();
  } finally {
    startWorker();
  }
  const delivery = await delivered(request, done.id);
  expect(delivery).toMatchObject({ status: "Delivered", pullRequestNumber: 1 });
  await expectOneCommit(repository, repository.main, delivery.commitSha);
  const { pullRequests, comments, requests } = await repository.state();
  expect(pullRequests).toHaveLength(1);
  expect(comments).toEqual([]);
  expect(requests.filter((entry) => entry.step === "push")).toHaveLength(1);
  expect(deliveryRow(done.id)).toMatchObject({ attempt: 2, automaticAttempts: 2 });
});

for (const [name, point, stop, pushes] of [
  ["stopped before the host has the commit", "push", stopWorker, 2],
  ["killed before the host has the commit", "push", killWorker, 2],
  ["killed after the host took the commit, before the answer", "push-answer", killWorker, 1],
] as const) {
  test(`a Worker that is ${name} ends with one commit and one pull request`, async ({ request }) => {
    const { repository, task } = await setUp(request);
    await repository.set({ hold: point });
    const done = await run(request, task.id);
    try {
      await repository.waitHeld(point);
      // Nothing is claimed before it is known; the id is already stored (C4).
      expect(await waitDelivery(request, sessions.ada, done.id, () => true)).toMatchObject({ status: "Pending", commitSha: null });
      stop();
      await repository.release();
    } finally {
      startWorker();
    }
    const stored = deliveryRow(done.id).commit;
    const delivery = await delivered(request, done.id);
    expect(delivery).toMatchObject({ status: "Delivered", pullRequestNumber: 1, commitSha: stored });
    await expectOneCommit(repository, repository.main, stored);
    const { pullRequests, requests } = await repository.state();
    expect(pullRequests).toHaveLength(1);
    expect(requests.filter((entry) => entry.step === "push")).toHaveLength(pushes);
    expect(deliveryRow(done.id).attempt).toBe(2);
  });
}

test("a host that does not answer in time is a failure with its own code, and the retry delivers", async ({ request }) => {
  const { repository, task } = await setUp(request);
  await repository.set({ hold: "push" });
  const done = await run(request, task.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Failed", failureCode: "TimedOut", commitSha: null });
  await repository.release();
  await retryDelivery(request, sessions.ada, done.id);
  const delivery = await delivered(request, done.id);
  expect(delivery.status).toBe("Delivered");
  await expectOneCommit(repository, repository.main, delivery.commitSha);
});

test("agent push switched off during the push stops before the pull request; switched on again, the retry finishes", async ({ request }) => {
  const { repository, project, task } = await setUp(request);
  await repository.set({ hold: "push-answer" });
  const done = await run(request, task.id);
  await repository.waitHeld("push-answer");
  expect((await putRepository(request, sessions.admin, project.id, repository, { allowAgentPush: false })).allowAgentPush).toBe(false);
  await repository.release();
  const stopped = await delivered(request, done.id);
  expect(stopped).toMatchObject({ status: "Failed", failureCode: "PushNotAllowed", pullRequestNumber: null });
  await expectOneCommit(repository, repository.main, stopped.commitSha);
  expect((await repository.state()).requests.filter((entry) => entry.kind === "api")).toEqual([]);
  await problem(await requestRetry(request, sessions.ada, done.id), 409, "Agents.PushNotEnabled");

  await waitSynced(request, sessions.ada, project.id); // a save that meets the end of a sync answers 409 "Try again"
  await putRepository(request, sessions.admin, project.id, repository, { allowAgentPush: true });
  await retryDelivery(request, sessions.ada, done.id);
  expect(await delivered(request, done.id)).toMatchObject({ status: "Delivered", pullRequestNumber: 1, commitSha: stopped.commitSha });
  await expectOneCommit(repository, repository.main, stopped.commitSha);
  expect(await repository.steps("push")).toBe(1);
});

test("agent push switched off while the push waits for a running sync: nothing arrives", async ({ request }) => {
  const { repository, project, task } = await setUp(request);
  await repository.set({ hold: "fetch-advertisement" });
  await requestSync(request, sessions.ada, project.id);
  await repository.waitHeld("fetch-advertisement");
  const done = await run(request, task.id);
  const started = `SELECT "AttemptStartedAt" IS NOT NULL FROM agents."AgentDeliveries" WHERE "AgentRunId" = '${done.id}'`;
  await expect.poll(() => sql(started), { timeout: 20_000 }).toBe("t");
  expect((await waitDelivery(request, sessions.ada, done.id, () => true)).status).toBe("Pending");
  await putRepository(request, sessions.admin, project.id, repository, { allowAgentPush: false });
  expect((await repository.state()).held, "the sync still runs").toEqual(["fetch-advertisement"]);
  await repository.release();
  expect(await delivered(request, done.id)).toMatchObject({ status: "Failed", failureCode: "PushNotAllowed", commitSha: null, pullRequestNumber: null });
  // The commit was built after the sync, so it was the last look before the send that stopped it.
  expect(deliveryRow(done.id).commit).toMatch(/^[0-9a-f]{40}$/);
  await expectUntouched(repository);
  await waitSynced(request, sessions.ada, project.id);
});

test("a link that names another repository by now: the retry of the old delivery is refused and the other repository sees no write", async ({ request }) => {
  const { repository, project, task } = await setUp(request);
  await repository.set({ permissions: { pullRequests: false } });
  const done = await run(request, task.id);
  const pushed = await delivered(request, done.id);
  expect(pushed).toMatchObject({ status: "Pushed", failureCode: "PullRequestPermissionDenied" });
  await waitSynced(request, sessions.ada, project.id);

  const other = await GitRepository.create("github.e2e.test");
  repositories.push(other);
  expect(await putRepository(request, sessions.admin, project.id, other, {})).toMatchObject({ allowAgentPush: false, hasCredentials: true });
  await waitSynced(request, sessions.ada, project.id);
  expect((await putRepository(request, sessions.admin, project.id, other, { allowAgentPush: true })).allowAgentPush).toBe(true);
  await repository.set({ permissions: { pullRequests: true } });
  await problem(await requestRetry(request, sessions.ada, done.id), 409, "Agents.PushNotEnabled");
  expect((await waitDelivery(request, sessions.ada, done.id, () => true))).toMatchObject({ status: "Pushed", commitSha: pushed.commitSha });
  expect(deliveryRow(done.id).attempt).toBe(1);

  await expectUntouched(other);
  expect((await other.state()).requests.filter((entry) => entry.kind === "api")).toEqual([]);
  await expectOneCommit(repository, repository.main, pushed.commitSha);
  expect((await repository.state()).pullRequests).toEqual([]);
});

test("without agent push the change stays a patch, CI files included, and the host sees no write", async ({ request }) => {
  const { repository, project, task } = await setUp(request, { allow: false });
  const done = await run(request, task.id, "main"); // the default branch is only refused with agent push
  expect(done.delivery).toBeNull();
  const patch = await request.get(`${API}/agent-runs/${done.id}/proposal/patch`, { headers: as(sessions.ada) });
  expect(await patch.text()).toContain("+Hello TaskPilot!");
  const ci = await readyTask(request, sessions.ada, project.id, `Workflow [stub:pipeline-ci-file] ${sfx()}`);
  expect((await run(request, ci.id)).delivery).toBeNull();
  await expectUntouched(repository);
  expect((await repository.state()).requests.filter((entry) => entry.step === "push-advertisement")).toEqual([]);
  expect(sql(`SELECT count(*) FROM agents."AgentDeliveries" WHERE "ProjectId" = '${project.id}'`)).toBe("0");
  await problem(await requestRetry(request, sessions.ada, done.id), 409, "Agents.DeliveryNotRetryable");
});

test("the default branch is refused at the hand-over", async ({ request }) => {
  const { repository, task } = await setUp(request);
  await problem(await requestHandOver(request, sessions.ada, task.id, "main"), 400, "Agents.WorkingBranchIsDefault");
  await expectUntouched(repository);
});

test("the default branch that the host itself names is refused too, although the link has another one", async ({ request }) => {
  const { repository, project, task } = await setUp(request, { options: { branches: ["trunk"], head: "trunk" } });
  expect((await getRepository(request, sessions.ada, project.id)).defaultBranch).toBe("main");
  for (const branch of ["trunk", "main"]) await problem(await requestHandOver(request, sessions.ada, task.id, branch), 400, "Agents.WorkingBranchIsDefault");
  await expectUntouched(repository, { "refs/heads/main": repository.main, "refs/heads/trunk": repository.main });

  // Another branch still works.
  const done = await run(request, task.id);
  const delivery = await delivered(request, done.id);
  expect(delivery.status).toBe("Delivered");
  await expectOneCommit(repository, repository.main, delivery.commitSha, { "refs/heads/trunk": repository.main });
});

test("an edit of a CI file is refused with a clear reason and nothing is pushed", async ({ request }) => {
  const { repository, task } = await setUp(request, { marker: "pipeline-ci-file" });
  const response = await requestHandOver(request, sessions.ada, task.id, BRANCH);
  expect(response.status(), await response.text()).toBe(202);
  const ended = await waitAgentRun(request, sessions.ada, ((await response.json()) as Json).id);
  expect(ended).toMatchObject({ status: "Escalated", escalationKind: "Blocked", hasProposal: false, delivery: null });
  expect(ended.failureDetail).toContain("(.github/workflows/build.yml): CI files cannot be edited, because the change is pushed to the repository");
  await expectUntouched(repository);
});

test("text that a Git host acts on arrives without its effect", async ({ request }) => {
  const title = "[stub:pipeline-hostile] fixes #1 @octocat /approve";
  for (const host of ["github.e2e.test", "gitlab.e2e.test"] as const) {
    const { repository, task } = await setUp(request, { host, title });
    const done = await run(request, task.id);
    const delivery = await delivered(request, done.id);
    expect(delivery.status).toBe("Delivered");
    const { message } = await repository.commit(BRANCH);
    const [pull] = (await repository.state()).pullRequests;
    for (const [where, text] of [["commit", message], ["title", pull.title], ["body", pull.body]] as const) {
      expect(text, `${where}: no mention`).not.toMatch(/@\w/);
      expect(text, `${where}: no issue is closed`).not.toMatch(CLOSES_AN_ISSUE);
      expect(text, `${where}: no quick action`).not.toMatch(/^[ \t]*\/\w/m);
      expect(text, `${where}: no HTML`).not.toMatch(/(?<!\\)<[a-z!/]/i);
      expect(text, `${where}: no image or script`).not.toMatch(/!\[|\]\(|javascript:\S*\)/i);
    }
    expect(pull.body, "no address of an issue").not.toMatch(/https?:\/\/\S+\/issues\/\d/);
    expect(pull.body, "the words can still be read").toMatch(/Update the greeting[\s\S]*approve[\s\S]*octocat/);
  }
});

test("a title that would skip the CI of the repository arrives broken", async ({ request }) => {
  const { repository, task } = await setUp(request, { title: "[stub:pipeline-delivery] [skip ci] [CI skip] ***NO_CI***" });
  const done = await run(request, task.id);
  expect((await delivered(request, done.id)).status).toBe("Delivered");
  const { message } = await repository.commit(BRANCH);
  const [pull] = (await repository.state()).pullRequests;
  expect(message.split("\n")[0]).toBe(`${task.key}: [stub:pipeline-delivery] (skip ci) (CI skip) ***NO CI***`);
  for (const text of [message, pull.title, pull.body]) expect(text).not.toMatch(/\[\s*(skip[ _-]ci|ci[ _-]skip|no[ _-]ci|skip actions|actions skip)\s*\]|\*{3}\s*NO_CI|skip-checks:\s*true/i);
});

test("the consumer dead-letters what it cannot read, ignores what is finished, and the sweep replaces a lost message", async ({ request }) => {
  const { repository, task } = await setUp(request);
  await broker("DELETE", `queues/%2F/${DELIVERY_DLQ}/contents`); // of an earlier run of this test
  const poison = `not a delivery ${sfx()}`;
  expect((await publishDelivery(poison)).routed).toBe(true);
  await expect.poll(() => peekQueue(DELIVERY_DLQ), { timeout: 30_000 }).toEqual([poison]);

  // The message of this delivery is lost: the Worker is away while the queue is emptied, and the row is made old.
  await repository.set({ hold: "push-advertisement" });
  const done = await run(request, task.id);
  await repository.waitHeld("push-advertisement");
  let lost = "";
  killWorker();
  try {
    await expect.poll(async () => (lost = (await peekQueue(DELIVERY_QUEUE)).join("\n")), { timeout: 60_000 }).toContain(deliveryRow(done.id).id);
    await broker("DELETE", `queues/%2F/${DELIVERY_QUEUE}/contents`);
    sql(`UPDATE agents."AgentDeliveries" SET "UpdatedAt" = "UpdatedAt" - interval '1 hour' WHERE "AgentRunId" = '${done.id}'`);
    await repository.release();
  } finally {
    startWorker();
  }
  const delivery = await delivered(request, done.id);
  expect(delivery).toMatchObject({ status: "Delivered", pullRequestNumber: 1 });
  const { id, attempt } = deliveryRow(done.id);
  expect(attempt).toBe(2);

  // The old message, the finished one again (as after a lost acknowledgement) and one of a delivery that does not exist.
  const nobody = lost.replace(id, "00000000-0000-4000-8000-000000000001");
  for (const payload of [lost, lost.replace(/"Attempt":1/, `"Attempt":${attempt}`), nobody]) expect((await publishDelivery(payload)).routed).toBe(true);
  for (const old of [1, attempt]) await expect.poll(() => workerLog(), { timeout: 30_000 }).toMatch(new RegExp(`Delivery ${id} attempt ${old}: Ignored`));
  await expect.poll(() => peekQueue(DELIVERY_DLQ), { timeout: 30_000 }).toEqual([poison, nobody]);
  await expectOneCommit(repository, repository.main, delivery.commitSha);
  expect((await repository.state()).pullRequests).toHaveLength(1);
  expect(await repository.steps("push")).toBe(1);
  await broker("DELETE", `queues/%2F/${DELIVERY_DLQ}/contents`);
});

test("the token is nowhere: logs, database, broker, clones", async () => {
  expectTokenNowhere();
});
