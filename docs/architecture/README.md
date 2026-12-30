# MorWalPizVideo Architecture Guide

**Status:** Official architecture reference
**Baseline:** Ownership/manifests and delivery reconciled 2026-10-01; deployed state remains unverified
**System center:** `MorWalPizVideo.BackOffice`

This directory is the long-term architectural reference for MorWalPizVideo. It records both the architecture that exists in source and the approved target direction. Future work should consult this guide before performing a repository-wide analysis.

Use the [documentation index](../README.md) for compact feature delivery records,
open implementation gates, and the former handoff filename map. Architecture
and ADRs remain authoritative for system boundaries.

Current source, project manifests, deployment workflows, and executable tests remain authoritative when they conflict with this guide. Update the relevant document and ADR whenever an implementation changes an architectural boundary.

## Scope

Included:

- ASP.NET services, shared .NET libraries, tests, and Aspire orchestration.
- BackOffice SPA, public application, pre-production shop client, Shooting ITA, Shooting Range POC, FreezerAnalysis, and shared frontend packages.
- VideoImporter and InsightScanner Windows applications.
- MongoDB, SQLite, Blob Storage, caching, jobs, authentication, configuration, CI/CD, and external integrations.

Excluded:

- `frontend/TelePrompter`.
- `frontend/stage-designer`.
- `MorWalPizVideo.Operations`, which has no current source project.

## Reading Order

1. [Overview](overview.md)
2. [Solution Structure](solution-structure.md)
3. [Project Responsibilities](project-responsibilities.md)
4. [Backend Architecture](backend.md)
5. [Frontend Architecture](frontend.md)
6. [Windows Applications](windows-apps.md)
7. [Domain Model](domain-model.md)
8. [API Design](api-design.md)
9. [Infrastructure](infrastructure.md)
10. [Security](security.md)
11. [Deployment](deployment.md)
12. [Development](development.md)
13. [Test Execution Runbook](testing.md)
14. [MongoDB Operations](mongo-operations.md)
15. [Architecture Decisions](architecture-decisions.md)
16. [Technical Debt](technical-debt.md)
17. [Future Improvements](future-improvements.md)
18. [Refactoring Roadmap](refactoring-roadmap.md)
19. [BackOffice Admin Dashboard](admin-dashboard.md)
20. [Shooting Range POC](../shooting-range-architecture.md)
21. [Anonymous Web Push](adr/ADR-017-anonymous-web-push.md)
22. [BackOffice and ServerAPI consistency audit](api-consistency-audit.md)
23. [Editorial production cards](adr/ADR-019-editorial-production-cards.md)
24. [BackOffice AI prompt orchestration](adr/ADR-020-backoffice-ai-prompt-orchestration.md)
25. [VideoImporter channel settings](adr/ADR-021-video-importer-channel-settings.md)
26. [Stable channel identity and YouTube binding](adr/ADR-026-stable-channel-identity-and-youtube-binding.md)
27. [Shooter Workshop functional baseline](shooter-workshop.md)
28. [Non-blocking shared Mongo index startup (superseded)](adr/ADR-029-nonblocking-mongo-index-startup.md)
29. [Shooter Workshop recipe journal](adr/ADR-030-shooter-workshop-recipe-journal.md)
30. [Shared public-account recovery and confirmation](adr/ADR-031-public-account-mail-confirmation.md)
31. [Best-effort platform email history](adr/ADR-032-platform-email-history.md)
32. [Shooter Travel / Booking](shooter-travel.md)
33. [Feedback and Booking AI/GitHub triage](adr/ADR-033-feedback-report-ai-github-triage.md)
34. [Post-deploy Mongo index initialization](adr/ADR-034-post-deploy-mongo-index-initialization.md)
35. [Public event reservations](adr/ADR-035-public-event-reservations.md)
36. [Mongo index collection recovery](adr/ADR-036-mongo-index-collection-recovery.md)
37. [VideoImporter Windows installer](adr/ADR-037-video-importer-windows-installer.md)

## Architectural Baseline

