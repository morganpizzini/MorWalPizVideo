# Public-account bulk lifecycle handoff

**Status:** Implemented locally; production activation and data erasure remain
unverified. BackOffice supports independently authorized disable and immediate
delete; public-site and Workshop profiles support recoverable self-deletion.
No production data was changed.

## Outcome

Add feedback-style, page-scoped selection to the BackOffice public-account
directory. An authorized administrator can independently disable selected
accounts or permanently remove them; disabling is not a prerequisite for
removal. Add self-deletion from both the public-site and Workshop profiles:
disable the account, email a recovery link, then delete after a configurable
retention period, defaulting to seven days. Disabling preserves account data.
Permanent removal deletes the account and its private linked information, not
merely the directory row. Shared information remains, with the deleted creator
anonymized.

The waiting period applies only to self-service requests; administrator
deletion remains immediate. The recovery link restores the account only before
final deletion starts. The scheduled time is a not-before time: the recurring
worker may run later.

The user means a global public account rather than a staff user or a
channel-specific access restriction. Permanent removal includes the user's
private linked information across applications. Retain their shared
contributions, remove identifying account links and creator snapshots, and
present the creator as anonymous or equivalent. Preserve other users'
independently owned data, references and aggregate invariants.

The user does not require remote deletion of offline-device data. On the first
reconnection after deletion, the client must show an error and prevent further
authenticated use or synchronization by the deleted account.

**Online-deletion decision:** The user requires deletion while the platform is
running and accepts that work already in progress for the deleted user may
fail. The immediate use case is test accounts. Do not require a maintenance
window or demand a seamless active session. This does not change the required
cleanup of private data, anonymization of shared content, or accurate reporting
of incomplete cleanup. Already-running writers that can restore deleted private
data remain a correctness risk, not merely a user-experience issue; document any
remaining gap rather than claim complete erasure.

## Implementation Status

- BackOffice exposes independently authorized disable and immediate-delete
  routes. `backoffice.manageall` implies both lifecycle permissions; directory
  view and channel moderation alone do not. Delete disables/invalidate sessions,
  runs Freezer cleanup and central private-data erasure, anonymizes retained
  contributions, then removes the account record last. A failure does not return
  success and leaves the account unavailable for retry.
- The BackOffice directory reuses the existing shared admin transport and
  feedback-list interaction pattern. Selection is limited to the visible page;
  actions run sequentially with confirmation, progress, per-account failures,
  and permission-gated controls.
- FreezerAnalysis and Workshop both reject a deleted/inactive account when the
  authoritative session is revalidated. FreezerAnalysis sends unauthenticated
  users to login and displays a reconnect warning while preserving local data.
  Workshop recognizes a remembered offline account after an unauthenticated
  server response, returns the user to login with a warning, and prevents
  authenticated routes and queued sync from continuing. Neither client remotely
  erases offline device data.
- [HangfireRecurringJobRegistration.cs](../../MorWalPizVideo.BackOffice/Jobs/HangfireRecurringJobRegistration.cs)
  registers a bounded recurring deletion reconciliation job only when the
  feature is enabled. Hangfire remains optional and test mode excludes this
  schedule. Production processing requires durable Hangfire storage.
- ServerAPI deletion-notice delivery uses persisted retry/lease state rather
  than the existing lossy account-mail queue. Recovery tokens are derived from
  a protected stable key; only hashes persist. SMTP acceptance starts the
  configured retention period and email history redacts the URL.
- `PublicAccountErasureService` removes Workshop-owned records, sessions, likes,
  portal access, reporter feedback, travel intentions/reports, matching email
  history and reservation requests. It anonymizes retained blog comments and
  shared Travel contributions. FreezerAnalysis has a separate authenticated
  cleanup endpoint for its account-owned records and private objects.
- Profile/contact updates use targeted fields rather than replacing the whole
  account document, avoiding stale writes restoring lifecycle state.

Validation after the lifecycle implementation:

- `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false`:
  passed with existing dependency advisories and unrelated nullable warnings.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~PublicAccount|FullyQualifiedName~HangfireConfigurationTests|FullyQualifiedName~EmailHistory"`:
  53 passed, 2 Mongo-provider tests skipped, covering admin cleanup/anonymization,
  self-delete/restore, lifecycle claims, deletion-notice worker delivery, mail
  state, Hangfire schedule gating and email-history redaction/filtering.
