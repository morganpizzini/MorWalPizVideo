# Reservation withdrawal and profile layout handoff

Status: Implemented in source; production deployment and real-provider/browser
verification remain outstanding.

## Outcome

Let a public-account owner withdraw an eligible reservation, controlled by a
per-event setting in BackOffice. Align the profile information card with the
reservation-history width, move logout into its own section above the
information, and align Save to the right. This is a refinement, not a redesign.

The user confirmed that the limit is a number of days, both pending and accepted
reservations may be revoked, and the button is hidden after the limit. The user
also confirmed that zero days means a user can revoke whenever they want. The
implementation treats zero as no time cutoff, including after the slot starts
while the request is still retained. A positive value is a whole 24-hour
threshold before the slot start; the current event setting applies to existing
reservations. Revocation uses the existing `Revoked` status.

## Implementation

- `MorWalPizVideo.ServerAPI/Controllers/ReservationEventsController.cs` exposes
  account-authenticated history, answer editing and revocation, deriving
  ownership from the account claim and requiring CSRF on unsafe account writes.
  Responses are no-store.
- `MorWalPizVideo.Domain/ReservationEventService.cs` admits pending requests,
  counts pending and accepted requests against capacity and account limits, and
  makes aggregate changes using bounded revision-CAS retries. Admin moderation
  changes pending/accepted requests to `Revoked`; a revoked request is terminal.
  Answer edits currently remain possible even after revocation until retention
  expires. History and answer edits do not depend on publication being enabled.
- `MorWalPizVideo.Models/Models/ReservationEvent.cs` stores event settings and
  requests in a single aggregate. `withdrawalLimitDays` defaults to zero for
  old Mongo documents.
  `MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs` uses an
  explicit Mongo history projection, so new event properties needed for history
  are not automatically projected.
- BackOffice's `ReservationEventsController.cs` and
  `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`
  load and save event configuration using the aggregate revision. The service
  reconstructs the event during configuration save.
- `MorWalPiz.Contracts/Contracts/ReservationContracts.cs` and
  `ReservationContractUtils.cs`, along with
  `frontend/fe-packages/models/src/reservations.ts` and
  `frontend/fe-packages/services/src/reservationService.ts`, define the shared
  contracts, projections and transport. The history page calls the account
  transport and displays all three current statuses.
- `frontend/morwalpizvideo.client/src/routes/account/Components.tsx` uses shared
  `AccountForm`, whose `header` and `submitClassName` props already offer local
  customization. `style.scss` caps account cards at 30rem, while
  `reservationHistory.scss` caps history at 56rem. The submitted screenshot
  shows the resulting mismatch and places logout beside Save.
- `docs/architecture/adr/ADR-035-public-event-reservations.md` records
  reservation ownership, CSRF, CAS, capacity, retention and rollout constraints.
  The checked-in public-client `DESIGN.md` is relevant visual context; no
  `PRODUCT.md` was found for that client.

## Behavior And Compatibility

### Event setting and compatibility

Add a nonnegative integer withdrawal lead time in days to the reservation
aggregate, admin configuration and admin detail response. Zero means no time
cutoff; positive values permit revocation only while remaining time to slot
start is greater than the configured number of 24-hour days. Store it per event,
not per slot; derive each deadline from its own immutable UTC slot start. The
label and help text must explain days, the slot-relative deadline, and that
changing the setting affects existing reservations.

Missing Mongo fields default to zero days, as do newly configured events until
an admin changes the number. The incoming admin save field is nullable/optional:
omission means preserve the current setting on an update and use zero on
creation. This prevents a still-running old admin SPA from silently resetting
the new policy. The BackOffice UI always sends the chosen value, retains it in
dirty drafts and resets it on successful save/revalidation as it does the other
settings. Display server-side validation errors. Do not use this nullable
convention as a silent success for malformed values.

### Withdrawal

