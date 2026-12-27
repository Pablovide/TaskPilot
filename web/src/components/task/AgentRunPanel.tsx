"use client";

import { useEffect, useState } from "react";
import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { FormMessage } from "@/components/common/FormMessage";
import { Badge, Button, PipelineStage } from "@/components/ui";
import { useAgentRun, useCancelAgentRun, useRetryAgentRunDelivery, useTaskAgentRuns } from "@/lib/api/agents";
import { formatAbsoluteTime } from "@/lib/activity";
import { formatElapsed, formatTokens, isRunActive } from "@/lib/api/analyst";
import { deliveryRetryDisabledReason, describeDelivery, earlierDeliveryRun, repositoryHost } from "@/lib/api/delivery";
import {
  ESCALATION_TEXT,
  STATIC_VALIDATION_LABEL,
  describePipelineStages,
  missingContextQuestion,
  reviewLabel,
  stageChipLabel,
  testLabel,
} from "@/lib/api/pipeline";
import { useLinkedRepository, useProject } from "@/lib/api/repository";
import type { AgentRun, AgentRunStage, TaskWithEtag } from "@/lib/api/types";
import { describeWriteError } from "@/lib/api/problem";
import { isRetryableRun } from "@/lib/api/retry";
import { sectionDefaults } from "@/lib/sections";
import { DeliveryLine, type DeliveryRetry } from "./DeliveryLine";
import { ProposalView } from "./ProposalView";
import { RetryRun } from "./RetryRun";
import { useWriteFeedback } from "./useWriteFeedback";

/** DOM id of the run panel's Cancel button: the assignee control's "Cancel the agent run first" link focuses it (P10). */
export const AGENT_RUN_CANCEL_ID = "agent-run-cancel";

/** Re-renders every second while `on` (elapsed time of a running run). */
function useNow(on: boolean) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    if (!on) return;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [on]);
  return now;
}

const STATUS_TONE: Record<AgentRun["status"], "neutral" | "agent" | "success" | "danger" | "warning"> = {
  Queued: "neutral",
  Running: "agent",
  Succeeded: "success",
  Failed: "danger",
  Escalated: "warning",
  Cancelled: "neutral",
};

const OUTCOME_WORD: Record<AgentRunStage["outcome"], string> = {
  Pass: "passed",
  Bounce: "bounced",
  Blocked: "blocked",
  MissingContext: "asked for context",
};

function List({ label, items, mono }: { label: string; items: string[]; mono?: boolean }) {
  if (items.length === 0) return null;
  return (
    <div className="flex flex-col gap-1">
      <p className="text-caption-medium text-text-secondary">{label}</p>
      <ul className="flex list-disc flex-col gap-0.5 pl-5">
        {items.map((item, i) => (
          <li key={i} className={mono ? "font-mono text-mono-sm text-text-primary" : "text-body-md text-text-primary"}>
            {item}
          </li>
        ))}
      </ul>
    </div>
  );
}

/** One recorded stage, expandable (P10: plan, steps, files; design notes; notes and edited paths; rationale and comments; test summary). Model output = text. */
function StageDetails({ stage }: { stage: AgentRunStage }) {
  const d = stage.detail;
  return (
    <details className="rounded-md border border-border-default bg-bg-surface px-3 py-2">
      <summary className="focus-ring cursor-pointer rounded-sm text-body-md text-text-primary">
        <span className="text-body-md-medium">{stage.stage}</span>
        {stage.cycle > 1 ? ` · cycle ${stage.cycle}` : ""} · {OUTCOME_WORD[stage.outcome] ?? stage.outcome} ·{" "}
        <span className="text-text-muted">{formatTokens(stage.tokens.total)} tokens</span>
      </summary>
      <div className="mt-2 flex flex-col gap-2 text-body-md">
        {!d ? <p className="text-text-muted">No details recorded for this stage.</p> : null}
        {d?.planner ? (
          <>
            {d.planner.plan ? <p className="whitespace-pre-wrap text-text-secondary">{d.planner.plan}</p> : null}
            <List label="Steps" items={d.planner.steps} />
            <List label="Files to read" items={d.planner.filesToRead} mono />
            <List label="Files to change" items={d.planner.filesToChange} mono />
            {d.planner.missingContext ? <Question text={d.planner.missingContext} /> : null}
          </>
        ) : null}
        {d?.architect ? <p className="whitespace-pre-wrap break-words text-text-secondary">{d.architect.designNotes}</p> : null}
        {d?.implementer ? (
          <>
            {d.implementer.notes ? <p className="whitespace-pre-wrap text-text-secondary">{d.implementer.notes}</p> : null}
            <List label="Edited paths" items={d.implementer.edits.map((e) => `${e.kind} · ${e.path}`)} mono />
            {d.implementer.missingContext ? <Question text={d.implementer.missingContext} /> : null}
          </>
        ) : null}
        {d?.reviewer ? (
          <>
            {d.reviewer.rationale ? <p className="whitespace-pre-wrap text-text-secondary">{d.reviewer.rationale}</p> : null}
            {d.reviewer.findings.length > 0 ? (
              <p className="text-caption text-text-muted">Findings: {d.reviewer.findings.join(", ")}</p>
            ) : null}
            <List label="Comments" items={d.reviewer.comments.map((c) => (c.path ? `${c.path}: ${c.note}` : c.note))} />
          </>
        ) : null}
        {d?.tester ? (
          <>
            <p className="text-caption-medium text-text-warning">{STATIC_VALIDATION_LABEL}</p>
            <p className="whitespace-pre-wrap break-words text-text-secondary">{d.tester.testSummary}</p>
          </>
        ) : null}
        {stage.promptTemplate ? <p className="text-caption text-text-muted">Template {stage.promptTemplate}</p> : null}
      </div>
    </details>
  );
}

