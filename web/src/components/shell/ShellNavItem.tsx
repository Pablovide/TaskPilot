"use client";

import { useRouter } from "next/navigation";
import type { MouseEvent } from "react";
import { NavItem, type NavItemProps } from "@/components/ui";

/** NavItem renders a plain anchor; this adds client-side navigation (no full reload, so the in-memory token survives). */
export function ShellNavItem({ href, onClick, ...props }: NavItemProps & { href: string }) {
  const router = useRouter();
  function handle(event: MouseEvent<HTMLAnchorElement>) {
    onClick?.(event);
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey) return;
    event.preventDefault();
    router.push(href);
  }
  return <NavItem href={href} onClick={handle} {...props} />;
}
