# Shooter Workshop production supply tracking handoff

Status: implemented and focused source tests pass; not deployed.

## Outcome

The existing production create/edit flow filters inventory bullets by the
selected recipe weight and lets users independently record primers and bullets
as untracked. Tracked supplies remain the default and retain existing stock,
cost, and correction semantics.

Product `name` is compared as a whole trimmed numeric value (period or comma
decimal separator) with the recipe's numeric bullet weight. Descriptive names
are not parsed; if no recipe weight is recorded, all active bullets are listed.
An untracked selection applies to the full quantity for that supply; mixed
tracked/untracked quantities are out of scope. Recipe primer and powder product
references remain required. This is recordkeeping, not technical assessment or
loading advice.

## Baseline Evidence

- [ProductionForm](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx)
  lists all active Bullet products by `name` and optional brand. Both FIFO
  allocations and a bullet product are mandatory. Edits use the historical
  recipe snapshot for supply references and allow the previously used archived
  bullet.
- The [inventory form](../../frontend/shooter-workshop.client/src/routes/Inventory/component.tsx)
  labels the free-text product `name` field “Product name or number”; it has no
  structured weight or unit. A recipe's optional numeric `bulletWeight` is
  recorded in the [models](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs)
  and in the production recipe snapshot.
- [submitProduction](../../frontend/shooter-workshop.client/src/routes/submitProduction.ts)
  refreshes inventory, checks products and FIFO allocations, checks batch
  consumption and revision for edits, and preserves uncertain-save identity.
  Both the Ammunition and Recipe Production routes use the common form/action.
- [WorkshopInventoryService](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs)
  validates account-owned products and FIFO lots, stores session/batch records,
  writes operation deltas and inventory facts, and records edit corrections.
  Existing correction recovery and pending checks compare session and batch
  state. Its multi-document writes are not atomic.
- The [production request](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs)
  requires `BulletProductId`; the
  [controller](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs)
  maps it to `WorkshopProductionCommand`. The command's serialized shape
  participates in the idempotency hash, so adding fields naively breaks
  retries of operations created before deployment.
- The [finance baseline](../architecture/shooter-workshop.md) and
  [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md)
  document purchase-cost semantics, immutable history, and accepted partial-write
  limitations. Source and current tests remain authoritative.

## Implemented Behavior

### Matching and interaction

- Use `name`, not brand or a new inventory field, as the displayed bullet
  identity. Compare the entire trimmed name as an unsigned decimal with either
  a period or comma decimal separator to the recipe's numeric weight; equal
  numeric values match. Do not extract numbers from descriptive names, infer
  units, or use substring matching.
- With no recipe weight, show all otherwise eligible active bullets and explain
  that no weight filter is available. If a weight exists but no names match,
  show an accessible empty state with a link to inventory and the untracked
  option; do not silently show unmatched products. On recipe change clear a
  selection that is no longer eligible and recalculate allocations.
- Edit using the snapshot's weight, not the current recipe's weight. Preserve
  the previously selected product as an identifiable historical exception even
  if archived or renamed and it no longer matches; do not present other
  archived or nonmatching products. Label the exception rather than suggesting
  it was verified. No weight match is a safety or compatibility certification.
- Present independent, clearly labelled opt-outs for inventory primer lots and
  inventory bullets, initially off on create. When opted out hide/disable the
  relevant selector and allocations, clear submitted allocations, and state
  that no stock or cost is recorded for that supply. Re-enabling requires a
  valid current selection and full FIFO allocations. Reset defaults after a
  successful create. On edit initialize from persisted state, not create
  defaults.
- Use the existing form layout, labels, localized feedback, keyboard controls,
  and route revalidation. This is an **Operate** refinement, not a redesign.
  No Workshop-local PRODUCT.md or DESIGN.md was found. The incumbent visual
  system is preserved. Automated and browser visual captures were not performed.

### Contract and accounting

