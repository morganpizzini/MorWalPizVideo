# Public event reservations: architecture handoff

Status: Implemented in source; not approved for production activation. Local
tests/builds do not prove deployed account authentication, Mongo indexes or
contention, Hangfire operation, browser-origin behavior, or backup deletion.

## Implementation And Verification

### Public discovery Mongo compatibility

The public reservation discovery aggregation uses the simple `$lookup`
`localField`/`foreignField` form instead of a correlated `$lookup` pipeline,
because the deployed Mongo-compatible API rejects `$lookup.let`. The pipeline
still converts the reservation's string calendar ID to an ObjectId, filters
joined calendar events to the configured channel, and excludes missing sources.
The existing Mongo integration test covers ObjectId joins, channel isolation,
capacity filtering, and source title selection. Its live-provider test requires
`RESERVATION_TEST_MONGO_URI`; local execution was unavailable when this fix was
made.

### Hangfire Cosmos Storage Compatibility Mode

BackOffice now uses the `Hangfire.Mongo` provider's Cosmos DB Mongo API storage
configuration and the existing MongoDB driver version. Storage is isolated by
database (`Hangfire:DatabaseName`) and prefix (`hangfire`). Hangfire remains
disabled by default. When enabled, `Hangfire:TestMode` defaults to true: startup
removes the application's known recurring schedules, then schedules only a
log-only test job every five minutes with one worker. This tests storage and job
execution without triggering the application's normal recurring workloads.

The test mode does not delete already-enqueued jobs or block explicit user
actions that enqueue work. Use a fresh, isolated Hangfire database and avoid
newsletter, push, comment-analysis, or other background-work actions during the
test. Event publication is rejected while test mode is enabled because the
reservation retention job is not scheduled.

Provide `ConnectionStrings:HangfireMongo` through user secrets, Key Vault
(`ConnectionStrings--HangfireMongo`), or environment variable
(`ConnectionStrings__HangfireMongo`). Set `Hangfire:DatabaseName` to the
dedicated database already created in Cosmos. Never place the connection string
in source control or committed appsettings. To switch from compatibility mode
to normal recurring work, set `Hangfire:TestMode=false` only after reviewing
and verifying every registered recurring job.

Focused source validation: BackOffice test-project build passed and
`HangfireConfigurationTests` passed (9 tests). A live Cosmos DB startup,
storage write, recurring execution, restart-recovery, retry, and RU test remains
an operator-run compatibility gate; it is not claimed by local tests.

The handoff is implemented across the existing .NET hosts and frontend
applications. One bounded `ReservationEvent` Mongo document owns channel/event
configuration, event-copied questions, slots, request answers, status, revisions
and lifetime counters. Mongo replacement CAS and a unique channel/event index
enforce aggregate concurrency; ServerAPI owns claim-derived public requests and
history, while BackOffice owns channel-scoped configuration, attendee access and
moderation. Public responses are no-store, private state loads only after
browser-session restoration, and the Hangfire cleanup retains lifetime counters
while removing expired request data.

`EnablePublicEventReservations` is declared in the shared `MyFeatureFlags`
catalog, and both API hosts reference that constant when reading their existing
`FeatureManagement` setting. The host configuration remains safe-off by default.

BackOffice reservation endpoints are included in the shared admin transport's
channel-scoped route families, so reservation requests carry the selected
`X-Channel-Id` header.

The public profile can now revoke its own pending or accepted reservation.
BackOffice stores a nonnegative `withdrawalLimitDays` setting per event; zero
means no time cutoff, and positive values stop revocation when remaining time
before the slot is less than or equal to that many 24-hour days. The account
endpoint uses the existing public-account claim, CSRF check, no-store response
and aggregate revision-CAS. Revocation uses the existing `Revoked` status,
releases active capacity and leaves retained history and lifetime counters
unchanged. Legacy event documents and requests from older admin clients default
or preserve the policy as appropriate; old server writers must not be rolled
back after positive settings are saved. The profile information card now uses
the same maximum width as reservation history, with logout above the fields and
Save aligned right. See the [withdrawal/profile implementation record](reservation-withdrawal-profile-handoff.md).

The BackOffice list and detail now use the existing `useResolvedLoaderData`
hook instead of treating the protected route's deferred wrapper as an API
payload. This fixes the empty-list `items.length` crash and the corresponding
detail initialization failure without substituting defaults for failed loads.
The detail editor refreshes its event, form sources and drafts after route
revalidation. The shared deferred-data helper observes early rejections while
preserving the rejected promise for the existing error boundary.

This loading correction modifies the reservation index/detail components,
`frontend/back-office-spa/src/router/asyncData.tsx` and its rejection test,
and adds `frontend/back-office-spa/src/routes/reservationEvents/routes.test.tsx`.
The new tests use the actual protected lazy routes, loaders and deferred
boundary with mocked API services. They cover loading, the exact
`{"items":[],"nextCursor":null}` response, pagination, list-to-detail navigation,
form sources, attendee answers, configuration/form-copy/slot submissions,
publish/unpublish, accept/revoke, mutation/load errors, orphaned events, and
list/detail revalidation.

