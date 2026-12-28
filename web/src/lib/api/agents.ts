"use client";

// Agents module hooks (docs/api/modules/agents.yaml, task 3.6 R11): refinement rounds, analyst runs, polling and cancellation.

import { useMutation, useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { runPollInterval, isRunActive } from "./analyst";
import { ApiError, allPages, fileNameFromDisposition, request, requestBlob } from "./client";
import { deliveryPollInterval } from "./delivery";
import { patchFileName } from "./pipeline";
import { repositoryKeys } from "./repository";
import { boardKeys, taskKeys } from "./tasks";
import type {
  AddTaskSummaryRequest,
  AgentRun,
  AgentRunPage,
  AssignTaskRequest,
  ChangeProposal,
  RefinementAnswerResult,
  RefinementRound,
  RefinementRoundList,
  TaskScore,
  TaskSummary,
} from "./types";

const enc = encodeURIComponent;

export const listRefinementRounds = (taskId: string) =>
  request<RefinementRoundList>(`/tasks/${enc(taskId)}/refinement-rounds`); // ListRefinementRounds
export const getRefinementRound = (roundId: string) => request<RefinementRound>(`/refinement-rounds/${enc(roundId)}`); // GetRefinementRound
export const answerRefinementQuestion = (roundId: string, questionId: string, body: string) =>
  request<RefinementAnswerResult>(`/refinement-rounds/${enc(roundId)}/questions/${enc(questionId)}/answer`, {
    method: "POST",
    body: JSON.stringify({ body }),
  }); // AnswerRefinementQuestion
export const confirmRefinementScore = (roundId: string, score: TaskScore) =>
  request<RefinementRound>(`/refinement-rounds/${enc(roundId)}/confirmed-score`, {
    method: "PUT",
    body: JSON.stringify({ score }),
  }); // ConfirmRefinementScore
/** 202 + Location; the body is the Queued run. */
export const queueAnalystRun = (taskId: string, mode?: "retry") =>
  request<AgentRun>(`/tasks/${enc(taskId)}/analyst-runs`, { method: "POST", ...(mode ? { body: JSON.stringify({ mode }) } : {}) }); // QueueAnalystRun
/** 202 with the NEW run (C10). */
export const retryAgentRun = (runId: string, additionalInstruction: string) =>
  request<AgentRun>(`/agent-runs/${enc(runId)}/retry`, {
    method: "POST",
    ...(additionalInstruction ? { body: JSON.stringify({ additionalInstruction }) } : {}),
  }); // RetryAgentRun
/** 202 with the run; its delivery is Pending or Pushed again without a failure code. No body. */
export const retryAgentRunDelivery = (runId: string) =>
  request<AgentRun>(`/agent-runs/${enc(runId)}/delivery/retry`, { method: "POST" }); // RetryAgentRunDelivery
/** Newest first. DECISION: the UI needs only the latest runs, so one page of 20 (no cursor walk). */
export const listTaskAgentRuns = (taskId: string, limit = 20) =>
  request<AgentRunPage>(`/tasks/${enc(taskId)}/agent-runs?limit=${limit}`); // ListTaskAgentRuns
export const getAgentRun = (runId: string) => request<AgentRun>(`/agent-runs/${enc(runId)}`); // GetAgentRun
/** 202 with the run: Cancelled (it was Queued) or Running with `cancellationRequestedAt` (C5). */
export const cancelAgentRun = (runId: string) => request<AgentRun>(`/agent-runs/${enc(runId)}/cancellation`, { method: "POST" }); // CancelAgentRun

// ---- Agent pipeline and task memory (tasks 3.7/3.8, P8, P10, C20, C21, C27) ----

/** GetAgentRunProposal; 404 `Agents.ProposalNotFound` when the run has none. */
export const getAgentRunProposal = (runId: string) => request<ChangeProposal>(`/agent-runs/${enc(runId)}/proposal`); // GetAgentRunProposal

/** DownloadAgentRunProposalPatch as a Blob through the shared wrapper (bearer + 401 refresh), plus the server's file name. */
export async function downloadProposalPatch(runId: string) {
  const { blob, disposition } = await requestBlob(`/agent-runs/${enc(runId)}/proposal/patch`); // DownloadAgentRunProposalPatch
  return { blob, fileName: fileNameFromDisposition(disposition) };
}

/** Every page of the task's summaries, newest first (the server's order). */
export const listTaskSummaries = (taskId: string) => allPages<TaskSummary>(`/tasks/${enc(taskId)}/summaries`); // ListTaskSummaries

/** 201; append-only, no If-Match. */
export const addTaskSummary = (taskId: string, body: AddTaskSummaryRequest) =>
  request<TaskSummary>(`/tasks/${enc(taskId)}/summaries`, { method: "POST", body: JSON.stringify(body) }); // AddTaskSummary

/**
 * AssignTask for a path that queues a pipeline run (human -> agent hand-over, or a first assignment to the agent): 202 with the
 * Queued run (C20). The 202 has no task body and no ETag, so the caller refetches the task.
 */
export const handOverToAgent = (taskId: string, body: AssignTaskRequest, ifMatch: string) =>
  request<AgentRun>(`/tasks/${enc(taskId)}/assignee`, {
    method: "PUT",
    headers: ifMatch ? { "If-Match": ifMatch } : {},
    body: JSON.stringify(body),
  }); // AssignTask (202)

/**
 * The patch as a browser download (blob, object URL, temporary `<a download>`, revoke), same pattern as `saveAttachment` (3.4). The
 * name is the server's Content-Disposition, else the C21 name built locally.
 */
export async function saveProposalPatch(runId: string, taskKey: string): Promise<void> {
  const { blob, fileName } = await downloadProposalPatch(runId);
  const url = URL.createObjectURL(blob);
  try {
    const a = document.createElement("a");
    a.href = url;
    a.download = fileName ?? patchFileName(taskKey, runId);
    a.hidden = true;
    document.body.appendChild(a);
    a.click();
    a.remove();
  } finally {
    setTimeout(() => URL.revokeObjectURL(url), 0);
  }
}

/** Under `["task", id]`, so `invalidateTask` (prefix match) refreshes them after every task write too. */
export const agentKeys = {
  rounds: (taskId: string) => ["task", taskId, "refinement-rounds"] as const,
  round: (roundId: string) => ["refinement-round", roundId] as const,
  runs: (taskId: string) => ["task", taskId, "agent-runs"] as const,
  run: (runId: string) => ["agent-run", runId] as const,
  /** Under the task, so `invalidateAfterRun` (task prefix) refreshes the proposal once the run ends (C27). */
  proposal: (taskId: string, runId: string) => ["task", taskId, "proposal", runId] as const,
  summaries: (taskId: string) => ["task", taskId, "summaries"] as const,
};

/** R11: once a run ends, everything it may have changed: task (promotion, score), comments, rounds, activity, runs and the board. */
export function invalidateAfterRun(qc: QueryClient, projectId: string, taskId: string) {
  return Promise.all([
    qc.invalidateQueries({ queryKey: taskKeys.detail(taskId) }), // prefix: comments, activity, rounds, runs as well
    qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) }),
  ]);
}

