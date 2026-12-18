import type { FormEvent, ReactNode } from "react";

export interface AccountFormProps {
  title: string;
  submitLabel: string;
  pendingLabel?: string;
  submitClassName?: string;
  cardClassName?: string;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
  error?: string;
  message?: string;
  warning?: string;
  pending?: boolean;
  submitDisabled?: boolean;
  header?: ReactNode;
  footer?: ReactNode;
  children: ReactNode;
}

export function AccountForm({
  title,
  submitLabel,
  pendingLabel = "Submitting…",
  submitClassName = "btn btn-primary",
  cardClassName = "",
  onSubmit,
  error,
  message,
  warning,
  pending = false,
  submitDisabled = false,
  header,
  footer,
  children,
}: AccountFormProps) {
  return (
    <main className="account-page">
      <section className={`account-card card card-no-float mx-auto ${cardClassName}`.trim()}>
        <div className="card-body">
          {header}
          <h1>{title}</h1>
          <form onSubmit={onSubmit}>
            {children}
            {error && (
              <div className="alert alert-danger mt-3" role="alert">
                {error}
              </div>
            )}
            {message && (
              <div className="alert alert-success mt-3" role="status">
                {message}
              </div>
            )}
            {warning && (
              <div className="alert alert-warning mt-3" role="status">
                {warning}
              </div>
            )}
            <button type="submit" className={`${submitClassName} mt-4`} disabled={pending || submitDisabled}>
              {pending ? pendingLabel : submitLabel}
            </button>
            {footer}
          </form>
        </div>
      </section>
    </main>
  );
}
