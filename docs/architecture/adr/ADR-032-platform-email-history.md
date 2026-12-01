# ADR-032: Best-effort platform email history

- **Status:** Implemented locally; deployment and Mongo integration unverified
- **Scope:** ServerAPI and BackOffice mail, BackOffice administration
- **Related:** [ADR-011](ADR-011-email-boundary.md), [ADR-031](ADR-031-public-account-mail-confirmation.md)

## Decision

Record a redacted, bounded history result after each provider attempt. A history
write has an independent five-second timeout and does not change the provider
result or retry behavior. Missing history can result from process loss or write
failure; SMTP acceptance is not mailbox delivery. There is no outbox, resend,
or exactly-once guarantee.

ServerAPI and BackOffice write to their existing Mongo database; BackOffice
alone exposes no-store list/detail endpoints and the admin UI. The
permission-gated `POST /api/v1/platform/emails/test` utility sends a caller-
provided test message through BackOffice's configured email service directly;
it deliberately bypasses history recording and does not appear in the journal.
This does not change the recorded workflows or their best-effort semantics.
Read access requires `emails.history.view` or `backoffice.manageall`; access
is logged without content or filter values. Account and newsletter credential
URLs are replaced before persistence. Message bodies, including form
responses, are inert text in the UI and retained for 90 days. The API
independently filters expired records; Mongo TTL deletion is asynchronous.

## Operations

Before rollout, verify both hosts target the same database, provision and audit
the history indexes, restrict database and permission access, and review
encryption and backup/deletion requirements for personal data. Monitor sanitized
write failures. Mixed old and new hosts produce incomplete prospective history.
Rollback of instrumentation introduces a further gap and must not trigger
resends from history. Preserve records according to the retention policy.

See the [delivery handoff](../../feature-handoffs/platform-email-history-handoff.md)
for validation and remaining release gates.
