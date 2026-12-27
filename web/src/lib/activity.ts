// The ONE place that parses ActivityEntry.data (docs/domain/activity.md, ADR 0088 / 0092). Pure: no React, no DOM, never throws.
// The timeline renders `describeActivity(entry).sentence` after the actor's name ("Ada" + "moved from ToDo to Doing").

import { deliveryFailureText } from "./api/delivery";

export interface ActivityInput {
  type: string;
  /** Compact JSON text (`v: 1`); may be empty or garbage: the reader never trusts it. */
  data: string;
}

export interface ActivityView {
  /** Predicate without the actor, lower case, e.g. "moved from ToDo to Doing". */
  sentence: string;
  /** Comment entries: the comment id, so the UI can link to `#comment-<id>`. */
  commentId?: string;
  /** False for an unknown type or unreadable data (the generic line). */
  known: boolean;
  /** AgentRunFinished: `data.tokens`, the chip's fallback when the entry's `tokenUsage` column is null (C16). */
  tokens?: { input: number; output: number; total: number };
  /** AgentChangesDelivered: shown after the sentence, as a link only when the URL passes `pullRequestHref`. */
  pullRequest?: { number: number; url: string | undefined };
}

export interface ActivityMetaInput {
  tokenUsage?: { input: number; output: number; total: number } | null;
  model?: unknown;
  estimatedCostUsd?: unknown;
}

/**
 * Cost for the chip. DECISION: 0 -> "local" (Ollama inference is free; "$0.0000" would read as a priced call); a positive value shows
 * 4 decimals ("$0.0123") and anything below that precision "<$0.0001"; null, absent, negative, NaN or non-number -> undefined (nothing).
 */
export function formatEstimatedCost(cost: unknown): string | undefined {
  if (typeof cost !== "number" || !Number.isFinite(cost) || cost < 0) return undefined;
  if (cost === 0) return "local";
  if (cost < 0.0001) return "<$0.0001";
  return `$${cost.toFixed(4)}`;
}

/**
 * The agent chip text of a timeline entry (O9): "<model> · <n> tokens · <cost>", each part only when present, so a 3.4 entry
 * (tokens only) keeps "<n> tokens". Tolerant: a blank or non-string model and a bad cost are skipped. Empty string = no chip.
 */
export function describeActivityChip(entry: ActivityMetaInput): string {
  const model = typeof entry.model === "string" && entry.model.trim() !== "" ? entry.model.trim() : undefined;
  const tokens = entry.tokenUsage ? `${entry.tokenUsage.total} tokens` : undefined;
  return [model, tokens, formatEstimatedCost(entry.estimatedCostUsd)].filter(Boolean).join(" · ");
}

export const GENERIC_SENTENCE = "recorded an activity";

const LINK_TYPE_LABEL: Record<string, string> = { RelatesTo: "relates to", Blocks: "blocks", DependsOn: "depends on" };
const UNASSIGN_WORDS: Record<string, string> = { MovedToBacklog: "moved to Backlog", MovedToToDo: "moved to ToDo" };
const STATUS_NAMES = new Set(["Backlog", "ToDo", "Doing", "Review", "Done"]);

type Json = Record<string, unknown>;

const isObject = (value: unknown): value is Json => typeof value === "object" && value !== null && !Array.isArray(value);
const text = (value: unknown): string | undefined => (typeof value === "string" && value.trim() !== "" ? value : undefined);

/** Parses `data`; null for anything that is not a JSON object. A `v` other than 1 (when present) also gives null (generic line). */
export function parseActivityData(data: string): Json | null {
  try {
    const parsed: unknown = JSON.parse(data);
    if (!isObject(parsed)) return null;
    if ("v" in parsed && parsed.v !== 1) return null;
    return parsed;
  } catch {
    return null;
  }
}

/** True when `data` is a JSON object whose `v` is present and not 1. */
function hasOtherVersion(data: string): boolean {
  try {
    const parsed: unknown = JSON.parse(data);
    return isObject(parsed) && "v" in parsed && parsed.v !== 1;
  } catch {
    return false;
  }
}

function refName(ref: unknown): string | undefined {
  if (!isObject(ref)) return undefined;
  // The agent has no name on the wire: show the same label as everywhere else.
  if (ref.kind === "Agent") return "AI Agent";
  return text(ref.name) ?? "a teammate";
}

