# Reservation overbooking and attendance: architecture handoff

Status: **Implemented; focused tests pass. Deployment and provider verification remain release gates.**
This handoff records the delivered behavior, source changes, validation and
remaining operational checks.

## Outcome

Add a calendar-list shortcut to configured attendance, allow administrators to
create an attendee request from the attendance detail and set a per-slot
overbooking allowance. Keep accepting requests until regular capacity plus that
allowance is occupied. Show regular remaining places publicly, except show
one while only the overbooking allowance remains.

Assumptions for review: an attendee represents one request; pending and
accepted requests both consume capacity; revoked requests do not; the allowance
is additional to regular capacity, not a percentage or a waitlist. The user
confirmed that administrators can register someone without a public account,
as themselves using the form answers to identify that person; manual requests
start Accepted and may be added when unpublished. The user accepts displaying
one in the overbooking-only state. Also distinguish administrative configuration
revision from attendee activity. No payment, email, invitation, automatic
promotion, account creation or check-in workflow is included.

## Implementation Summary

- Added the conditional calendar-row **Attendance** navigation and a
  channel-scoped, batched attachment-ID lookup. The lookup returns only IDs and
  surfaces failures instead of treating them as missing attachments.
- Added per-slot overbooking with additive legacy defaults, omission-preserving
  old-client saves, combined-capacity checks, and public discovery/projection
  that reports regular remaining places, then `1` for the overbooking-only
  state, then `0`.
- Added accepted manual attendee creation through BackOffice using saved
  question answers and a future slot, including unpublished events. Manual
  entries retain submitter/origin separately from account ownership, use the
  shared capacity, lifetime, idempotency, CAS and retention rules, and are
  excluded from public account history.
- Kept aggregate `revision` as the CAS token and introduced
  `ConfigurationRevision` for actual attendance settings/publication changes.
  No-op saves and attendee activity leave the displayed configuration revision
  unchanged.
- Updated the admin and public copy to distinguish request availability from
  guaranteed physical seats.
- Updated [ADR-035](../architecture/adr/ADR-035-public-event-reservations.md)
  and [backend architecture](../architecture/backend.md). The implementation
  spans the Models, Contracts, Domain, BackOffice controller, shared frontend
  models/services, BackOffice calendar/attendance pages, public reservation
  and home pages, their focused tests, and this handoff.

## Source Baseline (Before Implementation)

- [Calendar list](../../frontend/back-office-spa/src/routes/calendarEvents/index/Component.tsx)
  has row actions and a generic attendance-list link. Its
  [loader](../../frontend/back-office-spa/src/routes/calendarEvents/index/loader.ts)
  loads calendar events only. The existing
  [calendar detail](../../frontend/back-office-spa/src/routes/calendarEvents/detail/Component.tsx)
  already links by calendar event ID to attendance, including an unconfigured
  event. The [BackOffice calendar API](../../MorWalPizVideo.BackOffice/Controllers/CalendarEventsController.cs)
  returns events for the selected channel, not reservation attachment state.
- [BackOffice reservation controller](../../MorWalPizVideo.BackOffice/Controllers/ReservationEventsController.cs)
  scopes reads and writes to the selected channel. Its detail read creates an
  unsaved empty response for a live calendar event without an aggregate.
  Configuration and moderation require calendar update/manage; detail requires
  calendar view/manage. The channel-paged reservation list includes orphaned
  aggregates. The existing
  [repository](../../MorWalPizVideo.Domain/Interfaces/IReservationEventRepository.cs)
  has paging but no attachment lookup for a set of calendar IDs.
- [ReservationEvent](../../MorWalPizVideo.Models/Models/ReservationEvent.cs)
  contains slots and requests in one bounded Mongo aggregate. Each request
  currently has an account ID, status, answers, idempotency data and retention
  deadline; no independent guest name or email is stored. The admin controller
  resolves names and emails via public-account IDs.
