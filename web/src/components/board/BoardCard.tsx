"use client";

import { useSortable } from "@dnd-kit/sortable";
import { CSS } from "@dnd-kit/utilities";
import { TaskCard, cx } from "@/components/ui";
import type { TaskCard as TaskCardDto, TaskStatus } from "@/lib/api/types";
import { initialsOf } from "@/lib/auth/AuthProvider";
import { cardView } from "./model";
import { MoveMenu } from "./MoveMenu";
import { PullRequestChip } from "./PullRequestChip";

export interface BoardCardProps {
  task: TaskCardDto;
  projectId: string;
  /** In-flight move (F5): not draggable, aria-disabled, dimmed. */
  pending: boolean;
  reducedMotion: boolean;
  /** Host of the linked repository: a pull request link must be on it. */
  repositoryHost: string | undefined;
  registerLink: (taskId: string, el: HTMLAnchorElement | null) => void;
  onMoveTo: (taskId: string, to: TaskStatus) => void;
}

/** The card shown inside the drag overlay and (via BoardCard) in the columns. */
export function CardFace({ task, projectId, ...rest }: { task: TaskCardDto; projectId: string } & Partial<React.ComponentProps<typeof TaskCard>>) {
  const view = cardView(task);
  return (
    <TaskCard
      href={`/projects/${encodeURIComponent(projectId)}/tasks/${encodeURIComponent(task.id)}`}
      taskKey={task.key}
      title={task.title}
      score={task.score}
      assigneeKind={view.kind}
      assigneeName={view.name}
      assigneeInitials={view.kind === "human" ? initialsOf(view.name) : undefined}
      variant={view.variant}
      status={view.status}
      statusTone={view.statusTone}
      linkCount={task.linkCount}
      blockedByOpen={task.blockedByOpen}
      {...rest}
    />
  );
}

/**
 * DECISION (card / link / drag, ADR 0082): the sortable element is the <li>; pointer and touch listeners sit on it, so a press
 * anywhere on the card can start a drag (the 5px activation distance keeps a plain click a click and dnd-kit swallows the click
 * that ends a real drag). The TITLE LINK is the single focusable element and the keyboard drag handle (setActivatorNodeRef):
 * Tab reaches it, Enter opens the task (native link), Space picks the card up, arrows move, Space or Enter drop, Escape cancels.
 * The "Move to..." button is a second tab stop inside the card that never starts a drag, and so is the pull request chip.
 */
export function BoardCard({ task, projectId, pending, reducedMotion, repositoryHost, registerLink, onMoveTo }: BoardCardProps) {
  const draggable = !pending; // Done cards too: they can be reopened to ToDo or Backlog (F3).
  const { attributes, listeners, setNodeRef, setActivatorNodeRef, transform, transition, isDragging } = useSortable({
    id: task.id,
    disabled: { draggable: !draggable },
    transition: reducedMotion ? null : undefined,
  });

  return (
    <li
      ref={setNodeRef}
      style={{ transform: CSS.Transform.toString(transform), transition }}
      data-task-id={task.id}
      data-pending={pending ? "" : undefined}
      className={cx("select-none touch-manipulation list-none", isDragging && "opacity-40", pending && "opacity-60")}
      {...(draggable ? listeners : undefined)}
    >
      <CardFace
        task={task}
        projectId={projectId}
        linkProps={{
          ref: (el: HTMLAnchorElement | null) => {
            setActivatorNodeRef(el);
            registerLink(task.id, el);
          },
          draggable: false,
          "aria-disabled": pending ? true : undefined,
          "aria-roledescription": draggable ? "sortable task" : undefined,
          "aria-describedby": draggable ? attributes["aria-describedby"] : undefined,
        }}
      >
        <div className="flex flex-wrap items-center justify-end gap-2">
          <PullRequestChip task={task} host={repositoryHost} />
          <MoveMenu card={task} disabled={pending} onMove={(to) => onMoveTo(task.id, to)} />
        </div>
      </CardFace>
    </li>
  );
}
