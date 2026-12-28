// Pure helpers of the agent pipeline UI (tasks 3.7/3.8, P10, C20, C21, C26). No React, no DOM, never throws: WS5 unit-tests
// them in the e2e logic specs (ws4-report.md lists the functions).

import { COMMIT_NOT_SYNCED_CODE, COMMIT_NOT_SYNCED_TEXT, DELIVERY_IN_PROGRESS_TEXT, type NewRunBlockerCode } from "./delivery";
import type {
  AgentRun,
  AgentRunStage,
  AgentRunStatus,
  BoardActiveRun,
  EditKind,
  EscalationKind,
  PipelineProfile,
  PipelineStageName,
  RepositoryLink,
  SummaryOutcome,
  TaskStatus,
} from "./types";

/** The stages of the Minimal profile, in order. */
export const MINIMAL_STAGES: readonly PipelineStageName[] = ["Planner", "Implementer", "Reviewer"];

/** The stages of the Full profile, in order (F1). */
export const FULL_STAGES: readonly PipelineStageName[] = ["Planner", "Architect", "Implementer", "Reviewer", "Tester"];

/** F7: the stages to draw for a run; Minimal for a null or unknown profile. */
export const stagesOf = (profile: PipelineProfile | null | undefined): readonly PipelineStageName[] =>
  profile === "Full" ? FULL_STAGES : MINIMAL_STAGES;

/** C2 / C26: the board has no run limits, so the review loop bound it shows is the default 3. */
export const DEFAULT_MAX_REVIEW_CYCLES = 3;

export const DEFAULT_MAX_TEST_CYCLES = 3;

/** C6: the fixed label before the tester's text in the stage detail (the API sends that text without the static line). */
export const STATIC_VALIDATION_LABEL = "Static validation, no test was executed";

const ACTIVE: ReadonlySet<AgentRunStatus> = new Set(["Queued", "Running"]);
const isActive = (status: AgentRunStatus | null | undefined) => !!status && ACTIVE.has(status);

const count = (value: unknown, fallback = 0) =>
  typeof value === "number" && Number.isInteger(value) && value >= 0 ? value : fallback;

/** "<word> <pass>/<max>": the pass running now (or next), bounded by the limit. */
function loopLabel(word: string, cycles: unknown, maxCycles: unknown, defaultMax: number): string {
  const max = Math.max(count(maxCycles, defaultMax), 1);
  return `${word} ${Math.min(count(cycles) + 1, max)}/${max}`;
}

/** "Review 2/3". */
export const reviewLabel = (reviewCycles: unknown, maxReviewCycles: unknown = DEFAULT_MAX_REVIEW_CYCLES): string =>
  loopLabel("Review", reviewCycles, maxReviewCycles, DEFAULT_MAX_REVIEW_CYCLES);

/** "Test 2/3". */
export const testLabel = (testCycles: unknown, maxTestCycles: unknown = DEFAULT_MAX_TEST_CYCLES): string =>
  loopLabel("Test", testCycles, maxTestCycles, DEFAULT_MAX_TEST_CYCLES);

/**
 * C26: the board chip of a card's active run. Analyst: "Queued" / "Analysing…" (3.6). Pipeline while Running, from `nextStage`:
 * "Planning", "Designing", "Implementing", "Reviewing n/3" (n = reviewCycles + 1), "Testing" (the card has no test count, C8); Queued -> "Queued". DECISION: a Running pipeline without a
 * known next stage (older payload, or between the reviewer's pass and the success commit) reads "Running…". Terminal or no run ->
 * undefined (no chip).
 */
export function stageChipLabel(run: Pick<BoardActiveRun, "kind" | "status" | "nextStage" | "reviewCycles"> | null | undefined): string | undefined {
  if (!run || !isActive(run.status)) return undefined;
  if (run.status === "Queued") return "Queued";
  if (run.kind === "Analyst") return "Analysing…";
  switch (run.nextStage) {
    case "Planner":
      return "Planning";
    case "Architect":
      return "Designing";
    case "Implementer":
      return "Implementing";
    case "Reviewer": {
      const n = Math.min(count(run.reviewCycles) + 1, DEFAULT_MAX_REVIEW_CYCLES);
      return `Reviewing ${n}/${DEFAULT_MAX_REVIEW_CYCLES}`;
    }
    case "Tester":
      return "Testing";
    default:
      return "Running…";
  }
}

export type StageChipStatus = "done" | "running" | "pending" | "blocked";

export interface StageChipView {
  name: PipelineStageName;
  status: StageChipStatus;
  /** Caption under the name ("done", "running · Review 2/3", "bounced"). */
  detail: string;
  /** Recorded executions of this stage, oldest first. */
  executions: AgentRunStage[];
}

