import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import {
  API,
  MISSING_REPO_URL,
  PUBLIC_REPO_BRANCHES,
  PUBLIC_REPO_URL,
  SYNC_TIMEOUT_MS,
  archiveProject,
  createThrowawayProject,
  fakeRepositoryToken,
  kanbanSessions,
  outboundSkipReason,
  repositoryPath,
  type ApiSession,
  type Json,
  type KanbanSessions,
  type ThrowawayProject,
} from "./support";

// API-level E2E of the project repository link (task 3.5b G12, ADR 0112) against the running stack, through the Next proxy.
// Every test works in throwaway projects of its own (ada and grace are members, the outsider is not), so the per-project sync
// limiter (6 per minute) is never shared between tests, retries or runs.
let s: KanbanSessions;
let noNetwork: string | null = null;
const projects: ThrowawayProject[] = [];

// The one token of this file: every response of every call made through `call` is searched for it.
const TOKEN = fakeRepositoryToken();

// DECISION: the address filter case is opt-in (C13): it needs docker-compose.e2e-git.yml, which adds internal names to the
// allow-list. With E2E_GIT_FILTER=1 and without the override the link answers 400 and the test fails.
const GIT_FILTER = process.env.E2E_GIT_FILTER === "1";
const FILTER_SKIP_REASON = "needs docker-compose.e2e-git.yml loaded on api and worker: set E2E_GIT_FILTER=1 to run it (C13)";

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(150_000);
  const ctx = await playwright.request.newContext({ baseURL });
  s = await kanbanSessions(ctx);
  noNetwork = await outboundSkipReason(ctx);
  await ctx.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  const ctx = await playwright.request.newContext({ baseURL });
  for (const p of projects) await archiveProject(ctx, s.admin, p.id);
  await ctx.dispose();
});

async function newProject(request: APIRequestContext) {
  const project = await createThrowawayProject(request, s.admin, [s.ada, s.grace]);
  projects.push(project);
  return project;
}

type Method = "get" | "post" | "put" | "delete";

/** One API call whose status is asserted and whose headers and body must not contain the token. */
async function call(
  request: APIRequestContext,
  who: ApiSession | null,
  method: Method,
  url: string,
  status: number,
  data?: Json,
): Promise<{ res: APIResponse; body: Json }> {
  const res = await request[method](url, { headers: who?.headers ?? {}, data });
  const text = await res.text();
  expect(res.status(), `${method.toUpperCase()} ${url}: ${text}`).toBe(status);
  expect(text, "no token in a response body").not.toContain(TOKEN);
  expect(JSON.stringify(res.headers()), "no token in a response header").not.toContain(TOKEN);
  return { res, body: text ? (JSON.parse(text) as Json) : {} };
}

async function problem(request: APIRequestContext, who: ApiSession, method: Method, url: string, status: number, code: string, data?: Json) {
  const { res, body } = await call(request, who, method, url, status, data);
  expect(res.headers()["content-type"]).toContain("application/problem+json");
  expect(body.code).toBe(code);
  return { res, body };
}

const LINK_KEYS = ["allowAgentPush", "defaultBranch", "hasCredentials", "headCommit", "id", "lastSyncError", "lastSyncedAt", "repositorySizeBytes", "syncStale", "syncStatus", "url"];

/** The response is exactly the contract's RepositoryLink: no property that could carry a credential. */
function expectLinkShape(body: Json) {
  expect(Object.keys(body).sort()).toEqual(LINK_KEYS);
  expect(body.allowAgentPush, "nobody asked for agent push").toBe(false);
}

/** Polls GetProjectRepository until the sync is over and returns the link. */
async function settled(request: APIRequestContext, who: ApiSession, projectId: string): Promise<Json> {
  let link: Json = {};
  await expect
    .poll(
      async () => {
        link = (await call(request, who, "get", repositoryPath(projectId), 200)).body;
        return link.syncStatus;
      },
      { timeout: SYNC_TIMEOUT_MS, intervals: [500, 1000, 2000] },
    )
    .toMatch(/^(Succeeded|Failed)$/);
  expectLinkShape(link);
  return link;
}

async function succeeded(request: APIRequestContext, who: ApiSession, projectId: string): Promise<Json> {
  const link = await settled(request, who, projectId);
  expect(link, `sync of ${link.url}: ${link.lastSyncError}`).toMatchObject({ syncStatus: "Succeeded", lastSyncError: null });
  return link;
}