- [ReservationEventService](../../MorWalPizVideo.Domain/ReservationEventService.cs)
  admits public requests for a published event and a future slot, checks form
  version and answers, account limits and active capacity, then commits with
  aggregate revision compare-and-swap (CAS). It caps lifetime requests at 500
  per event and limits aggregate and answer sizes. Configuration prevents
  reducing capacity below active occupancy; moderation also checks capacity.
  Slot times are immutable once saved.
- [ServerAPI reservation controller](../../MorWalPizVideo.ServerAPI/Controllers/ReservationEventsController.cs)
  derives the owner from the public-account claim, applies CSRF protection to
  account writes, and serves no-store responses. The public account's
  [history queries](../../MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs)
  filter on account ID.
- [Contract projection](../../MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs)
  computes public `remaining` from regular capacity. Mongo discovery independently
  filters by regular capacity in
  [ReservationEventRepository](../../MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs);
  its mock duplicates this filtering and ordering. The
  [public reservation UI](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx)
  uses `remaining` both for its displayed number and to enable submission.
  The [home page](../../frontend/morwalpizvideo.client/src/routes/home/Component.tsx)
  sums the same values across slots.
- The [public-account directory](../../MorWalPizVideo.BackOffice/Controllers/PublicAccountsController.cs)
  is global and requires `publicaccounts.view`, independently of calendar
  permissions. [Public-account service](../../MorWalPizVideo.Domain/Accounts/PublicAccountService.cs)
  exposes lookup by ID but not a general search. Do not grant directory access
  implicitly to calendar managers.
- [ADR-035](../architecture/adr/ADR-035-public-event-reservations.md)
  records the existing ownership, CAS, privacy, retention and deployment
  decisions. Its delivery record notes that deployed CSRF, real-provider
  contention and operational release gates remain unproven.
- **Revision diagnosis:** the editor displays `event.revision` in
  [attendance detail](../../frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx);
  it is the aggregate concurrency counter, not `formVersion` or a count of
  administrative property changes. [ModerateAsync](../../MorWalPizVideo.Domain/ReservationEventService.cs)
  replaces the aggregate on a real acceptance or revocation; the
  [repository](../../MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs)
  increments its revision on every successful replacement. Public creation,
  answer edits, owner withdrawal, retention cleanup and slug backfill also
  replace it. A no-op moderation or publication returns before replacement;
  configuration save currently replaces the aggregate even when unchanged.
  `formVersion` separately increments for changes to form title, description or
  questions. This source trace explains the behavior; no production event or
  live request was inspected.

## Implemented Behavior

### Navigation

Show an **Attendance** row link only when a reservation aggregate exists for
that calendar event, regardless of publication or number of slots. Use the
calendar event ID, not title or aggregate ID. Preserve the existing detail
page's always-present configuration link and the generic attendance-list link.
An orphaned aggregate remains reachable from the attendance list, not a
nonexistent calendar row.

Add a BackOffice-only, channel-scoped, calendar-view-authorized bounded
attachment lookup for the displayed calendar IDs, returning only matching IDs
and no attendee data. Query by selected channel and IDs in batches, not once per
row; provide matching Mongo and mock implementations. The list loader combines
calendar and attachment results; surface lookup failures rather than silently
claiming no attachments. Test more than one batch and cross-channel IDs.

### Overbooking semantics

For each slot, let `C` be regular capacity, `O` the nonnegative additional
allowance, and `A` the number of retained Pending or Accepted requests. Enforce
`A < C + O` inside every admission CAS attempt, including manual admission.
Return a conflict when the final place is taken. Avoid overflow and reject
non-integers, negatives and totals above the existing 500-request event lifetime
bound. The 500-lifetime-request cap still applies independently even if a slot
appears to have room; do not promise unlimited future availability.

Public projection per future slot:

| State | Public `remaining` |
| --- | --- |
| `A < C` | `C - A` |
| `C <= A < C + O` | `1` |
| `A >= C + O` | `0` |