/** ListTaskSummaries (task memory). */
export const useTaskSummaries = (taskId: string) =>
  useQuery({ queryKey: agentKeys.summaries(taskId), queryFn: () => listTaskSummaries(taskId) });

/** GetAgentRunProposal, asked only when the run says it has one (`hasProposal`), which avoids the expected 404. */
export const useAgentRunProposal = (taskId: string, runId: string | null, enabled: boolean) =>
  useQuery({
    queryKey: agentKeys.proposal(taskId, runId ?? ""),
    queryFn: () => getAgentRunProposal(runId!),
    enabled: enabled && runId !== null,
    retry: (failures, error) => !(error instanceof ApiError && error.status < 500 && error.status !== 429) && failures < 2,
  });

/** AddTaskSummary: refreshes the summaries and the activity (SummaryAdded). Append-only, so no If-Match and no task refetch needed. */
export function useAddTaskSummary(taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: AddTaskSummaryRequest) => addTaskSummary(taskId, body),
    onSuccess: () =>
      Promise.all([
        qc.invalidateQueries({ queryKey: agentKeys.summaries(taskId) }),
        qc.invalidateQueries({ queryKey: taskKeys.activity(taskId) }),
      ]),
  });
}

/**
 * The hand-over (P10 dialog 05): 202 -> the Queued run is cached (polling starts at once), then the task (assignee, reassignments),
 * its runs, activity and the board are refetched. A 409 or 412 refetches the task and the runs so the inline pre-checks redraw.
 */
