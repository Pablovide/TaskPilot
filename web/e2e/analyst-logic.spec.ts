import { expect, test } from "@playwright/test";
import { activeRunChip, cardView } from "../src/components/board/model";
import { describeActivity, describeActivityChip, formatDuration } from "../src/lib/activity";
import {
  GENERIC_BLOCKER_TEXT,
  RUN_POLL_MS,
  describeBlocker,
  describeRun,
  formatElapsed,
  formatTokens,
  isRunActive,
  runPollInterval,
} from "../src/lib/api/analyst";
import type { AgentRun, AgentRunStatus, AnalystQueueBlocker, TaskCard } from "../src/lib/api/types";

// DECISION (task 3.6 WS4): pure analyst UI modules run under the Playwright runner without a page, like logic.spec.ts (the web
// project has no other unit runner and no package may be added). A separate file so WS5's E2E specs and logic.spec.ts stay untouched.

const run = (status: AgentRunStatus, extra: Partial<AgentRun> = {}): AgentRun => ({
  id: "r1",
  taskId: "t1",
  kind: "Analyst",
  status,
  queuedAt: "2026-12-03T10:00:00Z",
  startedAt: status === "Queued" ? null : "2026-12-03T10:00:05Z",
  finishedAt: null,
  reason: null,
  escalationKind: null,
  attempt: status === "Queued" ? 0 : 1,
  tokenBudget: 50000,
  tokenUsage: { input: 0, output: 0, total: 0 },
  limits: { maxReviewCycles: 3, maxTestCycles: 3, maxStageExecutions: 20, maxAttempts: 3 },
  reviewCycles: 0,
  testCycles: 0,
  totalStageExecutions: 0,
  stages: [],
  hasProposal: false,
  model: null,
  promptTemplate: null,
  cancellationRequestedAt: null,
  lastHeartbeatAt: null,
  ...extra,
});

test.describe("analyst run polling", () => {
  test("polls every 2 s while Queued or Running and stops on every terminal status", () => {
    expect(RUN_POLL_MS).toBe(2000);
    expect(runPollInterval("Queued")).toBe(2000);
    expect(runPollInterval("Running")).toBe(2000);
    for (const status of ["Succeeded", "Failed", "Escalated", "Cancelled"] as const) {
      expect(runPollInterval(status), status).toBe(false);
      expect(isRunActive(status), status).toBe(false);
    }
    expect(runPollInterval(undefined)).toBe(false);
    expect(runPollInterval(null)).toBe(false);
  });
});

test.describe("analyst blocker sentences (C14 / C15)", () => {
  const codes: AnalystQueueBlocker[] = [
    "Projects.Archived",
    "Agents.ProviderNotConfigured",
    "Refinement.MaxRoundsReached",
    "Refinement.QuestionsUnanswered",
    "Tasks.InvalidTransition",
    "Agents.RunAlreadyActive",
  ];

  test("every pre-check code has its own short sentence, never the raw code", () => {
    const sentences = codes.map((c) => describeBlocker(c));
    for (const [i, s] of sentences.entries()) {
      expect(s, codes[i]).toBeTruthy();
      expect(s).not.toContain(codes[i]);
      expect(s).not.toBe(GENERIC_BLOCKER_TEXT);
    }
    expect(new Set(sentences).size).toBe(codes.length);
  });

  test("no code means no reason; an unknown code gets the generic sentence", () => {
    expect(describeBlocker(null)).toBeUndefined();
    expect(describeBlocker(undefined)).toBeUndefined();
    expect(describeBlocker("Agents.SomethingNew")).toBe(GENERIC_BLOCKER_TEXT);
  });
});

