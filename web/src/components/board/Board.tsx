"use client";

import {
  DndContext,
  DragOverlay,
  KeyboardSensor,
  PointerSensor,
  TouchSensor,
  closestCenter,
  closestCorners,
  pointerWithin,
  rectIntersection,
  useSensor,
  useSensors,
  type Announcements,
  type CollisionDetection,
  type DragEndEvent,
  type DragOverEvent,
  type DragStartEvent,
  type ScreenReaderInstructions,
} from "@dnd-kit/core";
import { arrayMove, sortableKeyboardCoordinates } from "@dnd-kit/sortable";
import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useId, useMemo, useRef, useState, type RefObject } from "react";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { etagFromVersion } from "@/lib/api/client";
import { pullRequestChip, repositoryHost } from "@/lib/api/delivery";
import { describeWriteError } from "@/lib/api/problem";
import { useProjectRepository } from "@/lib/api/repository";
import { boardKeys } from "@/lib/api/tasks";
import { useAssignTask, useMoveTask } from "@/lib/api/taskMutations";
import type { Board as BoardDto, ProjectMember, TaskCard, TaskScore, TaskStatus } from "@/lib/api/types";
import { fullIndexFromVisible } from "@/lib/board/position";
import { COLUMN_ORDER, canDrop } from "@/lib/board/transitions";
import { AssignDialog } from "./AssignDialog";
import { CardFace } from "./BoardCard";
import { BoardColumn, type DropState } from "./BoardColumn";
import {
  COLUMN_TITLES,
  emptyItems,
  findContainer,
  isColumnId,
  landingOf,
  moveBetween,
  statusFromColumnId,
  type ColumnItems,
} from "./model";
import { ScoreDialog } from "./ScoreDialog";
import { useReducedMotion } from "./useReducedMotion";

export interface BoardProps {
  projectId: string;
  /** The full, unfiltered board (positions and order cover the whole column). */
  board: BoardDto;
  /** The active filter / search (ADR 0058). Drag keeps working while it hides cards. */
  matches: (task: TaskCard) => boolean;
  onAddTask: () => void;
  /** A card to focus as soon as it is on the board (the task just created). */
  focusTaskId: string | null;
  onFocused: () => void;
}

interface PendingMove {
  taskId: string;
  to: TaskStatus;
  /** Landing index in the FULL column, dragged card excluded (what `useMoveTask.move` expects). */
  index: number;
}

type MoveOutcome = "started" | "dialog" | "none";

const SCREEN_READER_INSTRUCTIONS: ScreenReaderInstructions = {
  draggable:
    "To pick up a task, press Space. Use the arrow keys to move it between columns or within its column, press Space to drop it, or Escape to cancel. Press Enter to open the task. You can also use the Move to menu on the card.",
};

/**
 * Board with drag and drop (F2, ADR 0082). One DndContext, one SortableContext per column (BoardColumn), local layout while a
 * drag is in progress, and ONE decision point (`requestMove`) shared by drop and the "Move to..." menu.
 */
