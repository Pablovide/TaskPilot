"use client";

import Link from "next/link";
import { useState } from "react";
import { ProjectsTab } from "@/components/admin/ProjectsTab";
import { TabBar, type TabSpec } from "@/components/admin/TabBar";
import { TeamsTab } from "@/components/admin/TeamsTab";
import { UsersTab } from "@/components/admin/UsersTab";
import { LATER, PageHeader } from "@/components/shell/PageHeader";
import { useAuth } from "@/lib/auth/AuthProvider";

const PREFIX = "admin";
type TabId = "users" | "teams" | "projects"; // "ai-provider" is disabled and never selected

const TABS: readonly TabSpec[] = [
  { id: "users", label: "Users" },
  { id: "teams", label: "Teams" },
  { id: "projects", label: "Projects" },
  // Task 3.5 builds it: rendered disabled with the accessible description (U10).
  { id: "ai-provider", label: "AI provider", disabled: true, description: LATER },
];

export default function AdminPage() {
  const { user } = useAuth();
  const [tab, setTab] = useState<TabId>("users");

  // Members get the app's not-found state: the route exists but is not theirs to use (the sidebar entry is hidden for them too).
  if (user?.role !== "Admin") {
    return (
      <>
        <PageHeader crumb="TaskPilot" title="Page not found" />
        <p className="mt-4 text-body-md text-text-muted">
          This page does not exist or you do not have access to it.{" "}
          <Link href="/projects" className="focus-ring text-text-brand underline">
            Back to projects
          </Link>
        </p>
      </>
    );
  }

  return (
    <div className="flex flex-col gap-4">
      <PageHeader crumb="TaskPilot / Admin" title="Admin" />
      <TabBar tabs={TABS} selected={tab} onSelect={(id) => setTab(id as TabId)} idPrefix={PREFIX} label="Admin sections" />
      <div role="tabpanel" id={`${PREFIX}-panel-${tab}`} aria-labelledby={`${PREFIX}-tab-${tab}`} tabIndex={0} className="focus-ring">
        {tab === "users" ? <UsersTab /> : tab === "teams" ? <TeamsTab /> : <ProjectsTab />}
      </div>
    </div>
  );
}