/**
 * The PipelineStage chips of a run (P10, F7), one per stage of its profile: done, running, pending or blocked.
 * - Active run: the `nextStage` chip is running (Queued: pending "queued"); a stage whose last outcome is Pass is done; a reviewer
 *   or tester whose last outcome is Bounce is pending "bounced" (an earlier stage reworks); a stage never recorded is pending.
 * - Terminal run: Pass -> done; Bounce, Blocked, MissingContext -> blocked; the stage that was next when a Failed / Escalated run
 *   stopped -> blocked "stopped"; anything else pending ("not run").
 * - Full only, the chips show the current loop: a Pass is outdated, so not done, once an earlier stage of the sequence was recorded
 *   after it or is next. The stage that is next is outdated too: it has to run again.
 * DECISION: the outdated rule is not applied to Minimal, whose chips must stay exactly as they were. It would differ there only for a
 * run that stopped with the implementer next after a bounce (done today, "stopped" in Full).
 */
export function describePipelineStages(
  run: Pick<AgentRun, "status" | "stages" | "nextStage" | "reviewCycles" | "limits"> & Partial<Pick<AgentRun, "profile" | "testCycles">>,
): StageChipView[] {
  const stages = Array.isArray(run.stages) ? run.stages : [];
  const active = isActive(run.status);
  const stopped = run.status === "Failed" || run.status === "Escalated";
  const full = run.profile === "Full";
  const sequence = stagesOf(run.profile);
  const loops: Partial<Record<PipelineStageName, string>> = {
    Reviewer: reviewLabel(run.reviewCycles, run.limits?.maxReviewCycles),
    Tester: testLabel(run.testCycles, run.limits?.maxTestCycles),
  };
  return sequence.map((name, position) => {
    const executions = stages.filter((s) => s?.stage === name);
    const lastIndex = stages.findLastIndex((s) => s?.stage === name);
    const last = stages[lastIndex];
    const isNext = run.nextStage === name;
    const loop = loops[name];
    if (active && isNext) {
      if (run.status === "Queued") return { name, status: "pending", detail: "queued", executions };
      return { name, status: "running", detail: loop ? `running · ${loop}` : "running", executions };
    }
    // A run that ended on this stage's own outcome (a loop limit, blocked) has it as its last record; otherwise the stage was to run again.
    if (full && stopped && isNext && lastIndex !== stages.length - 1) return { name, status: "blocked", detail: "stopped", executions };
    if (last) {
      const isEarlier = (stage: PipelineStageName | null | undefined) => !!stage && sequence.slice(0, position).includes(stage);
      const outdated = full && (isNext || isEarlier(run.nextStage) || stages.slice(lastIndex + 1).some((s) => isEarlier(s?.stage)));
      switch (last.outcome) {
        case "Pass":
          if (outdated) return { name, status: "pending", detail: active ? "pending" : "not run again", executions };
          return { name, status: "done", detail: loop ? `passed · ${loop}` : "done", executions };
        case "Bounce":
          return { name, status: active ? "pending" : "blocked", detail: "bounced", executions };
        case "MissingContext":
          return { name, status: "blocked", detail: "needs context", executions };
        case "Blocked":
          return { name, status: "blocked", detail: "blocked", executions };
      }
    }
    if (stopped && isNext) return { name, status: "blocked", detail: "stopped", executions };
    return { name, status: "pending", detail: active ? "pending" : run.status === "Queued" ? "queued" : "not run", executions };
  });
}

/** What the panel says for each escalation; the retry form follows it for every kind. */
export const ESCALATION_TEXT: Record<EscalationKind, string> = {
  MissingContext: "The agent needs more context. The task went back to Backlog and to the person who handed it over.",
  Blocked: "The agent was blocked. The task is flagged blocked and stays with the agent.",
  ReviewLoopLimit: "The reviewer bounced the change too many times. The task is flagged blocked and stays with the agent.",
  TestLoopLimit: "The tester bounced the change too many times. The task is flagged blocked and stays with the agent.",
  StageLimit: "The run reached its stage limit. The task is flagged blocked and stays with the agent.",
  TokenBudget: "The run used up its token budget. The task is flagged blocked and stays with the agent.",
};

/**
 * The proposal's `testSummary` as its first line (the fixed sentence of the server, shown prominently) and the text after it
 * (the tester's own words, Full only; "" in Minimal).
 */
export function splitTestSummary(testSummary: string): { headline: string; body: string } {
  const [headline = "", ...rest] = testSummary.trim().split(/\r?\n/);
  return { headline: headline.trim(), body: rest.join("\n").trim() };
}

