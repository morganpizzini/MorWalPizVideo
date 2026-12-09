# Workshop journal Mongo index and diagnostics handoff

Status: diagnostic capture and admin visibility are implemented and focused
tests pass. The deployed Cosmos index state and exact query remain unverified.

The BackOffice Mongo index feedback-capture exception described below was
superseded by [ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md):
index failures are returned by the post-deploy endpoint and no longer create
feedback records. ServerAPI diagnostic capture remains unchanged.

## Outcome

Restore account-isolated recipe journal reads on the deployed Cosmos DB for
MongoDB provider and make unexpected Mongo failures visible to administrators
through feedback-like records. Preserve journal history, existing API responses,
and feedback privacy boundaries.

Owner-confirmed capture scope:

- Unexpected ServerAPI HTTP-request Mongo failures, because ServerAPI is the
  front office.
- One explicit BackOffice exception: failures to apply or verify Mongo indexes,
  so feedback identifies the index requiring attention. General BackOffice
  request failures and unrelated background jobs are excluded.
- Store these automatic reports in the existing feedback workflow. Handled
  duplicates/domain conflicts are not unexpected incidents.

## Delivered Implementation

- ServerAPI records sanitized details for unhandled Mongo request failures,
  rate-limited to five reports per process per minute, then rethrows the
  original exception so existing response handling is preserved.
- BackOffice records per-index apply/audit failures, including manifest key,
  collection, name, definition, phase, outcome and attempt ID. Startup remains
  non-blocking; manual apply preserves its existing response behavior.
- System reports are excluded from feedback AI/GitHub triage and are visible
  to authorized BackOffice users in the feedback list and detail views.
- The existing `recipejournal.account_recipe_date` index remains unchanged:
  its account/recipe filters and date/ID sort match the repository query, but
  source-manifest coverage cannot prove Cosmos accepted or can serve it.
- Validation: Release backend test project build succeeded; 40 focused backend
  tests and 8 targeted feedback SPA tests passed. Build emitted existing
  ImageSharp advisory and unrelated package/nullability warnings.
- Remaining production gate: audit the deployed index and run the exact journal
  filter/sort against the deployed Cosmos Mongo-compatible provider. Do not
  claim the journal query is restored until that evidence exists.

The owner confirms the BackOffice initialization pass has finished before the
failing ServerAPI call. Treat incomplete startup execution as ruled out for
this occurrence, but distinguish a completed pass from successful index
application and from provider-level query usability.

## Current Evidence

- The reported deployed exception is a `MongoCommandException` from a journal
  `find`; Cosmos reports that its multi-field order does not have a
  corresponding composite index. The live index inventory, deployed revision,
  BackOffice startup logs, provider configuration, and index build state have
  not been inspected. The owner confirms the BackOffice pass has completed;
  that is operational context, not yet evidence of each apply/audit outcome.
- [WorkshopController.cs](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs)
  invokes
  [WorkshopService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs),
  which verifies the recipe belongs to the account before the journal query.
  [WorkshopRepository.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs)
  filters by `accountId` and `recipeId`, sorting `entryDate` and `_id`
  descending. The mock sorts equivalently in memory.
- The same repository's `WorkshopMongoIndexes.Manifest` declares
  `recipejournal.account_recipe_date`, named
  `ix_workshop_recipejournal_account_recipe_date`, on
  `workshopRecipeJournalEntries`: `accountId` ascending, `recipeId` ascending,
  then `entryDate` descending and `_id` descending. It is included in
  [MongoIndexOperationsService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs).
  [MongoIndexOperationsTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs)
  asserts the source manifest, not Cosmos query execution.
- [MongoIndexInitializationService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexInitializationService.cs)
  now applies and audits each manifest item through the protected post-deploy
  endpoint, continuing after failures. BackOffice no longer initializes these
  indexes at startup or records their failures as feedback. Audit compares
  name, ordered keys, and relevant options;
  its returned `SpecJson` is the **expected** keys, not the live specification.
  A same-name mismatch is not automatically replaced. Startup can create a
  missing collection but never clears or replaces documents or drops indexes.
