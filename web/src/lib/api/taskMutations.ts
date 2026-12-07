"use client";

import { useMutation, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useCallback, useRef, useState } from "react";
import { moveCardInBoard, replaceCardVersion } from "../board/cache";
import { positionAt } from "../board/position";
import { canDrop } from "../board/transitions";
import {
  addComment,
  addLink,
  assignTask,
  blockTask,
  createTask,
  editComment,
  etagFromVersion,
  moveTask,
  promoteTask,
  removeAttachment,
  removeLink,
  unblockTask,
  updateTask,
  uploadAttachment,
  versionFromEtag,
} from "./client";
import { describeWriteError, type WriteError } from "./problem";
import { boardKeys, invalidateTask, projectKeys, taskKeys } from "./tasks";
import type {
  AddCommentRequest,
  AddLinkRequest,
  AssignTaskRequest,
  Board,
  CreateTaskRequest,
  EditCommentRequest,
  TaskScore,
  TaskStatus,
  TaskWithEtag,
  UpdateTaskRequest,
} from "./types";

/** The If-Match to send: the caller's task ETag, else the one in the task-detail cache. */
function ifMatchFor(qc: QueryClient, taskId: string, etag?: string) {
  // DECISION: no ETag known (detail never loaded) -> empty If-Match; the server answers 428 or 400 and describeWriteError words it.
  return etag ?? qc.getQueryData<TaskWithEtag>(taskKeys.detail(taskId))?.etag ?? "";
}

/** Writes a task response into the caches: task detail (with etag) and the card version on the board (C3, F5). */
function cacheTask(qc: QueryClient, projectId: string, task: TaskWithEtag) {
  qc.setQueryData(taskKeys.detail(task.id), task);
  const version = versionFromEtag(task.etag);
  if (version !== null) {
    qc.setQueryData<Board>(boardKeys.detail(projectId), (board) => (board ? replaceCardVersion(board, task.id, version) : board));
  }
}

const refreshProjects = (qc: QueryClient) => qc.invalidateQueries({ queryKey: projectKeys.list });

// ---- Board move (F5) ----

export interface MoveRequest {
  taskId: string;
  /** Target column. Equal to the card's status = reorder inside the column (UpdateTask `{ position }`). */
  to: TaskStatus;
  /** Landing index in the target column of the FULL cached board, the dragged card excluded (see `fullIndexFromVisible`). */
  index: number;
  /** Backlog -> ToDo only. */
  score?: TaskScore;
}

export type MoveError = WriteError & { taskId: string };

interface MoveVariables extends MoveRequest {
  position: number | null;
  ifMatch: string;
  from: TaskStatus;
}

/**
 * One entry point for every board move (drag, keyboard, "Move to..." menu).
 * `move()` reads the card and its neighbours from the board cache, computes the F5 position, sends MoveTask (cross-column) or
 * UpdateTask `{ position }` (same column) with `If-Match: "<card.version>"`, and updates the cache optimistically. On error it
 * restores the snapshot; on settle it refetches the board (once no other move is in flight) and that task.
 * Returns true when a request started; false when nothing was sent (card unknown, already pending, refused by `canDrop`,
 * dropped where it already is, or a same-column gap too small, in which case the board is refetched).
 */
