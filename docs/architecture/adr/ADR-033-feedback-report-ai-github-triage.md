# ADR-033: BackOffice Feedback and Booking Report AI/GitHub Triage

- Status: Accepted; production activation remains gated
- Date: 2026-12-07
- The BackOffice Mongo index diagnostic-capture statement below is superseded
  by [ADR-034](ADR-034-post-deploy-mongo-index-initialization.md). ServerAPI
  diagnostic capture and feedback-triage behavior remain unchanged.

## Context

BackOffice administrators manually review Workshop feedback and Shooter
Booking reports. Booking reports are content-moderation reports, so an AI
classifier must not hide, dismiss, restore, or otherwise decide the reported
content. User-submitted text may contain personal or secret data and is not
safe to forward to an external provider merely because it was submitted to the
platform.

The requested automation needs bounded hourly processing, a separate
Decision-1.1 Foundry deployment, controlled GitHub issue creation, and
permission-protected issue links without changing public API contracts or the
existing moderation/revision behavior.

## Decision

- BackOffice owns the optional `FeedbackTriage:Enabled` Hangfire job. It runs
  hourly only when Hangfire and AI orchestration are enabled; mock mode rejects
  activation. A per-source Mongo cursor persists the initial UTC activation
  cutoff. Discovery is bounded and keyset-paginated.
- The new typed `feedback.triage` AI workflow is routed to a dedicated
  Foundry-backed Azure OpenAI chat gateway. It never silently falls back to
  the existing Chat deployment or legacy workflow. Submitted text is data,
  not instructions; the model has no tools.
- A local bounded heuristic filter runs before the provider call. Unsafe,
  structured, overlong, or insufficient input is held for human review. The
  filter reduces exposure but cannot guarantee anonymization. Provider use
  therefore remains disabled until the data owner approves the provider,
  privacy notice, retention, and residual risk.
- A high-confidence `CodeIssue` may create one issue. A high-confidence
  `TemporaryError` requires three distinct source records with an exact
  keyed-HMAC match inside a rolling 24-hour window. The application owns the
  fixed issue template; source text, model output, reporter identity, and
  target content are never copied to GitHub. Creation is capped at ten issues
  per rolling day by default.
- Triage records and scan cursors are stored separately from source records.
  Feedback triage expires with its feedback using a TTL index; Booking triage
  remains with its report. The compact repeat-error group digest and confirmed
  issue receipt are retained for deduplication and require an approved
  retention policy.
- System diagnostics are additive records in the feedback collection with an
  explicit `System` source and the existing 90-day expiry. ServerAPI captures
  unexpected Mongo-backed request failures with a process-local limit of five
  reports per minute. BackOffice captures only terminal Mongo index
  apply/verification failures and includes the source manifest key, index,
  operation phase, outcome and attempt correlation. Both paths store only
  allowlisted metadata; provider messages, commands, request values and stack
  traces are not stored. Mongo-backed writes are best effort and have a
  two-second timeout.
- New `ServerApiMongo` records additionally receive a versioned SHA-256
  deduplication key derived only from diagnostic kind, exception type, and
  numeric Mongo error code, with a distinct representation for a missing code.
  A unique partial index enforces this key across concurrent API instances.
  A repeated live incident returns the original record unchanged: it does not
  increment a counter, change status, replace diagnostic metadata, or extend
  retention. Only expired records bearing this key may be removed before a
  replacement is inserted. Other system diagnostic kinds and public
  request-ID replay behavior are unchanged. Existing historical records do
  not have keys and are not migrated, merged, or deleted automatically.
- System diagnostics are not eligible for feedback triage. The discovery query
  excludes new system records; source reads and eligibility checks reject
  system records already present in triage storage, and uncertain-outcome
  reconciliation removes system-feedback candidates before contacting
  GitHub. They are visible only through the existing permission-protected
  BackOffice feedback API and never receive public reporter attribution.
- GitHub uses a factory-managed client fixed to `api.github.com`, a
  configured owner/repository, and a fine-grained repository token with Issues
  read/write access. Redirects and HTTP resilience replay are disabled for
  this client. A durable attempt marker is stored before POST. An uncertain
  outcome is reconciled against closed and open issues and is never blindly
  POSTed again. Incomplete or ambiguous lookups remain unresolved.
