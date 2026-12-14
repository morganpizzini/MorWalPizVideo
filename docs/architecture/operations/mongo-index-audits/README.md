# Mongo Index Audit Artifacts (Phase 4)

This is the canonical operator guide for the source-owned Mongo index operation,
aligned with ADR-008's retained data-safety rules and the post-deploy
initialization policy in ADR-034. The runtime
`MongoIndexOperationsService.Manifest` and the operational manifest are the source
of truth. This guide intentionally does not create a separate index inventory.

BackOffice does not apply the shared executable manifest at startup. After a
successful BackOffice ZIP deployment, the GitHub workflow calls the protected
`POST /api/mongoindexes/initialize` endpoint. It processes entries sequentially,
applies and audits each index, and continues after individual errors. The
endpoint returns per-index verified, failed, or unverified outcomes and partial
results with HTTP 500 when any expected index is not verified. The GitHub step
summarizes failures and includes the full response, including provider
exception and inner exception messages, but not stack traces, in the job
summary without blocking the deployment pipeline; a green pipeline is not
proof that every index exists.
Warnings from an apply failure followed by a successful audit are included too.
Treat these diagnostics as operationally sensitive because they may disclose
internal implementation details. Use the authenticated audit endpoint to
confirm actual state. ServerAPI and ShortLinks do not create or verify indexes
at startup. Initialization never removes/replaces an index or cleans/backfills
documents. FreezerAnalysis's separate application database is outside this
policy.

The endpoint requires a valid API key with the `mongoindexes.initialize` scope.
The deployment workflow reads the key from the GitHub `production` environment
secret `MONGO_INDEX_INITIALIZATION_API_KEY`; do not store the key in repository
variables, workflow files, or logs. A missing secret, readiness timeout, or
failed initialization produces a warning but does not fail deployment. Manual
deployments must invoke initialization or follow the operator audit/apply
procedure below.

## Collecting live index definitions

Use the read-only, scope-protected
`GET /api/mongoindexes/diagnostics` endpoint to inspect the actual definitions
that caused a failed audit. It lists indexes once per manifest collection and
returns the actual allowlisted index specs, expected definitions, same-name
differences, same-key indexes, and exact definitions found under another name.
It does not read documents, count duplicates, create or remove indexes, or expose
database names. A complete inspection returns HTTP 200 even when conflicts are
present; a partial inspection failure returns HTTP 500 and includes per-
collection status. The API key must have the `mongoindexes.initialize` scope.

To inspect every collection in the executable manifest:

```bash
curl --fail-with-body --silent --show-error \
  "https://<BACKOFFICE_HOST>/api/mongoindexes/diagnostics" \
  -H "X-API-Key: <YOUR_API_KEY>"
```

To inspect only selected manifest keys, repeat the `keys` query parameter,
for example:

```bash
curl --fail-with-body --silent --show-error --get \
  "https://<BACKOFFICE_HOST>/api/mongoindexes/diagnostics" \
  -H "X-API-Key: <YOUR_API_KEY>" \
  --data-urlencode "keys=blog.channel_slug.unique" \
  --data-urlencode "keys=pages_url.unique"
```

In each collection, `actualIndexes[].specJson` is the index definition returned
by the Mongo API with namespace metadata omitted. Each `expectedIndexes[]` item
reports `exact_match`, `equivalent`, `same_name_conflict`, `missing`,
`missing_collection`, or `inspection_failed`; `differences` names mismatched
options. The API does not report the Cosmos account's MongoDB compatibility
version, throughput, partition key, or duplicate documents. Share the JSON
response with secrets and host-specific values removed; never share the API key.

## One-collection backup and index migration

The destructive migration is a separate manual operation, not part of
`initialize`. It is limited to one allowlisted collection per request:
`blogPosts`, `pages`, `channelNavigations`,
`backofficeQuickActionPreferences`, `customForms`, `feedback`, or
`workshopOperations`. It handles all unique indexes in the selected collection
together (including both workshop-operation unique indexes).

Before calling it:

1. Confirm the collection's shard key in Azure. If index-list metadata reports
   it, the service validates the manifest index prefix. Otherwise supply
   `shardKeyFields` from Azure, or explicitly set `confirmUnsharded: true` only
   after verifying that the collection is unsharded. A target unique index that
   does not begin with the shard key is rejected before mutation.
2. Verify `RecoveryContainerName` is configured, private, distinct from content
   containers, and accessible to the BackOffice identity. The endpoint stores a
   full compressed BSON copy of the collection and its original index specs
   there. The API returns a blob name and checksum, never a public URL or
   document payload.
3. Understand that no application writers or jobs are paused. The endpoint
   detects changes between the initial snapshot and a second read, and rejects
   observed duplicate unique keys, but a write can still race after that check.
   Concurrent updates may be overwritten and writes during the empty window may
   fail or be lost. `confirmConcurrentWriteRisk: true` explicitly acknowledges
   this risk; it does not prevent it.