Elapsed slots remain disabled. Retain the current public DTO shape: this is a
deliberate change in the meaning of `remaining`, which now conveys a display and
admission signal rather than the exact number of remaining physical places.
The anonymous API must not expose the overbooking allowance or exact total.
Ensure discovery, including Mongo filtering and mock ordering, treats the
overbooking-only state as available; preserve the live same-channel calendar
join and future-slot ordering. The home page currently sums `remaining`:
keep that behavior consistent with the new per-slot signal, but change its
wording to **request availability**, not a guaranteed count of physical seats.
The detail label should likewise explain that a request is pending
confirmation, especially when it displays one. A clearer alternative would be
an explicit “requests open / limited availability” label or a true waitlist;
that avoids implying an available physical seat, but is a product change from
the requested numeric display. A waitlist is not part of this proposal.

Admin slot configuration shows regular capacity, additional allowance, actual
active request count, regular places remaining and total admission places
remaining separately. Do not infer active occupancy from a clamped public
`remaining`. A capacity/allowance edit may make `A > C`, but must reject
`A > C + O`; enforce this after re-reading the aggregate at the CAS boundary.
Acceptance of an already-pending request is allowed when occupancy is within
the combined limit. Revocation frees a place. Keep existing immutable slot
times, form versions, limits and retained history.

Persist `O` as an additive integer field on the slot, defaulting missing legacy
values to zero. Admin configuration input must be nullable/optional on the
wire: an old SPA omitting the field preserves the existing value for an
existing slot and uses zero for a new slot. Distinguish omission from explicit
zero. Project admin fields separately from public fields so the UI gets actual
occupancy and the public endpoint does not leak allowance.

### Manual attendee creation

The administrator submits as themselves on behalf of the attendee; the form
answers identify the attendee. Do not require a separate guest name or contact
field, create or impersonate a public account, or associate records by email.
Persist an explicit manual origin and the server-derived effective BackOffice
submitter ID separately from the public-account owner field; do not accept the
submitter ID from the browser. Label the row as manually added by the
administrator and show its answers, not “account unavailable”. If displaying
a name requires a lookup, a missing/deleted administrator must not hide the
request; show the recorded ID or an explicit unavailable label. Under
impersonation, record the effective user consistently with the authorization
model and preserve actual actor attribution according to existing audit
conventions. Manual request answers remain personal data and expire with the
request under the existing retention rule.

Manual requests start **Accepted** and can be created for published or
unpublished configured events. They use the saved questions, the same answer
validation and form-version check, a future slot, the combined capacity check,
lifetime counters, bounded payload and aggregate CAS as public requests.
Admin-only creation requires a live same-channel calendar event, an
authenticated BackOffice user with calendar update/manage and a resolvable
effective user ID. It does not expose manual records in any public account's
profile. Require the existing publication prerequisites (reservations enabled,
Hangfire enabled and not in test mode) for manual creation too, so new personal
data is never accepted when its retention job is not scheduled. This does not
require the event itself to be published and does not toggle publication.
Manual creation must not bypass capacity or lifetime limits.

For safe retries use an admin-supplied idempotency key scoped to the event and
manual-creation operation and submitting administrator; replay only when its canonical request payload
matches, and return a conflict on changed payload. Concurrent manual and public
requests contend on the same aggregate revision. Do not allow manual records to
participate in account-identity grouping, account limit checks or account
profile lookup; do count them for slot occupancy, lifetime limits, moderation
and cleanup. Multiple manual entries by the same administrator, including in
the same slot, are allowed with distinct idempotency keys: they may represent
different people. Legacy records without an origin remain public-account-owned.
Review all account-filtered Mongo and mock history queries, including null or
empty account IDs, so a manual entry cannot appear in public account history.

The admin form should select a saved future slot and answer the saved,
versioned questions using the shared question renderer. Do not silently submit
unsaved configuration/form edits: ask the operator to save or discard them
first. Preserve dirty configuration drafts on a failed write or competing
moderation, and show stale-form, full-slot, contention and validation errors.
If a response is lost, retry the same key and payload without making a
duplicate. Do not send answers to logs.