- `dotnet build FreezerAnalysis.Api.Tests/FreezerAnalysis.Api.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false` passed;
  `dotnet test FreezerAnalysis.Api.Tests/FreezerAnalysis.Api.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~FreezerAccountDeletionTests"` passed 3 tests.
- `cd frontend && yarn build:shared` passed. Shared account transport tests
  passed 13 tests; public-site account component/mail-route tests passed 7.
  `yarn workspace morwalpizvideo.client build` passed with existing bundle-size,
  env-config script, and stale Browserslist warnings.
- BackOffice public-account index tests passed 5 tests. Shooter Workshop account
  route tests passed 16 tests and its TypeScript typecheck passed.
- No browser capture, production deployment, real SMTP mailbox, live Mongo
  cleanup, or production Hangfire restart was verified.
- No production deployment, real SMTP mailbox, live Mongo cleanup, production
  Hangfire restart, or deployed browser/origin flow was verified.

## Ownership and operational context

- The directory and search/pagination are owned by
  [`PublicAccountsController`](../../MorWalPizVideo.BackOffice/Controllers/PublicAccountsController.cs)
  and the [public-account index](../../frontend/back-office-spa/src/routes/publicAccounts/index/Component.tsx).
  It exposes separately authorized disable and immediate-delete operations
  in addition to the global list, which requires `publicaccounts.view`.
- The [feedback list](../../frontend/back-office-spa/src/routes/feedback/index/Component.tsx)
  demonstrates visible-page selection, an indeterminate select-all checkbox,
  confirmation, sequential mutations, progress, partial failure reporting and
  revalidation.
- [`PublicAccountService`](../../MorWalPizVideo.Domain/Accounts/PublicAccountService.cs)
  rejects inactive accounts at login and on subsequent session validation.
  [`IPublicAccountRepository`](../../MorWalPizVideo.Domain/Interfaces/IRepository.cs)
  now owns disable; account profile updates use targeted fields to avoid
  whole-document stale-write restoration. Its Mongo and mock implementations own
  atomic pending/restore/claim transitions; `PublicAccountErasureService` owns
  central cleanup.
- [`PublicAccountController.cs`](../../MorWalPizVideo.ServerAPI/Controllers/PublicAccountController.cs)
  provides principal-bound, CSRF-protected self-deletion and a rate-limited
  anonymous restore endpoint alongside account sessions/profile operations.
  [`publicAccountService.ts`](../../frontend/fe-packages/services/src/publicAccountService.ts)
  provides account transport for deletion requests and token restoration.
  The [public profile](../../frontend/morwalpizvideo.client/src/routes/account/Components.tsx)
  and [Workshop profile](../../frontend/shooter-workshop.client/src/routes/AccountProfile/component.tsx)
  host the user request controls; their restore pages consume the email-link token.
- Public accounts are shared by ServerAPI consumers; the Freezer host uses the
  platform account database but has a distinct analysis database and private
  object storage. The actual deployed database alignment is unverified. See
  [Freezer Mongo registration](../../FreezerAnalysis.Api/Services/FreezerAnalysisMongoRegistration.cs)
  and [private storage](../../FreezerAnalysis.Api/Services/PrivateObjectStorage.cs).
- Account-linked data is present in
  [Workshop entities](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs),
  [reservation events](../../MorWalPizVideo.Models/Models/ReservationEvent.cs),
  [blog interactions](../../MorWalPizVideo.Models/Models/BlogInteractions.cs),
  [Travel models](../../MorWalPizVideo.Models/Models/Travel/TravelModels.cs),
  [feedback](../../MorWalPizVideo.Models/Models/Feedback.cs), and
  [Freezer entities](../../MorWalPizVideo.Models/FreezerAnalysis/FreezerAnalysisEntities.cs).
  Reservations contain shared aggregates; Travel can contain shared
  contributions; Freezer objects can be referenced by multiple records.