Public discovery now computes available future slots in the Mongo aggregation,
joins only same-channel live calendar events, sorts by the next available slot,
and limits returned records to 20. This avoids the prior fixed 100-document
candidate truncation and excludes full/expired slots before the result limit.
Personal history uses an account-filtered bounded aggregation and cursor.

The public homepage shows the summed remaining capacity across every available
slot for each event, while retaining the earliest available slot's date as its
display date.

Elapsed slots with retained history remain immutable and visible to
administrators, but no longer block configuration changes or republication.
Administrators can add future slots while an event is published; new slots
must start in the future, and publication requires at least one future slot.

The admin editor now renders default slot values in the configured event time
zone, associates labels with inputs, and prevents deleting the last choice from
a choice question. Reservation test files explicitly use jsdom and mock only
the services they own.

Focused validation performed:

- Homepage availability counter: `yarn --cwd frontend workspace morwalpizvideo.client test src/routes/home/Component.test.tsx` — 11 passed, including the multi-slot capacity regression test; `yarn --cwd frontend workspace morwalpizvideo.client build` — passed.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false --filter "FullyQualifiedName~BackOffice_diagnostics_report_every_declared_feature_flag_and_its_effective_value"` — passed; compiles both API hosts and verifies the shared feature-flag catalog is reported.
- Loading correction: `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run src/routes/reservationEvents/routes.test.tsx src/routes/reservationEvents/detail/Component.test.tsx src/router/asyncData.test.tsx src/router/guards.test.ts` — 30 passed, with no unhandled rejections.
- Loading correction: `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false` — all 466 tests passed; existing Node `TimeoutNaNWarning` warnings remain.
- Loading correction: `yarn --cwd frontend workspace back-office-spa build` — TypeScript and production bundling passed; existing chunk-size warnings remain.
- Loading correction: headless Chromium smoke check against the production preview with intercepted local API fixtures passed. Verified desktop (1440px) and mobile (390px) empty/detail rendering, actual fetch `X-Channel-Id` headers, navigation, configuration save with a new slot, and publish/unpublish, with no page errors. Captures were inspected; this is not deployed-backend or real-account verification.
- `RESERVATION_TEST_MONGO_URI=mongodb://127.0.0.1:27018 dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false --filter "FullyQualifiedName~ReservationEventTests|FullyQualifiedName~ReservationEventEndpointTests|FullyQualifiedName~ReservationEventMongoTests"` — 11 passed against unit/mock, host, and disposable Mongo coverage. Real Mongo checks exercised availability aggregation with same-channel calendar lookup and CAS using independent repository clients.
- `yarn --cwd frontend workspace morwalpizvideo.client test src/routes/reservations/Component.test.tsx src/routes/account/ReservationHistory.test.tsx` — 4 passed.
- Focused public reservation route, profile, question, and homepage loader tests — 12 passed.
- BackOffice reservation editor component tests — 2 passed.
- `yarn --cwd frontend workspace @morwalpizvideo/services test src/apiTransport.readiness.test.ts` — 23 passed, including channel-header injection for reservation list and request-management routes.
- `yarn --cwd frontend workspace back-office-spa build` — passed.
- `yarn --cwd frontend workspace morwalpizvideo.client build` — passed.
- Shared models/services/layout build passed.
- `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false` — passed with 0 errors; existing ImageSharp vulnerability advisories and Domain `NU1510` package warnings remain.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~ReservationEventTests"` — 8 passed, including a regression test for retaining an elapsed slot with request history while adding a future slot and unpublishing/republishing.
- The source manifest now includes the exact ascending
  `calendarEventId`/`_id` compound index required by reservation channel-page
  sorting. The focused manifest regression test passed; Cosmos provider
  execution and deployment verification remain outstanding.

The .NET run reports existing ImageSharp vulnerability advisories and Domain
`NU1510` package warnings. Frontend builds report existing chunk-size,
Browserslist and script-bundling warnings. These were not changed by this
feature.

Still required before production activation:

- Expand real-Mongo testing to contention/stress cases and verify the complete
  five-index manifest against actual production-provider definitions and query
  plans, including the reported channel-page order-by query. The disposable
  Mongo tests cover aggregation and independent-client CAS but do not
  establish production-provider parity or contention limits.
- Add/run host-level tests for claim ownership, cross-account/channel denial,
  permissions, CSRF, no-store, feature-disabled behavior and admission limits.
- Add a passing feature-enabled ServerAPI discovery test with a configured
  public channel. An earlier test-host attempt returned 500 and its fixture
  cause was not diagnosed, so enabled discovery is not yet host-verified.
- Verify real-origin account login/CSRF and public/admin reservation flows in a
  browser. Existing deployed public-account CSRF behavior is already a release
  blocker; do not weaken authorization to bypass it.
- Verify Hangfire scheduling/monitoring and backup expiry plus restore-time
  redaction. Source cleanup cannot erase a retained backup.
- Complete real-backend BackOffice browser flows and keyboard/accessibility
  qualification. The protected-route tests and desktop/mobile Chromium checks
  above use mocked APIs, not production permissions or persistence.

## Outcome