export function useMoveTask(projectId: string) {
  const qc = useQueryClient();
  const [pendingIds, setPendingIds] = useState<ReadonlySet<string>>(() => new Set());
  const pendingRef = useRef(new Set<string>());
  const [error, setError] = useState<MoveError | null>(null);

  const setPending = (taskId: string, on: boolean) => {
    if (on) pendingRef.current.add(taskId);
    else pendingRef.current.delete(taskId);
    setPendingIds(new Set(pendingRef.current));
  };

  const { mutate } = useMutation<TaskWithEtag, unknown, MoveVariables, { snapshot: Board | undefined }>({
    mutationFn: (v) =>
      v.from === v.to
        ? updateTask(v.taskId, { position: v.position }, v.ifMatch)
        : moveTask(
            v.taskId,
            {
              to: v.to,
              // Done keeps its position (the server ignores it); null = exhausted gap, the server appends.
              ...(v.to !== "Done" && v.position !== null ? { position: v.position } : {}),
              ...(v.score !== undefined ? { score: v.score } : {}),
            },
            v.ifMatch,
          ),
    onMutate: async (v) => {
      setError(null);
      setPending(v.taskId, true);
      await qc.cancelQueries({ queryKey: boardKeys.detail(projectId) });
      const snapshot = qc.getQueryData<Board>(boardKeys.detail(projectId));
      if (snapshot) {
        qc.setQueryData<Board>(
          boardKeys.detail(projectId),
          moveCardInBoard(snapshot, v.taskId, v.to, v.index, v.to === "Done" ? null : v.position),
        );
      }
      return { snapshot };
    },
    onError: (err, v, context) => {
      if (context?.snapshot) qc.setQueryData(boardKeys.detail(projectId), context.snapshot);
      setError({ ...describeWriteError(err), taskId: v.taskId });
    },
    onSuccess: (task) => cacheTask(qc, projectId, task),
    onSettled: (_data, _err, v) => {
      setPending(v.taskId, false);
      void qc.invalidateQueries({ queryKey: taskKeys.detail(v.taskId) });
      void qc.invalidateQueries({ queryKey: taskKeys.activity(v.taskId) });
      // A refetch while another move is in flight would overwrite its optimistic state: the last move to settle refetches.
      if (pendingRef.current.size === 0) void qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) });
      if (v.to === "Done" || v.from === "Done") void refreshProjects(qc);
    },
  });

  const move = useCallback(
    (request: MoveRequest): boolean => {
      if (pendingRef.current.has(request.taskId)) return false;
      const board = qc.getQueryData<Board>(boardKeys.detail(projectId));
      const column = board?.columns.find((c) => c.tasks.some((t) => t.id === request.taskId));
      const card = column?.tasks.find((t) => t.id === request.taskId);
      if (!board || !column || !card) return false;
      if (!canDrop(card, request.to).ok) return false;

      const others = board.columns.find((c) => c.status === request.to)?.tasks.filter((t) => t.id !== request.taskId) ?? [];
      const sameColumn = card.status === request.to;
      const index = Math.min(Math.max(request.index, 0), others.length);
      if (sameColumn && index === column.tasks.findIndex((t) => t.id === card.id)) return false; // dropped where it already is
      const position = positionAt(
        others.map((t) => t.position),
        index,
      );
      if (sameColumn && position === null) {
        // F5 DECISION: gap exhausted inside a column -> no request, no renumbering; show the server order again.
        void qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) });
        return false;
      }
      mutate({ ...request, index, position, from: card.status, ifMatch: etagFromVersion(card.version) });
      return true;
    },
    [qc, projectId, mutate],
  );

  const clearError = useCallback(() => setError(null), []);
  return { move, pendingIds, error, clearError };
}

// ---- Task writes. Each hook returns a TanStack mutation (`mutate` / `mutateAsync`; its `error` goes to `describeWriteError`),
// writes the returned task + etag into the detail cache, then invalidates per F7. ----

export function useCreateTask(projectId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: CreateTaskRequest) => createTask(projectId, body),
    onSuccess: (task) => {
      qc.setQueryData(taskKeys.detail(task.id), task);
      return Promise.all([
        qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) }),
        qc.invalidateQueries({ queryKey: taskKeys.activity(task.id) }),
        refreshProjects(qc),
      ]);
    },
  });
}

export interface TaskWrite {
  taskId: string;
  /** The task's current ETag (`task.etag`); falls back to the detail cache. */
  etag?: string;
}

function useTaskWrite<V extends TaskWrite>(projectId: string, run: (v: V, ifMatch: string) => Promise<TaskWithEtag>) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: V) => run(v, ifMatchFor(qc, v.taskId, v.etag)),
    onSuccess: (task, v) => {
      cacheTask(qc, projectId, task);
      return invalidateTask(qc, projectId, v.taskId);
    },
    // 412: refetch so the form can show the latest version while the caller keeps the unsaved text (F8).
    onError: (err, v) => {
      if (describeWriteError(err).kind === "precondition") void invalidateTask(qc, projectId, v.taskId);
    },
  });
}

export const useUpdateTask = (projectId: string) =>
  useTaskWrite<TaskWrite & { patch: UpdateTaskRequest }>(projectId, (v, ifMatch) => updateTask(v.taskId, v.patch, ifMatch));

export const useAssignTask = (projectId: string) =>
  useTaskWrite<TaskWrite & { body: AssignTaskRequest }>(projectId, (v, ifMatch) => assignTask(v.taskId, v.body, ifMatch));

export const useBlockTask = (projectId: string) =>
  useTaskWrite<TaskWrite & { reason: string }>(projectId, (v, ifMatch) => blockTask(v.taskId, { reason: v.reason }, ifMatch));

