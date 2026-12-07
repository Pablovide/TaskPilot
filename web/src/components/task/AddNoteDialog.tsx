"use client";

import { useId, useState, type RefObject } from "react";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, cx } from "@/components/ui";
import { useAddTaskSummary } from "@/lib/api/agents";
import { SUMMARY_BODY_MAX } from "@/lib/api/pipeline";
import type { WriteError } from "@/lib/api/problem";
import type { SummaryOutcome, TaskWithEtag } from "@/lib/api/types";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

const OUTCOMES: readonly SummaryOutcome[] = ["Completed", "Partial", "Failed"];

function NoteForm({ task, onClose }: { task: TaskWithEtag; onClose: () => void }) {
  const add = useAddTaskSummary(task.id);
  const fail = useWriteFeedback();
  const [body, setBody] = useState("");
  const [outcome, setOutcome] = useState<SummaryOutcome | null>(null);
  const [error, setError] = useState<WriteError | null>(null);
  const legendId = useId();
  const ready = body.trim() !== "" && outcome !== null;
  const fields = error?.fieldErrors ?? {};
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (!ready || add.isPending) return;
        setError(null);
        add.mutate({ body: body.trim(), outcome }, { onSuccess: onClose, onError: (err) => setError(fail(err)) });
      }}
    >
      <Textarea
        label="Note"
        hint="Required. Where the work stands, what was decided, what is left."
        rows={5}
        value={body}
        maxLength={SUMMARY_BODY_MAX}
        onChange={(e) => setBody(e.target.value)}
        error={fields.body}
      />
      <fieldset aria-labelledby={legendId} className="flex flex-col gap-2">
        <legend id={legendId} className="text-caption-medium text-text-secondary">
          Outcome (required)
        </legend>
        <div className="flex flex-wrap gap-2">
          {OUTCOMES.map((o) => (
            <label
              key={o}
              className={cx(
                "flex cursor-pointer items-center gap-2 rounded-md border px-3 py-1.5 text-body-md has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-border-focus",
                outcome === o ? "border-border-focus bg-bg-brand-subtle text-text-primary" : "border-border-strong text-text-secondary",
              )}
            >
              <input type="radio" name="summary-outcome" value={o} checked={outcome === o} onChange={() => setOutcome(o)} />
              {o}
            </label>
          ))}
        </div>
        {fields.outcome ? <p className="text-caption text-text-danger">{fields.outcome}</p> : null}
      </fieldset>
      <FormMessage message={error && !fields.body && !fields.outcome ? error.message : undefined} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={!ready || add.isPending}>
          {add.isPending ? "Saving…" : "Add note"}
        </Button>
      </DialogActions>
    </form>
  );
}

/** "Add note" (P10): AddTaskSummary with the caller as author; append-only, no If-Match. */
export function AddNoteDialog({
  task,
  open,
  onClose,
  returnFocusRef,
}: {
  task: TaskWithEtag;
  open: boolean;
  onClose: () => void;
  returnFocusRef?: RefObject<HTMLElement | null>;
}) {
  return (
    <Dialog
      open={open}
      onClose={onClose}
      title={`Add a note to ${task.key}`}
      description="The note becomes part of the task memory that people and the agent read."
      returnFocusRef={returnFocusRef}
    >
      <NoteForm task={task} onClose={onClose} />
    </Dialog>
  );
}
