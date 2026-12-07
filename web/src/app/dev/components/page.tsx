import { notFound } from "next/navigation";
import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { CodeOnlyDemos } from "./CodeOnlyDemos";
import type { ReactNode } from "react";
import {
  Avatar,
  Badge,
  Button,
  ColumnHeader,
  Comment,
  Input,
  NavItem,
  PipelineStage,
  Tab,
  TaskCard,
  Toggle,
  type BadgeTone,
  type ButtonVariant,
} from "@/components/ui";

export const metadata = { title: "Components · TaskPilot" };

const buttonVariants: ButtonVariant[] = ["primary", "secondary", "ghost", "danger"];
const badgeTones: BadgeTone[] = ["neutral", "brand", "agent", "success", "warning", "danger"];

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section aria-labelledby={`sec-${title}`} className="flex flex-col gap-3">
      <h2 id={`sec-${title}`} className="text-heading-md">
        {title}
      </h2>
      <div className="flex flex-wrap items-start gap-4 rounded-lg border border-dashed border-border-strong bg-bg-surface p-4">
        {children}
      </div>
    </section>
  );
}

export default function ComponentsGalleryPage() {
  // DECISION: dev-only gallery; 404 outside development (ADR 0055).
  if (process.env.NODE_ENV !== "development") notFound();

  return (
    <main className="mx-auto flex max-w-5xl flex-col gap-8 p-8">
      <h1 className="text-heading-xl">TaskPilot · Components</h1>

      <Section title="Button">
        <div className="grid grid-cols-4 gap-4">
          {buttonVariants.map((variant) => (
            <div key={variant} className="contents">
              <Button variant={variant}>Button</Button>
              <Button variant={variant} state="hover">
                Button
              </Button>
              <Button variant={variant} state="focus">
                Button
              </Button>
              <Button variant={variant} disabled aria-describedby="later-iteration">
                Button
              </Button>
            </div>
          ))}
        </div>
        <p id="later-iteration" className="text-caption text-text-muted">
          Available in a later iteration
        </p>
      </Section>

      <Section title="Input">
        <Input label="Email" placeholder="you@example.com" hint="Helper text" />
        <Input label="Email" defaultValue="you@example.com" hint="Helper text" data-state="focus" />
        <Input label="Email" defaultValue="you@example.com" error="Helper text" />
        <Input label="Email" placeholder="you@example.com" hint="Helper text" disabled />
      </Section>

      <Section title="Badge">
        {badgeTones.map((tone) => (
          <Badge key={tone} tone={tone}>
            Badge
          </Badge>
        ))}
      </Section>

      <Section title="Avatar">
        <Avatar kind="human" size="sm" initials="PV" />
        <Avatar kind="human" size="md" initials="PV" />
        <Avatar kind="agent" size="sm" />
        <Avatar kind="agent" size="md" />
        <Avatar kind="unassigned" size="sm" />
        <Avatar kind="unassigned" size="md" />
      </Section>

      <Section title="NavItem">
        <nav aria-label="NavItem variants" className="flex w-60 flex-col gap-1">
          <NavItem href="#">Project Alpha</NavItem>
          <NavItem href="#" state="hover">
            Project Alpha
          </NavItem>
          <NavItem href="#" active>
            Project Alpha
          </NavItem>
          <NavItem href="#" state="focus">
            Project Alpha
          </NavItem>
        </nav>
      </Section>

      <Section title="Tab">
        <div role="tablist" aria-label="Tab variants" className="flex gap-4">
          <Tab>Comments</Tab>
          <Tab selected>Comments</Tab>
        </div>
      </Section>

      <Section title="Toggle">
        <Toggle aria-label="On" defaultChecked />
        <Toggle aria-label="Off" />
        <Toggle aria-label="Disabled" disabled />
      </Section>

      <Section title="PipelineStage">
        <PipelineStage name="Reviewer" status="done" detail="Done ✓" />
        <PipelineStage name="Reviewer" status="running" detail="running · 2/3" />
        <PipelineStage name="Reviewer" status="pending" />
        <PipelineStage name="Reviewer" status="blocked" />
      </Section>

      <Section title="Comment">
        <div className="flex w-full max-w-xl flex-col gap-4">
          <Comment author="Pablo V." authorKind="human" initials="PV" meta="reviewer · 4h ago">
            Yes — rotate on every use and revoke the old token.
          </Comment>
          <Comment
            author="Analyst agent"
            authorKind="agent"
            meta="Refinement"
            tag="question 1/2 · 2h ago"
          >
            Should refresh tokens be rotated on every use, and the previous one revoked?
          </Comment>
        </div>
      </Section>

      <Section title="ColumnHeader">
        <ColumnHeader title="Backlog" count={3} />
      </Section>

      <Section title="TaskCard">
        <TaskCard
          taskKey="TP-12"
          title="Add JWT refresh-token endpoint"
          score={5}
          assigneeKind="human"
          assigneeName="Ana R."
          assigneeInitials="AR"
        />
        <TaskCard
          variant="agent"
          taskKey="TP-11"
          title="Add JWT refresh-token endpoint"
          score={5}
          assigneeKind="agent"
          assigneeName="AI Agent"
          status="Reviewer · 2/3"
        />
        <TaskCard
          variant="blocked"
          taskKey="TP-12"
          title="Add JWT refresh-token endpoint"
          score={3}
          assigneeKind="human"
          assigneeName="Ana R."
          assigneeInitials="AR"
          status="Blocked"
        />
        <TaskCard
          variant="dragging"
          taskKey="TP-12"
          title="Add JWT refresh-token endpoint"
          score={5}
          assigneeKind="human"
          assigneeName="Ana R."
          assigneeInitials="AR"
        />
        <TaskCard
          taskKey="TP-21"
          title="Export board as CSV"
          score={null}
          assigneeKind="unassigned"
          assigneeName="Unassigned"
        />
      </Section>
      <Section title="CollapsibleSection">
        <CollapsibleSection sectionId="comments" title="Comments" hint="(2)" defaultOpen>
          <p className="text-body-md text-text-primary">Content, rendered only while expanded.</p>
        </CollapsibleSection>
        <CollapsibleSection sectionId="activity" title="Activity" hint="(34)" defaultOpen={false}>
          <p className="text-body-md text-text-primary">Content, rendered only while expanded.</p>
        </CollapsibleSection>
      </Section>
      <Section title="Code-only (not in Figma)">
        <CodeOnlyDemos />
      </Section>
    </main>
  );
}