- Examples of user-created shared content include Travel ranges, which can be
  referenced by matches, tips and places, and reviews, which contribute to
  visible ratings and tag aggregates. Freezer published matches and results
  are listed for other authenticated users. See
  [TravelService.cs](../../MorWalPizVideo.Domain/Travel/TravelService.cs) and
  [FreezerAnalysisCoordinator.cs](../../FreezerAnalysis.Api/Services/FreezerAnalysisCoordinator.cs).
  Retain these shared contributions and their dependent references and
  derived totals while anonymizing the deleted creator and removing direct
  identifying account references.
- Browser offline stores exist in
  [Workshop](../../frontend/shooter-workshop.client/src/services/offlineStore.ts)
  and [Freezer](../../frontend/FreezerAnalysis.spa/src/offlineStore.ts).
  [Account mail delivery](../../MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs)
  and [email history](../../MorWalPizVideo.Domain/EmailHistory/EmailHistoryService.cs)
  introduce address-linked records and external delivery boundaries.
  Offline devices, backups, logs and external providers cannot be proved erased
  by deleting a MongoDB account document.
- Workshop refreshes its server session on reconnect and returns a remembered
  offline account to login when that session is rejected. Freezer checks the
  server session before app routes and queued replay. Neither behavior remotely
  erases local device data.
- The [account feature record](../features/accounts-and-channels.md) and
  [ADR-036](../architecture/adr/ADR-036-recoverable-public-account-erasure.md)
  record local behavior and activation gates. The [frontend architecture](../architecture/frontend.md)
  defines shared transport and feedback-style bulk behavior. Source is
  authoritative where older documentation differs.

## Original design and acceptance constraints

The following captures the approved scope and design constraints. The
implementation status and validation above are authoritative for what shipped;
the operational gates below remain open.

This is an **Operate-mode refinement**, not a redesign, across the existing
BackOffice directory, public-site profile, and Workshop profile. Preserve each
application's incumbent visual system. BackOffice has no `PRODUCT.md` or
`DESIGN.md` in the resolved context; check the public-site and Workshop design
context during implementation. Use the narrowest applicable Impeccable `harden`
workflow for confirmation, errors, focus, and responsive states, without
creating new design artifacts solely for this feature.

1. Provide separate global authorization for disabling and permanent deletion.
   Viewing or channel moderation alone must not grant either capability. Keep
   the existing global override and permission-expansion conventions.
2. Provide single-account lifecycle mutations behind BackOffice and shared
   administrative transport. The UI serially applies the selected action to
   selected visible accounts, like feedback. It confirms the action, reports
   progress and per-account partial failures, and refreshes the current query.
   A failed or uncertain deletion must never be shown as successful.
3. Disable atomically, retaining data; repeated disables are harmless.
   Subsequent normal authentication fails using the existing activity check.
   Protect the state against stale whole-document replacements and account
   creation/login races. Decide explicitly whether disabling also increments
   the security version so any later reactivation cannot revive old sessions.
   Reactivation is not requested and is outside this handoff.
4. Permanent removal must work from active or inactive state. Begin by
   preventing new account-owned writes, then delete inventoried private
   linked records and the account itself. Retain shared contributions with
   anonymous attribution; remove account IDs and identifying creator
   snapshots without breaking references or aggregates. Preserve unrelated
   users' data and do not delete an underlying object still used by another
   owner. Use a durable, idempotent, observable per-account workflow because
   multiple databases and storage providers cannot be treated as one atomic
   write. Completion is reported only after every in-scope owner confirms
   cleanup. A partially completed operation stays unavailable for use and is
   visible for safe retry; do not silently restore access.
5. Execute deletion online. The user accepts failure of in-progress user work,
   not a silent success for incomplete cleanup. A check at request authentication
   alone does not stop a previously authorized request or background job from
   recreating erased records. Choose and test the smallest effective protection
   or reconciliation mechanism for each participating data owner, including
   Freezer's separate database. If complete erasure cannot be guaranteed,
   explicitly surface and document the limitation rather than report it as
   complete.
6. On the first reconnection of an offline client, require authoritative
   account validation before allowing authenticated actions or queued writes.
   If the account is missing, show an explicit error and prevent further use
   and sync for that account. Do not claim to erase disconnected device copies.
