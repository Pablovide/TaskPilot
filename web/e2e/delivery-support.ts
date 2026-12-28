import { execFileSync, spawnSync } from "node:child_process";
import { expect, type APIRequestContext } from "@playwright/test";
import {
  API, SQL_CONTAINER, WORKER_CONTAINER, apiAssign, apiCreateTask, apiGetTask, apiMove, as, createThrowawayProject, repositoryPath, sfx, waitAgentRun,
  type ApiSession, type Json, type ThrowawayProject,
} from "./support";

// Helpers of api-delivery.spec.ts and delivery-ui.spec.ts (git delivery G9). Every push of these specs goes to the simulated host of
// docker-compose.e2e-delivery.yml (web/e2e/fixtures/git-host); that override also takes the real hosts off the allow-list.
export const DELIVERY_ENABLED = process.env.E2E_DELIVERY === "1";
export const DELIVERY_SKIP_REASON = "Delivery specs need docker-compose.e2e-delivery.yml on api and worker: set E2E_DELIVERY=1 to run them";
/** The token of the simulated host, plainly fake; `expectTokenNowhere` searches the installation for it. */
export const GIT_TOKEN = process.env.E2E_GIT_TOKEN ?? "fake-taskpilot-e2e-token-not-a-credential";
const CONTROL = process.env.E2E_GIT_HOST_CONTROL ?? `http://127.0.0.1:${process.env.E2E_GIT_HOST_PORT ?? "8099"}`;
const container = (service: string) => WORKER_CONTAINER.replace(/worker(-\d+)$/, `${service}$1`);
const API_CONTAINER = process.env.E2E_API_CONTAINER ?? container("api");
const BROKER_CONTAINER = process.env.E2E_BROKER_CONTAINER ?? container("rabbitmq");

export const docker = (args: string[], timeout = 60_000): string =>
  execFileSync("docker", args, { encoding: "utf8", timeout, maxBuffer: 512 * 1024 * 1024, stdio: ["ignore", "pipe", "pipe"] });

// ---- The simulated Git host ----

export type GitHostName = "github.e2e.test" | "gitlab.e2e.test" | "bitbucket.e2e.test" | "plain.e2e.test";
export type HoldPoint = "push-advertisement" | "push" | "push-answer" | "fetch-advertisement" | "api";
export type GitCommit = {
  sha: string; parents: string[]; message: string;
  author: { name: string; email: string; seconds: number; zone: string }; committer: { name: string; email: string; seconds: number; zone: string };
  changes: { path: string; status: string; mode: string; content: string | null }[];
};
export type GitHostState = { refs: Record<string, string>; pullRequests: Json[]; comments: Json[]; requests: Json[]; held: string[] };

async function control<T>(method: string, path: string, body?: Json): Promise<T> {
  const response = await fetch(`${CONTROL}${path}`, { method, body: body ? JSON.stringify(body) : undefined });
  const text = await response.text();
  if (!response.ok) throw new Error(`git host: ${method} ${path} answered ${response.status} ${text}`);
  return JSON.parse(text) as T;
}

export class GitRepository {
  private constructor(readonly id: string, readonly url: string, readonly main: string) {}

  static async create(host: GitHostName = "github.e2e.test", options: Json = {}): Promise<GitRepository> {
    const made = await control<{ id: string; url: string; refs: Record<string, string> }>("POST", "/repositories", { host, name: `acme/demo-${sfx()}`, ...options });
    return new GitRepository(made.id, made.url, made.refs["refs/heads/main"]);
  }

  private call<T>(method: string, path: string, body?: Json, query = ""): Promise<T> {
    return control<T>(method, `${path}?repository=${encodeURIComponent(this.id)}${query}`, body);
  }

  state = () => this.call<GitHostState>("GET", "/repository");
  set = (change: Json) => this.call("PATCH", "/repository", change);
  release = () => this.call("POST", "/release");
  remove = () => this.call("DELETE", "/repository");
  commit = (revision: string) => this.call<GitCommit>("GET", "/commit", undefined, `&revision=${encodeURIComponent(revision)}`);
  log = (revision: string) => this.call<{ commits: string[]; fsck: string }>("GET", "/log", undefined, `&revision=${encodeURIComponent(revision)}`);
  /** Somebody else commits on the host. */
  commitAs = async (input: Json) => (await this.call<{ sha: string }>("POST", "/commits", input)).sha;
  addPullRequest = (input: Json) => this.call<Json>("POST", "/pull-requests", input);

  /** Waits until a request of the product stands at the point set with `set({ hold })`. */
  async waitHeld(point: HoldPoint) {
    await expect.poll(async () => (await this.state()).held, { timeout: 60_000, intervals: [100, 250] }).toContain(point);
  }

