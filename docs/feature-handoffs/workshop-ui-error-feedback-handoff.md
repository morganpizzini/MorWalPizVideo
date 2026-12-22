# Workshop UI and error feedback handoff

Status: implemented; focused automated validation passed. This handoff records
the delivered behavior, compatibility decisions and remaining verification
limits.

## Outcome

Resolve the reported Workshop feedback without redesigning the application:
sort physical-component definitions alphabetically; capitalize the firearm
registration label; preserve the inventory viewport after a save; distinguish
disabled from loading states; show the recipe name, not its ID, in
shooting-session insufficient-stock errors;
and display the actual production validation error. Resolve the product by
ID and compare its numeric weight with the recipe's numeric bullet weight.
The capable Workshop UI requires new bullet products and product edits to have
an explicit positive weight in the same unit used by the recipe. The API
continues to tolerate omitted fields from older clients during rollout.

Assumptions: alphabetic sorting applies to active definitions in the component
form, without mutating the source array; “capital case” means English
“Register Firearm” while retaining a natural Italian translation. Inventory
scroll preservation applies to both inline and dialog saves. The shooting report requests the recipe name, not permission to bypass stock checks.

## Implementation and Validation

The request is implemented across the Workshop UI, shared contracts and the
owning server/domain path. The product's bullet weight is an explicit nullable
numeric value; existing MongoDB documents remain unknown until a user edits
them. The API distinguishes an omitted update field from an explicit `null`,
so old clients do not erase a known weight. New clients honor the server
capability flag, and tracked production requires explicit exact numeric
equality. Existing product ID/account/type/status/lot validation, the
same-product historical-edit exception, and untracked flows remain in place.
No product weight is inferred from its name.

The UI also sorts active physical-component definitions without mutating the
source list, uses “Register Firearm” with a natural Italian translation,
preserves the viewport while allowing successful inventory revalidation,
distinguishes idle-disabled from submitting controls, shows actual determinate
HTTP 400 details, and presents insufficient-stock errors with the recipe name
instead of its internal ID. The package's existing `ApiResponseError` export
identity is unchanged; the actual account-transport error has a separate
explicit export.

Focused validation completed:

- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --filter FullyQualifiedName~WorkshopServiceTests --no-restore`
  — passed, 39/39.
- From `frontend/`,
  `yarn workspace shooter-workshop.client test src/routes/submitProduction.test.ts src/routes/productionAllocations.test.ts src/routes/Inventory/action.test.ts src/routes/Firearms/EquipmentPanels.test.ts src/routes/ShootingSessions/feedback.test.ts src/routes/ShootingSessions/route.test.ts`
  — passed, 27/27.
- `cd frontend && yarn workspace shooter-workshop.client build` — passed
  (`tsc -b && vite build`), including after the final required-field copy and
  form validation changes.
- After tightening the bullet-weight fields to required in the capable UI,
  `yarn --cwd frontend workspace shooter-workshop.client test src/routes/Inventory/action.test.ts`
  passed (7 tests) and the Workshop build passed again.
- `cd frontend && yarn workspace @morwalpizvideo/models build` and
  `cd frontend && yarn workspace @morwalpizvideo/services build` — passed.
- `cd frontend && yarn workspace @morwalpizvideo/services test` — passed,
  20/20.

The .NET test run emitted existing package-audit warnings for
`Microsoft.Bcl.Cryptography` and `SixLabors.ImageSharp`, plus unrelated
compiler/package warnings. These were not changed as part of this work.
Browser captures and real desktop/mobile scroll/focus verification were not
performed; viewport restoration is covered by implementation logic but needs
manual browser verification. Downstream automatic broad validation remains
separate.

The changed implementation files are:

- Backend/contracts: `MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs`,
  `MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs`,
  `MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs`,
  `MorWalPizVideo.Domain/Workshop/WorkshopService.cs`, and
  `MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs`.
- Backend coverage: `MorWalPizVideo.BackOffice.Tests/Features/WorkshopServiceTests.cs`.
- Shared frontend contracts/transport: `frontend/fe-packages/models/src/workshop.ts`,
  `frontend/fe-packages/services/src/index.ts`,
  `frontend/fe-packages/services/src/workshopService.ts`, and its test.
- Workshop UI/actions/tests: `frontend/shooter-workshop.client/src/i18n.tsx`,
  `src/main.scss`, `routes/Dashboard/component.tsx`,
  `routes/Firearms/EquipmentPanels.tsx` and `component.tsx`,
  `routes/Inventory/action.ts`, `action.test.ts`, and `component.tsx`,
  `routes/ProductionForm.tsx`, `routes/ShootingSessions/component.tsx`,
  the new `routes/ShootingSessions/feedback.ts` and test,
  `routes/productionAllocations.ts` and test, `routes/submitProduction.ts`
  and test, and the new `routes/Firearms/EquipmentPanels.test.ts`.
- Documentation: this handoff and `docs/architecture/shooter-workshop.md`.

## Pre-implementation Findings

- [EquipmentPanels.tsx](../../frontend/shooter-workshop.client/src/routes/Firearms/EquipmentPanels.tsx)
  renders active definitions in incoming order. The same form handles create
  and edit; IDs, not labels, are submitted.
- [Firearms/component.tsx](../../frontend/shooter-workshop.client/src/routes/Firearms/component.tsx),
  [Dashboard/component.tsx](../../frontend/shooter-workshop.client/src/routes/Dashboard/component.tsx)
  and [i18n.tsx](../../frontend/shooter-workshop.client/src/i18n.tsx) use
  “Register firearm”.
- [Inventory/component.tsx](../../frontend/shooter-workshop.client/src/routes/Inventory/component.tsx)
  submits with fetchers and closes dialogs on success. Its
  [loader](../../frontend/shooter-workshop.client/src/routes/Inventory/loader.ts)
  creates a new deferred promise for the inventory and related records;
  [shared.tsx](../../frontend/shooter-workshop.client/src/routes/shared.tsx)
  renders it through Suspense/Await. Revalidation and content replacement are
  plausible causes of viewport movement, not a confirmed browser reproduction.
  The existing success reload is necessary for fresh stock and finance totals.
- [WorkshopService.ResolveConsumptionAsync](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs)
  groups requested quantities by recipe, consumes available batches in order,
  and rejects insufficient stock with an internal recipe ID. The
  [shooting action](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/action.ts)
  displays the returned message; its
  [loader](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/loader.ts)
  already loads recipes and batches. Actual affected account stock, requested
  quantities, and deployed state are unknown. The user explicitly requests the
  recipe name in this message instead of the internal ID.
- [ProductionForm.tsx](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx)
  disables submission when prerequisites are unmet or the fetcher is busy;
  its text says “Saving…” only when busy. No spinner is rendered in that
  button. However [main.scss](../../frontend/shooter-workshop.client/src/main.scss)
  assigns `cursor: wait` to every disabled button, plausibly explaining the
  reported loader cursor. Confirm the observed element and cursor in browser.
- The production request passes through
  [workshopService.ts](../../frontend/fe-packages/services/src/workshopService.ts)
  and [apiTransport.ts](../../frontend/fe-packages/services/src/apiTransport.ts).
  Account transport extracts Problem Details `detail` into its error messages.
  It throws its own `ApiResponseError`; the package
  [index.ts](../../frontend/fe-packages/services/src/index.ts) instead exports
  the distinct class from
  [apiService.ts](../../frontend/fe-packages/services/src/apiService.ts).
  Consequently [submitProduction.ts](../../frontend/shooter-workshop.client/src/routes/submitProduction.ts)
  tests against the wrong class and treats a real transport HTTP 400 as
  uncertain. The form then replaces its error with the generic uncertainty
  message. [Inventory/action.ts](../../frontend/shooter-workshop.client/src/routes/Inventory/action.ts)
  has the same class-identity mismatch. Existing production tests mock the
  exported class and therefore do not exercise the actual transport boundary.
- The reported HTTP 400 matches the explicit validation in
  [WorkshopInventoryService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs).
  The server compares the entire trimmed numeric product name to the current
  recipe snapshot's numeric weight; the UI
  [productionAllocations.ts](../../frontend/shooter-workshop.client/src/routes/productionAllocations.ts)
  filters by a similar rule. [Architecture](../architecture/shooter-workshop.md)
  defines this as a recordkeeping filter, not a safety assessment. The
  supplied recipe response identifies the affected recipe as
  “Allenamento”, version 2, with numeric `bulletWeight` 180. The same recipe
  ID and version appear in the reported production request. The user supplied
  the selected product response with the matching product ID and `name`
  `180gr`. The current server matcher rejects that name because it contains
  letters, despite the numeric weight matching. The current UI matcher also
  rejects it, so how the deployed selector offered this option is not yet
  established; stale client/data or deployment differences are hypotheses.
  The recipe model and response contain a numeric bullet weight, primer
  product ID and powder product ID, but **no bullet product ID**.
  Production already submits a bullet product ID, and the server resolves it
  within the account and checks that it is an active bullet product. It
  cannot compare that ID with a recipe's bullet product ID unless such a
  reference is introduced.
  Importantly, the current
  [WorkshopSupplyProduct](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs),
  [inventory product contracts](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs)
  and [TypeScript product](../../frontend/fe-packages/models/src/workshop.ts)
  have **no weight property**: `180gr` is only the product's name. The
  requested field must therefore be added; it cannot be read from this
  product's existing API response. The user confirmed that the name had been
  used for weight and that a real weight field is needed, especially for
  bullet products.
  The reported validation branch is reached before the new-operation commit;
  still check the operation/record before retrying when the same key has
  previously had a different or unknown outcome.

## Impacted Projects

- `shooter-workshop.client`: forms, localized copy, error presentation,
  viewport continuity, and focused UI/action tests.
- `@morwalpizvideo/services`: additive export of the actual account-transport
  error class and a boundary-level regression test. Existing consumers of
  the legacy export keep their current identity.
- `MorWalPizVideo.Models`, `MorWalPizVideo.Domain`, `MorWalPiz.Contracts`,
  `MorWalPizVideo.ServerAPI`, and `MorWalPizVideo.BackOffice.Tests`: persist,
  expose, validate and test product weight and legacy documents.
- `@morwalpizvideo/models` and `@morwalpizvideo/services`: expose the
  additive field, compatibility capability and product mutations.
- MongoDB and independently deployed clients: additive tolerant-read rollout;
  existing products require user-supplied weights, without automatic backfill.
- Other frontend workspace consumers: verify existing shared error exports are
  unchanged. No standalone tool is affected.

## Impact Matrix

| Area | Impact |
|---|---|
| Backend/API | Add product weight and compare numeric values after ID lookup; preserve account/type/lot checks. |
| Frontend/UI | Add product-weight entry and feedback; ordering, copy, viewport and cursor refinement. |
| Database/Data | Add nullable weight; tolerate old documents and require explicit user entry, without inferred backfill. |
| Contracts/Models | Add optional product weight and capability; preserve production product ID and existing snapshots. |
| Authentication/Authorization | Keep existing account isolation, cookie and CSRF behavior. |
| Validation | Require explicit equal numeric weights for new tracked production; preserve historical edit and untracked exceptions. |
| Cache | Preserve router revalidation and current data freshness. |
| Configuration/Secrets | None; do not copy private account data into fixtures or logs. |
| Logging/Telemetry | Use existing trace correlation, sanitized; no new sensitive logs. |
| Background Jobs | Not applicable. |
| Deployment/Operations | Server-first rollout and capability gating; old products need weight entered before new tracked production. |
| Backward Compatibility | Additive wire/data field; old-client updates preserve weight. Missing-weight production is an intentional behavior change requiring communication. |

## Reuse Opportunities

Reuse account transport Problem Details parsing, existing fetchers, i18n,
recipe and batch loader data, account-scoped APIs, dialog, Suspense conventions,
existing tests and idempotent mutation handling. Avoid another HTTP client,
manual stock changes, new global state or a second matcher without proof.

## Risks

| Rank | Risk and affected surface | Mitigation and verification signal |
|---|---|---|
| High | False certainty after a lost response could duplicate a production or inventory write. | Classify actual known 400 separately; retain keys and uncertainty for network/5xx/409; test a committed-but-response-lost retry. |
| High | Wrong or missing product weight misattributes inventory. | Require user-entered weight and exact numeric match, submit and validate the selected ID and its lots; test missing, mismatch, wrong-account and wrong-product cases. No name-based inference. |
| High | Legacy products have no weight and old clients cannot enter it. | Gate the new UI by server capability, communicate the restriction, preserve old document reads and old-client update semantics; verify rollout with both client versions. |
| High | Stock information can be stale or exposed across accounts. | Server remains authoritative and account-scoped; verify races, cross-account rejection and offline behavior. |
| Medium | Preserving scroll suppresses fresh inventory, loses focus or moves the user after navigation. | Keep revalidation, test inline/dialog saves, long pages, keyboard and intentional navigation in a real browser. |
| Medium | Changing a shared error class breaks other clients. | Add a separate export; test existing legacy identity and account transport with real response objects. |
| Medium | A reported insufficient-stock error represents a real shortage rather than a UI bug. | Compare requested grouped totals with live batches; retain explicit rejection and provide a useful explanation. |
| Low | Client/server rollout differs from source. | Record versions and monitor sanitized failure rates; independently roll back client and any proven server change. |

## Technical Debt

Two independently defined API error classes have overlapping names and cause
other Workshop and frontend consumers to use potentially incorrect
`instanceof` checks. Fix the two requested mutation classifiers narrowly;
audit and unify remaining consumers separately, with explicit compatibility
review. Deferred-loader scroll behavior is a hypothesis pending browser proof.
The name-based product filter is recordkeeping rather than validation of
physical compatibility; the requested numeric field corrects the data model
but does not establish physical compatibility or safety.

## Testing Strategy

- Shared service: real account HTTP Problem Details 400 with empty field errors
  retains `detail`, HTTP status and the exported account error identity;
  legacy export remains unchanged.
- Production/inventory actions and components: actual 400 shows detail and is
  not uncertain; network loss, 5xx and 409 remain uncertain; retained key is
  reused for the same uncertain request. Confirm success reset and that a
  failed validation leaves the draft visible.
- Inventory browser: inline and dialog success, rejected save, real pending
  revalidation, updated stock/totals, scroll and focus stability, and user
  navigation during a pending request.
- Definitions and labels: case/accent-aware ordering, archived entries omitted,
  stable selection, English and Italian rendering.
- Shooting: insufficient, exact and sufficient stock; grouped rows, the
  “Allenamento” name in place of its ID and unknown-recipe fallback,
  concurrent stock changes, offline queue, no extra
  writes on rejection, keyboard and accessible error announcement.
- Backend/contract and frontend: product named `180gr` with explicit weight 180
  is accepted by ID for recipe weight 180; reject unequal and missing weights
  with actionable feedback. Verify decimals and units, unchanged ID after
  rename, wrong-account/type, archived IDs, mismatched lots, historical edit
  exception, idempotent retry, snapshots, lot effects and untracked supplies.
- Production selector: show only active products whose stored numeric weight
  matches the chosen recipe; switching recipes clears an incompatible product
  and its allocations. Missing recipe/product weights provide guidance rather
  than appearing as matches; preserve the existing historical edit exception.
- Compatibility: old Mongo documents without weight, explicit user update,
  old-client omitted-field update preserving a known weight, new client against
  old server, and server-first rollout without inferred data backfill.
- Browser: desktop/mobile, zoom, keyboard/focus, screen reader and
  reduced-motion; compare disabled cursor versus genuinely pending request.

## Migration And Rollback

Use additive nullable Mongo/API fields with tolerant reads. Do not populate
legacy values from names: users enter verified weights as needed. Deploy the
capability-bearing server before the client; note that old clients cannot
enter weights and that new tracked production is blocked when weight is
missing. Rolling back the server may reinstate name-based rejection; do not
rely on an older server to preserve newly stored fields during updates without
verifying its replacement behavior. Retain records and idempotency keys; plan
recovery for stored weights before any rollback. SQLite, auth, cache and
configuration migrations are not applicable.

## Open Questions

- Why did the deployed selector offer `180gr` despite the current UI matcher?
  Confirm browser/client and server versions and the inventory response used.
- Recipe and product weights are compared as exact numeric values; the product
  form tells users to use the same unit as the recipe. No unit conversion is
  performed, and the existing recipe contract does not encode a unit.
- Does the shooting failure reflect a real current shortage, a stale
  projection, duplicate requested rows, or another reproducible defect?
- Which inventory save and scroll container reproduce the jump, and does it
  occur on successful revalidation, error, or both?
