# ADR-035: Public Event Reservations

- **Status:** Accepted
- **Date:** 2026-12-19

## Context

Public event attendance needs account-owned requests, administrator
configuration/moderation, capacity enforcement under concurrent writes, editable
event questions, and deletion of personal request data after one month. Existing
Calendar documents and anonymous CustomForm submissions cannot enforce those
invariants. The public client already has a dedicated account cookie, CSRF
contract, and isolated account transport.

## Decision

- Keep calendar events and reservation state separate. BackOffice owns
  channel-scoped configuration, attendee reads and moderation; ServerAPI owns
  anonymous discovery and explicitly authenticated public-account interactions.
  The API hosts do not reference each other.
- Store one bounded `ReservationEvent` aggregate per `(channelId,
  calendarEventId)`, enforced by a unique Mongo index. Apply each admission,
  moderation, configuration, answer-edit and cleanup mutation through
  revision-checked replacement of the aggregate. Pending and accepted requests
  consume capacity. Keep aggregate, slot and answer payload sizes bounded.
- Persist a canonical ASCII slug on each configured reservation event. Slugs
  are unique within a channel, enforced by a partial unique Mongo index on
  `(channelId, slug)` so legacy aggregates without a slug remain readable until
  backfill. BackOffice may change a slug; the old slug URL then stops resolving.
  Public discovery links use the slug, while calendar-event IDs remain the
  identity for requests and existing API routes. ServerAPI resolves public
  slugs only within the configured channel and only for published events with
  a live same-channel calendar source.
- Copy selected online form questions into the event with fresh stable IDs.
  Version the event-owned form. Reject stale answer writes; allow changes to
  question text/type while retaining historical answer IDs for profile display.
  Slot start/end instants and timezone are immutable once slots exist.
- Derive account ownership exclusively from the public-account claim. Unsafe
  mutations use the existing CSRF contract; public and private reservation
  responses are no-store. Never expose attendee PII or answers through
  anonymous endpoints or shared SSR.
- Allow an owner to revoke pending or accepted requests through an authenticated,
  CSRF-protected profile action. The event's nonnegative `withdrawalLimitDays`
  setting is an additive aggregate field; zero means no time cutoff, while a
  positive value closes revocation when the remaining time to slot start is less
  than or equal to that many 24-hour days. The API validates the policy and
  request revision inside the aggregate CAS operation. Revocation uses the
  existing terminal `Revoked` status, releases active capacity, and leaves
  answers, retention and lifetime counters unchanged.
- Keep aggregate `revision` as the CAS token for every mutation and
  `formVersion` as the stale-answer guard. Add a separate persisted
  `ConfigurationRevision`, initialized to 1, for administrative attendance
  configuration and publication changes only. No-op saves and attendee
  activity do not increment it. New BackOffice clients may use this token for
  settings conflicts, but all writes still commit through aggregate CAS; older
  clients retain aggregate-revision behavior.
- Add an optional nonnegative `overbooking` allowance to each slot, defaulting
  to zero for legacy documents. Pending and accepted public or manual requests
  consume `capacity + overbooking`, checked inside every CAS attempt. Existing
  clients that omit the optional allowance preserve the saved value. Public
  availability reports regular capacity until exhausted, then `1` while only
  overbooking capacity remains, and `0` when the combined capacity is full.
  Public discovery uses combined capacity but does not expose the allowance.
- Allow an authorized BackOffice administrator to create an accepted manual
  attendee using the saved event questions and a future slot, whether or not
  the event is published. Store manual origin and the server-derived submitter
  separately from public account ownership. The same form validation,
  combined-capacity limit, lifetime bound, idempotency, aggregate CAS and
  retention apply. Manual entries are omitted from public account history and
  public DTOs. Creation requires the existing reservation and Hangfire
  prerequisites so retention remains scheduled.
- Retain request data through one calendar month after the end of its slot.
  BackOffice Hangfire cleanup removes expired request records with CAS and
  preserves event/slot lifetime counts. Backup expiry and restore-time cleanup
  remain operational responsibilities.
- Gate publication on
  `FeatureManagement:EnablePublicEventReservations`,
  `FeatureManagement:EnableHangFire`, and `Hangfire:TestMode=false`, so
  reservation cleanup is scheduled before events can be published. Hangfire
  uses its isolated Cosmos DB Mongo API database; test mode registers only a
  harmless recurring storage-check job and is not sufficient for reservations.
  Production activation additionally requires verified Mongo indexes and
  real-origin public-account authentication/CSRF evidence.