test.describe("analyst run state (PipelineStage view)", () => {
  const now = new Date("2026-12-03T10:02:10Z").getTime();

  test("Queued -> pending 'Queued', active", () => {
    const view = describeRun(run("Queued"), now);
    expect(view).toMatchObject({ name: "Analyst", status: "pending", detail: "Queued", active: true, cancelling: false });
  });

  test("Running -> 'Analysing' with the elapsed time since start", () => {
    const view = describeRun(run("Running"), now);
    expect(view.status).toBe("running");
    expect(view.detail).toBe("Analysing · 2 min 05 s");
    expect(view.announcement).not.toContain("min"); // the live region never announces the ticking time
  });

  test("Running with a cancellation request -> 'Cancelling…', still active", () => {
    const view = describeRun(run("Running", { cancellationRequestedAt: "2026-12-03T10:02:00Z" }), now);
    expect(view).toMatchObject({ detail: "Cancelling…", active: true, cancelling: true });
  });

  test("terminal outcomes carry the C4 reason", () => {
    expect(describeRun(run("Succeeded"), now)).toMatchObject({ status: "done", detail: "Finished", active: false });
    expect(describeRun(run("Cancelled"), now)).toMatchObject({ detail: "Cancelled", active: false });
    const failed = describeRun(run("Failed", { reason: "The AI provider is unavailable." }), now);
    expect(failed).toMatchObject({ status: "blocked", detail: "Failed: The AI provider is unavailable." });
    expect(failed.announcement).toContain("The AI provider is unavailable.");
    const escalated = describeRun(run("Escalated", { reason: "The model output was invalid after 3 attempts.", escalationKind: "Blocked" }), now);
    expect(escalated.detail).toBe("Escalated: The model output was invalid after 3 attempts.");
    expect(describeRun(run("Failed", { reason: "  " }), now).detail).toBe("Failed");
  });

  test("formatElapsed and formatTokens", () => {
    expect(formatElapsed(0)).toBe("0 s");
    expect(formatElapsed(45_000)).toBe("45 s");
    expect(formatElapsed(125_000)).toBe("2 min 05 s");
    expect(formatElapsed(3_780_000)).toBe("1 h 03 min");
    expect(formatElapsed(-5)).toBe("0 s");
    expect(formatElapsed(Number.NaN)).toBe("0 s");
    expect(formatTokens(950)).toBe("950");
    expect(formatTokens(18_400)).toBe("18.4k");
    expect(formatTokens(50_000)).toBe("50k");
    expect(formatTokens(250_000)).toBe("250k");
    expect(formatTokens(-1)).toBe("0");
  });
});

const entry = (type: string, data: unknown) => ({ type, data: typeof data === "string" ? data : JSON.stringify(data) });
const sentence = (type: string, data: unknown) => describeActivity(entry(type, data)).sentence;

