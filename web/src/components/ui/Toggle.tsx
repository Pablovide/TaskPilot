"use client";

import { forwardRef, useState, type ButtonHTMLAttributes } from "react";
import { cx } from "./cx";

export interface ToggleProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, "onChange" | "role"> {
  checked?: boolean;
  defaultChecked?: boolean;
  onCheckedChange?: (checked: boolean) => void;
}

/** 36x20 switch. Needs an accessible name (aria-label / aria-labelledby). */
export const Toggle = forwardRef<HTMLButtonElement, ToggleProps>(function Toggle(
  { checked, defaultChecked = false, onCheckedChange, disabled, className, ...props },
  ref,
) {
  const [inner, setInner] = useState(defaultChecked);
  const on = checked ?? inner;
  return (
    <button
      ref={ref}
      type="button"
      role="switch"
      aria-checked={on}
      disabled={disabled}
      onClick={() => {
        setInner(!on);
        onCheckedChange?.(!on);
      }}
      className={cx(
        "relative inline-flex h-5 w-9 shrink-0 items-center rounded-full focus-ring disabled:cursor-not-allowed",
        on ? "bg-bg-brand" : "bg-bg-muted",
        disabled && "opacity-50",
        className,
      )}
      {...props}
    >
      <span
        aria-hidden="true"
        className={cx(
          "block size-4 rounded-full bg-bg-surface shadow-sm transition-transform",
          on ? "translate-x-4.5" : "translate-x-0.5",
        )}
      />
    </button>
  );
});
