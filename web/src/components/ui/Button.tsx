import { forwardRef, type ButtonHTMLAttributes } from "react";
import { cx } from "./cx";

export type ButtonVariant = "primary" | "secondary" | "ghost" | "danger";
/** Forces a visual state (gallery/docs). Real :hover / :focus-visible work without it. */
export type ButtonState = "default" | "hover" | "focus";

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  state?: ButtonState;
}

const variants: Record<ButtonVariant, string> = {
  primary:
    "bg-bg-brand text-text-inverse tp-hover:bg-bg-brand-hover disabled:bg-bg-muted disabled:text-text-disabled aria-disabled:bg-bg-muted aria-disabled:text-text-disabled",
  secondary:
    "bg-bg-surface text-text-primary border border-border-strong tp-hover:bg-bg-subtle disabled:bg-bg-subtle disabled:text-text-disabled disabled:border-border-default aria-disabled:bg-bg-subtle aria-disabled:text-text-disabled aria-disabled:border-border-default",
  ghost:
    "bg-transparent text-text-primary tp-hover:bg-bg-subtle disabled:bg-transparent disabled:text-text-disabled aria-disabled:bg-transparent aria-disabled:text-text-disabled",
  danger:
    "bg-bg-danger text-text-inverse tp-hover:bg-text-danger disabled:bg-bg-muted disabled:text-text-disabled aria-disabled:bg-bg-muted aria-disabled:text-text-disabled",
};

export const Button = forwardRef<HTMLButtonElement, ButtonProps>(function Button(
  { variant = "primary", state = "default", type = "button", className, ...props },
  ref,
) {
  return (
    <button
      ref={ref}
      type={type}
      data-state={state === "default" ? undefined : state}
      className={cx(
        "inline-flex h-9 items-center justify-center gap-2 rounded-md px-4 text-body-md-medium",
        "focus-ring disabled:cursor-not-allowed aria-disabled:cursor-not-allowed",
        variants[variant],
        className,
      )}
      {...props}
    />
  );
});
