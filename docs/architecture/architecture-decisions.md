# Architecture Decisions

Architecture Decision Records live in `docs/architecture/adr`. Accepted ADRs govern future implementation until explicitly superseded.

| ADR | Decision | Status |
|---|---|---|
| ADR-001 (source record missing) | Separate management and public API boundaries | Accepted baseline; reconstruct or supersede before changing this boundary |
| [ADR-002](adr/ADR-002-explicit-authentication.md) | Explicit host-specific authentication and authorization | Accepted |
| [ADR-003](adr/ADR-003-versioned-dto-apis.md) | Versioned DTO-based JSON APIs | Accepted |
| [ADR-004](adr/ADR-004-canonical-short-links.md) | Canonical short-link aggregate and focused redirect service | Accepted |
| [ADR-005](adr/ADR-005-permanent-free-artifacts.md) | Permanent-free artifacts and anonymous acquisitions | Accepted |
| [ADR-006](adr/ADR-006-blob-exposure.md) | Public previews and private originals | Accepted |
| [ADR-007](adr/ADR-007-development-scenarios.md) | Deterministic scenario-based local development | Accepted |
| [ADR-008](adr/ADR-008-mongo-index-migrations.md) | Source-owned Mongo index and migration operations | Superseded for startup creation by ADR-029; operator migration and removal safeguards remain |
| [ADR-009](adr/ADR-009-cache-invalidation.md) | Authenticated tag-based cache invalidation | Accepted |
| [ADR-010](adr/ADR-010-domain-and-cors.md) | Canonical domains and least-privilege CORS | Accepted |
| [ADR-011](adr/ADR-011-email-boundary.md) | Provider-neutral future transactional email boundary | Accepted |
| [ADR-012](adr/ADR-012-desktop-composition.md) | Incremental Generic Host and MVVM direction for WPF | Accepted |
| [ADR-013](adr/ADR-013-shop-admin-ui-and-checkout-delivery.md) | Shop admin UI and checkout delivery remain out of scope | Proposed; reinforced by portfolio hold |
| [ADR-014](adr/ADR-014-directional-permission-implications.md) | Domain-owned directional permission implications | Accepted |
| [ADR-015](adr/ADR-015-backoffice-app-store.md) | BackOffice SPA app-store ownership and bootstrap hydration | Accepted |
| [ADR-016](adr/ADR-016-shooting-range-public-poc.md) | Authorization-first public posture for the Shooting Range POC | Accepted |
| [ADR-017](adr/ADR-017-anonymous-web-push.md) | Anonymous per-channel Web Push with snapshot fanout | Accepted |
| [ADR-020](adr/ADR-020-backoffice-ai-prompt-orchestration.md) | BackOffice Chat prompts, typed model gateway, evaluation, and human-controlled canaries | Accepted for pilot; rollout gated |
| [ADR-021](adr/ADR-021-video-importer-channel-settings.md) | BackOffice-authoritative VideoImporter channel settings with a recoverable SQLite cache | Accepted |
| [ADR-022](adr/ADR-022-startup-blog-index-bootstrap.md) | Startup bootstrap for the narrowly scoped blog-interaction indexes | Superseded by ADR-029 |
| [ADR-023](adr/ADR-023-container-image-staging.md) | Stage container images in ACR while Azure Web App deployment remains skipped | Accepted; partially superseded by ADR-024 |
| [ADR-024](adr/ADR-024-dual-api-deployment-staging.md) | Retain package deployments for BackOffice API, ServerAPI, and ShortLinks during image staging | Accepted; supersedes ADR-023 for these three APIs |
| [ADR-026](adr/ADR-026-stable-channel-identity-and-youtube-binding.md) | Keep channel tenancy stable while allowing its external YouTube binding to change | Accepted |
| [ADR-027](adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md) | Use an immutable Workshop operation ledger with independently rebuildable projections and reconciliation | Accepted for the Workshop delivery baseline |
| [ADR-028](adr/ADR-028-startup-reader-indexes.md) | Startup bootstrap for active-reader indexes | Superseded by ADR-029 |
| [ADR-029](adr/ADR-029-nonblocking-mongo-index-startup.md) | BackOffice attempts all shared-platform indexes at startup without blocking application availability | Superseded for initialization timing and failure reporting by ADR-034 |
| [ADR-030](adr/ADR-030-shooter-workshop-recipe-journal.md) | Keep descriptive recipe journal entries in a separate account-owned collection | Accepted |
| [ADR-031](adr/ADR-031-public-account-mail-confirmation.md) | Shared public-account recovery and confirmation with site-specific links and configured SMTP | Accepted; deployed delivery unverified |
| [ADR-032](adr/ADR-032-platform-email-history.md) | Record best-effort platform email outcomes without retrying delivery | Accepted |
| [ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md) | Triage feedback and Booking reports through a privacy-filtered AI workflow and controlled GitHub issue integration | Accepted; production activation gated |
| [ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md) | Initialize shared Mongo indexes through an authenticated post-deploy endpoint without blocking deployment | Accepted |
| [ADR-035](adr/ADR-035-public-event-reservations.md) | Keep public event reservations in a bounded account-owned aggregate with CAS admission and expiry | Accepted |
| [ADR-036](adr/ADR-036-recoverable-public-account-erasure.md) | Disable immediately, allow time-bounded recovery, then erase account-owned data through retried cross-host cleanup | Accepted; activation gated |

## ADR Process

Create an ADR when a change affects service ownership, dependency direction, data compatibility, authentication, API contracts, deployment topology, infrastructure policy, or a cross-application convention.

An ADR contains context, decision, alternatives, consequences, migration, rollback, and validation. Do not edit the substance of an accepted ADR after implementation diverges; add a superseding ADR and update this index.