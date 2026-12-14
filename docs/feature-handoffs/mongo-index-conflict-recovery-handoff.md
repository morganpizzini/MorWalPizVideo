# Mongo index conflict and populated-collection recovery

Status: read-only diagnostics endpoint implemented; no production index or data
operation approved or performed.

## Outcome and assumptions

Resolve the reported index initialization failures without losing data or weakening
uniqueness. The owner confirms Azure Cosmos DB for MongoDB RU and reports MongoDB
compatibility version 7.0. Account capabilities, collection metadata, actual
index definitions, document contents and duplicate counts are not verified. The exact
populated-collection error was supplied for navigation only; the other listed keys
have a reported failed audit, not independently verified apply errors.

## Current evidence

- `MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs` delegates audit
  and apply to `MongoIndexOperationsService`. Its approval token is a procedural
  confirmation, not separate authorization.
- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs` reports
  `exists` only when the name, ordered keys, uniqueness, partial filter, collation
  and expiration match. `specJson` shows expected keys only, not the existing
  definition or expected options. An existing same-name index can therefore be
  reported as `exists: false`. Apply subsequently tries to create the expected
  index and fails if the provider refuses the conflict. Error codes 68, 85 and 86
  cause re-audit, not replacement.
- The manifest defines unique `blogPosts(channelId, slug)`, global
  `pages(url)`, `channelNavigations(channelId)`, and
  `backofficeQuickActionPreferences(userId, channelId)` indexes. It also defines
  `customForms(channelId, url)` with a partial `channelId`-exists filter, and
  `feedback(requestId)` unique. The actual collection constants must be confirmed
  before operating.
- `MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs` defines two unique
  indexes on the same workshop operations collection: `(accountId,
  clientIdempotencyKey)` and `(accountId, originalOperationId)`, the latter
  restricted to string `originalOperationId` values. Both must be considered
  together when rebuilding that collection.
- `MongoIndexInitializationService` attempts and audits each manifest entry
  independently. ADR-034 makes the pipeline warning non-blocking; a green
  deployment does not establish that the indexes exist.
- `docs/architecture/structured-blog.md` describes an older lazy index
  bootstrap that conflicts with the current central manifest and
  `MorWalPizVideo.Domain/BlogService.cs`; source is authoritative.
- The owner reports Cosmos DB for MongoDB RU with MongoDB compatibility 7.0;
  account capabilities are not established by the reported errors.
  The reported populated-collection message suggests a provider restriction;
  it does not prove that duplicates exist or that the remaining indexes failed
  for the same reason.
- `docs/architecture/operations/mongo-index-audits/README.md` requires a
  verified restorable backup, duplicate review and explicit replacement review.
  The current removal allowlist does not authorize removal of either conflicting
  reported same-name index.

## Proposed design

1. **Diagnose before changing data.** Capture provider type/version, collection
   metadata and actual full index definitions, including name, ordered keys,
   uniqueness, collation, partial filters, TTL and relevant provider options.
   Compare with the executable manifest, including effective comparison semantics
   for provider-returned defaults. Do not equate name conflict with a specific
   option mismatch until the actual definition is inspected.
2. **Handle same-name conflicts individually.** If the existing definition is
   functionally identical and the audit is misreading provider representation,
   correct and test the comparison without replacing the index. If semantics
   genuinely differ, decide which definition implements the application's
   required contract, audit data and all readers/writers, then use an explicitly
   approved provider-supported replacement procedure. Do not blindly drop either
   existing index; its uniqueness or query coverage may be protecting live data.
   The page index name includes `ci`, but its manifest has no collation; verify
   stored URL normalization and the actual index before deciding whether that is
   a meaningful discrepancy.
3. **Handle populated-collection restrictions separately.** First demonstrate
   the provider's limitation and support for every required definition on an
   empty disposable collection with equivalent partitioning and settings.
   A standard MongoDB server can ordinarily build a unique index on a populated
   collection when existing data satisfy it; the reported message must not be
   generalized to every MongoDB deployment.
4. **Prefer preserving the original collection.** If the provider allows the
   index to be created in place after resolving actual duplicate or malformed
   data, use that approach. If it requires an empty collection, a programmatic
   migration is possible only after a provider-specific rehearsal and explicit
   operator approval. Copying data does not fix duplicates or missing/null-key
   conflicts; never silently drop, merge, or rewrite records to force a restore.
5. **Use a separately approved, operator-run migration, not deploy-time
   initialization or a normal HTTP request.** Stage a new collection where the
   provider supports it; preserve required metadata and create *all* applicable
   unique indexes before writing any document. Restore raw BSON with original
   identifiers and partition keys, verify every write and compare counts, IDs
   and canonical document content with the quiesced source. Create/verify all
   non-unique and operational indexes, including reviewed existing indexes not
   in the manifest, as well. If the provider cannot represent
   the required partial index or uniqueness scope, stop; do not silently weaken
   the contract.
6. **Cutover is conditional, not assumed atomic.** Inventory and stop or fence
   all writers and jobs across BackOffice, ServerAPI, other consumers and
   external clients. Verify provider support for rename/swap and the effect on
   collection settings; do not assume MongoDB rename, a cross-collection
   transaction, or a zero-downtime swap works on Cosmos. If a staged cutover is
   unavailable, an original-name rebuild is destructive and must remain blocked
   until a verified backup, fully rehearsed restore/recovery procedure,
   maintenance window and separate owner approval exist. No automatic drop of
   the source collection.
7. Keep deployment initialization additive. Improve read-only audit diagnostics
   in a backward-compatible way so missing, same-name conflict and exact match
   are distinguishable, exposing only safe index metadata to authorized
   operators. Do not make provider errors silently successful.

### First delivery: read-only index diagnostics endpoint

Added `GET /api/mongoindexes/diagnostics`, leaving the existing audit, apply,
initialize and remove contracts unchanged. This bounded diagnostic endpoint is
for evidence gathering only; it does not decide whether a migration is needed.

- Accept the existing manifest key selection pattern. Omitted keys select the
  manifest; explicitly unknown keys return a validation error rather than
  selecting arbitrary collections or silently returning an empty report.
- Require the controller's existing API-key authentication and reuse the
  `mongoindexes.initialize` scope for privileged operational diagnostics. This
  does not create a read-only API key: legacy unscoped apply/remove authorization
  remains unchanged. A future least-privilege authorization redesign is outside
  this slice.
- Return capture time, attempt identifier and per-collection inspection status.
  Read index metadata once per distinct selected collection, and include all
  its index definitions, not only the requested names: an equivalent definition
  under another name can explain a conflict.
- Return allowlisted index metadata: name, ordered keys, uniqueness, sparse
  option, partial filter, collation, expiry and relevant safe index version
  information. Report absent options distinctly from explicitly returned values.
  Do not expose arbitrary provider responses or connection metadata.
- For each selected manifest key, include its full expected definition, actual
  same-name definition when present, exact-match/missing/name-conflict status,
  equivalent definitions under other names and a per-option difference list.
  Keep key ordering significant. Do not change production comparison semantics
  merely to make a diagnostic match.
- Distinguish missing collection, absent index, unsupported metadata operation
  and failed inspection. Continue independent collections after individual
  failures, but return explicit partial/failed status rather than a complete
  success. Preserve request cancellation. Use 200 for complete inspection even
  when conflicts are found; 500 with partial results for unexpected inspection
  failure; 503 for mock/unavailable configuration; 400 for invalid selection.
  Existing authentication supplies 401/403. Unsupported optional metadata must
  be marked unavailable with a reason and must not hide a failed index listing.
- No writes, index creation/removal, document contents, duplicate aggregation,
  exact document counts, migration, broad server dumps or Azure management
  access. Bound work to the manifest and propagate cancellation.
- Index definitions are available through the existing Mongo driver connection
  using the same index-listing capability already exercised by audit. Do not
  promise that this connection exposes Cosmos account capabilities, configured
  MongoDB compatibility version, throughput or partition configuration. For
  this delivery, obtain those separately from Azure portal/account and
  collection settings; do not infer them from the connection string or add
  Azure ARM permissions.
- Focused tests cover exact match, same-name option mismatch, equivalent
  different-name definition, missing collection/index, unknown keys, one listing
  per collection, independent failures, auth, mock unavailability, cancellation,
  and absence of mutation calls or sensitive metadata. Verify listing and
  returned option representation on the actual Cosmos RU account before
  claiming provider compatibility.

The diagnostics response plus the account compatibility version and collection
shard-key settings are the evidence needed for the next recovery decision.
Neither recreating collections nor adjusting uniqueness belongs in this delivery.

## Impacted projects and files

### Modify

- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs`: read-only
  diagnostics grouped by collection; safe index-spec projection and expected-
  versus-actual comparison.
