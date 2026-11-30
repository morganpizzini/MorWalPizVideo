# Shooting Range punch cards

Status: implemented and verified locally. Deployment and target-environment
verification remain operational release gates.

## Outcome

Add tenant-configured entrance cards, member requests and administrator
issuance, reservation-linked usage, and an administrator-maintained paid/unpaid
indicator. The application records a declaration only: it does not collect
money, calculate prices, issue invoices, or integrate with a payment provider.

The user confirmed that unpaid cards remain fully usable, rejected and
cancelled bookings do not return an entrance, members may hold multiple cards
and use the oldest available card first, and returning an entrance for a
no-show removes that reservation's entry from the card. A later reservation is
an independent use. Other assumptions are proposed rather than confirmed. In
particular, card payment status must not be presented as proof that an
individual reservation is paid.

## Baseline Evidence

- The independent Range API uses tenant-bound authentication and Azure SQL,
  not the shared MongoDB backend. Its repository set is selected in
  [Program.cs](../../MorWalPizVideo.ShootingRange/Program.cs); the
  [architecture guide](../shooting-range-architecture.md) describes the
  tenant boundary and existing reservation rules.
- [ShootingRangeService.cs](../../MorWalPizVideo.ShootingRange/Services/ShootingRangeService.cs)
  creates member bookings as Pending and admin bookings as Approved. Both
  perform admission inside `ExecuteGuardedAsync`. Separate operations handle
  approval/rejection, member cancellation, admin cancellation, attendance
  marking and attendance correction. Restoring an inactive booking rechecks
  admission.
- [SqlServerShootingRangeRepositories.cs](../../MorWalPizVideo.ShootingRange/Repositories/SqlServerShootingRangeRepositories.cs)
  uses a SQL transaction and a global mutation guard; the mock repository has
  snapshot rollback, while the EF in-memory provider has no SQL transaction.
  [ShootingRangeDbContext.cs](../../MorWalPizVideo.ShootingRange/Repositories/ShootingRangeDbContext.cs)
  applies tenant filters and tenant-qualified restrictive relationships.
- [ShootingRangeController.cs](../../MorWalPizVideo.ShootingRange/Controllers/ShootingRangeController.cs)
  uses authenticated member operations, role-protected admin operations and
  antiforgery on writes. Its full-replacement admin configuration endpoint
  explicitly preserves the separate booking policy fields.
- The [member/admin DTOs](../../MorWalPizVideo.ShootingRange/Contracts/ShootingRangeContracts.cs)
  intentionally separate attendance details from member bookings. Admin
  booking history is bounded and paged. Sharing a slot creates separate
  bookings for each participant.
- [AdminBookings.tsx](../../frontend/shooting-range.client/src/AdminBookings.tsx)
  contains booking and no-show actions; [Admin.tsx](../../frontend/shooting-range.client/src/Admin.tsx)
  owns configuration and user administration. [App.tsx](../../frontend/shooting-range.client/src/App.tsx)
  previously showed the account name as a span. The
  [routes](../../frontend/shooting-range.client/src/routes.tsx) previously
  had no profile page.
- The Range client uses its own [API transport](../../frontend/shooting-range.client/src/api.ts)
  and React Router [loaders/actions](../../frontend/shooting-range.client/src/routeData.ts).
  Existing UI is Italian. No Range-specific PRODUCT.md or DESIGN.md was found;
  the current Range UI and shared layout theme are the visual baseline.

## Implemented Design

### Card catalogue, request and issuance

- Each tenant maintains an enabled list of distinct positive integer entrance
  counts; administrators enter values freely, with no price or currency.
  Validate integral values, duplicates, at most 100 options and a maximum of
  10,000 entrances at the API boundary. Removing a size prevents new requests/assignments;
  existing cards and pending requests retain their original entrance count.
- A member requests an enabled size for their own account. Allow one pending
  request per member; show its status and permit a new request after a decision.
  Requests snapshot the size. Admins can approve a pending request, with an
  explicit paid/unpaid selection, or reject it; issuance and request decision
  are one guarded transaction. A request approved twice must not issue twice.
- An administrator can issue a configured size directly to an approved member
  and explicitly choose paid/unpaid; they can subsequently correct that flag.
  A card is usable whether marked paid or unpaid: this is an operational
  declaration, not a payment system. Card views distinguish exhausted cards,
  current balances and historical usage.
- Multiple issued cards may coexist. For a new reservation use the oldest
  issued card with available entrances, breaking ties by stable card ID. The
  balance is capacity minus currently counted linked reservations; never allow
  a negative balance. Exhausted cards remain in history.

