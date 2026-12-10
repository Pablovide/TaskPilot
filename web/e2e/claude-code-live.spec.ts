import { execFileSync } from "node:child_process";
import { expect, test, type APIRequestContext } from "@playwright/test";
import {
  AI_PROVIDER_PATH, API, SYNC_TIMEOUT_MS, apiActivity, apiCreateTask, apiMove, archiveProject, as, createThrowawayProject,
  findProjectId, kanbanSessions, outboundSkipReason, putAiProvider, repositoryPath, sfx, sharedSession, waitAgentRun,
  type ApiSession, type Json,
} from "./support";

// Live G6 smoke of the Claude Code CLI provider (contract C10, R1-02): the real CLI, the real service, real money. Opt-in
// (`E2E_CLAUDE_CODE_LIVE=1` and `TASKPILOT_CLAUDE_CODE_TOKEN`), against a stack WITHOUT docker-compose.e2e.yml (no fake CLI).
// The model's verdicts are observations, never a gate: only infrastructure failures fail a test.
const TOKEN = process.env.TASKPILOT_CLAUDE_CODE_TOKEN ?? "";
const ENABLED = process.env.E2E_CLAUDE_CODE_LIVE === "1";
const CREDENTIAL = process.env.TASKPILOT_CLAUDE_CODE_CREDENTIAL || "oauth";
const MODEL = "sonnet";
const API_CONTAINER = process.env.E2E_API_CONTAINER ?? "taskpilot-api-1";
const RUN_TIMEOUT_MS = 20 * 60_000;

// A trace would keep the body of the configure request, which carries the credential.
test.use({ trace: "off", screenshot: "off", video: "off" });
test.describe.configure({ mode: "default", retries: 0 });

// Previous Ollama configuration; set only once this spec has written the provider.
let restore: Json | null = null;

/** True when the api container is configured with the E2E fake CLI. False when Docker cannot tell. */
function usesFakeCli(): boolean {
  try {
    return execFileSync("docker", ["exec", API_CONTAINER, "printenv", "Ai__ClaudeCode__ExecutablePath"],
      { encoding: "utf8", timeout: 15_000, stdio: ["ignore", "pipe", "ignore"] }).includes("fake");
  } catch {
    return false;
  }
}

const claude = (apiKey: string): Json => ({
  kind: "ClaudeCodeCli", model: MODEL, credentialKind: CREDENTIAL === "apikey" ? "ApiKey" : "OAuthToken", apiKey,
  maxTokensPerRun: 100_000, maxUsdPerCall: 1,
});

/** One line of JSON per run, with the credential removed should any server text ever carry it. */
function observe(observation: Json) {
  console.log(JSON.stringify(observation).replaceAll(TOKEN, "[credential]"));
}

/** What every run reports. `retries` counts redelivered attempts; retries of one model call show only in the Worker log. */
async function runObservation(request: APIRequestContext, s: ApiSession, taskId: string, run: Json, latencyMs: number): Promise<Json> {
  const finished = ((await apiActivity(request, s, taskId)) as unknown as Json[])
    .find((e) => e.type === "AgentRunFinished" && e.tokenUsage?.total === run.tokenUsage?.total);
  return {
    runId: run.id, outcome: run.status, escalationKind: run.escalationKind ?? null, reason: run.reason ?? null,
    failureDetail: run.failureDetail ?? null, model: run.model ?? null, tokens: run.tokenUsage ?? null, latencyMs,
    reportedCostUsd: finished?.estimatedCostUsd ?? null, retries: Math.max(0, (run.attempt ?? 1) - 1),
  };
}