- Add independently explicit untracked-primer and untracked-bullet request
  flags. Wire absence means legacy tracked behavior; the new client sends both
  flags for create and edit. For bullet-untracked requests use the existing
  empty-string product ID representation plus an empty allocation list; never
  create a synthetic inventory product. For primer-untracked requests retain
  the recipe's primer identity but send no primer allocations. Enforce
  consistency on the server: an opted-out supply cannot carry allocations, and
  bullet-untracked cannot carry a product ID. Tracked supplies continue to
  require valid owned products and complete oldest-first allocations.
- Persist the two modes in production sessions and batches and their previous
  and replacement values in correction facts; preserve old field defaults.
  Each correction restores only prior tracked allocations and applies only new
  tracked allocations. Inventory facts and consumption cost cover tracked
  lots only; do not represent unknown cost as zero total cost. Quantity and
  batch counters continue to behave as before.
- Update edit retry recovery and the batch replacement condition to compare
  allocations and both modes, even when date, quantity, notes and product ID
  do not change. Include modes in pending/reconciliation comparisons and
  correction history. Preserve original recipe snapshots and consumed-quantity
  limits.
- Preserve the exact historical serialized command identity for legacy
  fully-tracked create/edit requests, including pre-deployment retry payloads.
  Use a distinct, stable identity for opt-out requests; changes to either mode
  with the same idempotency key must conflict. Check operation identity before
  applying any new validation that could reject a legitimate historical retry.
  Do not rewrite old operation hashes or ledger facts.
- Gate the new UI using an additive inventory capability, defaulting to false
  when absent. Existing clients may continue sending legacy tracked requests.
  To prevent an old client from silently replacing an untracked record, reject
  an edit of such a record when either explicit mode is omitted; handle
  already-accepted retries before this guard. A new client against an old API
  hides the opt-outs and continues the tracked workflow.
- Treat legacy records without flags but with complete tracked evidence as
  tracked. Records with missing or incomplete historical allocations cannot
  safely be inferred as untracked: surface their state and require explicit
  correction rather than silently deducting or fabricating inventory.

## Impacted Projects

- `MorWalPizVideo.Models`: persisted session, batch and correction facts.
- `MorWalPiz.Contracts`: requests and inventory capability.
- `MorWalPizVideo.Domain`: supply validation, correction effects, recovery,
  identity and pending state.
- `MorWalPizVideo.ServerAPI`: capability and request mapping; same account and
  CSRF boundary.
- `@morwalpizvideo/models` and `@morwalpizvideo/services`: typed request/read
  contracts, capability normalization and transport tests.
- `shooter-workshop.client`: production form, action, translations and tests.
- `MorWalPizVideo.BackOffice.Tests`: focused domain and ServerAPI behavior.
- Independent Workshop and ServerAPI deployments: coordinated rollout.
  BackOffice product behavior, other SPAs, shared layout, WPF, and standalone
  tools have no intended feature changes.

## Impacted Files

### Modify

- [WorkshopEntities.cs](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs):
  persisted modes and correction evidence.
- [WorkshopContracts.cs](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs):
  explicit optional-on-wire flags and advertised capability.
- [WorkshopService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs):
  command and compatible identity handling.
- [WorkshopInventoryService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs):
  tracked/untracked validation, deltas, facts, correction recovery and
  reconciliation.
- [WorkshopController.cs](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs):
  map request modes and report capability.
- [workshop.ts](../../frontend/fe-packages/models/src/workshop.ts) and
  [workshopService.ts](../../frontend/fe-packages/services/src/workshopService.ts):
  request/read types and capability normalization.
- [ProductionForm.tsx](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx),
  [submitProduction.ts](../../frontend/shooter-workshop.client/src/routes/submitProduction.ts),
  and [productionAllocations.ts](../../frontend/shooter-workshop.client/src/routes/productionAllocations.ts):
  match filtering, mode transitions and conditional validation.
- [i18n.tsx](../../frontend/shooter-workshop.client/src/i18n.tsx): localized
  controls, warnings, exceptions and errors.
