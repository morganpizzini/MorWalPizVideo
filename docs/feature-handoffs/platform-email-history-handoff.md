# Platform email history handoff

Status: implemented locally; rollout verification remains open. This is the
implementation boundary for platform-wide email history and its unrecorded
test-send utility, not a general email management or delivery redesign.

## Outcome

Track emails sent by the platform on a best-effort basis, their contents and useful delivery
information, and show them in **Platform > Email history** in the BackOffice
SPA. All SPA requests for this feature go through BackOffice API, never
ServerAPI or MongoDB directly.
The history page also provides a test-send modal that uses BackOffice's
configured SMTP service and deliberately does not create an email-history
record. Provider and request errors are returned to the modal.

The user approved 90-day retention and readable message content with security-sensitive
links removed. The archive is not a byte-for-byte copy. The user rejected
fail-closed pre-send recording: attempt email delivery first, then write the
result to the database without blocking email on a history-write failure.
All management SPA requests go through the BackOffice API.

## Current Evidence

- [AccountMailDelivery](../../MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs)
  sends password-reset and account-confirmation email in ServerAPI through
  `IAccountMailSender`. Its bounded in-memory queue is best-effort; tokens
  appear in links and must not be persisted in an archive. Unknown accounts
  produce no email. SMTP acceptance does not prove mailbox delivery.
- [NewsletterEmailService](../../MorWalPizVideo.Domain/NewsletterEmailService.cs)
  is a different SMTP interface and adapter composed by both
  [ServerAPI](../../MorWalPizVideo.ServerAPI/Program.cs) and
  [BackOffice](../../MorWalPizVideo.BackOffice/Program.cs).
  [NewsletterService](../../MorWalPizVideo.Domain/NewsletterService.cs)
  sends newsletter subscription confirmations with a token;
  [NewsletterDispatchService](../../MorWalPizVideo.BackOffice/Services/NewsletterDispatchService.cs)
  sends scheduled/batched newsletters with per-recipient unsubscribe links,
  leases, existing state and retry behavior.
  [CustomFormResponseEmailJob](../../MorWalPizVideo.BackOffice/Jobs/CustomFormResponseEmailJob.cs)
  uses the same interface for acknowledgements containing submitted answers.
  These are the current source-identified email sending paths, not a claim about
  external services or manually sent mail.
- SMTP failure, cancellation, process death, or a failed post-send database
  update can make the delivery outcome uncertain. Newsletter's SMTP adapter
  sets a message ID but does not establish provider deduplication; its mock does
  deduplicate. Do not equate retries or a message ID with exactly-once delivery.
- Both hosts register `IMongoDatabase` via `MorWalPizDatabase` in their
  composition roots. This supports a shared journal only if deployed settings
  actually point to the same database; production configuration has not been
  verified. Host-specific mock scenarios are not automatically a shared store.
- The [Platform menu](../../frontend/back-office-spa/src/layouts/adminMenu.ts)
  contains Feedback. [Route permission mapping](../../frontend/back-office-spa/src/authorization/permissions.ts),
  [route manifest](../../frontend/back-office-spa/src/router/routes/lazy-index.ts)
  and server-side `[AllowUser]`, as in
  [FeedbackController](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs),
  are distinct gates. The shared
  [feedback service](../../frontend/fe-packages/services/src/feedbackService.ts)
  uses the admin transport.
- [Mongo index operations](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs)
  centrally declares feedback indexes including TTL; index startup is
  non-blocking. [ADR-031](../architecture/adr/ADR-031-public-account-mail-confirmation.md)
  retains best-effort account-mail delivery and forbids token exposure.
  [ADR-011](../architecture/adr/ADR-011-email-boundary.md) describes the
  provider-neutral direction. Source governs where older ADR text differs.

## Proposed Design

### Boundaries and flow

Add a Domain-owned email-history writer and Mongo/mock repository, shared by
the current SMTP paths; BackOffice owns the read-only management API and SPA.
ServerAPI continues sending account and subscription-confirmation email itself;
it writes the shared journal directly using its existing database connection.
No API-to-API project reference or public journal endpoint is introduced.
The phrase “all requests through BackOffice API” is interpreted as all
**management UI** requests, not rerouting public SMTP sends through BackOffice.