export function useHandOverToAgent(projectId: string, taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { body: AssignTaskRequest; ifMatch: string }) => handOverToAgent(taskId, v.body, v.ifMatch),
    onSuccess: (run) => {
      storeRun(qc, run);
      return invalidateAfterRun(qc, projectId, taskId);
    },
    onError: () =>
      Promise.all([
        qc.invalidateQueries({ queryKey: taskKeys.detail(taskId) }),
        qc.invalidateQueries({ queryKey: agentKeys.runs(taskId) }),
        qc.invalidateQueries({ queryKey: repositoryKeys.link(projectId) }),
      ]),
  });
}

/** Rounds + analyst availability (C14). */
export const useRefinementRounds = (taskId: string) =>
  useQuery({ queryKey: agentKeys.rounds(taskId), queryFn: () => listRefinementRounds(taskId) });

export const useTaskAgentRuns = (taskId: string) =>
  useQuery({ queryKey: agentKeys.runs(taskId), queryFn: async () => (await listTaskAgentRuns(taskId)).items });

/**
 * GetAgentRun polled every 2 s while Queued or Running (`refetchInterval` returns false on a terminal status; TanStack stops it on
 * unmount since no observer is left). A final 4xx (lost access, 404) stops polling too; 429 and 5xx keep it. When the run moves
 * from active to terminal while observed, `invalidateAfterRun` refreshes the task page and the board. The same when the first answer is
 * already terminal but the run list of the page still has it active: the run ended while the page was loading.
 * A succeeded run is polled on while its delivery has work to do (ADR 0164); a change of the delivery refreshes the same queries and the
 * repository link, whose sync a push queues.
 */
export function useAgentRun(runId: string | null, projectId: string, taskId: string) {
  const qc = useQueryClient();
  const query = useQuery({
    queryKey: agentKeys.run(runId ?? ""),
    queryFn: () => getAgentRun(runId!),
    enabled: runId !== null,
    refetchInterval: (q) => {
      const error = q.state.error;
      if (error instanceof ApiError && error.status < 500 && error.status !== 429) return false;
      return runPollInterval(q.state.data?.status) || deliveryPollInterval(q.state.data?.delivery);
    },
    refetchIntervalInBackground: false,
  });
  const status = query.data?.status;
  const previous = useRef<{ id: string | null; status: typeof status }>({ id: null, status: undefined });
  useEffect(() => {
    const prev = previous.current;
    const known = prev.id === runId ? prev.status : undefined;
    const before = known ?? qc.getQueryData<AgentRun[]>(agentKeys.runs(taskId))?.find((r) => r.id === runId)?.status;
    if (isRunActive(before) && status !== undefined && !isRunActive(status)) {
      void invalidateAfterRun(qc, projectId, taskId);
    }
    previous.current = { id: runId, status };
  }, [qc, runId, status, projectId, taskId]);

  const delivery = query.data ? deliveryState(query.data) : undefined;
  const previousDelivery = useRef<{ id: string | null; state: string | undefined }>({ id: null, state: undefined });
  useEffect(() => {
    const prev = previousDelivery.current;
    const listed = qc.getQueryData<AgentRun[]>(agentKeys.runs(taskId))?.find((r) => r.id === runId);
    const before = (prev.id === runId ? prev.state : undefined) ?? (listed && deliveryState(listed));
    if (before !== undefined && delivery !== undefined && before !== delivery) {
      void invalidateAfterRun(qc, projectId, taskId);
      void qc.invalidateQueries({ queryKey: repositoryKeys.link(projectId) });
    }
    previousDelivery.current = { id: runId, state: delivery };
  }, [qc, runId, delivery, projectId, taskId]);
  return query;
}

/** Changes with everything the page shows of a delivery; "" = none. */
const deliveryState = ({ delivery }: AgentRun) => (delivery ? `${delivery.status}/${delivery.failureCode ?? ""}` : "");

function storeRun(qc: QueryClient, run: AgentRun | null | undefined) {
  if (run) qc.setQueryData(agentKeys.run(run.id), run);
}