7. Expose a self-service **deletion request** through ServerAPI using the
   authenticated account identity from the principal, never a caller-selected
   account ID. Apply the existing account cookie/CSRF/no-store boundary. On
   accepted request atomically disable the account, invalidate sessions and
   persist the requested date, scheduled not-before date, and a distinct
   recovery-token hash. Clear the cookie and app auth state; show the scheduled
   date and distinguish request acceptance from confirmed email delivery.
   Do not claim deletion has completed. User did not request password re-entry;
   do not add it as a requirement without separate approval.
8. Workshop currently uses a route action for feedback acknowledgements. Add
   deletion as a distinct, typed action intent (or a dedicated route action),
   without breaking feedback acknowledgement. Deletion requires online
   connectivity and must never be queued for offline replay. Public-site
   profile uses its existing component and account context conventions.
9. Send a purpose-specific message explaining the deadline, consequences and
   restore link to the current account email. Do not treat the existing lossy
   in-memory queue as proof that the user received a recoverable link. Persist
   recoverable notification work and retry safely after restart/provider
   failure without storing a raw bearer token in Hangfire arguments, logs,
   URLs outside the fragment, or email history. Treat SMTP acceptance as
   acceptance, not proof of mailbox delivery. If no recovery email has been
   accepted by SMTP, retain the disabled account and surface the failure for
   retry rather than irreversibly delete it. Ensure at least the configured
   recovery period after the first accepted notification if delivery was delayed.
10. Provide an anonymous restore page in each requesting site, using a
    purpose-specific single-use, time-bounded link and explicit user
    confirmation. Reuse the fragment capture, strict origin, no-referrer,
    no-store, account-CSRF and rate-limit patterns. The server validates the
    token against the disabled pending-deletion record; it must not reactivate
    independently administrator-disabled accounts. An atomic conditional
    transition races safely with the deletion worker: one wins; a late,
    expired, reused or already-deleting link fails explicitly. Do not issue
    a new login session automatically.
11. Add a BackOffice Hangfire recurring reconciliation job, not a one-off
    in-memory timer: find due eligible requests in bounded batches; atomically
    claim only matching pending requests whose recovery period has elapsed;
    call the same Domain-owned cleanup as immediate admin deletion. Recheck
    restored/cancelled state and due time on each claim. Use idempotent
    per-owner cleanup and durable retry/monitoring for provider failure or
    worker restart. Capture time and an operation identity at request time;
    later configuration changes must not silently change existing deadlines.
    Keep test-mode scheduling consistent with existing Hangfire registration.

**Alternative:** Delete only the account document. Reject: it demonstrably
leaves account-linked records, offline copies and potentially sensitive
artifacts.

## Original impact inventory

- `MorWalPizVideo.BackOffice`, `MorWalPizVideo.Domain`,
  `MorWalPizVideo.Models`, and `MorWalPiz.Contracts`: lifecycle API,
  authorization, account state, domain cleanup and any necessary contracts.
- `MorWalPizVideo.ServerAPI` and its public clients: account authentication,
  self-service deletion, in-flight account-owned writes and user-visible
  failure behavior.
- BackOffice Hangfire and Mongo storage: persistent due-work reconciliation,
  configuration/health and retry; ServerAPI owns request and notification.
- `FreezerAnalysis.Api` and `FreezerAnalysis.Api.Tests`: independent analysis
  storage, object ownership, fencing and provider-specific cleanup.
- `frontend/back-office-spa` and `@morwalpizvideo/services`: directory controls
  and authenticated administrative transport; shared services also own
  account-cookie self-deletion transport. Shared models only if a new response
  type is needed.
- `frontend/morwalpizvideo.client`: public-site profile confirmation,
  deletion, signed-out state and localized errors.
- `frontend/shooter-workshop.client` and `frontend/FreezerAnalysis.spa`:
  enforce authoritative account validation and an explicit blocked/error state
  on reconnection, including queued synchronization; server deletion cannot
  remotely erase an offline device.
- `MorWalPizVideo.BackOffice.Tests`: lifecycle, permission, affected domain
  and integration tests.
- MongoDB, private object storage and deployment configuration: topology,
  access, deletion observability, recovery and release gates. Actual deployed
  topology is unverified.
