// Pure helpers of the analyst UI (task 3.6, R11, C4, C14, C15). No React, no DOM, never throws: unit-tested in e2e/analyst-logic.spec.ts.

import type { AgentRun, AgentRunStatus, AnalystQueueBlocker, RefinementOutcome } from "./types";

export const RUN_POLL_MS = 2000;

const ACTIVE: ReadonlySet<AgentRunStatus> = new Set(["Queued", "Running"]);

/** Queued or Running (a pending cancellation request included: the run is still active, C5). */
export const isRunActive = (status: AgentRunStatus | undefined | null): boolean => !!status && ACTIVE.has(status);

/** `refetchInterval` of GetAgentRun: every 2 s while active, false once terminal or unknown. */
export const runPollInterval = (status: AgentRunStatus | undefined | null): number | false =>
  isRunActive(status) ? RUN_POLL_MS : false;

/**
 * C14 / C15: each pre-check code as one short human sentence (the disabled "Ask analyst" reason and the "not re-queued" note).
 * DECISION: an unknown code (a future blocker) gets a generic sentence instead of the raw code.
 */
const BLOCKER_TEXT: Record<AnalystQueueBlocker, string> = {
  "Projects.Archived": "The project is archived.",
  "Agents.ProviderNotConfigured": "No AI provider is configured. An admin can set one up in Admin · AI provider.",
  "Refinement.MaxRoundsReached": "The maximum number of refinement rounds was reached. A human has to decide.",
  "Refinement.QuestionsUnanswered": "Answer the open questions first.",
  "Tasks.InvalidTransition": "Only unblocked tasks in Backlog can be refined.",
  "Agents.RunAlreadyActive": "The analyst is already working on this task.",
};

export const GENERIC_BLOCKER_TEXT = "The analyst cannot be asked right now.";

export function describeBlocker(code: string | null | undefined): string | undefined {
  if (!code) return undefined;
  return (BLOCKER_TEXT as Record<string, string>)[code] ?? GENERIC_BLOCKER_TEXT;
}

export type RunStageStatus = "done" | "running" | "pending" | "blocked";

export interface RunView {
  /** PipelineStage name. */
  name: string;
  status: RunStageStatus;
  /** PipelineStage caption. */
  detail: string;
  /** Sentence for the live region ("Analyst run: analysing."). */
  announcement: string;
  active: boolean;
  cancelling: boolean;
}

/** "45 s", "2 min 05 s", "1 h 03 min". Negative or NaN -> "0 s". */
export function formatElapsed(ms: number): string {
  if (!Number.isFinite(ms) || ms < 0) ms = 0;
  const total = Math.floor(ms / 1000);
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  if (h > 0) return `${h} h ${String(m).padStart(2, "0")} min`;
  if (m > 0) return `${m} min ${String(s).padStart(2, "0")} s`;
  return `${s} s`;
}

const OUTCOME_WORD: Record<string, string> = {
  Succeeded: "Finished",
  Failed: "Failed",
  Escalated: "Escalated",
  Cancelled: "Cancelled",
};

/**
 * The PipelineStage view of a run (R11): Queued / Running "Analysing" with elapsed time / "Cancelling…" / the outcome with the C4
 * reason. `now` is a parameter so the function stays pure.
 */
export function describeRun(run: Pick<AgentRun, "status" | "startedAt" | "queuedAt" | "reason" | "cancellationRequestedAt">, now: number = Date.now()): RunView {
  const name = "Analyst";
  switch (run.status) {
    case "Queued":
      return { name, status: "pending", detail: "Queued", announcement: "Analyst run queued.", active: true, cancelling: false };
    case "Running": {
      const since = new Date(run.startedAt ?? run.queuedAt).getTime();
      const elapsed = formatElapsed(now - since);
      if (run.cancellationRequestedAt) {
        return { name, status: "running", detail: "Cancelling…", announcement: "Cancelling the analyst run.", active: true, cancelling: true };
      }
      return { name, status: "running", detail: `Analysing · ${elapsed}`, announcement: "The analyst is analysing.", active: true, cancelling: false };
    }
    case "Succeeded":
      return { name, status: "done", detail: "Finished", announcement: "The analyst finished.", active: false, cancelling: false };
    case "Cancelled": {
      const reason = typeof run.reason === "string" && run.reason.trim() !== "" ? run.reason.trim() : undefined;
      return {
        name,
        status: "pending",
        detail: reason ? `Cancelled: ${reason}` : "Cancelled",
        announcement: `The analyst run was cancelled.${reason ? ` ${reason}` : ""}`,
        active: false,
        cancelling: false,
      };
    }
    case "Failed":
    case "Escalated": {
      const word = OUTCOME_WORD[run.status];
      const reason = typeof run.reason === "string" && run.reason.trim() !== "" ? run.reason.trim() : undefined;
      return {
        name,
        status: "blocked",
        detail: reason ? `${word}: ${reason}` : word,
        announcement: `The analyst run ${word.toLowerCase()}.${reason ? ` ${reason}` : ""}`,
        active: false,
        cancelling: false,
      };
    }
    default:
      return { name, status: "pending", detail: String(run.status), announcement: "", active: false, cancelling: false };
  }
}

export const OUTCOME_LABEL: Record<RefinementOutcome, string> = {
  Open: "Open",
  Ready: "Ready",
  NeedsAnotherRound: "Needs another round",
};

/** "18.4k" for 18 400; plain below 1000. */
export function formatTokens(n: number): string {
  if (!Number.isFinite(n) || n < 0) return "0";
  if (n < 1000) return String(Math.round(n));
  const k = n / 1000;
  return `${k >= 100 ? Math.round(k) : Number(k.toFixed(1))}k`;
}

/**
 * DOM id of the answer box of an open refinement question (stable, unique per question). The comment list links an agent
 * question comment to it ("Answer in refinement", 3.6 review 1 R1-13) instead of offering Reply, which would not answer it.
 */
export const answerBoxId = (questionId: string) => `refinement-answer-${questionId}`;
