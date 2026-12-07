"use client";

import { useEffect, useId, useRef, useState } from "react";
import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { FormMessage } from "@/components/common/FormMessage";
import { ScorePicker } from "@/components/common/ScorePicker";
import { Badge, Button, CheckIcon, PipelineStage, cx } from "@/components/ui";
import {
  useAgentRun,
  useAnswerRefinementQuestion,
  useCancelAgentRun,
  useConfirmRefinementScore,
  useQueueAnalystRun,
  useRefinementRounds,
  useTaskAgentRuns,
} from "@/lib/api/agents";
import { OUTCOME_LABEL, answerBoxId, describeBlocker, describeRun, formatTokens, isRunActive } from "@/lib/api/analyst";
import type { WriteError } from "@/lib/api/problem";
import { analystRetryDisabledReason } from "@/lib/api/retry";
import { usePromoteTask } from "@/lib/api/taskMutations";
import { useTaskComments } from "@/lib/api/tasks";
import type { AgentRun, RefinementAnswerResult, RefinementRound, TaskScore, TaskWithEtag } from "@/lib/api/types";
import { sectionDefaults } from "@/lib/sections";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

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

function RunState({ run, onCancel, cancelBusy }: { run: AgentRun; onCancel: () => void; cancelBusy: boolean }) {
  const active = isRunActive(run.status);
  const now = useNow(active && run.status === "Running");
  const view = describeRun(run, now);
  const usage = run.tokenUsage;
  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <span className="text-body-md-medium text-text-primary">Analyst run</span>
          <Badge tone={STATUS_TONE[run.status]}>{view.cancelling ? "Cancelling" : run.status}</Badge>
        </div>
        <span className="text-caption text-text-muted">
          Tokens {formatTokens(usage.total)} / {formatTokens(run.tokenBudget)} budget · attempt {Math.max(run.attempt, 1)}/
          {run.limits.maxAttempts}
          {run.model ? ` · ${run.model}` : ""}
        </span>
      </div>
      <div className="flex flex-wrap items-center gap-3">
        <PipelineStage name={view.name} status={view.status} detail={view.detail} className="w-auto max-w-full min-w-40" />
        {active ? (
          <Button variant="secondary" className="ml-auto" onClick={onCancel} disabled={cancelBusy || view.cancelling}>
            {view.cancelling ? "Cancelling…" : "Cancel run"}
          </Button>
        ) : null}
      </div>
    </div>
  );
}

function AnswerBox({
  label,
  inputId,
  run,
  onDone,
}: {
  label: string;
  inputId: string;
  run: (body: string) => Promise<WriteError | null>;
  onDone: () => void;
}) {
  const [body, setBody] = useState("");
  const [error, setError] = useState<WriteError | null>(null);
  const [busy, setBusy] = useState(false);
  const trimmed = body.trim();
  return (
    <form
      className="flex flex-col gap-2"
      onSubmit={async (e) => {
        e.preventDefault();
        if (busy || trimmed === "") return;
        setBusy(true);
        setError(null);
        const failure = await run(trimmed);
        setBusy(false);
        if (failure) {
          setError(failure);
          return;
        }
        setBody("");
        onDone();
      }}
    >
      <Textarea
        id={inputId}
        label={label}
        rows={2}
        value={body}
        maxLength={10000}
        onChange={(e) => setBody(e.target.value)}
        error={error?.fieldErrors.body}
      />
      <FormMessage message={error && !error.fieldErrors.body ? error.message : undefined} />
      <div className="flex justify-end">
        <Button type="submit" variant="secondary" disabled={busy || trimmed === ""}>
          {busy ? "Sending…" : "Send answer"}
        </Button>
      </div>
    </form>
  );
}

function ScoreLine({ round }: { round: RefinementRound }) {
  return (
    <p className="text-body-md text-text-primary">
      <span className="text-body-md-medium">Proposed score {round.proposedScore}</span>
      {round.confirmedScore != null ? <span className="text-text-secondary"> · confirmed {round.confirmedScore}</span> : null}
    </p>
  );
}

