import { forwardRef, useId, type TextareaHTMLAttributes } from "react";
import { cx } from "@/components/ui";

export interface TextareaProps extends TextareaHTMLAttributes<HTMLTextAreaElement> {
  label: string;
  hint?: string;
  /** Error message; replaces the hint and marks the field invalid. */
  error?: string;
}

/** Code-only multi-line field, styled like `ui/Input` (not in Figma). */
export const Textarea = forwardRef<HTMLTextAreaElement, TextareaProps>(function Textarea(
  { label, hint, error, id, className, rows = 4, ...props },
  ref,
) {
  const generated = useId();
  const fieldId = id ?? generated;
  const messageId = `${fieldId}-message`;
  const message = error ?? hint;
  return (
    <div className={cx("flex w-full flex-col gap-1", className)}>
      <label htmlFor={fieldId} className="text-caption-medium text-text-secondary">
        {label}
      </label>
      <textarea
        ref={ref}
        id={fieldId}
        rows={rows}
        aria-invalid={error ? true : undefined}
        aria-describedby={message ? messageId : undefined}
        className={cx(
          "w-full rounded-md border bg-bg-surface px-3 py-2 text-body-md text-text-primary placeholder:text-text-muted",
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