- [WorkshopServiceTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/WorkshopServiceTests.cs),
  [WorkshopReplayTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/WorkshopReplayTests.cs),
  [submitProduction.test.ts](../../frontend/shooter-workshop.client/src/routes/submitProduction.test.ts),
  [productionAllocations.test.ts](../../frontend/shooter-workshop.client/src/routes/productionAllocations.test.ts),
  [workshopService.test.ts](../../frontend/fe-packages/services/src/workshopService.test.ts),
  and existing
  [Ammunition](../../frontend/shooter-workshop.client/src/routes/Ammunition/route.test.ts)
  and [Recipe Production](../../frontend/shooter-workshop.client/src/routes/RecipeProduction/route.test.ts)
  tests: focused regression coverage at each boundary.

### Added Coverage

- Production form filtering and both untracked controls in the existing
  AmmunitionPanel test.
- Weight comparison and action handling/capability fallback in focused client
  tests.
- Domain creation, tracked/untracked edits, lot restoration, session/batch
  consistency, projection state, legacy retries, and weight validation in
  Workshop service tests.

### Generated/Migration

None planned. No backfill or new index. Tolerant missing-field reads and
legacy retry identities are mandatory; verify representative existing BSON.

### Documentation

- Update the [Workshop architecture](../architecture/shooter-workshop.md)
  and the production supply tracking addendum of
  [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md)
  document the implemented behavior.

### Verify Only

- [AmmunitionPanel.tsx](../../frontend/shooter-workshop.client/src/routes/Ammunition/AmmunitionPanel.tsx)
  and [RecipeProduction/component.tsx](../../frontend/shooter-workshop.client/src/routes/RecipeProduction/component.tsx):
  both entry points and edit rendering.
- [inventory form](../../frontend/shooter-workshop.client/src/routes/Inventory/component.tsx):
  existing name input and product rename behavior; do not change inventory
  schema or relabel unrelated product types.
- [Workshop deployment workflow](../../.github/workflows/deploy-shooter-workshop-client.yml)
  and ServerAPI delivery configuration: rollout order and deployed capability.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Add opt-out modes; retain tracked FIFO validation and account scoping. |
| Frontend/UI | Name-based weight filter, independent explicit opt-outs, translated states. |
| Database/Data | Add modes to persisted records and corrections; no destructive migration. |
| Contracts/Models | Additive request, response and capability fields; legacy identities preserved. |
| Authentication/Authorization | Existing public-account cookie, CSRF and account ownership unchanged. |
| Validation | Reject inconsistent flags and allocations; keep revision and consumed-quantity checks. |
| Cache | No new cache; inventory remains online-only. |
| Configuration/Secrets | No new secrets or configuration; capability is server-reported. |
| Logging/Telemetry | Preserve existing diagnostics; do not log notes, account identifiers or recipe details. |
| Background Jobs | Not applicable. |
| Deployment/Operations | Compatible API first, then client; verify capability and unknown-save recovery. |
| Backward Compatibility | Old requests default tracked; guard legacy edits of new untracked records; rollback requires compatible readers. |

## Reuse Opportunities

Reuse recipe snapshots, `name` and brand display, existing oldest-first
allocation functions, account transport, capability normalization, existing
operation/correction facts, production route action, inventory links and
localized forms. Do not add a separate product table, dummy lots, new API
client, transaction mechanism or shared UI package.

## Risks

1. **High — incorrect stock/cost after edit or retry.** Focused tests cover
   tracked-to-untracked and re-enabled edits, lot restoration, session/batch
   parity, pending state, and a legacy retry shape. Live interrupted-write
   recovery remains unverified.
2. **High — legacy retry incompatibility or old-client overwrite.** The server
   preserves legacy serialized payload identities and rejects edits of
   untracked records when old clients omit mode fields. Deployment combinations
   and live retry behavior remain unverified.
3. **Medium — user-defined names do not encode a comparable weight.**
   Whole-field comparison avoids guessing but can exclude descriptive names.
   The form explains empty results and the exact-match rule is documented.