- Staff accounts, Shooting Range and the on-hold shop are separate identities;
  no automatic matching by email or name is authorized.

## Original file inventory

### Modify

- [PublicAccountsController.cs](../../MorWalPizVideo.BackOffice/Controllers/PublicAccountsController.cs):
  global authorized lifecycle operations.
- [PublicAccountController.cs](../../MorWalPizVideo.ServerAPI/Controllers/PublicAccountController.cs):
  principal-bound, account-authenticated and CSRF-protected deletion request;
  anonymous, rate-limited token restoration.
- [PublicAccount.cs](../../MorWalPizVideo.Models/Models/PublicAccount.cs):
  additive lifecycle, deadline and recovery-token state, compatible with
  legacy accounts.
- [AccountMailDelivery.cs](../../MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs),
  [PublicAccountMailService.cs](../../MorWalPizVideo.Domain/Accounts/PublicAccountMailService.cs)
  and notification ownership: purpose-separated restore mail; do not reuse the
  in-memory delivery queue as the only durable delivery mechanism.
- [HangfireRecurringJobRegistration.cs](../../MorWalPizVideo.BackOffice/Jobs/HangfireRecurringJobRegistration.cs)
  and [BackOffice Program.cs](../../MorWalPizVideo.BackOffice/Program.cs):
  recurring retention worker registration and feature/configuration gating.
- [publicAccountService.ts](../../frontend/fe-packages/services/src/publicAccountService.ts)
  and [endpoints-frontend.ts](../../frontend/fe-packages/services/src/endpoints-frontend.ts):
  shared account-mode self-deletion transport.
- [Public profile Components.tsx](../../frontend/morwalpizvideo.client/src/routes/account/Components.tsx)
  and [account context](../../frontend/morwalpizvideo.client/src/routes/layout/account.tsx):
  confirmation and signed-out state.
- [Workshop profile component.tsx](../../frontend/shooter-workshop.client/src/routes/AccountProfile/component.tsx),
  [profile action.ts](../../frontend/shooter-workshop.client/src/routes/AccountProfile/action.ts),
  and [AuthProvider.tsx](../../frontend/shooter-workshop.client/src/auth/AuthProvider.tsx):
  online-only deletion action, confirmation and signed-out state while
  preserving feedback acknowledgement.
- [accountMailLink.ts](../../frontend/fe-packages/services/src/accountMailLink.ts),
  [public routes](../../frontend/morwalpizvideo.client/src/routes/config.tsx),
  and [Workshop routes](../../frontend/shooter-workshop.client/src/routes/config.tsx):
  safe link capture and anonymous restore routes. Also preserve the public
  site's sensitive-route SSR/third-party exclusion in
  [main.tsx](../../frontend/morwalpizvideo.client/src/main.tsx).
- [IRepository.cs](../../MorWalPizVideo.Domain/Interfaces/IRepository.cs),
  [Repository.cs](../../MorWalPizVideo.Domain/Interfaces/Repository.cs), and
  [MockRepository.cs](../../MorWalPizVideo.Domain/Interfaces/MockRepository.cs):
  targeted lifecycle transitions and corresponding provider behavior.
- [AuthorizationKeys.cs](../../MorWalPizVideo.Models/Constraints/AuthorizationKeys.cs),
  [AuthorizationPermissionExpander.cs](../../MorWalPizVideo.Domain/Security/AuthorizationPermissionExpander.cs),
  and [permissions.ts](../../frontend/back-office-spa/src/authorization/permissions.ts):
  permission constants, implications and UI gating. Verify the existing
  permission administration/assignment path also exposes new permissions.
- [blogInteractionService.ts](../../frontend/fe-packages/services/src/blogInteractionService.ts),
  [endpoints.ts](../../frontend/fe-packages/services/src/endpoints.ts), and
  [services index.ts](../../frontend/fe-packages/services/src/index.ts):
  typed administrative operations using existing transport.
- [Public-account index Component.tsx](../../frontend/back-office-spa/src/routes/publicAccounts/index/Component.tsx)
  and [Component.test.tsx](../../frontend/back-office-spa/src/routes/publicAccounts/index/Component.test.tsx):
  bulk controls and focused behavior tests.