### Reservation coverage and lifecycle

- A card entry is reserved **at booking creation**, including Pending,
  direct-admin and each friend's separate booking. The guarded transaction
  rechecks the owner, card and remaining balance, creates the booking and its
  card-usage association together, or creates a normal uncovered booking if
  no entrance is available. Booking failure leaves no card usage. Existing
  capacity and admission rules remain authoritative.
- Store one association per card-covered reservation with the card, booking
  and owner. Derive balance from existing associations, not an independently
  editable counter. Expose bounded card usage history with booking date, local
  interval, bay and status. When a no-show entrance is returned, delete its
  association so that the reservation disappears from that card's usage
  history. Do not retain a replacement link or pair the freed entrance with
  any later booking. A booking is not proof of actual attendance.
- Pending-to-Approved does not deduct again. Rejection, member cancellation
  and ordinary admin cancellation **do not return an entrance**; preserve any
  existing association. On restoration of a rejected/cancelled booking,
  perform normal admission and retain its existing association without a
  second deduction. A booking with no association remains uncovered, including
  one whose no-show entry was returned; do not attach a card retroactively.
  Enforce at most one association per booking.
- For a card-covered booking, both normal no-show marking and the existing
  admin cancellation-with-no-show flow require an explicit choice to count or
  return its entrance. Commit the attendance change and association deletion
  atomically when the entry is returned; repeat or stale submissions must not
  deduct or return another entrance. The choice has no card effect for an
  uncovered booking.
- Correcting an Approved or Cancelled no-show clears the attendance marker
  without recreating a deleted card association or affecting any later
  reservation. The booking remains in its existing status and, if its
  association was removed, is shown as uncovered. Existing no-show policy and
  dates stay unchanged. A member's valid cancellation clears attendance
  atomically but does not return an associated entrance.
- Add an admin-safe coverage projection for each individual booking:
  **card covered / card marked paid**, **card covered / card marked unpaid**,
  **no card — payment to arrange**, **no-show — entrance not counted**, or
  **historical/unknown**, as appropriate. Do not label an unpaid card as paid,
  or imply the system knows whether an uncovered individual reservation was paid.
  Pre-feature bookings are historical/unknown, not automatically associated
  with a later card and not retroactively charged.

### Experience

- Add a profile route reachable through a keyboard- and touch-accessible
  account-name control. Its hover/focus disclosure shows total remaining
  entrances and links to the profile; do not depend on mouse hover alone.
  Profile shows each card, its paid/unpaid declaration, remaining entrances,
  paged reservation usage and card request status/form. Clearly distinguish
  none, exhausted, pending, failure and unavailable states.
- Add size configuration and member card assignment/status to existing admin
  settings/user surfaces. Add a pending card-request section immediately above
  the reservation list on `/admin/bookings`; render it only when requests
  exist, but show an explicit retry/error if loading fails. A decision form
  requires paid/unpaid before approval. Show per-participant coverage in the
  existing reservation review and no-show choice in both attendance entry paths.
- This is a refinement using the incumbent Range styling and Italian copy.
  Impeccable context and hardening guidance were consulted. The account link
  remains visible on narrow screens, and the profile refreshes on focus and
  card changes.

## Actual Changes And Validation

- Implemented the Range-local models, DTOs, guarded service operations,
  controller endpoints and SQL/mock repositories listed below, including
  bounded SQL card-usage paging. Added
  [ShootingRangeCards.cs](../../MorWalPizVideo.ShootingRange/Services/ShootingRangeCards.cs)
  and [Cards.tsx](../../frontend/shooting-range.client/src/Cards.tsx).
- Generated
  [20261127230213_AddShootingRangePunchCards.cs](../../MorWalPizVideo.ShootingRange/Persistence/Migrations/20261127230213_AddShootingRangePunchCards.cs),
  its designer and the EF snapshot. Added the snapshot compatibility helper
  used by existing historical migration designers. EF CLI 10.0.11 reported
  that it is older than EF runtime 11.0.0; its pending-model check passed.
- `dotnet build MorWalPizVideo.ShootingRange.Tests/MorWalPizVideo.ShootingRange.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false`
  passed. A `--no-build` run against a disposable SQL Server 2022 Developer
  instance passed 73 tests: 14 SQL integration tests, 57 service tests and two
  API tests. It included fresh-schema setup, pre-card-write downgrade/reapply,
  concurrent final-entrance use and request approval, forced booking and
  no-show return rollback, repeated cancellation, and member/tenant isolation.
  The container and its databases were removed. The earlier connection failures
  were superseded by this successful run; their original cause was not diagnosed.
