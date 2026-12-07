# Workshop journal Mongo index and diagnostics handoff

Status: investigation and proposed design; not implemented or verified in the
deployed environment.

## Outcome

Restore account-isolated recipe journal reads on the deployed Cosmos DB for
MongoDB provider and make unexpected Mongo failures visible to administrators
through feedback-like records. Preserve journal history, existing API responses,
and feedback privacy boundaries.

Assumptions pending owner confirmation: automatic reports should appear in the
existing BackOffice feedback list, and the initial capture boundary is
unhandled ServerAPI HTTP-request Mongo failures, not every handled duplicate,
background job, or every service. The latter distinction matters: many Mongo
exceptions are intentionally translated to domain conflicts.

## Current Evidence

- The reported deployed exception is a `MongoCommandException` from a journal
  `find`; Cosmos reports that its multi-field order does not have a
  corresponding composite index. The live index inventory, deployed revision,
  BackOffice startup logs, provider configuration, and index build state have
  not been inspected.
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
- [MongoIndexStartupService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexStartupService.cs)
  applies and audits each manifest item once in a background task. The Mongo
  branch of [BackOffice Program.cs](../../MorWalPizVideo.BackOffice/Program.cs)
  registers it; ServerAPI does not. Failures do not block readiness or cause
  an automatic retry. Audit compares name, ordered keys, and relevant options;
  its returned `SpecJson` is the **expected** keys, not the live specification.
  A same-name mismatch is not automatically replaced. Startup can create a
  missing collection but never clears or replaces documents or drops indexes.
- Hypotheses, in diagnostic order: (1) the deployed index is absent, failed,
  still building, or the deployed BackOffice artifact/database differs;
  (2) Cosmos cannot serve this two-key sort using the declared four-key
  index because its leading equality-filter keys are not in the sort;
  (3) provider/index limitations or actual field/type differences. The error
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
- In the ServerAPI production exception pipeline, detect unhandled Mongo
  exceptions including a narrowly inspected inner exception chain. Attempt
  one bounded report write with a short independent timeout, without
  recursively invoking exception handling. Suppress deliberate cancellation
  and ordinary handled domain conflicts. Preserve the existing generic 500
  and never expose provider details or turn failures into success.
- If persistence fails, is cancelled, or the database itself is unavailable,
  emit a structured, sanitized failure via existing logging/telemetry and
  preserve the original error response. Mongo-backed storage is best effort,
  not guaranteed during an outage. Bound bursts and storage amplification
  with an explicit process-local rate cap and log dropped counts; do not claim
  this cap is cluster-wide. Do not introduce a queue or external service.
- Exclude the explicit system source from AI/GitHub triage discovery and
  processing, including previously discovered records, without changing
  legacy user-feedback eligibility. Test discovery pagination and cursor
  progress around excluded entries. No diagnostic text goes to third parties.
  Show a clear system origin in the existing admin list/detail; do not present
  system incidents as anonymous user submissions. Keep normal user feedback
  semantics and avoid exposing system incidents to public `mine` endpoints.
- This captures unhandled HTTP exceptions only. Background initialization,
  caught Mongo errors, authentication middleware and other applications need
  their own explicit integration points; avoid promising universal capture.

## Impacted Projects

- Domain and Models: optional feedback origin, internal report writer, and
  possible additive Workshop query index.
- ServerAPI: existing exception boundary and dependency registration.
- BackOffice: feedback triage exclusion, feedback contract/presentation, and
  optional index manifest consumption; no automatic destructive operations.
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
  manifest and sort-definition coverage if a new index is required.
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
  [MongoIndexStartupService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexStartupService.cs),
  [MongoIndexesController.cs](../../MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs),
  [Repository.cs](../../MorWalPizVideo.Domain/Interfaces/Repository.cs) and
  existing Workshop public-account tests: preserve ownership and current
  operational behavior.

## Impact Matrix

| Area | Impact |
|---|---|
| Backend/API | Preserve journal request and generic error responses; record unhandled ServerAPI Mongo request failures best-effort. |
| Frontend/UI | Small admin feedback refinement, not a redesign; no Workshop UI change. |
| Database/Data | Possible additive non-unique index; optional feedback origin; no destructive document operation. |
| Contracts/Models | Additive nullable origin, tolerant of old clients/documents. |
| Authentication/Authorization | Keep existing feedback view/manage permissions; no public incident endpoint or user attribution. |
| Validation | Whitelist diagnostic fields and bound sizes; retain existing feedback submission validation. |
| Cache | No relevant journal or feedback cache changes identified. |
| Configuration/Secrets | No secret values in records; use existing deployment and database configuration. |
| Logging/Telemetry | Safe correlation and explicit write/drop failure; no raw provider response. |
| Background Jobs | Existing AI triage must exclude system records; other job errors are outside the assumed boundary. |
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

1. **Operator evidence gate:** inspect the deployed version, startup logs, audit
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
5. **Privacy and admin module:** exclude system origin from AI triage at
   discovery and processing, expose origin to authorized BackOffice users and
   preserve legacy and public feedback behavior.
6. **Documentation and gates:** update ADRs/runbook and this handoff with
   results. Verify provider behavior and focused tests before rollout.
   Independent post-validation review is warranted for exception/privacy and
   triage boundaries; the owner chooses whether to request it.

Implementation stops at journal index compatibility and assumed ServerAPI
incident reporting. Cross-host or caught-error instrumentation, destructive
repair, a new incident platform, and unrelated cleanup require approval.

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
- Component/contract: list/detail system label, legacy reports, permission
  boundaries, optional origin compatibility and narrow screens.
  Use the installed Impeccable workflow for a refinement of the admin
  **Operate** surface; no `PRODUCT.md` or `DESIGN.md` was found under the
  BackOffice SPA. Follow existing React Bootstrap conventions; capture one
  desktop and one narrow-screen view and check keyboard and screen-reader labels.
- End-to-end: authenticated real journal read after index completion; trigger
  a synthetic Mongo failure in a non-production environment, confirm a
  sanitized authorized admin record and unaffected public/user feedback.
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

1. Should system-generated Mongo incidents appear in the existing feedback
   list as proposed, or in a separate administrator-only incident store/view?
2. Does “all Mongo errors” mean only unexpected ServerAPI request failures, or
   also handled domain conflicts, BackOffice requests/startup, background jobs
   and other services? Including those requires distinct capture boundaries.
3. What is the approved per-process burst limit, and is best-effort Mongo
   storage with telemetry acceptable during a database outage?
4. What do the production audit, startup logs, deployed artifact versions,
   actual index state and provider-level query test show? These decide whether
   the existing index needs application or a new sort-only index is required.
