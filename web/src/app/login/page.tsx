"use client";

import { useRouter, useSearchParams } from "next/navigation";
import { Suspense, useEffect, useRef, useState, type FormEvent } from "react";
import { Button, Input } from "@/components/ui";
import { ApiError } from "@/lib/api/client";
import { useAuth } from "@/lib/auth/AuthProvider";

function messageFor(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 401) return "Invalid email or password.";
    if (error.status === 429) return "Too many attempts. Try again in a moment.";
  }
  return "Could not sign in. Try again.";
}

/** U4: after ChangeMyPassword the web lands here with ?notice=password-changed. */
function PasswordChangedNotice() {
  const notice = useSearchParams().get("notice");
  if (notice !== "password-changed") return null;
  return (
    <p role="status" className="rounded-md bg-bg-success-subtle px-3 py-2 text-body-md text-text-success">
      Password changed, sign in again.
    </p>
  );
}

export default function LoginPage() {
  const { login, status } = useAuth();
  const router = useRouter();
  const emailRef = useRef<HTMLInputElement>(null);
  const passwordRef = useRef<HTMLInputElement>(null);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string>();
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    emailRef.current?.focus();
  }, []);

  useEffect(() => {
    if (status === "authenticated") router.replace("/projects");
  }, [status, router]);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setError(undefined);
    setSubmitting(true);
    try {
      await login(email, password);
      router.replace("/projects");
    } catch (e) {
      setError(messageFor(e));
      setPassword("");
      passwordRef.current?.focus();
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-bg-canvas p-6">
      <form
        onSubmit={onSubmit}
        className="flex w-96 max-w-full flex-col gap-4 rounded-xl border border-border-default bg-bg-surface p-8 shadow-sm"
      >
        <div className="flex items-center gap-2">
          <span
            aria-hidden="true"
            className="flex size-7 items-center justify-center rounded-md bg-bg-brand text-body-md-medium text-text-inverse"
          >
            T
          </span>
          <span className="text-heading-md text-text-primary">TaskPilot</span>
        </div>
        <div className="flex flex-col gap-1">
          <h1 className="text-heading-lg text-text-primary">Sign in</h1>
          <p className="text-body-md text-text-muted">AI-first Kanban for small teams</p>
        </div>
        <Suspense fallback={null}>
          <PasswordChangedNotice />
        </Suspense>
        <Input
          ref={emailRef}
          label="Email"
          type="email"
          name="email"
          autoComplete="username"
          placeholder="you@example.com"
          required
          value={email}
          onChange={(e) => setEmail(e.target.value)}
        />
        <Input
          ref={passwordRef}
          label="Password"
          type="password"
          name="password"
          autoComplete="current-password"
          placeholder="••••••••"
          required
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          error={error}
        />
        <Button type="submit" disabled={submitting} className="w-full">
          {submitting ? "Signing in…" : "Sign in"}
        </Button>
      </form>
    </main>
  );
}