Extend channel events with optional public, account-based attendance requests:
administrators configure individual slots, capacity, per-account limits, and
additional questions, then accept or revoke requests. The public homepage links
to the event; signed-in visitors request slots and see their requests on the
event and profile pages. Every public-client API call goes to ServerAPI.

Confirmed by the user: pending requests reserve capacity; up to 100 slots and
500 lifetime requests per event are sufficient; reservation data is deleted
after one month; event details and questions may change; attendees may edit
answers in their profile; a slot's day and hours cannot change; owners may
revoke pending and accepted requests according to an event's day-based
withdrawal limit, where zero means no time cutoff.

Implementation assumptions: one attendee per request; at most one active
request per account and slot; default one active request per event. This is a
refinement, not a redesign. No payment, waitlist, email, calendar sync, guest
booking, or refunds are included.

## Pre-implementation Baseline Evidence

- The public client already registers account login, registration and profile
  routes in `frontend/morwalpizvideo.client/src/routes/config.tsx`. Its
  `PublicAccountProvider` restores the session in the browser, and login has a
  local-only return URL helper. `PublicAccountController` and
  `PublicProfileController` use the dedicated public-account scheme.
- The homepage's `home-feature` section precedes the channel-news banner in
  `frontend/morwalpizvideo.client/src/routes/home/Component.tsx`; its loader
  separately fetches public content and handles optional article failure.
- `frontend/morwalpizvideo.client/server.mjs` constructs SSR requests without
  browser cookies. Private reservation content must therefore be fetched after
  client session restoration, never serialized into shared SSR HTML.
- Public-account APIs use an HttpOnly session cookie, credentialed
  `public-account` CORS and CSRF validation for unsafe calls. The shared
  `publicApiService` omits credentials; `accountApiService` isolates account
  cookies/CSRF from admin context. See `PublicAccountController.cs`,
  `frontend/fe-packages/services/src/apiTransport.ts`, and
  `docs/architecture/transport-isolation.md`.
- The architecture guide assigns administrative mutations to BackOffice and
  explicitly approved public interactions to ServerAPI, with no API-to-API
  project reference. `docs/architecture/security.md` records an unresolved
  deployed public-account CSRF 401; production account activation is not proven.
- `frontend/morwalpizvideo.client/DESIGN.md` describes the existing editorial
  dark/light visual system. Source registers account routes despite the design
  document's stale statement that they are inactive. No public-client
  `PRODUCT.md` was found.
- `CalendarEvent`, `CalendarService`, and the BackOffice calendar controller
  already manage channel events; ServerAPI's calendar read is not a suitable
  reservation feed because its recent query uses creation time and is not
  channel-filtered. Calendar uses revision checks, but revision omission does
  not protect against a stale edit. Calendar CRUD does not currently invalidate
  its public caches.
- `CustomForm`, `FormsService`, and the custom-form controllers already model
  questions and responses. Existing submissions are anonymous, separately
  validated and persisted, and have legacy embedded/standalone dual writes;
  they do not enforce account ownership, admission, capacity, or idempotency.
  Their acknowledgement-email job must not be triggered by reservation answers.
- BackOffice calendar access uses `calendar.view`, `calendar.create`,
  `calendar.update`, `calendar.delete` and the expanded `calendar.manage`,
  combined with selected-channel scope. Its edit route's `:id` is the event
  title, while writes use the persisted ID. Calendar deletion is a hard delete
  with no reservation cascade. `CustomFormRenderer.tsx` owns its form and
  submit UI, required validation and reCAPTCHA callback; it accepts a submission
  callback but has no questions-only mode.
- Existing custom-form question IDs are client supplied and are not checked for
  uniqueness or continuity; the form has no revision. The reservation copy
  must assign its own stable IDs and must not rely on the source form's
  replacement semantics for concurrency.
- `MorWalPizVideo.BackOffice/Jobs/AskRetentionJob.cs` is an existing Hangfire
  retention precedent. `EnableHangFire` gates its worker and recurring jobs.
  Hangfire uses the isolated Cosmos DB Mongo API storage; `Hangfire:TestMode`
  schedules only a harmless storage-check job and is not sufficient for
  reservation cleanup. Development disables Hangfire and mock stores are
  process-local per host.
- `MorWalPizVideo.ShootingRange` has a separate SQL-backed booking system,
  authentication, deployment, and tenant model. It is an admission/concurrency
  precedent, not a compatible service to call from this feature.

## Proposed Design

### Ownership and public journey

- Keep the existing calendar event as the administrative starting point. Add an
  optional **public attendance** configuration associated with that event and
  its owning channel. Existing events have no configuration and behave exactly
  as before. Use a separate Domain-owned reservation aggregate, keyed to the
  event and channel, rather than adding booking state to legacy calendar
  replacements or changing anonymous custom-form submissions.
- BackOffice owns event-attendance configuration, publication, attendee lists,
  and moderation. ServerAPI owns explicitly anonymous availability reads and
  public-account-authenticated reservation creation and own-history reads.
  Both use the same Domain service and repository; neither API calls the other.
- Public discovery is restricted to the configured public-site channel, not a
  caller-supplied channel. Resolve it through the same authoritative channel
  identity approach as public blog interactions; fail closed if configuration
  cannot be resolved. Return only published, upcoming events with at least one
  reservable slot. Order by earliest available slot and stable ID. A bounded
  feed can render multiple announcements below the homepage feature section;
  no eligible events means no banner. Explicitly signal a feed failure without
  breaking existing homepage content or treating failure as an empty result.