The profile-owned POST revoke endpoint uses the existing
`ReservationRevisionRequest` body. Authenticate with the public-account scheme,
validate CSRF, derive account identity from the claim, and use the repository's
account-filtered request lookup; return the existing not-found shape for another
owner. Do not require the event still to be published, its calendar source to
exist, or discovery/admission to be enabled: owners should be able to withdraw
existing reservations when admissions are stopped. Use the existing title snapshot
fallback and no-store response.

In the domain service, for each CAS attempt re-read the aggregate and request,
then verify retention, expected request revision, pending/accepted status and,
for positive limits, that the remaining time is greater than the configured
number of 24-hour days. At the exact positive deadline withdrawal is closed;
zero has no deadline, even after slot start. Use `TimeProvider` and
overflow-safe lead-time
arithmetic. Change only status, update time and request revision, preserving
answers, idempotency key and retention. Replace the aggregate through existing
CAS and return the updated request projection. Recheck all rules after every
failed CAS; do not allow stale writes to overwrite moderation, a new policy,
answer changes or admission. A repeat with a stale revision returns conflict;
the UI refreshes rather than claiming success. Clearly report deadline-passed,
terminal-state, stale revision and contention failures.

Since `Revoked` is already excluded from active counts, the successful CAS
releases slot capacity and the per-account active allowance without decrementing
lifetime counters or removing history. Do not reissue the old creation
idempotency key for a new reservation. This deliberately does not distinguish an
admin revocation from an owner withdrawal in stored status or labels; confirm
that this is acceptable.

Expose a withdrawal deadline on private request summaries so the UI can show
eligible actions and explain the cutoff. Derive the timestamp from the current
policy and slot start; it is not authorization. Include
the underlying field in the Mongo history projection. All `ToRequest` call sites,
including history, mine, create, answer update and BackOffice attendees, must
remain consistent. The server independently checks status, ownership and current
deadline at mutation time. Client time is advisory and stale data can fail with
a clear reload/retry message. On success replace only the affected item with the
returned summary, leaving history, pagination and answer editing intact.

### Profile and admin UI

Use the existing profile-only wrapper and `AccountForm` extension points rather
than changing the shared component's default layout. A profile-scoped class
widens the card to the same 56rem ceiling as history with responsive gutters.
Place `Esci` in a distinct header section above the profile information; use
the submit styling prop to align `Salva` to the right. `AccountForm` receives
one optional card class so other account form consumers retain their existing
layout. Preserve form semantics,
the existing logout handler, profile save/error behavior and the appearance of
login, registration, account mail and other applications.

In history show an Italian withdrawal action only for active requests with a
future deadline; after the deadline the button must not be shown. A concise
deadline or unavailable explanation can be shown when appropriate. Confirm the
destructive action before submitting, provide pending,
success and actionable failure states, prevent duplicate submissions, and keep
keyboard/focus and accessible status announcements usable. A failure must not
optimistically mark a reservation revoked. Avoid showing unrelated personal
information.

Impeccable implementation lens: both surfaces are **Operate**, and this is a
targeted refinement preserving the public client's `DESIGN.md`, light/dark
tokens, existing Bootstrap controls and the BackOffice editor's conventions.
Use the narrow `layout` workflow for the profile and `harden` checks for
withdrawal states; inspect actual rendered desktop and mobile states, including
keyboard use, zoom and long localized text. The supplied screenshot is
before-state evidence, not an approved replacement design.

## Impacted Projects

- `MorWalPizVideo.Models`, `MorWalPizVideo.Domain`, `MorWalPiz.Contracts`:
  policy persistence, invariants, DTOs and projections.
- `MorWalPizVideo.ServerAPI`, `MorWalPizVideo.BackOffice`: account withdrawal
  and authorized configuration respectively; no API-to-API reference.
- `MorWalPizVideo.BackOffice.Tests`: domain, controller and optional real Mongo
  tests for both hosts.
