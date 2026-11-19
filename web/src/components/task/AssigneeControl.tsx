"use client";

import { useRef, useState, type ReactNode } from "react";
import { AssigneePicker } from "@/components/common/AssigneePicker";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, Input } from "@/components/ui";
import type { WriteError } from "@/lib/api/problem";
import { useAssignTask } from "@/lib/api/taskMutations";
import type { ProjectMember, TaskWithEtag } from "@/lib/api/types";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

/** F6 suggestion `tp-<number>-<slug-of-title>`. */
export function suggestBranch(task: Pick<TaskWithEtag, "number" | "title">) {
  const slug = task.title
    .toLowerCase()
    .normalize("NFKD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 40)
    .replace(/-+$/, "");
  return slug ? `tp-${task.number}-${slug}` : `tp-${task.number}`;
}

function AssignForm({ task, onClose }: { task: TaskWithEtag; onClose: () => void }) {
  const assign = useAssignTask(task.projectId);
  const fail = useWriteFeedback();
  const [member, setMember] = useState<ProjectMember | null>(null);
  const [error, setError] = useState<WriteError | null>(null);
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (!member) return;
        assign.mutate(
          { taskId: task.id, etag: task.etag, body: { assignee: { kind: "Human", userId: member.id } } },
          { onSuccess: onClose, onError: (err) => setError(fail(err)) },
        );
      }}
    >
      <AssigneePicker projectId={task.projectId} value={member?.id ?? null} onChange={setMember} />
      <FormMessage message={error?.message} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={!member || assign.isPending}>
          {assign.isPending ? "Working…" : "Assign"}
        </Button>
      </DialogActions>
    </form>
  );
}

function ReassignForm({ task, currentUserId, onClose }: { task: TaskWithEtag; currentUserId: string | null; onClose: () => void }) {
  const assign = useAssignTask(task.projectId);
  const fail = useWriteFeedback();
  const [member, setMember] = useState<ProjectMember | null>(null);
  const [branch, setBranch] = useState(task.workingBranch ?? suggestBranch(task));
  const [note, setNote] = useState("");
  const [error, setError] = useState<WriteError | null>(null);
  const ready = member !== null && branch.trim() !== "" && note.trim() !== "";
  const fields = error?.fieldErrors ?? {};
  const formLevel = error && !fields.assignee && !fields.workingBranch && !fields.contextNote ? error.message : undefined;
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (!member || !ready) return;
        assign.mutate(
          {
            taskId: task.id,
            etag: task.etag,
            body: {
              assignee: { kind: "Human", userId: member.id },
              workingBranch: branch.trim(),
              contextNote: note.trim(),
            },
          },
          { onSuccess: onClose, onError: (err) => setError(fail(err)) },
        );
      }}
    >
      <AssigneePicker projectId={task.projectId} value={member?.id ?? null} onChange={setMember} excludeUserId={currentUserId} />
      {fields.assignee ? <p className="text-caption text-text-danger">{fields.assignee}</p> : null}
      <Input
        label="Working branch"
        value={branch}
        maxLength={255}
        onChange={(e) => setBranch(e.target.value)}
        error={fields.workingBranch}
        className="w-full"
      />
      <Textarea
        label="Context note"
        hint="Required. Tell the next assignee where the work stands."
        value={note}
        maxLength={4000}
        onChange={(e) => setNote(e.target.value)}
        error={fields.contextNote}
      />
      <FormMessage message={formLevel} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={!ready || assign.isPending}>
          {assign.isPending ? "Working…" : "Reassign"}
        </Button>
      </DialogActions>
    </form>
  );
}

/**
 * F6 / C10 assignee area: current assignee plus one action button.
 * Unassigned -> "Assign" (picker only); human -> "Reassign" (picker without the current assignee, working branch, context note);
 * agent -> "Reassign" disabled with the later-iteration note (the backend answers 501).
 */
export function AssigneeControl({ task, person, laterNoteId }: { task: TaskWithEtag; person: ReactNode; laterNoteId: string }) {
  const [open, setOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const assignee = task.assignee;
  const isAgent = assignee?.kind === "Agent";
  return (
    <>
      <div className="flex items-center justify-between gap-2">
        {person}
        <Button
          ref={opener}
          variant="secondary"
          disabled={isAgent}
          aria-describedby={isAgent ? laterNoteId : undefined}
          onClick={() => setOpen(true)}
        >
          {assignee ? "Reassign" : "Assign"}
        </Button>
      </div>
      <Dialog
        open={open}
        onClose={() => setOpen(false)}
        title={assignee ? `Reassign ${task.key}` : `Assign ${task.key}`}
        description={assignee ? "Hand this task to another project member." : "Choose the project member who takes this task."}
        returnFocusRef={opener}
      >
        {assignee ? (
          <ReassignForm task={task} currentUserId={assignee.userId} onClose={() => setOpen(false)} />
        ) : (
          <AssignForm task={task} onClose={() => setOpen(false)} />
        )}
      </Dialog>
    </>
  );
}