- Event detail is public and shows event/slot availability and the current
  additional questions. A signed-out visitor sees a login link preserving the
  local event return URL. After session restoration, fetch the visitor's own
  requests without SSR; display status and minimal slot details at the top.
  A user below their event limit may select another distinct slot; otherwise
  hide or disable submission with a clear reason. Full, expired, unpublished,
  changed, failed, and signed-out states must be explicit.
- Profile shows the account's own past, current and future requests including
  pending, accepted and revoked status. Group using the slot's start/end
  instants, independently of status; use paged results. Owners can edit
  their own current answers from the profile until their request expires,
  including for revoked and past requests; editing does not change status,
  capacity or the slot. Profile history ends when retention expires. Do not
  expose other accounts or answers in public discovery or others' history.

### Reservation rules and lifecycle

- The admin explicitly enters a local date, start, end and maximum attendance
  for each slot, plus an IANA timezone for the event. Default to `Europe/Rome`
  in the editor, but persist it explicitly. Convert once to UTC instants;
  reject nonexistent or ambiguous daylight-saving local times, nonpositive
  capacity, end not after start, newly added past slots, and overlapping
  slots within the event. Publication requires at least one future slot.
  Display the event timezone to users.
  Adjacent slots are allowed.
- One request represents one account in one slot. New requests are **Pending**;
  the administrator may change Pending to **Accepted**, or Pending/Accepted to
  **Revoked**. Pending and Accepted consume one place and count toward the
  account limit; Revoked releases both. Revocation is final for that request;
  the user can submit a new request if admission still permits it. Repeated
  moderation to the same status is idempotent; stale or invalid transitions
  return a conflict. An account may have only one active request in each slot
  and at most the configured number of active requests across the event,
  default one. Limits, slot capacity, publication and time are always
  rechecked server-side at commit.
- The admin can unpublish to stop new requests while existing requests remain
  visible until retention expires. A slot's date, start, end and timezone are
  immutable once the slot is created. An unused slot with no historical
  requests may be removed; a referenced slot cannot be removed. Add future
  slots as needed. Capacity may increase or decrease, but never below current
  Pending plus Accepted occupancy. The per-account limit cannot be lowered
  below any account's existing active count. Require a revision on each
  administrative edit; revalidate against current bookings and explain
  conflicts. Keep a non-personal per-slot lifetime request count so cleanup
  does not make a previously referenced slot appear unused.
- Event title and other non-slot calendar details are read from the current
  source event, so edits appear on reservation pages and profile history.
  Reservation slot times never follow calendar changes. Keep an initial
  title/channel snapshot solely for historical display if the source event
  is deleted. A missing source event closes discovery and new admission;
  owners retain history and editing until expiry. Provide a channel-scoped
  attendance list independent of calendar-event navigation so a manager can
  find the orphan, see the missing source and moderate it. Do not re-publish
  an orphan. Calendar and reservation documents are separate; an admission
  already in progress when the source event is deleted may complete. Preserve
  and display that request using its fallback title rather than silently
  discarding it. Subsequent requests observe the missing source and are denied.
  This avoids an unsafe multi-document cascade.

### Retention

- Interpret “after one month” as **one calendar month after the end of each
  reserved slot**, computed from its stored UTC end instant. This avoids
  deleting upcoming registrations simply because they were made early. The
  same deadline applies to Pending, Accepted and Revoked records, and answer
  edits do not extend it. Profile and admin views must state the deadline.
- At or after that instant, exclude the request and its answers from every
  user/admin response and deny edits even if cleanup has not yet run.
  Physically remove its account reference, answer content, request ID and
  idempotency key/digest through a recurring, idempotent cleanup that uses
  the same revision-checked aggregate mutation as booking. Keep only the
  non-personal aggregate and lifetime admission count. A stale retry after
  expiry must not recreate or expose the expired request; the past-slot
  admission check prevents that.
- Run cleanup at least daily, retry failures, record only safe counts/errors,
  and alert on overdue removals. A deployment or scheduler outage can delay
  physical deletion, so monitor backlog and run the same safe cleanup after
  recovery. Do not claim database backups have been erased: operators must
  establish backup expiration and restore-time re-deletion before release.
- Register a dedicated recurring BackOffice Hangfire job using the existing
  retention-job pattern; keep it active even when public admission is disabled.
  A working Hangfire worker and its durable storage are explicit production
  prerequisites. Verify cleanup directly with mock repositories in tests;
  do not rely on a BackOffice mock job to clean ServerAPI's separate
  process-local mock store. Missing or disabled scheduler blocks activation.

### Additional questions

- Admin may select an existing custom form from the same authorized channel,
  or no form. Copy its questions into the event's bounded, editable reservation
  form. The event editor can add, edit or remove questions at any time,
  without altering the source form or existing reservation status/capacity.
  This event-owned copy is the live form: subsequent edits to the original
  standalone form do not automatically change it. Reuse compatible question
  concepts and controls, but do not call the anonymous submission endpoint,
  create a separate form response, or invoke its email job.
