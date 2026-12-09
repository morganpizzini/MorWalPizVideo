# Workshop feedback and BackOffice improvements: delivery handoff

Status: implemented and locally validated; production deployment and real-host
verification remain separate operational steps.

## Delivered behavior

- BackOffice feedback list rows have quick status actions for managers and
  subtle blue `New` / green `Resolved` backgrounds. Status writes use the
  existing revision-checked API, preserve filters and pagination, and report
  loading, failure and stale-revision conflict states. View-only users do not
  receive mutation controls.
- Travel Reports now load through the shared authenticated admin transport.
  The service validates numeric enum values and the page envelope, and shows
  an explicit load error for HTML, malformed JSON or an invalid payload
  instead of parsing a SPA fallback as a report list.
- Authenticated Workshop users can view their own, unexpired Workshop
  feedback and current statuses in Account Profile. The account-scoped API
  derives identity from the public-account session, paginates results, and
  does not expose diagnostic metadata or administrator identity.
- The shell displays an accessible account notification dot when a report
  revision is unread. A report is acknowledged only after its row is visible
  while the document is visible. The server verifies ownership and revision;
  the shell refreshes the count after confirmed acknowledgement and on focus or
  reconnection. Failed acknowledgement leaves the dot and offers retry. This
  is foreground refresh, not push delivery.
- Workshop's language select overlay is replaced with a styled menu button
  supporting keyboard navigation, selection, Escape and outside dismissal,
  while retaining the existing culture provider and language set.

## Implementation details

`Feedback.SeenRevision` is additive and optional for compatibility with old
Mongo documents. Authenticated Workshop submissions initialize it to revision
1, so a new report is not itself a notification. A higher status revision is
unread until acknowledged. Acknowledgement uses a monotonic update constrained
by the owner, Workshop application, expiry and current revision, so a later
status update remains unread. The new owner/application/creation index is in
the existing Mongo index manifest; post-deploy index execution is non-blocking
to the pipeline and must not be treated as proof the production index exists.
See [ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md).

The user feedback endpoints are:

- `GET /api/v1/feedback/mine?page=1&pageSize=20`
- `GET /api/v1/feedback/mine/unread-summary`
- `POST /api/v1/feedback/mine/seen`

Private GET responses use `no-store`; the service worker continues to bypass
API responses. Existing feedback intake, admin contracts, permissions and
retention behavior are unchanged.

## Changed areas

- Backend: Models, Contracts, Domain repository/service, ServerAPI feedback
  controller, BackOffice Mongo index manifest and focused endpoint/index tests.
- Shared frontend: feedback/travel models, endpoint definitions, transport
  services and service tests.
- BackOffice SPA: feedback index and tests; Travel Reports page and tests.
- Workshop SPA: Account Profile route component/loader/action/tests; shell
  unread indicator/tests; language selector/tests; translations and styles.
- Documentation: global feedback feature and Shooter Workshop architecture.

No persisted migration, new authentication scheme, background worker,
notification provider, or configuration secret was introduced. A real Mongo
deployment must still verify the index and shared store.

## Execution workflow

The implementation was split across independent owners, then integrated against
the shared endpoint and DTO contracts:

1. Feedback API/data owner: additive seen revision, owner-scoped repository
   operations, authenticated ServerAPI endpoints, index manifest and backend
   tests.
2. BackOffice owner: feedback quick-status UI and Travel Reports transport/UI,
   with route and service tests.
3. Language-control owner: accessible Workshop language menu and its focused
   interaction tests.
4. Integration owner: shared client models/services, Workshop profile loader
   and acknowledgement action, shell notification, localization and styles.
5. Qualification: run affected focused suites and type-checked builds, fix the
   router harness regression, then record deployment and visual checks that
   remain environment-dependent.

## Validation performed

- Shared models and services builds passed.
- Focused shared feedback/Travel service tests passed: 12 tests.
- Focused BackOffice feedback/Travel SPA tests passed: 7 tests.
- Workshop LanguageSelector, Account Profile and AppShell tests passed:
  12 tests.
- Workshop type-checked production build passed.
- BackOffice type-checked production build passed.
- The backend test project built successfully and focused feedback endpoint
  and index tests passed: 32 tests. They used mock-backed coverage; no real
  Mongo instance was tested. The build reported existing ImageSharp
  vulnerability advisories and nullable/package warnings outside this change.

The earlier Workshop test run had failures caused by the router test harness
constructing requests across incompatible `AbortSignal` implementations. The
profile tests now isolate the route hooks and deferred-data boundary while
still exercising visible-row acknowledgement. The tests pass without the
previous unhandled AbortSignal errors.

Visual screenshots were not captured because no Chromium browser was available.
The application builds and component tests pass, but desktop/mobile rendered
appearance has not been independently reviewed in a browser.

## Remaining release checks and risks

- Verify deployed ServerAPI and BackOffice reach the intended Mongo collection
  and that the actual owner/application index exists.
- Verify public-account cookie/CSRF behavior from the deployed Workshop origin.
- Verify the admin API base and response path in the deployed BackOffice
  topology; this local delivery does not prove the original production HTML
  fallback is removed.
- Review retention/backup policy, rate limiting and trusted-proxy settings
  before enabling production feedback intake.
- The unread dot refreshes on shell entry, focus, reconnection and successful
  acknowledgement; it is not real-time push.

The unrelated
[`feedback-report-ai-github-handoff.md`](./feedback-report-ai-github-handoff.md)
was already present during this work and was not changed.