/** The stage of the latest recorded MissingContext question, from the stage details (GetAgentRun only). */
export function missingContextQuestion(stages: readonly AgentRunStage[] | null | undefined): string | undefined {
  if (!Array.isArray(stages)) return undefined;
  for (let i = stages.length - 1; i >= 0; i--) {
    const d = stages[i]?.detail;
    const q = d?.planner?.missingContext ?? d?.implementer?.missingContext;
    if (typeof q === "string" && q.trim() !== "") return q.trim();
  }
  return undefined;
}

// ---- Patch file name (C21) ----

/**
 * C21: `TP-<n>-run-<short id>.diff`, short id = first 8 hex characters of the run id (hyphens skipped, lower case). The server's
 * Content-Disposition wins when present; this is the fallback and the name in the copyable command. A blank key gives "task".
 */
export function patchFileName(taskKey: string, runId: string): string {
  const key = (taskKey ?? "").trim().replace(/[^A-Za-z0-9-]/g, "") || "task";
  const short = (runId ?? "").toLowerCase().replace(/[^0-9a-f]/g, "").slice(0, 8) || "run";
  return `${key}-run-${short}.diff`;
}

/** The copyable command of the proposal view. */
export const gitApplyCommand = (taskKey: string, runId: string) => `git apply ${patchFileName(taskKey, runId)}`;

// ---- Unified diff parsing (the in-house viewer, P10; no package) ----

export type DiffLineType = "add" | "remove" | "context" | "note";

export interface DiffLine {
  type: DiffLineType;
  /** Line text without the leading marker and without a trailing CR. */
  text: string;
  /** 1-based line number in the old file (remove, context). */
  oldLine?: number;
  /** 1-based line number in the new file (add, context). */
  newLine?: number;
}

export interface DiffHunk {
  /** The `@@ -a,b +c,d @@ ...` line as received. */
  header: string;
  lines: DiffLine[];
}

export interface DiffFile {
  /** The path to show: the new path, or the old one for a deletion. */
  path: string;
  oldPath: string | null;
  newPath: string | null;
  kind: EditKind;
  added: number;
  removed: number;
  hunks: DiffHunk[];
}

const HUNK = /^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@/;

/** `a/src/x.ts` -> `src/x.ts`; `/dev/null` -> null; a tab-separated timestamp is dropped. */
function diffPath(raw: string, prefix: "a/" | "b/"): string | null {
  const value = raw.split("\t")[0]?.trim() ?? "";
  if (value === "/dev/null" || value === "") return null;
  return value.startsWith(prefix) ? value.slice(prefix.length) : value;
}

/**
 * Parses a `git apply` compatible unified diff (`---` / `+++` headers, optional `diff --git` lines, `@@` hunks, `\ No newline at
 * end of file` notes) into files, hunks and numbered lines. CRLF line ends are accepted and the CR is dropped from the text.
 * Tolerant: text before the first file header and malformed hunk headers are skipped; empty or non-string input gives [].
 * Kind: `--- /dev/null` -> Create, `+++ /dev/null` -> Delete, else Modify.
 */
export function parseUnifiedDiff(diff: string): DiffFile[] {
  if (typeof diff !== "string" || diff === "") return [];
  const lines = diff.split("\n");
  if (lines[lines.length - 1] === "") lines.pop();
  const files: DiffFile[] = [];
  let file: DiffFile | null = null;
  let hunk: DiffHunk | null = null;
  let oldNo = 0;
  let newNo = 0;
  // Lines the current hunk still expects; a `--- ` line inside a hunk is a removed line, not the next file.
  let oldLeft = 0;
  let newLeft = 0;
  for (let i = 0; i < lines.length; i++) {
    const line = (lines[i] ?? "").replace(/\r$/, "");
    const inHunk = hunk !== null && (oldLeft > 0 || newLeft > 0);
    if (!inHunk && line.startsWith("--- ") && (lines[i + 1] ?? "").startsWith("+++ ")) {
      const oldPath = diffPath(line.slice(4), "a/");
      const newPath = diffPath((lines[i + 1] ?? "").replace(/\r$/, "").slice(4), "b/");
      file = {
        path: newPath ?? oldPath ?? "",
        oldPath,
        newPath,
        kind: oldPath === null ? "Create" : newPath === null ? "Delete" : "Modify",
        added: 0,
        removed: 0,
        hunks: [],
      };
      files.push(file);
      hunk = null;
      i++;
      continue;
    }
    if (!file) continue;
    const match = inHunk ? null : HUNK.exec(line);
    if (match) {
      hunk = { header: line, lines: [] };
      file.hunks.push(hunk);
      oldNo = Number(match[1]);
      newNo = Number(match[3]);
      oldLeft = match[2] === undefined ? 1 : Number(match[2]);
      newLeft = match[4] === undefined ? 1 : Number(match[4]);
      continue;
    }
    if (!hunk) continue; // `diff --git`, `index`, mode lines between files
    const marker = line[0];
    const text = line.slice(1);
    if (marker === "+") {
      hunk.lines.push({ type: "add", text, newLine: newNo++ });
      file.added++;
      newLeft--;
    } else if (marker === "-") {
      hunk.lines.push({ type: "remove", text, oldLine: oldNo++ });
      file.removed++;
      oldLeft--;
    } else if (marker === "\\") {
      hunk.lines.push({ type: "note", text: line.slice(2) });
    } else if (marker === " " || line === "") {
      hunk.lines.push({ type: "context", text, oldLine: oldNo++, newLine: newNo++ });
      oldLeft--;
      newLeft--;
    } else {
      hunk = null; // a `diff --git` line of the next file
    }
  }
  return files;
}