- List only effectively Online forms and verify both effective lifecycle and
  same-channel ownership again on the server when selecting or refreshing a
  copy. Direct and SurveyOnly forms are eligible because selection
  explicitly publishes a copy for this event, not the original form endpoint.
  Legacy null lifecycle uses the existing effective lifecycle derived from
  `Active`; legacy null access mode means Direct.
- Support the six existing renderer types: OpenText, TextInput,
  MultipleChoice, SingleChoice, Boolean and Email. Reject unknown future types
  during configuration rather than dropping them.
- On initial import assign fresh reservation-form question and choice IDs;
  reject ambiguous or invalid source form content. Thereafter the reservation
  editor preserves these IDs for unchanged questions and options and allocates
  new IDs for additions; enforce uniqueness and reject ID reuse server-side.
  Domain validates required fields, exact answer types, allowed choice IDs,
  text length, duplicate/unknown fields and any required email syntax against
  the current event form. Stable question IDs survive label edits; deleted IDs
  are never reused. Each form change increments the aggregate revision and form
  version. Reject a stale create/edit with a conflict; reload the current form
  and preserve compatible draft inputs for user review.
- Adding a required question does not invalidate existing reservations or
  change approval. When an attendee next edits answers, validate all currently
  required questions against the current form. Preserve answers for unchanged
  IDs; removed questions' answers are no longer displayed and are deleted
  from the reservation on the next save, while retention cleanup removes any
  remaining hidden answers. If a question's type or choice set changes, treat
  incompatible existing values as unanswered in the edit form rather than
  silently coercing them. Store answers with their reservation and show them
  only to its owner or authorized managers. Do not log answer content.
- Extract reusable questions-only controls from the existing shared
  `CustomFormRenderer`, retaining its current standalone form, validation,
  reCAPTCHA and submission behavior. Compose those controls into the
  reservation form rather than nesting its existing complete form or invoking
  its anonymous submission flow. Cover the existing renderer's behavior.

### Atomic admission and retries

- Use one MongoDB document per event containing configuration, bounded slots,
  the current form, reservations, their editable answers/status, request
  idempotency keys and an aggregate revision. Every create, answer edit,
  cleanup, moderation, publish and configuration
  mutation reads current state, validates the complete invariant, then performs
  one conditional replacement against the revision. On a compare-and-swap
  conflict reload and revalidate with a bounded retry; return an explicit
  conflict when no longer eligible or contention persists. The in-memory mock
  must provide the same atomic semantics. A process-local lock, count-then-
  insert, dual writes, and Mongo transaction support are not assumptions.
- One client-generated idempotency key belongs to one user submission. Bind
  it to account, event and a canonical request digest in the aggregate.
  A replay with identical content returns the original request/result even if
  the first response was lost; reuse with different content returns conflict.
  A new attempt after a revoked request uses a new key. Retain the original key
  until the request reaches its retention deadline. Answer edits do not change
  the digest of the original submission; a replay returns the current request
  without overwriting later answer edits.
- Bound this deliberately small first version: at most 100 slots and 500
  lifetime requests per event, including revoked requests; each serialized
  answer payload is at most 8 KiB and the current form at most 256 KiB.
  Enforce a 12 MiB maximum serialized aggregate before the conditional write
  so the database's 16 MiB document limit is never the normal failure path.
  Show validation errors before publication/creation when limits are reached;
  do not silently discard history. Larger events require a separately designed
  partitioned/transactional solution. These limits are proposed product
  implementation limits; the user confirmed the slot and request counts.
- A unique `(channelId, calendarEventId)` index prevents duplicate aggregates;
  account-membership and discovery indexes support bounded lookup. Extend the
  existing Mongo index manifest. The profile query must filter aggregate
  membership by the authenticated account, unwind only matched reservations,
  sort by slot start and stable reservation ID, then paginate; verify explain
  and reasonable volume on disposable Mongo. Never trust a browser-supplied
  account ID or answer/status data for ownership.

### API contract

Use the following versioned route families; all identifiers are opaque
server-generated IDs, not event titles. Public discovery/detail return only
current event title, ID, timezone, slot IDs and UTC bounds,
capacity/remaining counts, and the current form/version; no attendee identities
or answers.

- ServerAPI anonymous: `GET /api/v1/reservation-events` (configured channel,
  bounded page) and `GET /api/v1/reservation-events/{eventId}`.
- ServerAPI authenticated: `GET /api/v1/reservation-events/{eventId}/mine`,
  `POST /api/v1/reservation-events/{eventId}/requests`, and
  `GET /api/v1/profile/reservations` (bounded page and stable cursor).
  Submission includes slot ID, form version, answers and
  idempotency key, never owner or channel. Own responses include request ID,
  event and slot summary, status, retention deadline and timestamps, not other
  users' data. Add authenticated
  `PUT /api/v1/profile/reservations/{requestId}/answers` with current form
  version and request revision; permit only the owner before expiry, validate
  against the current form, and preserve status and slot. Return the updated
  own request. Concurrent answer changes or form changes produce 409.