4. Retain the backup until post-migration diagnostics and application reads and
   writes have been verified. Do not reuse a migration ID: an existing backup
   cannot be overwritten.

The migration stops before mutation for duplicate-key groups, unsupported
existing index options, nested/array-valued indexed fields, unavailable shard
key confirmation, collections over 5,000 documents/8 MiB BSON, compressed
backups over 12 MiB, or an unverified private backup. On an in-flight error it attempts to restore the
saved documents and original indexes. A failed automatic restore is reported
with `recoveryRequired: true`; retain its backup and use the explicit restore
operation only after reviewing the current collection state. The migration
preserves the existing collection and Cosmos partition settings; it does not
drop/recreate a collection.

Example request (replace the collection, UUID, and shard confirmation with
values verified for the target collection):

```bash
curl --fail-with-body --silent --show-error \
  -X POST "https://<BACKOFFICE_HOST>/api/mongoindexes/migrate-collection" \
  -H "Content-Type: application/json" \
  -H "X-API-Key: <YOUR_API_KEY>" \
  --data-raw '{
    "migrationId": "11111111-2222-4333-8444-555555555555",
    "collection": "pages",
    "approvalToken": "migrate-approved-indexes",
    "confirmDataRewrite": true,
    "confirmConcurrentWriteRisk": true,
    "shardKeyFields": ["url"],
    "confirmUnsharded": false
  }'
```

If inspection confirmed the collection is unsharded, use an empty
`shardKeyFields` array and `confirmUnsharded: true`. The service returns
`already_current` without a backup if all unique indexes already match,
`blocked_duplicates` with key hashes and counts if duplicate groups exist,
`completed` with the recovery blob name and checksum on success, or `failed`
with a recovery-required flag. Process the next collection only after reviewing
the first result.

To restore the saved documents and original indexes, use the same migration ID
and collection. Restore is destructive to the collection's current contents and
requires explicit confirmation:

```bash
curl --fail-with-body --silent --show-error \
  -X POST "https://<BACKOFFICE_HOST>/api/mongoindexes/restore-collection" \
  -H "Content-Type: application/json" \
  -H "X-API-Key: <YOUR_API_KEY>" \
  --data-raw '{
    "migrationId": "11111111-2222-4333-8444-555555555555",
    "collection": "pages",
    "approvalToken": "migrate-approved-indexes",
    "confirmDataRewrite": true
  }'
```

Both routes require the `mongoindexes.initialize` scope. That scope is not a
read-only migration role: existing apply/remove routes retain their prior
authorization behavior. The recovery container must remain private and backups
must not be deleted until an operator verifies migration outcome and rollback
needs.

## Required evidence per rollout

1. A verified backup or snapshot.
2. Duplicate and malformed-data audit reports before unique index creation.
3. Authenticated index pre-audit output.
4. The approved request body and apply response.
5. Post-apply audit output and representative explain-plan evidence.
6. If removing a legacy index, the approved removal request and removal response.
7. A record of conflicts, affected IDs, backfills, and any failed or retried steps.

## Recommended operator sequence

1. Take and verify a restorable backup or snapshot.
2. Run duplicate and malformed-data audits, then resolve conflicts deterministically.
3. Resolve all unique-index conflicts before applying any unique index.
4. Run the authenticated `GET /api/mongoindexes/audit` endpoint and retain its output.
5. Apply the approved request below during the maintenance window.
6. Verify the replacement index specification, re-run the audit, and capture explain evidence.
7. Submit the separate removal request only after the replacement verification succeeds.
8. Re-run the audit after removal and retain both audit responses.
9. Explain the evidence in the environment-specific rollout record; source review and historical samples are not deployment proof.

## Apply contract

The endpoint is `POST /api/mongoindexes/apply`. `ApplicationControllerBase`
provides the `/api/[controller]` base route, so the exact path is
`/api/mongoindexes/apply`.

Authentication requires a valid configured API key in the `X-API-Key` header.
Bearer or cookie authentication alone is not sufficient. Replace the placeholder
below with the configured key; never document or commit a real key.

`approvalToken` must exactly equal `apply-approved-indexes`. It is a procedural
approval guard, not a secret. `approvedKeys` must be non-empty and may contain
only current manifest keys. The following example illustrates an explicit
operator-selected subset; it is not a complete-manifest initialization result:

```bash
curl -X POST "https://<BACKOFFICE_HOST>/api/mongoindexes/apply" \
  -H "Content-Type: application/json" \
  -H "X-API-Key: <YOUR_API_KEY>" \
  --data-raw '{
    "approvalToken": "apply-approved-indexes",
    "approvedKeys": [
      "shortlinks.code.unique",
      "shortlinkrequestevents.shortlinkid_timestamp_desc",
      "shortlinkrequestevents.expiresat.ttl",
      "customformresponses.formid_submittedat_desc",
      "customformresponses.formid_responseid.unique",
      "youtubecontent_isprivate_creation_desc",
      "youtubecontent_isprivate_latestpublished_creation_desc",
      "pages_url.unique",
      "navigation_channel.unique",
      "compilations_url.unique",
      "quicklinks_url.unique",
      "customforms_active_url",
      "calendarevents_creation_desc",
      "socialassets.channelid_idempotencykey.unique",
      "publicaccounts.normalizedusername.unique",
      "publicaccounts.normalizedemail.unique",
      "publicaccountsessions.expiresat.ttl"
    ]
  }'
```