  /** How many requests of a Git step reached the host. */
  steps = async (step: string) => (await this.state()).requests.filter((entry) => entry.step === step).length;
}

// ---- Projects, runs and deliveries ----

export async function putRepository(request: APIRequestContext, s: ApiSession, projectId: string, repository: GitRepository, change: Json) {
  const response = await request.put(repositoryPath(projectId), { headers: as(s), data: { url: repository.url, defaultBranch: "main", ...change } });
  expect(response.status(), await response.text()).toBe(200);
  return (await response.json()) as Json;
}

export async function getRepository(request: APIRequestContext, s: ApiSession, projectId: string): Promise<Json> {
  const response = await request.get(repositoryPath(projectId), { headers: as(s) });
  expect(response.status(), await response.text()).toBe(200);
  return (await response.json()) as Json;
}

export async function waitSynced(request: APIRequestContext, s: ApiSession, projectId: string): Promise<Json> {
  await expect.poll(async () => (await getRepository(request, s, projectId)).syncStatus, { timeout: 60_000, intervals: [200, 500] }).toBe("Succeeded");
  return getRepository(request, s, projectId);
}

/** A throwaway project linked to the repository with the fake token, synced once. */
export async function linkedProject(request: APIRequestContext, admin: ApiSession, members: ApiSession[], repository: GitRepository, allowAgentPush = true): Promise<ThrowawayProject> {
  const project = await createThrowawayProject(request, admin, members);
  const linked = await request.post(repositoryPath(project.id), {
    headers: as(admin), data: { url: repository.url, defaultBranch: "main", credentials: GIT_TOKEN, allowAgentPush },
  });
  expect(linked.status(), await linked.text()).toBe(201);
  expect(((await linked.json()) as Json).allowAgentPush).toBe(allowAgentPush);
  await waitSynced(request, admin, project.id);
  return project;
}

export async function readyTask(request: APIRequestContext, s: ApiSession, projectId: string, title: string) {
  const created = await apiCreateTask(request, s, projectId, title, "Change the greeting of the README.");
  await apiMove(request, s, created.task.id, created.etag, { to: "ToDo", score: 5 });
  return created.task as Json;
}

export async function requestHandOver(request: APIRequestContext, s: ApiSession, taskId: string, branch: string) {
  const { etag } = await apiGetTask(request, s, taskId);
  return request.put(`${API}/tasks/${taskId}/assignee`, {
    headers: as(s, { "If-Match": etag }),
    data: { assignee: { kind: "Agent" }, workingBranch: branch, instruction: "Change the greeting." },
  });
}

/** Hands the task over and waits until the run succeeded; the delivery goes on after that. */
export async function runAgent(request: APIRequestContext, s: ApiSession, taskId: string, branch: string): Promise<Json> {
  const response = await requestHandOver(request, s, taskId, branch);
  expect(response.status(), await response.text()).toBe(202);
  const run = await waitAgentRun(request, s, ((await response.json()) as Json).id);
  expect(run, JSON.stringify(run)).toMatchObject({ status: "Succeeded", hasProposal: true });
  return run;
}

/** From Review back to a person in Doing, so that the agent can be asked again. */
export async function takeBack(request: APIRequestContext, s: ApiSession, taskId: string) {
  const moved = await apiMove(request, s, taskId, (await apiGetTask(request, s, taskId)).etag, { to: "Doing" });
  await apiAssign(request, s, taskId, moved.etag, s.userId);
}

const isFinal = (delivery: Json) => ["Delivered", "Conflict", "Failed"].includes(delivery.status) || (delivery.status === "Pushed" && delivery.failureCode !== null);

/** GET /agent-runs/{id} until its delivery ended (or `done` holds); returns the delivery. */
export async function waitDelivery(request: APIRequestContext, s: ApiSession, runId: string, done: (delivery: Json) => boolean = isFinal, timeout = 90_000): Promise<Json> {
  const run = await waitAgentRun(request, s, runId, timeout, (value) => {
    expect(value.delivery, "the run has a delivery").toBeTruthy();
    return done(value.delivery);
  });
  return run.delivery as Json;
}

export const requestRetry = (request: APIRequestContext, s: ApiSession, runId: string) => request.post(`${API}/agent-runs/${runId}/delivery/retry`, { headers: as(s) });

export async function retryDelivery(request: APIRequestContext, s: ApiSession, runId: string) {
  const response = await requestRetry(request, s, runId);
  expect(response.status(), await response.text()).toBe(202);
}

export async function requestSync(request: APIRequestContext, s: ApiSession, projectId: string) {
  const response = await request.post(`${repositoryPath(projectId)}/sync`, { headers: as(s) });
  expect(response.status(), await response.text()).toBe(202);
}

// ---- The containers of the stack: database, broker and Worker ----

