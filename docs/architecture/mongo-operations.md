# MongoDB Operations

## Status

MongoDB is owned and operated by the project owner.

Source-owned index operations now exist:

- BackOffice API exposes authenticated index operations at `GET /api/mongoindexes/audit`, scope-protected read-only `GET /api/mongoindexes/diagnostics`, `POST /api/mongoindexes/apply`, the explicit legacy-removal route `POST /api/mongoindexes/remove`, and separately scope-protected `POST /api/mongoindexes/migrate-collection` / `POST /api/mongoindexes/restore-collection`. Diagnostics returns allowlisted actual index specs and per-manifest-key comparisons, without database names, documents, or mutations. The migration routes process one allowlisted collection per call and use the private recovery Blob container. They do not drop/recreate collections or stop application writers. Every request must explicitly confirm data rewrite; migration also requires acknowledgement that concurrent writes may be lost.
- BackOffice does not create shared-platform indexes at startup. After a successful ZIP deployment, the GitHub workflow invokes the API-key- and scope-protected `POST /api/mongoindexes/initialize` endpoint. It applies and audits every entry in the executable manifest, continues after individual failures, and returns verified, failed, and unverified outcomes. The workflow reports errors but does not fail deployment for index failures. Assign `mongoindexes.initialize` to the deployment key in the API-key detail/edit screens; scopes are optional, and existing unscoped keys remain valid for endpoints without explicit scope requirements. A used-key timestamp only confirms API-key authentication, not successful endpoint authorization. Mock mode returns 503; ServerAPI and ShortLinks do not create or verify indexes at startup. See [ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md).
- Index failures from the post-deploy endpoint and manual apply are not recorded as feedback. The initialize response includes the manifest key, collection, index name, phase, safe error code, and verified/failed/unverified status; server logs include structured failure type and phase without provider exception text. Other BackOffice and ServerAPI diagnostic behavior is unchanged.
- ServerAPI's exception boundary records unexpected Mongo exceptions from request execution as `System` diagnostics, best-effort, with safe route-template/trace metadata only. It is process-limited to five reports per minute and uses a two-second write timeout. The original generic 500 response is preserved. Request bodies, query values, exception messages and stack traces are not stored. System diagnostics are excluded from feedback triage and are not exposed through public reporter inboxes. See [ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md).
- New ServerAPI Mongo diagnostics carry a stable, versioned key derived from diagnostic kind, exception type and numeric Mongo error code (including a distinct null-code value). A unique partial index, `feedback.diagnostic_deduplication.unique`, enforces one live record per key across instances; the repository conditionally removes only expired keyed records before insertion and resolves concurrent duplicate-key writes by returning the live winner. Suppression does not alter the original record or extend its 90-day expiry. This does not merge historical unkeyed feedback and does not affect BackOffice index diagnostics or public feedback. Apply and verify the index on the target provider before deploying code that depends on it; the GitHub initialize step is non-blocking and is not itself a release gate.
- Feedback triage adds `feedback.status_createdat_id`,
  `travelreports.reviewstatus_createdat_id`,
  `feedbacktriage.state_nextattempt_lease`,
  `feedbacktriage.source_fingerprint_category_created`, and
  `feedbacktriage.state_createattempt`, and
  `feedbacktriage.expiresat.ttl`. These are included in the executable
  manifest. Initialize after deployment and audit before enabling triage; the
  non-blocking GitHub workflow is not proof that the required query indexes exist. The TTL index expires
  feedback triage records with their source; repeat-group receipts have no TTL.
  See
  [ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md).