const linkLabel = (type: unknown) => (typeof type === "string" ? (LINK_TYPE_LABEL[type] ?? "relates to") : undefined);

/**
 * Bytes -> "512 B", "1.5 KB", "240 KB", "10 MB". DECISION: binary units (1 KB = 1024 B, so the 10 MiB limit shows as "10 MB"), one
 * decimal that is dropped when it is ".0" ("240 KB", not "240.0 KB"); B has no decimal; a value that rounds up to 1024 moves to the
 * next unit. Negative, NaN or non-finite -> "0 B".
 */
export function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return "0 B";
  const units = ["B", "KB", "MB", "GB"];
  let value = bytes;
  let unit = 0;
  while (unit < units.length - 1 && Math.round(value * 10) / 10 >= 1024) {
    value /= 1024;
    unit += 1;
  }
  if (unit === 0) return `${Math.round(value)} B`;
  const rounded = Math.round(value * 10) / 10;
  return `${Number.isInteger(rounded) ? rounded : rounded.toFixed(1)} ${units[unit]}`;
}

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

const ABSOLUTE_DATE = new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
const ABSOLUTE_DATE_TIME = new Intl.DateTimeFormat("en-GB", {
  day: "numeric",
  month: "short",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
  timeZone: "UTC",
});

/** Absolute time for the `title` tooltip, in UTC (same DECISION as the rest of the task page). Invalid input -> "". */
export function formatAbsoluteTime(iso: string): string {
  const time = new Date(iso);
  return Number.isNaN(time.getTime()) ? "" : `${ABSOLUTE_DATE_TIME.format(time)} UTC`;
}

/** UTC calendar date ("12 Oct 2026"). Invalid input -> "". */
export function formatDateUtc(iso: string): string {
  const time = new Date(iso);
  return Number.isNaN(time.getTime()) ? "" : ABSOLUTE_DATE.format(time);
}

/**
 * "just now" (< 1 min, or a clock-skewed future time), "5 min ago", "3 h ago", "2 d ago" (< 7 days), then the UTC date ("12 Oct 2026").
 * `now` is a parameter so the function stays pure and testable. Invalid input -> "".
 */
export function formatRelativeTime(iso: string, now: number = Date.now()): string {
  const time = new Date(iso).getTime();
  if (Number.isNaN(time)) return "";
  const diff = now - time;
  if (diff < MINUTE) return "just now";
  if (diff < HOUR) return `${Math.floor(diff / MINUTE)} min ago`;
  if (diff < DAY) return `${Math.floor(diff / HOUR)} h ago`;
  if (diff < 7 * DAY) return `${Math.floor(diff / DAY)} d ago`;
  return ABSOLUTE_DATE.format(new Date(time));
}


// ---- Agent run and refinement entries (task 3.6, C16). Fields are optional: without them the short sentences of 3.4 stay. ----

const OUTCOME_WORDS: Record<string, string> = { Ready: "ready", NeedsAnotherRound: "needs another round", Open: "open" };
const STATUS_WORDS: Record<string, string> = { Succeeded: "succeeded", Failed: "failed", Escalated: "escalated", Cancelled: "was cancelled" };
const ESCALATION_WORDS: Record<string, string> = {
  MissingContext: "missing context",
  Blocked: "blocked",
  ReviewLoopLimit: "review loop limit",
  TestLoopLimit: "test loop limit",
  StageLimit: "stage limit",
  TokenBudget: "token budget",
};

const isCount = (value: unknown): value is number => typeof value === "number" && Number.isInteger(value) && value >= 0;

/** "the analyst" / "the pipeline" / "an agent run". */
function runName(kind: unknown): string {
  if (kind === "Analyst") return "the analyst";
  if (kind === "Pipeline") return "the pipeline";
  return "an agent run";
}

/** "1 min 05 s", "12 s"; undefined for a missing or negative value. */
export function formatDuration(ms: unknown): string | undefined {
  if (typeof ms !== "number" || !Number.isFinite(ms) || ms < 0) return undefined;
  const total = Math.round(ms / 1000);
  const m = Math.floor(total / 60);
  const s = total % 60;
  return m > 0 ? `${m} min ${String(s).padStart(2, "0")} s` : `${s} s`;
}

function tokensOf(value: unknown): ActivityView["tokens"] {
  if (!isObject(value) || !isCount(value.input) || !isCount(value.output) || !isCount(value.total)) return undefined;
  return { input: value.input, output: value.output, total: value.total };
}

