# Reservation event slugs: implementation handoff

Status: Implemented in source; production index application and data backfill
remain operational release gates.

## Outcome

Give each reservation event a channel-unique, title-derived slug and use
`/reservations/<slug>` for public links. Add a public lookup by slug; retain
calendar-event IDs as the internal identity for admission and existing API
consumers. The BackOffice editor allows an administrator to adjust the slug.

Slug uniqueness is scoped to the owning channel, so different channels may use
the same slug. Changing a slug intentionally invalidates the previous slug
URL. Calendar titles need not be unique and later title edits do not silently
change the slug. Existing ID URLs continue to work.

## Current Evidence

- `frontend/morwalpizvideo.client/src/routes/config.tsx`,
  `routes/reservations/loader.ts`, and `routes/home/Component.tsx` route and
  link by slug, while retaining ID lookup and ID-to-slug redirects.
- `MorWalPizVideo.ServerAPI/Controllers/ReservationEventsController.cs`
  exposes anonymous list and ID detail reads, gated by the feature flag and
  configured public channel. Detail also checks publication and a live,
  same-channel calendar source. Mine and submission use the ID and public
  account authentication; submission also requires CSRF.
- `MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs` maps public
  `Id` to `CalendarEventId`, not the aggregate ID.
- `MorWalPizVideo.Domain/ReservationEventService.cs` reconstructs an entire
  aggregate when saving configuration; it now derives/preserves the slug,
  checks per-channel collisions and uses revision CAS. The Mongo and mock
  repositories both implement channel/slug lookup and duplicate enforcement.
- `MorWalPizVideo.BackOffice/Controllers/ReservationEventsController.cs`
  and `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`
  own scoped configuration and its editable draft. The editor now distinguishes
  slug conflicts from stale revisions.
- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs` defines
  the unique channel/calendar and partial channel/slug indexes; applying the
  slug index remains a separate operational step. The BackOffice controller
  offers a permission- and channel-scoped cursor backfill endpoint.
- `MorWalPizVideo.Domain/BlogService.cs` has title-to-ASCII slug generation
  and validation as prior art, but its helper is private and its publication
  policy differs. `frontend/morwalpizvideo.client/src/utils/seo.tsx` currently
  uses the actual pathname as canonical.

## Implemented Design

1. Add nullable, persisted `slug` to the reservation aggregate. Missing means
   a legacy event, not an empty slug. Every new or migrated event receives a
   nonempty canonical slug; ordinary saves preserve it unless the admin
   explicitly edits it. A published or unpublished event reserves its slug.
2. Derive a suggested slug from the calendar title once, using invariant
   lowercase, Unicode decomposition and accent removal, non-ASCII-alphanumeric
   runs replaced with hyphens, trimmed edges, and a 120-character limit, as
   in the blog prior art. A title yielding no usable characters requires admin
   input; migration uses the deterministic ID-based fallback below. Validate
   user input server-side as 1–120 lowercase ASCII letters/digits with optional
   internal hyphens, and no leading/trailing hyphen. Trim and lowercase before
   validation; do not silently rewrite invalid manual input.
3. Reserve all 24-character hexadecimal strings against use as slugs. Calendar
   IDs are Mongo ObjectIds (`MorWalPizVideo.Models/Models/BaseEntity.cs`), so
   this prevents ambiguity with existing public ID URLs.
4. Enforce per-channel uniqueness with a Mongo unique index on
   `(channelId, slug)` and a partial filter for string-valued slugs, after
   confirming the actual provider supports that exact index/filter. Missing
   legacy values are omitted from BSON, not serialized as null or empty. The
   database is the concurrency authority; a lookup before save may improve
   feedback but cannot replace the index. On insert or replacement, translate
   duplicate slug errors to a specific `slug_conflict` HTTP 409; preserve
   existing event-identity and revision conflict handling. Do not mask
   unrelated Mongo errors. Mongo and mock repositories enforce the same
   per-channel rule.
5. Add a distinct anonymous `by-slug` detail route to ServerAPI and its shared
   client. Look up by slug, then apply the same configured-channel,
   publication and live calendar-source rules as the existing detail. It must
   not search only the first 20 discovery results. Retain the current ID
   endpoint and mutation endpoints, and return the calendar ID in the public
   DTO. Add the slug to public and admin detail/summary DTOs and shared models.
6. Route the existing public page by a single identifier segment. A
   24-hexadecimal identifier uses the ID detail endpoint; otherwise use the
   slug endpoint. After a successful legacy ID lookup, redirect to its current
   slug when present, preserving query parameters; keep rendering by ID while
   a legacy slug is absent. New homepage links use the slug, falling back to
   the ID during migration. Preserve login return navigation, public-only SSR,
   no-store, capacity behavior, and use the returned calendar ID for private
   requests. Ensure canonical metadata points to the slug URL after redirect.
7. In BackOffice show a labeled slug field, its suggested title-based initial
   value and the resulting public path. Persist through the existing
   configuration save and CAS revision; preserve unsaved drafts on failure.
   Distinguish duplicate-slug 409 from stale-revision 409 by error code and
   display actionable field feedback. Warn that changing a saved slug breaks
   old slug links. Do not implement aliases or redirect history in this slice.

## Impacted Projects

- Models, Domain and Contracts: persistence, uniqueness, DTOs and lookup.
- ServerAPI and BackOffice: public lookup and scoped administration.
- BackOffice.Tests: domain, host, Mongo and index-manifest coverage.
- `frontend/fe-packages/models` and `services`: shared API types/transport.
- `frontend/morwalpizvideo.client` and `frontend/back-office-spa`: routing,
  discovery and editing; other shared-package consumers require build
  compatibility verification but no intentional behavior change.
- Mongo index operations and deployment runbook: unique index, backfill and
  coordinated release; no topology change.

## Impacted Files

### Modify

- `MorWalPizVideo.Models/Models/ReservationEvent.cs`: optional persisted slug.
- `MorWalPizVideo.Domain/ReservationEventService.cs`: normalization,
  configuration, conflict translation and published slug resolution.
- `MorWalPizVideo.Domain/ReservationEventSlug.cs`: title normalization,
  canonical validation and deterministic migration suffixes.
- `MorWalPizVideo.Domain/Interfaces/IReservationEventRepository.cs` and
  `MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs`: indexed
  lookup and atomic duplicate handling in Mongo and mock implementations.
- `MorWalPiz.Contracts/Contracts/ReservationContracts.cs` and
  `MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs`: additive
  request/response fields and mapping.
- `MorWalPizVideo.ServerAPI/Controllers/ReservationEventsController.cs`:
  gated anonymous slug lookup.
- `MorWalPizVideo.BackOffice/Controllers/ReservationEventsController.cs`:
  slug configuration, admin DTO mapping and bounded backfill endpoint.
- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs`:
  unique partial index manifest entry.