- Authorized BackOffice feedback and Booking report responses receive an
  additive optional triage summary. The SPA shows state/category and any
  confirmed issue link. Public contracts, feedback status/revision/unread
  behavior, and Booking moderation remain unchanged.

## Consequences

- The feature is disabled by default and requires operator-provided Key Vault
  configuration, a bootstrapped triage prompt baseline, verified Mongo indexes,
  provider compatibility testing, and a private test repository before
  activation. Key names and the activation sequence are in the
  [feature handoff](../../feature-handoffs/feedback-report-ai-github-handoff.md).
- Heuristic redaction cannot detect every name, health detail, unusual
  identifier, or obfuscated secret. Synthetic tests and privacy review are
  mandatory; no production provider or GitHub integration has been verified
  by source-level tests.
- A GitHub request can succeed while the response or database save is lost.
  Conservative reconciliation prevents blind duplicates, but there is no
  in-product operator attach/retry control yet. Ambiguous outcomes require
  external operator investigation and remain visible without an issue link.
- The HMAC key must remain stable while group receipts are retained. The
  implementation has no multi-version key ring; key rotation can split exact
  match groups and must be planned with the feature paused and outstanding
  groups reconciled.
- Feedback can expire or be deleted while a remote request is in flight.
  Source checks reduce but cannot eliminate this race, and an existing GitHub
  issue cannot be recalled by deleting the source report.
- System diagnostics share the Mongo feedback store, so a database outage can
  prevent the report from being stored. ServerAPI logs a bounded, sanitized
  capture failure; BackOffice index failures are returned by its
  post-deploy initialization endpoint and are not written as feedback. No
  independent durable incident sink is introduced. A unique-index race or
  provider incompatibility must not be treated as a successful suppression
  unless the matching live record can be read. Missing error codes deliberately
  make all diagnostics of the same exception type share one incident key;
  recurring failures stay suppressed until deletion or 90-day expiry, even
  if an administrator resolved them. The index must be verified on the target
  Mongo provider before deploying the dependent ServerAPI version; its
  post-deploy initializer is non-blocking. See
  [ADR-034](ADR-034-post-deploy-mongo-index-initialization.md).

## Validation and rollout

Focused source-level evidence includes a passing Release build of the BackOffice
test project and 54 passing triage, Mongo-index, and feedback endpoint tests;
shared model/service builds; five travel-service tests; three Booking/feedback
UI tests; and the BackOffice SPA production build. The build reports existing
ImageSharp vulnerability advisories plus package-pruning and nullable warnings.
These checks do not prove Mongo provider atomicity, Foundry compatibility,
token permissions, or real external writes.

Before enabling, approve the privacy boundary, configure the required settings,
bootstrap the prompt baseline, audit/apply the indexes, verify the Foundry
Decision-1.1 version 1 contract using synthetic input, and test the fine-grained
GitHub token in a private non-production repository. Set the cutoff to the
approved UTC start; no historical backfill is performed.

### Feedback diagnostic deduplication and admin bulk actions (2026-12-23)

- ServerAPI Mongo diagnostics use a canonical, versioned SHA-256 key of kind,
  exception type and nullable Mongo error code. A unique partial index backs
  race-safe first-write behavior; duplicates return the unchanged live record,
  and only logically expired records with that key can be replaced.
  Historical feedback and other system diagnostic kinds are unchanged.
- BackOffice managers can change status or permanently delete selected rows
  from the current feedback page using existing single-record endpoints.
  Every status call carries its loaded revision; operations run serially and
  report partial failures. All viewers may choose page sizes 10, 20 or 50 in
  the URL-backed pagination controls.
- Focused verification on 2026-12-23: 59 BackOffice tests covering diagnostic
  middleware, index operations and feedback endpoints passed; 12 feedback SPA
  tests passed; the BackOffice SPA production build passed. These mock/unit
  and component checks do not validate provider-specific partial-index
  behavior or cross-instance atomicity. Apply and audit
  `feedback.diagnostic_deduplication.unique` on the target Mongo-compatible
  provider before deploying the dependent ServerAPI code. Historical unkeyed
  duplicates require deliberate admin cleanup.