Instrument all five present purposes: account reset, account confirmation,
newsletter subscription confirmation, newsletter campaign, and form-response
acknowledgement (five categories, four owning workflows). Capture at the actual
send boundary, not just HTTP queue admission. Mock and real sender composition
must pass through the same instrumentation without recording twice. Refactor
message construction only enough to ensure the actual sent message and its
safe archive representation derive from the same structured inputs. Propagate
explicit purpose and relevant correlation metadata from callers; do not infer
purpose solely from subject or parse ad hoc idempotency-key strings.

When a history write succeeds, use one record per actual SMTP attempt, with a
unique random attempt ID and separate stable logical/correlation identifiers
where available. Distinguish:

1. `AcceptedByProvider`: provider returned success; this is **not delivered**.
2. `Failed`: an explicitly observed provider failure before acceptance.
3. `Unknown`: a timeout or other ambiguous provider result. Never label an
   ambiguous outcome as failed or as delivered.

Write the safe result only after the provider call has returned or thrown. Try
to record observed failures and ambiguous outcomes as well as successes, but
never persist a history record before attempting SMTP. Use a short independent
timeout for the best-effort write, including when provider cancellation has
already occurred, so the caller is not held indefinitely by journal storage.
If the write fails or times out, emit a sanitized failure log and preserve the
original sender result, exception, cancellation and retry behavior; never
retry SMTP because history could not be saved. A process interruption or
history-write failure can leave an attempt entirely absent from history; the
UI must not imply the journal is complete. This does not create exactly-once
sending, automatic retries, reconciliation-based resends, or an outbox.

Capture sender, recipient, subject, body content and format, purpose, source
host, created/attempt/completed UTC timestamps, status, safe failure category,
and optional existing channel/workflow/provider message identifiers. Separate
list summary from detail; keep recipients and content out of ordinary logs.
Limit each stored document to 1 MiB including metadata, with a 768 KiB UTF-8
body limit and an explicit `contentTruncated` flag if necessary; truncate only
the already-redacted archival representation at a valid character boundary,
never the outbound email, and never silently claim a truncated record is
complete. Bound all metadata and validate BSON size before insertion; if the
record cannot fit, report the failed history write explicitly without changing
the delivery result. Do not put SMTP credentials, raw provider
exception text, session values or bearer tokens in storage or responses.

### Credential redaction and safe display

- For account mail, generate the outbound actual body and the safe archival
  body from the same template, substituting a fixed non-secret placeholder for
  the entire reset/confirmation URL **before persistence**.
- For newsletter subscription and campaign mail, do the same for confirmation
  and unsubscribe URLs, including query strings and HTML-encoded variants.
  Never depend on a regex applied after an arbitrary full body has already
  been persisted. Typed/structured construction must carry the safe variant
  separately from the SMTP payload and cover all current call sites.
- Form-response text can contain sensitive personal data. Store it only under
  the explicit retention/access decision; render as inert text. Newsletter HTML
  and all other body content must be rendered as text, not live HTML, and links
  must not be clickable. This prevents scripts, remote images and tracking.
  Mark redactions and truncations visibly; do not promise an exact copy.
- Only a dedicated global `emails.history.view` permission and the existing
  `backoffice.manageall` override may read this cross-channel history. Do not
  grant it implicitly to `backoffice.access`, channel owners, newsletter users,
  or general feedback readers. The permission applies to both list and detail;
  audit list access with actor and timestamp, and detail access with actor,
  attempt ID and timestamp, without message content or filter values.
  No delete, resend, edit, export or mutation UI/API in this scope.

### Read API and UI

BackOffice adds no-store authenticated `GET api/v1/platform/emails` and
`GET api/v1/platform/emails/{id}` endpoints with explicit permission checks.
Use bounded validated pagination (default 20, maximum 50), newest first with a
stable ID tie-break, and optional status, purpose and UTC date filters.
Return 400 on invalid filters and 404 for absent IDs. Include safe content only
in detail. No recipient search or arbitrary body search in this slice.