- `frontend/fe-packages/models/src/reservations.ts`,
  `frontend/fe-packages/services/src/endpoints-frontend.ts`,
  `frontend/fe-packages/services/src/reservationService.ts`, and
  `frontend/fe-packages/services/src/index.ts`: additive contract and client.
- `frontend/morwalpizvideo.client/src/routes/config.tsx`,
  `src/routes/reservations/loader.ts`, `src/routes/home/Component.tsx`:
  slug links, routing and legacy redirects. Adjust
  `src/utils/seo.tsx` was unnecessary because canonical metadata already uses
  the current route pathname after legacy redirects.
- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`:
  slug draft, warning and field-level conflict handling.
- `MorWalPizVideo.BackOffice.Tests/Features/ReservationEventTests.cs`,
  `ReservationEventEndpointTests.cs`, `ReservationEventMongoTests.cs`, and
  `MongoIndexOperationsTests.cs`: targeted behavioral and index tests.
- `frontend/fe-packages/services/src/reservationService.test.ts`,
  `frontend/back-office-spa/src/routes/reservationEvents/routes.test.tsx`,
  `frontend/morwalpizvideo.client/src/routes/reservations/Component.test.tsx`,
  `src/routes/reservations/loader.test.ts`, and applicable route/home tests:
  affected client behavior.

### Add

- A focused public reservation loader test beside
  `frontend/morwalpizvideo.client/src/routes/reservations/loader.ts`.
- No migration script or startup backfill. Use the existing BackOffice
  channel-scoped endpoint to assign slugs in bounded, resumable batches.

### Generated/Migration

- Additive Mongo `slug` values and unique partial index; no EF migration.

### Documentation

- Update `docs/architecture/adr/ADR-035-public-event-reservations.md`,
  `docs/architecture/backend.md`, `docs/architecture/frontend.md`,
  `docs/architecture/mongo-operations.md`, the existing reservation delivery
  record, and this handoff with actual rollout and evidence.

### Verify Only

- `frontend/morwalpizvideo.client/src/routes/account/ReservationHistory.tsx`
  and existing private account routes: unchanged ID-based semantics.
- Both API composition roots, current CI/deployment workflows, provider index
  and shard constraints, and all shared-package consumers.
- `frontend/morwalpizvideo.client/DESIGN.md`; no public-client `PRODUCT.md`
  was found. BackOffice existing components are its visual authority.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Add anonymous slug read; retain all ID routes and response semantics. |
| Frontend/UI | Home links and loader use slug; add admin input and feedback; no redesign. |
| Database/Data | Add field, backfill and unique index; preserve entire aggregate and revision. |
| Contracts/Models | Additive nullable slug while rolling out; retain calendar ID. |
| Authentication/Authorization | No change; existing scoped admin permissions and public account/CSRF rules remain. |
| Validation | Canonical format, same-channel duplicates, reserved ID-shaped slug, input length and concurrent writes. |
| Cache | Reservation responses remain no-store; no cache tags or eviction changes. |
| Configuration/Secrets | No new secret or flag required; existing feature and Hangfire gates remain. |
| Logging/Telemetry | Log migration counts and conflicts without attendee PII; propagate unexpected failures. |
| Background Jobs | No new job; retention must continue safely, except the bounded migration write freeze. |
| Deployment/Operations | Provider index verification, write quiescence, backfill and coordinated host upgrade are release gates. |
| Backward Compatibility | Old ID links and ID APIs stay valid; old slug links break on explicit slug change; mixed old/new writers are unsafe. |

## Reuse Opportunities

Reuse `ReservationEventService`, existing repository CAS, the Mongo index
manifest, channel/feature checks, DTO mapping, shared transports, account
session/CSRF, admin form/draft patterns and reservation fixtures. Follow the
blog slug algorithm without coupling reservation lifecycle to blog publication.

## Risks

| Rank | Cause and affected surface | Mitigation and verification signal |
| --- | --- | --- |
| High | Old binaries reconstruct or replace aggregates without slug, including admission and retention; a backfill can be erased. | Quiesce all reservation writers/jobs, deploy both compatible hosts, confirm old instances are gone before index/backfill; test mixed-version failure and rehearsal. Never roll back to old writers against migrated data. |
| High | Provider may not support the per-channel partial unique index or its shard restrictions. | Verify exact index and concurrent duplicate rejection on the deployed provider before activation; stop release if unsupported rather than weakening channel-scoped uniqueness. |
| High | Backfill races or overwrites attendance/PII. | Freeze all reservation mutations or use revision CAS per aggregate; do not replace stale snapshots. Verify revisions, counts and request hashes before/after; rerun safely. |
| Medium | Collision with legacy ID route or another event in the same channel. | Reserve ObjectId-shaped slugs; channel index; test same/different-channel conflicts and ID resolution. |
| Medium | Slug edit breaks shared links. | BackOffice warns that the previous URL stops working; old ID URLs remain usable. Alias support is intentionally excluded. |
| Medium | Anonymous lookup leaks unpublished or cross-channel data. | Reuse detail's existing scope and publication checks; negative host tests. |
| Low | Canonical/SSR or login return navigation diverges after redirect. | Route tests and browser evidence on direct slug, ID, query and login flows. |

No new external integration is introduced. Existing public-account,
Hangfire, and provider release risks remain in ADR-035.

## Technical Debt

- Generic duplicate insert result and broad 409 UI classification are tightly
  coupled to this feature and must be refined here.
- Alias history, bulk slug administration, global SEO overhaul and unrelated
  reservation cleanup are deferred; none is a prerequisite.
- Existing production account/CSRF and index activation blockers remain open.

## Implementation And Verification

1. Implemented an optional BSON slug with channel-scoped repository lookup and
   mock parity. New configuration derives a title slug, preserves it across
   unrelated saves, and reports invalid or already-used slugs explicitly.
2. Added `reservationevents_channel_slug.unique`, a partial unique
   `(channelId, slug)` index. The current Mongo provider's support and
   production index application have not been verified.
3. Added a public no-store `GET
   /api/v1/reservation-events/by-slug/{slug}` endpoint, preserving ID lookup
   and ID-based reservation submissions. Admin configuration owns the slug.
4. Added public links and a legacy-ID redirect, plus BackOffice slug editing,
   path preview, invalidation warning and duplicate-slug field feedback.
5. Added a permission- and channel-scoped `POST
   /api/v1/reservation-events/migration/backfill-slugs` operation. It processes
   up to 100 events per page, uses the current title plus deterministic
   calendar-ID suffix, resolves channel-local collisions with numeric suffixes,
   advances with a cursor and updates only the slug using revision CAS.
6. Focused validation performed:
   - `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false` — passed.
   - `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~ReservationEventTests|FullyQualifiedName~ReservationEventEndpointTests|FullyQualifiedName~ReservationEventMongoTests|FullyQualifiedName~MongoIndexOperationsTests"` — 66 passed, 3 Mongo integration tests skipped because `RESERVATION_TEST_MONGO_URI` was not configured.
   - `yarn --cwd frontend workspace @morwalpizvideo/services test --passWithNoTests=false --run src/reservationService.test.ts src/apiTransport.test.ts` — 15 passed.
   - `yarn --cwd frontend build:shared` — passed.
   - `yarn --cwd frontend workspace morwalpizvideo.client test --passWithNoTests=false --run src/routes/reservations/Component.test.tsx src/routes/reservations/loader.test.ts` — 7 passed.
   - `yarn --cwd frontend workspace morwalpizvideo.client build` — passed.
   - `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run src/routes/reservationEvents/detail/Component.test.tsx src/routes/reservationEvents/routes.test.tsx` — passed.
   - `yarn --cwd frontend workspace back-office-spa build` — passed.
