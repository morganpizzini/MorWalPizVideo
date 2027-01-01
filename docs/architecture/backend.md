# Backend Architecture

## Composition

Each API is an independent ASP.NET Core host. Startup selects feature flags, configuration providers, authentication, repositories, services, health checks, and middleware.

Production persistence uses MongoDB, PostgreSQL, or SQL Server according to the independently owned host. Development/test may select code-initialized mock repositories through the Domain-owned `IMockScenarioLifecycle`; the default is `Primary`, with named scenario selection from startup configuration and fixture overrides. Mock selection is rejected outside Development or Test, and production registrations construct external providers only when mock mode is off.

## Request Flow

```mermaid
sequenceDiagram
    participant Client
    participant Controller
    participant App as Application service
    participant Repo as Repository interface
    participant Store as relational/document database or mock
    Client->>Controller: Versioned DTO request
    Controller->>Controller: Authenticate and validate
    Controller->>App: Execute use case
    App->>Repo: Focused query or mutation
    Repo->>Store: Database operation
    Store-->>Repo: Entity/result
    Repo-->>App: Domain result
    App-->>Controller: Response model
    Controller-->>Client: DTO or Problem Details
```

Focused services for content, catalog, shop, forms, insights, links, and publishing are now in place. High-impact BackOffice paths (`ShortLinksController`, `VideosController`, `CompilationsController`) are service-based and covered by focused dependency tests; remaining legacy controller migrations proceed incrementally. `DataService` and `IGenericDataService` remain compatibility surfaces for controllers not yet migrated.

BackOffice's common video-read helper uses the validated channel context for
content retrieval and a bulk channel-read authorization overload. Access-profile
and ownership reads are constant per nonempty bulk call, not per video; each
record still requires selected-channel owner/reference membership. The scalar
operation shares those rules, including effective impersonated identity and
API-key behavior. A live canonical short-link overlay queries only returned
aggregate document IDs, preserving freshness after isolated link edits even
when the indexed content cache is warm. Routes, contracts, ordering, and mutation
authorization are unchanged. Local regression evidence passed; deployed
real-provider latency measurements remain open.

Video enrichment/refresh fetches attached reference IDs, not thumbnail IDs,
and preserves attachment order, categories, channel IDs, creation timestamps,
and references absent from provider results. Provider-owned aggregate metadata
is refreshed only for one reference whose ID equals the aggregate `ContentId`,
the identity created by single import. Editorial aggregate text/URL/thumbnail
is otherwise retained; presentation cardinality does not transfer ownership
of that text. Video mutations also reset calendar memory entries and purge the
calendar output tag because reference count and URL affect enriched destinations.
Append/compensation invalidation reports degradation through the existing
cache helper, including when compensation cannot remove the persisted append.

## Public Accounts

ServerAPI public accounts are a separate Domain-owned boundary backed by `PublicAccount` and `PublicAccountSession` collections. The dedicated cookie scheme revalidates the hashed session token and account security version on each authenticated request. Controllers expose only Contracts DTOs; registration, login, profile mutation, and logout require CSRF validation, while existing anonymous content and push routes remain unchanged.

The BackOffice global account directory includes email only for callers with
`publicaccounts.view`. Channel-scoped interaction details include email for
callers with `blog.interactions.view` or `portalaccess.manage`. Neither
response includes credentials.

BackOffice separately authorizes public-account disable and permanent delete.
Disable is idempotent and invalidates subsequent session validation. Immediate
administrator deletion disables the account, calls FreezerAnalysis's protected
erasure endpoint, removes private account-owned data, anonymizes retained shared
contributions, then removes the account record last. Self-service deletion
disables access and queues durable recovery-email work; SMTP acceptance starts
the configured retention period (seven days by default). A BackOffice Hangfire
job claims due requests and retries incomplete cleanup. Recovery is allowed
only before the deadline and before a deletion claim. Feature activation
requires protected token-key and Freezer service configuration; recurring
processing additionally requires production Hangfire configuration. Cleanup is
not atomic across stores, and already-running writers may race with erasure.
Profile updates use targeted fields rather than whole-account replacement.
No production deployment or data deletion is claimed.
See the [lifecycle handoff](../feature-handoffs/public-account-bulk-lifecycle-handoff.md).