- `yarn --cwd frontend workspace shooting-range.client test` passed 94 tests.
  `yarn --cwd frontend workspace shooting-range.client build` passed with the
  existing `/env-config.js` Vite warning. Card profile refresh on focus is
  covered by an adjacent component test.
- Authenticated local Chromium exercised catalogue setup, member request,
  unpaid approval, booking, usage history, cancellation with no-show and
  entrance return; it also exercised an uncovered booking and cancellation.
  Desktop keyboard focus and a 390px emulated touch viewport were checked, with
  desktop and mobile captures inspected. The browser used the Development
  in-memory database and simulated a trusted HTTPS proxy header on localhost;
  it does not prove deployed TLS, CORS or physical-device behavior.
- The user confirmed that there is no existing data to migrate, so existing-data
  migration and backfill testing are out of scope. A fresh SQL database still
  requires the normal explicit EF schema initialization before API startup.
  Verify actual target state before provisioning; do not assume an already
  populated database is disposable.

## Impacted Projects

- `MorWalPizVideo.ShootingRange`: Range-local contracts, API, domain logic,
  tenant isolation, SQL schema and repositories.
- `MorWalPizVideo.ShootingRange.Tests`: service, API/security and SQL-provider
  integration coverage.
- `frontend/shooting-range.client`: member and admin routes, API and tests.
- Range API/client deployment workflows and Azure SQL: coordinated deployment,
  explicit migration, independent-writer and authenticated-browser evidence.
- Shared .NET/frontend packages, other applications, MongoDB and Windows tools:
  not affected; no shared consumer has been identified.

## Impacted Files

### Modify

- [ShootingRangeModels.cs](../../MorWalPizVideo.ShootingRange/Models/ShootingRangeModels.cs):
  tenant-owned card, request and usage records, plus any booking coverage
  classification required to preserve unknown legacy state.
- [ShootingRangeContracts.cs](../../MorWalPizVideo.ShootingRange/Contracts/ShootingRangeContracts.cs):
  bounded member/admin DTOs and explicit mutation choices.
- [ShootingRangeController.cs](../../MorWalPizVideo.ShootingRange/Controllers/ShootingRangeController.cs):
  authenticated member and admin endpoints, CSRF, and config preservation.
- [ShootingRangeService.cs](../../MorWalPizVideo.ShootingRange/Services/ShootingRangeService.cs):
  guarded card and booking transitions, validated projections and corrections.
- [IShootingRangeRepositories.cs](../../MorWalPizVideo.ShootingRange/Repositories/IShootingRangeRepositories.cs),
  [SqlServerShootingRangeRepositories.cs](../../MorWalPizVideo.ShootingRange/Repositories/SqlServerShootingRangeRepositories.cs),
  and [MockShootingRangeRepositories.cs](../../MorWalPizVideo.ShootingRange/Repositories/MockShootingRangeRepositories.cs):
  tenant-scoped repositories, bounded lookups, validation, mock rollback and
  SQL behavior.
- [ShootingRangeDbContext.cs](../../MorWalPizVideo.ShootingRange/Repositories/ShootingRangeDbContext.cs):
  tenant filters, composite ownership constraints, indexes and database
  integrity constraints.
- [ShootingRangeServiceTests.cs](../../MorWalPizVideo.ShootingRange.Tests/Services/ShootingRangeServiceTests.cs),
  [ShootingRangeApiTests.cs](../../MorWalPizVideo.ShootingRange.Tests/Features/ShootingRangeApiTests.cs),
  and [ShootingRangeSqlServerTests.cs](../../MorWalPizVideo.ShootingRange.Tests/Services/ShootingRangeSqlServerTests.cs):
  lifecycle, member and tenant isolation, SQL concurrency, rollback and
  pre-write downgrade tests; the SQL fixture initializes an empty database.
- [api.ts](../../frontend/shooting-range.client/src/api.ts),
  [routeData.ts](../../frontend/shooting-range.client/src/routeData.ts),
  [routes.tsx](../../frontend/shooting-range.client/src/routes.tsx),
  [App.tsx](../../frontend/shooting-range.client/src/App.tsx),
  [Admin.tsx](../../frontend/shooting-range.client/src/Admin.tsx),
  [AdminBookings.tsx](../../frontend/shooting-range.client/src/AdminBookings.tsx),
  and [styles.css](../../frontend/shooting-range.client/src/styles.css):
  transport, profile routing, disclosure, administration and card choices.
