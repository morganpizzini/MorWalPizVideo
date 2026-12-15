# ADR-034: Post-Deploy Mongo Index Initialization

- **Status:** Accepted
- **Date:** 2026-12-08
- **Supersedes:** ADR-029 for shared-platform index initialization timing and failure reporting
- **Supersedes:** ADR-033 only for BackOffice Mongo index failure feedback capture

## Context

BackOffice previously attempted the full shared-platform Mongo index manifest
in a background service at application startup. Index failures were also
recorded as feedback diagnostics. The owner wants initialization to be an
explicit post-deployment operation, with error details returned to the caller
and no feedback records created for index failures. Failure must remain
visible without blocking GitHub deployment.

The BackOffice package deployment is active; the workflow's container image
deployment remains disabled. The decision applies to the shared platform
database and does not change FreezerAnalysis's separate database.

## Decision

- BackOffice does not initialize the shared Mongo index manifest during
  application startup.
- `POST /api/mongoindexes/initialize` requires the existing API-key
  authentication scheme and the dedicated `mongoindexes.initialize` API-key
  scope. Missing or invalid keys receive 401; valid keys without this scope
  receive 403. A method-level scope authorization attribute checks the claim
  on the API-key identity. API-key scopes remain optional; the BackOffice key
  administration screen lets an operator assign the initialization scope
  without rotating the key. Unscoped keys retain access to endpoints that do
  not declare a scope requirement. The endpoint is unavailable in mock mode
  and returns 503 rather than reporting false success.
- A scoped BackOffice service walks every entry in the executable
  `MongoIndexOperationsService.Manifest`, sequentially and independently.
  For each key it attempts the existing additive apply operation, then audits
  the actual index definition even when apply fails. An error for one index
  does not prevent attempts for later entries. The service never removes or
  replaces indexes, cleans data, or performs backfills. An index registered in
  the removal manifest as a legacy predecessor may satisfy audit/apply
  verification for its replacement key only when its full expected definition
  matches; the removal operation still requires the canonical replacement
  index by name before it can drop that legacy index. This supports the
  equivalent legacy `ux_shortlinks_code_ci` index without creating a duplicate
  index under `ux_shortlinks_code`.
- Each shared-platform feature change that introduces or changes Mongo query
  index requirements must update the executable manifest, directly or through
  an included feature-owned manifest, together with focused tests. The
  initializer consumes that manifest; it cannot discover an index merely from
  a repository query or a historical inventory. Change the endpoint or workflow
  only if their existing behavior cannot support the required operation.
  Release planning must deploy the updated BackOffice artifact and verify the
  index on the target provider before enabling or exposing dependent behavior.
  The workflow's path filters and deployment ordering across hosts must be
  checked; changes that do not trigger BackOffice deployment and deployments
  outside the workflow need an explicit operator-managed initialization.
- The endpoint returns the attempt ID, verified/failed/unverified counts, and
  per-index status, action, phase, safe error code, generic message, and the
  caught exception and inner exception messages when an apply or audit fails.
  Stack traces are not returned. HTTP 200 means
  every index was verified. HTTP 500 includes partial results if a definition
  is absent/different or cannot be audited. Request secrets are never included
  intentionally. The response is restricted to the authenticated
  `mongoindexes.initialize` scope; provider diagnostics can disclose internal
  implementation details and must be treated as operationally sensitive.
  Cancellation propagates; a disconnected caller may have an unknown partial
  outcome.
- Index failures are no longer recorded as feedback by initialization or the
  existing manual apply endpoint. Server logs retain structured index context
  and exception messages without stack traces. Historical feedback remains
  readable; unrelated diagnostics and ServerAPI feedback capture are unchanged.
- The GitHub `production` environment workflow calls the endpoint once, only
  after a successful BackOffice ZIP deployment. It waits up to five minutes
  for `/health/ready`, uses the fixed documented HTTPS API origin, disables
  redirects, and reads the key from the
  `MONGO_INDEX_INITIALIZATION_API_KEY` GitHub environment secret. The request
  timeout is five minutes. It emits a success or warning summary and never
  fails the workflow solely because the key is missing, readiness times out,
  the request fails, or an index is not verified. Test, build, and deployment
  failures remain blocking. The image-staging job does not invoke the endpoint.
- There is no automatic POST retry. On timeout, network failure, or partial
  result, operators must audit actual Mongo state before deciding whether to
  invoke initialization again. Applying an existing correct index is
  idempotent, but the operation is not transactional; indexes created before
  a failure remain.

The new scope limits access to the initialize action only. Existing audit,
apply, and remove endpoints retain their prior API-key authorization behavior;
an API key with the new scope is not thereby restricted from those legacy
operations. The GitHub secret must therefore be treated as a privileged
BackOffice API key and rotated/revoked through existing controls.

## Alternatives

- Keep initialization at startup and also expose an endpoint: rejected because
  it retains duplicate attempts and obscures the deployment-time result.
- Submit a hard-coded list of index keys from GitHub: rejected because it
  duplicates the source manifest and can omit new definitions.
- Stop at the first apply failure: rejected because independent later indexes
  must still be attempted and all outcomes returned.
- Fail the deployment when Mongo operations fail: rejected by the owner;
  visibility is required, but deployment success remains independent.
- Blindly retry the POST after timeout: rejected because the previous
  operation may have partially succeeded and its final outcome is unknown.
- Delete historical index feedback: rejected; the change stops new records
  but preserves existing operator history.

## Consequences

BackOffice startup no longer changes shared index state. Deployments initiated
outside the GitHub workflow require an operator to call the endpoint or run
the existing audit/apply procedures. Missing indexes may remain after a
successful GitHub deployment because the initialization step is explicitly
non-blocking; its warning is operational evidence, not a deployment gate.

Unique-index duplicate risks, TTL expiry effects, Mongo privilege requirements,
and non-transactional partial application remain as described by ADR-029.
Before rollout, operators must confirm a restorable backup, duplicate-data
state, expected TTL behavior, the production secret, and the deployed API
origin. The index audit endpoint remains the source of truth for actual state.

## Migration And Rollback

No database migration or index removal is required. Existing indexes remain.
Configure the GitHub `production` environment secret before relying on
automatic initialization. Missing secret is visible but does not stop deploy.

Code rollback may restore startup initialization only if the previous artifact
contains it. It does not roll back indexes created by the endpoint. After an
uncertain request, audit before any retry; do not remove indexes or restore
expired data automatically. If rolling back to a version without the endpoint,
the new workflow step will warn and continue, while test/build/deploy gates
remain unchanged.

## Validation

Focused BackOffice tests cover complete-manifest attempts, continuation after
apply and audit failures, audit-after-apply behavior, scope enforcement,
partial HTTP results, and explicit mock unavailability. Workflow behavior
must be verified in a controlled GitHub environment, and provider-specific
index behavior still requires a disposable Mongo-compatible deployment.