ServerAPI registration now creates a pending account without a session; new
accounts require email confirmation before login or session validation. Legacy
accounts retain access and receive confirmation prompts. Domain owns separate
hashed reset/confirmation tokens and atomic Mongo/mock issuance and consumption.
Password reset increments the security version; normalized email changes clear
both token purposes and the confirmation binding.

ServerAPI owns a bounded, best-effort account-mail worker and configured SMTP/mock
adapter. Four anonymous, CSRF-protected account-mail POST endpoints have no-store
responses and mandatory independent rate limits. Closed site identifiers select
fixed trusted origins; no caller-supplied redirect URL is accepted. Freezer's
separate registration/session path is preserved. See
[ADR-031](adr/ADR-031-public-account-mail-confirmation.md) and the
[account delivery record](../features/accounts-and-channels.md#password-recovery-and-email-confirmation).

The deletion-recovery notification is separate from the lossy account-mail queue:
Mongo stores retry/lease state and only a hash of the deterministic, request-bound
recovery token. The token key must be stable and protected while requests are
pending. Email history redacts recovery links. SMTP acceptance, not inbox
delivery, establishes the retention start. See
[ADR-036](adr/ADR-036-recoverable-public-account-erasure.md).

## Public Event Reservations

BackOffice owns channel-scoped reservation configuration, publication, attendee
reads and moderation. ServerAPI owns anonymous published-event discovery and
account-owned request creation, request history and answer edits. The hosts do
not reference one another. The public account scheme supplies the owner claim;
unsafe account calls require the existing CSRF pair and reservation responses
are no-store.

An owner can revoke a pending or accepted request from profile history through
the public-account scheme and CSRF contract. The event's additive
`withdrawalLimitDays` setting defaults to zero for legacy documents; zero has
no time cutoff, while positive values close revocation at the configured number
of 24-hour days before slot start. The domain service rechecks account ownership,
retention, request revision, status and current event policy on each CAS attempt.
Revocation uses `Revoked`, releases active capacity and preserves request
history and lifetime counts. BackOffice exposes the per-event setting.

`ReservationEvent` is an independent bounded Mongo aggregate keyed uniquely by
channel and calendar-event ID. Its canonical slug is unique per channel and
has a separate partial unique index so legacy records without slugs remain
readable. BackOffice can edit slugs and offers a bounded, cursor-based
revision-CAS backfill for legacy reservation aggregates. Pending and accepted
requests both consume capacity. Domain mutations use revision
compare-and-set replacement so submission, moderation, configuration and
expiry cleanup cannot overwrite one another silently. Event-owned question
IDs and versions protect answer edits from source-form replacement; slots
retain immutable start/end instants after creation. The mock repository
mirrors query and CAS semantics.

Each slot has additive `overbooking` capacity, defaulting to zero for legacy
documents. Admission and configuration validation enforce regular capacity plus
overbooking under the same aggregate CAS; old configuration clients that omit
the field preserve the saved allowance. Public `remaining` reports regular
places until those fill, then reports `1` while overbooking capacity remains,
and `0` when the combined capacity is full. Discovery uses the same combined
eligibility rule without exposing the allowance or exact overbooking count.
Admin projections include actual active occupancy and total admission
remaining.

Administrators may add accepted manual attendees through the channel-scoped
BackOffice mutation while the event is unpublished. The saved versioned form
and slot validation, lifetime limit, retention, and CAS apply; manual origin
and server-derived submitter are stored separately from account ownership.
Manual entries are excluded from public account history and public DTOs.
Creation is gated on the existing reservation and Hangfire prerequisites.

The aggregate `revision` remains the concurrency/CAS token for every write.
`ConfigurationRevision` is separately initialized at `1` and changes only for
material attendance settings or publication changes; attendance activity and
no-op configuration saves do not change it. New BackOffice clients use this
token to avoid treating attendee activity as a conflicting settings edit while
still committing through aggregate CAS. `formVersion` remains the stale-answer
guard. See [ADR-035](adr/ADR-035-public-event-reservations.md) and the
[overbooking and attendance delivery record](../feature-handoffs/reservation-overbooking-attendance-handoff.md).

ServerAPI provides a no-store public slug lookup constrained to the configured
channel and published events with a live same-channel calendar source. Public
reservation links use slugs; calendar-event IDs remain the identity for
reservation requests and existing ID-based API routes. Changing a slug makes
the previous slug URL unavailable.

The public list performs an availability-aware Mongo aggregation and returns at
most 20 events, excluding expired/started/full slots and missing or
cross-channel calendar sources. Personal history uses an account-filtered
aggregation with an opaque cursor and page bound. The configured channel ID is
the only public discovery scope; no reservation DTO exposes another
attendee's account details or answers.

Expired request records are removed by the BackOffice Hangfire retention job;
slot and event lifetime counters remain. Publication requires both
`FeatureManagement:EnablePublicEventReservations` and `FeatureManagement:EnableHangFire`.
Keep reservation flags disabled until the unique and query indexes are audited
against the actual Mongo provider and the deployed public-account
authentication/CSRF flow is proven. The local admission limiter is
process-local, not distributed abuse protection. See
[ADR-035](adr/ADR-035-public-event-reservations.md) and the
[delivery record](../feature-handoffs/public-event-reservations-handoff.md).

## Platform email history

ServerAPI and BackOffice record safe email outcomes in the Domain-owned
`emailHistory` collection after provider calls. BackOffice owns the no-store
history API and a permission-gated test-send endpoint that uses the configured
SMTP service without writing to `emailHistory`; no public history or test-send
endpoint exists. Both hosts register the Domain-owned `IEmailSender` through
`AddEmailDelivery` after Key Vault loading. The single MailKit implementation
uses implicit TLS for port 465 and required STARTTLS for other TLS ports;
each send owns its client. Both select `PublicAccount:Mail:Smtp` when present,
otherwise the complete legacy `Newsletter:Smtp` section, without merging fields.
Newsletter and account senders are feature adapters to the same service; account
options retain trusted origins, not another SMTP configuration. Templates,
queue/retry policy and history remain owned by their current workflows.
Mock adapters delegate to one shared transport fake per host.
BackOffice's `GET /api/development-diagnostics/configuration` reports the
effective SMTP host, port and SSL flag from the resolved sender options, plus
presence flags for username, password and sender address; credentials and
mailbox addresses are not returned. Its existing Development + EnableDev
gate remains mandatory.
History writes are best-effort and never cause SMTP retries.
Records may be missing, and provider acceptance is not delivery. See
[ADR-032](adr/ADR-032-platform-email-history.md).

## Shooter Workshop boundary

The Workshop is an additive ServerAPI/Domain feature under `/api/v1/workshop`. It
uses the existing public-account cookie scheme, derives ownership from the
`ClaimTypes.NameIdentifier` claim, applies CSRF validation to unsafe account calls,
and keeps all repository queries account-filtered. It does not reuse BackOffice
RBAC, API keys, channel scope, or the BackOffice SPA.

Workshop commands append complete immutable operation bundles and rebuild the affected
firearm, physical-component, ammunition-stock, and allocation projections with
optimistic revisions. The ledger is authoritative; projections are disposable and
reconciliation repairs projections without modifying historical facts. The operation
service owns cross-document invariants, idempotency, correction links, projection
status, and bounded replay. MongoDB transaction support is not assumed.

Workshop feature-owned index definitions are included in the executable
`MongoIndexOperationsService.Manifest`, which BackOffice attempts through its
post-deploy initializer. BackOffice has no Workshop controller, service,
repository, authorization, UI, or product workflow. Index failures are
returned to the deployment caller but do not gate deployment or Workshop
traffic; operators can inspect and remediate actual state through the existing
audit/apply surface.

## FreezerAnalysis API

`FreezerAnalysis.Api` is an independent .NET 11 host for the FreezerAnalysis application. It composes the existing `IPublicAccountService` against the platform account database and uses the separate `FreezerAnalysis:ApplicationDatabaseName` for feature collections. Startup rejects missing or colliding database configuration. Its `freezer_account_session` cookie is host-only and distinct from ServerAPI's account cookie; users authenticate independently at this host rather than relying on cross-host cookie sharing. Unsafe account/session requests require the feature's CSRF cookie/header pair.

Production authentication and repositories are the defaults. The host uses the shared `FeatureManagement:EnableMock` and `FeatureManagement:EnableDev` flags, with Development defaults selecting development authentication and the in-memory feature repository without MongoDB. Request-facing repositories and feature services are scoped; Mongo/blob clients and database accessors remain singleton infrastructure. Mock mode is rejected outside Development/Test. The host owns the feature's import, draft, freeze, field-event, and artifact endpoints; it does not reference ServerAPI or BackOffice.

Shooter identities are account-owned records in the FreezerAnalysis database. A revision-checked account/match/result mapping links a published participant result to one identity without modifying the shared immutable score fact. Exact normalized names and explicitly supplied aliases only suggest candidates; the user must confirm every mapping. Profile and draft identity references are validated against the current account. This is intentionally not a cross-account identity-sharing or licensing workflow.

The [2026-10-24 API consistency audit](api-consistency-audit.md) consolidates the common standard, source-verified exceptions and bounded correction order. In particular, focused service registration does not prove that duplicated form submission invariants or all mock-mode controller dependencies are aligned.

## Persistence

### Blog media deletion boundary

BackOffice blog image deletion is channel-scoped and permission-checked. The aggregate
persists `PendingImageDeletionIds` before deleting the exact server-resolved key from the
configured page container, then removes metadata with an expected-revision replacement.
Unrelated writers preserve markers; saves reject references and whole-post deletion waits
for recovery. Provider retention, versions, snapshots, CDN and browser copies require
operational verification before permanent-erasure claims.

### MongoDB

- `BaseRepository<T>` implements generic CRUD.
- Specialized repository interfaces identify collections and feature queries.
- Updates commonly replace complete documents.
- Source-managed Mongo index audit/apply operations exist via BackOffice (`MongoIndexesController`, `MongoIndexOperationsService`). BackOffice initializes the complete shared-platform manifest only through the API-key- and scope-protected post-deploy endpoint; the GitHub ZIP deployment calls it after deployment and reports failures without blocking the pipeline. Startup does not create shared-platform indexes; mock mode returns an explicit unavailable response. ServerAPI and ShortLinks do not create or verify indexes at startup. See [ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md).
- `BsonIgnoreExtraElements` supports additive compatibility for many entities.
- QuickLinks link kinds are numeric persisted/API enum values. Preserve existing
  assignments and append new kinds only; the YouTube kind is `5`, while
  generic Video remains `4`.
- User lookups must use the repository ID path, which supports legacy BSON `ObjectId` and string `_id` values; do not apply string operators such as `ToLower()` to `User.Id` in Mongo predicates.

Full collection materialization and in-memory sorting/filtering bypass Mongo indexes. New repository methods must push predicates, projections, ordering, limits, and atomic updates into MongoDB.

### Azure SQL

The standalone Shooting Range API uses EF Core and the SQL Server provider for
Azure SQL Database persistence. Its write repositories share a guarded
transaction that acquires the provisioned Range guard row with
`UPDLOCK, ROWLOCK` before reading domain state and committing changes. SQL
Server schema changes are versioned EF migrations and are applied explicitly,
never automatically during ordinary API startup. Shooting Range does not
require MongoDB at runtime.

### Mock Data

Current mock repositories are code-initialized, in-memory entity collections loaded through the `IMockScenario`/`PrimaryScenario` abstraction, not JSON files. They support deterministic local behavior without MongoDB. External integrations also need fake implementations so full workflows can run offline. See [Development](development.md).

### SQLite

VideoImporter uses EF Core SQLite for local settings, tenant state, and scheduling. Schema changes require forward and rollback-aware migrations and must preserve existing local databases.

### VideoImporter channel settings

BackOffice owns the channel-authoritative `videoImporterChannelSettings` aggregate. Its versioned JSON payload is client-owned opaque data; the repository reads and atomically upserts by the channel resolved from `X-Channel-Id`. The unique `channelId` index is source-managed in `MongoIndexOperationsService` and applied through the post-deploy endpoint described in [ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md); duplicate audit and actual index verification remain operational safeguards, not deployment gates.

The v1 importer snapshot allowlists application name, default hashtags, languages/disclaimers by language code, and publish schedules by value. SQLite remains a tenant-filtered working cache; the importer writes remotely before projecting acknowledged values in one local transaction. Bootstrap credentials, channel selection, social tokens, history, machine paths, and local row IDs are excluded. See [ADR-021](adr/ADR-021-video-importer-channel-settings.md).

## Authentication And Authorization

### BackOffice

- JWT bearer is the principal scheme.
- JWT bearer remains the authentication scheme for the API, and its handler can read the secure `auth_token` cookie.
- BackOffice browser clients use that cookie only; the SPA does not persist or emit a JWT Bearer token.
- Selected machine endpoints use the `ApiKey` scheme.
- Anonymous access must be explicit and limited to genuine bootstrap/login/submission cases.
- `POST /api/auth/validate` preserves its existing `userId` response and returns normalized, expanded `effectivePermissions`, resolved from direct permissions union active `UserGroup` memberships. This cookie-backed response is the SPA route-guard authority; localStorage is never an authorization source.
- Domain security owns lowercase-invariant, cycle-safe, transitive permission expansion through an explicit mapping. Each declared `<resource>.manage` implies only its reviewed sibling capabilities. Specialized implications are `users.permissions.manage`, `videos.import`/`videos.translate`/`videos.publish`, `forms.responses.view`, and `insights.scan`; `images.manage` has no update leaf and `diagnostics.view` is standalone. Leaves never imply parents, siblings, or other resources.
- `backoffice.manageall` remains the global evaluator/frontend bypass and materializes only `backoffice.access`, not every catalog permission. Persisted parent grants require no migration; auth validation and RBAC summaries expose implied leaves in their existing effective-permission arrays.
- RBAC owns Mongo `UserGroup` documents and the many-to-many relationship represented by user `GroupIds`. Legacy `Role` and `CanAccessBackoffice` data remain readable, with the latter mapped to canonical lowercase `backoffice.access`.
- `backoffice.access` is limited to login and BackOffice entry. RBAC user-list and detail reads require `users.view`; user lifecycle mutations require their corresponding `users.create`, `users.update`, or `users.delete` leaf; group CRUD, memberships, and direct-permission assignments require `users.permissions.manage`. `users.manage` implies these reviewed user-administration capabilities, and `backoffice.manageall` remains the global override.
- `AllowUser` supports `group:` and `perm:` tokens as well as unprefixed OR semantics, and all group/permission comparisons use lowercase invariant normalization.

### Channel tenancy

BackOffice channel selection is explicit. `GET /api/channels/accessible` returns the channels accessible to the effective identity (owned channels for contributors, full access for administrators); scoped resources require `X-Channel-Id`. `GET /api/channels` and channel creation are global administration operations requiring `channels.admin`; `backoffice.manageall` remains the global override. The scope middleware returns `400` with `channel_context_required` when the header is missing, and `404` with `channel_context_unavailable` when the channel is unknown or inaccessible. API-key principals are additionally restricted to their persisted `ApiKey.ChannelId`; a binding mismatch is `404`.

`ChannelsController`'s `GetChannel`/`UpdateChannel`/`RemoveChannel` and logo operations manage the channel identified by the route `id` itself, so they authorize via `IVideoAuthorizationService.CanManageChannelAsync` (role or ownership of that channel) instead of `RequireChannelScope`/`X-Channel-Id`. The SPA self-service route resolves only the selected accessible channel and reuses these ownership checks; it cannot choose an arbitrary ID or change ownership/identity. User channel assignment (`PUT /api/rbac/users/{id}/channels`) is restricted to `backoffice.manageall` and is blocked during impersonation.

The Mongo document `Id` is display/navigation metadata; `ChannelId` remains the
stable tenant and route key. Optional `YTChannelId` stores the editable external
YouTube binding and falls back to `ChannelId` for legacy records. Channel edits
do not transfer tenant ownership, content, API-key bindings, or scan history.
YouTube scans use the effective external binding but persist attribution and
history against the stable tenant key. The legacy stored Studio URL is not
authoritative; shared responses derive it from the effective binding.

The effective impersonated target identity is used for channel ownership and content authorization, while the actor remains the audit and CSRF identity. Administrators can select any channel; normal users are limited to owned channels. Video collaborators retain read access but not mutation access. Compilation management is channel-scoped, but readable videos from other accessible channels may be included. Public compilation URLs are anonymous and globally resolved, so their route and output cache vary by URL rather than administrative channel.

Affiliate `Product` and `ProductCategory` documents are channel-scoped.
BackOffice `/api/products` and `/api/productcategories` require
`X-Channel-Id`; the channel is resolved by `RequireChannelScope` and is never
accepted from a create or update payload. Product category references are
validated against the same channel, and title uniqueness is enforced per
channel. `DigitalProduct` and `DigitalProductCategory` remain shop-owned and
are intentionally excluded.

Editorial production cards are BackOffice-owned, private, channel-scoped
documents in the dedicated `editorialProductionCards` Mongo collection. Their
API uses the existing `RequireChannelScope` boundary and explicit Contracts
DTOs; card state changes do not publish content or mutate the public ServerAPI
surface. References to insight/content records remain additive and must be
validated against the selected channel before the workflow is expanded beyond
manual card editing.

BackOffice also exposes `POST /api/products/bulk` for up to 100 product rows
and `POST /api/products/categories/bulk` for one category merge operation over
selected products. Both return per-row outcomes and preserve the existing CRUD
contracts. See [BackOffice product bulk operations](../products-bulk-operations.md)
for the CSV schema and request/response details.

Existing affiliate documents may deserialize with a missing `ChannelId` for
backward compatibility, but they are not visible to scoped or public queries.
The manual migration in [affiliate catalog backfill](operations/affiliate-catalog-backfill.md)
is a deployment prerequisite.

### AI prompt orchestration

BackOffice owns the Chat pilot's typed workflow, prompt catalog, model gateway,
deterministic mock, evaluation, and controlled rollout. `ChatController` is a
VideoImporter compatibility adapter for `api/chat`, `api/chat/translate`, and
`api/chat/transcript-analysis`; it no longer constructs prompts or invokes
Semantic Kernel directly. The shared `MorWalPiz.Contracts` Chat request and
response shapes remain unchanged. The server returns an execution identity in
the additive `X-AI-Execution-Id` response header.

The `FeatureManagement:EnableAiOrchestration` flag controls the Chat cutover
and defaults to false. With the flag off, the compatibility fallback keeps
using the existing protected Azure provider through `IAiModelGateway` and
reviewed baseline prompts. Enabling the flag switches to immutable stored
revisions. Mock mode always uses
`DeterministicAiModelGateway` and scenario-backed additive orchestration
collections; it does not call an external provider. Mock startup seeds the
reviewed deterministic baselines. Production prompt baselines are initialized
explicitly through the permission-protected `/api/v1/ai/workflows/bootstrap`
operation; startup never creates production prompts. Shared-platform Mongo
index initialization is documented separately in
[ADR-029](adr/ADR-029-nonblocking-mongo-index-startup.md).

Immutable revisions are resolved per stage. Video review creates opaque item
IDs before ten-item chunking, validates exact response identities and requested
translation languages, and merges only by item ID; the legacy output `Name`
remains stable for VideoImporter. Terminology is loaded server-side before
translation and passed as data. `IAiToolRegistry` currently enables no
model-invokable tools.

Workflow executions retain metadata only and use configured explicit expiry.
Evaluation cases require operator-provided consent/redaction confirmation and
also have explicit retention. Candidate optimization can only create a draft.
Prompt activation is disabled unless both the orchestration flag and
`AiOrchestration:ActivationEnabled` are enabled. When enabled, an authorized administrator
must pass an evaluated candidate through a bounded canary and manually promote
or cancel it. Compare-and-set pointer updates protect activation and rollback.
See [ADR-020](adr/ADR-020-backoffice-ai-prompt-orchestration.md) and the
[AI feature record](../features/editorial-and-ai.md#chat-orchestration) for pilot
boundaries and pending release gates.

### ServerAPI

- Public endpoints must explicitly allow anonymous access.
- Development fake authentication must require both Development environment and `EnableDev`.
- The free-artifact phase uses an opaque, signed or server-stored anonymous-cart cookie, not a customer identity.
- Public site accounts use separate `PublicAccount`/`PublicAccountSession` collections, a dedicated ServerAPI cookie scheme, explicit account authorization, CSRF validation, and account-only credentialed CORS. They do not reuse BackOffice `User`/RBAC or the on-hold shop customer model.
- Registration, login, anonymous session restoration, and account CSRF acquisition are explicit anonymous exceptions. Profile and logout require the public-account scheme; ordinary public calls remain credential-omitting.
- Deployed public-account activation remains blocked until the anonymous CSRF endpoint returns `200` from the production ServerAPI with the expected exact-origin credentialed CORS and secure cookie headers.

### ShortLinks

Redirect resolution is anonymous. Administrative authentication does not belong in this host.

**Current:** `ApplicationControllerBase` is host-neutral and does not apply `[Authorize]`. Each host owns its fallback authorization policy and explicit endpoint exceptions. TD-003 is closed; preserve that boundary when migrating legacy controllers.

## Caching

ServerAPI uses output caching and a memory-cache abstraction. BackOffice mutations coordinate invalidation through `ICrossApiService`.

Rules:

- Register and activate output caching through one coherent setting.
- Cache tags and eviction tags are lowercase invariant constants.
- Internal eviction endpoints require authenticated service-to-service calls and must not be public maintenance GET endpoints.
- Cache failures are logged and observable; mutation success must not silently imply invalidation success.
- Do not cache authorization-sensitive responses without an explicit vary policy.
- Scoped BackOffice responses must vary by the authenticated/effective identity and selected channel; the `X-Channel-Id` header is part of the authorization input. Public compilation URL responses are global and must not be partitioned by an administrative channel header.
- Public affiliate products use the single `YouTubeChannelId` configured by the
    ServerAPI host. Product and product-category mutations invalidate the local
    `products` cache and the ServerAPI `tag-product` output-cache tag.
- The phase 4 Mongo manifest names the normalized unique compilation URL index and the global short-link code index. BackOffice initializes the source manifest after GitHub ZIP deployment through the operation documented in [ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md); the operational JSON snapshot remains historical/review evidence and local source or workflow success does not prove deployed database state. Blog-interaction indexes remain included in the broader manifest.

## Background Work

BackOffice owns Hangfire. Current jobs include YouTube synchronization and a news workflow. Production jobs require durable storage, dashboard protection, idempotency, structured telemetry, safe retries, and feature-controlled scheduling.

## External Integrations

- Azure Blob Storage
- Azure Key Vault
- YouTube data and upload APIs
- Azure Translator/OpenAI/Semantic Kernel
- Discord, Telegram, Facebook, and Pinterest
- Google reCAPTCHA
- Web Push
- A future provider-neutral transactional email service

Every HTTP integration uses `IHttpClientFactory`, typed options, resilience from ServiceDefaults, and a mock/fake where local workflows require it.

## Error Handling

The target API error contract is RFC Problem Details with stable error codes and field validation. Current strings, anonymous objects, direct exceptions, and inconsistent status bodies should migrate endpoint by endpoint.

For channel scope, the current compatibility contract is explicit: missing `X-Channel-Id` is `400`; unknown, inaccessible, or API-key/channel mismatches are `404` to avoid disclosing tenancy. Clients must not deserialize these error envelopes as domain resources.

## Observability

ServiceDefaults configures OpenTelemetry logs, metrics, traces, runtime metrics, ASP.NET instrumentation, and HttpClient instrumentation. Host-specific checks add MongoDB, Blob, jobs, and critical external dependency readiness. Health responses must not include secrets or sensitive connection details.