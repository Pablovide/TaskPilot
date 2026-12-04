import fs from "node:fs/promises";
import path from "node:path";
import { expect, test } from "@playwright/test";
import {
  API, PUBLIC_REPO_URL, SYNC_TIMEOUT_MS, apiAssign, apiCreateTask, apiGetTask, apiMove, archiveProject, as, createThrowawayProject,
  kanbanSessions, outboundSkipReason, repositoryPath, restoreProvider, type Json,
} from "./support";

// Live pipeline smoke (tasks 3.7/3.8, contract P12): one hand-over on a small sample task against octocat/Hello-World with the
// real Ollama model. Opt-in (`E2E_PIPELINE_LIVE=1`, `--profile ai`); the outcome is G6 data recorded in status.md, never a gate:
// only infrastructure failures fail the test, the model's verdict is an observation.
const ENABLED = process.env.E2E_PIPELINE_LIVE === "1";
const MODEL = process.env.OLLAMA_MODEL ?? process.env.E2E_OLLAMA_MODEL ?? "qwen2.5:0.5b";
const ENDPOINT = process.env.TASKPILOT_OLLAMA_URL ?? process.env.E2E_OLLAMA_ENDPOINT ?? "http://ollama:11434";
const TERMINAL = ["Succeeded", "Failed", "Escalated", "Cancelled"];

test("live pipeline smoke (the outcome is an observation, not an assertion)", async ({ request }, info) => {
  test.skip(!ENABLED, "set E2E_PIPELINE_LIVE=1 and run against the ai profile to enable the live pipeline smoke");
  test.setTimeout(35 * 60_000);
  const skip = await outboundSkipReason(request);
  test.skip(!!skip, skip ?? "");
  const sessions = await kanbanSessions(request);
  const got = await request.get(`${API}/admin/ai-provider`, { headers: as(sessions.admin) });
  const previous = got.ok() ? ((await got.json()) as Json) : null;
  const project = await createThrowawayProject(request, sessions.admin, [sessions.ada]);
  try {
    const config = await request.put(`${API}/admin/ai-provider`, {
      headers: as(sessions.admin), data: { kind: "Ollama", endpoint: ENDPOINT, model: MODEL, maxTokensPerRun: 50_000 },
    });
    expect([200, 201], await config.text()).toContain(config.status());

    const repo = repositoryPath(project.id);
    const linked = await request.post(repo, { headers: as(sessions.ada), data: { url: PUBLIC_REPO_URL, defaultBranch: "master" } });
    expect(linked.status(), await linked.text()).toBe(201);
    await expect.poll(async () => {
      const res = await request.get(repo, { headers: as(sessions.ada) });
      return res.ok() ? (await res.json()).syncStatus : "error";
    }, { timeout: SYNC_TIMEOUT_MS, intervals: [1000, 2000] }).toBe("Succeeded");

    const created = await apiCreateTask(request, sessions.ada, project.id, "Change the README greeting",
      "The README of the repository says 'Hello World!'. Change that greeting to 'Hello TaskPilot!' and change nothing else.");
    let { task, etag } = await apiAssign(request, sessions.ada, created.task.id, created.etag, sessions.ada.userId,
      { workingBranch: "live/readme-greeting", contextNote: "Small sample task for the live smoke." });
    ({ task, etag } = await apiMove(request, sessions.ada, task.id, etag, { to: "ToDo", score: 2 }));

    const started = Date.now();
    const handover = await request.put(`${API}/tasks/${task.id}/assignee`, {
      headers: as(sessions.ada, { "If-Match": etag }),
      data: {
        assignee: { kind: "Agent" }, workingBranch: "live/readme-greeting", contextNote: "The README is the only file to change.",
        instruction: "Replace the text 'Hello World!' in README with 'Hello TaskPilot!'.",
      },
    });
    if (handover.status() !== 202) throw new Error(`hand-over infrastructure failure (${handover.status()}): ${await handover.text()}`);
    const runId = ((await handover.json()) as Json).id as string;

    let run: Json = {};
    const deadline = Date.now() + 30 * 60_000;
    while (Date.now() < deadline) {
      const res = await request.get(`${API}/agent-runs/${runId}`, { headers: as(sessions.ada) });
      if (!res.ok()) throw new Error(`GetAgentRun infrastructure failure (${res.status()})`);
      run = (await res.json()) as Json;
      if (TERMINAL.includes(run.status)) break;
      await new Promise((resolve) => setTimeout(resolve, 3_000));
    }
    if (!TERMINAL.includes(run.status)) throw new Error(`run ${runId} exceeded the 30-minute infrastructure timeout`);

    let patch: string | null = null;
    if (run.hasProposal) {
      const res = await request.get(`${API}/agent-runs/${runId}/proposal/patch`, { headers: as(sessions.ada) });
      patch = res.ok() ? await res.text() : null;
    }
    const after = (await apiGetTask(request, sessions.ada, task.id)).task;
    const observation = {
      model: MODEL, endpoint: ENDPOINT, runId, status: run.status, escalationKind: run.escalationKind ?? null, reason: run.reason ?? null,
      stages: ((run.stages ?? []) as Json[]).map((s) => `${s.stage}:${s.outcome}`), reviewCycles: run.reviewCycles,
      tokens: run.tokenUsage?.total ?? 0, attempts: run.attempt, latencyMs: Date.now() - started,
      proposalValidated: !!run.hasProposal, patchLines: patch ? patch.split("\n").length : 0,
      patchTouchesReadmeOnly: patch ? /^diff --git a\/README b\/README/m.test(patch) && (patch.match(/^diff --git/gm) ?? []).length === 1 : null,
      taskStatus: after.status, taskBlocked: !!after.blocked, assigneeKind: after.assignee?.kind ?? null,
    };
    const output = path.resolve(info.config.rootDir, "../test-results/pipeline-live.json");
    await fs.mkdir(path.dirname(output), { recursive: true });
    await fs.writeFile(output, `${JSON.stringify(observation, null, 2)}\n`);
    console.log(JSON.stringify(observation));
  } finally {
    await restoreProvider(request, sessions.admin, previous);
    await archiveProject(request, sessions.admin, project.id);
  }
});