export const sql = (query: string): string => docker(["exec", SQL_CONTAINER, "psql", "-X", "-A", "-t", "-v", "ON_ERROR_STOP=1", "-U", "taskpilot", "-d", "taskpilot", "-c", query]).trim();

/** What only the database knows about a delivery. */
export function deliveryRow(runId: string): { id: string; attempt: number; automaticAttempts: number; commit: string } {
  if (!/^[0-9a-f-]{36}$/i.test(runId)) throw new Error("not a run id");
  const [id, attempt, automaticAttempts, commit] = sql(`SELECT "Id", "Attempt", "AutomaticAttempts", "CommitSha" FROM agents."AgentDeliveries" WHERE "AgentRunId" = '${runId}'`).split("|");
  return { id, attempt: Number(attempt), automaticAttempts: Number(automaticAttempts), commit };
}

export const stopWorker = () => docker(["stop", "--time", "20", WORKER_CONTAINER]);
/** As a crash: no shutdown code runs. */
export const killWorker = () => docker(["kill", WORKER_CONTAINER]);
export const startWorker = () => docker(["start", WORKER_CONTAINER]);

export const DELIVERY_QUEUE = "agent-deliveries";
export const DELIVERY_DLQ = "agent-deliveries.dlq";

/** RabbitMQ's management API; its credentials come from the container, so no test needs them. */
export async function broker<T = Json>(method: string, path: string, body?: Json): Promise<T> {
  const read = (name: string) => docker(["exec", BROKER_CONTAINER, "printenv", name]).trim();
  const response = await fetch(`http://127.0.0.1:15672/api/${path}`, {
    method, body: body ? JSON.stringify(body) : undefined,
    headers: { authorization: `Basic ${Buffer.from(`${read("RABBITMQ_DEFAULT_USER")}:${read("RABBITMQ_DEFAULT_PASS")}`).toString("base64")}`, "content-type": "application/json" },
  });
  const text = await response.text();
  if (!response.ok) throw new Error(`broker: ${method} ${path} answered ${response.status} ${text}`);
  return (text === "" ? {} : JSON.parse(text)) as T;
}

export const publishDelivery = (payload: string) =>
  broker<{ routed: boolean }>("POST", "exchanges/%2F/amq.default/publish", { properties: { delivery_mode: 2 }, routing_key: DELIVERY_QUEUE, payload, payload_encoding: "string" });

/** The payloads in a queue, which stay there. */
export const peekQueue = async (queue: string) =>
  (await broker<Json[]>("POST", `queues/%2F/${queue}/get`, { count: 100, ackmode: "ack_requeue_true", encoding: "auto" })).map((message) => String(message.payload));

/** Standard output and standard error of a container since it was made. */
function logsOf(name: string): string {
  const read = spawnSync("docker", ["logs", name], { encoding: "utf8", timeout: 60_000, maxBuffer: 512 * 1024 * 1024 });
  if (read.status !== 0) throw new Error(`docker logs ${name}: ${read.stderr}`);
  return read.stdout + read.stderr;
}

export const workerLog = () => logsOf(WORKER_CONTAINER);

/**
 * The secret canary (G9): the token, in clear or as the Basic header, is in no log of api and worker, no row, no file of the broker
 * and no clone. Each place is also searched for something that must be there, so an empty search cannot pass.
 */
export function expectTokenNowhere() {
  const forms = [GIT_TOKEN, Buffer.from(`x-access-token:${GIT_TOKEN}`).toString("base64"), Buffer.from(GIT_TOKEN).toString("base64").replace(/=+$/, "")];
  const places: [string, string, string][] = [
    ["api log", logsOf(API_CONTAINER), "Git test hosts are active"],
    ["worker log", logsOf(WORKER_CONTAINER), "is on the remote"],
    ["database", docker(["exec", SQL_CONTAINER, "pg_dump", "-U", "taskpilot", "-d", "taskpilot", "--data-only"]), "github.e2e.test"],
    ["broker log", logsOf(BROKER_CONTAINER), "RabbitMQ"],
  ];
  for (const [place, text, present] of places) {
    expect(text.includes(present), `${place} was read`).toBe(true);
    for (const form of forms) expect(text.includes(form), `${place} holds the token`).toBe(false);
  }
  const files: [string, string, string][] = [[BROKER_CONTAINER, "/var/lib/rabbitmq", DELIVERY_QUEUE], [WORKER_CONTAINER, "/var/lib/taskpilot/repos", "github.e2e.test"]];
  for (const [name, folder, present] of files) {
    const count = (text: string) => Number(docker(["exec", name, "sh", "-c", 'grep -r -a -l -F -- "$1" "$2" | wc -l', "sh", text, folder]).trim());
    expect(count(present), `${folder} was read`).toBeGreaterThan(0);
    for (const form of forms) expect(count(form), `${folder} holds the token`).toBe(0);
  }
}