- `MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs`: add the
  scoped read-only diagnostics action; preserve existing actions and contracts.
- `MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs`:
  focused diagnostic, mismatch, safe-metadata, unknown-key and scope coverage.

### Add

- An operator-run migration tool under an existing appropriate operational
  tooling location **only after** provider, staging/cutover capabilities,
  authorization, scope and recovery design are confirmed. Exact owner and
  filename remain undecided; do not implement a generic destructive endpoint.
- Provider-backed integration coverage in the existing test project or
  established operational test location, after confirming available
  infrastructure.

### Generated/migration

- No schema migration has been approved. A collection copy/rebuild, if required,
  is an explicit operational data migration with retained recovery evidence.

### Documentation

- Update `docs/architecture/mongo-operations.md`, the canonical operator guide
  `docs/architecture/operations/mongo-index-audits/README.md`, and ADR-034 or a
  new ADR if the operational policy changes. Update this handoff with actual
  implementation and evidence.

### Implemented and validated

- The diagnostics endpoint is protected by the existing `mongoindexes.initialize`
  API-key scope. It accepts known manifest keys or defaults to all keys.
- It lists actual indexes once per selected collection, returns allowlisted
  index metadata, and classifies expected definitions as exact, mismatched,
  missing, or inspection-failed. Missing collections and partial inspection
  failures are explicit. It does not inspect documents or mutate Mongo state.