- Frontend shared models and services; public client account/profile; BackOffice
  SPA event editor and their focused tests. Shared `AccountForm` gains an
  optional card class without changing other consumers' defaults.
- Deployment: coordinated binary/SPA rollout and compatibility review; no
  topology, new infrastructure, job, package or independent tool change.
  Other consumers of shared contracts are verify-only.

## Impacted Files

### Modify

- `MorWalPizVideo.Models/Models/ReservationEvent.cs`: persisted policy and default.
- `MorWalPizVideo.Domain/ReservationEventService.cs`: save validation,
  preservation, deadline rule and owner withdrawal with CAS.
- `MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs`: Mongo history
  projection; preserve mock/Mongo parity.
- `MorWalPiz.Contracts/Contracts/ReservationContracts.cs` and
  `ReservationContractUtils.cs`: additive admin and private request fields.
- `MorWalPizVideo.ServerAPI/Controllers/ReservationEventsController.cs`:
  account endpoint and DTO.
- `MorWalPizVideo.BackOffice/Controllers/ReservationEventsController.cs`:
  map setting for default, save and detail responses.
- `frontend/fe-packages/models/src/reservations.ts`: typed contract.
- `frontend/fe-packages/services/src/endpoints-frontend.ts`,
  `reservationService.ts` and `index.ts`: endpoint, account transport and export.
- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`:
  edit and round-trip policy.
- `frontend/morwalpizvideo.client/src/routes/account/ReservationHistory.tsx`
  and `ReservationHistory.test.tsx`: withdrawal UI and behavior.
- `frontend/morwalpizvideo.client/src/routes/account/Components.tsx`,
  `Components.test.tsx` and `style.scss`: profile-only layout.
- `frontend/fe-packages/layout/src/components/AccountForm.tsx`: optional
  profile-only card class, preserving the shared default.
- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.test.tsx`
  and `routes.test.tsx`: admin field behavior and updated contract fixture.
- `MorWalPizVideo.BackOffice.Tests/Features/ReservationEventTests.cs` and
  `ReservationEventEndpointTests.cs`: domain and auth/CSRF regression coverage.
- No other application fixtures required changes.

### Add

None.

### Generated/Migration

The field is additive and defaults to zero for missing documents. No Mongo
index or data backfill is required.

### Documentation

- `docs/architecture/adr/ADR-035-public-event-reservations.md`,
  `docs/architecture/backend.md` and the existing reservation delivery record
  now describe revocation, compatibility and rollout.

### Verify Only

- `frontend/fe-packages/layout/src/components/AccountForm.tsx` consumers:
  profile-only styling must preserve login, registration and account-mail
  layouts.
- `frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx`:
  shared summary remains compatible and rebooking behavior remains intact.
- Shared model/service export indices, reservation endpoint and route tests,
  public account transport/CSRF tests, package manifests, CI and deploy
  workflows; other shared-package consumers for build compatibility.
- `docs/architecture/testing.md`, `docs/architecture/frontend.md`,
  `docs/architecture/security.md`, and the existing reservation feature handoff.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Add account-owned endpoint; extend existing config and CAS service. |
| Frontend/UI | Admin policy control; profile-only layout and withdrawal states. |
| Database/Data | Add one aggregate setting; no request deletion or counter rewrite. |
| Contracts/Models | Add optional-compatible admin input, admin setting and private deadline; preserve old response consumers. |
| Authentication/Authorization | Public account claim and CSRF; existing channel-scoped BackOffice permissions unchanged. |
| Validation | Server owns numeric range, eligibility, status, deadline, revision and owner checks. |
| Cache | Reservation responses are no-store; no output-cache tag or cross-API purge expected. |
| Configuration/Secrets | Per-event domain data only; no environment configuration or secrets. |
| Logging/Telemetry | Existing exception/error handling; no answers or account PII in logs. |
| Background Jobs | Retention unchanged; withdrawal does not bypass cleanup. |
| Deployment/Operations | Coordinated host/SPA rollout; Mongo compatibility and existing account CSRF gates remain. |
| Backward Compatibility | Missing field is zero days; old admin submissions preserve setting on new backend; old binaries can discard new data on full replacement. |

