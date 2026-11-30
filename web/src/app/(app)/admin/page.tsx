"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { AiProviderTab } from "@/components/admin/AiProviderTab";
import { ProjectsTab } from "@/components/admin/ProjectsTab";
import { TabBar, type TabSpec } from "@/components/admin/TabBar";
import { TeamsTab } from "@/components/admin/TeamsTab";
import { UsersTab } from "@/components/admin/UsersTab";
import { PageHeader } from "@/components/shell/PageHeader";
import { useAuth } from "@/lib/auth/AuthProvider";

const PREFIX = "admin";
type TabId = "users" | "teams" | "projects" | "ai-provider";

const TABS: readonly TabSpec[] = [
  { id: "users", label: "Users" },
  { id: "teams", label: "Teams" },
  { id: "projects", label: "Projects" },
  { id: "ai-provider", label: "AI provider" },
];

// 3.5b: `/admin?tab=<id>` opens that tab (project settings links to `?tab=projects`); anything else opens Users.
function initialTab(value: string | null): TabId {
  return TABS.some((t) => t.id === value) ? (value as TabId) : "users";
}

export default function AdminPage() {
  // useSearchParams needs a Suspense boundary for the static prerender (as on the login page).
  return (
    <Suspense fallback={null}>
      <AdminContent />
    </Suspense>
  );
}

function AdminContent() {
  const { user } = useAuth();
  const requested = useSearchParams().get("tab");
  const [tab, setTab] = useState<TabId>(() => initialTab(requested));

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
        {tab === "users" ? <UsersTab /> : tab === "teams" ? <TeamsTab /> : tab === "projects" ? <ProjectsTab /> : <AiProviderTab />}
      </div>
    </div>
  );
}
