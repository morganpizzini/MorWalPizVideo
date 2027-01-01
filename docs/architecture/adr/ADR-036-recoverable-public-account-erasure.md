# ADR-036: Recoverable public-account erasure

- **Status:** Accepted; implemented locally, activation gated
- **Scope:** Public accounts, ServerAPI, BackOffice, FreezerAnalysis, public-site,
  Shooter Workshop
- **Related:** [ADR-018](ADR-018-public-account-boundary.md),
  [ADR-031](ADR-031-public-account-mail-confirmation.md),
  [ADR-032](ADR-032-platform-email-history.md)

## Context

Administrators need immediate permanent removal of a public account, while
account owners need a recoverable self-service request. Private account data
must be removed across application stores. Shared contributions should remain
without identifying creator attribution. A failed cross-host cleanup must not
be reported as successful or reactivate the account.

## Decision

- BackOffice retains independent disable and delete permissions. Immediate
  administrator deletion disables the account, runs FreezerAnalysis cleanup,
  erases central private data, anonymizes retained shared contributions, and
  deletes the account document last.
- Self-service requests use the authenticated account principal and account
  CSRF boundary. The repository atomically disables the account, advances its
  security version, and stores request, notification, recovery-hash, and lease
  state. SMTP acceptance starts the retention period; its default is seven
  days. The deadline is stored per request and is not changed by later option
  updates.
- Recovery uses a deterministic HMAC token bound to account ID and request
  timestamp. Only its SHA-256 hash is persisted; the HMAC key is protected
  configuration and must remain stable while requests are pending. The
  anonymous restore endpoint is rate-limited, CSRF-protected, and conditionally
  restores only before the stored deadline and before a deletion worker claims
  the record.
- ServerAPI persists notification retry/lease state in the account document and
  processes pending notices after restart. Email history redacts the recovery
  link. Provider acceptance is not proof of mailbox delivery.
- BackOffice Hangfire reconciles due deletions in bounded batches with atomic
  claims and retryable cleanup. FreezerAnalysis owns its data cleanup behind an
  HTTPS internal endpoint authenticated by a protected service key. Cleanup is
  idempotent; the account row is removed only after each cleanup owner succeeds.
- Workshop, blog, travel, reservation, feedback, session, reaction/access, and
  email-history records are handled by their data owner. Private records are
  removed; retained shared blog/travel contributions lose account attribution
  and use anonymous attribution. Offline device copies are not remotely erased.

## Consequences

The feature is opt-in until operators configure
`PublicAccount:Deletion:Enabled`, a stable token key of at least 32 UTF-8 bytes,
the HTTPS FreezerAnalysis base URL and internal service key, SMTP, and full
Hangfire storage/scheduling. Missing configuration leaves requests unavailable
or prevents worker activation rather than returning success-shaped fallbacks.
The actual deployed stores and connectivity must be verified before activation.

Cleanup is not a distributed transaction. If an owner fails, the public account
remains disabled and the job retries after releasing or expiring its lease.
Already-running writers may race with cleanup; this workflow does not promise
that in-flight operations succeed or that disconnected offline copies disappear.
SMTP acceptance starts the deadline but does not establish mailbox receipt.

## Alternatives

- **Delete only the account row:** rejected because linked private data remains.
- **Store a raw recovery token for retry:** rejected because persisted bearer
  credentials could authorize restoration.
- **Start retention at the initial request:** rejected because a delayed mail
  could arrive after its recovery window.
- **Treat all contributions as private:** rejected because the user requested
  shared information to remain with anonymous attribution.

## Migration and rollback

Lifecycle and retry fields are additive and tolerate legacy documents. No
backfill is required. Keep deletion capability and its UI disabled together
until all cleanup owners, stable token configuration, SMTP, FreezerAnalysis
connectivity, and production Hangfire storage are verified. Rollback must not
restore an older backend that authenticates disabled or pending-deletion
accounts; preserve their security version and lifecycle state.

## Validation

Local validation covers account disable/restore/deadline/claim behavior,
administrator deletion cleanup in mock mode, API mail/session paths, shared
transport and profile UI tests. Real Mongo-provider cleanup, SMTP mailbox
delivery, Hangfire restart behavior, exact-origin browser behavior, deployed
topology, and production erasure remain operational release gates.