## Reuse Opportunities

Reuse `TimeProvider`, `GetByRequestAsync`, `TryReplaceAsync`, existing reservation
revision body, account transport and CSRF mechanism, no-store controller,
`Revoked` and active-count logic, `AccountForm` header/submit props, Bootstrap
controls, existing feature fixtures and test clock. No shared UI extraction or
new state management is justified.

## Risks

| Rank | Risk and affected surface | Mitigation and verification signal |
| --- | --- | --- |
| High | Old BackOffice binary reconstructs and replaces aggregates without the new field, resetting the policy to zero on read and potentially permitting later withdrawal than intended. | Upgrade all writers before setting policies; prevent old-writer rollback. Test old SPA payload against new host; rehearse recovery from compatible backup or forward fix. |
| High | Competing moderation, policy change, withdrawal or admission could lose updates or capacity. | Revalidate after aggregate CAS failure; deterministic concurrency tests and real Mongo independent-client evidence show no lost write or overbooking. |
| High | Another user withdraws a request or CSRF bypasses account ownership. | Claim-scoped lookup, no identifier-supplied owner, existing CSRF check; cross-account and missing-CSRF endpoint tests. |
| Medium | Deadline display can be stale if the setting changes or browser clock differs. | Server validates current policy; profile reports failure rather than optimistic success. |
| Medium | Mongo projection omits policy, producing misleading history, or legacy documents cannot deserialize. | Explicit projection and live Mongo missing/present-field history test. |
| Medium | `Revoked` hides who initiated cancellation, or repeat bookings exhaust lifetime cap. | Obtain product acceptance; preserve existing lifetime cap and test rebooking; distinct audit/status is out of scope unless requested. |
| Medium | Deployed account CSRF/auth or provider behavior differs from mock tests. | Retain ADR-035 activation gates and verify real-origin flow, real Mongo and capacity after withdrawal. |
| Low | Layout leaks into other account forms or themes. | Profile-scoped styling and mobile/desktop light/dark screenshot and keyboard checks; verify shared consumers. |

## Technical Debt

- Current answer editing includes revoked requests until retention expires.
  Preserve it; any change is separate product scope.
- `Revoked` does not identify initiator; audit provenance or notifications are
  separate work unless the user requires them.
- Public-account deployed CSRF/browser and Mongo/Hangfire operational evidence
  are existing release gates, not solved by this change.
- Existing lifetime admission cap counts withdrawn attempts; preserve it rather
  than changing abuse or retention policy.

## Implementation And Validation

1. **Confirmed policy:** zero means no time cutoff, even after slot start while
   the request is retained; positive values are 24-hour days before the slot;
   owners can revoke pending and accepted requests.
2. **Data and contract:** add tolerant policy default, optional-compatible save
   input and admin output; verify omitted/zero/positive values and Mongo history
   projection. Owner: Models, Contracts, Domain, BackOffice.
3. **Domain and API:** implement owner lookup, revision-checked revocation,
   per-attempt policy/clock checks, consistent private deadline projection,
   CSRF, no-store and structured error responses. Gate on focused domain/API
   tests, including competing writes and old payload preservation.
4. **BackOffice:** add and round-trip the numeric day setting with clear deadline
   meaning, valid bounds, dirty draft and revision handling. Gate on editor and
   route tests, including server rejection and revalidation.
5. **Public client:** add account service, update history action/state and
   profile layout without affecting other account screens. Gate on shared
   service and component tests and on rendered responsive/accessibility checks.
6. **Documentation and rollout:** architecture records and the existing
   reservation delivery record now include revocation. Deploy compatible API
   writers before the new client and do not roll back to writers that discard
   the policy. Real Mongo and deployed account browser verification remain
   outstanding release gates.