4. **Medium — false confidence in a match.** Text matching is only a
   recordkeeping filter, not a compatibility or safety determination. Keep
   that distinction in copy and avoid technical claims.
5. **Medium — partial writes and concurrent changes.** Existing storage is not
   transactional; retain uncertain-outcome messaging, pending checks,
   correction history and operational inspection. Do not claim atomicity.
6. **Medium — cross-account or invalid lot bypass.** An opt-out must not weaken
   ownership or FIFO checks for the other tracked supply. Verify direct API
   requests with foreign IDs, mixed modes and stale lots.
7. **Medium — rollout and rollback.** Older API/BSON readers may not handle new
   persisted fields. Gate capability, verify supported readers, and retain data
   when rolling back; no rollback to an incompatible server.
8. **Low — incorrect localized or mobile interaction.** Test both locales and
   narrow layouts, including errors and keyboard operation.

## Technical Debt

- Free-text product names cannot reliably encode weight and units. Do not
  introduce a structured catalog or migrate names in this change.
- Existing production writes can partially complete and are not serialized
  across concurrent clients. Preserve the documented limitation; a new
  transaction/coordinator design is separate work.
- Some historical records may lack supply references or complete allocations;
  isolate and expose ambiguity rather than inventing provenance.

## Completed Implementation

- Added the inventory capability and optional-on-wire mode flags. Persisted
  sessions, batches and corrections default missing historical fields to
  tracked. Legacy request serialization remains retry-compatible; older clients
  cannot edit opted-out records.
- Implemented server-side mode validation, name/weight equality for newly
  selected bullets, tracked-only stock deltas and cost facts, correction
  restoration/reapplication, and mode-aware session/batch consistency checks.
- Updated the common create/edit form and submit action with exact weight
  filtering, no-weight and no-match states, labelled historical exceptions,
  independent default-off opt-outs, capability gating, localization, and
  conditional allocations. Both production entry routes reuse this path.
- No migration, backfill, new inventory field, transaction, or deployment was
  added. Authentication and CSRF behavior are unchanged.
- The implemented assumption is exact full-name numeric matching. Structured
  product weight, parsing units/descriptive names, mixed tracking within a
  production, safety advice, offline support and concurrency redesign remain
  out of scope.

## Validation Performed

- `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false` — passed; existing dependency advisories were reported.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~WorkshopServiceTests|FullyQualifiedName~WorkshopReplayTests"` — 39 passed.
- `cd frontend && yarn workspace shooter-workshop.client test src/routes/productionAllocations.test.ts src/routes/submitProduction.test.ts src/routes/Ammunition/AmmunitionPanel.test.tsx --passWithNoTests=false` — 13 passed.
- `cd frontend && yarn workspace shooter-workshop.client exec tsc --noEmit -p tsconfig.app.json` — passed.
- `cd frontend && yarn workspace @morwalpizvideo/services test src/workshopService.test.ts` — 17 passed.
- Shared models and services builds passed. Visual/browser captures, ServerAPI deployment, live authenticated flows, and concurrent/interrupted Mongo writes were not tested.

## Migration And Rollback

No MongoDB backfill, SQLite migration, new index, or configuration migration is
planned. Deploy the compatible API first; then deploy the capability-gated
client. Verify existing records, API capability, tracked behavior and one
opted-out workflow. Preserve historic operations and monitor pending records
and uncertain outcomes using existing operational surfaces.

Rolling back only the client hides new functionality; existing opted-out records
must not be edited by an old client without explicit mode fields. Rolling back
the API is safe only to a version proven to read all newly written BSON and
correctly honor explicit modes, correction facts and retry identities; otherwise
keep the compatible API and disable the client affordance. Do not delete,
rewrite, or backfill ledger facts as a rollback shortcut.

## Residual Verification

Deploy the capability-reporting API before the capability-gated client. Verify
the authenticated create/edit flow and stock/cost summaries in the deployed
Workshop, then monitor pending records and uncertain outcomes. Visual captures
and deployed MongoDB failure/concurrency behavior remain outside the focused
source-level validation above.