function OpenRound({
  round,
  task,
  answers,
  note,
  onAnswered,
}: {
  round: RefinementRound;
  task: TaskWithEtag;
  answers: Map<string, string>;
  note: { text: string; tone: "agent" | "warning" } | null;
  onAnswered: (result: RefinementAnswerResult) => void;
}) {
  const answer = useAnswerRefinementQuestion(task.projectId, task.id);
  const fail = useWriteFeedback();
  const noteRef = useRef<HTMLParagraphElement>(null);
  const [focusNext, setFocusNext] = useState<string | null>(null);
  const editable = task.status === "Backlog";
  const total = round.questions.length;

  // Focus after submit (2.7 D7): the next unanswered question's box, else the re-evaluation note.
  useEffect(() => {
    if (focusNext === null) return;
    const next = round.questions.find((q) => !q.answerCommentId);
    const target = next ? document.getElementById(answerBoxId(next.id)) : noteRef.current;
    if (target) {
      target.focus();
      setFocusNext(null);
    }
  }, [focusNext, round, note]);

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="text-body-md-medium text-text-primary">Round {round.roundNumber}</h3>
        <Badge tone="agent">{OUTCOME_LABEL[round.outcome]}</Badge>
      </div>
      <ScoreLine round={round} />
      {round.rationale ? <p className="whitespace-pre-wrap text-body-md text-text-secondary">{round.rationale}</p> : null}
      {total > 0 ? (
        <ol aria-label={`Questions of round ${round.roundNumber}`} className="flex flex-col gap-3">
          {round.questions.map((q, i) => {
            const answered = !!q.answerCommentId;
            const answerText = q.answerCommentId ? answers.get(q.answerCommentId) : undefined;
            return (
              <li key={q.id} className="flex gap-2">
                <span
                  className={cx(
                    "mt-0.5 inline-flex size-5 shrink-0 items-center justify-center rounded-sm border",
                    answered ? "border-border-agent bg-bg-agent text-text-inverse" : "border-border-strong bg-bg-surface",
                  )}
                >
                  {answered ? <CheckIcon className="size-3.5" /> : null}
                </span>
                <div className="flex min-w-0 flex-1 flex-col gap-1">
                  <p className="text-body-md text-text-primary">
                    <span className="sr-only">{answered ? "Answered: " : "Unanswered: "}</span>
                    Question {i + 1}/{total}: {q.text}
                  </p>
                  {answered ? (
                    <p className="whitespace-pre-wrap rounded-md border border-border-default bg-bg-surface px-3 py-2 text-body-md text-text-secondary">
                      {answerText ?? "Answered"}
                    </p>
                  ) : editable ? (
                    <AnswerBox
                      label={`Answer to question ${i + 1}`}
                      inputId={answerBoxId(q.id)}
                      run={async (body) => {
                        try {
                          const result = await answer.mutateAsync({ roundId: round.id, questionId: q.id, body });
                          onAnswered(result);
                          return null;
                        } catch (err) {
                          return fail(err);
                        }
                      }}
                      onDone={() => setFocusNext(q.id)}
                    />
                  ) : (
                    <p className="text-caption text-text-muted">Not answered</p>
                  )}
                </div>
              </li>
            );
          })}
        </ol>
      ) : null}
      {note ? (
        <p
          ref={noteRef}
          tabIndex={-1}
          className={cx(
            "rounded-md px-3 py-2 text-body-md outline-none",
            note.tone === "agent" ? "bg-bg-agent-subtle text-text-agent" : "bg-bg-warning-subtle text-text-warning",
          )}
        >
          {note.text}
        </p>
      ) : null}
    </div>
  );
}

function ClosedRound({ round, answers }: { round: RefinementRound; answers: Map<string, string> }) {
  const score = round.confirmedScore ?? round.proposedScore;
  return (
    <details className="rounded-md border border-border-default bg-bg-surface px-3 py-2">
      <summary className="focus-ring cursor-pointer rounded-sm text-body-md text-text-primary">
        <span className="text-body-md-medium">Round {round.roundNumber}</span> · {OUTCOME_LABEL[round.outcome]} · score {score}
      </summary>
      <div className="mt-2 flex flex-col gap-2 text-body-md">
        {round.evaluationRationale ? (
          <p className="whitespace-pre-wrap text-text-secondary">
            <span className="text-body-md-medium text-text-primary">Evaluation: </span>
            {round.evaluationRationale}
          </p>
        ) : null}
        {round.rationale ? (
          <p className="whitespace-pre-wrap text-text-secondary">
            <span className="text-body-md-medium text-text-primary">Proposal: </span>
            {round.rationale}
          </p>
        ) : null}
        {round.questions.length > 0 ? (
          <ol className="flex list-decimal flex-col gap-1 pl-5 text-text-primary">
            {round.questions.map((q) => (
              <li key={q.id}>
                <p>{q.text}</p>
                {q.answerCommentId ? (
                  <p className="whitespace-pre-wrap text-text-secondary">{answers.get(q.answerCommentId) ?? "Answered"}</p>
                ) : null}
              </li>
            ))}
          </ol>
        ) : null}
      </div>
    </details>
  );
}

