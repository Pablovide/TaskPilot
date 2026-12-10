import { createServer } from "node:http";
import type { AddressInfo } from "node:net";
import { expect, test, type APIRequestContext } from "@playwright/test";
import {
  AI_ENABLED,
  AI_ENDPOINT,
  AI_MODEL,
  AI_PROVIDER_PATH,
  AI_SKIP_REASON,
  AI_WRONG_MODEL,
  MEMBER_PASSWORD,
  createThrowawayAdmin,
  deactivateUser,
  putAiProvider,
  sfx,
  sharedSession,
  workingOllama,
  type ApiSession,
  type Json,
  type ThrowawayAdmin,
} from "./support";

// API E2E of the AI provider admin operations (task 3.5a O13, ADR 0102) against the compose stack with profile `ai`.
// The configuration is a singleton shared by every test and spec: serial mode, and a working Ollama configuration at the end.

// The fixed sanitized messages of TestAiProvider (C8, AiProviderTestMessages), written out so a change of text shows up here.
const UNREACHABLE = "The AI provider could not be reached. Check the endpoint and that the server is running.";
const MODEL_NOT_AVAILABLE = "The configured model is not available on the AI provider.";
const NOT_SUPPORTED_YET = "The commercial provider arrives in phase 2 of task 3.5a";

// The adapter's connect timeout is 5 s (Ai__Ollama__ConnectTimeoutSeconds, ADR 0098) and there is one attempt per call. 15 s is
// three times that: room for DNS, the proxy and a loaded CPU, and still far from the 60 s cap of TestAiProvider and the 300 s
// request timeout, so it fails if the connect timeout stops applying.
const UNREACHABLE_LIMIT_MS = 15_000;
const TEST_PERMITS = Number(process.env.E2E_AI_TEST_PERMIT_LIMIT || 5);

// credentialKind and maxUsdPerCall: Claude Code CLI provider (ADR 0145), always present (null for Ollama).
const PROPERTIES = ["credentialKind", "endpoint", "hasApiKey", "kind", "maxTokensPerRun", "maxUsdPerCall", "model", "updatedAt", "updatedBy"];
const commercial = (apiKey: string) => ({ kind: "Commercial", model: "claude-sonnet-5-5", apiKey, maxTokensPerRun: 100_000 });
const fakeKey = () => `sk-e2e-${sfx()}-not-a-real-key`;

async function getProvider(request: APIRequestContext, s: ApiSession) {
  const res = await request.get(AI_PROVIDER_PATH, { headers: s.headers });
  const text = await res.text();
  return { status: res.status(), text, body: JSON.parse(text) as Json };
}

async function runTest(request: APIRequestContext, s: ApiSession) {
  const started = Date.now();
  const res = await request.post(`${AI_PROVIDER_PATH}/test`, { headers: s.headers, timeout: 90_000 });
  const elapsedMs = Date.now() - started;
  const text = await res.text();
  expect(res.status(), text).toBe(200);
  return { body: JSON.parse(text) as Json, text, elapsedMs };
}

function note(description: string) {
  test.info().annotations.push({ type: "ai", description });
  console.log(`    [ai] ${description}`);
}