function Question({ text }: { text: string }) {
  return (
    <p className="whitespace-pre-wrap rounded-md bg-bg-warning-subtle px-3 py-2 text-text-warning">
      <span className="text-body-md-medium">Question for a human: </span>
      {text}
    </p>
  );
}

function elapsedOf(run: AgentRun, now: number) {
  const start = new Date(run.startedAt ?? run.queuedAt).getTime();
  const end = run.finishedAt ? new Date(run.finishedAt).getTime() : now;
  return formatElapsed(end - start);
}

/** Live region sentence (2.7 D7): changes with the status and the running stage, never with the ticking time. */
function announce(run: AgentRun, earlier: AgentRun | null) {
  if (run.status === "Queued") return "Agent run queued.";
  if (run.status === "Running") {
    if (run.cancellationRequestedAt) return "Cancelling the agent run.";
    return run.nextStage ? `Agent run: ${run.nextStage} running.` : "Agent run running.";
  }
  const ended = `Agent run ${run.status.toLowerCase()}.`;
  if (earlier?.delivery) return `${ended} Delivery of an earlier run: ${describeDelivery(earlier.delivery, true).text}`;
  return run.delivery ? `${ended} Delivery: ${describeDelivery(run.delivery).text}` : ended;
}

/**
 * Agent run panel (P10, Figma 2:257 "Agent run" block): the latest pipeline run of the task with one chip per stage of its
 * profile (three in Minimal, five in Full), "Review n/3", "Test n/3", elapsed time, tokens vs budget and Cancel; polled every 2 s while active (C27, `useAgentRun`), the
 * page's task / summaries / proposal / activity / board queries are refreshed once when it ends. Expandable stage outputs, the
 * escalation or failure reason with its detail, "Retry" (F4) and, in its own section, the proposal when the run has one. The
 * run's delivery to Git (ADR 0164) has a line here and in the proposal, with one shared "Retry delivery"; when the newest run has none, the newest
 * delivery of the task is shown with its run named (it may still need its retry). The
 * polling hook lives here, outside the collapsible content, so it runs while the section is collapsed (F1).
 */