The SPA uses existing admin transport, typed shared models and route loaders.
Add a Platform menu item, list with status/purpose/date filters, pagination,
and a detail page showing safe recipient, subject, body, status, timestamps,
correlation and safe failure category. Treat loading, empty, unavailable,
permission denied, truncated/redacted and unknown outcomes explicitly.

## Impacted Projects

- **Models, Domain, Contracts:** journal model/repository/service and shared DTOs.
- **ServerAPI:** instrument account and subscription-confirmation send paths;
  shared journal DI and mock parity.
- **BackOffice:** instrument newsletter and form sends, expose authorized
  history, configure shared journal and index operations.
- **BackOffice SPA, shared frontend models/services:** platform navigation,
  protected list/detail, contracts and admin transport.
- **BackOffice.Tests and frontend tests:** sender, persistence, security and UI
  verification. No change to Workshop/public/Freezer UI, shop, ShortLinks,
  Windows apps, or AppHost is planned.
- **MongoDB and deployment:** additive journal collection and indexes; both
  hosts need verified access to the same database and coordinated rollout.

## Impacted Files

### Modify

- [DbCollections.cs](../../MorWalPizVideo.Models/Constraints/DbCollections.cs):
  add the collection constant.
- [AuthorizationKeys.cs](../../MorWalPizVideo.Models/Constraints/AuthorizationKeys.cs):
  standalone history-view permission and existing permission-catalog discovery.
- [IRepository.cs](../../MorWalPizVideo.Domain/Interfaces/IRepository.cs),
  [Repository.cs](../../MorWalPizVideo.Domain/Interfaces/Repository.cs),
  [MockRepository.cs](../../MorWalPizVideo.Domain/Interfaces/MockRepository.cs),
  and [BaseScenario.cs](../../MorWalPizVideo.Domain/Scenarios/BaseScenario.cs):
  journal contract, Mongo/mock behavior and isolated seeds, if following their
  current established location remains appropriate.
- [NewsletterEmailService.cs](../../MorWalPizVideo.Domain/NewsletterEmailService.cs),
  [NewsletterService.cs](../../MorWalPizVideo.Domain/NewsletterService.cs),
  [NewsletterDispatchService.cs](../../MorWalPizVideo.BackOffice/Services/NewsletterDispatchService.cs),
  [CustomFormResponseEmailJob.cs](../../MorWalPizVideo.BackOffice/Jobs/CustomFormResponseEmailJob.cs),
  [AccountMailDelivery.cs](../../MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs):
  typed purpose/correlation, safe content and one journaled attempt per actual
  SMTP call while preserving provider and owner behavior.
- [BackOffice Program.cs](../../MorWalPizVideo.BackOffice/Program.cs) and
  [ServerAPI Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs): register
  repository/writer in Mongo and mock branches without scoped/singleton lifetime
  mismatches. [MongoIndexOperationsService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs)
  owns documented index definitions.
- [adminMenu.ts](../../frontend/back-office-spa/src/layouts/adminMenu.ts),
  [permissions.ts](../../frontend/back-office-spa/src/authorization/permissions.ts),
  [lazy-index.ts](../../frontend/back-office-spa/src/router/routes/lazy-index.ts):
  Platform item, route visibility and protected list/detail routes.
- [frontend model exports](../../frontend/fe-packages/models/src/index.ts),
  [service endpoints](../../frontend/fe-packages/services/src/endpoints.ts)
  and [service exports](../../frontend/fe-packages/services/src/index.ts):
  typed list/detail and BackOffice-only admin client.
- Existing focused test files for account mail, newsletter delivery, custom
  forms, navigation and permissions; add focused cases without weakening
  existing coverage.

### Add

- Domain journal model, safe-message/attempt service and contracts in their
  owning Models, Domain and Contracts project directories.
- BackOffice platform email-history controller and shared frontend model/service.
- BackOffice SPA route-local list/detail modules under
  [routes/](../../frontend/back-office-spa/src/routes), with focused tests.
- Focused backend integration and Mongo tests in
  [Features/](../../MorWalPizVideo.BackOffice.Tests/Features).