- Domain owner repositories/services for each approved cleanup category,
  including [WorkshopRepository.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs),
  [ReservationEventService.cs](../../MorWalPizVideo.Domain/ReservationEventService.cs),
  and [TravelService.cs](../../MorWalPizVideo.Domain/Travel/TravelService.cs);
  exact files for other owners must follow the completed inventory.
- [PrivateObjectStorage.cs](../../FreezerAnalysis.Api/Services/PrivateObjectStorage.cs)
  and Freezer data owners: safe, provider-specific cleanup after reference and
  ownership rules are resolved.
- [Workshop offlineStore.ts](../../frontend/shooter-workshop.client/src/services/offlineStore.ts)
  and [Freezer offlineStore.ts](../../frontend/FreezerAnalysis.spa/src/offlineStore.ts),
  together with [Workshop offlineAction.ts](../../frontend/shooter-workshop.client/src/routes/offlineAction.ts)
  and [Freezer field.tsx](../../frontend/FreezerAnalysis.spa/src/routes/field.tsx)
  and their owning session paths: enforce reconnect validation and block
  deleted-account work without implying a remote wipe. Identify additional
  owning callers during implementation.

### Add

- Domain-owned lifecycle/erasure orchestration and focused tests, located with
  existing account services. Add a durable operation store and owner-specific
  adapters only as required by the agreed execution and recovery model.
- Freezer-owned cleanup entry point and tests if cross-host coordination is
  approved. Choose its transport only after ownership, authorization and
  availability are resolved; do not introduce API project references.
- BackOffice recurring retention job and focused tests; restore pages under each
  application's account routes, and durable notification state/work only as
  needed for recoverability.

### Generated/Migration

- No generated migration is currently specified. Any additive lifecycle fields,
  operation records and indexes require explicit legacy-document compatibility,
  deployment/index review and recovery verification. Do not assume automatic
  MongoDB migration.

### Documentation

- Update this handoff after implementation with actual files, decisions,
  validation and residual risks.
- Update [accounts-and-channels.md](../features/accounts-and-channels.md),
  [backend.md](../architecture/backend.md),
  [frontend.md](../architecture/frontend.md), and
  [ADR-018](../architecture/adr/ADR-018-public-account-boundary.md); add an ADR
  if the cross-store erasure protocol warrants one.

### Verify Only

- [BlogInteractionsController.cs](../../MorWalPizVideo.BackOffice/Controllers/BlogInteractionsController.cs):
  channel-scoped access is not global lifecycle control.
- [PublicAccountEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountEndpointTests.cs),
  [PublicAccountRepositoryTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountRepositoryTests.cs),
  [BlogInteractionControllerTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/BlogInteractionControllerTests.cs)
  and relevant owner tests: reuse fixtures and cover unchanged behavior.
- Other public-account consumers: verify error/reconnection behavior and
  prevent stale requests from recreating server data.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | New authorized lifecycle operations and durable, resumable cross-owner cleanup. |
| Frontend/UI | Page-scoped bulk disable/delete and self-deletion from both profile pages; accessible confirmation, progress, errors and signed-out state; block deleted-account use on reconnection. |
| Database/Data | Multiple collections, shared aggregates and a separate Freezer database; inventory, private-data deletion and shared-content anonymization mandatory. |
| Contracts/Models | Add lifecycle/operation contracts only when needed; preserve directory response compatibility. |
| Authentication/Authorization | Dedicated admin mutation permissions; self-deletion uses the authenticated principal and account CSRF, never an arbitrary ID. Existing session validation rejects inactive/missing accounts on future requests. |
| Validation | Reject malformed IDs and unauthorized actions; distinguish missing, in-progress, partial and completed outcomes. |
| Cache | Verify every affected domain's read and invalidation strategy; no assumption that account deletion alone invalidates derived data. |
| Configuration/Secrets | Configurable positive retention period, default seven days, persisted as an absolute deadline per request; provision protected cross-store/SMTP access only, no credentials in source. |
| Logging/Telemetry | Safe operation IDs and phase/outcome metrics; do not log personal content, email, credentials or deleted payloads. |
| Background Jobs | BackOffice Hangfire recurring due-deletion reconciliation; durable delivery and cleanup retries, no destructive action before deadline, cancellation-aware atomic claims and operational monitoring. |
| Deployment/Operations | Coordinated compatible rollout across all writers and stores; verify provider access, backup policy and erasure monitoring. |
| Backward Compatibility | Old writers that bypass the fence make complete deletion unsafe; mixed-version rollout requires an explicit gate. |