- BackOffice is the management plane and owns administrative business operations and writes.
- ServerAPI is the public interface and owns public reads and explicitly approved public interactions. It must not expose administrative writes for core content entities.
- ShortLinks is a focused, anonymous branded redirect and visit-tracking service.
- FreezerAnalysis is a separate authenticated application host and SPA for match analysis. It reuses the Domain-owned PublicAccount service but issues its own host-only session cookie and requires a distinct application MongoDB database; it is not ServerAPI SSO and does not share the ServerAPI data database.
- Shared behavior belongs in existing Models, Domain, Contracts, MvcHelpers, ServiceDefaults, or frontend packages according to their established responsibilities. API projects must not reference each other.
- `morwalpiz.com` is the canonical public domain. The public frontend is hosted by Aruba and calls `https://morwalpiz-serverapi.azurewebsites.net` directly.
- `https://morwalpiz-admin-spa.azurewebsites.net` is the administrative SPA origin. `https://shorts.morwalpiz.com` is the branded redirect host.
- Shop and digital-artifact functionality is pre-production and on hold. Its accepted ADRs remain target design records, but no shop implementation, migration, UI, contract, or deployment work belongs in the active roadmap until the hold is explicitly lifted.
- Shooting Range is an independently owned POC preparing for public exposure. Its target is deny-by-default authorization with anonymous access limited to login, CSRF token acquisition, and health probes; scope remains intentionally minimal and extensible.
- Anonymous Web Push subscriptions are owned by ServerAPI (`api/push/subscriptions/*`) and sent from BackOffice. Audiences are named channel collections, independent from RBAC; `push.platform.send` gates the platform section while channel owners broadcast only to their scoped channel. Legacy `api/push/subscribe` and `api/push/unsubscribe` mutations now return `410 Gone` without accessing the shared store; the supported anonymous surface remains credential-protected. TD-027 remains open for deployed consumer/rollout evidence. See [API-01](api-consistency-audit.md#api-01-legacy-push-bypasses-subscription-credentials).
- JSON APIs will adopt URL-segment versioning beginning with `/api/v1`; branded redirect URLs remain unversioned.
- Development flags do not authorize fake authentication outside Development. BackOffice/ServerAPI local CORS is environment-gated; Range retains its exact configured origin even locally. Deployed CORS is explicit and least-privilege.

## Document Status Labels

- **Current:** verified in source.
- **Target:** approved architecture not necessarily implemented.
- **Historical:** retained context that is not authoritative.
- **Unknown:** requires deployed-environment or operational verification.
- **On hold:** valid context or target design excluded from active implementation until an explicit portfolio decision resumes it.

## Superseded And Supporting Documents

The following remain useful history but are not the whole-system authority:

- `docs/morwalpiz-shop-client-implementation-plan.md`
- `docs/GITHUB_PRODUCTION_DEPLOYMENT.md`
- `docs/SHOOTING_ITA_PHASE4_ADVANCED_FEATURES.md`
- `implementation_plan.md`
- `LINKTREE_IMPLEMENTATION.md` (QuickLinks public route and API)
- `memory-bank/systemPatterns.md`
- `memory-bank/techContext.md`

Supporting security, health, feature, and setup documents should be read with this guide:

- `docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md`
- `MorWalPizVideo.BackOffice/HEALTH_CHECKS.md`
- `MorWalPizVideo.ServerAPI/KEYVAULT_SETUP.md`
- [Transport isolation](transport-isolation.md)
- [Calendar compatibility](calendar-compatibility.md)
- [Test execution runbook](testing.md)
- [Delivery/test matrix](deployment.md#delivery-and-test-matrix)
- [Release evidence and recovery](operations/phase5-activation-and-recovery.md)

The former root `specs/002-pepperbox-clone/plan.md` instruction pointer does not exist. Use this guide and current owning source, not a fabricated replacement plan. Cache reliability is explicitly deferred; shop remains on hold. The [ten-slice status](refactoring-roadmap.md#original-ten-slice-backlog-2026-10-01) separates authoring from release approval.

## Maintenance Rule

Every architectural change must update:

1. The affected architecture document.
2. The relevant ADR, or add a new ADR when the decision is significant.
3. The technical-debt and roadmap entries when risk or sequencing changes.
4. Diagrams and project inventories when runtime topology changes.

Do not place credentials, connection strings, API keys, or deployed secret values in this documentation.