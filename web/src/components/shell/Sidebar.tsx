"use client";

import { useQuery } from "@tanstack/react-query";
import { usePathname } from "next/navigation";
import { listProjects } from "@/lib/api/client";
import { useAuth } from "@/lib/auth/AuthProvider";
import { ShellNavItem } from "./ShellNavItem";
import { UserMenu } from "./UserMenu";

export function Sidebar() {
  const pathname = usePathname();
  const { user } = useAuth();
  const projects = useQuery({ queryKey: ["projects"], queryFn: listProjects });

  return (
    <aside className="flex h-full w-60 shrink-0 flex-col gap-1 border-r border-border-default bg-bg-surface px-4 py-5">
      <div className="flex items-center gap-2 pb-4 pl-2">
        <span
          aria-hidden="true"
          className="flex size-7 items-center justify-center rounded-md bg-bg-brand text-body-md-medium text-text-inverse"
        >
          T
        </span>
        <span className="text-heading-md text-text-primary">TaskPilot</span>
      </div>
      <nav aria-label="Main" className="flex min-h-0 flex-1 flex-col gap-1">
        <p className="pb-1 pl-2 pt-3 text-overline uppercase text-text-muted">Projects</p>
        <ShellNavItem href="/projects" active={pathname === "/projects"}>
          All projects
        </ShellNavItem>
        <div className="flex min-h-0 flex-col gap-1 overflow-y-auto">
          {projects.data?.items.map((p) => (
            <ShellNavItem key={p.id} href={`/projects/${p.id}`} active={pathname === `/projects/${p.id}`}>
              {p.name}
            </ShellNavItem>
          ))}
        </div>
        <div className="flex-1" />
        <ShellNavItem href="/settings" active={pathname === "/settings"}>
          Project settings
        </ShellNavItem>
        {user?.role === "Admin" ? (
          <ShellNavItem href="/admin" active={pathname === "/admin"}>
            Admin · AI provider
          </ShellNavItem>
        ) : null}
      </nav>
      <div className="pt-3">
        <UserMenu />
      </div>
    </aside>
  );
}