- The executable allowlist in `MongoIndexOperationsService` is the runtime authority for audit/apply/remove operations. The operational file `docs/architecture/operations/mongo-index-manifest.phase4.json` is a phase-4 review snapshot, is not loaded dynamically at runtime, and must not be used for an apply request until it has been reconciled against the executable allowlist.
- The post-deploy attempt is non-blocking to GitHub deployment. A successful deployment or HTTP response alone does not prove every index exists; inspect the endpoint result and use the authenticated audit operation to confirm actual state. Existing Mongo connectivity health checks remain independent and may still report a database outage.
- The source manifest includes unique and TTL indexes. Missing unique indexes can permit duplicate writes before creation; TTL creation can expire already-expired documents. Review duplicates and TTL effects before a real rollout; initialization does not clean data or remove/replace indexes. Missing query indexes may fail requests on Cosmos DB for MongoDB, not only reduce performance; the endpoint reports apply/audit outcomes but does not prove that the provider can serve a particular query.
- The canonical operator contract, complete approved request example, authentication requirements, and response handling are documented in `docs/architecture/operations/mongo-index-audits/README.md`.
- The collection migration endpoint accepts only `blogPosts`, `pages`,
  `channelNavigations`, `backofficeQuickActionPreferences`, `customForms`,
  `feedback`, and `workshopOperations`; it reconciles every unique manifest index
  for the selected collection together. It   checks document/backup size limits,
  checks unique-key duplicates and shard-key prefixes, writes and downloads a
  compressed BSON backup to verify it before mutation, then empties only the
  existing collection, reconciles indexes and restores/verifies documents.
  Duplicate groups, unsupported index options, unknown shard-key state, backup
  errors or source changes before rewrite block the operation. Failed in-flight
  operations attempt to restore the saved documents and prior indexes; the
  separate restore endpoint can replay a retained backup. The migration ID is
  caller-generated and never reuses/overwrites an existing backup. Collection
  backup files contain full document data and must remain private.
- Do not run these routes against production until recovery-container RBAC,
  Cosmos shard-key metadata, backup lifecycle and an actual Cosmos rehearsal
  have been verified. No background job or writer is paused. The explicit
  concurrent-write acknowledgement is not a consistency guarantee: concurrent
  updates can be overwritten and writes during the empty window can fail or be
  lost. See [ADR-036](adr/ADR-036-mongo-index-collection-recovery.md).
- The `videoimportersettings.channelid.unique` index is an additional manual
  rollout prerequisite for VideoImporter synchronization. Follow the
  [VideoImporter channel settings rollout](operations/video-importer-channel-settings-rollout.md);
  no production index application is implied by this source definition.
- Email history adds `emailhistory.expiresat.ttl`,
  `emailhistory.attemptedat.id`, and
  `emailhistory.status.purpose.attemptedat` to the executable manifest. Audit
  all three before rollout. The 90-day expiration is enforced on reads even
  before asynchronous TTL deletion; backups and database access need separate
  privacy review. See [ADR-032](adr/ADR-032-platform-email-history.md).
- Public event reservations add the unique
  `reservationevents_channel_calendar.unique` index and the
  `reservationevents_channel_slug.unique` partial unique index on
  `(channelId, slug)` (only documents with a string slug participate), plus the
  `reservationevents_calendar_id_sort`,
  `reservationevents_channel_published_slotstart`,
  `reservationevents_account_slotstart_request`, and
  `reservationevents_retention_deadline` query indexes. Audit the actual
  provider definitions before enabling reservations; no production index
  application is implied by these source definitions. See
  [ADR-035](adr/ADR-035-public-event-reservations.md). After applying and
  verifying the slug index, BackOffice channel managers can resume legacy
  slug assignment through `POST
  /api/v1/reservation-events/migration/backfill-slugs` until its `nextCursor`
  is null. The operation is bounded and revision-checked; do not roll back to
  binaries that replace aggregates without preserving `slug`.

Operational evidence is now recorded for the Phase 4 verification baseline under `docs/architecture/operations/mongo-index-audits/`:

- `phase4-2026-08-03-sample-audit-output.json`
- `phase4-2026-08-03-sample-apply-output.json`
- `phase4-2026-08-03-explain-evidence.md`
- `phase4-2026-08-03-verification-bundle.md`
- `phase4-2026-08-16-sample-remove-output.json`

Per-environment production records should continue to be added for each rollout window. Source alignment and sanitized sample evidence do not prove that any target index was applied; no target changes are authorized by this source-only reconciliation.

