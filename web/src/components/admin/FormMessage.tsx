/** Form-level problem message (problem+json `detail`/`title`, or "not allowed" for 403). */
export function FormMessage({ message }: { message?: string }) {
  if (!message) return null;
  return (
    <p role="alert" className="rounded-md border border-bg-danger bg-bg-danger-subtle px-3 py-2 text-body-md text-text-danger">
      {message}
    </p>
  );
}
