# Feedback diagnostic deduplication and bulk editing

Status: implementation and focused source-level validation completed
2026-12-23. Production-provider index verification remains a release gate.

## Outcome

Prevent repeated ServerAPI Mongo diagnostics for the same identifiable failure
from creating additional feedback records, and let feedback managers change
status or delete selected feedback on the current page. Let all feedback
viewers choose how many records appear per page. Existing duplicates remain
available for deliberate cleanup.

Implemented behavior: an error is identified by diagnostic kind, exception
type and Mongo error code, not request route or trace; a matching live record
suppresses duplicates regardless of status until deleted or expired; bulk
selection is limited to the currently displayed page.

## Current Evidence

- The screenshot shows repeated identical descriptions, not necessarily
  identical exception types or error codes. The description is fixed for all
  ServerAPI Mongo incidents, so it alone cannot establish that the underlying
  errors are identical.
- [ServerApiMongoFeedbackMiddleware](../../MorWalPizVideo.ServerAPI/Services/ServerApiMongoFeedbackMiddleware.cs)
  captures allowlisted exception type, code, HTTP method, route template and
  trace, limits capture to five per minute per process, and rethrows the
  original exception. It does not record stack traces.
- [FeedbackService](../../MorWalPizVideo.Domain/Feedback/FeedbackService.cs)
  generates a fresh request ID for each ServerAPI diagnostic, includes it in
  the diagnostic fingerprint when no attempt ID exists, and always adds a
  record. This explains why the process-local rate limiter does not prevent
  repeated records, including reports minutes apart. Public Workshop feedback
  instead uses request-ID replay protection and a payload fingerprint; that
  mechanism is not cross-request system-incident deduplication.
- [FeedbackRepository](../../MorWalPizVideo.Domain/Interfaces/Repository.cs)
  filters expired items on reads, uses revision-aware status updates, and
  deletes by ID without a revision precondition. The matching
  [mock repository](../../MorWalPizVideo.Domain/Interfaces/MockRepository.cs)
  supports the same interface.
- [BackOffice feedback controller](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs)
  protects reads with feedback view/manage and mutations with feedback manage.
  It exposes single-item status and delete operations, not batch operations.
  [Feedback service client](../../frontend/fe-packages/services/src/feedbackService.ts)
  already exposes both operations. The
  [list](../../frontend/back-office-spa/src/routes/feedback/index/Component.tsx)
  supports filtering, page navigation and individual revision-aware updates;
  [detail](../../frontend/back-office-spa/src/routes/feedback/detail/Component.tsx)
  already confirms permanent deletion.
- The [index manifest](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs)
  has unique request-ID and TTL indexes, supports unique partial definitions,
  and does not have a diagnostic-deduplication index.
  [ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md)
  requires post-deployment initialization and provider verification; its
  automatic initialization is non-blocking.
- [ADR-033](../architecture/adr/ADR-033-feedback-report-ai-github-triage.md)
  and the [diagnostic feature record](workshop-journal-mongo-diagnostics-handoff.md)
  define privacy, 90-day expiry, best-effort capture, and exclusion of system
  feedback from AI/GitHub triage. ADR-034 supersedes BackOffice index-failure
  feedback capture, not ServerAPI request diagnostic capture.

## Implemented Design

### Diagnostic identity and persistence

- The change is restricted to `ServerApiMongo`. Its versioned SHA-256 key is
  derived from a canonical BSON document of kind, bounded exception type and
  nullable numeric Mongo error code, distinguishing absent code from a real
  code. Description, request ID, trace, stack, route, HTTP method, provider
  message and request data are not identity. Different types or codes remain
  distinct; absent codes group more broadly by exception type. Other
  diagnostic kinds keep existing behavior.
- Add an optional diagnostic-deduplication key to feedback storage, scoped
  only to newly created ServerAPI system diagnostics. Leave the existing
  submission fingerprint and public replay behavior unchanged. Add a unique
  partial Mongo index over string-valued keys to the existing index manifest.
  Verify that the actual target provider supports and enforces the exact
  partial unique definition before rollout. Do not silently downgrade to a
  process-local lock or a non-unique lookup.
- The repository operation atomically establishes the first
  live keyed record under concurrent requests and instances, and returns it
  for later duplicates. Handle a duplicate-key race only for this index/key;
  propagate unrelated write failures to the existing sanitized capture-failure
  path. A logically expired keyed document may still exist until TTL cleanup:
  conditionally remove only that expired keyed record and retry creation with
  a bounded race-safe algorithm. Recheck the live winner after contention;
  never return success without an actual live winner. Honor the capture
  cancellation token and do not overwrite a concurrently updated live record.
