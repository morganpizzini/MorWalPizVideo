# ADR-036: Mongo Index Collection Recovery

- **Status:** Accepted
- **Date:** 2026-12-14

## Context

The BackOffice index manifest contains unique index definitions that are missing
or conflict with definitions in the Cosmos DB for MongoDB RU deployment. The
operator requested a manual, one-collection-at-a-time path to preserve the
documents, apply indexes to an empty collection, and restore the data. The
application is in a demo setup; application writers/jobs will not be stopped.

The blog diagnostics also showed an existing unique index on BSON fields
`ChannelId` and `Slug`, while the manifest incorrectly expected lowercase names.
The `BlogPost` model uses Mongo's default property serialization, so the
manifest must use the persisted names.

## Decision

- Add API-key- and `mongoindexes.initialize`-scope-protected
  `POST /api/mongoindexes/migrate-collection` and
  `POST /api/mongoindexes/restore-collection`. These are explicit manual
  operations and are not called by deployment initialization.
- Allow one collection per migration request and an allowlist limited to
  `blogPosts`, `pages`, `channelNavigations`,
  `backofficeQuickActionPreferences`, `customForms`, `feedback`, and
  `workshopOperations`. The migration includes every unique manifest index for
  the selected collection, so workshop operations' two unique indexes are
  reconciled together.
- Require a caller-generated GUID migration ID, `migrate-approved-indexes`
  approval token, `confirmDataRewrite: true`, and
  `confirmConcurrentWriteRisk: true`. A migration ID is never reused to
  overwrite a previous backup.
- Before mutation, list collection/index metadata, capture raw BSON documents,
  enforce a 5,000-document/8-MiB BSON and 12-MiB compressed-backup limit, inspect shard-key support, check
  target unique-index duplicate groups, and verify that the existing indexes
  can be recreated by this endpoint. Nested or array-valued unique-index fields,
  unsupported options, duplicates, unknown shard configuration, or an
  unsupported unique-index/shard-key prefix stop before mutation.
- Store a compressed BSON snapshot containing documents, collection metadata,
  and original index specs in the configured private `RecoveryContainerName`
  through `IBlobService`. Download and verify the checksum and BSON envelope
  before rewriting. The ID and Blob name are returned; document values are
  never returned by the API. The endpoint preserves the collection itself and
  its partition/throughput settings; it never drops or recreates the collection.
- Re-read and fingerprint the collection after backup. If it changed during
  backup, abort without mutating data. Then empty the existing collection, drop
  only indexes that conflict by target name or key pattern, create all missing
  unique manifest indexes, restore documents in bounded batches, and verify
  document fingerprints and index definitions.
- On an in-flight error, attempt to restore the snapshot's original index set
  and documents. Return the backup ID, stage/status, and
  `recoveryRequired` if automatic rollback cannot be verified. The explicit
  restore route validates the private backup and restores the original
  documents/indexes after explicit data-rewrite confirmation. Backups are
  retained; lifecycle cleanup is an operator-controlled recovery concern.
- No application jobs or writers are stopped. The API explicitly warns that
  the concurrent-write acknowledgement is not a lock or consistency guarantee:
  writes can race after the fingerprint check, concurrent updates can be
  overwritten, unique-index creation can fail, and writes during the empty
  window can fail or be lost. This endpoint is limited to the demo setup and
  must not be used for production data without a separately approved
  consistency/maintenance procedure and provider rehearsal.
- Correct the `blog.channel_slug.unique` key pattern to `{ "ChannelId": 1,
  "Slug": 1 }`, matching current persisted BSON field names. Do not rename or
  rewrite blog documents.

## Alternatives

- Automatically initialize/repair all collections after deploy: rejected
  because it combines unrelated operations, hides recovery decisions, and
  creates a destructive deployment side effect.
- Drop and recreate collections: rejected because Cosmos collection settings
  and partition configuration must remain intact.
- Return documents in an API response: rejected because responses/timeouts are
  not durable backups and expose full application data. The private Blob
  artifact is the recovery source.
- Stop all jobs in this endpoint: rejected for the demo workflow by the owner;
  concurrent-write loss is documented and explicitly acknowledged per request.
- Ignore duplicate or shard-key validation: rejected because it can make
  restore fail after data deletion or create an unsupported unique index.

## Consequences

The BackOffice runtime identity needs read/write access to the private recovery
container when the endpoints are enabled. Recovery files contain complete
collection documents and must remain private and be retained until an operator
verifies the result. The backup has a bounded size; larger collections fail
before mutation.

The operation is not transactional. A process crash after data deletion can
leave the collection incomplete; the caller must retain the migration ID and
invoke the restore route after reviewing state. An HTTP timeout does not imply
the operation stopped. Duplicate-group values are hashed in responses, so the
API does not disclose document keys. Actual Cosmos account support, shard-key
metadata shape, and restore behavior require validation against the deployed
MongoDB 7.0 RU account before use.

## Migration And Rollback

The source migration is manual and additive to API surface; no automatic data
rewrite occurs at startup or deployment. First deploy the compatible BackOffice
artifact and verify private recovery-container permissions. Run diagnostics,
verify the Azure shard key, then migrate one collection. Preserve each backup
until actual index diagnostics and representative application reads/writes pass.
Use `restore-collection` with the same migration ID to restore the original
documents and indexes. Do not assume a retry of the migration is safe or reuse
the migration ID; inspect diagnostics and the backup first.

## Validation

Focused BackOffice build and unit tests cover allowlisting, workshop grouping,
explicit concurrent-write acknowledgement, endpoint scope, read-only named
container access, and the blog BSON field names. No live Cosmos operation is
performed by source tests. A disposable Cosmos RU rehearsal is required before
the first real migration.
