"use client";

import { useId, useMemo, useState, type KeyboardEvent } from "react";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Select } from "@/components/common/Select";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { Badge, Button, cx } from "@/components/ui";
import { useAddLink } from "@/lib/api/taskMutations";
import { useProjectBoard } from "@/lib/api/tasks";
import type { LinkType, TaskCard, TaskWithEtag } from "@/lib/api/types";
import { OUTGOING_LABEL, STATUS_TONE, linkTypeWords } from "./shared";
import { useWriteFeedback } from "./useWriteFeedback";

const MAX_OPTIONS = 50;
// Relates to first: it is the default (the contract's default too).
const SELECT_ORDER: readonly LinkType[] = ["RelatesTo", "Blocks", "DependsOn"];

export interface LinkTaskDialogProps {
  task: TaskWithEtag;
  open: boolean;
  onClose: () => void;
}

/** Pure filter: same-project cards by key or title, the task itself and the already-linked targets of this link type excluded. */
export function linkCandidates(cards: TaskCard[], task: TaskWithEtag, linkType: LinkType, query: string): TaskCard[] {
  const taken = new Set(task.links.filter((l) => l.linkType === linkType).map((l) => l.targetTaskId));
  const q = query.trim().toLowerCase();
  return cards.filter(
    (c) => c.id !== task.id && !taken.has(c.id) && (q === "" || c.key.toLowerCase().includes(q) || c.title.toLowerCase().includes(q)),
  );
}

function LinkTaskForm({ task, onClose }: Pick<LinkTaskDialogProps, "task" | "onClose">) {
  const board = useProjectBoard(task.projectId);
  const add = useAddLink(task.projectId);
  const status = useStatusMessage();
  const fail = useWriteFeedback();
  const listId = useId();
  const [query, setQuery] = useState("");
  const [linkType, setLinkType] = useState<LinkType>("RelatesTo");
  const [selected, setSelected] = useState<TaskCard | null>(null);
  const [active, setActive] = useState(0);
  const [error, setError] = useState<string | undefined>();

  const cards = useMemo(() => board.data?.columns.flatMap((c) => c.tasks) ?? [], [board.data]);
  const matches = useMemo(() => linkCandidates(cards, task, linkType, query), [cards, task, linkType, query]);
  const shown = matches.slice(0, MAX_OPTIONS);
  const activeIndex = Math.min(active, Math.max(shown.length - 1, 0));
  const optionId = (card: TaskCard) => `${listId}-${card.id}`;
  // The selection is dropped when the chosen type already links to it (the type select changed) or the search no longer lists it.
  const effective = selected && matches.some((m) => m.id === selected.id) ? selected : null;

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      if (shown.length === 0) return;
      setActive((activeIndex + (e.key === "ArrowDown" ? 1 : -1) + shown.length) % shown.length);
    } else if (e.key === "Home" || e.key === "End") {
      if (shown.length === 0) return;
      e.preventDefault();
      setActive(e.key === "Home" ? 0 : shown.length - 1);
    } else if (e.key === "Enter") {
      e.preventDefault(); // Enter picks the active option; it never submits the form (the Add button does)
      const card = shown[activeIndex];
      if (card) setSelected(card);
    } else if (e.key === "Escape" && query !== "") {
      e.preventDefault(); // first Escape clears the search, the next one closes the dialog
      setQuery("");
    }
  }

  async function submit() {
    if (!effective) return;
    setError(undefined);
    try {
      await add.mutateAsync({ taskId: task.id, targetTaskId: effective.id, linkType });
      status.show(`Linked ${effective.key} (${linkTypeWords(linkType)})`, { tone: "success" });
      onClose();
    } catch (err) {
      setError(fail(err).message);
    }
  }

  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        void submit();
      }}
    >
      <div className="flex flex-col gap-1">
        <label htmlFor={`${listId}-search`} className="text-caption-medium text-text-secondary">
          Search tasks
        </label>
        <input
          id={`${listId}-search`}
          role="combobox"
          aria-expanded="true"
          aria-controls={listId}
          aria-autocomplete="list"
          aria-activedescendant={shown[activeIndex] ? optionId(shown[activeIndex]) : undefined}
          autoComplete="off"
          autoFocus
          placeholder="Key or title"
          value={query}
          onChange={(e) => {
            setQuery(e.target.value);
            setActive(0);
          }}
          onKeyDown={onKeyDown}
          className="focus:border-border-focus focus-ring h-10 w-full rounded-md border border-border-strong bg-bg-surface px-3 text-body-md text-text-primary placeholder:text-text-muted"
        />
      </div>
      {board.isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading tasks…
        </p>
      ) : board.error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load the project tasks.</span>
          <Button variant="secondary" onClick={() => void board.refetch()}>
            Retry
          </Button>
        </div>
      ) : (
        <>
          <ul
            id={listId}
            role="listbox"
            aria-label="Matching tasks"
            className="flex max-h-60 flex-col overflow-y-auto rounded-md border border-border-default bg-bg-surface"
          >
            {shown.map((card, i) => (
              <li
                key={card.id}
                id={optionId(card)}
                role="option"
                aria-selected={effective?.id === card.id}
                onClick={() => {
                  setSelected(card);
                  setActive(i);
                }}
                className={cx(
                  "flex cursor-pointer items-center gap-2 px-3 py-2 text-body-md text-text-primary",
                  i === activeIndex && "bg-bg-subtle",
                  effective?.id === card.id && "bg-bg-brand-subtle",
                )}
              >
                <span className="font-mono text-mono-sm text-text-muted">{card.key}</span>
                <span className="min-w-0 flex-1 truncate">{card.title}</span>
                <Badge tone={STATUS_TONE[card.status]}>{card.status}</Badge>
              </li>
            ))}
          </ul>
          {shown.length === 0 ? <p className="text-body-md text-text-muted">No matching tasks</p> : null}
          {matches.length > shown.length ? (
            <p className="text-caption text-text-muted">
              Showing the first {MAX_OPTIONS} of {matches.length}. Type to narrow the list.
            </p>
          ) : null}
        </>
      )}
      {/* Review 1 R1-06: the search comes first so the native dialog's first-focus rule lands on it (typing starts the search). */}
      <Select label="Link type" value={linkType} onChange={(e) => setLinkType(e.target.value as LinkType)}>
        {SELECT_ORDER.map((t) => (
          <option key={t} value={t}>
            {OUTGOING_LABEL[t]}
          </option>
        ))}
      </Select>
      <p aria-live="polite" className="text-body-md text-text-secondary">
        {effective ? `Selected: ${effective.key} ${effective.title}` : "No task selected"}
      </p>
      <FormMessage message={error} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={!effective || add.isPending}>
          {add.isPending ? "Working…" : "Add link"}
        </Button>
      </DialogActions>
    </form>
  );
}

/** "+ Link task" dialog (A7): link type select (Relates to first and default), keyboard-operable search listbox, Add. */
export function LinkTaskDialog({ task, open, onClose }: LinkTaskDialogProps) {
  return (
    <Dialog open={open} onClose={onClose} title="Link a task" description="Search the tasks of this project by key or title.">
      <LinkTaskForm task={task} onClose={onClose} />
    </Dialog>
  );
}