## Safety Sequence

For manually managed indexes or structural migrations:

1. Take and verify a restorable backup/snapshot.
2. Inventory collection size and current indexes.
3. Run duplicate and malformed-data reports.
4. Resolve conflicts deterministically and record affected IDs.
5. Backfill normalized/additive fields in resumable batches.
6. Create replacement indexes during an appropriate maintenance window.
7. Verify replacement index definitions and audit the applied state.
8. Remove legacy indexes only through an approved, allowlisted removal operation.
9. Audit again and validate representative query plans and latency.
10. Monitor duplicate-key failures, lock/load impact, and storage growth.
11. Retain compatibility reads until deployed consumers are verified.

Never apply a legacy unique index before duplicate analysis. ADR-034 makes
BackOffice attempt the complete shared-platform manifest after its GitHub ZIP
deployment without blocking the pipeline. A duplicate-data conflict is
returned by the endpoint and requires manual review; initialization never
drops/rebuilds indexes or cleans data.

For `BaseEntity` string IDs, use the repository `GetItemAsync`/`DeleteItemAsync`/`UpdateItemAsync` paths, which select an ObjectId or string `_id` filter. Do not translate an entity `Id` equality expression for externally supplied values because non-ObjectId values can fail BSON serialization before other predicates are evaluated.

For the approved apply operation, follow the canonical operator guide in
`docs/architecture/operations/mongo-index-audits/README.md`. The exact route is
`POST /api/mongoindexes/apply`; it requires a configured API key in `X-API-Key`,
not bearer or cookie authentication alone. The request must use the exact
procedural approval token `apply-approved-indexes` and a non-empty set of current
manifest keys. Do not copy a partial or historical key list into this document.

For the page URL migration, the safe order is: verify backup and duplicate audit,
apply `pages_url.unique`, verify `ux_pages_url_ci` is unique on `{ "url": 1 }`,
audit, remove the legacy `pages_url` / `ix_pages_url` entry through
`POST /api/mongoindexes/remove`, and audit again. The source manifest and sanitized
samples do not prove live production state.

## Recommended Index Inventory

| Collection | Definition | Purpose / prerequisite |
|---|---|---|
| `digitalProducts` | Unique normalized name | Prevent duplicate artifact names after case-insensitive duplicate cleanup |
| `digitalProducts` | `isActive`, creation timestamp descending | Public active catalog ordering |
| `digitalProducts` | Multikey `categoryIds` | Category filtering |
| `digitalProductCategories` | Unique normalized name | Administrative uniqueness after cleanup |
| `digitalProductCategories` | `displayOrder` | Server-side ordered category reads |
| `customers` | Unique normalized email | Future verified customer identity; defer creation until normalization exists |
| `carts` | Cart owner, completion/status, updated timestamp descending | Active cart lookup |
| `carts` | Partial unique cart owner where active | Enforce one active cart per owner after duplicate resolution |
| `freeAcquisitions` | Unique owner identity plus artifact ID | Idempotent permanent-free acquisition |
| `freeAcquisitions` | Artifact ID, acquired timestamp descending | Administrative/reporting lookup |
| `shortLinks` | Unique normalized lowercase code | Global short-code resolution after embedded-link migration |
| `shortLinkRequestEvents` | Short-link ID, timestamp descending | Bounded classified analytics reads |
| `shortLinkRequestEvents` | TTL on expires-at timestamp | Removes classified request details after the approved 90-day retention |
| `quickLinks` | Unique normalized lowercase slug | Global QuickLinks page resolution across channel owners after duplicate audit |
| `shortLinkVisits` | Short-link ID, occurred timestamp descending | Recent visit analysis |
| `shortLinkVisits` | TTL on occurred timestamp, optional | Only after retention policy approval |
| `youtubeContent` | Partial unique non-empty URL | Detail lookup after duplicate audit |
| `youtubeContent` | Thumbnail video ID | Legacy/fallback lookup; uniqueness requires audit |
| `youtubeContent` | Multikey video reference YouTube ID | Video ownership and lookup |
| `youtubeContent` | Visibility/private state, creation timestamp descending | Public/private listing |
| `ytChannels` | Unique channel ID | Canonical channel identity |
| `ytChannels` | Channel name | Administrative lookup |
| `queryLinks` | Unique normalized title | Administrative uniqueness after cleanup |
| `apiKeys` | Secure key hash, unique | Authentication lookup without storing raw keys |
| `loginAttempts` | Identity/IP plus attempt timestamp | Throttling/audit queries; retention policy required |