test.describe("timeline lines for the agent activity types (C16)", () => {
  test("AgentRunQueued", () => {
    expect(sentence("AgentRunQueued", { v: 1, kind: "Analyst", tokenBudget: 50000 })).toBe("queued the analyst");
    expect(sentence("AgentRunQueued", { v: 1 })).toBe("queued an agent run");
    expect(sentence("AgentRunQueued", "")).toBe("queued an agent run");
    expect(describeActivity(entry("AgentRunQueued", { v: 2 })).known).toBe(false);
  });

  test("AgentRunStarted", () => {
    expect(sentence("AgentRunStarted", { v: 1, kind: "Analyst", attempt: 1 })).toBe("started the analyst");
    expect(sentence("AgentRunStarted", { v: 1, kind: "Analyst", attempt: 2 })).toBe("started the analyst (attempt 2)");
    expect(sentence("AgentRunStarted", { v: 1 })).toBe("started an agent run");
  });

  test("AgentRunFinished: status, escalation kind, duration and sanitized reason; tokens exposed for the chip", () => {
    const ok = describeActivity(
      entry("AgentRunFinished", { v: 1, kind: "Analyst", status: "Succeeded", tokens: { input: 4200, output: 800, total: 5000 }, durationMs: 65000 }),
    );
    expect(ok.sentence).toBe("reported the analyst run succeeded after 1 min 05 s");
    expect(ok.tokens).toEqual({ input: 4200, output: 800, total: 5000 });
    expect(sentence("AgentRunFinished", { v: 1, kind: "Analyst", status: "Failed", reason: "The AI provider is unavailable.", durationMs: 12000 })).toBe(
      "reported the analyst run failed after 12 s: The AI provider is unavailable.",
    );
    expect(sentence("AgentRunFinished", { v: 1, kind: "Analyst", status: "Escalated", escalationKind: "TokenBudget", reason: "The run would exceed its token budget." })).toBe(
      "reported the analyst run escalated (token budget): The run would exceed its token budget.",
    );
    expect(sentence("AgentRunFinished", { v: 1, kind: "Analyst", status: "Cancelled" })).toBe("reported the analyst run was cancelled");
    expect(sentence("AgentRunFinished", { v: 1 })).toBe("finished an agent run");
    expect(describeActivity(entry("AgentRunFinished", { v: 1, status: "Succeeded", tokens: { input: "x" } })).tokens).toBeUndefined();
  });

  test("RefinementEvaluated: round, outcome, score and question count", () => {
    expect(sentence("RefinementEvaluated", { v: 1, roundNumber: 1, outcome: "Ready", proposedScore: 5, confirmedScore: 5, questions: 0 })).toBe(
      "evaluated refinement round 1: ready with score 5",
    );
    expect(sentence("RefinementEvaluated", { v: 1, roundNumber: 2, outcome: "NeedsAnotherRound", proposedScore: 8, questions: 2 })).toBe(
      "evaluated refinement round 2: needs another round (proposed score 8, 2 questions)",
    );
    expect(sentence("RefinementEvaluated", { v: 1, roundNumber: 1, outcome: "NeedsAnotherRound", questions: 1 })).toBe(
      "evaluated refinement round 1: needs another round (1 question)",
    );
    expect(sentence("RefinementEvaluated", { v: 1, outcome: "Weird" })).toBe("evaluated the refinement");
  });

  test("the chip shows model, tokens and cost (0 = local, the Ollama DECISION)", () => {
    expect(describeActivityChip({ model: "llama3.1:8b", tokenUsage: { input: 4200, output: 800, total: 5000 }, estimatedCostUsd: 0 })).toBe(
      "llama3.1:8b · 5000 tokens · local",
    );
    expect(describeActivityChip({ model: "gpt-x", tokenUsage: { input: 1, output: 1, total: 2 }, estimatedCostUsd: 0.0123 })).toBe("gpt-x · 2 tokens · $0.0123");
  });

  test("formatDuration", () => {
    expect(formatDuration(0)).toBe("0 s");
    expect(formatDuration(59_400)).toBe("59 s");
    expect(formatDuration(65_000)).toBe("1 min 05 s");
    expect(formatDuration(-1)).toBeUndefined();
    expect(formatDuration("12")).toBeUndefined();
  });
});

test.describe("board card chip for an active run", () => {
  const card = (activeRun: TaskCard["activeRun"]): TaskCard => ({
    id: "t",
    key: "TP-22",
    number: 22,
    title: "Email digest settings",
    status: "Backlog",
    position: 1,
    reporter: { kind: "Human", userId: "u1" },
    assignee: null,
    score: null,
    blocked: null,
    updatedAt: "2026-12-03T10:00:00Z",
    version: 3,
    commentCount: 0,
    attachmentCount: 0,
    linkCount: 0,
    blockedByOpen: 0,
    activeRun,
  });

  test("Running analyst -> 'Analysing…' in agent tone; Queued -> 'Queued'", () => {
    expect(activeRunChip(card({ id: "r", kind: "Analyst", status: "Running" }))).toBe("Analysing…");
    expect(activeRunChip(card({ id: "r", kind: "Analyst", status: "Queued" }))).toBe("Queued");
    expect(cardView(card({ id: "r", kind: "Analyst", status: "Running" }))).toMatchObject({ status: "Analysing…", statusTone: "agent" });
  });

  test("no field, null or a terminal run -> no chip (nothing is fetched per card)", () => {
    expect(activeRunChip(card(undefined))).toBeUndefined();
    expect(activeRunChip(card(null))).toBeUndefined();
    expect(activeRunChip(card({ id: "r", kind: "Analyst", status: "Succeeded" }))).toBeUndefined();
    expect(cardView(card(null)).status).toBeUndefined();
  });

  test("Blocked wins over the run chip", () => {
    const blocked = { ...card({ id: "r", kind: "Analyst", status: "Running" }), blocked: { text: "x", at: "2026-12-03T10:00:00Z" } };
    expect(cardView(blocked)).toMatchObject({ status: "Blocked", statusTone: "danger" });
  });
});