7. Provider-specific index audit/application, production backfill, real
   browser/SSR verification, public-account deployment gates, and Hangfire
   operation remain release checks. No browser capture was available in this
   environment.

## Testing Strategy

- Domain/unit: accent and punctuation normalization, empty and overlength
  titles, manual malformed and reserved slugs, title rename stability,
  unchanged slug preservation and distinct conflict versus stale revision.
- Backend host/contract: anonymous slug lookup beyond the 20-item list;
  unpublished, missing source and cross-channel 404; feature disabled;
  permissions, no-store, duplicate 409 and unchanged ID/account/CSRF paths.
- Mongo integration: two independent clients racing create and rename to the
  same slug, including cross-channel reuse; actual unique partial index with
  multiple legacy missing values, replacement duplicates, and CAS retries.
  Verify index creation and enforcement on the actual production-compatible
  provider, not only local Mongo.
- Migration: duplicates, missing/empty/invalid titles, idempotent rerun,
  interrupted run, concurrent modification rejection, request/slot/form
  preservation, and legacy ID-shaped data audit.
- Shared services and UI: endpoint encoding, correct transport, slug and ID
  loader behavior, ID redirect/query preservation, homepage fallback during
  rollout, slug conflict versus revision conflict, draft retention, and
  unchanged admission with calendar ID.