- A duplicate leaves status, revision, original safe diagnostic details,
  creation/expiry timestamps and reporter fields unchanged. No counter,
  last-seen timestamp, automatic reopening, or retention extension is added.
  After deletion or expiry, the next occurrence can create a new record.
  Keep the existing process-local limiter and two-second best-effort boundary.
  Logging must distinguish new capture from suppression without logging unsafe
  provider data or falsely claiming that a new report was stored.
- Historical unkeyed records are neither migrated nor deduplicated. A first
  new keyed incident can therefore coexist with older duplicates until an
  operator removes them. Do not silently delete, merge, or rewrite history.

### Bulk operations

- The existing BackOffice table is refined, not redesigned. Managers have a
  checkbox per visible row, select-all for the current page with an
  indeterminate state, selected count, status selector, apply button, and
  permanent-delete button with count-specific confirmation. Keep existing
  per-row editing and detail behavior. View-only users get no selection or
  mutation controls.
- An accessible page-size selector lets all viewers choose 10, 20 and 50
  items per page; default to the existing 20. Store the choice in the existing
  `pageSize` query parameter, reset to page one when it changes, and preserve
  active status/application filters. Preserve the chosen size when navigating
  pages or changing filters. Selection is cleared on page-size change; no
  separate persistence or backend limit change is needed.
- Bulk controls reuse existing single-item endpoints and typed client functions; no batch API
  or new shared contract is necessary. Limit work to the selected visible
  rows, at most the loader's 50-item page limit. Execute serially to bound
  request pressure, prevent concurrent operations and filter/navigation changes
  while running, and provide progress and accessible status/error feedback.
- Send each selected item's loaded revision for status changes. Treat an
  already-selected target status as unchanged, not an update. Surface per-item
  success, conflict, missing and error outcomes; never imply an all-or-nothing
  transaction. Do not automatically retry failed or ambiguous deletes. On
  409 or unknown network outcome, reload current data before allowing an
  explicit new selection/retry; deletion remains the existing non-revisioned
  operation. Always refresh the list and total after completion, preserve
  filters, clear stale selection, and navigate to the preceding valid page if
  deletion leaves a non-first page beyond the new last page.
- `impeccable` implementation lens: Operate mode, existing Bootstrap admin
  refinement; the narrow `harden` workflow was applied during implementation.
  No BackOffice-specific PRODUCT.md or DESIGN.md was found in the repository
  search; use the current component and screenshot as visual authority rather
  than inventing a design system. Verify desktop and narrow viewport captures,
  keyboard and screen-reader labels, mixed selection, confirmation, progress,
  errors, and empty states.

## Impacted Projects

- **Models / Domain:** optional stored identity; race-safe repository and mock
  behavior; diagnostic capture result and logging.
- **ServerAPI:** consume the result correctly while preserving exception,
  timeout, limiter and sanitized logging behavior.
- **BackOffice:** Mongo manifest and post-deploy index validation. Existing
  feedback endpoint and permissions remain unchanged.
- **BackOffice SPA:** current-page selection and bulk controls, plus a
  page-size selector for all authorized viewers.
- **BackOffice.Tests and SPA tests:** focused behavioral, concurrency,
  security, and UI regressions.
- **Shared frontend services/models, Contracts, Workshop and other consumers:**
  verify only; reuse existing interfaces without changing public contracts.
- **Deployment:** verify index before the new ServerAPI artifact can rely on
  its uniqueness; the non-blocking initializer alone is not a release gate.
  No other application or standalone tool is in scope.

## Impacted Files

### Modify

- [Feedback.cs](../../MorWalPizVideo.Models/Models/Feedback.cs): optional
  persisted deduplication key, absent for legacy and user records.
- [FeedbackService.cs](../../MorWalPizVideo.Domain/Feedback/FeedbackService.cs):
  ServerAPI diagnostic identity, repository operation and capture outcome.
- [IRepository.cs](../../MorWalPizVideo.Domain/Interfaces/IRepository.cs),
  [Repository.cs](../../MorWalPizVideo.Domain/Interfaces/Repository.cs), and
  [MockRepository.cs](../../MorWalPizVideo.Domain/Interfaces/MockRepository.cs):
  race-safe keyed creation, expiry handling and mock parity.
- [ServerApiMongoFeedbackMiddleware.cs](../../MorWalPizVideo.ServerAPI/Services/ServerApiMongoFeedbackMiddleware.cs):
  accurate new-versus-suppressed logging; retain original error behavior.
- [MongoIndexOperationsService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs):
  include the partial unique diagnostic key in the executable manifest.
- [ServerApiMongoFeedbackMiddlewareTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/ServerApiMongoFeedbackMiddlewareTests.cs)
  and [FeedbackEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/FeedbackEndpointTests.cs):
  diagnostic, isolation and behavior regressions. Extend the existing Mongo
  index manifest/operations tests identified during implementation.