/** PromoteTask with a Ready round (task 3.6, R11: the retry path when the analyst's promotion failed). */
export const usePromoteTask = (projectId: string) =>
  useTaskWrite<TaskWrite & { refinementRoundId: string }>(projectId, (v, ifMatch) =>
    promoteTask(v.taskId, { refinementRoundId: v.refinementRoundId }, ifMatch),
  );

export const useUnblockTask = (projectId: string) =>
  useTaskWrite<TaskWrite>(projectId, (v, ifMatch) => unblockTask(v.taskId, ifMatch));

/**
 * AddComment / EditComment bump the task version. onSuccess returns the invalidation promise, so the mutation stays pending until
 * the task detail was refetched: once `isPending` is false again, the next If-Match write uses a fresh ETag.
 */
export function useAddComment(projectId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { taskId: string } & AddCommentRequest) => addComment(v.taskId, { body: v.body, replyTo: v.replyTo }),
    onSuccess: (_comment, v) => invalidateTask(qc, projectId, v.taskId),
  });
}

export function useEditComment(projectId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: TaskWrite & { commentId: string } & EditCommentRequest) =>
      editComment(v.taskId, v.commentId, { body: v.body }, ifMatchFor(qc, v.taskId, v.etag)),
    onSuccess: (_comment, v) => invalidateTask(qc, projectId, v.taskId),
    onError: (err, v) => {
      if (describeWriteError(err).kind === "precondition") void invalidateTask(qc, projectId, v.taskId);
    },
  });
}

// ---- Links and attachments (ADR 0092). Every one invalidates detail, comments, activity, attachments and the board via
// `invalidateTask` (the board card shows linkCount / blockedByOpen), and the returned promise keeps the mutation pending until the
// task was refetched, so the next If-Match write (RemoveLink) uses a fresh ETag. ----

/** AddLink: append-only, no If-Match; the task version moves, so the detail is refetched. The OTHER task's detail changes too (its linkedFrom). */
export function useAddLink(projectId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { taskId: string } & AddLinkRequest) => addLink(v.taskId, { targetTaskId: v.targetTaskId, linkType: v.linkType }),
    onSuccess: (_link, v) =>
      Promise.all([
        invalidateTask(qc, projectId, v.taskId),
        qc.invalidateQueries({ queryKey: taskKeys.detail(v.targetTaskId) }),
        qc.invalidateQueries({ queryKey: taskKeys.activity(v.targetTaskId) }),
      ]),
  });
}

/** RemoveLink: If-Match = the task ETag (ADR 0039). `targetTaskId` only exists to refresh the other side's cache. */
export function useRemoveLink(projectId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: TaskWrite & { linkId: string; targetTaskId?: string }) => removeLink(v.taskId, v.linkId, ifMatchFor(qc, v.taskId, v.etag)),
    onSuccess: (_void, v) =>
      Promise.all([
        invalidateTask(qc, projectId, v.taskId),
        v.targetTaskId ? qc.invalidateQueries({ queryKey: taskKeys.detail(v.targetTaskId) }) : undefined,
      ]),
    onError: (err, v) => {
      if (describeWriteError(err).kind === "precondition") void invalidateTask(qc, projectId, v.taskId);
    },
  });
}

/** UploadAttachment with progress (0..1) in `progress`; it resets on every new upload. */
export function useUploadAttachment(projectId: string) {
  const qc = useQueryClient();
  const [progress, setProgress] = useState<number | null>(null);
  const mutation = useMutation({
    mutationFn: (v: { taskId: string; file: File }) => {
      setProgress(0);
      return uploadAttachment(v.taskId, v.file, setProgress);
    },
    onSuccess: (_attachment, v) => invalidateTask(qc, projectId, v.taskId),
    onSettled: () => setProgress(null),
  });
  return { ...mutation, progress };
}

/** RemoveAttachment (F2): If-Match = the task ETag; the attachment list and the activity are refetched. */
export function useRemoveAttachment(projectId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: TaskWrite & { attachmentId: string }) =>
      removeAttachment(v.taskId, v.attachmentId, ifMatchFor(qc, v.taskId, v.etag)),
    onSuccess: (_void, v) => invalidateTask(qc, projectId, v.taskId),
    onError: (err, v) => {
      // 412 or already gone (404): what is on screen is stale.
      const kind = describeWriteError(err).kind;
      if (kind === "precondition" || kind === "notFound") void invalidateTask(qc, projectId, v.taskId);
    },
  });
}