### Generated/Migration

No generated code or data backfill. Create TTL and query indexes through the
existing manifest and operator/index verification path. TTL removes documents
asynchronously; queries must also enforce expiration at read time.

### Documentation

Update [backend](../architecture/backend.md),
[security](../architecture/security.md),
[frontend](../architecture/frontend.md),
[deployment](../architecture/deployment.md),
[Mongo operations](../architecture/mongo-operations.md), an ADR as appropriate,
and this handoff after
actual implementation and verification. Include privacy/retention operations.

### Verify Only

[ADR-031](../architecture/adr/ADR-031-public-account-mail-confirmation.md),
[ADR-011](../architecture/adr/ADR-011-email-boundary.md),
[FeedbackController](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs),
[feedback UI](../../frontend/back-office-spa/src/routes/feedback),
[newsletter tests](../../MorWalPizVideo.BackOffice.Tests/Features/NewsletterDeliveryTests.cs),
[form tests](../../MorWalPizVideo.BackOffice.Tests/Features/CustomFormResponseProcessingTests.cs)
and current host composition are reference points. Verify actual database
configuration and service permissions at deployment without recording secrets.

## Impact Matrix

| Area | Impact |
|---|---|
| Backend/API | BackOffice-only read endpoints; ServerAPI and BackOffice journal their own sends. |
| Frontend/UI | Protected Platform list/detail using shared admin transport. |
| Database/Data | New additive Mongo collection, bounded records, query and TTL indexes; 90-day retention includes personal/form content. |
| Contracts/Models | Safe journal DTOs and shared TS types; no public endpoint or raw token. |
| Authentication/Authorization | Dedicated global history permission and existing admin override; audit reads. |
| Validation | Closed filters, bounded paging/body, timestamp range, ID and safe content representation. |
| Cache | No-store; no output-cache tags or cross-API invalidation. |
| Configuration/Secrets | Apply 90-day retention; no SMTP credentials or token-bearing URLs persisted. |
| Logging/Telemetry | Safe attempt IDs, statuses and failure categories; no recipients, bodies or provider exception text. |
| Background Jobs | Existing newsletter/form jobs retain ownership, lease and retry behavior; no new resend worker. |
| Deployment/Operations | Same Mongo database verified across hosts; verify index readiness, permissions and privacy policy before rollout. |
| Backward Compatibility | Prospective, best-effort history only; old clients and mail availability remain unaffected by history-write failures. |

## Reuse Opportunities

Reuse the existing email sender seams, newsletter dispatch and form-job
lifecycles, account worker scopes, Mongo repository/index infrastructure,
BackOffice no-store controller/permission conventions, feedback list/detail
loaders, admin API client, navigation, test factories and mock scenario pattern.
Do not introduce a second provider, generic mail scheduler or independent auth.

## Risks

| Rank | Risk / surface | Mitigation and verification signal |
|---|---|---|
| High | Active token disclosure through stored email, API, logs or HTML. | Generate redacted variants before persistence; inert rendering; test raw/encoded token absence in DB, API, logs and UI for every purpose. |
| High | Form responses/recipients contain personal or sensitive data. | Explicit permission and approved retention, encrypted-at-rest/access-controlled Mongo, audited reads; negative auth tests and operational privacy review. |
| High | Journal outage or process interruption leaves sends absent from history. | Surface sanitized write failures; document incomplete history and verify delivery is unaffected. |
| High | SMTP result is ambiguous; retries can duplicate delivery. | Record unknown when possible, preserve sender return/error semantics, never retry from journal; simulate interruption and post-send failure. |
| Medium | Hosts point at different databases or retention indexes do not exist. | Verify actual deployment settings, permissions and index state before traffic; cross-host integration test and rollout check. |
| Medium | SMTP acceptance mistaken for final delivery. | Label exactly as provider acceptance; no unsupported delivery/bounce status. |
| Medium | Historical emails cannot be fully reconstructed or large bodies exceed storage cap. | Explicit prospective start and truncation metadata; boundary tests and UI disclosure. |
| Medium | HTML display triggers XSS or tracking. | Render inert text only; test malicious HTML and remote-resource payloads. |