- [Component.tsx](../../frontend/back-office-spa/src/routes/feedback/index/Component.tsx)
  and [Component.test.tsx](../../frontend/back-office-spa/src/routes/feedback/index/Component.test.tsx):
  page-size choice, bulk selection, partial results, refresh and permission
  behavior.

### Add

- A focused provider-backed concurrency test in the existing BackOffice test
  project if its current provider-test fixture supports the required disposable
  Mongo-compatible target; otherwise record and execute the equivalent
  controlled-environment acceptance check before release.

### Generated/Migration

- No generated migration or automated data backfill. The additive unique
  partial index is applied through the existing manifest and initializer.

### Documentation

- Update this handoff after implementation with actual decisions, files,
  validation results and residual risks.
- Update [ADR-033](../architecture/adr/ADR-033-feedback-report-ai-github-triage.md)
  and the [diagnostic feature record](workshop-journal-mongo-diagnostics-handoff.md)
  with identity, retention, privacy, historical data and rollout behavior.

### Verify Only

- [FeedbackController.cs](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs),
  [FeedbackContracts.cs](../../MorWalPiz.Contracts/Contracts/FeedbackContracts.cs),
  [feedbackService.ts](../../frontend/fe-packages/services/src/feedbackService.ts),
  [feedback.ts](../../frontend/fe-packages/models/src/feedback.ts), list
  [loader](../../frontend/back-office-spa/src/routes/feedback/index/loader.ts),
  [detail action](../../frontend/back-office-spa/src/routes/feedback/detail/action.ts),
  and deployment workflow/index initialization paths.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Internal system capture changes; existing administrative and public endpoints unchanged. |
| Frontend/UI | Page-size selector for all viewers; current-page, manager-only bulk controls; existing individual operations retained. |
| Database/Data | Optional key and unique partial index; old duplicates retained; 90-day expiry unchanged. |
| Contracts/Models | Persistence model additive; no HTTP or TypeScript contract change planned. |
| Authentication/Authorization | Existing feedback manage gates every mutation; view-only remains read-only. |
| Validation | Whitelisted diagnostic identity; selection bounded by page size; existing revision/status validation retained. |
| Cache | Feedback responses are no-store; no cache invalidation change identified. |
| Configuration/Secrets | No new secret or configuration intended. |
| Logging/Telemetry | Distinguish suppression from new storage; no provider messages, stack traces or request values. |
| Background Jobs | No new job; system diagnostics remain excluded from existing AI/GitHub triage. |
| Deployment/Operations | Add and verify index before ServerAPI rollout; non-blocking post-deploy initialization requires an explicit gate. |
| Backward Compatibility | Old documents remain readable; historical duplicates persist; old writers can still add unkeyed diagnostics during rollout or rollback. |

## Reuse Opportunities

Reuse `FeedbackService`, the existing Mongo and mock repositories, index
manifest/initializer, sanitized middleware, feedback permissions, single-item
API clients, status revisions, confirmation pattern, React Bootstrap controls,
existing component tests and backend fixtures. Do not duplicate the public
request-ID fingerprint or introduce a new queue, batch API, or global store.

## Risks

| Rank | Cause and affected surface | Mitigation and verification signal |
| --- | --- | --- |
| High | Target Mongo-compatible provider may reject or not enforce partial unique indexes; concurrent servers could create duplicates. | Gate release on actual index audit and disposable-provider concurrent-write proof; do not rely on mock-only tests. |
| High | Same type and missing/same code may represent different failures; resolved incidents may recur without a new alert. | Explicit key and lifecycle assumptions for owner review; verify separate type/code cases and no status reset. |
| Medium | Existing records have no key and old ServerAPI instances still write unkeyed records. | No destructive backfill; disclose transition and use bulk cleanup; verify mixed-version behavior and rollout completion. |
| Medium | TTL cleanup is asynchronous and races with new capture. | Conditional expiry deletion plus bounded duplicate-race retry; prove expired and simultaneous insert cases on provider. |
| Medium | Bulk changes partially succeed, revisions conflict, or a delete succeeds despite a lost response. | Per-item outcomes, no automatic retry, explicit reload, bounded serial requests and focused partial-failure tests. |
| Medium | Same Mongo failure prevents storing its own diagnostic. | Preserve timeout, original exception and sanitized failure log; verify simulated storage failure. |
| Low | Diagnostic or user content leaks into external triage or logs. | Preserve allowlisted capture and system exclusion; test triage and public inbox isolation. |

## Technical Debt