## Reuse Opportunities

Reuse feedback's selection, confirmation and partial-result UX; BackOffice's
permission evaluator and administrative HTTP transport; existing account
authentication and scoped repositories; reservation aggregate CAS; existing
provider/mocked test infrastructure. Do not reuse channel-only portal
restrictions as a global disable or use broad email matching as identity.

## Risks

| Rank | Risk and affected surface | Mitigation and verification signal |
| --- | --- | --- |
| High | In-flight writes repopulate deleted data across APIs or jobs. | User accepts failure of active work, not silent retention; use tested owner-specific protection/reconciliation and report any inability to verify cleanup. |
| High | Shared content may retain identifying account references or creator snapshots, or anonymization may damage other users' data. | Retain contributions and shared objects, remove identifying attribution, preserve references and aggregates, and test multiple owners and concurrent edits. |
| High | Cross-store failure leaves a partial erase. | Durable idempotent checkpoints, explicit pending/failure state, operator retry and provider failure/restart tests. |
| High | Recovery mail is lost or delayed, or Hangfire is unavailable. | Durable notification attempts, observable failures, no deletion without accepted notification and full recovery window; validate worker/storage readiness and restart behavior. SMTP acceptance is not mailbox delivery. |
| High | Restore races with scheduled deletion. | Atomic conditional claim versus single-use restoration; prove that exactly one transition wins with concurrent Mongo tests and that partial cleanup cannot be restored as intact. |
| High | Old binaries can restore access or recreate data. | Coordinated rollout and targeted conditional writes; mixed-version and stale-update tests before enabling deletion. |
| High | Unauthorized destructive operation. | Separate least-privilege admin permissions; derive self-service identity exclusively from the authenticated principal, enforce CSRF, and test denial paths. |
| High | “All information” includes inaccessible backups, external deliveries or offline devices. | Explicitly define guarantees, retention and operator process; do not advertise total erasure beyond verified boundaries. |
| Medium | Cache or aggregate totals expose stale data. | Inventory owner read paths and recompute/invalidate as needed; verify through public and admin reads. |
| Medium | Delete removes an account but network response is lost. | Reconcile durable operation status rather than blindly report failure or replay a new deletion. |

## Technical Debt

- Whole-document account replacement can overwrite lifecycle changes; fix it
  where needed for the lifecycle invariant, not as unrelated cleanup.
- Existing offline persistence cannot be remotely wiped; the user accepts this.
  Enforce the reconnection/error boundary rather than silently claiming a wipe.
- Current feature documentation defers deletion; update it only when this work
  is implemented and validated.

## Implementation Roadmap

1. **Resolve scope and authorization:** inventory all account-linked stores,
   indirect references, write paths and data-owner invariants. Deliver an
   explicit per-store deletion/anonymization matrix and completion definition,
   including all direct and snapshot creator identifiers on retained shared
   content, and the operational boundary for external services and backups.
2. **Define online execution:** establish cross-host coordination, durable
   operation state, safe retry, provider permissions and deployment topology.
   Active work may fail, per user decision. Test the chosen protection against
   late writes and never claim full cleanup when it cannot be verified.
3. **Implement identity and permissions:** add compatible pending-deletion
   lifecycle transitions and narrow permissions; persist deadline and
   recovery state, invalidate sessions, prevent stale resurrection, and
   validate authentication and denied-permission behavior.
4. **Implement owner cleanup:** add idempotent, ordered private-data removal
   and shared-content anonymization for each approved store, preserving
   references and shared invariants; coordinate Freezer storage and fail
   explicitly on incomplete cleanup. Verify with disposable real-provider
   integration tests and failure/restart scenarios.