- Existing Range frontend tests beside those modules, including
  [App.test.tsx](../../frontend/shooting-range.client/src/App.test.tsx),
  [Admin.test.tsx](../../frontend/shooting-range.client/src/Admin.test.tsx),
  [api.test.ts](../../frontend/shooting-range.client/src/api.test.ts) and
  [routeData.test.ts](../../frontend/shooting-range.client/src/routeData.test.ts).

### Add

- A focused profile component and adjacent tests under
  [src](../../frontend/shooting-range.client/src/); add other narrowly scoped
  UI modules only if warranted by existing component size.

### Generated/Migration

- An additive EF migration, designer and updated
  [model snapshot](../../MorWalPizVideo.ShootingRange/Persistence/Migrations/ShootingRangeDbContextModelSnapshot.cs).
  Existing configuration has no offered sizes and existing bookings have
  unknown historical coverage; no balance or payment data is invented.

### Documentation

- Update [shooting-range-architecture.md](../shooting-range-architecture.md)
  and [ADR-016](../architecture/adr/ADR-016-shooting-range-public-poc.md)
  for the accepted scope, lifecycle, migration and stale-writer restrictions.
  Update this handoff after delivery with actual files, evidence and risks.

### Verify Only

- [Program.cs](../../MorWalPizVideo.ShootingRange/Program.cs) for existing DI
  and migration readiness; change only if the chosen service ownership
  actually needs registration.
- [API deployment workflow](../../.github/workflows/deploy-shooting-range-api.yml),
  [client deployment workflow](../../.github/workflows/deploy-shooting-range-client.yml),
  and [testing runbook](../architecture/testing.md) for existing deployment
  gates and disposable SQL prerequisites.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Range-local guarded card lifecycle and booking transition integration. |
| Frontend/UI | Profile, accessible account disclosure, card settings, requests, admin visibility and no-show choice. |
| Database/Data | Add tenant-owned card/request/usage and explicit unknown historical coverage; no monetary data. |
| Contracts/Models | Additive member-safe and admin projections; reject missing card choice on applicable old write payloads. |
| Authentication/Authorization | Existing tenant-bound approved session; member accesses only own cards; admin role/current state for all management; CSRF for mutations. |
| Validation | Positive integer sizes, enabled catalogue at request/assignment, valid states, tenant/owner relations and nonnegative balances. |
| Cache | No Range card cache exists; do not add one. Refresh UI state after mutations and on focus/navigation. |
| Configuration/Secrets | Tenant-owned business settings only; no new secrets or provider settings. Preserve settings during generic config replacement. |
| Logging/Telemetry | Record operational failures and conflicts without names, card histories or payment declarations; do not log sensitive request payloads. |
| Background Jobs | None; balances and request status update in transactions. |
| Deployment/Operations | Explicit SQL migration, coordinated API/client rollout, backup, SQL race tests and browser evidence. |
| Backward Compatibility | Existing bookings are unknown, not paid; old card-unaware writers cannot run after activation. Read contracts remain additive; guarded no-show choices fail closed. |

## Reuse Opportunities

Reuse `ExecuteGuardedAsync`, tenant query filters and qualified FKs, existing
booking admission and no-show policy, the admin user list, CSRF-aware Range API
transport, route loader/action patterns, shared layout appearance, and the
existing SQL test fixture. Avoid a payment service, background reconciliation
job, shared cross-application models, and a duplicate mutable balance.

## Risks

| Rank | Risk and affected surface | Mitigation and verification signal |
| --- | --- | --- |
| High | Concurrent requests consume the final entrance twice or split booking/card updates. | Existing SQL guard plus transactional association; disposable SQL independent-writer race and forced-failure rollback show one consumption, no partial write. |
| High | Old API instances bypass card updates after deployment. | Drain all old writers before any feature use; prove deployed instance versions and retain mutation shutdown for rollback. Old schema readiness checks do not prove forward-schema safety. |
| High | Cancellation, restoration or no-show correction silently changes balance or links unrelated reservations. | Preserve usage on cancellation and never reattach automatically; service tests cover restoration and correction, while SQL tests cover no-show return, rollback and repeated cancellation. |
| High | Member sees another tenant's or member's payment indicator/history. | Tenant-qualified relations, actor-derived member identity and bounded role-specific DTOs; test foreign IDs, role changes and CSRF. |
| Medium | Paid flag interpreted as a financial transaction or proof of a separate reservation payment. | Label as admin declaration on the card; distinguish card unpaid and no-card payment-to-arrange; check admin/member copy. |
| Medium | Schema rollout or rollback loses operational history. | Tested backup and restore, additive migration, no invented backfill; retain compatible writer after first card write. |
| Medium | Mouse-only disclosure excludes touch/keyboard users or stale counts mislead. | Accessible control and profile link, explicit stale/error feedback, focused refresh and real-device-size checks. |