### Configuration revision versus concurrency revision

Keep the existing aggregate `revision` as the **internal CAS token** and
preserve its existing wire semantics for old clients and all aggregate writes.
Do not stop incrementing it on attendee activity: doing so would allow
concurrent replacements to overwrite reservations. Keep `formVersion` as the
independent stale-answer guard.

Add a persisted, separately projected `configurationRevision` for the
attendance configuration, displayed as **Configuration revision**. Treat
slug, timezone, account/withdrawal limits, form title/description/questions,
slots (including capacity and overbooking), and publication state as
configuration. Increment once per successful material administrative change;
no-op saves, repeated publication, submissions, attendee acceptance/revocation,
answer edits and retention cleanup do not increment it. A calendar event's
separately owned title or calendar revision is not part of this counter.
Initialize existing configured aggregates without the field to a clearly
documented baseline of 1, new unsaved drafts to 0, and a newly created
configuration to 1; do not pretend historical edit counts are recoverable.
Treat slug backfill as a material change to slug and increment it once; retries
or already-populated slugs do not.

Use the new configuration revision for the new SPA's optimistic configuration
save and publication checks, while always committing through aggregate CAS.
When only attendee data changed, reload the latest aggregate inside the CAS
retry, revalidate occupancy and account limits against it, and apply the
configuration without overwriting requests. If configuration changed, reject
the stale draft without losing it. A no-op save returns the current aggregate
without incrementing either counter, after checking the expected configuration
revision and validating input. No-op detection must compare normalized
persisted configuration, not raw request representation, and handle question
imports and generated IDs consistently; do not silently discard a requested
form replacement.

Maintain backward compatibility with old SPAs: keep the existing aggregate
`revision` and existing request fields, and add an optional expected
configuration revision. If supplied, use configuration conflict semantics;
if absent, enforce the existing aggregate-revision behavior. Do not reinterpret
an old `revision` field. Continue using the aggregate token for moderation,
including request state validation and retries; a successful moderation changes
the internal counter and the request's own revision, but not the displayed
configuration revision. Update dirty-draft bookkeeping so publication or
attendee mutations never silently rebase or overwrite an unsaved draft.

### UI direction

This is a **refinement**, not a redesign. Both admin task surfaces and the
public registration form are **Operate** surfaces. Preserve BackOffice React
Bootstrap and the public client's editorial conventions and Italian copy.
The public [DESIGN.md](../../frontend/morwalpizvideo.client/DESIGN.md) is
available; no public `PRODUCT.md` or BackOffice `PRODUCT.md`/`DESIGN.md` was
found in the repository scan. For implementation, use the installed
Impeccable `shape` workflow for the manual form's interaction, then `harden`
for loading, errors, responsive behavior and accessibility; do not replace the
existing visual direction. Capture and inspect desktop and narrow/mobile
states for configured, empty, full, overbooking-only, submission and error
cases, including keyboard navigation, labels, focus, live feedback and contrast.

## Impacted Projects

- **Models, Domain, Contracts:** aggregate, admission invariants, repository
  filtering and separate public/admin DTO projection.
- **BackOffice:** attachment lookup and authorized manual registration.
- **ServerAPI:** public endpoint contract behavior changes via shared
  projection and Domain; keep claim-based admission and CSRF unchanged.
- **BackOffice.Tests:** domain, both hosts, authorization and Mongo/mock parity.
- **Shared frontend models/services:** additive admin DTOs and API calls;
  inspect consumers before changing shared types.
- **BackOffice SPA:** calendar shortcut, slot configuration and manual form.
- **Public client:** slot availability, home wording and focused tests.
- **Shared layout:** reuse existing question component; no new shared UI
  package or change presumed necessary. Other frontend workspaces and standalone
  tools: verify-only; no feature work planned.
