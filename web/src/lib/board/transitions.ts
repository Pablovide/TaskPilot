// Client mirror of TaskTransitions.ForDrag (src/TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskTransitions.cs), contract C2.
// The ONLY place the client knows which column changes exist. It gives feedback while dragging; the server stays the authority.
// Pure module (C6): types only, no React, no Next, no `@/` imports.
import type { TaskCard, TaskStatus } from "../api/types";

/** Board column order, left to right. */
export const COLUMN_ORDER: readonly TaskStatus[] = ["Backlog", "ToDo", "Doing", "Review", "Done"];

/** A Done card cannot be reordered inside Done (the server refuses position writes on closed tasks). */
export const REASON_DONE = "Done tasks cannot be reordered";
export const REASON_BLOCKED = "Blocked";
export const REASON_NOT_ALLOWED = "Not an allowed move";

export type DropRequirement = "score" | "assignee";

export type DropResult =
  | {
      ok: true;
      /** "score": Backlog -> ToDo on a card without a score (C3). "assignee": ToDo -> Doing without assignee. */
      requires?: DropRequirement;
    }
  | { ok: false; reason: string };

/** The card fields the rules read. */
export type DragCard = Pick<TaskCard, "status" | "blocked" | "assignee"> & { score?: number | null };

// C2: (from, to) pairs the server maps to a command.
const VALID_MOVES: Readonly<Record<TaskStatus, readonly TaskStatus[]>> = {
  Backlog: ["ToDo"],
  ToDo: ["Backlog", "Doing"],
  Doing: ["Backlog", "ToDo", "Review"],
  Review: ["Backlog", "ToDo", "Doing", "Done"],
  Done: ["Backlog", "ToDo"],
};

/** The columns a task in `from` can move to (blocks and requirements are `canDrop`'s). */
export const allowedTargets = (from: TaskStatus): readonly TaskStatus[] => VALID_MOVES[from];

/** True when `to` is to the right of `from` (a blocked card cannot go there, ADR 0017). */
export const isForward = (from: TaskStatus, to: TaskStatus) => COLUMN_ORDER.indexOf(to) > COLUMN_ORDER.indexOf(from);

/**
 * Can `card` be dropped on column `to`?
 * - Same column = reorder (UpdateTask `{ position }`): allowed (also blocked), except inside Done.
 * - Other pairs must be in the C2 table, else "Not an allowed move".
 * - A blocked card may only move backwards (ADR 0017): forward targets give "Blocked".
 */
export function canDrop(card: DragCard, to: TaskStatus): DropResult {
  const from = card.status;
  if (from === to) return from === "Done" ? { ok: false, reason: REASON_DONE } : { ok: true };
  if (!VALID_MOVES[from].includes(to)) return { ok: false, reason: REASON_NOT_ALLOWED };
  if (card.blocked && isForward(from, to)) return { ok: false, reason: REASON_BLOCKED };
  if (from === "Backlog" && to === "ToDo" && card.score == null) return { ok: true, requires: "score" };
  if (from === "ToDo" && to === "Doing" && !card.assignee) return { ok: true, requires: "assignee" };
  return { ok: true };
}