// ---- Hand-over pre-checks shown in dialog 05 (P3 order, C13) ----

export type HandoverBlockerCode =
  | "Projects.Archived"
  | "Agents.ProviderNotConfigured"
  | "Projects.RepositoryNotSynced"
  | NewRunBlockerCode
  | "Tasks.AgentHandoverNotAllowed"
  | "Tasks.Blocked"
  | "Agents.RunAlreadyActive";

export interface HandoverBlocker {
  code: HandoverBlockerCode;
  text: string;
}

export interface HandoverCheckInput {
  /** From the project (GetProject / project list); undefined = not known yet. */
  projectArchived?: boolean;
  /** True when the analyst availability already reported `Agents.ProviderNotConfigured`; undefined = not known. */
  providerMissing?: boolean;
  /** The repository link (null = none linked, undefined = not loaded yet). */
  repository?: Pick<RepositoryLink, "syncStatus" | "lastSyncedAt"> | null;
  taskStatus: TaskStatus;
  blocked: boolean;
  /** C6: what `newRunBlocker` says; null or undefined = nothing. */
  delivery?: NewRunBlockerCode | null;
  /** What `notSyncedText` says; replaces the general text of that code. */
  notSyncedText?: string;
  /** Any Queued or Running run of the task. */
  hasActiveRun: boolean;
}

export const HANDOVER_BLOCKER_TEXT: Record<HandoverBlockerCode, string> = {
  "Projects.Archived": "The project is archived.",
  "Agents.ProviderNotConfigured": "No AI provider is configured. An admin can set one up in Admin · AI provider.",
  "Projects.RepositoryNotSynced": "The project needs a linked repository with a successful sync (Project settings · Repository).",
  "Agents.DeliveryInProgress": DELIVERY_IN_PROGRESS_TEXT,
  "Agents.DeliveredCommitNotSynced": COMMIT_NOT_SYNCED_TEXT,
  "Tasks.AgentHandoverNotAllowed":
    "Only a task in ToDo or Doing can go to the agent. Refine and promote a Backlog task first; move a Review task back to Doing for rework.",
  "Tasks.Blocked": "The task is blocked. Clear the block first.",
  "Agents.RunAlreadyActive": "An agent run is already active on this task.",
};

/**
 * P3 / C13 pre-checks the dialog can tell from data already loaded, in the server's order. Unknown inputs (undefined) are not
 * reported: the server stays the authority and answers the same codes as 409.
 */
export function handoverBlockers(input: HandoverCheckInput): HandoverBlocker[] {
  const codes: HandoverBlockerCode[] = [];
  if (input.projectArchived === true) codes.push("Projects.Archived");
  if (input.providerMissing === true) codes.push("Agents.ProviderNotConfigured");
  if (input.repository === null || (input.repository && (input.repository.syncStatus === "NeverSynced" || !input.repository.lastSyncedAt))) {
    codes.push("Projects.RepositoryNotSynced");
  }
  if (input.delivery) codes.push(input.delivery);
  if (input.taskStatus !== "ToDo" && input.taskStatus !== "Doing") codes.push("Tasks.AgentHandoverNotAllowed");
  if (input.blocked) codes.push("Tasks.Blocked");
  if (input.hasActiveRun) codes.push("Agents.RunAlreadyActive");
  return codes.map((code) => ({
    code,
    text: (code === COMMIT_NOT_SYNCED_CODE && input.notSyncedText) || HANDOVER_BLOCKER_TEXT[code],
  }));
}

/** Badge tone of a summary outcome. */
export const SUMMARY_OUTCOME_TONE: Record<SummaryOutcome, "success" | "warning" | "danger"> = {
  Completed: "success",
  Partial: "warning",
  Failed: "danger",
};

/** Summary body limit (C15). */
export const SUMMARY_BODY_MAX = 4000;
