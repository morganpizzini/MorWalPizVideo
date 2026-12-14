# Shooter Workshop production supply tracking handoff

Status: proposed for user review; not implemented or validated.

## Outcome

Refine the existing production create/edit experience so users can find
inventory bullets by the selected recipe's recorded weight and independently
record primers and bullets as untracked. Tracked supplies remain the default
and retain existing stock, cost, and correction semantics.

Assumptions for review: product `name` is the user's recorded weight for this
purpose; the filter uses weight only, not inferred caliber, form, or safety
compatibility. An untracked selection means the entire quantity for that
supply is untracked; mixed tracked/untracked quantities are out of scope.
Recipe primer and powder product references remain required. This is
recordkeeping, not technical assessment or loading advice.

## Current Evidence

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

## Proposed Design

### Matching and interaction

- Use `name`, not brand or a new inventory field, as the displayed bullet
  identity. Recommend comparing the entire trimmed name as an unsigned
  decimal with either a period or comma decimal separator to the recipe's
  numeric weight; equal numeric values match. Do not extract numbers from
  descriptive names, infer units, or use substring matching. This explicit
  rule needs user confirmation because current names are unrestricted text.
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
  defaults, and show existing unknown legacy state explicitly.
- Use the existing form layout, labels, localized feedback, keyboard controls,
  and route revalidation. This is an **Operate** refinement, not a redesign.
  No Workshop-local PRODUCT.md or DESIGN.md was found. The implementing
  developer should apply the installed Impeccable `harden` workflow to this
  surface, preserving the incumbent visual system; capture narrow and desktop
  create/edit states and verify keyboard, focus, labels, errors and contrast.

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

### Add

- A focused form component test in the existing Workshop route-test pattern if
  the current tests cannot exercise create/edit transitions.
- ServerAPI behavior coverage in the existing backend test project if no
  suitable existing controller test covers this endpoint.

### Generated/Migration

None planned. No backfill or new index. Tolerant missing-field reads and
legacy retry identities are mandatory; verify representative existing BSON.

### Documentation

- Update the [Workshop architecture](../architecture/shooter-workshop.md)
  and the finance addendum of [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md)
  after implementation; update this handoff with actual changes, validation,
  and residual risks.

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

1. **High — incorrect stock/cost after edit or retry.** Mode-only edits can
   currently miss batch updates; restore/apply only actual lot effects and
   verify replay, costs, session/batch parity and retry after interrupted edit.
2. **High — legacy retry incompatibility or old-client overwrite.** Adding
   command fields changes serialized hashes; preserve old identity and reject
   ambiguous legacy edits of opted-out records. Verify pre-deployment retry,
   changed-payload conflict and both client/API deployment combinations.
3. **Medium — user-defined names do not encode a comparable weight.**
   Whole-field comparison avoids guessing but can exclude descriptive names.
   Explain empty results and confirm the matching rule before implementation.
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

## Implementation Roadmap

1. **Confirm matching decision:** approve the whole-name numeric rule and
   missing-weight behavior. Stop before implementation if the intended naming
   format differs.
2. **Contracts and data:** add capability, explicit modes and historical
   defaults across shared .NET and TypeScript types. Verify old documents,
   request absence and existing serialized identity fixtures.
3. **Domain and API:** implement mode-aware validation, production effects,
   edit correction, replay recovery and session/batch parity; retain legacy
   hashes and guard old-client edits. Verify tracked and opted-out combinations.
4. **Client:** add weight filtering and opt-outs to the existing shared
   production form and route action; localize and gate by capability. Preserve
   historical edit exceptions, identity and online/uncertain-state behavior.
5. **Validation and release:** run the focused backend and frontend checks
   below, inspect desktop/mobile accessible states and verify deployment
   compatibility. Update architecture, ADR and this handoff.

Completion ends at these acceptance conditions; partial allocations, new
inventory schemas, safety advice, offline support and concurrency redesign need
separate approval. An independent post-validation review is recommended
because this changes accounting, historical corrections and rollout behavior;
the user decides whether to request it.

## Testing Strategy

- **Unit/component:** weight exact numeric match, decimal notation, missing
  weight, descriptive names, empty results, recipe switch, prior
  archived/renamed bullet, snapshot versus changed recipe, both opt-outs and
  toggling back, localization, accessible error and reset.
- **Action/contracts:** all four tracking combinations; capability absent or
  present; malformed flags, supplied allocations while opted out, missing
  required tracked stock, offline and uncertain outcomes; both entry routes.
- **Domain/integration:** create and edit each tracking combination, switching
  in both directions including mode-only changes, quantity adjustments, stock
  restoration, FIFO, cost facts, replay and pending state, corrections,
  already-consumed minimum, stale revisions and insufficient stock.
- **Security:** authenticated account and CSRF enforcement, foreign-account
  product/lot rejection, and no inventory deduction on opted-out supplies.
- **Compatibility/migration:** old BSON with missing fields, legacy fully
  tracked requests and retry hashes from before deployment; idempotency
  conflict for changed modes; reject old-client edits of untracked records;
  old API capability absent; interrupted edit followed by retry.
- **End-to-end/visual:** authenticated create and edit from Ammunition and
  recipe detail at narrow and desktop sizes; confirm relevant inventory and
  history, keyboard focus, translated labels and uncertain-outcome messaging.
  These checks do not prove deployed Mongo concurrency or atomicity.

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

## Open Questions

1. Does inventory `name` contain just a numeric weight, or commonly include a
   unit or descriptive product text? The proposed exact numeric rule should be
   confirmed before implementation.
2. When a recipe has no weight, is showing all active bullets acceptable, or
   should the form require the user to enter a recipe weight first?
