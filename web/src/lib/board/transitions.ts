// Client mirror of TaskTransitions.ForDrag (src/TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskTransitions.cs), F3.
// The ONLY place the client knows which column changes exist. It gives feedback while dragging; the server stays the authority.
// Pure module (C6): types only, no React, no Next, no `@/` imports.
import type { TaskCard, TaskStatus } from "../api/types";

/** Board column order, left to right. */
export const COLUMN_ORDER: readonly TaskStatus[] = ["Backlog", "ToDo", "Doing", "Review", "Done"];

export const REASON_DONE = "Done is final";
export const REASON_BLOCKED = "Blocked";
export const REASON_NOT_ALLOWED = "Not an allowed move";

export type DropRequirement = "score" | "assignee";

export type DropResult =
  | {
      ok: true;
      /** "score": Backlog -> ToDo needs a score (F4). "assignee": ToDo -> Doing on a card without assignee needs one first (F6). */
      requires?: DropRequirement;
    }
  | { ok: false; reason: string };

/** The card fields the rules read. */
export type DragCard = Pick<TaskCard, "status" | "blocked" | "assignee">;

// Mirror of the `switch` in ForDrag: (from, to) pairs the server maps to a command.
const VALID_MOVES: Readonly<Record<TaskStatus, readonly TaskStatus[]>> = {
  Backlog: ["ToDo"],
  ToDo: ["Doing", "Backlog"],
  Doing: ["Review", "Backlog"],
  Review: ["Doing", "Done", "Backlog"],
  Done: [],
};

/** True when `to` is to the right of `from` (a blocked card cannot go there, ADR 0017). */
export const isForward = (from: TaskStatus, to: TaskStatus) => COLUMN_ORDER.indexOf(to) > COLUMN_ORDER.indexOf(from);

/**
 * Can `card` be dropped on column `to`?
 * - Done is terminal (ADR 0016): every drop, even inside Done, is refused ("Done is final"). Reordering inside Done would be an
 *   UpdateTask `position`, which the server refuses with Tasks.TaskClosed.
 * - Same column = reorder (UpdateTask `{ position }`): allowed, also for a blocked card (the domain's Move has no block guard).
 * - Other pairs must be in the ForDrag table, else "Not an allowed move" (e.g. Backlog -> Done, Doing -> ToDo).
 * - A blocked card may only move backwards (ADR 0017): forward targets give "Blocked".
 */
export function canDrop(card: DragCard, to: TaskStatus): DropResult {
  const from = card.status;
  if (from === "Done") return { ok: false, reason: REASON_DONE };
  if (from === to) return { ok: true };
  if (!VALID_MOVES[from].includes(to)) return { ok: false, reason: REASON_NOT_ALLOWED };
  if (card.blocked && isForward(from, to)) return { ok: false, reason: REASON_BLOCKED };
  if (from === "Backlog" && to === "ToDo") return { ok: true, requires: "score" };
  if (from === "ToDo" && to === "Doing" && !card.assignee) return { ok: true, requires: "assignee" };
  return { ok: true };
}
