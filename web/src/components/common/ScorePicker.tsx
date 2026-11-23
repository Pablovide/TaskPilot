"use client";

import { useId } from "react";
import { cx } from "@/components/ui";
import type { TaskScore } from "@/lib/api/types";

/** The scores the server accepts (Common.ScoreInvalid otherwise). */
export const SCORES: readonly TaskScore[] = [1, 2, 3, 5, 8, 13];

export interface ScorePickerProps {
  /** Selected score; null = none (the default). */
  value: TaskScore | null;
  onChange: (score: TaskScore) => void;
  /** Group label; defaults to "Score". */
  label?: string;
  hint?: string;
  error?: string;
  disabled?: boolean;
  className?: string;
}

/**
 * Radio group of story points. Native radio inputs share one `name`, so the browser gives the WAI-ARIA behaviour: Tab enters the
 * group (on the selected score, or the first when none), arrow keys move and select, Space selects. Nothing is selected by default.
 */
export function ScorePicker({ value, onChange, label = "Score", hint, error, disabled, className }: ScorePickerProps) {
  const name = useId();
  const messageId = `${name}-message`;
  const message = error ?? hint;
  return (
    <fieldset
      disabled={disabled}
      aria-describedby={message ? messageId : undefined}
      className={cx("flex min-w-0 flex-col gap-2 border-0 p-0", className)}
    >
      <legend className="mb-1 text-caption-medium text-text-secondary">{label}</legend>
      <div className="flex flex-wrap gap-2">
        {SCORES.map((score) => (
          <label key={score} className="relative">
            <input
              type="radio"
              name={name}
              value={score}
              checked={value === score}
              onChange={() => onChange(score)}
              className="peer absolute inset-0 size-full cursor-pointer opacity-0 disabled:cursor-not-allowed"
            />
            <span
              className={cx(
                "inline-flex size-10 items-center justify-center rounded-md border text-body-md-medium",
                // Review 1 #5: hover only restyles an unchecked score; a checked one keeps the brand fill (darker on hover).
                "border-border-strong bg-bg-surface text-text-primary peer-hover:bg-bg-subtle",
                "peer-checked:border-bg-brand peer-checked:bg-bg-brand peer-checked:text-text-inverse peer-checked:peer-hover:bg-bg-brand-hover",
                "peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-border-focus",
                "peer-disabled:border-border-default peer-disabled:bg-bg-subtle peer-disabled:text-text-disabled",
              )}
            >
              {score}
            </span>
          </label>
        ))}
      </div>
      {message ? (
        <p id={messageId} className={cx("text-caption", error ? "text-text-danger" : "text-text-muted")}>
          {message}
        </p>
      ) : null}
    </fieldset>
  );
}
