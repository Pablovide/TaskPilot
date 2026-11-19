"use client";

import { SortableContext, verticalListSortingStrategy } from "@dnd-kit/sortable";
import { useDroppable } from "@dnd-kit/core";
import { Button, ColumnHeader, cx } from "@/components/ui";
import type { TaskCard, TaskStatus } from "@/lib/api/types";
import { BoardCard } from "./BoardCard";
import { COLUMN_TITLES, columnId } from "./model";

export type DropState = "idle" | "valid" | "blocked";

export interface BoardColumnProps {
  status: TaskStatus;
  tasks: TaskCard[];
  projectId: string;
  /** Drag feedback (F3): "blocked" columns are not a valid target for the card being dragged; `reason` is read by screen readers. */
  dropState: DropState;
  blockedReason?: string;
  /** True while this column is the one under the dragged card. */
  over: boolean;
  pendingIds: ReadonlySet<string>;
  reducedMotion: boolean;
  registerLink: (taskId: string, el: HTMLAnchorElement | null) => void;
  onMoveTo: (taskId: string, to: TaskStatus) => void;
  onAddTask?: () => void;
}

export function BoardColumn({
  status,
  tasks,
  projectId,
  dropState,
  blockedReason,
  over,
  pendingIds,
  reducedMotion,
  registerLink,
  onMoveTo,
  onAddTask,
}: BoardColumnProps) {
  // The column itself is droppable, so an empty column accepts a card.
  const { setNodeRef } = useDroppable({ id: columnId(status), data: { status } });
  const title = COLUMN_TITLES[status];
  return (
    <section
      ref={setNodeRef}
      aria-label={title}
      data-drop-state={dropState}
      className={cx(
        "flex min-h-0 min-w-0 flex-col gap-3 overflow-y-auto rounded-xl border-2 bg-bg-subtle p-3",
        !reducedMotion && "transition-colors",
        dropState === "blocked" ? "border-dashed border-border-strong opacity-50" : "border-transparent",
        dropState === "valid" && over && "border-border-focus bg-bg-brand-subtle",
      )}
    >
      <ColumnHeader title={title} count={tasks.length} />
      {dropState === "blocked" ? (
        <p className="text-caption text-text-muted">
          <span className="sr-only">{`Cannot drop here: `}</span>
          {blockedReason}
        </p>
      ) : null}
      <SortableContext items={tasks.map((t) => t.id)} strategy={verticalListSortingStrategy}>
        <ul className="flex min-h-10 flex-col gap-3">
          {tasks.map((t) => (
            <BoardCard
              key={t.id}
              task={t}
              projectId={projectId}
              pending={pendingIds.has(t.id)}
              reducedMotion={reducedMotion}
              registerLink={registerLink}
              onMoveTo={onMoveTo}
            />
          ))}
        </ul>
      </SortableContext>
      {tasks.length === 0 ? <p className="text-caption text-text-muted">No tasks</p> : null}
      {status === "Backlog" && onAddTask ? (
        <Button variant="ghost" className="justify-start text-text-muted" onClick={onAddTask}>
          + Add task
        </Button>
      ) : null}
    </section>
  );
}
