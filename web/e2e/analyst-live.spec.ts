import fs from "node:fs/promises";
import path from "node:path";
import { expect, test } from "@playwright/test";
import { API, apiCreateTask, as, findProjectId, sharedSession, sfx, type ApiSession, type Json } from "./support";

const ENABLED = process.env.E2E_ANALYST_LIVE === "1";
const MODEL = process.env.OLLAMA_MODEL ?? process.env.E2E_OLLAMA_MODEL ?? "qwen2.5:0.5b";
const ENDPOINT = process.env.TASKPILOT_OLLAMA_URL ?? process.env.E2E_OLLAMA_ENDPOINT ?? "http://ollama:11434";
const CONFIG_PATH = `${API}/admin/ai-provider`;
let admin: ApiSession;
let projectId: string;
let previous: Json | null = null;

test.afterAll(async ({ playwright, baseURL }) => {
  if (!admin || !previous) return;
  const cleanup = await playwright.request.newContext({ baseURL });
  const { kind, endpoint, model, maxTokensPerRun } = previous;
  await cleanup.put(CONFIG_PATH, { headers: as(admin), data: { kind, endpoint, model, maxTokensPerRun } });
  await cleanup.dispose();
});

test("live analyst outcome smoke (verdicts are observations, not assertions)", async ({ request }, info) => {
  test.skip(!ENABLED, "set E2E_ANALYST_LIVE=1 and run against the ai profile to enable live model evaluation");
  test.setTimeout(31 * 60_000);
  admin = await sharedSession(request, "admin");
  projectId = await findProjectId(request, admin, "TaskPilot Platform");
  const got = await request.get(CONFIG_PATH, { headers: as(admin) });
  if (got.ok()) previous = (await got.json()) as Json;
  const config = await request.put(CONFIG_PATH, {
    headers: as(admin), data: { kind: "Ollama", endpoint: ENDPOINT, model: MODEL, maxTokensPerRun: 20_000 },
  });
  expect([200, 201], await config.text()).toContain(config.status());

  const samples = [
    { label: "vague", title: "Improve notifications", description: "Make notifications better for users." },
    { label: "medium", title: "Email digest settings", description: "Let users choose whether they receive a daily email digest, and let them change the delivery time." },
    { label: "clear", title: "Add a daily email digest preference", description: "Add an account setting that enables or disables a daily digest email. Send it at 09:00 in the user's selected time zone. The email contains tasks assigned to the user that changed in the previous 24 hours. Add tests for disabled delivery, time-zone scheduling, and an empty digest." },
  ];
  const observations: Json[] = [];
  for (const sample of samples) {
    const title = `${sample.title} ${sfx()}`;
    const created = await apiCreateTask(request, admin, projectId, title, `${sample.description} [live-smoke:${sample.label}]`);
    const started = Date.now();
    const queued = await request.post(`${API}/tasks/${created.task.id}/analyst-runs`, { headers: as(admin) });
    if (queued.status() !== 202) throw new Error(`QueueAnalystRun infrastructure failure (${queued.status()}): ${await queued.text()}`);
    const initial = (await queued.json()) as Json;
    const deadline = Date.now() + 10 * 60_000;
    let final: Json | undefined;
    while (Date.now() < deadline) {
      const current = await request.get(`${API}/agent-runs/${initial.id}`, { headers: as(admin) });
      if (!current.ok()) throw new Error(`GetAgentRun infrastructure failure (${current.status()}): ${await current.text()}`);
      final = (await current.json()) as Json;
      if (["Succeeded", "Failed", "Escalated", "Cancelled"].includes(final.status)) break;
      await new Promise((resolve) => setTimeout(resolve, 2_000));
    }
    if (!final || !["Succeeded", "Failed", "Escalated", "Cancelled"].includes(final.status)) throw new Error(`run ${initial.id} exceeded the ten-minute infrastructure timeout`);
    const roundsRes = await request.get(`${API}/tasks/${created.task.id}/refinement-rounds`, { headers: as(admin) });
    if (!roundsRes.ok()) throw new Error(`ListRefinementRounds infrastructure failure (${roundsRes.status()})`);
    const rounds = ((await roundsRes.json()) as Json).items as Json[];
    observations.push({
      label: sample.label, outcome: final.status, reason: final.reason ?? null,
      questions: rounds.flatMap((round) => ((round.questions ?? []) as Json[]).map((question) => question.text)),
      score: rounds.at(-1)?.proposedScore ?? null, tokens: final.tokenUsage?.total ?? 0,
      latencyMs: Date.now() - started, attempts: final.attempt,
    });
  }
  const output = path.resolve(info.config.rootDir, "../test-results/analyst-live.json");
  await fs.mkdir(path.dirname(output), { recursive: true });
  await fs.writeFile(output, `${JSON.stringify({ model: MODEL, endpoint: ENDPOINT, results: observations }, null, 2)}\n`);
  expect(observations).toHaveLength(3);
});
