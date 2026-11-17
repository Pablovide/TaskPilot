"use client";

import { useRef, type KeyboardEvent } from "react";
import { Tab } from "@/components/ui";

export interface TabSpec {
  id: string;
  label: string;
  /** Disabled tabs stay focusable (Tab and arrow keys reach them, so `describedBy` is announced) but are never selected. */
  disabled?: boolean;
  description?: string;
}

/** Keyboard-operable tablist (WAI-ARIA tabs, manual activation off: arrows move and select). Panels use `id={`${idPrefix}-panel-${id}`}`. */
export function TabBar({
  tabs,
  selected,
  onSelect,
  idPrefix,
  label,
}: {
  tabs: readonly TabSpec[];
  selected: string;
  onSelect: (id: string) => void;
  idPrefix: string;
  label: string;
}) {
  const refs = useRef<(HTMLButtonElement | null)[]>([]);
  // Review 1 #6: arrows move focus over every tab; only an enabled tab is selected when focus lands on it.
  function onKeyDown(event: KeyboardEvent, index: number) {
    const count = tabs.length;
    let next: number | undefined;
    if (event.key === "ArrowRight") next = (index + 1) % count;
    else if (event.key === "ArrowLeft") next = (index - 1 + count) % count;
    else if (event.key === "Home") next = 0;
    else if (event.key === "End") next = count - 1;
    if (next === undefined) return;
    event.preventDefault();
    if (!tabs[next].disabled) onSelect(tabs[next].id);
    refs.current[next]?.focus();
  }

  return (
    <div role="tablist" aria-label={label} className="flex gap-6 border-b border-border-default">
      {tabs.map((t, i) => (
        <span key={t.id} className="contents">
          <Tab
            ref={(el) => {
              refs.current[i] = el;
            }}
            id={`${idPrefix}-tab-${t.id}`}
            selected={selected === t.id}
            tabIndex={selected === t.id || t.disabled ? 0 : -1}
            aria-controls={selected === t.id ? `${idPrefix}-panel-${t.id}` : undefined}
            aria-disabled={t.disabled || undefined}
            aria-describedby={t.description ? `${idPrefix}-desc-${t.id}` : undefined}
            className={t.disabled ? "cursor-not-allowed text-text-disabled tp-hover:text-text-disabled" : undefined}
            onClick={() => {
              if (!t.disabled) onSelect(t.id);
            }}
            onKeyDown={(e) => onKeyDown(e, i)}
          >
            {t.label}
          </Tab>
          {t.description ? (
            <span id={`${idPrefix}-desc-${t.id}`} className="sr-only">
              {t.description}
            </span>
          ) : null}
        </span>
      ))}
    </div>
  );
}
