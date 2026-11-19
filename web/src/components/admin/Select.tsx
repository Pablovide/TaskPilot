import { forwardRef, useId, type SelectHTMLAttributes } from "react";
import { cx } from "@/components/ui";

export interface SelectProps extends SelectHTMLAttributes<HTMLSelectElement> {
  label: string;
  hint?: string;
  error?: string;
}

/** Native <select> with the same label / hint / error anatomy as `Input`. */
export const Select = forwardRef<HTMLSelectElement, SelectProps>(function Select(
  { label, hint, error, id, className, children, ...props },
  ref,
) {
  const generated = useId();
  const selectId = id ?? generated;
  const messageId = `${selectId}-message`;
  const message = error ?? hint;
  return (
    <div className={cx("flex w-full flex-col gap-1", className)}>
      <label htmlFor={selectId} className="text-caption-medium text-text-secondary">
        {label}
      </label>
      <select
        ref={ref}
        id={selectId}
        aria-invalid={error ? true : undefined}
        aria-describedby={message ? messageId : undefined}
        className={cx(
          "h-10 w-full rounded-md border bg-bg-surface px-3 text-body-md text-text-primary",
          "focus:border-border-focus focus-ring",
          error ? "border-bg-danger" : "border-border-strong",
          "disabled:cursor-not-allowed disabled:border-border-default disabled:bg-bg-subtle disabled:text-text-disabled",
        )}
        {...props}
      >
        {children}
      </select>
      {message ? (
        <p id={messageId} className={cx("text-caption", error ? "text-text-danger" : "text-text-muted")}>
          {message}
        </p>
      ) : null}
    </div>
  );
});