Field names must be confirmed against deployed BSON before creation. Prefer explicit normalized fields over locale-dependent case-insensitive behavior when uniqueness matters.

## Personal Quick-Action Rollout

BackOffice's personal dashboard actions add the empty
`backofficeQuickActionPreferences` collection. The executable manifest key
`quickactionpreferences.user_channel.unique` declares
`ux_quickactionpreferences_user_channel`, unique on `{ "userId": 1, "channelId": 1 }`
with binary/case-preserving identifiers and no partial filter or TTL.

BackOffice attempts this index through its post-deploy initializer. Use the
existing approved API-key audit/apply process and backup/duplicate-review
sequence above to inspect or remediate it. Verify the actual
unique definition and record redacted environment-specific evidence; a
successful workflow does not prove MongoDB/Cosmos applied it or that first
writes are protected.
Mock tests and a source manifest do not prove provider behavior.

No existing User/channel document or preference backfill is required. Duplicate
pairs may be accepted while the unique index is absent; later index creation
will fail until they are explicitly resolved. Do not delete arbitrary
preferences. The repository uses pair-keyed atomic upsert with a narrow
duplicate-key retry.

Release API before SPA. Smoke-test authenticated GET, CSRF-protected PUT/DELETE,
and the same user's second-device read. Routine rollback removes the SPA feature
first and retains the additive API, collection and index; no removal-manifest entry
or collection deletion is introduced. Index audit and real-provider behavior
remain operational verification, not application startup or release gates.

## Canonical Short-Link Migration

1. Inventory standalone links and legacy YouTube links embedded in `youtubeContent` and `ytChannels`.
2. Normalize codes and report cross-collection conflicts.
3. Choose conflict winners manually or generate replacement codes with redirects where needed.
4. Create canonical standalone records containing internal references and full validated destinations.
5. Seed aggregate click totals without double counting.
6. Deploy canonical-only resolution and management. Embedded YouTube links are not a runtime fallback.
7. BackOffice attempts the unique normalized-code index after successful ZIP
   deployment; audit actual state and use approved manual apply only if
   remediation is needed.
8. Switch all management writes to the canonical collection.
9. Observe failed legacy-code requests and reconcile any canonical records that were not created.
10. Remove or archive embedded YouTube fields only after backup, backfill verification, and rollback approval.

## Cross-Collection Write Constraint

Azure Cosmos DB for MongoDB RU does not support transactions spanning the `youtubeContent` and `ytChannels` collections. AssignChannel therefore performs additive, idempotent writes sequentially: validate the exact `VideoRef`, update the content aggregate, then add the video to the target channel if absent. A failure response identifies whether the content or channel write completed so operators can reconcile the second collection safely. Do not replace this flow with an assumed cross-collection transaction.

## QuickLinks Global Slug Rollout

The approved `quicklinks_url.unique` entry creates `ux_quicklinks_url_ci` on `quickLinks.url`. The constraint is global across channel owners; it is not a per-channel uniqueness rule. Runtime normalization is `QuickLinks.NormalizeUrl`: trim whitespace, trim surrounding slashes, then lowercase invariant.

Before applying the index:

1. Audit all existing `quickLinks.url` values using that exact normalization, including records owned by different channels.
2. Resolve every normalized duplicate deterministically and record the affected IDs; include empty or malformed values in the cleanup report.
3. Run the authenticated Mongo index audit and approve `quicklinks_url.unique` together with any other approved keys.
4. Apply during the maintenance window, then repeat the audit and capture URL lookup explain evidence.

