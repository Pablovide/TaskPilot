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
  repositoryHost: string | undefined;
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
  repositoryHost,
  registerLink,
  onMoveTo,
  onAddTask,
}: BoardColumnProps) {
  // The column itself is droppable, so an empty column accepts a card.
  const { setNodeRef } = useDroppable({ id: columnId(status), data: { status } });
  const title = COLUMN_TITLES[status];
  // DECISION (lead, review 1 #4, #6): the three drop states use exclusive border/background classes (the valid highlight lost to
  // `border-transparent bg-bg-subtle` in the generated CSS); a refused column dims only its cards, so the reason and the dashed
  // border keep full contrast; column texts use text-secondary (text-muted on bg-subtle is 4.40:1, below AA).
  return (
    <section
      ref={setNodeRef}
      aria-label={title}
      data-drop-state={dropState}
      className={cx(
        "flex min-h-0 min-w-0 flex-col gap-3 overflow-y-auto rounded-xl border-2 p-3",
        !reducedMotion && "transition-colors",
        dropState === "blocked"
          ? "border-dashed border-border-strong bg-bg-subtle"
          : dropState === "valid" && over
            ? "border-border-focus bg-bg-brand-subtle"
            : "border-transparent bg-bg-subtle",
      )}
    >
      <ColumnHeader title={title} count={tasks.length} />
      {dropState === "blocked" ? (
        <p className="text-caption text-text-secondary">
          <span className="sr-only">{`Cannot drop here: `}</span>
          {blockedReason}
        </p>
      ) : null}
      <SortableContext items={tasks.map((t) => t.id)} strategy={verticalListSortingStrategy}>
        <ul className={cx("flex min-h-10 flex-col gap-3", dropState === "blocked" && "opacity-50")}>
          {tasks.map((t) => (
            <BoardCard
              key={t.id}
              task={t}
              projectId={projectId}
              pending={pendingIds.has(t.id)}
              reducedMotion={reducedMotion}
              repositoryHost={repositoryHost}
              registerLink={registerLink}
              onMoveTo={onMoveTo}
            />
          ))}
        </ul>
      </SortableContext>
      {tasks.length === 0 ? <p className="text-caption text-text-secondary">No tasks</p> : null}
      {status === "Backlog" && onAddTask ? (
        <Button variant="ghost" className="justify-start text-text-secondary" onClick={onAddTask}>
          + Add task
        </Button>
      ) : null}
    </section>
  );
}
