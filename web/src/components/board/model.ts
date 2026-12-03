import type { TaskCard as TaskCardDto, TaskStatus } from "@/lib/api/types";
import { COLUMN_ORDER } from "@/lib/board/transitions";

/** Visible (filtered) card ids per column: the local layout used while a drag is in progress. */
export type ColumnItems = Record<TaskStatus, string[]>;

export const COLUMN_TITLES: Record<TaskStatus, string> = {
  Backlog: "Backlog",
  ToDo: "ToDo",
  Doing: "Doing",
  Review: "Review",
  Done: "Done",
};

const COLUMN_PREFIX = "column:";
export const columnId = (status: TaskStatus) => `${COLUMN_PREFIX}${status}`;
export const isColumnId = (id: string | number) => String(id).startsWith(COLUMN_PREFIX);
export const statusFromColumnId = (id: string | number) => String(id).slice(COLUMN_PREFIX.length) as TaskStatus;

export const emptyItems = (): ColumnItems => ({ Backlog: [], ToDo: [], Doing: [], Review: [], Done: [] });

/** The column a draggable id or a column id belongs to, in the given layout. */
export function findContainer(items: ColumnItems, id: string | number): TaskStatus | undefined {
  if (isColumnId(id)) return statusFromColumnId(id);
  return COLUMN_ORDER.find((status) => items[status].includes(String(id)));
}

interface RectLike {
  top: number;
  height: number;
}

export interface Landing {
  status: TaskStatus;
  /** Index among the visible cards of `status`, the dragged card excluded. */
  index: number;
  /** Visible cards of `status` once the dragged card is in it. */
  count: number;
}

/**
 * Where the dragged card lands when it is over `overId` (a card or a column), in the layout `items`.
 * Shared by the drag handlers and the screen-reader announcements so what is said is what happens.
 */
export function landingOf(
  items: ColumnItems,
  activeId: string,
  overId: string,
  activeRect: RectLike | null | undefined,
  overRect: RectLike | null | undefined,
): Landing | null {
  const status = findContainer(items, overId);
  if (!status) return null;
  const list = items[status].filter((id) => id !== activeId);
  const count = list.length + 1;
  if (isColumnId(overId)) return { status, index: list.length, count };
  if (overId === activeId) return { status, index: Math.max(items[status].indexOf(activeId), 0), count };
  if (findContainer(items, activeId) === status) return { status, index: items[status].indexOf(overId), count };
  const below = !!activeRect && !!overRect && activeRect.top > overRect.top + overRect.height;
  return { status, index: list.indexOf(overId) + (below ? 1 : 0), count };
}

export function moveBetween(items: ColumnItems, activeId: string, to: TaskStatus, index: number): ColumnItems {
  const next = emptyItems();
  for (const status of COLUMN_ORDER) next[status] = items[status].filter((id) => id !== activeId);
  next[to].splice(Math.min(Math.max(index, 0), next[to].length), 0, activeId);
  return next;
}

export type CardKind = "agent" | "human" | "unassigned";

/** TaskCard props derived from a board card (the domain has no free-form status tag: Blocked, or Done in the Done column). */
export function cardView(task: TaskCardDto) {
  const kind: CardKind = task.assignee ? (task.assignee.kind === "Agent" ? "agent" : "human") : "unassigned";
  const name =
    task.assigneeDisplayName ?? (kind === "agent" ? "AI Agent" : kind === "human" ? "Assigned" : "Unassigned");
  const done = task.status === "Done";
  const agentChip = activeRunChip(task);
  return {
    kind,
    name,
    variant: task.blocked ? ("blocked" as const) : kind === "agent" ? ("agent" as const) : ("default" as const),
    status: task.blocked ? "Blocked" : agentChip ? agentChip : done ? "Done" : undefined,
    statusTone: task.blocked ? ("danger" as const) : agentChip ? ("agent" as const) : done ? ("success" as const) : undefined,
  };
}

/**
 * Task 3.6 R11: the PipelineStage chip of a card whose task has an active agent run: "Analysing…" for the analyst, "Queued" while
 * it waits (Figma 15:293 TP-22 / TP-16). DECISION: the source is the requested board-card field `activeRun` (ws4-report.md); without it no chip is drawn and
 * nothing is fetched per card. The chip rides on TaskCard's status tag (agent tone), which Figma 15:293 uses for agent state.
 */
export function activeRunChip(task: Pick<TaskCardDto, "activeRun">): string | undefined {
  const run = task.activeRun;
  if (!run || (run.status !== "Queued" && run.status !== "Running")) return undefined;
  if (run.status === "Queued") return "Queued";
  return run.kind === "Analyst" ? "Analysing…" : "Running…";
}