- Actual index specs omit `ns` and expose only a bounded list of definition
  fields. `sameKeyPatternIndexNames` and `equivalentIndexNames` help identify
  alternate names with the same keys or full expected definition.
- Validation: Release build of `MorWalPizVideo.BackOffice.Tests` succeeded;
  all 35 `MongoIndexOperationsTests` passed. Build showed existing package
  vulnerability and unrelated nullable/dependency warnings.
- Not yet verified against the live Cosmos account. The owner should run the
  documented endpoint, provide a redacted response, and confirm the exact
  collection shard-key settings. No real-provider behavior is claimed.

### Verify only

- `MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs`,
  `MorWalPizVideo.Domain/BlogService.cs` and owning repositories/services for
  every targeted collection: expected data, writes, reads and dependencies.
- `MorWalPizVideo.BackOffice/Services/MongoIndexInitializationService.cs` and
  deployment workflow: preserve independent, non-destructive initialization.
- BackOffice, ServerAPI and any other actual collection consumers and background
  jobs: establish the maintenance fence. No frontend or shared contract change
  is assumed; check any consumers of the audit response before adding fields.

## Impact matrix

| Area | Impact |
| --- | --- |
| Backend/API | Additive, authorized diagnostic improvement; migration separate from request handling. |
| Frontend/UI | No change expected; verify audit clients. |
| Database/data | Possible high-risk collection migration; preserve documents, identifiers, partitioning and collection configuration. |
| Contracts/models | Preserve existing audit fields and meanings; additive response fields only after consumer review. |
| Authentication/authorization | Existing endpoints use API keys; migration requires separately controlled operator privileges and explicit approval. Avoid broadening legacy endpoint access. |
| Validation | Compare actual definitions; inspect duplicate, missing, null, malformed and partial-filter cases under provider semantics. |
| Cache | No intentional cache change; inventory affected read caches and invalidate or verify after any data changes. |
| Configuration/secrets | No credentials in source, logs, artifacts or backups metadata; protect backup access and retention. |
| Logging/telemetry | Record attempt, stages, counts and safe identifiers; no document content or secrets in logs. |
| Background jobs | Pause and drain affected jobs and other writers for consistent copy/cutover. |
| Deployment/operations | No automatic destructive migration in the pipeline; maintenance, provider rehearsal and owner approval required. |
| Backward compatibility | Preserve API response compatibility and old collection until approved cutover; protect pre-existing indexes and business invariants. |

## Reuse and risks

Reuse the executable manifest, existing index comparison and authorization
patterns, post-deploy audit, test fixtures and the existing Mongo operations
runbook. Do not duplicate index definitions in a separate hard-coded migration.

- **High — data loss or stale restore:** concurrent writes, incomplete backup,
  TTL expiry, failed cutover, or an unsupported restore path. Fence all
  writers; restore-test backups; verify metadata and content; rehearse recovery.
- **High — corrupted business invariants:** duplicate keys, provider partition
  scope, missing/null values or unsupported partial filters. Test the exact
  provider and definitions; inventory conflicts and obtain owner-approved
  repairs without discarding records.