## Alternatives

- Extend Calendar or CustomForm documents: rejected because it couples
  independent lifecycles, risks legacy contract changes, and does not provide
  atomic admission.
- Reuse Shooting Range booking: rejected because it has a separate account,
  tenancy, deployment and persistence boundary.
- Use a separate request document per attendee: rejected for this bounded
  scale because capacity, account limits and moderation would need cross-record
  transactions or a reservation protocol. Revisit only with measured aggregate
  scale/throughput evidence.
- Treat pending requests as non-capacity-consuming: rejected because it permits
  more pending claims than available places.
- Rely on mock locks or a process-local rate limiter for concurrency: rejected;
  the Mongo revision CAS is the admission authority. The rate limiter only
  reduces request pressure.

## Consequences

The aggregate provides transaction-free single-document admission and
compatibility with the existing Mongo repository pattern, at the cost of bounded
aggregate size and write contention. Personal history uses an account-filtered
aggregation and stable cursor. Public discovery computes slot availability in
Mongo and returns the earliest 20 eligible events, excluding missing or
cross-channel calendar sources. The public `remaining` value intentionally
serves both as the request-eligibility signal and a conservative display value;
in the overbooking-only state it is `1`, not a count of physical seats.
BackOffice reports actual active and total admission counts separately.

The source index manifest contains unique channel/event and channel/slug keys
plus channel paging, public-list, history and retention query indexes. The
channel/slug index excludes legacy records without string slugs. BackOffice
provides a channel-scoped, bounded, cursor-based CAS backfill action for those
records. Channel paging
filters by `channelId` and sorts by `calendarEventId`, then `_id`; the
`calendarEventId`/`_id` compound index matches the provider's required sort
definition while retaining the continuation cursor. The existing post-deploy
index operation is non-blocking, so its successful HTTP response or deployment
does not itself authorize activation. The configured public account host
currently has a separate deployed CSRF/authentication release blocker; this
decision does not weaken the host policy to work around it.

## Migration And Rollback

No existing Calendar or CustomForm documents are rewritten. Deploy compatible
ServerAPI and BackOffice readers/writers and audit/apply the additive indexes
before enabling publication. Run the BackOffice reservation slug backfill
(`POST /api/v1/reservation-events/migration/backfill-slugs`) with a channel
manager token, following its `nextCursor` until null. The operation changes
only missing slugs through revision CAS and can be resumed from its cursor.
Keep the feature disabled until both hosts, the
full Hangfire recurring workload (including retention), the deployed
public-account flow and browser-origin behavior are verified.

The additive `withdrawalLimitDays` field defaults to zero for legacy event
aggregates. New BackOffice clients send it; the compatible server preserves its
current value when an older SPA omits it. Deploy compatible ServerAPI and
BackOffice writers before exposing positive limits. An older server binary that
does not model the field may reset it when replacing an aggregate, so do not roll
back to such a writer after limits have been saved.

The additive slot `overbooking` field defaults to zero for legacy aggregates.
New BackOffice clients send it; compatible servers preserve it when an older SPA
omits it. `ConfigurationRevision` initializes existing documents without the
field at 1; it is not a reconstruction of historical edit counts. Manual
requests use the existing aggregate and retention job and require no separate
collection or index. Do not run older replacement writers or admission logic
after a nonzero allowance or manual request has been persisted.

For rollback, disable discovery/admission first but keep compatible management,
history and cleanup support for existing reservations. Preserve aggregates and
indexes; do not restore expired personal data. A binary without reservation
cleanup/read support requires a reviewed forward fix or recovery path before
deployment.

## Validation

Focused source-level evidence includes the reservation domain tests, shared
frontend build, and targeted BackOffice/public frontend tests. Real Mongo
contention, actual index audit/explain, cross-host behavior, deployed
CSRF/browser flow, Hangfire operation, and backup/restore deletion require
release-environment verification; see the
[reservation delivery record](../../feature-handoffs/public-event-reservations-handoff.md)
and the
[overbooking/attendance implementation record](../../feature-handoffs/reservation-overbooking-attendance-handoff.md).