export function AgentRunPanel({ task }: { task: TaskWithEtag }) {
  const runs = useTaskAgentRuns(task.id);
  const latest = runs.data?.find((r) => r.kind === "Pipeline") ?? null;
  const query = useAgentRun(latest?.id ?? null, task.projectId, task.id);
  const cancel = useCancelAgentRun(task.projectId, task.id);
  const retryDelivery = useRetryAgentRunDelivery(task.projectId, task.id);
  const fail = useWriteFeedback();
  const [error, setError] = useState<string | undefined>();
  const run = query.data ?? latest;
  const active = isRunActive(run?.status);
  const now = useNow(active && run?.status === "Running");
  const delivery = run?.delivery ?? null;
  const listedEarlier = earlierDeliveryRun(runs.data, run);
  // Polled like the newest run, so its retry is followed to the end.
  const earlierQuery = useAgentRun(listedEarlier?.id ?? null, task.projectId, task.id);
  const earlier = listedEarlier && (earlierQuery.data ?? listedEarlier);
  const anyDelivery = delivery !== null || earlier !== null;
  const project = useProject(task.projectId, anyDelivery);
  const link = useLinkedRepository(task.projectId, anyDelivery);
  if (!run) return null;
  const retryOf = (runId: string): DeliveryRetry => ({
    pending: retryDelivery.isPending && retryDelivery.variables === runId,
    disabledReason: deliveryRetryDisabledReason({
      projectArchived: project.data?.archived,
      repository: link,
      hasActiveRun: (runId !== run.id && active) || (runs.data ?? []).some((r) => r.id !== run.id && isRunActive(r.status)),
    }),
    error: retryDelivery.isError && retryDelivery.variables === runId ? describeWriteError(retryDelivery.error).message : undefined,
    onRetry: () => retryDelivery.mutate(runId, { onError: fail }),
  });
  const deliveryRetry = retryOf(run.id);

  const chips = describePipelineStages(run);
  const cancelling = run.status === "Running" && !!run.cancellationRequestedAt;
  const question = missingContextQuestion(run.stages);
  const escalation = run.status === "Escalated" && run.escalationKind ? ESCALATION_TEXT[run.escalationKind] : undefined;
  const reason = typeof run.reason === "string" && run.reason.trim() !== "" ? run.reason.trim() : undefined;
  const recorded = Array.isArray(run.stages) ? run.stages : [];
  const detail = !active ? run.failureDetail?.trim() : undefined;
  const showReason = !!reason && (run.status === "Failed" || run.status === "Escalated" || run.status === "Cancelled");

  return (
    <>
    <CollapsibleSection
      sectionId="agent-run"
      title="Agent run"
      hint={`· ${stageChipLabel(run) ?? run.status}`}
      defaultOpen={sectionDefaults("agent-run", { runActive: active })}
      className="rounded-lg border border-border-default p-4"
      aside={
        <>
          <Badge tone={STATUS_TONE[run.status]}>{cancelling ? "Cancelling" : run.status}</Badge>
          <div role="status" aria-live="polite" aria-atomic="true" className="sr-only">
            {announce(run, earlier)}
          </div>
        </>
      }
    >
      <p className="text-caption text-text-muted">
        {run.nextStage === "Reviewer" || run.stages.some((s) => s.stage === "Reviewer")
          ? `${reviewLabel(run.reviewCycles, run.limits?.maxReviewCycles)} · `
          : null}
        {run.profile === "Full" && (run.nextStage === "Tester" || run.stages.some((s) => s.stage === "Tester"))
          ? `${testLabel(run.testCycles, run.limits?.maxTestCycles)} · `
          : null}
        Tokens {formatTokens(run.tokenUsage.total)} / {formatTokens(run.tokenBudget)} budget · {elapsedOf(run, now)} · attempt{" "}
        {Math.max(run.attempt, 1)}/{run.limits.maxAttempts}
        {run.model ? ` · ${run.model}` : ""}
        {run.trigger === "Retry" ? " · manual retry" : ""}
      </p>

      <ol aria-label="Pipeline stages" className="flex flex-wrap items-center gap-2">
        {chips.map((chip, i) => (
          <li key={chip.name} className="flex items-center gap-2">
            {i > 0 ? (
              <span aria-hidden="true" className="text-text-muted">
                →
              </span>
            ) : null}
            <PipelineStage name={chip.name} status={chip.status} detail={chip.detail} />
          </li>
        ))}
      </ol>

      {escalation || showReason || detail ? (
        <div className="flex flex-col gap-1 rounded-md bg-bg-warning-subtle px-3 py-2 text-body-md text-text-warning">
          {run.status === "Escalated" && run.escalationKind ? (
            <p className="text-body-md-medium">Escalated: {run.escalationKind}</p>
          ) : null}
          {escalation ? <p>{escalation}</p> : null}
          {showReason ? <p>Reason: {reason}</p> : null}
          {detail ? <p className="break-words">Detail: {detail}</p> : null}
        </div>
      ) : null}
      {question ? <Question text={question} /> : null}
      {delivery ? <DeliveryLine delivery={delivery} host={repositoryHost(link)} retry={deliveryRetry} /> : null}
      {earlier?.delivery ? (
        <DeliveryLine
          delivery={earlier.delivery}
          host={repositoryHost(link)}
          retry={retryOf(earlier.id)}
          earlierRun={`Earlier run, started ${formatAbsoluteTime(earlier.startedAt ?? earlier.queuedAt)}`}
        />
      ) : null}

      <div className="flex flex-wrap items-center gap-2">
        {branchLine(run)}
        {active ? (
          <Button
            id={AGENT_RUN_CANCEL_ID}
            variant="secondary"
            className="ml-auto"
            disabled={cancel.isPending || cancelling}
            onClick={() => {
              setError(undefined);
              cancel.mutate(run.id, { onError: (err) => setError(fail(err).message) });
            }}
          >
            {cancelling ? "Cancelling…" : "Cancel run"}
          </Button>
        ) : null}
      </div>
      <FormMessage message={error} />
      {isRetryableRun(run) ? <RetryRun key={run.id} task={task} run={run} /> : null}

      {recorded.length > 0 ? (
        <div className="flex flex-col gap-2">
          <h3 className="text-caption-medium text-text-secondary">Stage outputs</h3>
          {recorded.map((stage, i) => (
            <StageDetails key={`${stage.stage}-${stage.cycle}-${i}`} stage={stage} />
          ))}
        </div>
      ) : null}

    </CollapsibleSection>
      {run.hasProposal ? (
        <CollapsibleSection
          sectionId="proposal"
          title="Change proposal"
          defaultOpen={sectionDefaults("proposal", { taskStatus: task.status, runSucceeded: run.status === "Succeeded" })}
        >
          <ProposalView task={task} runId={run.id} delivery={delivery} host={repositoryHost(link)} retry={deliveryRetry} />
        </CollapsibleSection>
      ) : null}
    </>
  );
}

function branchLine(run: AgentRun) {
  if (!run.branch && !run.baseCommit) return null;
  return (
    <p className="text-caption text-text-muted">
      {run.branch ? (
        <>
          Branch <span className="font-mono text-mono-sm">{run.branch}</span>
        </>
      ) : null}
      {run.branch && run.baseCommit ? " · " : null}
      {run.baseCommit ? (
        <>
          base <span className="font-mono text-mono-sm">{run.baseCommit.slice(0, 12)}</span>
        </>
      ) : null}
    </p>
  );
}