/** Ready round on a task still in Backlog: the analyst's promotion failed (e.g. blocked). Score override + manual promotion. */
function ReadyActions({ round, task }: { round: RefinementRound; task: TaskWithEtag }) {
  const confirm = useConfirmRefinementScore(task.id);
  const promote = usePromoteTask(task.projectId);
  const fail = useWriteFeedback();
  const [score, setScore] = useState<TaskScore | null>(round.confirmedScore ?? round.proposedScore);
  const [error, setError] = useState<string | undefined>();
  const blockedId = useId();
  const blocked = task.blocked !== null;
  return (
    <div className="flex flex-col gap-3 rounded-md border border-border-default bg-bg-subtle p-3">
      <p className="text-body-md text-text-primary">
        Round {round.roundNumber} is ready, but the task is still in Backlog. Confirm the score and promote it.
      </p>
      <ScorePicker label="Confirmed score" value={score} onChange={setScore} disabled={confirm.isPending} />
      <FormMessage message={error} />
      <div className="flex flex-wrap items-center gap-2">
        <Button
          variant="secondary"
          disabled={score === null || score === round.confirmedScore || confirm.isPending}
          onClick={async () => {
            if (score === null) return;
            setError(undefined);
            try {
              await confirm.mutateAsync({ roundId: round.id, score });
            } catch (err) {
              setError(fail(err).message);
            }
          }}
        >
          {confirm.isPending ? "Saving…" : "Confirm score"}
        </Button>
        <Button
          aria-disabled={blocked || promote.isPending ? true : undefined}
          aria-describedby={blocked ? blockedId : undefined}
          onClick={async () => {
            if (blocked || promote.isPending) return;
            setError(undefined);
            try {
              await promote.mutateAsync({ taskId: task.id, etag: task.etag, refinementRoundId: round.id });
            } catch (err) {
              setError(fail(err).message);
            }
          }}
        >
          {promote.isPending ? "Promoting…" : "Promote to ToDo"}
        </Button>
        {blocked ? (
          <span id={blockedId} className="text-caption text-text-muted">
            Unblock the task first.
          </span>
        ) : null}
      </div>
    </div>
  );
}

/**
 * Analyst refinement (task 3.6, R11; Figma 2:257 "agentRun" block). Backlog tasks: "Ask analyst", the run state (polled every 2 s
 * while active), the open round's checklist with answer boxes, closed rounds collapsed. Other statuses: read-only history.
 */
