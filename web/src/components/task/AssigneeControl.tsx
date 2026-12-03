"use client";

import { useId, useRef, useState, type ReactNode } from "react";
import { AssigneePicker } from "@/components/common/AssigneePicker";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, Input } from "@/components/ui";
import type { WriteError } from "@/lib/api/problem";
import { useBranchSuggestions } from "@/lib/api/repository";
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
  // G6: suggestions only. The field stays free text, because a working branch may not exist in the repository yet.
  const branches = useBranchSuggestions(task.projectId);
  const branchListId = useId();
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
        list={branches.length > 0 ? branchListId : undefined}
        autoComplete="off"
      />
      {branches.length > 0 ? (
        <datalist id={branchListId}>
          {branches.map((name) => (
            <option key={name} value={name} />
          ))}
        </datalist>
      ) : null}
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
  // DECISION (lead, WS3 assign-dialog-stays-open): the dialog's mode is fixed when it opens. Deriving it from the live task swapped
  // AssignForm for ReassignForm as soon as the assign response landed in the cache, which unmounted the form and dropped its
  // mutate-level onSuccess, so the dialog stayed open as "Reassign".
  const [mode, setMode] = useState<"assign" | "reassign" | null>(null);
  const open = mode !== null;
  const close = () => setMode(null);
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
          onClick={() => setMode(assignee ? "reassign" : "assign")}
        >
          {assignee ? "Reassign" : "Assign"}
        </Button>
      </div>
      <Dialog
        open={open}
        onClose={close}
        title={mode === "reassign" ? `Reassign ${task.key}` : `Assign ${task.key}`}
        description={
          mode === "reassign" ? "Hand this task to another project member." : "Choose the project member who takes this task."
        }
        returnFocusRef={opener}
      >
        {mode === "reassign" ? (
          <ReassignForm task={task} currentUserId={assignee?.userId ?? null} onClose={close} />
        ) : (
          <AssignForm task={task} onClose={close} />
        )}
      </Dialog>
    </>
  );
}