export function Board({ projectId, board, matches, onAddTask, focusTaskId, onFocused }: BoardProps) {
  const router = useRouter();
  const qc = useQueryClient();
  const status = useStatusMessage();
  const reducedMotion = useReducedMotion();
  const dndId = useId();
  const { move, pendingIds, error: moveError, clearError } = useMoveTask(projectId);
  const assign = useAssignTask(projectId);
  // One request for the board, and only when a card has a pull request to link to.
  const hasPullRequest = board.columns.some((c) => c.tasks.some((t) => pullRequestChip(t, undefined) !== undefined));
  const linkHost = repositoryHost(useProjectRepository(projectId, hasPullRequest).data);

  const cardById = useMemo(() => {
    const map = new Map<string, TaskCard>();
    for (const column of board.columns) for (const task of column.tasks) map.set(task.id, task);
    return map;
  }, [board]);

  // Visible cards per column (filter + search applied). Ids only: the cards come from `cardById`.
  const baseItems = useMemo<ColumnItems>(() => {
    const items = emptyItems();
    for (const column of board.columns) items[column.status] = column.tasks.filter(matches).map((t) => t.id);
    return items;
  }, [board, matches]);

  // ---- local drag layout ----
  const [dragItems, setDragItems] = useState<ColumnItems | null>(null);
  const items = dragItems ?? baseItems;
  const itemsRef = useRef<ColumnItems>(items);
  useEffect(() => {
    itemsRef.current = items;
  }, [items]);
  const originRef = useRef<{ status: TaskStatus; items: ColumnItems } | null>(null);
  const cardsRef = useRef(cardById);
  useEffect(() => {
    cardsRef.current = cardById;
  }, [cardById]);
  const [activeId, setActiveId] = useState<string | null>(null);
  const [overStatus, setOverStatus] = useState<TaskStatus | null>(null);
  const blockedRef = useRef<{ status: TaskStatus; reason: string } | null>(null);

  const setLayout = useCallback((next: ColumnItems | null, fallback: ColumnItems) => {
    itemsRef.current = next ?? fallback;
    setDragItems(next);
  }, []);

  // After a drop that started a request the final layout is kept until the optimistic cache update arrives (no one-frame jump back).
  const holdRef = useRef(false);
  /** Drop announcement decided by onDragEnd (review 1 #3); read once by the dnd-kit onDragEnd announcement. */
  const dropAnnouncementRef = useRef<string | null>(null);
  /** The dragged card has been over something other than its own slot during this drag (review 1 #7b). */
  const movedAwayRef = useRef(false);
  useEffect(() => {
    if (holdRef.current) {
      holdRef.current = false;
      setDragItems(null);
    }
  }, [board]);

  // ---- card links (focus targets) ----
  const linkEls = useRef(new Map<string, HTMLAnchorElement>());
  const registerLink = useCallback((taskId: string, el: HTMLAnchorElement | null) => {
    if (el) linkEls.current.set(taskId, el);
    else linkEls.current.delete(taskId);
  }, []);
  const focusCard = useCallback((taskId: string) => {
    window.setTimeout(() => linkEls.current.get(taskId)?.focus(), 0);
  }, []);

  useEffect(() => {
    if (!focusTaskId || !linkEls.current.has(focusTaskId)) return;
    // Later than the closing dialog, which hands focus back to its opener.
    const timer = window.setTimeout(() => {
      const el = linkEls.current.get(focusTaskId);
      el?.scrollIntoView({ block: "nearest" });
      el?.focus();
      onFocused();
    }, 100);
    return () => window.clearTimeout(timer);
  }, [focusTaskId, board, onFocused]);

  // ---- dialogs ----
  const [scoreFor, setScoreFor] = useState<PendingMove | null>(null);
  const [assignFor, setAssignFor] = useState<PendingMove | null>(null);
  const [assignPending, setAssignPending] = useState(false);
  const [assignError, setAssignError] = useState<string | undefined>();
  const dialogTaskId = scoreFor?.taskId ?? assignFor?.taskId ?? null;
  const dialogTaskRef = useRef<string | null>(null);
  useEffect(() => {
    if (dialogTaskId) dialogTaskRef.current = dialogTaskId;
  }, [dialogTaskId]);
  // The card may be re-created by the move, so the dialog asks for the focus target when it closes.
  const returnFocus = useMemo<RefObject<HTMLElement | null>>(
    () => ({
      get current() {
        return (dialogTaskRef.current && linkEls.current.get(dialogTaskRef.current)) || null;
      },
      set current(_value) {},
    }),
    [],
  );

  // ---- move errors (F8) ----
  useEffect(() => {
    if (!moveError) return;
    if (moveError.kind === "notFound") {
      status.show(moveError.message, { tone: "danger" });
      router.push("/projects");
    } else {
      status.show(moveError.message, { tone: moveError.kind === "precondition" ? "warning" : "danger" });
      // 412: the cards on screen are stale; show the server's board (the hook only refetches when no other move is in flight).
      if (moveError.kind === "precondition") void qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) });
    }
    clearError();
  }, [moveError, status, router, qc, projectId, clearError]);

  // ---- the one decision point: drop and "Move to..." both end here ----
  const requestMove = useCallback(
    (taskId: string, to: TaskStatus, visibleIndex: number | "end"): MoveOutcome => {
      const card = cardById.get(taskId);
      if (!card) return "none";
      const verdict = canDrop(card, to);
      if (!verdict.ok) {
        status.show(`${card.key} cannot move from ${COLUMN_TITLES[card.status]} to ${COLUMN_TITLES[to]}: ${verdict.reason}.`, {
          tone: "warning",
        });
        return "none";
      }
      const fullIds = (board.columns.find((c) => c.status === to)?.tasks ?? []).filter((t) => t.id !== taskId).map((t) => t.id);
      const visibleIds = baseItems[to].filter((id) => id !== taskId);
      // DECISION (filtered view): the position comes from the neighbours in the FULL column, never from the filtered view.
      const index = visibleIndex === "end" ? fullIds.length : fullIndexFromVisible(fullIds, visibleIds, visibleIndex);
      const target: PendingMove = { taskId, to, index };
      if (verdict.requires === "score") {
        setScoreFor(target);
        return "dialog";
      }
      if (verdict.requires === "assignee") {
        setAssignError(undefined);
        setAssignFor(target);
        return "dialog";
      }
      return move({ taskId, to, index }) ? "started" : "none";
    },
    [board, baseItems, cardById, move, status],
  );

  function confirmScore(score: TaskScore) {
    const target = scoreFor;
    setScoreFor(null);
    if (target) move({ ...target, score });
  }

  async function confirmAssign(member: ProjectMember) {
    const target = assignFor;
    const card = target ? cardById.get(target.taskId) : undefined;
    if (!target || !card) return;
    setAssignPending(true);
    setAssignError(undefined);
    try {
      // The freshest board version is the If-Match; the response writes the new version into the cache (C10).
      await assign.mutateAsync({
        taskId: card.id,
        etag: etagFromVersion(card.version),
        body: { assignee: { kind: "Human", userId: member.id } },
      });
    } catch (err) {
      const failure = describeWriteError(err);
      setAssignPending(false);
      if (failure.kind === "notFound") {
        setAssignFor(null);
        status.show(failure.message, { tone: "danger" });
        router.push("/projects");
      } else {
        setAssignError(failure.fieldErrors.assignee ?? failure.message);
      }
      return;
    }
    setAssignPending(false);
    setAssignFor(null);
    move(target); // reads the card (now assigned, new version) from the cache
  }

  // ---- dnd-kit ----
  const sensors = useSensors(
    // 5px of movement before a drag starts: a plain click on the card still opens the task.
    useSensor(PointerSensor, { activationConstraint: { distance: 5 } }),
    useSensor(TouchSensor, { activationConstraint: { delay: 250, tolerance: 8 } }),
    useSensor(KeyboardSensor, {
      coordinateGetter: sortableKeyboardCoordinates,
      // DECISION: Space (not Enter) picks up, because Enter must keep opening the task link; Space or Enter drops.
      keyboardCodes: { start: ["Space"], cancel: ["Escape"], end: ["Space", "Enter"] },
    }),
  );

  // DECISION (collision detection): multi-container list. The pointer decides first (pointerWithin); inside a column the closest
  // card wins (closestCenter), an empty column answers with itself. Without a pointer (keyboard), sortableKeyboardCoordinates puts
  // the dragged rect on the target card or, for an empty column, on the column's top-left corner: the target is what that rect
  // overlaps most (rectIntersection). Plain closestCorners picked the card's own slot over a
  // tall empty column (whose bottom corners are far away), so the keyboard could not enter an empty column (WS3 kbd-empty-column).
  const collisionDetection = useCallback<CollisionDetection>((args) => {
    if (!args.pointerCoordinates) {
      // Keyboard drag only (a pointer drag always has coordinates, even between columns). At pick-up the rect sits on the card's
      // own slot, which therefore wins ("Picked up ..."); after an arrow key it sits on the target card or empty column.
      const hit = rectIntersection(args);
      return hit.length > 0 ? hit : closestCorners(args);
    }
    const pointer = pointerWithin(args);
    if (pointer.length === 0) return closestCorners(args);
    const cards = pointer.filter((c) => !isColumnId(c.id));
    if (cards.length > 0) return cards;
    const column = pointer.find((c) => isColumnId(c.id));
    if (!column) return pointer;
    const inColumn = new Set(itemsRef.current[statusFromColumnId(column.id)]);
    const droppableContainers = args.droppableContainers.filter((d) => inColumn.has(String(d.id)));
    return droppableContainers.length > 0 ? closestCenter({ ...args, droppableContainers }) : [column];
  }, []);

  function resetDrag() {
    originRef.current = null;
    blockedRef.current = null;
    setActiveId(null);
    setOverStatus(null);
    setLayout(null, baseItems);
  }

  function onDragStart({ active }: DragStartEvent) {
    const id = String(active.id);
    const current = itemsRef.current;
    originRef.current = { status: findContainer(current, id) ?? "Backlog", items: current };
    blockedRef.current = null;
    setActiveId(id);
    setLayout(current, current);
  }

  function onDragOver({ active, over }: DragOverEvent) {
    const origin = originRef.current;
    const card = cardById.get(String(active.id));
    if (!origin || !card) return;
    if (!over) {
      blockedRef.current = null;
      setOverStatus(null);
      setLayout(origin.items, baseItems);
      return;
    }
    const id = String(active.id);
    const landing = landingOf(itemsRef.current, id, String(over.id), active.rect.current.translated, over.rect);
    if (!landing) return;
    setOverStatus(landing.status);
    const verdict = canDrop(card, landing.status);
    if (!verdict.ok) {
      // Not a valid target: the card goes back to where it came from, the column shows why.
      blockedRef.current = { status: landing.status, reason: verdict.reason };
      setLayout(origin.items, baseItems);
      return;
    }
    blockedRef.current = null;
    if (findContainer(itemsRef.current, id) !== landing.status) {
      setLayout(moveBetween(itemsRef.current, id, landing.status, landing.index), baseItems);
    }
  }

  function onDragEnd({ active, over, activatorEvent }: DragEndEvent) {
    const id = String(active.id);
    const origin = originRef.current;
    if (!over || !origin || blockedRef.current) return resetDrag(); // no-op: no request, the card returns (announced)
    let layout = itemsRef.current;
    const container = findContainer(layout, id);
    if (!container) return resetDrag();
    if (!isColumnId(over.id) && String(over.id) !== id && findContainer(layout, over.id) === container) {
      const from = layout[container].indexOf(id);
      const to = layout[container].indexOf(String(over.id));
      if (from !== to) layout = { ...layout, [container]: arrayMove(layout[container], from, to) };
    }
    const outcome = requestMove(id, container, layout[container].indexOf(id));
    // Review 1 #3 / #7a: the drop announcement (dnd-kit calls it after this handler) uses the landing computed here, not a
    // re-computation over the already updated layout (off by one), and says when a dialog opened instead of a move.
    const key = cardById.get(id)?.key ?? "The task";
    dropAnnouncementRef.current =
      outcome === "dialog"
        ? container === "ToDo"
          ? `${key}: choose a score to move it to ToDo.`
          : `${key}: choose an assignee to move it to ${COLUMN_TITLES[container]}.`
        : outcome === "started"
          ? `Dropped ${key} in ${COLUMN_TITLES[container]}, position ${layout[container].indexOf(id) + 1} of ${layout[container].length}.`
          : `${key} stays in ${COLUMN_TITLES[container]}.`;
    if (activatorEvent instanceof KeyboardEvent) focusCard(id);
    if (outcome === "started") {
      holdRef.current = true;
      window.setTimeout(() => {
        if (holdRef.current) {
          holdRef.current = false;
          setDragItems(null);
        }
      }, 600);
      originRef.current = null;
      blockedRef.current = null;
      setActiveId(null);
      setOverStatus(null);
      setLayout(layout, baseItems);
    } else {
      resetDrag(); // dialog open or nothing to do: the card is shown back in place (DECISION, ADR 0082)
    }
  }

  const announcements = useMemo<Announcements>(() => {
    const keyOf = (id: string | number) => cardsRef.current.get(String(id))?.key ?? "The task";
    const describe = (active: DragOverEvent["active"], over: DragOverEvent["over"]) => {
      const card = cardsRef.current.get(String(active.id));
      if (!card || !over) return null;
      const landing = landingOf(itemsRef.current, card.id, String(over.id), active.rect.current.translated, over.rect);
      if (!landing) return null;
      const verdict = canDrop(card, landing.status);
      return { card, landing, verdict };
    };
    return {
      onDragStart({ active }) {
        movedAwayRef.current = false;
        dropAnnouncementRef.current = null;
        const card = cardsRef.current.get(String(active.id));
        return `Picked up ${keyOf(active.id)} in ${card ? COLUMN_TITLES[card.status] : "its column"}.`;
      },
      onDragOver({ active, over }) {
        const d = describe(active, over);
        if (!d) return over ? undefined : `${keyOf(active.id)} is not over a column.`;
        // dnd-kit reports the card over itself right after pickup: keep "Picked up ..." instead of a noisy "Moved to ...". Later
        // (back on its own slot after moving away, review 1 #7b) say where it is.
        if (String(over?.id) === String(active.id)) {
          // Over its own slot in ANOTHER column = the slot that just moved there with the card: keep "Moved to ...".
          if (!movedAwayRef.current || d.landing.status !== d.card.status) return undefined;
          return `Back in ${COLUMN_TITLES[d.landing.status]}, position ${d.landing.index + 1} of ${d.landing.count}.`;
        }
        movedAwayRef.current = true;
        if (!d.verdict.ok && d.landing.status === d.card.status) return `Back in ${COLUMN_TITLES[d.card.status]}.`;
        if (!d.verdict.ok) {
          return `${d.card.key} cannot move from ${COLUMN_TITLES[d.card.status]} to ${COLUMN_TITLES[d.landing.status]}: ${d.verdict.reason}.`;
        }
        return `Moved to ${COLUMN_TITLES[d.landing.status]}, position ${d.landing.index + 1} of ${d.landing.count}.`;
      },
      onDragEnd({ active, over }) {
        const recorded = dropAnnouncementRef.current;
        dropAnnouncementRef.current = null;
        if (recorded) return recorded;
        const d = describe(active, over);
        if (!d) return `${keyOf(active.id)} was dropped outside a column and stays where it was.`;
        if (!d.verdict.ok) {
          return `${d.card.key} cannot move from ${COLUMN_TITLES[d.card.status]} to ${COLUMN_TITLES[d.landing.status]}: ${d.verdict.reason}. It stays in ${COLUMN_TITLES[d.card.status]}.`;
        }
        return `Dropped ${d.card.key} in ${COLUMN_TITLES[d.landing.status]}, position ${d.landing.index + 1} of ${d.landing.count}.`;
      },
      onDragCancel({ active }) {
        const card = cardsRef.current.get(String(active.id));
        return `Move cancelled. ${keyOf(active.id)} stays in ${card ? COLUMN_TITLES[card.status] : "its column"}.`;
      },
    };
  }, []);

  const activeCard = activeId ? cardById.get(activeId) : undefined;

  function dropStateOf(column: TaskStatus): { state: DropState; reason?: string } {
    if (!activeCard) return { state: "idle" };
    const verdict = canDrop(activeCard, column);
    // The card's own column is never painted as refused (a Done card cannot be reordered, but it is where it came from).
    if (column === activeCard.status && !verdict.ok) return { state: "idle" };
    return verdict.ok ? { state: "valid" } : { state: "blocked", reason: verdict.reason };
  }

  return (
    <>
      <DndContext
        id={dndId}
        sensors={sensors}
        collisionDetection={collisionDetection}
        accessibility={{ announcements, screenReaderInstructions: SCREEN_READER_INSTRUCTIONS }}
        onDragStart={onDragStart}
        onDragOver={onDragOver}
        onDragEnd={onDragEnd}
        onDragCancel={resetDrag}
      >
        {COLUMN_ORDER.map((column) => {
          const drop = dropStateOf(column);
          return (
            <BoardColumn
              key={column}
              status={column}
              tasks={items[column].flatMap((id) => {
                const task = cardById.get(id);
                return task ? [task] : [];
              })}
              projectId={projectId}
              dropState={drop.state}
              blockedReason={drop.reason}
              over={overStatus === column}
              pendingIds={pendingIds}
              reducedMotion={reducedMotion}
              repositoryHost={linkHost}
              registerLink={registerLink}
              onMoveTo={(taskId, to) => requestMove(taskId, to, "end")}
              onAddTask={onAddTask}
            />
          );
        })}
        <DragOverlay dropAnimation={reducedMotion ? null : undefined}>
          {activeCard ? (
            <div aria-hidden="true">
              <CardFace task={activeCard} projectId={projectId} variant="dragging" href={undefined} />
            </div>
          ) : null}
        </DragOverlay>
      </DndContext>
      <ScoreDialog
        taskKey={scoreFor ? (cardById.get(scoreFor.taskId)?.key ?? null) : null}
        assigned={scoreFor ? !!cardById.get(scoreFor.taskId)?.assignee : false}
        onConfirm={confirmScore}
        onCancel={() => setScoreFor(null)}
        returnFocusRef={returnFocus}
      />
      <AssignDialog
        projectId={projectId}
        taskKey={assignFor ? (cardById.get(assignFor.taskId)?.key ?? null) : null}
        onConfirm={(member) => void confirmAssign(member)}
        onCancel={() => setAssignFor(null)}
        pending={assignPending}
        error={assignError}
        returnFocusRef={returnFocus}
      />
    </>
  );
}