- **Deployment:** coordinate both API hosts, admin SPA and public client;
  preserve existing reservation feature and cleanup activation gates.

## Impacted Files

### Modify

- [ReservationEvent.cs](../../MorWalPizVideo.Models/Models/ReservationEvent.cs):
  additive slot allowance, manual origin/submitter and configuration revision.
- [ReservationEventService.cs](../../MorWalPizVideo.Domain/ReservationEventService.cs):
  shared admission, capacity validation, moderation, idempotency and manual
  operation; do not relax public ownership.
- [IReservationEventRepository.cs](../../MorWalPizVideo.Domain/Interfaces/IReservationEventRepository.cs)
  and [ReservationEventRepository.cs](../../MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs):
  attachment lookup, discovery and Mongo/mock parity.
- [ReservationContracts.cs](../../MorWalPiz.Contracts/Contracts/ReservationContracts.cs)
  and [ReservationContractUtils.cs](../../MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs):
  compatible configuration/admin DTOs, manual request contract and safe public
  availability projection.
- [BackOffice reservation controller](../../MorWalPizVideo.BackOffice/Controllers/ReservationEventsController.cs):
  channel/permission-protected lookup and manual mutation; admin projection.
- [Shared reservation models](../../frontend/fe-packages/models/src/reservations.ts),
  [reservation service](../../frontend/fe-packages/services/src/reservationService.ts)
  and, if required, its existing endpoint constants: types and admin calls.
- [Calendar list loader](../../frontend/back-office-spa/src/routes/calendarEvents/index/loader.ts)
  and [component](../../frontend/back-office-spa/src/routes/calendarEvents/index/Component.tsx):
  attachment state and conditional ID-based link.
- [Attendance detail](../../frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx):
  capacity controls, actual counts, manual form, state and error handling.
- [Public reservation component](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx)
  and [home component](../../frontend/morwalpizvideo.client/src/routes/home/Component.tsx):
  truthful request-oriented wording and consistent availability.
- Existing focused tests:
  [domain](../../MorWalPizVideo.BackOffice.Tests/Features/ReservationEventTests.cs),
  [endpoints](../../MorWalPizVideo.BackOffice.Tests/Features/ReservationEventEndpointTests.cs),
  [Mongo](../../MorWalPizVideo.BackOffice.Tests/Features/ReservationEventMongoTests.cs),
  [attendance routes](../../frontend/back-office-spa/src/routes/reservationEvents/routes.test.tsx),
  [attendance component](../../frontend/back-office-spa/src/routes/reservationEvents/detail/Component.test.tsx),
  [calendar routes](../../frontend/back-office-spa/src/routes/calendarEvents/routes.test.ts),
  [reservation UI](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.test.tsx),
  [home UI](../../frontend/morwalpizvideo.client/src/routes/home/Component.test.tsx),
  and [shared reservation service](../../frontend/fe-packages/services/src/reservationService.test.ts).

### Add

Focused calendar-list component tests in the existing calendar feature test
area if current files cannot exercise the conditional row shortcut. No new
application module or service is required without further evidence.

### Generated/Migration

No automatic Mongo backfill is required for zero-default slot allowances.
No new index is presumed; verify the existing channel/event index supports the
bounded lookup and provider query. A manual-attendee BSON shape requires a
compatible-reader rollout and a documented rollback barrier, not an EF
migration.

### Documentation

Update [ADR-035](../architecture/adr/ADR-035-public-event-reservations.md),
[backend architecture](../architecture/backend.md), and this handoff with the
approved identity semantics, actual implementation, test evidence and residual
risks. Update public-facing feature documentation if the physical-place versus
request distinction needs communicating.

### Verify Only

