import { LATER, PageHeader } from "./PageHeader";

export function Placeholder({ title }: { title: string }) {
  return (
    <>
      <PageHeader crumb="TaskPilot" title={title} />
      <p className="mt-6 text-body-md text-text-muted">{LATER}</p>
    </>
  );
}