Do not add keys from older documents, guessed names, or a different environment.
Use the authenticated audit response and executable manifest for current keys.

## Prerequisites and response handling

Unique indexes require conflict resolution first:

- `shortLinks.code` must have no duplicate or malformed normalized codes.
- `shortLinkRequestEvents` must contain only the approved event shape; verify
  `shortLinkId`, `timestamp`, and `expiresAt` are present before applying the
  query and TTL indexes.
- `customFormResponses` must have no duplicate `(formId, responseId)` pairs.
- `pages.url` must have no duplicate normalized URLs across channel owners; the
  current authority is the global unique `pages_url.unique` index named
  `ux_pages_url_ci`.
- `compilations.url` must have no duplicate normalized public URLs.
- `quickLinks.url` must have no duplicate normalized URLs across channel owners; normalize by trimming whitespace, trimming surrounding slashes, then lowercasing invariant.

Before applying `youtubecontent_isprivate_latestpublished_creation_desc`, backfill
and verify that every existing `youtubeContent.latestPublishedAt` is populated
with the intended value. Record the backfill evidence and confirm the field is
ready for indexed ordering.

The operator operation processes approved keys sequentially. Each result reports
either `created` or `skipped_existing`. If a later key fails, earlier indexes may
already have been applied; re-audit the environment before retrying. The
post-deploy initializer processes manifest entries separately, audits each,
and returns failures; the GitHub workflow does not fail on index errors.

An index is `skipped_existing` only when its key pattern and declared uniqueness,
partial filter, collation and expiration options match the manifest. A same-name
index with a different definition is not treated as a match and must be reconciled
through an explicit reviewed operation.

An alternate index name is accepted for initialization verification only when
that exact name is listed as a legacy predecessor for the manifest key and its
key pattern and declared options match. For example, `ux_shortlinks_code_ci`
can satisfy `shortlinks.code.unique` when it is the expected unique binary
`{ "code": 1 }` index. Initialization then skips creating a duplicate named
`ux_shortlinks_code`. This does not satisfy legacy removal: removal still
requires the canonical replacement index by its manifest name.

## Legacy removal contract

The current desired page URL state is `pages_url.unique` on collection `pages`,
with the unique `{ "url": 1 }` index `ux_pages_url_ci`. The short-link state is
the collation-free unique `{ "code": 1 }` index `ux_shortlinks_code`; the key
`shortlinks_code_collation` removes the old `ux_shortlinks_code_ci` index only
after the replacement has been applied and verified. Legacy removal keys are
not valid for the apply request.

Removal uses `POST /api/mongoindexes/remove` with the same configured API key and
the same procedural approval token as apply. `approvedRemovalKeys` must be
non-empty and may contain only source-controlled removal keys:

```bash
curl -X POST "https://<BACKOFFICE_HOST>/api/mongoindexes/remove" \
  -H "Content-Type: application/json" \
  -H "X-API-Key: <YOUR_API_KEY>" \
  --data-raw '{
    "approvalToken": "apply-approved-indexes",
    "approvedRemovalKeys": ["shortlinks_code_collation"]
  }'
```

Before dropping a legacy index, the service verifies that its replacement exists
and is unique with the expected key pattern. If the replacement is absent
or incorrect, removal is rejected and the legacy index is retained. A successful
result reports `removed`; a missing legacy index reports `skipped_absent` and is
idempotent. Unknown removal keys fail with HTTP 400. Mongo index conflicts and
invalid operation errors are returned as clear bad-request responses.

BackOffice attempts all shared-platform manifest indexes after a successful
GitHub ZIP deployment through the initialize endpoint. Use the reviewed
audit/apply operations here to diagnose and remediate failures. Keep backups,
rollback notes, initialization/audit/apply responses, and explain evidence
with each environment-specific rollout record. A missing unique index can
permit duplicates while the service continues; a newly created TTL index can
expire existing records according to its declared retention.

Historical sample artifacts are not production evidence. Never record raw API keys,
connection strings, or other connection details in documentation or operational
artifacts.

## Committed Phase 4 baseline sample

The current page URL authority is global and unique: `pages_url.unique` on
`pages.url`, named `ux_pages_url_ci`. The older `pages_url` / `ix_pages_url`
pair is represented only by the source-controlled legacy removal entry and must
not be used in an apply request or treated as production deployment evidence.

- `phase4-2026-08-03-sample-audit-output.json`
- `phase4-2026-08-03-sample-apply-output.json`
- `phase4-2026-08-03-explain-evidence.md`
- `phase4-2026-08-03-verification-bundle.md`
- `phase4-2026-08-16-sample-remove-output.json`