- **High — loss of uniqueness during replacement:** deleting an existing index
  or relaxing a filter may permit conflicting writes. Keep it until a safe,
  provider-supported replacement and maintenance fence are confirmed.
- **Medium — misleading audit:** a provider's index metadata may be semantically
  equivalent but differ in representation. Compare captured metadata and test
  real-provider behavior; do not broadly ignore options.
- **Medium — exposure/availability:** diagnostics, sensitive backups, privileged
  migration access, RU/throughput pressure, TTL expiration and failed jobs.
  Restrict access, redact evidence, budget capacity and monitor before resuming.

## Technical debt

The audit's Boolean result conflates absence with mismatched definitions, and
its expected key-only JSON cannot explain option differences. Address that
within this scope. Broader API-key authorization redesign, arbitrary index
administration and automatic collection cleanup are separate work.

## Implementation roadmap and gates

1. Collect redacted live provider and index metadata, error codes, partition
   settings, and per-collection document/duplicate counts. Read-only gate: map
   each reported failure to a verified cause; do not assume one common cause.
2. Reproduce relevant audit behavior and index definitions on a disposable
   matching provider. Gate: establish comparison semantics, unique-index creation
   restrictions, partial-filter support, sharding scope, and safe cutover.
3. Specify same-name resolution per index and data-specific duplicate handling.
   Gate: owner approves any change of uniqueness semantics or record correction.
4. Implement backward-compatible read-only audit improvement and focused tests.
   Gate: missing, conflicting, matching and provider-default cases are distinct.
5. Only if required and separately authorized, implement a narrowly scoped,
   resumable operator migration with durable stage/checkpoint records, idempotent
   replay, independent backup, write fencing, per-document failure reporting,
   integrity checks, and explicit cutover/recovery gates. No silent skip.
6. Rehearse with representative data, conflicts, interrupted copy, existing
   indexes, all collection settings, TTL and real provider limitations. Obtain
   operator approval; execute per collection during maintenance and re-audit.
7. Update operational documentation with actual results and residual risks.
   Independent post-validation review is warranted for a destructive or
   data-moving migration; the owner chooses the reviewer.

## Testing strategy

- Unit tests in `MorWalPizVideo.BackOffice.Tests`: exact/missing/conflicting
  definitions, option mismatches and verified provider-normalized defaults,
  preserving existing audit fields.
- Provider integration: empty versus populated unique-index creation; index
  listing/option representation; multiple unique indexes; partial filters;
  partition-key scope; genuine duplicate and null/missing cases.
- Migration rehearsal: full BSON round trip including IDs, BSON types, partition
  keys and settings; duplicate rejection; restart and idempotent retry; partial
  failure; concurrent writer fencing; interrupted cutover and recovery;
  non-unique indexes, TTL and queries after restore.
- Security/operations: authorization for audit, least-privilege migration access,
  encrypted backup and sanitized logs; no sensitive data in evidence.
- End-to-end: targeted business reads and writes for each affected collection,
  workshop idempotency, page uniqueness and navigation, followed by manifest
  audit and provider query verification. Mock tests do not prove provider behavior.

## Migration and rollback

No automatic migration is approved. For an in-place index fix, retain the
verified backup and existing definition; rollback must consider writes admitted
while uniqueness is absent. For a staged rebuild, preserve the original until
verification and approval; preserve collection TTL, indexing, throughput,
partitioning and provider-specific settings. Verify a separate restorable
backup, not just the staging copy. Define a reconciliation or write-loss
decision before any post-cutover rollback; the old collection becomes stale
as soon as writes resume. Never promise rollback by simply switching back.
Re-run audit after any uncertain or partial operation. MongoDB, API and config
compatibility are otherwise unchanged; SQLite and authentication migrations
are not applicable.

## Open questions

1. Which exact MongoDB compatibility version, account capabilities and partition
   configuration serve this confirmed Cosmos RU account? Can it create unique, compound and partial indexes,
   and support a safe collection cutover under the desired semantics?
2. What actual index definitions and per-key apply errors exist, and are any
   duplicates or missing/null keys present?
3. Can all writers and jobs be paused, and what maintenance window, retention,
   verified backup and rollback/write-reconciliation guarantees are acceptable?
4. Does the owner authorize an operator-run migration if in-place repair is
   impossible, and where should its operational tooling live?
