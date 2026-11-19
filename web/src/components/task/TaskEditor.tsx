"use client";

import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, Input } from "@/components/ui";
import { useUpdateTask } from "@/lib/api/taskMutations";
import type { WriteError } from "@/lib/api/problem";
import type { TaskWithEtag, UpdateTaskRequest } from "@/lib/api/types";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

export const EDIT_FORM_ID = "task-edit-form";
const TITLE_MAX = 200;

/**
 * In-place edit of title and description (F7). One draft for both fields; Save sends a JSON merge patch with only the changed
 * fields and `If-Match` = the task's ETag. On 412 the hook refetches the task, the drafts stay as typed and the F8 sentence is
 * shown; Save again then uses the new ETag (`task.etag` changes with the refetch).
 */
export function useTaskEdit(task: TaskWithEtag) {
  const update = useUpdateTask(task.projectId);
  const fail = useWriteFeedback();
  const [editing, setEditing] = useState(false);
  const [title, setTitle] = useState(task.title);
  const [description, setDescription] = useState(task.description);
  const [error, setError] = useState<WriteError | null>(null);
  const [titleHint, setTitleHint] = useState<string | undefined>();
  const [editButton, setEditButton] = useState<HTMLButtonElement | null>(null);
  const refocus = useRef(false);

  // Escape / Cancel / Save: the Edit button comes back after the form unmounts, then takes focus.
  // Review 1 #8: the first run can still hold the unmounted button; keep trying until the new one is in the document.
  useEffect(() => {
    if (!editing && refocus.current && editButton?.isConnected) {
      refocus.current = false;
      editButton.focus();
    }
  }, [editing, editButton]);

  // DECISION (lead, WS3 stale-untouched-field): `base` = the values the edit started from. A field the user did not touch follows
  // the server when the task is refetched (after a 412 or another member's change), and only touched fields are sent, so a second
  // Save never writes back a stale copy of the other field. Rejected: sending every field that differs from the refetched task
  // (it silently reverted the other person's change).
  const base = useRef({ title: task.title, description: task.description });
  useEffect(() => {
    if (!editing) return;
    if (title === base.current.title && task.title !== base.current.title) setTitle(task.title);
    if (description === base.current.description && task.description !== base.current.description) setDescription(task.description);
    base.current = {
      title: title === base.current.title ? task.title : base.current.title,
      description: description === base.current.description ? task.description : base.current.description,
    };
    // Only a server-side change of the task re-bases the draft; typing does not.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [task.title, task.description, editing]);

  function start() {
    base.current = { title: task.title, description: task.description };
    setTitle(task.title);
    setDescription(task.description);
    setError(null);
    setTitleHint(undefined);
    setEditing(true);
  }

  function close() {
    refocus.current = true;
    setEditing(false);
  }

  function save() {
    const trimmed = title.trim();
    if (trimmed.length < 1 || trimmed.length > TITLE_MAX) {
      setTitleHint(`Title must be 1 to ${TITLE_MAX} characters.`);
      return;
    }
    setTitleHint(undefined);
    const patch: UpdateTaskRequest = {};
    if (title !== base.current.title && trimmed !== task.title) patch.title = trimmed;
    if (description !== base.current.description && description !== task.description) {
      patch.description = description.trim() === "" ? null : description;
    }
    if (Object.keys(patch).length === 0) {
      close();
      return;
    }
    update.mutate(
      { taskId: task.id, etag: task.etag, patch },
      {
        onSuccess: close,
        onError: (err) => setError(fail(err)),
      },
    );
  }

  return {
    editing,
    pending: update.isPending,
    title,
    setTitle,
    description,
    setDescription,
    error,
    titleError: titleHint ?? error?.fieldErrors.title,
    descriptionError: error?.fieldErrors.description,
    setEditButton,
    start,
    cancel: close,
    save,
  };
}

export type TaskEdit = ReturnType<typeof useTaskEdit>;

const onEscape = (cancel: () => void) => (e: KeyboardEvent) => {
  if (e.key === "Escape") {
    e.preventDefault();
    cancel();
  }
};

/** The h1 or, while editing, the title field (belongs to the form `EDIT_FORM_ID` through the `form` attribute). */
export function TaskTitleField({ edit, task }: { edit: TaskEdit; task: TaskWithEtag }) {
  if (!edit.editing) return <h1 className="text-heading-xl text-text-primary">{task.title}</h1>;
  return (
    <Input
      label="Title"
      form={EDIT_FORM_ID}
      value={edit.title}
      maxLength={TITLE_MAX}
      autoFocus
      onChange={(e) => edit.setTitle(e.target.value)}
      onKeyDown={onEscape(edit.cancel)}
      error={edit.titleError}
      className="w-full max-w-xl"
    />
  );
}

/** Description paragraph + Edit button, or the edit form (description field, form message, Save / Cancel). */
export function DescriptionEditor({ edit, task }: { edit: TaskEdit; task: TaskWithEtag }) {
  if (!edit.editing) {
    return (
      <div className="flex items-start justify-between gap-4">
        {task.description ? (
          <p className="whitespace-pre-wrap text-body-md text-text-primary">{task.description}</p>
        ) : (
          <p className="text-body-md text-text-muted">No description</p>
        )}
        <Button ref={(node) => edit.setEditButton(node)} variant="ghost" onClick={edit.start}>
          Edit
        </Button>
      </div>
    );
  }
  const formLevel = edit.error && !edit.error.fieldErrors.title && !edit.error.fieldErrors.description ? edit.error.message : undefined;
  return (
    <form
      id={EDIT_FORM_ID}
      className="flex flex-col gap-3"
      onSubmit={(e) => {
        e.preventDefault();
        edit.save();
      }}
      onKeyDown={onEscape(edit.cancel)}
    >
      <Textarea
        label="Description"
        rows={8}
        value={edit.description}
        onChange={(e) => edit.setDescription(e.target.value)}
        error={edit.descriptionError}
      />
      <FormMessage message={formLevel} />
      <div className="flex justify-end gap-2">
        <Button variant="secondary" onClick={edit.cancel}>
          Cancel
        </Button>
        <Button type="submit" disabled={edit.pending}>
          {edit.pending ? "Saving…" : "Save"}
        </Button>
      </div>
    </form>
  );
}