function startedSentence(d: Json): string | undefined {
  if (d.kind === undefined) return undefined;
  const attempt = isCount(d.attempt) && d.attempt > 1 ? ` (attempt ${d.attempt})` : "";
  return `started ${runName(d.kind)}${attempt}`;
}

/** ", 1 review loop", ", 2 test loops"; "" for none. */
const loopText = (word: string, cycles: unknown) => (isCount(cycles) && cycles > 0 ? `, ${cycles} ${word} ${cycles === 1 ? "loop" : "loops"}` : "");

/** "the analyst run succeeded in 12 s", "the analyst run failed: The AI provider is unavailable.", "… escalated (token budget): …". */
function finishedSentence(d: Json): string | undefined {
  const status = typeof d.status === "string" ? STATUS_WORDS[d.status] : undefined;
  if (!status) return undefined;
  const subject = d.kind === "Analyst" ? "the analyst run" : d.kind === "Pipeline" ? "the pipeline run" : "the agent run";
  const escalation = typeof d.escalationKind === "string" && ESCALATION_WORDS[d.escalationKind] ? ` (${ESCALATION_WORDS[d.escalationKind]})` : "";
  const duration = formatDuration(d.durationMs);
  const reason = text(d.reason);
  // `testCycles` (Full profile) is optional: entries without it, and every Minimal run, read as before.
  const loops = d.kind === "Pipeline" ? loopText("review", d.reviewCycles) + loopText("test", d.testCycles) : "";
  return `reported ${subject} ${status}${escalation}${duration ? ` after ${duration}` : ""}${loops}${reason ? `: ${reason.trim()}` : ""}${followUpText(d.followUp)}`;
}

// ---- Pipeline and memory entries (tasks 3.7/3.8, C14, C16) ----

/**
 * C16: `followUp` = `not-applied:<error code>` when a choreography step after the run could not be applied. Known codes read as a
 * cause, any other code is shown as is (it is a fixed server code, never model text). Anything else -> "".
 */
const FOLLOW_UP_WORDS: Record<string, string> = {
  "Tasks.Blocked": "the task is blocked",
  "Tasks.InvalidTransition": "the task had already moved",
  "Tasks.SameAssignee": "the task already had that assignee",
  "Tasks.TaskClosed": "the task is closed",
};

export function followUpText(value: unknown): string {
  if (typeof value !== "string" || !value.startsWith("not-applied:")) return "";
  const code = value.slice("not-applied:".length).trim();
  if (code === "") return "; not applied";
  return `; not applied: ${FOLLOW_UP_WORDS[code] ?? code}`;
}

const STAGE_WORDS: Record<string, string> = {
  Planner: "planner",
  Architect: "architect",
  Implementer: "implementer",
  Reviewer: "reviewer",
  Tester: "tester",
};
const STAGE_OUTCOME_WORDS: Record<string, string> = {
  Pass: "passed",
  Bounce: "bounced the change back",
  Blocked: "was blocked",
  MissingContext: "asked for more context",
};

/** "completed the planner stage (passed)", "completed the reviewer stage, cycle 2 (bounced the change back)". */
function stageSentence(d: Json): string | undefined {
  const stage = typeof d.stage === "string" ? STAGE_WORDS[d.stage] : undefined;
  if (!stage) return undefined;
  const cycle = isCount(d.cycle) && d.cycle > 1 ? `, cycle ${d.cycle}` : "";
  const outcome = typeof d.outcome === "string" ? STAGE_OUTCOME_WORDS[d.outcome] : undefined;
  return `completed the ${stage} stage${cycle}${outcome ? ` (${outcome})` : ""}`;
}

/** "handed this to AI Agent on branch tp-12-x: “Add a retry…”" (the instruction excerpt is already <= 140 chars, C14). */
function handoverSentence(d: Json): string {
  const to = refName(d.to) ?? "AI Agent";
  const branch = text(d.branch);
  const instruction = text(d.instruction);
  return `handed this to ${to}${branch ? ` on branch ${branch.trim()}` : ""}${instruction ? `: “${instruction.trim()}”` : ""}`;
}

const SUMMARY_OUTCOME_WORDS: Record<string, string> = { Completed: "completed", Partial: "partial", Failed: "failed" };

