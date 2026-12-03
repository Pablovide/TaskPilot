"use client";

// Agents module hooks (docs/api/modules/agents.yaml, task 3.6 R11): refinement rounds, analyst runs, polling and cancellation.

import { useMutation, useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { runPollInterval, isRunActive } from "./analyst";
import { ApiError, request } from "./client";
import { boardKeys, taskKeys } from "./tasks";
import type { AgentRun, AgentRunPage, RefinementAnswerResult, RefinementRound, RefinementRoundList, TaskScore } from "./types";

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
export const queueAnalystRun = (taskId: string) => request<AgentRun>(`/tasks/${enc(taskId)}/analyst-runs`, { method: "POST" }); // QueueAnalystRun
/** Newest first. DECISION: the UI needs only the latest runs, so one page of 20 (no cursor walk). */
export const listTaskAgentRuns = (taskId: string, limit = 20) =>
  request<AgentRunPage>(`/tasks/${enc(taskId)}/agent-runs?limit=${limit}`); // ListTaskAgentRuns
export const getAgentRun = (runId: string) => request<AgentRun>(`/agent-runs/${enc(runId)}`); // GetAgentRun
/** 202 with the run: Cancelled (it was Queued) or Running with `cancellationRequestedAt` (C5). */
export const cancelAgentRun = (runId: string) => request<AgentRun>(`/agent-runs/${enc(runId)}/cancellation`, { method: "POST" }); // CancelAgentRun

/** Under `["task", id]`, so `invalidateTask` (prefix match) refreshes them after every task write too. */
export const agentKeys = {
  rounds: (taskId: string) => ["task", taskId, "refinement-rounds"] as const,
  round: (roundId: string) => ["refinement-round", roundId] as const,
  runs: (taskId: string) => ["task", taskId, "agent-runs"] as const,
  run: (runId: string) => ["agent-run", runId] as const,
};

/** R11: once a run ends, everything it may have changed: task (promotion, score), comments, rounds, activity, runs and the board. */
export function invalidateAfterRun(qc: QueryClient, projectId: string, taskId: string) {
  return Promise.all([
    qc.invalidateQueries({ queryKey: taskKeys.detail(taskId) }), // prefix: comments, activity, rounds, runs as well
    qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) }),
  ]);
}

/** Rounds + analyst availability (C14). */
export const useRefinementRounds = (taskId: string) =>
  useQuery({ queryKey: agentKeys.rounds(taskId), queryFn: () => listRefinementRounds(taskId) });

export const useTaskAgentRuns = (taskId: string) =>
  useQuery({ queryKey: agentKeys.runs(taskId), queryFn: async () => (await listTaskAgentRuns(taskId)).items });

/**
 * GetAgentRun polled every 2 s while Queued or Running (`refetchInterval` returns false on a terminal status; TanStack stops it on
 * unmount since no observer is left). A final 4xx (lost access, 404) stops polling too; 429 and 5xx keep it. When the run moves
 * from active to terminal while observed, `invalidateAfterRun` refreshes the task page and the board.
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
      return runPollInterval(q.state.data?.status);
    },
    refetchIntervalInBackground: false,
  });
  const status = query.data?.status;
  const previous = useRef<{ id: string | null; status: typeof status }>({ id: null, status: undefined });
  useEffect(() => {
    const prev = previous.current;
    if (prev.id === runId && isRunActive(prev.status) && status !== undefined && !isRunActive(status)) {
      void invalidateAfterRun(qc, projectId, taskId);
    }
    previous.current = { id: runId, status };
  }, [qc, runId, status, projectId, taskId]);
  return query;
}

function storeRun(qc: QueryClient, run: AgentRun | null | undefined) {
  if (run) qc.setQueryData(agentKeys.run(run.id), run);
}

/** QueueAnalystRun: caches the Queued run (polling starts at once), then refreshes rounds (availability), runs and activity. */
export function useQueueAnalystRun(taskId: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: () => queueAnalystRun(taskId),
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