[ServerAPI controller](../../MorWalPizVideo.ServerAPI/Controllers/ReservationEventsController.cs),
[retention job](../../MorWalPizVideo.BackOffice/Jobs/ReservationRetentionJob.cs),
[shared question renderer](../../frontend/fe-packages/layout/src/components/CustomFormQuestions.tsx),
account history/profile and transport isolation; change only if tests establish
a direct requirement. Check all consumers of changed shared contracts and
release workflows before deployment.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | BackOffice adds scoped attachment lookup and manual admission; shared Domain owns invariant. ServerAPI keeps public claim ownership. |
| Frontend/UI | Calendar row, attendance form/configuration and public request indicators; no redesign. |
| Database/Data | Add slot allowance, explicit manual origin/submitter and independent configuration revision; answers remain in the bounded aggregate with existing retention. |
| Contracts/Models | Additive admin fields and optional configuration token; preserve aggregate token for old clients; public `remaining` semantic change; never expose manual PII or exact allowance publicly. |
| Authentication/Authorization | Existing calendar view/update permissions and selected channel; no implicit global account-directory access. |
| Validation | Nonnegative integer allowance and bounded sum, active occupancy, questions, form version, identity and duplicate/replay rules. |
| Cache | Reservation responses are no-store; no new output cache or eviction tag. Revalidate client state after admission/conflict. |
| Configuration/Secrets | No new secret or setting planned; apply the existing reservation and Hangfire publication prerequisites to manual creation as a retention safety gate. |
| Logging/Telemetry | Record structured non-PII outcome/conflict categories; do not log answers, name, email or idempotency payload. |
| Background Jobs | Existing retention job remains authoritative; verify manual identity is removed with expired requests. |
| Deployment/Operations | Both hosts must understand data and admission before allowance or manual entries are enabled; provider parity and actual concurrency are release gates. |
| Backward Compatibility | Missing allowance is zero; old SPA omission preserves it. Older writers and readers cannot safely be assumed compatible with new persisted fields. |

## Reuse Opportunities

Reuse revision-CAS, `ValidateAnswers`, bounded aggregate checks, retention,
status transitions, request idempotency and channel-scoped permission patterns.
Reuse existing shared question rendering, reservation transport, account-neutral
DTO patterns, protected route loader and toast/error feedback. Extract only
shared admission calculations or validation needed to keep public and manual
paths consistent; do not create a separate reservation store or client.

## Risks

| Rank | Risk / surface | Mitigation and verification signal |
| --- | --- | --- |
| High | Old API replacement writers erase allowance or cannot deserialize manual identity; mixed hosts may admit beyond the intended limit or lose personal data. | Deploy compatible readers/writers everywhere before new data; gate activation; exercise old/new client and writer scenarios; prohibit unsafe binary rollback. |
| High | Concurrent public/manual admissions exceed the combined cap. | Same aggregate CAS and repeat all checks on each retry; independent Mongo clients race for the final place and exactly one succeeds. |
| High | Splitting display revision from CAS causes lost attendees or stale configuration writes. | Keep aggregate CAS for every replacement, re-read and revalidate on retries, and reject stale configuration token; test configuration versus concurrent admission and two conflicting editors. |
| High | A manual identity leaks through account history, cross-channel reads or logs. | Separate identity kinds, least-privilege endpoints, account-filter tests, no-store, redacted logs and retention test; verify denied channel/permission cases. |
| Medium | Displaying “1 available” implies a guaranteed physical place, despite no remaining regular seats. | User approved the numeric signal; label as request availability and pending confirmation; verify overbooking-only copy. |
| Medium | Discovery or homepage disagrees with detail/admission, including at the 500-lifetime cap. | Cover Mongo, mock, contract, home, detail and final-place boundaries; show explicit admission-limit error if lifetime cap is reached. |
| Medium | Manual submission loses unsaved configuration or duplicates on retries. | Require saved form, preserve drafts and stable idempotency key; test lost response, stale revision/form and replay mismatch. |
| Medium | Provider differences or old public assets misrepresent availability. | Test actual target Mongo-compatible provider and staged browser deployment; monitor conflicts and disable new writes on rollback. |

## Technical Debt