- Hypotheses, in diagnostic order: (1) BackOffice failed to apply or verify
  the index, or the deployed artifact/database differs;
  (2) Cosmos cannot serve this two-key sort using the declared four-key
  index because its leading equality-filter keys are not in the sort;
  (3) provider-side index build/limitations or actual field/type differences. The error
  supports a missing usable index, but does not distinguish these causes.
  A present, matching definition is not proof the actual query is usable.
- [ADR-030](../architecture/adr/ADR-030-shooter-workshop-recipe-journal.md)
  says a missing index affects performance only; the reported Cosmos failure
  disproves that as a general statement. Correct it during implementation.
  [ADR-029](../architecture/adr/ADR-029-nonblocking-mongo-index-startup.md)
  explicitly rules out automatic destructive index/data remediation.
- [ServerAPI Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs) returns a
  generic 500 for unhandled failures outside its enabled development exception
  page. BackOffice has a separate handler returning 503 for direct Mongo
  exceptions. Existing domain code handles some duplicate-key exceptions before
  either handler. Exception middleware cannot see handled exceptions or
  background-service failures.
- [ServerAPI FeedbackController.cs](../../MorWalPizVideo.ServerAPI/Controllers/FeedbackController.cs)
  accepts user reports through
  [FeedbackService.cs](../../MorWalPizVideo.Domain/Feedback/FeedbackService.cs).
  Feedback is persisted in the same Mongo database, expires after 90 days,
  and is listed through the permission-protected
  [BackOffice FeedbackController.cs](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs).
  The optional [FeedbackTriageJob.cs](../../MorWalPizVideo.BackOffice/Services/FeedbackTriageJob.cs)
  discovers new feedback for potential external AI processing; automatic
  diagnostic reports must not accidentally enter that flow.

## Proposed Design

### Journal index

1. Audit `recipejournal.account_recipe_date` in the actual shared database,
   check the deployed BackOffice version and its startup apply/audit logs,
   then inspect the provider's actual index specification and build completion.
   The existing audit endpoint requires its configured API key; follow the
   [operator guide](../architecture/operations/mongo-index-audits/README.md).
2. Reproduce the exact production filter and sort against a disposable Cosmos
   Mongo collection using the deployed provider/version, including equal-date
   ties and both empty and populated data. Test the existing four-key index.
   If missing or incomplete, use the approved apply process and test again.
   If the exact index is present and completed but cannot serve the query,
   test an additional non-unique sort-only compound index with `entryDate`
   descending and `_id` descending. Retain the account/recipe filter and
   deterministic sort; do not materialize the unbounded journal to sort it.
3. If the sort-only index is proven necessary, add it under a distinct manifest
   key and name to the Workshop and central manifests, retain the existing
   index, and audit/apply it with the existing process. Do not silently drop,
   replace, or rename an existing index. If the initial index suffices, avoid
   an unnecessary new index. Confirm any provider-specific `_id` or composite
   index restrictions with the actual test; do not infer them from unit tests.
4. A clear-and-replace of journal documents is not a remedy for a missing sort
   index and risks losing user history. Never delete or rewrite user documents
   or automatically drop an index. A genuine conflicting index requires a
   separately approved, backed-up, provider-specific operation; current
   removal allowlist does not include this index.

### Automatic diagnostic reports

- Reuse the feedback repository, retention and existing BackOffice permission
  boundary. Add an explicit additive source discriminator to feedback records;
  missing discriminator means existing user feedback. Create automatic records
  through an internal service, not by calling the public feedback endpoint or
  impersonating a user. Keep reporter account/username empty, preserve public
  user submission and `mine` behavior, and use the existing 90-day expiration.