test.describe("Claude Code CLI live smoke (observations, not assertions)", () => {
  test.beforeAll(async ({ playwright, baseURL }) => {
    test.skip(!TOKEN, "set TASKPILOT_CLAUDE_CODE_TOKEN to run the live Claude Code smoke");
    test.skip(!ENABLED, "set E2E_CLAUDE_CODE_LIVE=1 and use a stack without docker-compose.e2e.yml (real CLI)");
    test.skip(usesFakeCli(), `${API_CONTAINER} runs the fake CLI: recreate the stack without docker-compose.e2e.yml`);
    expect(["oauth", "apikey"], "TASKPILOT_CLAUDE_CODE_CREDENTIAL").toContain(CREDENTIAL);
    const request = await playwright.request.newContext({ baseURL });
    try {
      const admin = await sharedSession(request, "admin");
      const got = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
      expect([200, 404]).toContain(got.status());
      const previous = got.ok() ? ((await got.json()) as Json) : null;
      // A stored credential cannot be read back, so one that this run would overwrite could not be restored.
      test.skip(!!previous && previous.kind !== "Ollama", "switch the provider to Ollama first: this smoke would overwrite its stored credential");
      restore = previous
        ? { kind: previous.kind, endpoint: previous.endpoint, model: previous.model, maxTokensPerRun: previous.maxTokensPerRun }
        : { kind: "Ollama", endpoint: "http://ollama:11434", model: process.env.OLLAMA_MODEL ?? "qwen2.5:0.5b", maxTokensPerRun: 100_000 };
      await putAiProvider(request, admin, claude(TOKEN));
    } finally {
      await request.dispose();
    }
  });

  test.afterAll(async ({ playwright, baseURL }) => {
    if (!restore) return;
    const request = await playwright.request.newContext({ baseURL });
    try {
      const admin = await sharedSession(request, "admin");
      // Ollama keeps a stored credential, so the real one is first replaced by a dummy. Review 2 R2-01: the restore runs even
      // if that step fails, and a failure of either is reported (a killed run cannot clean up: see running-locally.md).
      try {
        await putAiProvider(request, admin, claude("removed-after-live-smoke"));
      } finally {
        await putAiProvider(request, admin, restore);
      }
    } finally {
      await request.dispose();
    }
  });

  // The analyst samples used with Ollama in task 3.6 (analyst-live.spec.ts).
  const ANALYST_SAMPLES = [
    { label: "vague", title: "Improve notifications", description: "Make notifications better for users." },
    { label: "medium", title: "Email digest settings", description: "Let users choose whether they receive a daily email digest, and let them change the delivery time." },
    { label: "clear", title: "Add a daily email digest preference", description: "Add an account setting that enables or disables a daily digest email. Send it at 09:00 in the user's selected time zone. The email contains tasks assigned to the user that changed in the previous 24 hours. Add tests for disabled delivery, time-zone scheduling, and an empty digest." },
  ];

  for (const sample of ANALYST_SAMPLES) {
    test(`live analyst sample ${sample.label}`, async ({ request }) => {
      test.setTimeout(RUN_TIMEOUT_MS + 60_000);
      const admin = await sharedSession(request, "admin");
      const projectId = await findProjectId(request, admin, "TaskPilot Platform");
      const { task } = await apiCreateTask(request, admin, projectId, `${sample.title} ${sfx()}`, sample.description);
      const started = Date.now();
      const queued = await request.post(`${API}/tasks/${task.id}/analyst-runs`, { headers: as(admin) });
      expect(queued.status(), "QueueAnalystRun").toBe(202);
      const run = await waitAgentRun(request, admin, ((await queued.json()) as Json).id, RUN_TIMEOUT_MS);
      const latencyMs = Date.now() - started;
      const s = await sharedSession(request, "admin");
      const res = await request.get(`${API}/tasks/${task.id}/refinement-rounds`, { headers: as(s) });
      expect(res.status(), "ListRefinementRounds").toBe(200);
      const rounds = ((await res.json()) as Json).items as Json[];
      observe({
        sample: `analyst-${sample.label}`, ...(await runObservation(request, s, task.id, run, latencyMs)),
        questions: rounds.flatMap((r) => ((r.questions ?? []) as Json[]).map((q) => q.text)), score: rounds.at(-1)?.proposedScore ?? null,
      });
    });
  }

  test("live pipeline sample on Spoon-Knife", async ({ request }) => {
    test.setTimeout(RUN_TIMEOUT_MS + SYNC_TIMEOUT_MS + 60_000);
    const offline = await outboundSkipReason(request);
    test.skip(offline !== null, offline ?? "");
    const sessions = await kanbanSessions(request);
    const project = await createThrowawayProject(request, sessions.admin, [sessions.ada]);
    try {
      const repo = repositoryPath(project.id);
      const linked = await request.post(repo, { headers: as(sessions.ada), data: { url: "https://github.com/octocat/Spoon-Knife", defaultBranch: "main" } });
      expect(linked.status(), "LinkRepository").toBe(201);
      await expect.poll(async () => ((await (await request.get(repo, { headers: as(sessions.ada) })).json()) as Json).syncStatus,
        { timeout: SYNC_TIMEOUT_MS, intervals: [1000, 2000] }).toBe("Succeeded");

      const instruction = "Add the line 'Maintained with TaskPilot.' at the end of README.md. Change nothing else.";
      const created = await apiCreateTask(request, sessions.ada, project.id, "Add a line to the README", instruction);
      const moved = await apiMove(request, sessions.ada, created.task.id, created.etag, { to: "ToDo", score: 2 });
      const started = Date.now();
      const handover = await request.put(`${API}/tasks/${created.task.id}/assignee`, {
        headers: as(sessions.ada, { "If-Match": moved.etag }),
        data: { assignee: { kind: "Agent" }, workingBranch: "live/claude-code-readme", instruction },
      });
      expect(handover.status(), "hand-over").toBe(202);
      const run = await waitAgentRun(request, sessions.ada, ((await handover.json()) as Json).id, RUN_TIMEOUT_MS);
      const latencyMs = Date.now() - started;
      const ada = await sharedSession(request, "ada");
      // A proposal exists only after the server validated the edits; the patch is checked to be downloadable.
      const patch = run.hasProposal ? await request.get(`${API}/agent-runs/${run.id}/proposal/patch`, { headers: as(ada) }) : null;
      observe({
        sample: "pipeline-spoon-knife-S", ...(await runObservation(request, ada, created.task.id, run, latencyMs)),
        stages: ((run.stages ?? []) as Json[]).map((s) => `${s.stage}:${s.outcome}`), reviewCycles: run.reviewCycles,
        diffValid: !!patch?.ok(), patchLines: patch?.ok() ? (await patch.text()).split("\n").length : 0,
      });
    } finally {
      await archiveProject(request, await sharedSession(request, "admin"), project.id);
    }
  });
});
