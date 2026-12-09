# Shooter Workshop session delete and archive handoff

Status: implemented. Audit existing causal operation records and verify the
unique index before deploying/enabling session mutations.

## Outcome

Give users a confirmation dialog with separate archive and delete choices, label
archived sessions next to their round count, and allow deletion of archived and
previously corrected sessions. Report the result and failures clearly.

Confirmed semantics: archiving keeps the session and its contribution to counts,
ammunition stock and analytics, but prevents editing. Deletion physically removes
the session document and reverses its active contribution. Immutable operation and
activity audit facts remain for ledger replay; deletion does not erase those facts.

## Current Evidence

- `frontend/shooter-workshop.client/src/routes/ShootingSessions/component.tsx`,
  `ShootingRow.save`, calculated the next total from tracked quantities plus
  original untracked rounds. Its Delete button passed empty tracked quantities.
  When untracked rounds were positive, no confirmation was shown and a nonzero
  replacement was submitted instead of deletion.
- For a zero total, the existing confirmation submits a null replacement.
  `WorkshopService.CorrectShootingAsync` appends a reversal, while
  `GetShootingSessionsAsync` retains the old document and marks its operation
  superseded. The row then has only Repeat as draft because `editable` excludes
  superseded and replacement sessions. This explains the reported appearance
  for those paths; the screenshot alone does not establish which path occurred.
- A replacement session points to a `ShootingCorrected` operation whose deltas
  contain both the reversal of the original and the replacement contribution.
  That operation cannot be passed to the existing correction service, which
  accepts only `ShootingRecorded`. Negating the entire correction operation
  would incorrectly restore the original contribution.
- `GetAnalyticsAsync` excludes superseded operations. Firearm detail separately
  projects shooting history. `WorkshopReplay` derives aggregate projections
  from immutable operation deltas. `docs/architecture/shooter-workshop.md`
  requires compensating facts and retained history.
- The action uses the shared Workshop service and account transport; the
  controller requires public-account authentication and checks CSRF for
  mutations. Shooting creation can queue offline, but correction is online-only.
  The loader uses offline-aware cached session data.

## Implemented Behavior

1. Archive is an additive optional session property. Missing means active for
   existing records. It leaves ledger effects unchanged and archived sessions
   remain in history, counts and analytics.
2. Deletion physically removes the selected session after a durable,
   idempotent `ShootingDeleted` marker. Active originals append a no-replacement
   compensation. Active replacements reverse only their net replacement
   contribution, derived from the correction and original operations.
   Superseded records are removed without another reversal. Missing or
   inconsistent ledger evidence returns an explicit conflict.
3. A unique partial `(accountId, originalOperationId)` index prevents competing
   correction/reversal operations from claiming one causal source. Audit
   existing operation records for duplicate source IDs before applying the
   index. Retries recover after either the reversal or deletion marker commits.
4. Account-authenticated, CSRF-checked archive and delete endpoints and shared
   service calls are online-only. The existing correction contract remains
   unchanged. Archived records remain readable; deleted documents are absent
   after route revalidation. Archived and superseded sessions can be deleted.
5. The existing dialog offers Archive, Delete and Cancel for active rows;
   archived rows offer Delete and Cancel. It explains counts/audit behavior,
   shows an `Archived` label next to rounds, disables editing for archived
   rows, and reports success and errors accessibly. Zero-round edits are
   rejected; removal uses the explicit delete flow.

This is a restrained **Operate** refinement, not a redesign. The implementation
uses the existing shared dialog, Workshop styling and English/Italian
localization. No
`PRODUCT.md` or `DESIGN.md` was found in the Workshop app; use its current
rendered UI and styles as the visual baseline. The attached screenshot is
symptom evidence, not proof of the underlying stored state.

## Impacted Projects

- `MorWalPizVideo.Models`, `MorWalPizVideo.Domain`, `MorWalPiz.Contracts`,
  `MorWalPizVideo.ServerAPI`: state, safe mutations, read contracts and replay.
- `frontend/fe-packages/models` and `frontend/fe-packages/services`: shared
  Workshop types, endpoint definitions and account transport.
- `frontend/shooter-workshop.client`: dialog, row states, localization, feedback
  and offline snapshot consistency.
- `MorWalPizVideo.BackOffice.Tests` and Workshop frontend tests: focused service,
  API and component coverage.
- MongoDB deployment: additive session fields and a guarded causal uniqueness
  index after duplicate preflight. No new host or deployment surface.

## Impacted Files

### Modified

- `MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs`: optional archive
  state and appended `ShootingDeleted` event type.
- `MorWalPizVideo.Domain/Workshop/WorkshopService.cs`: archive, idempotent
  physical deletion, original and replacement ledger reversals, deletion audit.
- `MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs`: duplicate causal-write
  handling and partial unique source index.
- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs`: include
  Workshop partial index filters in the central manifest.
- `MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs` and
  `MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs`:
  CSRF-protected archive/delete contracts.
- `frontend/fe-packages/models/src/workshop.ts`,
  `frontend/fe-packages/services/src/workshopService.ts`, and
  `frontend/fe-packages/services/src/endpoints-frontend.ts`,
  `frontend/fe-packages/services/src/index.ts`: typed API surface and exports.
- `frontend/shooter-workshop.client/src/routes/ShootingSessions/component.tsx`,
  `action.ts`: confirmation dialog, online mutations, labels and feedback.
- `frontend/shooter-workshop.client/src/main.scss`,
  `src/i18n.tsx`, `src/routes/shared.tsx`: status styling, Italian copy and
  activity title mapping.
- `MorWalPizVideo.BackOffice.Tests/Features/WorkshopServiceTests.cs`,
  `Features/MongoIndexOperationsTests.cs`, and
  `frontend/shooter-workshop.client/src/routes/ShootingSessions/route.test.ts`:
  focused domain, index-manifest and transport/action regression cases.

### Generated/Migration

- No generated migration assumed. A MongoDB index rollout and duplicate
  preflight are required; additive fields need no bulk backfill.

### Documentation

- `docs/architecture/shooter-workshop.md` and
  `docs/architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md`
  document the shipped semantics and causal-source index.

### Verify Only

- `MorWalPizVideo.Domain/Workshop/WorkshopReplay.cs` and the firearm detail
  frontend route: replay and history agree with the new state.
- `frontend/fe-packages/services/src/workshopService.test.ts`,
  `frontend/shooter-workshop.client/src/services/offlineMutations.ts` and
  `offlineData.ts`: transport and offline behavior remain compatible.
- Existing shared layout `Dialog`, app stylesheet and current route test fixtures.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Account-scoped archive/delete; causal reversal and consistent reads. |
| Frontend/UI | Confirmation choice, archived label, historical-row deletion, progress and feedback. |
| Database/Data | Additive archive field, unique causal-source index, physical session removal and immutable ledger retention. |
| Contracts/Models | Additive read fields and mutation contracts; existing correction contract retained. |
| Authentication/Authorization | Existing account ownership and CSRF; reject cross-account access. |
| Validation | Reject missing/inconsistent ledger evidence and duplicate causal writes. |
| Cache | No API output-cache change; router revalidation refreshes the session list. |
| Configuration/Secrets | No new secrets or configuration expected. |
| Logging/Telemetry | Existing operation and activity ledger records removal; no sensitive payload logging added. |
| Background Jobs | None; do not introduce a job for this workflow. |
| Deployment/Operations | Database preflight and index readiness before enabling mutations; deploy compatible API before UI. |
| Backward Compatibility | Missing state defaults active; old correction behavior preserved; do not backfill superseded records as archives. |

## Reuse Opportunities

Reuse `WorkshopService`, `IWorkshopRepository`, `WorkshopReplay`, the existing
account/CSRF transport, `Dialog`, router fetchers, i18n, operation idempotency
and reconciliation facilities. Extend their existing ownership rather than
introducing a new service or duplicating the ledger.

## Risks

- **High — data integrity:** replacement-only reversal is derived from original
  and correction deltas; real-Mongo replay and ammunition-stock verification
  remain deployment checks.
- **High — rollout/index:** existing duplicate causal corrections may block the
  new unique index. Preflight real data, resolve conflicts explicitly, and
  verify index readiness; the shared index initializer is non-blocking.
- **Medium — misleading labels:** superseded is not archived and may represent
  a replacement or a reversal. Distinguish evidence-backed statuses and explain
  whether counts remain included.
- **Medium — offline and compatibility:** mutations are online-only. Offline
  snapshots may retain prior state until a successful online refresh; older
  clients may still show their cached session list.
- **Medium — security:** prevent cross-account mutations and require CSRF;
  cover anonymous and mismatched-account requests.
- **Low — external services/cache:** no external integration or server output
  cache identified for this path; verify during implementation.

## Technical Debt

The source index now guards causal uniqueness when applied; duplicate preflight
and index readiness are operational prerequisites because post-deploy index
application is non-blocking to the deployment. Broader correction editing,
general offline mutation support, unrelated UI cleanup and permanent audit
erasure are out of scope. See
[ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md).

## Testing Strategy

- Passed: focused .NET domain cases cover archive-preserved totals, idempotent
  physical deletion with reversal, and deleting a replacement without restoring
  the original contribution.
- Passed: route-action tests exercise actual account-transport calls for record,
  correction, archive and delete, plus invalid input.
- Passed: shared Workshop services (17 tests), route tests (6 tests), and the
  existing shooting dialog component test (1 test).
- Passed: shared model/services builds and Shooter Workshop TypeScript/Vite
  production build.
- Passed: .NET Release test-project build and focused Workshop/index tests
  (56 tests), including the causal-source uniqueness and central-manifest
  coverage. Build output still reports existing ImageSharp advisories,
  package-reference warnings, and nullable warnings.
- Not verified: real Mongo duplicate-data preflight/index application, new API
  controller security through integration tests, rendered desktop/narrow
  viewport, management-dialog keyboard focus, and offline cache expiry.

## Migration And Rollback

Audit duplicate causal corrections before applying the unique partial index
through existing governed Mongo index operations. Since index initialization
is non-blocking, verify index presence before exposing mutation routes. Deploy
API/model support before the UI. No archival backfill: missing state remains
active and superseded stays distinct.

Disable new UI/mutations on rollback; retain the additive archive field, index
and immutable ledger facts. Deleted session documents cannot be restored by
reverting code. Never remove compensating operations. Use reconciliation and an
explicit compensating recovery if a committed mutation is wrong. SQLite,
credentials and external service migrations are not applicable.

## Residual Deployment Gate

Code and focused tests are complete. Deployment requires duplicate-source
audit, unique-index application/verification, and real-Mongo validation before
enabling archive/delete operations.