/** "added a run summary (completed)", "added a note to the task memory (partial)". */
function summarySentence(d: Json): string {
  const outcome = typeof d.outcome === "string" ? SUMMARY_OUTCOME_WORDS[d.outcome] : undefined;
  const what = d.authorKind === "Agent" || text(d.runId) ? "added a run summary" : "added a note to the task memory";
  return `${what}${outcome ? ` (${outcome})` : ""}`;
}

// R8 + 3.6 review 1 R1-15: the analyst's automatic promotion failed; the round's one entry carries `promotion: "Failed"` and the
// domain error code. Known codes read as a cause, any other code only says the promotion failed.
const PROMOTION_ERROR_WORDS: Record<string, string> = {
  "Tasks.Blocked": "the task is blocked",
  "Tasks.InvalidTransition": "the task is no longer in Backlog",
};

function promotionFailure(d: Json): string {
  if (d.promotion !== "Failed") return "";
  // 3.6 review 2 R2-02: a human moved the task out of Backlog during the run; their move and score win.
  if (d.error === "Tasks.InvalidTransition") return ", not applied: the task had already left Backlog";
  const cause = typeof d.error === "string" ? PROMOTION_ERROR_WORDS[d.error] : undefined;
  return `, but it could not be moved to ToDo${cause ? ` (${cause})` : ""}`;
}

/** "evaluated refinement round 1: ready with score 5", "…: needs another round (proposed score 8, 2 questions)". */
function refinementSentence(d: Json): string | undefined {
  const outcome = typeof d.outcome === "string" ? OUTCOME_WORDS[d.outcome] : undefined;
  if (!outcome || !isCount(d.roundNumber)) return undefined;
  const round = `refinement round ${d.roundNumber}`;
  if (d.outcome === "Ready") {
    const score = typeof d.confirmedScore === "number" ? d.confirmedScore : typeof d.proposedScore === "number" ? d.proposedScore : undefined;
    return `evaluated ${round}: ready${score !== undefined ? ` with score ${score}` : ""}${promotionFailure(d)}`;
  }
  const parts = [
    typeof d.proposedScore === "number" ? `proposed score ${d.proposedScore}` : undefined,
    isCount(d.questions) ? (d.questions === 1 ? "1 question" : `${d.questions} questions`) : undefined,
  ].filter(Boolean);
  return `evaluated ${round}: ${outcome}${parts.length > 0 ? ` (${parts.join(", ")})` : ""}`;
}

/** "pushed commit 7fd1a60 to tp-12-x" and the pull request (ADR 0164). */
function deliveredView(d: Json | null): ActivityView {
  const commit = text(d?.commit);
  const branch = text(d?.branch);
  const pullRequest = isCount(d?.pullRequestNumber) && d.pullRequestNumber > 0 ? { number: d.pullRequestNumber, url: text(d.pullRequestUrl) } : undefined;
  return {
    sentence: `pushed ${commit ? `commit ${commit}` : "the change"}${branch ? ` to ${branch}` : " to the repository"}`,
    ...(pullRequest ? { pullRequest } : {}),
    known: true,
  };
}

/** "could not deliver the change: …"; for Pushed the commit did arrive. */
function deliveryFailedSentence(d: Json | null): string {
  const what = d?.status === "Pushed" ? "pushed the change but could not create the pull request" : "could not deliver the change";
  return text(d?.failureCode) ? `${what}: ${deliveryFailureText(d?.failureCode)}` : what;
}

const generic = (): ActivityView => ({ sentence: GENERIC_SENTENCE, known: false });

/** One timeline line (A7) from the entry's type and `data`. Never throws: unknown type, bad JSON, wrong `v`, missing fields -> generic. */
export function describeActivity(entry: ActivityInput): ActivityView {
  try {
    return describe(entry);
  } catch {
    return generic();
  }
}

