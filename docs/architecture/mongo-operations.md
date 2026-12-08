# MongoDB Operations

## Status

MongoDB is owned and operated by the project owner.

Source-owned index operations now exist:

- BackOffice API exposes authenticated index operations at `GET /api/mongoindexes/audit`, `POST /api/mongoindexes/apply`, and the explicit legacy-removal route `POST /api/mongoindexes/remove`.
- In Mongo mode, BackOffice attempts every index in its executable manifest at startup in a background service, including the blog, Workshop, YouTube, feedback, and blog-interaction definitions and the two BlogRepository indexes. Entries are applied sequentially and audited after each attempt. Failures are logged and do not block startup or readiness; unattempted entries are reported separately. Mock mode skips this path. ServerAPI and ShortLinks do not create or verify indexes at startup. See [ADR-029](adr/ADR-029-nonblocking-mongo-index-startup.md).
- A BackOffice index attempt that remains missing, mismatched, or unverified after startup apply/audit is also written to the existing feedback collection as a `System` diagnostic when possible. The permission-protected feedback API includes the manifest key, collection, index name/definition, phase, outcome and attempt ID. An operator-approved apply request records its actual failed index. A concurrent apply error that is followed by a matching successful audit is logged as recovered and does not create an attention-needed report. Diagnostic write failure is sanitized in logs and does not block later indexes or alter startup's verified/failed/unverified accounting. General BackOffice exceptions are not captured as feedback.
- ServerAPI's exception boundary records unexpected Mongo exceptions from request execution as `System` diagnostics, best-effort, with safe route-template/trace metadata only. It is process-limited to five reports per minute and uses a two-second write timeout. The original generic 500 response is preserved. Request bodies, query values, exception messages and stack traces are not stored. System diagnostics are excluded from feedback triage and are not exposed through public reporter inboxes. See [ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md).
- Feedback triage adds `feedback.status_createdat_id`,
  `travelreports.reviewstatus_createdat_id`,
  `feedbacktriage.state_nextattempt_lease`,
  `feedbacktriage.source_fingerprint_category_created`, and
  `feedbacktriage.state_createattempt`, and
  `feedbacktriage.expiresat.ttl`. These are included in the executable
  manifest. Audit/apply them before enabling triage; non-blocking startup is
  not proof that the required query indexes exist. The TTL index expires
  feedback triage records with their source; repeat-group receipts have no TTL.
  See
  [ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md).
- The executable allowlist in `MongoIndexOperationsService` is the runtime authority for audit/apply/remove operations. The operational file `docs/architecture/operations/mongo-index-manifest.phase4.json` is a phase-4 review snapshot, is not loaded dynamically at runtime, and must not be used for an apply request until it has been reconciled against the executable allowlist.
- Automatic startup creation is fail-open. A startup log, health response or API response does not prove that every index exists; use the authenticated audit operation to inspect actual state. Existing Mongo connectivity health checks remain independent and may still report a database outage.
- The source manifest includes unique and TTL indexes. Missing unique indexes can permit duplicate writes before creation; TTL creation can expire already-expired documents. The owner accepts these risks and will manage logged failures. Review duplicates and TTL effects before a real rollout; startup does not clean data or remove/replace indexes. Missing query indexes may fail requests on Cosmos DB for MongoDB, not only reduce performance; index feedback indicates apply/verification outcomes but does not prove that the provider can serve a particular query.
- The canonical operator contract, complete approved request example, authentication requirements, and response handling are documented in `docs/architecture/operations/mongo-index-audits/README.md`.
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

Never apply a legacy unique index before duplicate analysis. ADR-029 makes
BackOffice attempt the complete shared-platform manifest at startup without
blocking application traffic. A duplicate-data conflict is logged and requires
manual review; startup never drops/rebuilds indexes or cleans data.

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

BackOffice attempts this index through its complete non-blocking startup
initializer. Use the existing approved API-key audit/apply process and backup/
duplicate-review sequence above to inspect or remediate it. Verify the actual
unique definition and record redacted environment-specific evidence; startup
does not prove MongoDB/Cosmos applied it or that first writes are protected.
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
7. BackOffice attempts the unique normalized-code index at startup; audit actual
   state and use approved manual apply only if remediation is needed.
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

The public reader sorts on the following exact compound index, which ServerAPI
and BackOffice verify/create during Mongo-mode startup:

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

Track slow queries, collection/document growth, index size, replication/backup health, connection saturation, duplicate-key errors, and failed backfill batches. Do not log connection strings or sensitive document contents.