test.describe("AI provider API", () => {
  test.skip(!AI_ENABLED, AI_SKIP_REASON);
  test.describe.configure({ mode: "serial" });

  let admin: ApiSession;
  let tester: ThrowawayAdmin; // the functional TestAiProvider calls (at most the 5 of its own window)
  let limited: ThrowawayAdmin; // the rate limit test (a fresh window)

  test.beforeAll(async ({ playwright }, info) => {
    const request = await playwright.request.newContext({ baseURL: info.project.use.baseURL });
    try {
      admin = await sharedSession(request, "admin");
      tester = await createThrowawayAdmin(request, admin, "E2E AI Tester");
      limited = await createThrowawayAdmin(request, admin, "E2E AI Limited");
    } finally {
      await request.dispose();
    }
  });

  test.afterAll(async ({ playwright }, info) => {
    const request = await playwright.request.newContext({ baseURL: info.project.use.baseURL });
    try {
      const s = await sharedSession(request, "admin");
      await putAiProvider(request, s, workingOllama());
      for (const a of [tester, limited]) if (a) await deactivateUser(request, s, a.session.userId);
    } finally {
      await request.dispose();
    }
  });

  test("GetAiProvider is 404 Agents.ProviderNotConfigured before the first configuration", async ({ request }) => {
    const res = await getProvider(request, admin);
    // The singleton cannot be deleted through the API, so this holds only on a clean stack (no seed, no earlier AI spec).
    test.skip(res.status === 200, `already configured (updatedAt ${res.body.updatedAt}): the 404 only exists on a clean stack`);
    expect(res.status, res.text).toBe(404);
    expect(res.body.code).toBe("Agents.ProviderNotConfigured");
    const probe = await request.post(`${AI_PROVIDER_PATH}/test`, { headers: tester.session.headers });
    expect(probe.status(), await probe.text()).toBe(404);
    expect(((await probe.json()) as Json).code).toBe("Agents.ProviderNotConfigured");
    note("clean stack: GetAiProvider and TestAiProvider answered 404 Agents.ProviderNotConfigured");
  });

  test("a member gets 403 Auth.AdminRequired on all three operations and changes nothing", async ({ request }) => {
    test.skip(!MEMBER_PASSWORD, "needs E2E_MEMBER_PASSWORD or Seed__DemoPassword");
    const ada = await sharedSession(request, "ada");
    const before = await getProvider(request, admin);
    const calls = [
      await request.get(AI_PROVIDER_PATH, { headers: ada.headers }),
      await request.put(AI_PROVIDER_PATH, { headers: ada.headers, data: { ...workingOllama(), model: "member-must-not-write" } }),
      await request.post(`${AI_PROVIDER_PATH}/test`, { headers: ada.headers }),
    ];
    for (const res of calls) {
      expect(res.status(), `${res.url()} ${await res.text()}`).toBe(403);
      expect(((await res.json()) as Json).code).toBe("Auth.AdminRequired");
    }
    const after = await getProvider(request, admin);
    expect(after.status).toBe(before.status);
    expect(after.body.model).toBe(before.body.model);
  });

  test("an anonymous caller gets 401 on all three operations", async ({ request }) => {
    expect((await request.get(AI_PROVIDER_PATH)).status()).toBe(401);
    expect((await request.put(AI_PROVIDER_PATH, { data: workingOllama() })).status()).toBe(401);
    expect((await request.post(`${AI_PROVIDER_PATH}/test`)).status()).toBe(401);
  });

  test("configure Ollama: 201 with Location the first time, 200 after; GET never contains a key", async ({ request }) => {
    const before = await getProvider(request, admin);
    const clean = before.status === 404;
    const first = await request.put(AI_PROVIDER_PATH, { headers: admin.headers, data: workingOllama() });
    expect(first.status(), await first.text()).toBe(clean ? 201 : 200);
    if (clean) expect(first.headers()["location"]).toBe(AI_PROVIDER_PATH);
    note(`first PUT of this test answered ${first.status()} (stack ${clean ? "clean" : "already configured"})`);
    const second = await request.put(AI_PROVIDER_PATH, { headers: admin.headers, data: workingOllama() });
    expect(second.status(), await second.text()).toBe(200);

    const got = await getProvider(request, admin);
    expect(got.status, got.text).toBe(200);
    expect(Object.keys(got.body).sort()).toEqual(PROPERTIES);
    expect(got.body).toMatchObject({ kind: "Ollama", model: AI_MODEL, endpoint: AI_ENDPOINT, maxTokensPerRun: 100_000, updatedBy: admin.userId });
    // A stored key survives a switch to Ollama and cannot be cleared (ADR 0099), so on a re-run (after the Commercial test)
    // the flag stays true. On a stack that never stored a key it is false.
    expect(got.body.hasApiKey).toBe(clean ? false : before.body.hasApiKey);
    note(`hasApiKey after configuring Ollama: ${got.body.hasApiKey}`);
    for (const text of [await first.text(), await second.text(), got.text]) expect(text).not.toMatch(/"apiKey"/i);
  });

  test("domain validation: Ollama without endpoint and a non-http endpoint are 400 and keep the stored config", async ({ request }) => {
    const cases: [Json, string][] = [
      [{ ...workingOllama(), endpoint: null }, "Agents.EndpointRequired"],
      [{ ...workingOllama(), endpoint: "ftp://ollama:11434" }, "Agents.EndpointInvalid"],
    ];
    for (const [data, code] of cases) {
      const res = await request.put(AI_PROVIDER_PATH, { headers: admin.headers, data });
      expect(res.status(), await res.text()).toBe(400);
      expect(((await res.json()) as Json).code).toBe(code);
    }
    expect((await getProvider(request, admin)).body.endpoint).toBe(AI_ENDPOINT);
  });

  test("TestAiProvider: ok true with the configured model and a latency", async ({ request }) => {
    await putAiProvider(request, admin, workingOllama());
    const { body, elapsedMs } = await runTest(request, tester.session);
    note(`ok test on ${AI_MODEL}: latencyMs ${body.latencyMs}, round trip ${elapsedMs} ms${body.ok ? "" : `, message: ${body.message}`}`);
    expect(body).toEqual({ ok: true, kind: "Ollama", model: AI_MODEL, latencyMs: expect.any(Number) });
    expect(body.latencyMs).toBeGreaterThan(0);
    expect(body.latencyMs).toBeLessThanOrEqual(elapsedMs);
  });

  test("TestAiProvider: a model that is not pulled is ok false with the model-not-available message", async ({ request }) => {
    await putAiProvider(request, admin, { ...workingOllama(), model: AI_WRONG_MODEL });
    const { body } = await runTest(request, tester.session);
    expect(body).toEqual({ ok: false, kind: "Ollama", model: AI_WRONG_MODEL, latencyMs: expect.any(Number), message: MODEL_NOT_AVAILABLE });
  });

  test("TestAiProvider: a closed port and an unroutable address are ok false unreachable, in bounded time", async ({ request }) => {
    for (const host of ["ollama:9", "10.255.255.1:11434"]) {
      await putAiProvider(request, admin, { ...workingOllama(), endpoint: `http://${host}` });
      const { body, text, elapsedMs } = await runTest(request, tester.session);
      note(`unreachable http://${host}: latencyMs ${body.latencyMs}, round trip ${elapsedMs} ms`);
      expect(body).toEqual({ ok: false, kind: "Ollama", model: AI_MODEL, latencyMs: expect.any(Number), message: UNREACHABLE });
      expect(elapsedMs).toBeLessThan(UNREACHABLE_LIMIT_MS);
      // SSRF (O5): neither the address nor exception text comes back.
      expect(text).not.toContain(host);
      expect(text).not.toMatch(/exception|refused|socket/i);
    }
  });

  test("Commercial: stored with a write-only key, TestAiProvider is ok false not-supported-yet", async ({ request }) => {
    const apiKey = fakeKey();
    const put = await putAiProvider(request, admin, commercial(apiKey));
    const got = await getProvider(request, admin);
    expect(got.body).toMatchObject({ kind: "Commercial", model: "claude-sonnet-5-5", endpoint: null, hasApiKey: true });
    expect(Object.keys(got.body).sort()).toEqual(PROPERTIES);
    // The seeded admin's own window: this is its only TestAiProvider call in this file.
    const { body, text } = await runTest(request, admin);
    expect(body).toEqual({ ok: false, kind: "Commercial", model: "claude-sonnet-5-5", latencyMs: expect.any(Number), message: NOT_SUPPORTED_YET });
    for (const t of [await put.text(), got.text, text]) {
      expect(t).not.toContain(apiKey);
      expect(t).not.toMatch(/"apiKey"/i);
    }
  });

  // FINDING F1 (ws5-report.md, fixed by the lead, M14: proxyTimeout 70 s): the web origin proxies /api with Next's default 30 s proxy timeout, shorter than the 60 s cap of
  // TestAiProvider. A provider that takes over 30 s (a cold or large model on CPU, a hanging server) gives the browser a plain-text
  // 500 instead of the 200 result. Fix (lead-only file): `experimental.proxyTimeout` above the cap in web/next.config.ts.
  // The hanging provider is a server of this test on the Docker host (E2E_HOST_FROM_API, Docker Desktop: host.docker.internal).
  test("TestAiProvider through the web origin answers ok false when the provider hangs past 30 s", async ({ request }) => {
    const hanging = createServer(() => {});
    await new Promise<void>((resolve) => hanging.listen(0, process.env.E2E_HANG_BIND || "127.0.0.1", resolve));
    try {
      const host = process.env.E2E_HOST_FROM_API || "host.docker.internal";
      await putAiProvider(request, admin, { ...workingOllama(), endpoint: `http://${host}:${(hanging.address() as AddressInfo).port}` });
      const { body } = await runTest(request, admin);
      expect(body).toMatchObject({ ok: false, message: UNREACHABLE });
    } finally {
      hanging.closeAllConnections();
      hanging.close();
    }
  });

  // Last of the TestAiProvider cases on purpose: it spends a whole window. It uses its own administrator, so no other call counts
  // against it, and the Commercial configuration, which answers without a network call, so all calls fall inside one 60 s window.
  test(`TestAiProvider is 429 after ${TEST_PERMITS} calls per minute per administrator`, async ({ request }) => {
    await putAiProvider(request, admin, commercial(fakeKey()));
    for (let i = 0; i < TEST_PERMITS; i++) await runTest(request, limited.session);
    const res = await request.post(`${AI_PROVIDER_PATH}/test`, { headers: limited.session.headers });
    expect(res.status(), await res.text()).toBe(429);
    expect(((await res.json()) as Json).code).toBe("Http.TooManyRequests");
    expect(Number(res.headers()["retry-after"])).toBeGreaterThan(0);
  });

  test("a working Ollama configuration is restored", async ({ request }) => {
    await putAiProvider(request, admin, workingOllama());
    expect((await getProvider(request, admin)).body).toMatchObject({ kind: "Ollama", model: AI_MODEL, endpoint: AI_ENDPOINT });
  });
});
