import { pullRequestHref, pullRequestLabel } from "@/lib/api/delivery";

/** "Pull request #12" as a link in a new tab; as plain text when the address is not https on the linked repository's host. */
export function PullRequestLink({ number, url, host }: { number: number | null; url: string | null | undefined; host: string | undefined }) {
  const href = pullRequestHref(url, host);
  const label = pullRequestLabel(number);
  if (!href) return <span>{label}</span>;
  return (
    <a href={href} target="_blank" rel="noopener noreferrer" className="focus-ring rounded-sm text-text-brand underline">
      {label}
      <span className="sr-only"> (opens in a new tab)</span>
    </a>
  );
}