function describe({ type, data }: ActivityInput): ActivityView {
  const d = parseActivityData(data);
  // DECISION: types without fields (Blocked, Unblocked, the reserved agent types) keep their sentence when `data` is empty or not
  // JSON (rows written before this task); a wrong `v`, or a type that needs fields and has none, gives the generic line.
  const wrongVersion = hasOtherVersion(data);
  switch (type) {
    case "Blocked":
      return wrongVersion ? generic() : { sentence: "flagged this as blocked", known: true };
    case "Unblocked":
      return wrongVersion ? generic() : { sentence: "cleared the block", known: true };
    case "RefinementEvaluated":
      return wrongVersion ? generic() : { sentence: (d && refinementSentence(d)) ?? "evaluated the refinement", known: true };
    case "AgentRunQueued":
      return wrongVersion ? generic() : { sentence: `queued ${runName(d?.kind)}`, known: true };
    case "AgentRunRetried":
      return wrongVersion ? generic() : { sentence: `retried ${runName(d?.kind)}`, known: true };
    case "AgentRunStarted":
      return wrongVersion ? generic() : { sentence: (d && startedSentence(d)) ?? "started an agent run", known: true };
    case "AgentRunFinished":
      return wrongVersion
        ? generic()
        : { sentence: (d && finishedSentence(d)) ?? "finished an agent run", tokens: d ? tokensOf(d.tokens) : undefined, known: true };    case "AgentStageCompleted":
      return wrongVersion
        ? generic()
        : { sentence: (d && stageSentence(d)) ?? "completed a pipeline stage", tokens: d ? tokensOf(d.tokens) : undefined, known: true };
    case "AgentHandover":
      return wrongVersion ? generic() : { sentence: d ? handoverSentence(d) : "handed this to AI Agent", known: true };
    case "AgentChangesDelivered":
      return wrongVersion ? generic() : deliveredView(d);
    case "AgentDeliveryFailed":
      return wrongVersion ? generic() : { sentence: deliveryFailedSentence(d), known: true };
    case "SummaryAdded":
      return wrongVersion ? generic() : { sentence: d ? summarySentence(d) : "added a summary to the task memory", known: true };
  }
  if (!d) return generic();
  switch (type) {
    case "TaskCreated": {
      const key = text(d.key);
      return { sentence: key ? `created ${key}` : "created this task", known: true };
    }
    case "StatusChanged": {
      const from = text(d.from);
      const to = text(d.to);
      if (!to || !STATUS_NAMES.has(to)) return generic();
      if (typeof d.score === "number") return { sentence: `set score ${d.score} and moved to ${to}`, known: true };
      return { sentence: from ? `moved from ${from} to ${to}` : `moved to ${to}`, known: true };
    }
    case "Assigned": {
      const who = refName(d.assignee);
      return who ? { sentence: `assigned this to ${who}`, known: true } : generic();
    }
    case "Reassigned": {
      const from = refName(d.from);
      const to = refName(d.to);
      return from && to ? { sentence: `reassigned from ${from} to ${to}`, known: true } : generic();
    }
    case "Unassigned": {
      const who = refName(d.from);
      const reason = typeof d.reason === "string" ? UNASSIGN_WORDS[d.reason] : undefined;
      return who ? { sentence: `unassigned ${who}${reason ? ` (${reason})` : ""}`, known: true } : generic();
    }
    case "RepositorySyncRequested":
      return { sentence: `requested a repository sync${d.coalesced === true ? " (one was already pending)" : ""}`, known: true };
    case "CommentAdded":
      return { sentence: "commented", commentId: text(d.commentId), known: true };
    case "CommentEdited":
      return { sentence: "edited a comment", commentId: text(d.commentId), known: true };
    case "DetailsEdited": {
      const fields = Array.isArray(d.fields) ? d.fields : [];
      const names = (["title", "description"] as const).filter((f) => fields.includes(f)).map((f) => `the ${f}`);
      return { sentence: names.length > 0 ? `edited ${names.join(" and ")}` : "edited the details", known: true };
    }
    case "AttachmentAdded": {
      const name = text(d.fileName);
      if (!name) return { sentence: "uploaded a file", known: true };
      return {
        sentence: typeof d.sizeBytes === "number" ? `uploaded ${name} (${formatBytes(d.sizeBytes)})` : `uploaded ${name}`,
        known: true,
      };
    }
    case "AttachmentRemoved": {
      const name = text(d.fileName);
      return { sentence: name ? `removed the attachment ${name}` : "removed an attachment", known: true };
    }
    case "LinkAdded":
    case "LinkRemoved": {
      const label = linkLabel(d.linkType);
      const key = text(d.targetKey) ?? "another task";
      const suffix = label ? ` (${label})` : "";
      return {
        sentence: type === "LinkAdded" ? `linked ${key}${suffix}` : `removed the link to ${key}${suffix}`,
        known: true,
      };
    }
    default:
      return generic();
  }
}
