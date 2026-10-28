import { forwardRef, useId, type InputHTMLAttributes } from "react";
import { cx } from "./cx";

export interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  label: string;
  /** Helper text under the field. */
  hint?: string;
  /** Error message; replaces the hint and marks the field invalid. */
  error?: string;
}

export const Input = forwardRef<HTMLInputElement, InputProps>(function Input(
  { label, hint, error, id, className, ...props },
  ref,
) {
  const generated = useId();
  const inputId = id ?? generated;
  const messageId = `${inputId}-message`;
  const message = error ?? hint;
  return (
    <div className={cx("flex w-80 max-w-full flex-col gap-1", className)}>
      <label htmlFor={inputId} className="text-caption-medium text-text-secondary">
        {label}
      </label>
      <input
        ref={ref}
        id={inputId}
        aria-invalid={error ? true : undefined}
        aria-describedby={message ? messageId : undefined}
        className={cx(
          "h-10 w-full rounded-md border bg-bg-surface px-3 text-body-md text-text-primary placeholder:text-text-muted",
          "focus:border-border-focus focus-ring",
          error ? "border-bg-danger" : "border-border-strong",
          "disabled:cursor-not-allowed disabled:border-border-default disabled:bg-bg-subtle disabled:text-text-disabled",
        )}
        {...props}
      />
      {message ? (
        <p id={messageId} className={cx("text-caption", error ? "text-text-danger" : "text-text-muted")}>
          {message}
        </p>
      ) : null}
    </div>
  );
});