- The fixed description hides error-type differences in the list. Defer any
  display redesign; inspect detail before treating old rows as duplicates.
- Existing diagnostic data lacks a stable key and historical occurrence count.
  Do not backfill or infer equivalence automatically.
- Existing delete is not revision-protected and detail controls have their own
  behavior. Bulk editing reuses current server authorization and deletion
  semantics; stronger delete concurrency is outside this request.
- Best-effort feedback depends on the failing Mongo store; an independent
  incident sink is outside scope.

## Implementation And Rollout

1. **Implemented:** additive persistence key, Mongo/mock repository behavior,
   partial unique manifest entry, sanitized capture outcome logging and
   current-page bulk controls with URL-backed page sizing.
2. **Verified locally:** focused backend, SPA component/loader tests, SPA
   typecheck and production bundle; evidence is recorded below.
3. **Release gate:** deploy the BackOffice manifest and verify the exact unique
   partial index on the target Mongo-compatible provider before deploying the
   dependent ServerAPI artifact. The existing GitHub initializer is
   non-blocking, so its result must be explicitly checked. If provider
   enforcement or cross-instance behavior fails, stop rollout.
4. **After release:** monitor sanitized logs and validate with synthetic
   diagnostics. Historical automated merging, recurrence counters and broader
   incident management remain out of scope.

An independent post-validation review is warranted because the change combines
database uniqueness, deployment ordering, and destructive multi-item actions;
the owner decides whether to request it.

## Testing Strategy

- **Unit/behavior:** tests cover repeat calls with different traces/routes,
  distinct exception types/codes, concurrent mock writes, logical expiry,
  status preservation, and index-manifest shape. The test repository serializes
  access in process and does not prove database atomicity.
- **Integration/provider:** parallel writers on separate instances converge to
  one live keyed record; verify partial unique enforcement, absence/null legacy
  documents, TTL delay, duplicate-key handling, cancellation, unrelated write
  failure, and index audit on a disposable instance of the production provider.
  Mocks alone cannot establish provider atomicity.
- **Security/privacy:** permissions for view-only and manage; diagnostics
  excluded from public inbox and AI/GitHub triage; no stack, provider message,
  query values or credentials in persisted details/logs.
- **Component:** individual and page select-all/indeterminate; single/multiple
  status and delete; confirmation cancel; already-target status; progress;
  permission gating; partial failure, 409 and ambiguous delete; no blind
  retry; page-size selection at 10, 20 and 50, default size, page reset,
  selection clearing and filter/size preservation; page correction and
  refresh after mutations.
- **Contract/migration:** existing user replay and reporter unread/revision
  behavior remain unchanged; old documents deserialize and remain editable;
  existing endpoint and shared client tests pass.
- **End-to-end/visual:** with synthetic data, exercise manager and view-only
  flows on desktop and narrow screens, keyboard selection and confirmation,
  and inspect post-operation list totals and empty states.

## Migration And Rollback

No automatic data migration or bulk history deletion. BackOffice manifest
deployment precedes index initialization and explicit audit on the target
provider; deploy ServerAPI only after verification, then deploy the SPA.
Existing clients continue to use existing endpoints. During rolling
ServerAPI deployment, old instances can still write unkeyed records; after
rollout, inspect synthetic outcomes and sanitized logs. Operators may
selectively remove old duplicates with the new UI.

Rollback the SPA independently. Rolling back ServerAPI restores duplicate
writes and leaves the additive field/index in place; do not drop the index or
rewrite data automatically. If provider/index validation fails, do not release
the new dependent ServerAPI code. An already deleted feedback record cannot be
restored through the UI; recovery requires the existing backup/retention
process. No auth, public contract, configuration, cache or SQLite migration
is needed.

## Validation Performed

- `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run src/routes/feedback/index/Component.test.tsx src/routes/feedback/index/index.test.ts` — passed, 12 tests.
- `yarn --cwd frontend workspace back-office-spa build` — passed (TypeScript build and Vite production bundle; existing chunk-size warning remains).
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~ServerApiMongoFeedbackMiddlewareTests|FullyQualifiedName~MongoIndexOperationsTests|FullyQualifiedName~FeedbackEndpointTests"` — passed, 59 tests. Existing dependency advisory and package-pruning warnings were reported by the preceding build.
- Desktop/mobile browser captures and live-provider index/concurrency verification were not performed. The latter is required before rollout; targeted component tests and mock repositories are not provider proof.

## Remaining Decisions

- The current UI intentionally limits bulk selection to the current page.
  Cross-page selection would need separate approval and API design.
- Null Mongo error codes deliberately group by exception type for 90 days,
  including after a status is set to Resolved or Dismissed. Reopening or
  recurrence counting would change the agreed lifecycle and is not implemented.