## Technical Debt

- Newsletter and form send paths use a newsletter-specific interface for
  multiple purposes. Adapt only the shared seam needed for journal metadata;
  defer unrelated mail framework consolidation.
- Existing newsletter and form error handling may persist provider exception
  messages. Audit newly touched error paths for leaked secrets and correct any
  directly exposed issue; unrelated logging modernization remains separate.
- Existing account queue is volatile and newsletter SMTP does not guarantee
  deduplication. Journal does not solve either; durable delivery is separate.
- Existing nonblocking index startup cannot itself prove TTL readiness; verify
  indexes operationally before enabling history.

## Implementation Roadmap

1. **Approved decisions:** 90-day retention, redacted content, post-send
   best-effort recording and BackOffice-only management requests. Confirm the
   shared database and privacy impact before rollout.
2. **Model/persistence:** add bounded safe journal and attempt state, Mongo/mock
   implementations, TTL/query indexes and authorization key. Verify expiration,
   filters, stable ordering, concurrency and two-host database visibility.
3. **Send instrumentation:** carry purpose/context and safe bodies through
   all five email categories in both hosts. Attempt one post-send history
   write per SMTP call; preserve existing sender, job retry, CSRF, account and
   mock semantics. Prove ambiguous timeout and post-send history-write failure
   behavior without changing SMTP outcomes.
4. **BackOffice API:** no-store list/detail, dedicated permission, safe audit
   logging, validation and safe DTO projections; gate denial and redaction.
5. **SPA:** protected Platform list/detail with admin service, accessible
   filters, error/empty states, inert detail and truthful status labels.
6. **Delivery:** update docs/ADR, validate scoped tests and actual SMTP in a
   controlled environment; coordinate Mongo/index and host rollout. Stop at
   read-only history; further management capabilities need separate approval.

Independent security-aware post-validation review is warranted because the
change stores cross-channel personal data and surrounds authentication-token
email delivery. The user decides whether to request that review.

## Testing Strategy

- **Unit:** each purpose builds the same outbound and redacted content;
  encoded tokens absent; size boundary and truncation; deterministic status
  classification; expiry; invalid date/status/pagination.
- **Backend integration:** in `MorWalPizVideo.BackOffice.Tests`, exercise every
  send path, real/mock DI, one record per provider attempt when persistence
  succeeds, retries, failures, cancellation, post-send history-write failures
  and timeouts, unchanged account
  enumeration/CSRF behavior, newsletter lease/idempotency and form results.
- **Mongo:** disposable shared database test for independent ServerAPI writer
  and BackOffice reader, concurrent writes, ordering, TTL/index definition and
  query-enforced expiry; mock equivalence. No production data.
- **Security/contract:** unauthenticated/unauthorized forbidden, dedicated
  permission and global override allowed, no channel-only access, audit read
  actor, no-store, no raw credentials/tokens in records, API and logs; malicious
  HTML remains inert. Test accepted versus unknown versus failed statuses.
- **Frontend:** services use admin client only; menu/route guards, loader
  filters/pagination, list/detail, error/empty, unknown/redacted/truncated
  states and no active links or remote-resource execution.
- **End-to-end:** controlled SMTP test with the real two hosts and an isolated
  database, then a BackOffice browser verification of each category. Confirm
  output matches the safe archived representation, not a live secret.
- **Impeccable implementation lens:** Operate, a refinement of the existing
  BackOffice shell, not a redesign. No BackOffice `PRODUCT.md`/`DESIGN.md` was
  found; existing Feedback screens and admin layout are visual authority.
  Apply `harden` during implementation and capture desktop/mobile list/detail,
  keyboard/focus, pagination, empty/error and long-content states.

## Migration And Rollback

No historical backfill or schema rewrite is planned; no reliable complete
source for old SMTP bodies exists. Before enabling instrumentation, confirm the
same target database, provision/verify query and expiry indexes, and establish
approved retention and read authorization. Roll out the additive reader and
writer contracts with compatible defaults; keep UI deployment behind ready
API/permissions. During a mixed host-version window older senders cannot
produce history; declare this gap and drain/redeploy all sending instances
before claiming complete prospective coverage.