The manifest and runtime service define the approved operation but do not prove production deployment. A production rollout is complete only when the duplicate audit, pre/post audit output, apply output, and explain evidence are recorded for that environment.

## Custom-Form Response Migration

Current source status:

- Separate `customFormResponses` collection exists (`DbCollections.CustomFormResponses`, `CustomFormResponseDocument`).
- Dual-write is implemented in `FormsService.AddResponseAsync` (upsert into response collection, then legacy embedded compatibility write).
- Backfill and reconciliation operations are implemented in `FormsService.BackfillEmbeddedResponsesAsync` and `FormsService.ReconcileCountsAsync`, exposed in BackOffice at `POST /api/customforms/responses/backfill` and `GET /api/customforms/{id}/responses/reconcile`.
- BackOffice response reads and counts are now collection-authoritative through `GET /api/customforms/{id}/responses`; response IDs are de-duplicated by the repository key and ordered by submission time. Embedded responses remain only as migration input.
- The recurring `custom-form-response-email-job` backfills all embedded responses before claiming response documents every 10 minutes. Upserts update response content while preserving processing state, so repeated backfill runs cannot reset processed, skipped, or leased work.

1. Add a `customFormResponses` collection keyed by form ID and submission ID.
2. Dual-write new responses while retaining existing reads.
3. Backfill embedded responses in resumable batches.
4. Verify counts and sampled payload equality.
5. Switch reporting/reads to the response collection. This is now complete for BackOffice and the SPA.
6. Remove embedded arrays only after production backfill/reconciliation evidence and rollback expiry.

Recommended indexes: form ID plus submitted timestamp descending; unique submission ID; optional retention only if product policy permits deletion.

## Query Requirements

Indexes provide no benefit when repositories materialize entire collections. Repository methods must:

- Apply filters in MongoDB.
- Project only required fields.
- Sort before materialization.
- Enforce bounded limits.
- Use atomic increment/update operators for counters and state transitions.
- Use optimistic concurrency or conditional updates where lost updates matter.