- Record only bounded, allowlisted fields: source service, generic failure
  category, Mongo exception type and numeric command/write code where
  available, HTTP method, route *template* (not path values), timestamp and
  trace identifier. Use a fixed, clearly system-generated description;
  exclude exception messages, stack traces, Mongo commands/replies, database
  hosts, request bodies, query strings, identifiers, cookies and credentials.
  Do not assume a generic redactor makes arbitrary provider text safe.
- Distinguish ServerAPI request incidents from BackOffice index incidents.
  Index reports additionally include the manifest key, collection name, index
  name, source-defined ordered keys/options, operation phase (`apply` or
  `audit`), outcome, and a per-attempt correlation identifier. These names
  and definitions come from the source allowlist, not arbitrary request data
  or provider exception text. Use safe classifications such as missing,
  definition mismatch, provider rejection, or audit unavailable only when
  supported by actual evidence; otherwise say unverified.
- In the ServerAPI production exception pipeline, detect unhandled Mongo
  exceptions including a narrowly inspected inner exception chain. Attempt
  one bounded report write with a short independent timeout, without
  recursively invoking exception handling. Suppress deliberate cancellation
  and ordinary handled domain conflicts. Preserve the existing generic 500
  and never expose provider details or turn failures into success.
- If persistence fails, is cancelled, or the database itself is unavailable,
  emit a structured, sanitized failure via existing logging/telemetry and
  preserve the original request or index-operation outcome. Mongo-backed storage is best effort,
  not guaranteed during an outage. Bound bursts and storage amplification
  for ServerAPI with an explicit process-local rate cap and log dropped counts;
  do not claim this cap is cluster-wide. Index initialization is already bounded
  by its manifest: attempt one report per failed index per pass, independently
  of the ServerAPI cap, so one bad index cannot suppress another index's report.
  Do not introduce a queue or external service.
- Exclude the explicit system source from AI/GitHub triage discovery and
  processing, including previously discovered records, without changing
  legacy user-feedback eligibility. Test discovery pagination and cursor
  progress around excluded entries. No diagnostic text goes to third parties.
  Show a clear system origin in the existing admin list/detail; do not present
  system incidents as anonymous user submissions. Keep normal user feedback
  semantics and avoid exposing system incidents to public `mine` endpoints.
- ServerAPI capture covers unhandled request exceptions, including middleware
  failures that reach its exception boundary. Do not add general BackOffice
  exception capture or instrument unrelated jobs/services.

### BackOffice index-failure feedback

- Integrate explicitly with the central index apply path and startup's
  follow-up verification, not the general BackOffice exception handler.
  Cover both startup application and operator-approved manual apply failures.
  Invalid approval tokens/unknown manifest keys are validation errors, not
  Mongo index incidents.
- Give each per-index attempt a correlation identifier shared by its apply,
  follow-up audit and report. Report the terminal outcome once, avoiding one
  incident for apply and another for its audit. An apply error followed by a
  matching audited index is recovered, not an attention-needed failure; retain
  the existing warning log. This is possible during concurrent initialization.
- For startup, report each index still missing/mismatched or unverified after
  apply/audit, even if apply did not throw. Include safe apply and audit
  outcomes and available Mongo numeric codes. Continue later indexes,
  preserve the verified/failed/unverified summary, and remain non-blocking.
  Reporting errors must never change those counts or mark an index successful.
- For manual apply, report the actual failing index and phase while preserving
  the existing response and earlier partial successes. Carry manifest context
  explicitly rather than parsing exception messages. Do not report every
  requested key as failed when only one failed.
- If initialization fails before any index is attempted, record one distinct
  initialization incident when storage is available; do not invent per-index
  failures. Host shutdown cancellation is not an incident.
- Report persistence uses a direct bounded insert and no index-dependent
  lookup/sort. A failure to create a feedback index must not recursively cause
  index initialization or another feedback report. Same-database failures can
  still prevent insertion: log the safe index context and capture failure
  explicitly, with no promise of durable feedback during a Mongo outage.