- End-to-end: direct visit, homepage navigation, login return, request creation,
  unpublish and explicit slug change. Verify keyboard, associated labels,
  accessible error announcements and mobile/desktop layouts.
- Impeccable implementation lens: refinement, not redesign; public reservation
  and BackOffice editor are **Operate** surfaces. Use the existing public
  `DESIGN.md` and BackOffice conventions; the narrowest applicable workflow
  is `harden`. Capture the editor and public page at mobile and desktop and
  check keyboard/focus, feedback, and responsive overflow. No new design
  artifact is required.

## Migration And Rollback

1. Inventory all reservation aggregates, duplicate/invalid existing slug
   values and non-ObjectId calendar IDs. Back up according to existing privacy
   and retention policy; do not put attendee data into migration logs.
2. During a coordinated maintenance window stop public admissions, admin
   reservation writes, retention and every old API/job instance. Deploy
   compatible slug-preserving binaries for both hosts, but keep reservation
   writes and retention paused until after index creation and backfill.
   Preserve existing ID reads and no-store behavior.
3. Audit and create the provider-supported unique partial index. Verify the
   exact definition and actual same-channel duplicate rejection plus
   cross-channel reuse; stop if this cannot be proven. No release or backfill
   is authorized by manifest presence alone.
4. Use the channel-scoped BackOffice endpoint
   `POST /api/v1/reservation-events/migration/backfill-slugs?pageSize=100`
   and pass the returned opaque `nextCursor` on each subsequent call. The
   operation generates title-plus-calendar-ID slugs, resolves collisions with
   numeric suffixes, uses CAS and changes no request/form/slot data. It skips
   already assigned values and can resume after an interruption. Audit zero
   missing/duplicate slugs and compare aggregate counts and
   request/form/slot integrity before resuming writers.
5. Deploy the new public and admin clients after the new API is available;
   verify ID links, slug links, index, retention, and account/CSRF before
   restoring traffic. Existing feature activation gates remain mandatory.
6. If needed, revert only clients to ID links while retaining both upgraded
   APIs, slug data, index, history and retention. Rolling back API binaries to
   versions that discard the field is unsafe; use a forward fix or a separately
   reviewed maintenance recovery. Never restore expired personal data.

SQLite, auth, cache and configuration migrations are not needed.

## Decisions Confirmed

- Slug uniqueness is channel-scoped. Different channels may use the same slug.
- Editing the slug invalidates the old slug URL; no alias history is retained.
