import { forwardRef, type ButtonHTMLAttributes } from "react";
import { cx } from "./cx";

export interface TabProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  selected?: boolean;
}

/** Underline tab; use inside a container with role="tablist". */
export const Tab = forwardRef<HTMLButtonElement, TabProps>(function Tab(
  { selected = false, type = "button", className, ...props },
  ref,
) {
  return (
    <button
      ref={ref}
      type={type}
      role="tab"
      aria-selected={selected}
      className={cx(
        "h-8 border-b-2 px-1 focus-ring",
        selected
          ? "border-bg-brand text-body-md-medium text-text-primary"
          : "border-transparent text-body-md text-text-muted tp-hover:text-text-primary",
        className,
      )}
      {...props}
    />
  );
});