Rolling back UI/API leaves records readable only by authorized database
operators; do not delete data without explicit retention authority. Rolling
back instrumentation permits untracked future sends: declare the gap and
require operator approval. Interrupted attempts can be absent; never replay
solely from history. Preserve
existing account confirmation and newsletter/form state on rollback. TTL is
asynchronous and cannot restore expired records; backups follow the approved
privacy retention policy.

## Remaining Operational Questions

- Confirm deployed hosts share the intended database and can access it.
- Confirm any additional legal deletion requirements for form-response content
  and backups beyond the agreed 90-day history retention.

## Implementation and validation

- Models and Domain own bounded, redacted post-send attempt records, Mongo/mock
  repositories, expiration filtering and sender-result preservation.
- ServerAPI instruments account and newsletter confirmation; BackOffice
  instruments newsletter campaigns and form acknowledgements. Existing retry
  behavior remains; touched job error details are sanitized.
- BackOffice owns the permission-gated no-store API, audited reads and index
  manifest. Shared frontend models/services and the protected SPA list/detail
  consume that API; archived content renders as text.
- `POST /api/v1/platform/emails/test` sends user-entered recipient, subject and
  plain-text content through the configured BackOffice email service. It
  bypasses `EmailHistoryService`, bounds and validates fields, escapes content
  before HTML transport, and returns SMTP rejection details without storing
  the test message.
- BackOffice and ServerAPI share the Domain `IEmailSender`, its MailKit transport
  and `AddEmailDelivery` configuration binding. Both select `PublicAccount:Mail:Smtp`
  when that section exists, sharing Workshop's Key Vault settings for test,
  account, newsletter and form emails. TLS-enabled port 465 uses implicit TLS.
  If absent, the legacy `Newsletter:Smtp` section remains supported; partial
  shared settings are not combined with legacy credentials. Both host identities must
  have access to the shared configuration provider and complete SMTP settings.
  Release build of `MorWalPizVideo.BackOffice.Tests` passed with existing package
  warnings; the `FullyQualifiedName~EmailHistory` test filter passed 10 tests
  and skipped one Mongo test. This validates configuration binding with test
  values, not deployed Key Vault access or actual SMTP delivery.
- Shared-sender follow-up: focused transport/history/account/newsletter/form
  validation passed 41 tests with two Mongo tests skipped, after a successful
  Release build. TLS handshakes were tested against isolated loopback fixtures;
  no real SMTP or deployed Key Vault access was attempted. See the
  [shared email implementation record](aruba-smtps-handoff.md).
- The email-history route exposes a modal backed by its router action and the
  shared admin service transport. The form shows pending, provider-accepted,
  validation and send-error states; acceptance is not described as delivery.
- Focused backend and frontend tests cover authorization, redaction, expiry,
  failure preservation, navigation and inert rendering. Mongo integration was
  attempted with a disposable Mongo 8 container, but the .NET test host could
  not connect; cross-host Mongo behavior and indexes remain unverified.
- Validation: Release build of `MorWalPizVideo.BackOffice.Tests` passed;
  focused email, newsletter, form and account test filter passed 16 tests.
  BackOffice navigation/guard/email-history Vitest selectors passed, including
  shared models/services builds; BackOffice `tsc -b` passed. The isolated Mongo
  test failed with a connection timeout despite a successful container ping and
  was not counted as passed. Broad suites, lint and format checks are deferred
  to the downstream automatic validation procedure.
- Follow-up validation for the test-send request contract: the endpoint test
  exposed MVC rejecting validation metadata placed on positional-record
  properties. The request contract now uses explicitly annotated init-only
  properties; the focused endpoint test passed, and the complete
  `FullyQualifiedName~EmailHistory` filter passed 7 tests with the Mongo test
  skipped.
- Controlled real SMTP, deployed database/index/privacy verification and
  desktop/mobile browser capture are still required before rollout. See
  [ADR-032](../architecture/adr/ADR-032-platform-email-history.md).
