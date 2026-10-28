import { forwardRef, type AnchorHTMLAttributes, type ReactNode } from "react";
import { cx } from "./cx";
import { BoardIcon } from "./icons";

export interface NavItemProps extends AnchorHTMLAttributes<HTMLAnchorElement> {
  /** Selected entry (current page). */
  active?: boolean;
  /** Forces hover/focus look (gallery/docs). */
  state?: "default" | "hover" | "focus";
  /** Leading 16px icon; defaults to the board glyph. */
  icon?: ReactNode;
}

export const NavItem = forwardRef<HTMLAnchorElement, NavItemProps>(function NavItem(
  { active = false, state = "default", icon, className, children, ...props },
  ref,
) {
  return (
    <a
      ref={ref}
      aria-current={active ? "page" : undefined}
      data-state={state === "default" ? undefined : state}
      className={cx(
        "flex h-9 items-center gap-2 rounded-md px-3 focus-ring",
        active
          ? "bg-bg-brand-subtle text-body-md-medium text-text-brand"
          : "text-body-md text-text-primary tp-hover:bg-bg-subtle",
        className,
      )}
      {...props}
    >
      {icon ?? <BoardIcon className="size-4 shrink-0" />}
      <span className="truncate">{children}</span>
    </a>
  );
});
