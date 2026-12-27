// Pure board-cache helpers for the optimistic move (F5). C6: types only. Inputs are never mutated.
import type { Board, TaskStatus } from "../api/types";

/**
 * Returns a new Board with the card moved to column `toStatus` at `index` (counted in that column WITHOUT the card itself, clamped).
 * `position` null keeps the card's current position (Done ignores position, F5; an exhausted gap sends none). The card's `status`
 * follows the column, and a card that changes column into Backlog or ToDo loses its assignee, as on the server (ADR 0158).
 * Unknown task or column: the same board object is returned.
 */
export function moveCardInBoard(board: Board, taskId: string, toStatus: TaskStatus, index: number, position: number | null): Board {
  const source = board.columns.find((c) => c.tasks.some((t) => t.id === taskId));
  const card = source?.tasks.find((t) => t.id === taskId);
  if (!source || !card || !board.columns.some((c) => c.status === toStatus)) return board;
  const unassigns = source.status !== toStatus && (toStatus === "Backlog" || toStatus === "ToDo");
  const moved = {
    ...card,
    status: toStatus,
    position: position ?? card.position,
    ...(unassigns ? { assignee: null, assigneeDisplayName: null } : {}),
  };
  return {
    ...board,
    columns: board.columns.map((column) => {
      const without = column.tasks.filter((t) => t.id !== taskId);
      if (column.status !== toStatus) return without.length === column.tasks.length ? column : { ...column, tasks: without };
      const at = Math.min(Math.max(Math.trunc(Number.isFinite(index) ? index : without.length), 0), without.length);
      return { ...column, tasks: [...without.slice(0, at), moved, ...without.slice(at)] };
    }),
  };
}

/** Returns a new Board where the card has `version` (from the response ETag), so the next drag sends a fresh If-Match. */
export function replaceCardVersion(board: Board, taskId: string, version: number): Board {
  if (!board.columns.some((c) => c.tasks.some((t) => t.id === taskId))) return board;
  return {
    ...board,
    columns: board.columns.map((c) =>
      c.tasks.some((t) => t.id === taskId) ? { ...c, tasks: c.tasks.map((t) => (t.id === taskId ? { ...t, version } : t)) } : c,
    ),
  };
}