5. **Add API and UI:** expose independently selectable disable and delete;
   use existing admin transport and feedback-style visible-page controls.
   Prevent double submission/navigation during work; report per-account
   results and revalidate without losing filters or leaving an invalid page.
   Add self-deletion requests to the public-site and Workshop profiles using
   principal-bound account transport, confirmation, the scheduled deadline,
   clear error handling and signed-out confirmation. Add anonymous recovery
   routes and durable notification delivery. Preserve Workshop feedback actions.
   Require authoritative reconnection validation in Workshop and Freezer
   before authenticated use or queued sync; display a clear deleted-account
   error and prevent stale requests from recreating data.
6. **Schedule and recover:** register the BackOffice Hangfire due-deletion job;
   verify disabled/test-mode behavior, atomic restore-versus-delete claims,
   retries, duplicate jobs and failure monitoring.
7. **Validate and document:** run focused owner and integration tests plus
   shared-package/admin checks. Capture desktop and narrow mobile screenshots
   and keyboard/screen-reader checks for selection, confirmation, progress and
   errors. Update the linked architecture and this handoff.
8. **Release gate:** verify permissions, all deployed writer versions,
   database/storage topology, operational recovery, complete inventory and
   external-data limitations before enabling deletion. Independent
   post-validation review is warranted due to irreversible cross-store data
   loss and concurrency risk; the user chooses the reviewer.

**Stop boundary:** no staff/shop identity changes, unrelated moderation,
reactivation feature, production deletion, or deployment is included without
separate approval.

## Testing Strategy

- **Unit:** state transitions, repeat disable, delete from active/inactive,
  authorization implications, per-owner cleanup, shared-content anonymization
  and idempotent retry; retention defaults/configuration, due-time boundaries,
  restore token expiry, reuse and cancellation.
- **Integration/behavior:** BackOffice permission denial, CSRF/auth preservation,
  not-found and partial failure, subsequent public session validation,
  stale-update/login/write races, preserved anonymous shared content and
  aggregate revisions/capacity, other-user isolation, shared-object references
  and restart after interrupted cleanup; concurrent restore/worker claims,
  duplicate jobs, notification failures and retry after restart.
- **Provider:** disposable MongoDB and private-storage providers for every
  supported topology; mock parity alone cannot prove atomicity or erasure.
- **Component:** individual/select-all/indeterminate selection, page and search
  changes, view-only permissions, cancellation, disabled controls, mixed
  success, reload and last-page handling. Both profile pages: confirmation,
  cancellation, pending, failure/unknown response, successful sign-out,
  offline block, scheduled deadline and Workshop feedback-action regression;
  both recovery pages: valid, expired, used and malformed links.
- **Contract/security:** admin transport, malformed IDs, least privilege,
  self-service principal isolation, missing session/CSRF rejection, no PII in
  logs or operation responses, and no success while cleanup is partial.
- **Migration/end-to-end:** legacy account documents, compatible rolling
  deployment gate, synthetic accounts in every in-scope store, browser and
  offline reconnect. Verify that reconnection reports the missing account and
  blocks actions and queued writes, including after reload. No real account
  deletion is implied by these tests.

## Migration And Rollback

Additive lifecycle state must interpret old accounts compatibly; any indexes or
backfill require a separately verified plan and idempotent operations.
Deploy compatible writers and cleanup dependencies before exposing the UI/API;
keep deletion disabled during mixed-version operation. Monitor incomplete
operations and provider failures. Disabling the feature can prevent new
requests, but cannot undo completed erasure; restoration from backups is a
separate, authorized recovery process and may reintroduce erased data.
Backups and external recipients require explicit operational handling;
disconnected devices are outside the remote-erasure requirement. No SQLite
migration is identified.

Existing pending requests must retain their original retention deadline across
configuration changes. Rollback must preserve pending requests and recovery
state; do not run an old worker that ignores restoration or the due time. If
mail delivery is delayed, preserve a full recovery window as described above.

## Open Questions

1. What operational deletion and retention process applies to backups and
   already-delivered external messages? These cannot be erased by the
   application deleting its live records.
2. Which cross-host recovery and late-write protections are feasible in the
   deployed database/storage topology? Online deletion is the user's decision;
   this is an implementation/release constraint, not a request for a
   maintenance window.
