"use client";

import { useRouter } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { StatusMessageProvider } from "@/components/common/StatusMessage";
import { Sidebar } from "@/components/shell/Sidebar";
import { useAuth } from "@/lib/auth/AuthProvider";

export default function AppLayout({ children }: { children: ReactNode }) {
  const { status } = useAuth();
  const router = useRouter();

  useEffect(() => {
    // RefreshSession failed (no or expired tp_refresh cookie): the session is gone. The cookie is Path=/api/v1/auth (ADR 0032), so the edge cannot see it and this client guard is the route protection.
    if (status === "unauthenticated") router.replace("/login");
  }, [status, router]);

  if (status !== "authenticated") {
    return (
      <main className="flex min-h-screen items-center justify-center bg-bg-canvas text-body-md text-text-muted">
        <p role="status">Loading…</p>
      </main>
    );
  }

  // The StatusMessage provider lives here so a message survives router.push inside the app (C8).
  // Fixed shell (S5): one viewport tall and only <main> scrolls. `relative` makes <main> the containing block of absolutely positioned
  // content (sr-only text); without it that content is not clipped here, extends the document and the sidebar scrolls away.
  // DECISION: `h-screen max-h-dvh` is 100dvh with a 100vh fallback that does not depend on the order of the generated classes.
  return (
    <StatusMessageProvider>
      <div className="flex h-screen max-h-dvh bg-bg-canvas">
        <Sidebar />
        <main className="relative min-w-0 flex-1 overflow-auto p-6">{children}</main>
      </div>
    </StatusMessageProvider>
  );
}
