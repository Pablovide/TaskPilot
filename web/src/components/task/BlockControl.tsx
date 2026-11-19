"use client";

import { useRef, useState } from "react";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button } from "@/components/ui";
import type { WriteError } from "@/lib/api/problem";
import { useBlockTask, useUnblockTask } from "@/lib/api/taskMutations";
import type { TaskWithEtag } from "@/lib/api/types";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

function BlockForm({ task, onClose }: { task: TaskWithEtag; onClose: () => void }) {
  const block = useBlockTask(task.projectId);
  const fail = useWriteFeedback();
  const [reason, setReason] = useState("");
  const [error, setError] = useState<WriteError | null>(null);
  const empty = reason.trim() === "";
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (empty) return;
        block.mutate(
          { taskId: task.id, etag: task.etag, reason: reason.trim() },
          { onSuccess: onClose, onError: (err) => setError(fail(err)) },
        );
      }}
    >
      <Textarea
        label="Reason"
        hint="Say what is in the way. The reason is shown on the task."
        value={reason}
        autoFocus
        onChange={(e) => setReason(e.target.value)}
        error={error?.fieldErrors.reason}
      />
      <FormMessage message={error && !error.fieldErrors.reason ? error.message : undefined} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={empty || block.isPending}>
          {block.isPending ? "Working…" : "Flag as blocked"}
        </Button>
      </DialogActions>
    </form>
  );
}

/** F7: "Flag as blocked" (dialog with a mandatory reason, BlockTask) or, on a blocked task, "Clear block" (UnblockTask). */
// DECISION (lead, review 1 #1): one button element that switches between "Flag as blocked" and "Clear block", with the dialog
// outside the branch. Two branches unmounted the dialog when the block landed in the cache (its onSuccess was dropped, so `open`
// stayed true and the dialog reappeared after "Clear block") and dropped focus to <body>. Now the dialog closes through BlockForm's
// onSuccess and returns focus to the same button, which reads "Clear block"; after clearing, focus stays on it ("Flag as blocked").
export function BlockControl({ task }: { task: TaskWithEtag }) {
  const [open, setOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const unblock = useUnblockTask(task.projectId);
  const fail = useWriteFeedback();
  const [error, setError] = useState<string | undefined>();
  const blocked = task.blocked !== null;

  return (
    <div className="flex flex-col gap-2">
      <Button
        ref={opener}
        variant="secondary"
        disabled={blocked && unblock.isPending}
        onClick={() => {
          setError(undefined);
          if (!blocked) {
            setOpen(true);
            return;
          }
          unblock.mutate({ taskId: task.id, etag: task.etag }, { onError: (err) => setError(fail(err).message) });
        }}
      >
        {!blocked ? "Flag as blocked" : unblock.isPending ? "Working…" : "Clear block"}
      </Button>
      <FormMessage message={error} />
      <Dialog
        open={open}
        onClose={() => setOpen(false)}
        title={`Flag ${task.key} as blocked`}
        description="A blocked task cannot move forward until the block is cleared."
        returnFocusRef={opener}
      >
        <BlockForm task={task} onClose={() => setOpen(false)} />
      </Dialog>
    </div>
  );
}