test.describe("repository sync (needs outbound network)", () => {
  test.beforeEach(() => {
    test.skip(noNetwork !== null, noNetwork ?? "");
  });

  test("link -> Succeeded -> branches -> Sync now -> Succeeded -> unlink", async ({ request }) => {
    test.setTimeout(2 * SYNC_TIMEOUT_MS + 60_000);
    const p = await newProject(request);
    const repo = repositoryPath(p.id);

    await problem(request, s.ada, "get", repo, 404, "Projects.RepositoryNotLinked");

    const linked = await call(request, s.ada, "post", repo, 201, { url: PUBLIC_REPO_URL, defaultBranch: "master" });
    expect(linked.res.headers()["location"]).toContain(`/projects/${p.id}/repository`);
    expectLinkShape(linked.body);
    expect(linked.body).toMatchObject({ url: PUBLIC_REPO_URL, defaultBranch: "master", hasCredentials: false, lastSyncedAt: null, headCommit: null });
    expect(["NeverSynced", "Queued"]).toContain(linked.body.syncStatus);

    const first = await succeeded(request, s.ada, p.id);
    expect(first.id).toBe(linked.body.id);
    expect(first.headCommit).toMatch(/^[0-9a-f]{40}$/);
    expect(first.repositorySizeBytes).toBeGreaterThan(0);
    expect(Date.parse(first.lastSyncedAt)).not.toBeNaN();

    const branches = (await call(request, s.grace, "get", `${repo}/branches`, 200)).body.items as Json[];
    expect(branches.map((b) => b.name).sort()).toEqual([...PUBLIC_REPO_BRANCHES].sort());
    expect(branches[0]).toMatchObject({ name: "master", isDefault: true, headCommit: first.headCommit });
    expect(branches.filter((b) => b.isDefault)).toHaveLength(1);
    const rest = branches.slice(1).map((b) => Date.parse(b.lastCommitAt));
    expect(rest).toEqual([...rest].sort((a, b) => b - a));

    const sync = await call(request, s.grace, "post", `${repo}/sync`, 202);
    expect(sync.res.headers()["location"]).toContain(`/projects/${p.id}/repository`);
    expect(sync.body.syncStatus).toBe("Queued");
    const second = await succeeded(request, s.ada, p.id);
    expect(second.headCommit).toBe(first.headCommit);
    expect(Date.parse(second.lastSyncedAt)).toBeGreaterThan(Date.parse(first.lastSyncedAt));

    await call(request, s.ada, "delete", repo, 204);
    await problem(request, s.ada, "get", repo, 404, "Projects.RepositoryNotLinked");
    await problem(request, s.ada, "get", `${repo}/branches`, 404, "Projects.RepositoryNotLinked");
    await problem(request, s.ada, "post", `${repo}/sync`, 404, "Projects.RepositoryNotLinked");
    await problem(request, s.ada, "delete", repo, 404, "Projects.RepositoryNotLinked");
  });

  test("token: omitted keeps it, null and empty clear it, and no response carries it", async ({ request }) => {
    test.setTimeout(3 * SYNC_TIMEOUT_MS + 60_000);
    const p = await newProject(request);
    const repo = repositoryPath(p.id);
    const same = { url: PUBLIC_REPO_URL, defaultBranch: "master" };

    const linked = await call(request, s.ada, "post", repo, 201, { ...same, credentials: TOKEN });
    expect(linked.body.hasCredentials).toBe(true);
    // The token is only sent when the host asks, so a public repository syncs with a made-up one (WS2).
    expect((await succeeded(request, s.ada, p.id)).hasCredentials).toBe(true);

    // Nothing changed: the token stays and no sync is queued.
    const unchanged = await call(request, s.ada, "put", repo, 200, same);
    expect(unchanged.body).toMatchObject({ hasCredentials: true, syncStatus: "Succeeded" });

    // Another branch, credentials omitted: kept, and a sync is queued.
    const kept = await call(request, s.ada, "put", repo, 200, { url: PUBLIC_REPO_URL, defaultBranch: "test" });
    expect(kept.body).toMatchObject({ id: linked.body.id, hasCredentials: true, defaultBranch: "test", syncStatus: "Queued" });
    expect(await succeeded(request, s.ada, p.id)).toMatchObject({ hasCredentials: true, defaultBranch: "test" });
    const branches = (await call(request, s.ada, "get", `${repo}/branches`, 200)).body.items as Json[];
    expect(branches[0]).toMatchObject({ name: "test", isDefault: true });

    const cleared = await call(request, s.ada, "put", repo, 200, { ...same, credentials: null });
    expect(cleared.body.hasCredentials).toBe(false);
    expect((await succeeded(request, s.ada, p.id)).hasCredentials).toBe(false);

    const replaced = await call(request, s.ada, "put", repo, 200, { ...same, credentials: TOKEN });
    expect(replaced.body.hasCredentials).toBe(true);
    // The change queued a sync. A second change while the Worker writes to the same link may answer 409 (Concurrency.Conflict).
    expect((await succeeded(request, s.ada, p.id)).hasCredentials).toBe(true);
    const emptied = await call(request, s.ada, "put", repo, 200, { ...same, credentials: "" });
    expect(emptied.body.hasCredentials).toBe(false);
    expect((await call(request, s.ada, "get", repo, 200)).body.hasCredentials).toBe(false);
  });

  test("a repository that does not exist ends as Failed with a fixed message and has no branches", async ({ request }) => {
    test.setTimeout(2 * SYNC_TIMEOUT_MS + 60_000);
    const p = await newProject(request);
    const repo = repositoryPath(p.id);
    await call(request, s.ada, "post", repo, 201, { url: MISSING_REPO_URL, defaultBranch: "master", credentials: TOKEN });
    const link = await settled(request, s.ada, p.id);
    expect(link).toMatchObject({ syncStatus: "Failed", lastSyncError: "Authentication failed.", lastSyncedAt: null, headCommit: null, hasCredentials: true });
    await problem(request, s.ada, "get", `${repo}/branches`, 409, "Projects.RepositoryNotSynced");
    // A failed sync can be requested again.
    expect((await call(request, s.ada, "post", `${repo}/sync`, 202)).body.syncStatus).toBe("Queued");
    expect((await settled(request, s.ada, p.id)).syncStatus).toBe("Failed");
  });

  test("a default branch that does not exist ends as Failed", async ({ request }) => {
    test.setTimeout(SYNC_TIMEOUT_MS + 60_000);
    const p = await newProject(request);
    await call(request, s.ada, "post", repositoryPath(p.id), 201, { url: PUBLIC_REPO_URL, defaultBranch: "taskpilot-no-such-branch" });
    expect(await settled(request, s.ada, p.id)).toMatchObject({ syncStatus: "Failed", lastSyncError: "Default branch not found." });
  });
});