For each new or changed shared-platform query, assess the required index and
register it in the executable BackOffice manifest in the same feature change.
Include the exact sort direction and pagination tie-breakers when assessing
compound indexes, and test the query on the target-compatible Mongo provider.
The deployment initializer only processes manifest entries; it does not infer
indexes from queries. Deploy the manifest-bearing BackOffice version, inspect
the initialization result, and audit the target database before exposing
dependent behavior. The workflow's index step is non-blocking, and a deployment
on another path or host does not guarantee that it ran. Follow the
[developer checklist](development.md#mongodb-indexes-for-feature-changes) and
[operator guide](operations/mongo-index-audits/README.md).

### Reservation Event Paging Incident

A reported Cosmos DB for MongoDB error says that the `ORDER BY` query in
[`GetChannelPageAsync`](../../MorWalPizVideo.Domain/Interfaces/ReservationEventRepository.cs)
has no corresponding composite index. The query filters by `channelId` and
sorts by `calendarEventId` then `_id`, including for continuation pages. The
The executable manifest now includes `reservationevents_calendar_id_sort`, an
ascending compound index on `calendarEventId` and `_id`, alongside the existing
unique channel/event index. The sort-only definition matches the exact
two-field ordering, following the established Cosmos index correction pattern;
the channel filter remains unchanged. The deployed index state and
provider-compatible behavior remain unverified. Deploy the updated BackOffice
manifest, inspect initialization, audit the resulting definition, and rerun
both initial and continuation-page queries against the target-compatible
provider before treating the incident as resolved. Review index conflicts and
data-safety prerequisites using the operator guide; initialization does not
replace existing indexes.

## Public Match Publication Ordering

Channel-scoped public matches are filtered by `isPrivate = false` and a matching
`videoRefs.channelIds` value. The filtered candidates are materialized and
ordered in application memory by:

1. `latestPublishedAt` descending: the maximum non-`DateTime.MinValue` value in `videoRefs[].publishedAt`.
2. `creationDateTime` descending when two matches have the same publication date.

When a match has no usable video publication date, `latestPublishedAt` is its
`creationDateTime`. This is a persisted, BSON-only compatibility field and is
recomputed by the YouTube content Mongo and mock repository write boundaries;
it is not part of the public response contract.

The public reader sorts on the following exact compound index, which is part
of the BackOffice post-deploy manifest operation:

```text
key:        youtubecontent_latestpublished_creation_desc
collection: youtubeContent
name:       ix_youtubecontent_latestpublished_creation_desc
keys:       { latestPublishedAt: -1, creationDateTime: -1 }
```

The older index is retained in the manifest for operational compatibility; its
leading `isPrivate` key makes it unsuitable for this reader's two-field sort:

```text
key:        youtubecontent_isprivate_latestpublished_creation_desc
collection: youtubeContent
name:       ix_youtubecontent_isprivate_latestpublished_creation_desc
keys:       { isPrivate: 1, latestPublishedAt: -1, creationDateTime: -1 }
```

### Rollout, Backfill, And Audit

No index rollout or backfill is required to enable this reader. If legacy
documents need their persisted compatibility field repaired, run the following
optional `mongosh` pipeline in a maintenance window with match writes paused.
Take and verify a restorable Cosmos backup first, and execute it in resumable
`_id` batches for production RU control:

```javascript
const missingPublicationDate = ISODate("0001-01-01T00:00:00.000Z");
db.youtubeContent.updateMany(
	{ _id: { $gte: batchStart, $lt: batchEnd } },
	[{
		$set: {
			latestPublishedAt: {
				$let: {
					vars: {
						latestVideoDate: {
							$max: {
								$map: {
									input: { $ifNull: ["$videoRefs", []] },
									as: "video",
									in: "$$video.publishedAt"
								}
							}
						}
					},
					in: {
						$cond: [
							{ $gt: ["$$latestVideoDate", missingPublicationDate] },
							"$$latestVideoDate",
							"$creationDateTime"
						]
					}
				}
			}
		}
	}]
);
```

For each batch, record the `_id` range, matched count, modified count, and any
documents with missing `creationDateTime`. After the backfill, verify that
every document has a non-null `latestPublishedAt`, then run the authenticated
index audit. Apply using the complete request in the canonical operator guide;
the targeted audit may be run as follows:

```text
GET  /api/mongoindexes/audit?keys=youtubecontent_latestpublished_creation_desc
```

Capture the audit and apply responses, confirm the exact index keys and options in Cosmos,
and verify representative public channel queries and pagination after the
application deployment. The source manifest and operation service do not prove
that the production Cosmos index or backfill has been completed. The apply is
sequential: a later failure can leave earlier indexes applied, so re-audit before
retrying. Same-name existing indexes are skipped without full key/options
reconciliation; compare their actual specifications separately.

## Operational Monitoring

### Public Event Reservations

The `(channelId, calendarEventId)` unique index enforces one reservation
aggregate per channel event and is a prerequisite for enabling admission.
The four query indexes support channel paging, public discovery, account
history and bounded retention candidate lookup. All five definitions are in
the executable BackOffice index manifest. The non-blocking post-deploy
initializer does not make them a release gate; inspect its per-index result and
run an authenticated audit against the target database before setting
`FeatureManagement:EnablePublicEventReservations=true`.

The Hangfire cleanup job physically removes expired request records with
revision-CAS updates and preserves lifetime counters. Alert on job failures
and overdue expired requests. A one-calendar-month application deadline does
not erase database backups or previously restored snapshots; verify backup
expiry and restore-time cleanup separately. See the
[reservation delivery record](../feature-handoffs/public-event-reservations-handoff.md).

Track slow queries, collection/document growth, index size, replication/backup health, connection saturation, duplicate-key errors, and failed backfill batches. Do not log connection strings or sensitive document contents.