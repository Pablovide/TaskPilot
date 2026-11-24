// The ONE place that parses ActivityEntry.data (docs/domain/activity.md, ADR 0088 / 0092). Pure: no React, no DOM, never throws.
// The timeline renders `describeActivity(entry).sentence` after the actor's name ("Ada" + "moved from ToDo to Doing").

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
      return wrongVersion ? generic() : { sentence: "evaluated the refinement", known: true };
    case "AgentRunStarted":
      return wrongVersion ? generic() : { sentence: "started an agent run", known: true };
    case "AgentRunFinished":
      return wrongVersion ? generic() : { sentence: "finished an agent run", known: true };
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