- The calendar loader currently catches failures and returns an empty list.
  Do not repeat this for attachment lookup; broader loader cleanup is outside
  scope unless necessary for truthful error handling.
- Public `remaining` combines presentation and eligibility; retain it for
  compatibility here but document its changed meaning. A separate boolean and
  truthful availability label would be a later contract evolution.
- The existing deployment/CSRF, contention and retention operational gaps in
  the original reservation handoff remain release blockers, not solved by this
  feature.
- Existing lifetime cap can make a slot look open while admission is rejected;
  ensure the new path does not conceal that outcome. A broader cap redesign is
  out of scope.

## Delivery Status

The requested feature work and focused source tests are complete. The model,
domain, Contracts, BackOffice API, shared frontend contracts/services, calendar
shortcut, attendance editor, public availability copy, focused tests and
architecture records are updated.

Completion boundary: the requested workflows, configuration revision and their direct
compatibility/verification requirements only. Stop before waitlists, automated
notifications, unrelated account changes or other backlog work.

## Validation Performed And Remaining

- `yarn --cwd frontend build:shared` — passed.
- `yarn --cwd frontend workspace @morwalpizvideo/services test --passWithNoTests=false --run src/reservationService.test.ts` — 3 passed.
- `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run src/routes/calendarEvents/Component.test.tsx src/routes/reservationEvents/detail/Component.test.tsx src/routes/reservationEvents/routes.test.tsx` — 39 passed.
- `yarn --cwd frontend workspace morwalpizvideo.client test --passWithNoTests=false --run src/routes/reservations/Component.test.tsx src/routes/home/Component.test.tsx` — 17 passed.
- `yarn --cwd frontend workspace back-office-spa build` — passed; Vite reported the existing large-chunk advisory.
- `yarn --cwd frontend workspace morwalpizvideo.client build` — passed; Vite reported the existing `env-config.js`, large-chunk and stale Browserslist advisories.
- `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false` — passed with existing package advisory, NU1510 and nullable warnings.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~ReservationEvent"` — 32 passed, 3 Mongo-provider tests skipped because `RESERVATION_TEST_MONGO_URI` was not set.

Not run: full frontend suites, real Mongo-provider
contention and aggregation checks, deployed cross-host auth/CSRF, Hangfire
operation, browser-based responsive/visual inspection, and backup/restore
retention verification. These remain pre-release checks; no deployed feature
activation is implied by these source-level results.

## Migration And Rollback

1. Deploy compatible BackOffice and ServerAPI readers and writers, with
   allowance zero and no manual entries, before activating either new
   capability or relying on configuration revisions. Verify legacy Mongo reads
   and API behavior; missing configuration revision means baseline 1 for
   existing aggregates. No historical revision count can be reconstructed and
   no backfill is necessary. Deploy UI after compatible servers.
2. Keep old SPA writes compatible by preserving omitted allowance. Do not run
   old API binaries alongside new writers once nonzero allowance or manual
   records or configuration revision exist: whole-document replacement can
   discard fields, old admission ignores the combined policy, and old writers
   cannot maintain the configuration counter. Public cached old assets may
   misdescribe the changed meaning; deploy public assets with the API and
   verify actual caching behavior.
3. Stop new admission/administrative creation first on rollback. Keep the
   compatible hosts and retention job running to manage existing requests.
   Reducing allowance to zero is allowed only after active occupancy is at or
   below regular capacity. Do not delete attendees or silently revoke them to
   make rollback possible. Manual records cannot be safely handed to an old
   writer; retain the compatible version or forward-fix. Review backup expiry
   and restore-time cleanup for newly stored personal data.
4. Preserve current feature-disabled and Hangfire gates and verify deployed
   CSRF, provider compatibility, monitoring and retention before enabling.
   No auth, SQLite, cache schema or secrets migration is planned.

## Open Questions

None identified. Assumptions: manual entries select saved future slots and
obey all capacity and lifetime limits; the administrator's effective
BackOffice identity is the submitter, not a public-account owner.
