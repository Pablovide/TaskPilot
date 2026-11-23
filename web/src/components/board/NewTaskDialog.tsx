"use client";

import { useId, useState } from "react";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, Input, cx } from "@/components/ui";
import { describeWriteError } from "@/lib/api/problem";
import { useCreateTask } from "@/lib/api/taskMutations";
import type { TaskWithEtag } from "@/lib/api/types";

export interface NewTaskDialogProps {
  projectId: string;
  open: boolean;
  onClose: () => void;
  onCreated: (task: TaskWithEtag) => void;
}

const TITLE_MAX = 200;

/** F9: title (required, 1-200) and description (optional). Errors stay inline and the dialog stays open. */
export function NewTaskDialog({ projectId, open, onClose, onCreated }: NewTaskDialogProps) {
  return (
    <Dialog open={open} onClose={onClose} title="New task" description="The task is added to the end of Backlog.">
      <NewTaskForm projectId={projectId} onClose={onClose} onCreated={onCreated} />
    </Dialog>
  );
}

interface FormErrors {
  title?: string;
  description?: string;
  form?: string;
}

function NewTaskForm({ projectId, onClose, onCreated }: Omit<NewTaskDialogProps, "open">) {
  const create = useCreateTask(projectId);
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [errors, setErrors] = useState<FormErrors>({});
  const descriptionId = useId();

  function submit() {
    const trimmed = title.trim();
    if (!trimmed) return setErrors({ title: "Enter a title." });
    if (trimmed.length > TITLE_MAX) return setErrors({ title: `The title can have at most ${TITLE_MAX} characters.` });
    setErrors({});
    create.mutate(
      { title: trimmed, ...(description.trim() ? { description: description.trim() } : {}) },
      {
        onSuccess: (task) => {
          onClose();
          onCreated(task);
        },
        onError: (err) => {
          const failure = describeWriteError(err);
          const { title: titleError, description: descriptionError } = failure.fieldErrors;
          setErrors({
            title: titleError,
            description: descriptionError,
            form: titleError || descriptionError ? undefined : failure.message,
          });
        },
      },
    );
  }

  return (
    <form
      noValidate
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        submit();
      }}
    >
      <FormMessage message={errors.form} />
      <Input
        label="Title"
        className="w-full"
        required
        maxLength={TITLE_MAX}
        value={title}
        onChange={(e) => setTitle(e.target.value)}
        error={errors.title}
        autoFocus
      />
      <div className="flex flex-col gap-1">
        <label htmlFor={descriptionId} className="text-caption-medium text-text-secondary">
          Description (optional)
        </label>
        <textarea
          id={descriptionId}
          rows={4}
          value={description}
          onChange={(e) => setDescription(e.target.value)}
          aria-invalid={errors.description ? true : undefined}
          aria-describedby={errors.description ? `${descriptionId}-error` : undefined}
          className={cx(
            "w-full rounded-md border bg-bg-surface px-3 py-2 text-body-md text-text-primary placeholder:text-text-muted",
            "focus:border-border-focus focus-ring",
            errors.description ? "border-bg-danger" : "border-border-strong",
          )}
        />
        {errors.description ? (
          <p id={`${descriptionId}-error`} className="text-caption text-text-danger">
            {errors.description}
          </p>
        ) : null}
      </div>
      <DialogActions>
        <Button variant="secondary" onClick={onClose} disabled={create.isPending}>
          Cancel
        </Button>
        <Button type="submit" disabled={create.isPending}>
          {create.isPending ? "Creating…" : "Create task"}
        </Button>
      </DialogActions>
    </form>
  );
}