## Impacted Projects

- Domain and Models: optional feedback origin, internal report writer, and
  possible additive Workshop query index.
- ServerAPI: existing exception boundary and dependency registration.
- BackOffice: feedback triage exclusion, feedback contract/presentation, and
  explicit index apply/startup-verification reporting and DI; no general
  exception capture or automatic destructive operations.
- MorWalPiz.Contracts and shared frontend models/services: additive origin
  field only if displayed in BackOffice; verify all consumers tolerate absence.
- BackOffice SPA: small feedback list/detail refinement.
- BackOffice.Tests: targeted index, reporting, authorization and triage tests.
- Cosmos deployment and operators: actual index audit/application, logs,
  provider verification and monitoring. No AppHost or other client change.

## Impacted Files

### Modify

- [WorkshopRepository.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs):
  add a distinct sort index only if provider evidence requires it.
- [MongoIndexOperationsTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs):
  index failure reporting, recovery, continuation and non-blocking startup;
  manifest and sort-definition coverage if a new index is required.
- [MongoIndexOperationsService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs),
  [MongoIndexInitializationService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexInitializationService.cs),
  [MongoIndexesController.cs](../../MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs)
  and [BackOffice Program.cs](../../MorWalPizVideo.BackOffice/Program.cs):
  post-deploy index initialization with explicit manifest/attempt context,
  per-index outcomes, no index feedback capture and scoped DI.
- [Feedback.cs](../../MorWalPizVideo.Models/Models/Feedback.cs) and
  [FeedbackService.cs](../../MorWalPizVideo.Domain/Feedback/FeedbackService.cs):
  compatible origin and internal diagnostic creation, with safe fields.
- [ServerAPI Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs):
  exception integration and DI; retain existing response behavior.
- [FeedbackTriageJob.cs](../../MorWalPizVideo.BackOffice/Services/FeedbackTriageJob.cs):
  exclude system diagnostics from discovery and processing.
- [BackOffice FeedbackController.cs](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs),
  its existing feedback contract in `MorWalPiz.Contracts`, shared frontend
  feedback model, and
  [feedback list](../../frontend/back-office-spa/src/routes/feedback/index/Component.tsx)
  and [detail](../../frontend/back-office-spa/src/routes/feedback/detail/Component.tsx):
  expose/display origin without changing permissions or user reports.
- [FeedbackEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/FeedbackEndpointTests.cs),
  [FeedbackTriageWorkflowTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/FeedbackTriageWorkflowTests.cs)
  and existing BackOffice feedback UI tests: behavior and privacy regressions.

### Add

- Focused request-exception/reporting tests in the existing backend test
  project; a provider-qualified test or operational evidence using a
  disposable Cosmos Mongo collection.

### Generated/Migration

No generated migration. The discriminator is optional for historical records;
no user document backfill or replacement.

### Documentation

- Update [ADR-030](../architecture/adr/ADR-030-shooter-workshop-recipe-journal.md)
  and [MongoDB Operations](../architecture/mongo-operations.md) with the
  verified provider behavior, index key and safe runbook. Update the feedback
  and diagnostic privacy/retention decisions, including
  [ADR-033](../architecture/adr/ADR-033-feedback-report-ai-github-triage.md),
  as appropriate. Record actual verification in this handoff.

### Verify Only

- [WorkshopService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs),
  [WorkshopController.cs](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs),
  [Repository.cs](../../MorWalPizVideo.Domain/Interfaces/Repository.cs) and
  existing Workshop public-account tests: preserve ownership and current
  operational behavior.

## Impact Matrix