/** QueueAnalystRun: caches the Queued run (polling starts at once), then refreshes rounds (availability), runs and activity. */
export function useQueueAnalystRun(taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (mode?: "retry") => queueAnalystRun(taskId, mode),
    onSuccess: (run) => {
      storeRun(qc, run);
      return Promise.all([
        qc.invalidateQueries({ queryKey: agentKeys.rounds(taskId) }),
        qc.invalidateQueries({ queryKey: agentKeys.runs(taskId) }),
        qc.invalidateQueries({ queryKey: taskKeys.activity(taskId) }),
      ]);
    },
    // A 409 means the availability the button was drawn from is stale.
    onError: () => qc.invalidateQueries({ queryKey: agentKeys.rounds(taskId) }),
  });
}

export function useCancelAgentRun(projectId: string, taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (runId: string) => cancelAgentRun(runId),
    onSuccess: (run) => {
      storeRun(qc, run);
      // A Queued run is Cancelled at once: nothing is polling any more, refresh what shows it.
      if (!isRunActive(run.status)) return invalidateAfterRun(qc, projectId, taskId);
      return qc.invalidateQueries({ queryKey: agentKeys.runs(taskId) });
    },
    onError: (_err, runId) =>
      Promise.all([qc.invalidateQueries({ queryKey: agentKeys.run(runId) }), qc.invalidateQueries({ queryKey: agentKeys.rounds(taskId) })]),
  });
}

/**
 * AnswerRefinementQuestion (C15). The answer is a new human comment, so the task version moves: the mutation stays pending until
 * the task (and with it comments, rounds, activity) was refetched. A queued re-evaluation run is cached so polling starts at once.
 */
export function useAnswerRefinementQuestion(projectId: string, taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { roundId: string; questionId: string; body: string }) => answerRefinementQuestion(v.roundId, v.questionId, v.body),
    onSuccess: (result) => {
      storeRun(qc, result.run);
      qc.setQueryData<RefinementRoundList>(agentKeys.rounds(taskId), (list) =>
        list ? { ...list, items: list.items.map((r) => (r.id === result.round.id ? result.round : r)) } : list,
      );
      return Promise.all([
        qc.invalidateQueries({ queryKey: taskKeys.detail(taskId) }),
        qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) }),
      ]);
    },
    onError: () => qc.invalidateQueries({ queryKey: agentKeys.rounds(taskId) }),
  });
}

/** ConfirmRefinementScore: human override of a Ready round's score while the task is still in Backlog. */
export function useConfirmRefinementScore(taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { roundId: string; score: TaskScore }) => confirmRefinementScore(v.roundId, v.score),
    onSuccess: (round) => {
      qc.setQueryData<RefinementRoundList>(agentKeys.rounds(taskId), (list) =>
        list ? { ...list, items: list.items.map((r) => (r.id === round.id ? round : r)) } : list,
      );
      return Promise.all([
        qc.invalidateQueries({ queryKey: agentKeys.rounds(taskId) }),
        qc.invalidateQueries({ queryKey: taskKeys.activity(taskId) }),
      ]);
    },
    onError: () => qc.invalidateQueries({ queryKey: taskKeys.detail(taskId) }),
  });
}

/** RetryAgentRun (F4): caches the new run (polling starts at once) and refreshes the task, its runs, memory, activity and board. */
export function useRetryAgentRun(projectId: string, taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (v: { runId: string; additionalInstruction: string }) => retryAgentRun(v.runId, v.additionalInstruction),
    onSuccess: (run) => {
      storeRun(qc, run);
      return invalidateAfterRun(qc, projectId, taskId);
    },
    onError: () =>
      Promise.all([invalidateAfterRun(qc, projectId, taskId), qc.invalidateQueries({ queryKey: repositoryKeys.link(projectId) })]),
  });
}

/** RetryAgentRunDelivery (C9): the answer is cached, so polling starts again; a refusal reads the run and the repository link again. */
export function useRetryAgentRunDelivery(projectId: string, taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (runId: string) => retryAgentRunDelivery(runId),
    onSuccess: (run) => {
      storeRun(qc, run);
      return invalidateAfterRun(qc, projectId, taskId);
    },
    onError: (_err, runId) =>
      Promise.all([
        qc.invalidateQueries({ queryKey: agentKeys.run(runId) }),
        qc.invalidateQueries({ queryKey: agentKeys.runs(taskId) }),
        qc.invalidateQueries({ queryKey: repositoryKeys.link(projectId) }),
      ]),
  });
}