## Technical Debt

- The Range global write guard serializes all tenants; reuse it for correctness.
  Scaling it is separate work.
- Full-replacement config writes can erase newly added policy if not preserved.
  Address this directly for this feature; do not redesign all configuration.
- EF in-memory tests do not establish transactional rollback or SQL locking;
  isolate that limitation with a mandatory disposable SQL verification gate.

## Implementation Roadmap

1. **Preparation:** preserve the confirmed policies and no-finance scope; define
   the practical size limit and update this document before coding.
2. **Data and contracts:** add tenant-owned catalogue, card, request and
   usage representation, tenant/owner-qualified relational constraints,
   unique pending-request and booking-association safeguards, bounded
   indexes and an additive migration. Ensure historical bookings remain
   explicitly unknown. Verify existing config saves cannot erase the catalogue.
3. **Atomic backend:** implement request/decision/assignment/status operations
   and reservation coverage transitions inside the existing guard. Keep
   no-show choices independent of attendance classification and enforce
   current ownership/admin authorization. Verify negative and race cases
   before building UI.
4. **Member UI:** add route, profile and accessible name disclosure using
   Range-local transport and Italian UI; refresh after booking, cancellation,
   card request, focus and account changes. Verify errors never appear as
   zero entrances or successful requests.
5. **Admin UI:** add catalogue and assignment controls, conditional request
   queue above reservation list, per-person coverage and explicit no-show
   entry choices. Verify request/booking independence, refresh and conflict
   handling on both current and historical booking views.
6. **Release gate:** local backend/frontend tests, fresh SQL schema,
   independent-writer/rollback tests, client build and authenticated browser
   checks are complete as recorded above. Target schema initialization,
   coordinated deployment and deployed browser/security checks remain operator
   responsibilities. Independent code review remains recommended because
   balances, concurrency and tenant security are cross-cutting.

Completion stops at the requested card and reservation flow. Prices, money
movement, receipts, subscriptions, notifications, automatic penalties and
unrelated account redesign require separate approval.

## Testing Strategy

- Service tests: catalogue validation; request duplication and approval;
  assignment and paid-flag correction; oldest-card selection, depletion and
  multiple cards; member/admin/friend booking; repeated decisions; rejection
  and member/admin cancellation retain entrances; restoration does not
  double-deduct or retroactively attach a card; both no-show paths delete the
  association only when the admin chooses not to count, and correction never
  recreates it or changes a later reservation.
- API/security tests: member ownership, cross-tenant foreign identifiers,
  admin role/demotion, approved status, forced-password change, CSRF, malformed
  inputs, stale choices and member-safe DTOs. Verify old payloads cannot
  silently choose a card-affecting no-show outcome.
- SQL integration: initialize a fresh database, exercise independent
  concurrent final-entry booking and duplicate request approval, forced
  transaction rollback and pre-card-write downgrade/reapply. Existing-data
  migration is out of scope because the user reports there is no existing data.
- Frontend tests: request queue absent/present/error, size validation,
  paid/unpaid distinctions, card request and status, profile history,
  accessible hover/focus/touch control, no-show choice, stale/conflict refresh
  and legacy unknown coverage.
- End-to-end: authenticated member/admin flow from size configuration through
  request, approval, booking, no-show decision and history; repeat without a
  card and with an unpaid card. Capture desktop and narrow-screen evidence.

## Migration And Rollback

The user reports no existing data, so no data migration or backfill is needed.
Verify that assumption against the target before provisioning. Initialize a
fresh SQL schema using the API's explicit `--migrate-database` operation;
normal startup does not create tables. If any older writers exist, drain them
before enabling cards, then deploy the matching API and client. An old UI may
read additive fields but cannot safely make card-affecting no-show decisions:
missing choices must produce an explicit conflict.

Before any card-related writes, rollback can use a tested database restore or
the migration downgrade exercised on disposable SQL with mutations suspended.
After card writes,
do not restart an old API writer or drop card tables: it would lose history or
change bookings without balancing cards. Suspend writes and restore a
compatible fixed API; data recovery or reverse conversion requires an
operator-approved, tested plan. MongoDB, SQLite, authentication configuration
and cache migrations are not applicable.

## Open Questions

None identified.