| Area | Impact |
|---|---|
| Backend/API | Preserve journal and error responses; capture unhandled ServerAPI Mongo request failures and only index-operation failures in BackOffice. |
| Frontend/UI | Small admin feedback refinement, not a redesign; no Workshop UI change. |
| Database/Data | Possible additive non-unique index; optional feedback origin; no destructive document operation. |
| Contracts/Models | Additive nullable origin, tolerant of old clients/documents. |
| Authentication/Authorization | Keep existing feedback view/manage permissions; no public incident endpoint or user attribution. |
| Validation | Whitelist diagnostic fields and bound sizes; retain existing feedback submission validation. |
| Cache | No relevant journal or feedback cache changes identified. |
| Configuration/Secrets | No secret values in records; use existing deployment and database configuration. |
| Logging/Telemetry | Safe request/index-attempt correlation, failing index identity, explicit write/drop failure; no raw provider response. |
| Background Jobs | Capture terminal startup index failures; AI triage excludes both diagnostic categories; unrelated jobs are excluded. |
| Deployment/Operations | Audit and apply non-destructively; verify build completion and exact query on Cosmos. |
| Backward Compatibility | Missing origin denotes user feedback; retain existing indexes and API behavior. |

## Reuse Opportunities

Reuse Workshop ownership checks, central index manifest and operator audit/apply,
existing feedback storage, status and 90-day expiry, feedback authorization,
generic exception response, trace context, and existing admin feedback views.
Do not invoke the public submit route internally or reuse AI triage for incidents.

## Risks

| Rank | Risk and mitigation | Verification signal |
|---|---|---|
| High | Correct-looking index may still fail Cosmos sort; reproduce exact query on deployed provider before selecting index. | Successful populated and empty query, ordered ties, matching audit and provider evidence. |
| High | Clearing documents destroys history; prohibit automatic cleanup and require backup and separately approved conflict remediation. | Existing journal count and sampled records remain unchanged. |
| High | Database outage also prevents feedback writes; bounded best-effort capture with independent structured telemetry. | Simulated report-write failure preserves original 500 and emits a safe failure log. |
| High | Provider errors may contain secrets or user data and can enter external AI triage; allowlist fields and exclude system origin. | Negative privacy tests and AI discovery/processing exclusion. |
| Medium | Bursts flood feedback and overload Mongo; bounded per-process capture and visible dropped-count logging. | Repeated failure test shows cap and logging. |
| Medium | Apply and follow-up audit can duplicate reports or mislabel recovered concurrent creates; correlate per-index attempts and report once after verification. | Recovered apply has no incident; failed/unverified index has exactly one. |
| Medium | Multi-instance deployments, startup fail-open and index build delay can leave reads failing. | Per-environment post-build audit and exact endpoint smoke test. |
| Low | Old feedback documents lack origin; default to user origin. | Legacy and new records render and triage correctly. |

## Technical Debt

- ADR-030's performance-only claim and stale startup wording in MongoDB
  Operations need correction in the touched operational documentation.
- Startup does not retry, repair conflicts, or gate requests; this is accepted
  ADR-029 policy, not a reason to expand this change into a new coordinator.
- The same-database incident store is not an independent outage log. An
  independent durable sink or cluster-wide incident aggregation is deferred
  and requires separate approval.

## Implementation Roadmap

1. **Operator evidence gate:** with the completed BackOffice pass confirmed,
   inspect the deployed version, startup logs, audit
   result, actual provider index definitions/build status and exact query.
   Do not modify data. Capture sanitized evidence.
2. **Provider reproduction gate:** verify the existing index against Cosmos;
   apply it if absent; compare a separate sort-only index only if needed.
   Establish which exact index supports the query before source changes.
3. **Index module, conditional:** add and test a distinct manifest entry only
   for the proven missing provider-compatible definition. Deploy BackOffice,
   audit/apply, await provider build completion, and verify journal reads.
4. **Diagnostics module:** add compatible origin and internal safe writer,
   hook unhandled ServerAPI Mongo errors, preserve the original response, and
   test write failure, recursion prevention and bounded capture.