Completion boundary: one configurable deadline policy, owner withdrawal, profile
layout and directly related tests/docs. No email, waitlist, refund, new status,
retention, account or reservation redesign.

## Testing Strategy

- `MorWalPizVideo.BackOffice.Tests/Features/ReservationEventTests.cs`: zero and
  positive day limits, before/equal deadline with a controlled clock, both
  request statuses, wrong owner, missing-field preservation, invalid limits,
  request revision, and retained-history/lifetime behavior.
- `ReservationEventEndpointTests.cs`: authentication, missing CSRF, and no-store
  behavior. Admin authorization and configuration endpoint behavior remain
  broader test candidates. Focused command passed 29 backend tests:
  `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~ReservationEventTests|FullyQualifiedName~ReservationEventEndpointTests"`.
- `ReservationEventMongoTests.cs`: real Mongo absent/new field deserialization,
  history projection and concurrent independent writers, only against the existing
  explicitly disposable test fixture. Not run for this change.
- `frontend/fe-packages/services/src/reservationService.test.ts`: request path,
  revision body and account-transport behavior (3 tests passed).
- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.test.tsx`
  and `routes.test.tsx`: saved/default policy and outgoing config. Focused
  component test passed (3 tests).
- `frontend/morwalpizvideo.client/src/routes/account/ReservationHistory.test.tsx`
  and `Components.test.tsx`: revoke success and hidden-after-deadline behavior,
  preserved answer editing/pagination and profile layout order (11 tests passed).
- Shared models/services built successfully. Focused services tests passed
  (3 tests); public client account tests passed (11 tests).
- The broader BackOffice SPA workspace run passed 483 tests; the final focused
  reservation editor run passed 3 tests.
- `yarn --cwd frontend workspace morwalpizvideo.client build` and
  `yarn --cwd frontend workspace back-office-spa build` passed TypeScript and
  production bundling.
- Impeccable layout detection returned no findings on the public profile,
  BackOffice event editor, or shared account form.
- Visual: source and responsive CSS inspected against the submitted screenshot;
  no rendered browser capture was available because Chrome/Chromium is not
  installed in the environment.
- Not proven here: real Mongo provider behavior, cross-client event mutations,
  real-origin public-account CSRF, deployed browser accessibility, cancellation
  availability in deployed persistence, and backup/restore behavior.
- Follow `docs/architecture/testing.md`; serialize .NET build/test writes and
  build shared frontend packages before consumers.

## Migration And Rollback

Legacy Mongo documents without the setting allow revocation without a time
cutoff under the confirmed zero-day default; no data backfill, index, SQLite,
authentication or cache migration is required. Deploy compatible
ServerAPI and BackOffice binaries to all writer instances before exposing the
new admin control or setting any policy. The new server preserves the policy
when an older SPA omits it; an older server writer cannot preserve the new
field, so deploy order and rollback must account for this. Then deploy
shared-package consumers and configure selected events. Monitor revocation
conflict/error rates, availability and retention without logging PII. Existing
reservation activation and CSRF gates still apply.

Reverting only the public UI stops presenting withdrawal but does not restore
already revoked requests or block a caller using the endpoint. There is no
per-event disabled setting; stopping withdrawals requires a reviewed compatible
server-side change or operational measure while retaining history and cleanup.
Rolling back to an old writer
after policies are stored can erase them on subsequent full-document replacement;
prefer a forward fix or retain compatible writers, and verify any restoration
against concurrent updates and retention requirements. Do not automatically
reactivate withdrawn reservations.

## Confirmed Product Decisions

- Zero days means no time cutoff, including after slot start while the request
  remains retained.
- Positive values are 24-hour days before the reserved slot start.
- Owners can revoke both pending and accepted requests.
- Revocation reuses the existing `Revoked` status, which does not identify
  whether the owner or an administrator revoked a request; this distinction is
  out of scope.