- BackOffice, selected-channel scoped: `GET` list and `GET` detail,
  `PUT` configuration, `POST` publish/unpublish and `POST` request
  accept/revoke under `api/v1/reservation-events`; moderation and updates
  require the aggregate revision. Admin detail includes authorized attendee
  display name/email, status and submitted answers. Resolve account display
  details at read time and show an unavailable-account placeholder if missing.
  The list includes aggregates whose source calendar event was deleted.
- Return 400/validation details for malformed inputs, 401/403 for auth/CSRF
  failure, 404 for nonexistent or concealed resources, 409 for stale/full/
  invalid transition or idempotency conflict, and 429 for throttling. Stable
  non-sensitive error codes let clients distinguish these states. Responses
  containing personal information and all availability responses are
  `no-store`.
- Reject a new request once the selected slot has started. Apply a dedicated
  per-account and per-IP admission limiter using existing host patterns;
  document that process-local limits are not distributed enforcement and
  verify the deployed ingress policy before relying on them for abuse control.

### UX and design workflow

This is a refinement using existing site and BackOffice conventions. Homepage
discovery is **Persuade**; reservation, profile and administration are
**Operate**. During implementation use the installed Impeccable `shape`
workflow for the new interactions, respecting the existing public `DESIGN.md`
and actual admin components; no public `PRODUCT.md` is present. Avoid requiring
a new design-system artifact. Capture representative desktop and narrow mobile
views in both light and dark public themes, including anonymous, loading,
error, full, pending, accepted, revoked and multi-slot-limit states. Check
keyboard navigation, labels, focus, status announcements, contrast and
touch targets. Use the existing Italian public copy style.

## Impacted Projects

- `MorWalPizVideo.Models`: reservation persistence types and collection name.
- `MorWalPizVideo.Domain`: admission service, repository interface, Mongo and
  mock implementations, custom-question validation reuse.
- `MorWalPiz.Contracts`: distinct public, account and administrative DTOs.
- `MorWalPizVideo.BackOffice`: channel- and permission-scoped management API,
  DI, index manifest and recurring retention cleanup.
- `MorWalPizVideo.ServerAPI`: anonymous discovery and authenticated
  account-specific requests/history; DI, security and rate limits.
- `MorWalPizVideo.BackOffice.Tests`: shared Domain, both hosts, security and
  disposable-Mongo behavior.
- `frontend/fe-packages/models` and `frontend/fe-packages/services`: typed
  contracts, API endpoints, isolated public/account/admin transport.
- `frontend/back-office-spa`: event attendance configuration and management.
- `frontend/morwalpizvideo.client`: homepage, reservation route and profile.
- Deployment/operations: existing BackOffice and ServerAPI deployments,
  Mongo index audit/application, public and admin client releases. No new
  host, API-to-API project reference or infrastructure provider.
- `frontend/fe-packages/layout`: extract reusable question controls while
  preserving existing custom-form behavior and verifying its consumers.
  ShootingRange, shop, desktop tools and ShortLinks are out of scope.

## Impacted Files

### Modify

- `MorWalPizVideo.Models/Models/` and collection-name definitions: additive
  persisted aggregate and limits, without changing old calendar documents.
- `MorWalPizVideo.Domain/` and repository interfaces/implementations: focused
  reservation service and atomic Mongo/mock repository.
- `MorWalPiz.Contracts/Contracts/`: versioned transport DTOs and validation
  results, separate from Mongo entities.
- `MorWalPizVideo.BackOffice/Program.cs` and
  `MorWalPizVideo.ServerAPI/Program.cs`: scoped service/repository registration
  in both Mongo and mock branches; ServerAPI limiter.
- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs`:
  feature index manifest and auditable definitions.
- Existing BackOffice recurring-job registration and appropriate job/service
  files: schedule and observe the idempotent reservation retention cleanup.
- `frontend/fe-packages/models/src/` and
  `frontend/fe-packages/services/src/`: additive types, endpoint constants,
  transport-specific service functions and exports.
- `frontend/back-office-spa/src/routes/calendarEvents/` and its route
  registration: entry points to configuration, attendee list and moderation,
  including a channel-scoped path to orphaned reservation aggregates.
- `frontend/fe-packages/layout/src/components/CustomFormRenderer.tsx`:
  extract reusable questions-only controls while preserving standalone form
  and reCAPTCHA behavior; check every existing renderer consumer.
- `frontend/morwalpizvideo.client/src/routes/home/Component.tsx` and
  `loader.ts`: available-event banner after the featured section.
- `frontend/morwalpizvideo.client/src/routes/config.tsx`,
  `routes/account/Components.tsx`, and relevant styles: public event route and
  account reservation history without nested forms.
- Existing focused calendar, account, home, transport and authorization tests:
  extend only where behavior changes.

### Add

- Feature-owned reservation model/service/repository files in the corresponding
  existing Models and Domain directories, with Mongo and mock implementations.
- A BackOffice attendance controller and a ServerAPI reservation controller,
  following each host's established routing and auth conventions.
- Reservation route/component/loader and focused tests within the owning public
  client; attendance UI modules and tests within BackOffice calendar routes.
- Focused Domain/host and real-Mongo tests in
  `MorWalPizVideo.BackOffice.Tests/Features/`.

### Generated/Migration

No generated migration or backfill is required for old calendar/form data.
New indexes are additive but must be applied and verified before enabling
traffic. No checked-in generated output.

### Documentation

Updated `docs/architecture/backend.md`, `frontend.md`, `security.md`,
`calendar-compatibility.md`, and `mongo-operations.md`; added
`docs/architecture/adr/ADR-035-public-event-reservations.md` and indexed it.
This handoff records implementation, focused validation and residual release
gates.

### Verify Only

`CalendarEvent.cs`, `CalendarService.cs`, both existing calendar and custom
form controllers, `FormsService`, existing calendar and form UI/renderers,
`PublicAccountController.cs`, public account transport/session code, shared
package consumers, deployment workflows and `morwalpizvideo.client.esproj`.
The `.esproj` is not expected to change.

## Impact Matrix

| Area | Decision |
|---|---|
| Backend/API | BackOffice manages; ServerAPI discovers and receives account-owned requests. Explicit DTOs and stable problem responses; no public admin writes. |
| Frontend/UI | Existing admin event flow plus homepage, event reservation and profile. Accessible Italian states; no redesign. |
| Database/Data | New bounded Mongo aggregate and additive indexes; single-document conditional mutation; old documents unchanged. |
| Contracts/Models | Separate public event, private own-request and authorized admin contracts. Never serialize persistence records or other attendees to anonymous clients. |
| Authentication/Authorization | Public account scheme, claim-derived identity and CSRF; BackOffice channel ownership plus `calendar.view` for attendee reads and `calendar.update` for configuration and moderation, including existing `calendar.manage` expansion. |
| Validation | Server owns time, publication, capacity, identity, status, form version and question validation; UI provides associated errors. |
| Cache | Reservation availability, private history and mutations use no-store; no correctness dependency on legacy calendar/form cache eviction. |
| Configuration/Secrets | Existing channel and exact-origin CORS; additive safe-off feature flag in each host. No new secret. |
| Logging/Telemetry | Structured event/slot/request IDs and safe outcome codes, not names, emails, answers, tokens or raw payloads. Metrics for conflicts, validation failures and disabled admission. |
| Background Jobs | BackOffice recurring retention cleanup; do not invoke form acknowledgement jobs. Monitor overdue deletions and safely retry. |
| Deployment/Operations | Index manifest audit is non-blocking in deployment by current policy, so feature activation has its own explicit verified-index gate. |
| Backward Compatibility | Existing event and form routes/data stay unchanged; public booking is opt-in. Profile data survives unpublication and code rollback only on a compatible backend. |

## Reuse Opportunities

Reuse `CalendarService` channel/event lookup and calendar editor entry points,
the existing question models and compatible form-rendering controls, account
session provider and return-URL helper, `accountApiService` and
`publicApiService`, BackOffice admin transport and channel authorization,
Mongo index manifest, revision CAS patterns and existing host test fixtures.
Do not reuse the anonymous answer-write pipeline as an admission mechanism;
do not couple to ShootingRange's separate account or SQL system.

## Risks

| Rank | Cause and surface | Mitigation and verification signal |
|---|---|---|
| High | Concurrent requests or admin edits overbook or exceed an account limit. | One conditional aggregate write for every state change; disposable Mongo concurrent last-place, same-account and moderation tests never exceed limits. |
| High | PII/answers leak across account, channel, SSR or caches. | Claim-scoped reads, channel/permission checks, separate DTOs, no-store, no private SSR; cross-user/channel and browser/cache tests deny leakage. |
| High | Public login is blocked by deployed CSRF/auth policy or third-party cookies. | Prove actual deployed revision, origin, cookies, CSRF and browser flows before rollout; do not weaken fallback authorization. |
| High | Feature enabled without unique index, invalidating one-aggregate invariant. | Apply/audit actual index before activation; fail closed if not verified. Deployment warning alone is insufficient. |
| Medium | Calendar/form edits cause stale answers or silently move bookings. | Current event data and event-owned editable form; immutable slot instants, stable question IDs and form-version conflicts; test updates against concurrent submissions. |
| Medium | Aggregate grows or write contention makes service unusable. | Enforce documented bounds and size before write; exercise contention and profile query at limits; design larger-scale storage separately. |
| High | Scheduler outages or restored backups retain personal data beyond one month. | Filter at deadline, monitor overdue physical cleanup, retry idempotently and require backup expiry/restore cleanup proof before launch. |
| Medium | Stale availability or DST errors mislead users. | No-store, authoritative admission with conflict feedback, explicit timezone and DST validation; parallel and boundary tests. |
| Low | External services fail. | No new external service or email dependency; existing public-account mail remains a registration prerequisite. |
| Medium | Rollback after live requests loses access or old binaries overwrite state. | Disable new admissions; retain compatible readers, aggregate and indexes; exercise recovery before rollout. |

## Technical Debt

- Legacy form dual writes, text/email validation differences and historical
  response backfill are not repaired here; isolate reservation answers.
- Calendar cache invalidation and its creation-date recent query are pre-existing;
  use an independent no-store discovery endpoint rather than expanding scope.
- The calendar SPA detail delete action's frontend guard uses update/manage
  while the API requires delete/manage. Do not copy that mismatch into the new
  attendance routes or widen this feature into unrelated guard cleanup.
- Public-account deployed CSRF 401 and real-origin browser proof are existing
  release blockers, not grounds to weaken auth.
- A bounded embedded aggregate trades scale and write throughput for
  transaction-free correctness. Do not generalize it into a platform-wide
  booking engine.

## Implementation Roadmap

1. **Implemented:** shared contracts/models, the aggregate and additive index
   manifest; old calendar/form documents remain unchanged.
2. **Implemented:** Domain admission, CAS-backed Mongo/mock mutations,
   validation, idempotency, question versioning, capacity limits and retention.
   Basic real-Mongo aggregation and independent-client CAS tests pass;
   multi-instance stress contention remains unverified.
3. **Implemented:** channel-scoped BackOffice configuration, attendee reads,
   publication and moderation. Broader permission/channel-denial host coverage
   remains a release gate.
4. **Implemented:** ServerAPI discovery, private request/history, request
   creation and answer editing, plus scheduled cleanup. Deployed CSRF, browser,
   rate-limit and real-provider query proof remain release gates.
5. **Implemented and built:** isolated shared public/account/admin transports,
   models and reusable question controls.
6. **Implemented:** BackOffice event setup, question/slot editing and
   moderation entry points. Focused admin editor tests cover timezone-local
   defaults and the last-choice guard.
7. **Implemented and tested:** homepage announcement, public event submission,
   post-hydration own-state, profile paging and answer editing. Focused route
   tests cover login return, required answers, request submission and history.
8. **Implemented and verified:** architecture/ADR and this delivery record are
   updated. Basic disposable-Mongo behavior and frontend builds/tests pass.
   Production-provider/index, browser-origin, Hangfire runtime, backup/restore
   and responsive visual proof remain open; see the release-gate list above.

Implementation stops at this boundary. Notifications, cancellation, waitlists,
bulk exports and expanded scale require separate approval.

## Testing Strategy

- **Unit:** interval and timezone/DST boundaries, questions and type checks,
  required/unknown answers, stable question IDs, schema changes, immutable
  slot times, calendar-month expiry including month ends/leap years, limits,
  statuses, replay key content matching, size/slot bounds and sorting.
- **Mongo integration:** unique aggregate index and actual index audit; many
  simultaneous users for one place, one user across competing slots, duplicate
  retry and different payload, create versus revoke/publish/config edits,
  answer edit versus form update or cleanup, capacity reduction versus booking,
  optimistic-conflict retries, idempotent cleanup and 12 MiB boundary. Test
  multiple repository instances, not merely an in-process lock.
- **Host/contract/security:** anonymous versus authenticated endpoints,
  cross-account and cross-channel access, no caller-selected owner/channel,
  unauthorized admin/CSRF/origin, rate limiting, no-store, safe error DTOs,
  feature-disabled behavior and no unrelated legacy endpoint regression.
- **Admin component:** existing event create/edit preserved; configure multiple
  days/slots, same-channel form selection, edit conflicts, approve/revoke and
  retained history; capacity increase and decrease to occupancy, rejected
  below-occupancy or changed slot time, changing form, current calendar title,
  invalid capacities and unavailable source event.
- **Public component/SSR:** homepage order/empty/error, safe login return,
  own-details alert, multi-slot limit, stale/full response, accessible field
  validation, profile past/current/future, pagination and answer editing after
  question additions/removals, retention expiry, private data absent
  from SSR HTML and service-worker caches. Test shared transport credentials
  and headers.
- **End-to-end/release:** real supported browser at public and admin origins,
  new-account confirmation/login, choose slot and questions, admin accept and
  revoke, inspect profile and capacity release, edit answers after changing
  form questions and confirm updated event title; competing users, refresh,
  keyboard/mobile and light/dark. Verify retention-job monitoring, recovery
  and backup lifecycle, deployed artifacts and Mongo index state; local mocks
  do not prove these.

## Migration And Rollback

No existing Mongo backfill, SQLite migration, auth migration, or calendar/form
contract break is needed. Old events have no attendance aggregate and remain
private to this feature. Deploy additive backend readers and indexes first,
audit actual unique/index definitions, then deploy admin and public clients.
Keep publication/admission disabled until both hosts, the existing account
origin/CSRF flow and real-Mongo concurrency gates pass. Cache strategy is
no-store for reservation-specific data; existing calendar caching is unchanged.

To roll back, first disable new discovery/admission and preserve authenticated
own-history and authorized management reads on a compatible backend. Keep all
aggregates, indexes and unexpired keys; never pause retention cleanup or restore
expired personal data as a rollback. A compatible cleanup path must remain
running even when admission is disabled. Rolling back to a binary without
reservation read/cleanup support requires a compatible forward-fix or reviewed
recovery path. Confirm protected backups, expiry and restore-time cleanup before enabling real data. No production rollout or
migration has been performed.

## Open Questions

None blocking this draft. The one-month deadline is interpreted as one
calendar month after the end of each slot, and the event's editable form starts
as an independent copy of the selected custom form. Backup retention and
restore-time deletion remain operational release gates.