5. **BackOffice index diagnostics module:** reuse the internal writer for
   terminal startup apply/audit failures and manual apply failures. Include
   safe manifest/phase/attempt context; avoid duplicates after recovered
   apply errors, retain non-blocking startup and existing operation responses.
   Prove report-write failure cannot stop later indexes or alter index counts.
6. **Privacy and admin module:** exclude both diagnostic categories from AI triage at
   discovery and processing, expose origin to authorized BackOffice users and
   preserve legacy and public feedback behavior.
7. **Documentation and gates:** update ADRs/runbook and this handoff with
   results. Verify provider behavior and focused tests before rollout.
   Independent post-validation review is warranted for exception/privacy and
   triage boundaries; the owner chooses whether to request it.

Steps 1-3 are the journal/provider track. Steps 4-6 are the reporting track:
BackOffice capture depends on the shared writer, and both capture points must
ship with the triage exclusions. Reporting can proceed independently of
provider diagnosis; production query restoration still requires provider proof.

Implementation stops at journal index compatibility, ServerAPI request incident
reporting, and the explicit BackOffice index-failure exception. General
BackOffice/cross-host capture, handled domain conflicts, unrelated jobs,
destructive repair, a new incident platform, and unrelated cleanup are excluded.

## Testing Strategy

- Provider integration: real Cosmos Mongo-compatible test collection; exact
  filter/sort, same-date ID order, isolation, empty collection, populated
  collection, applied/building/missing/conflicting index, and completed
  index state. A mock Mongo or in-memory test is not provider proof.
- Backend unit/behavior: index manifest inclusion, legacy origin defaults,
  bounded safe report fields, expected duplicate-key handling, exception
  classification and inner exceptions, report-write failure and timeout,
  recursion and burst handling, generic response preservation, authorization,
  `mine` isolation, feedback retention and AI exclusion including cursors.
- BackOffice index behavior: failed apply plus failed audit produces one report
  with the correct manifest key/name/collection; apply succeeds but audit
  mismatches or fails also reports; apply error followed by verified index
  produces no attention-needed report; cancellation produces none. Multiple
  failed indexes each get their own report. Verify manual apply failure
  identity, earlier partial success, initialization-level failure, feedback
  index failure without recursion, and continued startup after report failure.
  General BackOffice request errors must not create automatic feedback.
- Component/contract: list/detail system label, legacy reports, permission
  boundaries, optional origin compatibility and narrow screens.
  Use the installed Impeccable workflow for a refinement of the admin
  **Operate** surface; no `PRODUCT.md` or `DESIGN.md` was found under the
  BackOffice SPA. Follow existing React Bootstrap conventions; capture one
  desktop and one narrow-screen view and check keyboard and screen-reader labels.
- End-to-end: authenticated real journal read after index completion; trigger
  a synthetic Mongo failure in a non-production environment, confirm a
  sanitized authorized admin record and unaffected public/user feedback.
  Simulate a rejected index application and confirm its feedback identifies
  the exact index and terminal apply/audit result, with no external triage.
- No migration or backfill test is needed beyond old BSON documents lacking
  the optional origin. Cancellation and backend failure must never return a
  success-shaped response.

## Migration And Rollback

No Mongo data migration, auth, cache or configuration transition is required.
Apply only a proven additive index with the approved operator workflow; keep
the old index and user data. Verify snapshot, audit, build completion, query
and health before release. Deploy additive backend contracts before the SPA.
If diagnostics must be rolled back, disable/remove the capture deployment;
stored records and the additive index remain, and reverting triage exclusion
must not cause system records to be sent externally. Retain a compatible
exclusion or explicitly disable triage until safe. Mongo write outages may
lose incident records; rely on independent configured telemetry.

## Open Questions

1. What do the production audit, startup logs, deployed artifact versions,
   actual index state and provider-level query test show? These decide whether
   the existing index needs application or a new sort-only index is required.