export function RefinementSection({ task }: { task: TaskWithEtag }) {
  const rounds = useRefinementRounds(task.id);
  const runs = useTaskAgentRuns(task.id);
  const comments = useTaskComments(task.id);
  const queue = useQueueAnalystRun(task.id);
  const cancel = useCancelAgentRun(task.projectId, task.id);
  const fail = useWriteFeedback();
  const [localRunId, setLocalRunId] = useState<string | null>(null);
  const [error, setError] = useState<string | undefined>();
  const [note, setNote] = useState<{ roundId: string; text: string; tone: "agent" | "warning" } | null>(null);
  const reasonId = useId();
  const askRef = useRef<HTMLButtonElement>(null);
  const retryReasonId = useId();

  const analyst = rounds.data?.analyst;
  const latestAnalystRun = runs.data?.find((r) => r.kind === "Analyst");
  // The run to show: the server's active run, else the one this page just queued, else the latest analyst run (its outcome).
  const runId = analyst?.activeRunId ?? localRunId ?? latestAnalystRun?.id ?? null;
  const run = useAgentRun(runId, task.projectId, task.id).data;
  const active = isRunActive(run?.status);

  // Live region text (2.7 D7): announces state changes only, never the ticking elapsed time.
  const announcement = run ? describeRun(run).announcement : "";

  const items = rounds.data?.items ?? [];
  // DECISION: roundsUsed counts every round, maxRounds only the automatic chain: after a retry "4/3" would mislead.
  const retried = (runs.data ?? []).some((r) => r.kind === "Analyst" && r.trigger === "Retry");
  const backlog = task.status === "Backlog";
  if (!backlog && items.length === 0 && !rounds.isPending) return null;

  const answers = new Map((comments.data ?? []).map((c) => [c.id, c.body]));
  const open = items.find((r) => r.outcome === "Open");
  const closed = items.filter((r) => r.outcome !== "Open").sort((a, b) => b.roundNumber - a.roundNumber);
  const readyInBacklog = backlog ? closed.find((r) => r.outcome === "Ready") : undefined;

  // DECISION: while a run is active the button is disabled with the run-active sentence even if the cached availability lags.
  const blocker = active ? "Agents.RunAlreadyActive" : analyst && !analyst.canQueue ? analyst.reason : null;
  const reason = describeBlocker(blocker) ?? (analyst ? undefined : "Checking whether the analyst can run…");
  const canAsk = backlog && !!analyst && analyst.canQueue && !active && !queue.isPending;

  // F4: "Run analyst again" once a round exists; it supersedes an open round.
  const retryReason = analystRetryDisabledReason(task, items, active, analyst?.reason ?? null);
  const canRetry = retryReason === null && !queue.isPending;

  async function ask(mode?: "retry") {
    if (mode ? !canRetry : !canAsk) return;
    setError(undefined);
    setNote(null);
    try {
      const queued = await queue.mutateAsync(mode);
      setLocalRunId(queued.id);
    } catch (err) {
      setError(fail(err).message);
      askRef.current?.focus();
    }
  }

  function onAnswered(result: RefinementAnswerResult) {
    if (result.run) setLocalRunId(result.run.id);
    if (result.reevaluationQueued) setNote({ roundId: result.round.id, text: "The analyst is re-evaluating.", tone: "agent" });
    else if (result.reevaluationNotQueuedReason) {
      setNote({
        roundId: result.round.id,
        text: `All questions are answered, but the analyst was not asked again: ${describeBlocker(result.reevaluationNotQueuedReason)}`,
        tone: "warning",
      });
    }
  }

  return (
    <CollapsibleSection
      sectionId="refinement"
      title="Refinement"
      hint={rounds.data ? `(${items.length})` : undefined}
      defaultOpen={sectionDefaults("refinement", { taskStatus: task.status })}
      className="rounded-lg border border-border-default p-4"
      aside={
        <>
          {analyst ? (
            <span className="text-caption text-text-muted">
              Rounds {analyst.roundsUsed}
              {retried || analyst.roundsUsed > analyst.maxRounds ? "" : `/${analyst.maxRounds}`}
            </span>
          ) : null}
          <div role="status" aria-live="polite" aria-atomic="true" className="sr-only">
            {announcement}
          </div>
        </>
      }
    >
      {rounds.isPending ? (
        <p className="text-body-md text-text-muted">Loading refinement…</p>
      ) : rounds.error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load the refinement rounds.</span>
          <Button variant="secondary" onClick={() => void rounds.refetch()}>
            Retry
          </Button>
        </div>
      ) : null}

      {backlog ? (
        <div className="flex flex-wrap items-center gap-3">
          <Button
            ref={askRef}
            aria-disabled={canAsk ? undefined : true}
            aria-describedby={!canAsk && reason ? reasonId : undefined}
            onClick={() => void ask()}
          >
            {queue.isPending ? "Asking…" : "Ask analyst"}
          </Button>
          {items.length > 0 ? (
            <Button
              variant="secondary"
              aria-disabled={canRetry ? undefined : true}
              aria-describedby={retryReason ? retryReasonId : undefined}
              onClick={() => void ask("retry")}
            >
              Run analyst again
            </Button>
          ) : null}
          {!canAsk && reason ? (
            <span id={reasonId} className="text-caption text-text-muted">
              {reason}
            </span>
          ) : null}
          {items.length > 0 && retryReason ? (
            <span id={retryReasonId} className="text-caption text-text-muted">
              Run again: {retryReason}
            </span>
          ) : null}
        </div>
      ) : null}
      <FormMessage message={error} />

      {run ? (
        <RunState
          run={run}
          cancelBusy={cancel.isPending}
          onCancel={() => {
            setError(undefined);
            cancel.mutate(run.id, { onError: (err) => setError(fail(err).message) });
          }}
        />
      ) : null}

      {open ? (
        <OpenRound
          round={open}
          task={task}
          answers={answers}
          note={note && note.roundId === open.id ? note : null}
          onAnswered={onAnswered}
        />
      ) : null}
      {readyInBacklog ? <ReadyActions round={readyInBacklog} task={task} /> : null}
      {closed.length > 0 ? (
        <div className="flex flex-col gap-2">
          <h3 className="text-caption-medium text-text-secondary">Previous rounds</h3>
          {closed.map((r) => (
            <ClosedRound key={r.id} round={r} answers={answers} />
          ))}
        </div>
      ) : backlog && !open && !rounds.isPending && !rounds.error ? (
        <p className="text-body-md text-text-muted">The analyst has not reviewed this task yet.</p>
      ) : null}
    </CollapsibleSection>
  );
}
