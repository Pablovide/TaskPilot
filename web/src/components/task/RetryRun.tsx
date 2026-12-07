"use client";

import { useId, useState } from "react";
import { FormMessage } from "@/components/common/FormMessage";
import { Button } from "@/components/ui";
import { useRefinementRounds, useRetryAgentRun, useTaskAgentRuns } from "@/lib/api/agents";
import { useProject, useProjectRepository } from "@/lib/api/repository";
import { RETRY_INSTRUCTION_MAX, retryDisabledReason } from "@/lib/api/retry";
import type { AgentRun, TaskWithEtag } from "@/lib/api/types";
import { useAuth } from "@/lib/auth/AuthProvider";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

/** F4: "Retry" of a terminal pipeline run with an optional instruction; disabled with the reason when a pre-check would fail. */
export function RetryRun({ task, run }: { task: TaskWithEtag; run: AgentRun }) {
  const { user } = useAuth();
  const retry = useRetryAgentRun(task.projectId, task.id);
  const fail = useWriteFeedback();
  const runs = useTaskAgentRuns(task.id);
  const rounds = useRefinementRounds(task.id);
  const project = useProject(task.projectId);
  const linked = project.data?.hasRepository;
  const repository = useProjectRepository(task.projectId, linked === true);
  const [instruction, setInstruction] = useState("");
  const [error, setError] = useState<string | undefined>();
  const reasonId = useId();

  const reason = retryDisabledReason(run, task, user, {
    runs: runs.data,
    projectArchived: project.data?.archived,
    providerMissing: rounds.data?.analyst.reason === "Agents.ProviderNotConfigured",
    repository: linked === false ? null : repository.isSuccess ? repository.data : undefined,
  });
  const disabled = reason !== null || retry.isPending;

  return (
    <form
      className="flex flex-col gap-2"
      onSubmit={(e) => {
        e.preventDefault();
        if (disabled) return;
        setError(undefined);
        retry.mutate(
          { runId: run.id, additionalInstruction: instruction.trim() },
          { onSuccess: () => setInstruction(""), onError: (err) => setError(fail(err).message) },
        );
      }}
    >
      <Textarea
        label="Additional instruction"
        hint="Optional. Added to the task memory for the new run."
        rows={2}
        value={instruction}
        maxLength={RETRY_INSTRUCTION_MAX}
        onChange={(e) => setInstruction(e.target.value)}
      />
      <FormMessage message={error} />
      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" aria-disabled={disabled ? true : undefined} aria-describedby={reason ? reasonId : undefined}>
          {retry.isPending ? "Retrying…" : "Retry"}
        </Button>
        {reason ? (
          <span id={reasonId} className="text-caption text-text-muted">
            {reason}
          </span>
        ) : null}
      </div>
    </form>
  );
}