test.describe("repository rules", () => {
  test("bad addresses are refused with their code on errors.url, on link and on update", async ({ request }) => {
    const p = await newProject(request);
    const repo = repositoryPath(p.id);
    const cases: [string, string][] = [
      ["http://github.com/octocat/Hello-World", "Projects.RepositoryUrlSchemeNotAllowed"],
      ["ssh://git@github.com/octocat/Hello-World.git", "Projects.RepositoryUrlSchemeNotAllowed"],
      ["git://github.com/octocat/Hello-World.git", "Projects.RepositoryUrlSchemeNotAllowed"],
      ["git@github.com:octocat/Hello-World.git", "Projects.RepositoryUrlSchemeNotAllowed"],
      [`https://user:${TOKEN}@github.com/octocat/Hello-World`, "Projects.RepositoryUrlInvalid"],
      [`${PUBLIC_REPO_URL}?ref=main`, "Projects.RepositoryUrlInvalid"],
      [`${PUBLIC_REPO_URL}#readme`, "Projects.RepositoryUrlInvalid"],
      ["https://git.example.org/octocat/Hello-World", "Projects.RepositoryHostNotAllowed"],
      ["https://github.com.example.org/octocat/Hello-World", "Projects.RepositoryHostNotAllowed"],
      ["https://github.com./octocat/Hello-World", "Projects.RepositoryHostNotAllowed"],
      ["https://127.0.0.1/octocat/Hello-World", "Projects.RepositoryHostNotAllowed"],
      ["https://169.254.169.254/latest/meta-data", "Projects.RepositoryHostNotAllowed"],
    ];
    for (const [url, code] of cases) {
      const { body } = await problem(request, s.ada, "post", repo, 400, code, { url, defaultBranch: "master" });
      expect(body.errors, url).toHaveProperty("url");
    }
    await problem(request, s.ada, "get", repo, 404, "Projects.RepositoryNotLinked");

    await call(request, s.ada, "post", repo, 201, { url: PUBLIC_REPO_URL, defaultBranch: "master" });
    for (const [url, code] of [cases[0], cases[7]]) await problem(request, s.ada, "put", repo, 400, code, { url, defaultBranch: "master" });
    expect((await call(request, s.ada, "get", repo, 200)).body.url).toBe(PUBLIC_REPO_URL);
  });

  test("a member without access gets 404 on all six operations", async ({ request }) => {
    const p = await newProject(request);
    const repo = repositoryPath(p.id);
    const body = { url: PUBLIC_REPO_URL, defaultBranch: "master" };
    const six: [Method, string, Json?][] = [
      ["get", repo],
      ["post", repo, { ...body, credentials: TOKEN }],
      ["put", repo, body],
      ["delete", repo],
      ["post", `${repo}/sync`],
      ["get", `${repo}/branches`],
    ];
    // Without a link, then with one: the answer never tells whether the project or the link exists.
    for (const [method, url, data] of six) await problem(request, s.outsider, method, url, 404, "Projects.NotFound", data);
    const { id } = (await call(request, s.ada, "post", repo, 201, body)).body;
    for (const [method, url, data] of six) await problem(request, s.outsider, method, url, 404, "Projects.NotFound", data);
    expect((await call(request, s.ada, "get", repo, 200)).body).toMatchObject({ id, hasCredentials: false });
    // Without a token: 401 on all six.
    for (const [method, url, data] of six) await call(request, null, method, url, 401, data);
  });

  test("a second link answers 409 and keeps the first", async ({ request }) => {
    const p = await newProject(request);
    const repo = repositoryPath(p.id);
    const first = await call(request, s.ada, "post", repo, 201, { url: PUBLIC_REPO_URL, defaultBranch: "master" });
    await problem(request, s.grace, "post", repo, 409, "Projects.RepositoryAlreadyLinked", {
      url: MISSING_REPO_URL,
      defaultBranch: "main",
      credentials: TOKEN,
    });
    expect((await call(request, s.ada, "get", repo, 200)).body).toMatchObject({ id: first.body.id, url: PUBLIC_REPO_URL, hasCredentials: false });
  });

  test("an archived project can link but not sync", async ({ request }) => {
    const p = await newProject(request);
    const repo = repositoryPath(p.id);
    await call(request, s.admin, "post", `${API}/projects/${p.id}/archival`, 200);
    projects.splice(projects.indexOf(p), 1); // already archived
    await call(request, s.ada, "post", repo, 201, { url: PUBLIC_REPO_URL, defaultBranch: "master" });
    await problem(request, s.ada, "post", `${repo}/sync`, 409, "Projects.Archived");
    await call(request, s.ada, "delete", repo, 204);
  });

  // DECISION: the 429 case runs in every run: seven quick calls on a project without a link (404 each, which the limiter counts
  // too), no waiting for the window and no sync queued. Rejected: leaving it to the HTTP tests of the Api only.
  // F1 fix: the partition is project + caller, so another member of the same project is not affected either.
  test("a caller's seventh sync request on a project in a minute is 429 with Retry-After; other callers and projects are not affected", async ({ request }) => {
    const p = await newProject(request);
    const other = await newProject(request);
    for (let i = 0; i < 6; i++) await problem(request, s.ada, "post", `${repositoryPath(p.id)}/sync`, 404, "Projects.RepositoryNotLinked");
    const { res } = await problem(request, s.ada, "post", `${repositoryPath(p.id)}/sync`, 429, "Http.TooManyRequests");
    expect(Number(res.headers()["retry-after"])).toBeGreaterThan(0);
    await problem(request, s.grace, "post", `${repositoryPath(p.id)}/sync`, 404, "Projects.RepositoryNotLinked");
    await problem(request, s.ada, "post", `${repositoryPath(other.id)}/sync`, 404, "Projects.RepositoryNotLinked");
  });

  // WS6 finding F1 (fixed by the lead): the limiter runs before authorization, so it is partitioned by project AND caller.
  test("F1: refused callers do not spend a project's sync quota", async ({ request }) => {
    const p = await newProject(request);
    const sync = `${repositoryPath(p.id)}/sync`;
    for (let i = 0; i < 3; i++) await call(request, null, "post", sync, 401);
    for (let i = 0; i < 3; i++) await problem(request, s.outsider, "post", sync, 404, "Projects.NotFound");
    await problem(request, s.ada, "post", sync, 404, "Projects.RepositoryNotLinked");
  });
});

test.describe("address filter (C13)", () => {
  test.skip(!GIT_FILTER, FILTER_SKIP_REASON);

  // localhost resolves to loopback, postgres to the compose network (RFC 1918): both are allow-listed by the override only.
  for (const host of ["localhost", "postgres"]) {
    test(`an allow-listed internal name (${host}) is refused by the Worker as "Host not allowed."`, async ({ request }) => {
      test.setTimeout(SYNC_TIMEOUT_MS + 60_000);
      const p = await newProject(request);
      const repo = repositoryPath(p.id);
      await call(request, s.ada, "post", repo, 201, { url: `https://${host}/taskpilot/internal.git`, defaultBranch: "main", credentials: TOKEN });
      expect(await settled(request, s.ada, p.id)).toMatchObject({ syncStatus: "Failed", lastSyncError: "Host not allowed.", headCommit: null });
      await problem(request, s.ada, "get", `${repo}/branches`, 409, "Projects.RepositoryNotSynced");
    });
  }
});
