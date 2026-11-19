"use client";

import { useId, useMemo, useState, type KeyboardEvent } from "react";
import { Avatar, Button, cx } from "@/components/ui";
import { useProjectMembers } from "@/lib/api/tasks";
import type { ProjectMember } from "@/lib/api/types";
import { initialsOf } from "@/lib/auth/AuthProvider";

export const AGENT_LATER_NOTE = "Available in a later iteration";

export interface AssigneePickerProps {
  projectId: string;
  /** Selected member's user id; null = none. */
  value: string | null;
  onChange: (member: ProjectMember) => void;
  /** Leaves this user out of the list (reassign: the current assignee). */
  excludeUserId?: string | null;
  /** Visible label of the search field; defaults to "Assignee". */
  label?: string;
  disabled?: boolean;
  className?: string;
}

/**
 * Searchable list of the ACTIVE members of a project (F6) with Avatar and name, plus the AI Agent as a visible but disabled option.
 * Combobox pattern: focus stays in the search field, ArrowUp/ArrowDown/Home/End move the highlight, Enter selects, click selects.
 */
export function AssigneePicker({ projectId, value, onChange, excludeUserId, label = "Assignee", disabled, className }: AssigneePickerProps) {
  const members = useProjectMembers(projectId);
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);
  const base = useId();
  const listId = `${base}-list`;
  const optionId = (id: string) => `${base}-opt-${id}`;

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    return (members.data ?? []).filter((m) => m.id !== excludeUserId && (!q || m.displayName.toLowerCase().includes(q)));
  }, [members.data, excludeUserId, query]);

  const activeIndex = Math.min(active, Math.max(filtered.length - 1, 0));
  const activeMember = filtered[activeIndex];
  // The agent row is shown while the search could match it ("AI Agent").
  const showAgent = !query.trim() || "ai agent".includes(query.trim().toLowerCase());

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (filtered.length === 0) return;
    const last = filtered.length - 1;
    const next =
      event.key === "ArrowDown" ? Math.min(activeIndex + 1, last)
      : event.key === "ArrowUp" ? Math.max(activeIndex - 1, 0)
      : event.key === "Home" ? 0
      : event.key === "End" ? last
      : null;
    if (next !== null) {
      event.preventDefault();
      setActive(next);
    } else if (event.key === "Enter" && activeMember) {
      event.preventDefault(); // do not submit a surrounding form
      onChange(activeMember);
    }
  }

  return (
    <div className={cx("flex w-full flex-col gap-2", className)}>
      <label htmlFor={`${base}-search`} className="text-caption-medium text-text-secondary">
        {label}
      </label>
      <input
        id={`${base}-search`}
        type="search"
        role="combobox"
        aria-expanded="true"
        aria-controls={listId}
        aria-autocomplete="list"
        aria-activedescendant={activeMember ? optionId(activeMember.id) : undefined}
        placeholder="Search members…"
        autoComplete="off"
        disabled={disabled}
        value={query}
        onChange={(e) => {
          setQuery(e.target.value);
          setActive(0);
        }}
        onKeyDown={onKeyDown}
        className={cx(
          "h-10 w-full rounded-md border border-border-strong bg-bg-surface px-3 text-body-md text-text-primary placeholder:text-text-muted",
          "focus:border-border-focus focus-ring",
          "disabled:cursor-not-allowed disabled:border-border-default disabled:bg-bg-subtle disabled:text-text-disabled",
        )}
      />
      {members.isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading members…
        </p>
      ) : members.isError ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load the project members.</span>
          <Button variant="secondary" onClick={() => void members.refetch()}>
            Retry
          </Button>
        </div>
      ) : (
        <ul
          id={listId}
          role="listbox"
          aria-label={`${label} candidates`}
          className="flex max-h-60 flex-col overflow-y-auto rounded-md border border-border-default bg-bg-surface"
        >
          {filtered.map((member, i) => {
            const selected = member.id === value;
            return (
              <li
                key={member.id}
                id={optionId(member.id)}
                role="option"
                aria-selected={selected}
                aria-disabled={disabled ? true : undefined}
                onMouseDown={(e) => e.preventDefault()} // keep focus in the search field
                onClick={() => !disabled && onChange(member)}
                onMouseEnter={() => setActive(i)}
                className={cx(
                  "flex cursor-pointer items-center gap-3 px-3 py-2 text-body-md text-text-primary",
                  i === activeIndex && "bg-bg-subtle",
                  selected && "bg-bg-brand-subtle text-text-brand",
                  disabled && "cursor-not-allowed text-text-disabled",
                )}
              >
                <Avatar size="md" initials={initialsOf(member.displayName)} label={member.displayName} />
                <span className="min-w-0 flex-1 truncate">{member.displayName}</span>
                {selected ? <span className="text-caption-medium">Selected</span> : null}
              </li>
            );
          })}
          {filtered.length === 0 ? (
            <li role="presentation" className="px-3 py-2 text-body-md text-text-muted">
              No members match
            </li>
          ) : null}
          {showAgent ? (
            <li
              role="option"
              aria-selected={false}
              aria-disabled="true"
              className="flex cursor-not-allowed items-center gap-3 border-t border-border-default px-3 py-2 text-body-md text-text-disabled"
            >
              <Avatar kind="agent" size="md" />
              <span className="min-w-0 flex-1">
                <span className="block truncate">AI Agent</span>
                <span className="block text-caption">{AGENT_LATER_NOTE}</span>
              </span>
            </li>
          ) : null}
        </ul>
      )}
    </div>
  );
}
