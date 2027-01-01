# Shooter Workshop custom product types: specification and implementation handoff

**Status:** Implemented; rollout remains gated by `EnableWorkshopCustomSupplyTypes` (off by default).

## Outcome

Let each signed-in Workshop user define reusable, personal inventory product types while retaining Primer, Bullet, Powder, Case, and Commercial ammunition as unchanged defaults. A custom type has a name and an explicit inventory behavior; its name must never implicitly grant a built-in type's special meaning.

**Assumptions for review:** Custom types are private to one public account, are used for inventory and purchasing only, and do not become recipe or production inputs. Creating a type, not editing or deleting one, is the requested first release. If a custom type must participate in recipe or production workflows, that is a separate domain and contract decision, not an automatic consequence of its stock behavior.

## Current Evidence

- [Workshop architecture](../architecture/shooter-workshop.md) describes online-only, account-owned inventory, purchase snapshots, finance, and the five existing types. Its current enum-only decision must be superseded explicitly if this proposal is accepted.
- [Inventory component](../../frontend/shooter-workshop.client/src/routes/Inventory/component.tsx) hardcodes the type selector, package inputs, weight field, lot labels, count corrections, and empty/reopen controls. [Inventory action](../../frontend/shooter-workshop.client/src/routes/Inventory/action.ts) independently hardcodes valid types and payload validation.
- [Workshop entities](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs) persist a supply-type enum on each product, plus purchase/lot quantities and package metadata. [Inventory service](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs) validates enum values and uses type-specific purchase, lot, stock, status, and financial rules.
- Built-in rules are not interchangeable:

  | Built-in | Purchase and lots | Stock controls | Partial consumption cost |
  | --- | --- | --- | --- |
  | Primer, Bullet | Individual units, optionally package count × units; one lot | Physical count | Attributed from recorded consumption |
  | Powder | Quantity creates one lot per package | Empty/reopen each package | Purchase amount |
  | Case | Quantity creates one counted lot with item count | Count and empty/reopen | Purchase amount |
  | Commercial ammunition | Quantity creates one lot per package | Empty/reopen each package | Not included |

  Bullet alone has explicit weight and its separate matching rules. See [inventory service](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs) and [Workshop architecture](../architecture/shooter-workshop.md).
- There is a directly relevant existing mismatch: the UI includes Commercial ammunition in `selectedProductUsesPackages`, but the server accepts package-count/units-per-package inputs only for Primer and Bullet. With package support advertised, that UI path submits a request the server rejects. The compatible correction is to present Commercial ammunition's existing quantity-per-package flow, not change its server-side stock representation.
- [Recipes](../../frontend/shooter-workshop.client/src/routes/Recipes/component.tsx), [production form](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx), [production submit](../../frontend/shooter-workshop.client/src/routes/submitProduction.ts), and [inventory service](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs) require exact built-in kinds; the dashboard computes built-in unit totals. These checks must remain semantically restricted to built-ins.
- [Workshop controller](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs) exposes versioned account-authenticated inventory endpoints and checks CSRF on mutations. [Workshop contracts](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs) and [shared TypeScript models](../../frontend/fe-packages/models/src/workshop.ts) define their representations. [Workshop service](../../frontend/fe-packages/services/src/workshopService.ts) rejects any unrecognized product type, so an additive capability flag alone does **not** make new product values safe for an old browser.
- [Workshop repository](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs) scopes reads by account and owns the Workshop index manifest; [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md) documents idempotency, ledger projections, and accepted multi-document interruption risks. Inventory is not part of offline snapshots.

## Proposed Design

### Type identity and lifecycle

- Add an account-owned **custom product type definition** with stable ID, account ID, trimmed display name, normalized uniqueness key, immutable inventory behavior, and creation timestamp. Define a finite server-owned behavior enum; do not allow arbitrary flags or executable formulas.
- Default types remain virtual, built-in choices, not per-account copies. Their IDs/legacy wire values, translations, storage meaning, and specialized behavior stay unchanged. Display default options first, followed by personal types; select Primer initially as today.
- A custom name is required, 1–80 characters after trimming, and normalized consistently by the server using Unicode normalization plus invariant case folding for duplicate checks. Enforce uniqueness per account with a Mongo unique index, including concurrent creates; reject a duplicate with a useful conflict. Compare against reserved canonical built-in identifiers and their English labels, case-insensitively. Translated built-in labels are presentation, not reserved identifiers. Same custom name in another account is permitted.
- Definitions are immutable and cannot be deleted, renamed, or archived in this release. Explain the permanent behavior choice before save. This preserves historical interpretation and avoids reference races; lifecycle management is a separate feature. Products retain their existing edit, archive, and delete rules. A definition by itself does not create a product or stock.
- Persist a new explicitly distinguished `Custom` supply kind on custom products and a required `customTypeId` reference to the same account's definition. Append the enum member without changing existing numeric values. Built-in documents need no new field or backfill. Reject missing, foreign, or unknown definitions; reject `customTypeId` on built-ins. An explicit custom kind avoids impersonating Primer/Bullet/etc. while still reusing existing products, purchases, lots, operations, and replay.
- The new API projection supplies the custom type ID, user-entered name, and resolved behavior, alongside product data. Default type labels use the existing translation system; custom names are rendered as ordinary escaped user text, never passed through the translation lookup. Both product creation and product management return the expanded representation.

### Behavior profiles

Offer a required behavior choice when defining a custom type, with examples explaining stock controls rather than implying material or technical suitability. The server is authoritative and resolves the persisted profile; neither client-provided flags nor the type name determine behavior.

The type never stores a package size or a package count. A profile only determines how stock is recorded. For packaged counted units, the user enters both values separately for **each purchase**; different brands, products, or purchases of the same product can therefore have different package sizes. Each purchase and its lot retain their own values, so later purchases cannot change historical quantities or costs. The existing Primer and Bullet types already store package details per purchase and lot.

| Profile | Purchase input and persisted lots | Stock controls | Cost policy |
| --- | --- | --- | --- |
| Counted units | Positive individual-unit quantity; one counted lot | Physical count with reason | Included in purchase spending only |
| Packaged counted units | Package count and units per package; one counted lot storing both and total units | Physical count with reason | Included in purchase spending only |
| Individual packages | Positive package quantity; one lot per package | Empty/reopen per package | Included in purchase spending only |
| Counted stock with status | Positive quantity; one lot and item count | Physical count plus empty/reopen, matching Case stock semantics | Included in purchase spending only |

- Keep all current numeric limits, safe-integer and checked multiplication rules, monetary validation, revision checks, idempotency, allocation of total price across lots, and replay semantics applicable to the corresponding stock behavior. Reject mixed quantity and package fields, unsupported operations, and invalid or missing values on the server even when the UI hides them.
- Custom products have no bullet-weight field and are not eligible in built-in recipe or production selectors, server validation, production allocations, bullet-weight matching, or built-in dashboard counts, regardless of profile or label. Other built-in historical behavior remains unchanged. This system records user-entered information; it does not assess or recommend technical suitability.
- Custom spending is recorded with all other purchase spending by currency. Do **not** include custom purchases or manual corrections in partial consumption costs: there is no supported automatic consumption fact for custom types. Do not silently infer consumption, merge currencies, or claim complete cost accounting. The profile does not inherit Powder/Case cost treatment.
- Resolve profile once through a shared domain policy for every purchase, status, adjustment, display and cost branch; expose sufficient typed metadata to the frontend so it has one equivalent rendering policy rather than scattered name comparisons. Existing defaults use the current behavior mapping, including Case's special item count. Unknown or inconsistent definitions are explicit errors, never silently treated as a default.

### Interaction and compatibility

- In Inventory, add a clearly labelled “Add product type” flow next to the product type selector. Collect name and profile, describe its resulting purchase and stock controls, show validation/error/success states, and select the new type after confirmed creation. On an uncertain save, preserve the idempotency key and require reload/inspection before retry, following existing inventory behavior. Creating the type is separate from saving a product.
- Product and lot tables, purchase selector, edit/archive dialogs, and responsive views show the personal type name and the chosen controls. Unsupported custom-only controls never appear on built-in products. Correct the existing Commercial ammunition form to submit the server-supported package quantity.
- The API exposes an explicit opt-in inventory representation, for example a version selector on the existing inventory read and relevant product mutation routes, plus a capability indicating this representation is supported. Requests without that opt-in retain the old format **only while the account has no custom products**. Once any custom product exists, legacy inventory reads and attempted custom-product mutations must return an explicit update-required conflict, not an unknown enum, hidden products, incomplete totals, or a mislabeled product. Updated clients surface the error with a reload/update instruction. This deliberately sacrifices stale-client inventory access rather than reporting unsafe or incomplete data; the old Dashboard/recipe/production surfaces that depend on the inventory read may also be affected. Treat this as a release approval gate.
- The new client verifies the capability before offering creation. Against an older server that ignores the selector or lacks the capability, it uses existing built-in behavior and hides the feature. Unknown new profiles or broken references cause visible errors. The query selector must be used consistently by inventory consumers and any mutation returning a custom product; do not rely on the flag alone to protect an old client.
- Server-side, gate custom creation with a rollout switch initially off. Deploy compatible API instances and frontend first; enable only after confirming all serving instances understand the new persisted kind and the index exists. A cached old PWA remains subject to the explicit legacy conflict. Document the required client refresh and ensure inventory/API responses are not cached as shared or offline data.

### UX direction

This is an **Operate**-mode refinement of the existing Inventory surface, not a redesign. Preserve its forms, dialog patterns, translations, and stock-control conventions. No `PRODUCT.md` or `DESIGN.md` exists in the Workshop workspace; the existing interface is the visual authority. During implementation use the installed Impeccable `shape` workflow to confirm the interaction and `harden` for errors and accessibility, without creating unrelated design artifacts. Capture desktop and narrow-mobile evidence for type creation, each profile's purchase/lot controls, validation and uncertain-save states; check keyboard/focus, visible labels, screen-reader feedback, contrast, overflow, and English/Italian UI text.

## Impacted Projects

- **Models:** custom definition, product reference, enum and collection name.
- **Domain:** account-scoped definition persistence, policy resolution, inventory validation, stock, finance, activity, mocks and indexes.
- **Contracts and ServerAPI:** account-owned definition/create API, negotiated inventory contracts, capability, mutation guards, CSRF and validation.
- **Shared frontend models/services:** typed default/custom distinction, normalized responses, capability-aware requests, shared API endpoints and tests. Verify all consumers; the current Workshop-specific consumers found are in the Workshop client.
- **Shooter Workshop client:** Inventory, translations and shared inventory consumers; preserve Dashboard, Recipes and production behavior.
- **BackOffice.Tests:** focused Workshop service, endpoint, persistence and replay coverage. BackOffice's central Mongo index operations are an operational surface, not the feature owner.
- **AppHost, CI/deployment and PWA:** verify existing independently deployed ServerAPI and Workshop release sequence, asset refresh and index initialization; no new application or deployment topology is proposed.
- **Other projects and standalone tools:** no intended behavior change; shared-package consumers require build/compatibility verification.

## Impacted Files

### Modify

- [Workshop entities](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs) and [collection constants](../../MorWalPizVideo.Models/Constraints/DbCollections.cs): definition and product persistence.
- [Workshop inventory service](../../MorWalPizVideo.Domain/Workshop/WorkshopInventoryService.cs), [Workshop service](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs), [Workshop repository](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs), and [primary mock scenario](../../MorWalPizVideo.Domain/Scenarios/PrimaryScenario.cs): profile policy, account-scoped creation, operations, historical labels, mock behavior and indexes. Update [replay](../../MorWalPizVideo.Domain/Workshop/WorkshopReplay.cs) only if its existing generic lot behavior needs adaptation.
- [Workshop contracts](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs) and [Workshop controller](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs): opt-in wire contract, capability, definition creation, ownership, CSRF and conflict handling.
- [Shared Workshop models](../../frontend/fe-packages/models/src/workshop.ts), [model exports](../../frontend/fe-packages/models/src/index.ts), [Workshop API service](../../frontend/fe-packages/services/src/workshopService.ts), [service exports](../../frontend/fe-packages/services/src/index.ts), and [frontend endpoints](../../frontend/fe-packages/services/src/endpoints-frontend.ts): explicit contracts and service routing.
- [Inventory component](../../frontend/shooter-workshop.client/src/routes/Inventory/component.tsx), [action](../../frontend/shooter-workshop.client/src/routes/Inventory/action.ts), [loader](../../frontend/shooter-workshop.client/src/routes/Inventory/loader.ts), and [translations](../../frontend/shooter-workshop.client/src/i18n.tsx): creation and behavior-driven inventory UI.
- Existing focused tests: [Workshop service tests](../../MorWalPizVideo.BackOffice.Tests/Features/WorkshopServiceTests.cs), [shared service tests](../../frontend/fe-packages/services/src/workshopService.test.ts), [Inventory action tests](../../frontend/shooter-workshop.client/src/routes/Inventory/action.test.ts), and relevant recipe/production tests.

### Add

- A focused Inventory component test alongside the existing Inventory tests.
- Definition endpoint/account-isolation and Mongo-index integration tests in the existing backend test project, using its established fixture pattern. Add a dedicated behavior policy file only if extraction improves reuse across current service branches.

### Generated/Migration

- No application-data backfill. Add the definition collection and account/normalized-name unique index to the existing index manifest and deployment initialization process; verify provider support and index installation before activation.

### Documentation

- Update [Workshop architecture](../architecture/shooter-workshop.md) and [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md) when accepted and implemented. Update this handoff with actual changes, verification, rollout and residual risks.

### Verify Only

- [Dashboard loader](../../frontend/shooter-workshop.client/src/routes/Dashboard/loader.ts), [online inventory helper](../../frontend/shooter-workshop.client/src/routes/onlineInventory.ts), [Recipes action](../../frontend/shooter-workshop.client/src/routes/Recipes/action.ts), [production form](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx), [production submit](../../frontend/shooter-workshop.client/src/routes/submitProduction.ts), and existing production/recipe tests.
- [Workshop client deployment](../../.github/workflows/deploy-shooter-workshop-client.yml), [AppHost](../../MorWalPizVideo.AppHost/Program.cs), [frontend workspace manifest](../../frontend/package.json), and [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md): independent deployments, shared builds, PWA and ledger assumptions.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | New account-scoped type creation, negotiated read shape, custom behavior policy and old-client guard. |
| Frontend/UI | Type creation, profile selection, type-aware purchase and stock controls, explicit stale-client and save states. |
| Database/Data | New definitions and index; additive custom product reference and enum value; no old-record rewrite. |
| Contracts/Models | Add explicit custom identity, immutable profile, capability, and versioned representation; retain existing built-in wire values. |
| Authentication/Authorization | Existing public-account cookie and CSRF; account ID is server-derived, references checked within account. |
| Validation | Name/profile/ownership validation, uniqueness, package arithmetic, unsupported actions, optimistic concurrency and idempotency. |
| Cache | Inventory remains online-only and outside offline snapshots; no new output cache or shared tag. Verify PWA update behavior. |
| Configuration/Secrets | Rollout switch defaults off; no secrets or credentials added. |
| Logging/Telemetry | Existing structured error patterns; log rollout/index failures and invalid references without personal names or inventory data. |
| Background Jobs | None; index initialization uses the existing operational mechanism. |
| Deployment/Operations | Deploy compatible API everywhere, provision unique index, deploy client, verify stale-client handling, then enable writes. |
| Backward Compatibility | Old data and default contracts remain; old clients are explicitly blocked for accounts with custom products. Older server binaries are unsafe after custom writes and must not serve that database. |

## Reuse Opportunities

Reuse account-derived identity and CSRF, account repository filters, Workshop operations and lot projections, purchase and adjustment validation, existing revision and uncertainty handling, shared services/models, inventory forms/dialogs, translations, and test fixtures. Extract shared stock-behavior policy instead of copying conditionals; keep default eligibility checks explicit.

## Risks

1. **High — stale client/server:** unknown kinds break old normalizers or older binaries misinterpret persisted records. Mitigation: opt-in representation, explicit legacy conflict, feature switch and no old binaries after activation. Verify with old-client/new-server and rollback tests.
2. **High — stock/data integrity:** incorrect profile resolution, package arithmetic, replay or partial multi-document writes can misstate quantities/costs. Mitigation: immutable profiles, centralized policy, existing ledger and uncertainty protections. Verify all four profiles, overflow, replay and interrupted writes.
3. **High — account isolation:** guessed type or product IDs could cross account boundaries. Mitigation: resolve every definition and product under the authenticated account, enforce CSRF. Verify cross-account read/create/reference/mutation denial.
4. **Medium — semantic leakage:** a user-defined name or count profile could enter a built-in-only selector or server path. Mitigation: explicit custom discriminator and server checks. Verify lookalike names and forged IDs are rejected.
5. **Medium — financial interpretation:** treating purchases as consumption would distort totals. Mitigation: custom spending only; regression-test per-currency totals and legacy cost rules.
6. **Medium — concurrent creation:** duplicate names or retries may create competing definitions. Mitigation: unique index, stable idempotency identity and defined conflict handling. Verify simultaneous requests and changed-payload retries against Mongo and mock.
7. **Medium — rollout/index failure:** enabling writes before index installation or while old instances serve can corrupt the compatibility boundary. Mitigation: explicit operational gate and monitoring. Verify actual provider and all instance versions before enablement.
8. **Low — external-service dependency:** no new external service is required; Mongo/provider availability remains an existing operational dependency.

## Technical Debt

- The Commercial ammunition UI/server package mismatch is directly coupled and must be fixed in this scope without altering its server representation.
- Existing product deletion's reference scan is not atomic across concurrent writes; preserve the documented limitation, prefer product archive, and do not extend hard deletion to definitions.
- Existing inventory multi-document writes are not transactional; preserve idempotency/reconciliation and expose uncertain outcomes rather than claiming atomicity.
- Legacy client availability after custom products are created is an explicit tradeoff, not solved by normalizing unknown types. Broader offline support, arbitrary profile editing, configurable costing, recipe integration, type rename/delete, and application-wide redesign are out of scope.

## Implementation Roadmap

1. **Complete — Compatibility and storage:** appended the custom discriminator without changing existing enum values; added immutable account-owned definitions, normalized-name uniqueness, scoped product references, and idempotent create behavior.
2. **Complete — Domain behavior:** implemented the four fixed custom profiles, purchase/lot snapshots, custom-only spending, and strict separation from built-in recipe/production behavior.
3. **Complete — Contract boundary:** added representation negotiation, capability reporting, CSRF-protected account-scoped type creation, legacy-client conflicts, and the disabled-by-default rollout switch.
4. **Complete — Shared client:** added custom type contracts, normalization, endpoints, and representation-2 requests.
5. **Complete — Inventory UI:** added type creation and profile-specific purchase/stock controls, localized labels, and corrected Commercial ammunition package input while preserving built-in defaults.
6. **Complete — Focused validation and documentation:** updated Workshop architecture and ADR and ran the focused checks recorded below. Production enablement, real-Mongo verification, and responsive visual capture remain release gates.

**Completion boundary:** Custom type creation and inventory management described above, with defaults preserved and compatibility safeguards proven. Do not implement type editing/deletion, offline inventory, recipe/production integration for custom kinds, or unrelated refactoring. An independent post-validation code review is warranted because persistence, compatibility, security and stock accounting cross several boundaries; the user decides whether to request it.

## Implementation Record

- Custom behavior is immutable per definition: counted units; packaged counted units; individual packages; or counted stock with status. Package size is intentionally not a type property. Each applicable purchase and lot stores its own package count and units per package, so brands and later purchases may differ.
- Existing built-in types remain the defaults and retain their existing behavior. Custom products are inventory/purchasing-only; they do not enter recipe/production selectors or built-in dashboard counters. Custom purchases affect spending but are excluded from partial-consumption cost attribution.
- Persistence and domain ownership live in Models/Domain; the ServerAPI owns account-scoped authenticated endpoints, CSRF, feature gating, compatibility negotiation and conflict responses; Contracts and shared frontend packages carry the negotiated shape; the Shooter Workshop inventory route owns the creation and profile-specific UI.
- The unique account/name index is included in the Workshop index manifest, with mock/service coverage. There is no backfill or inferred profile for existing records.
- Architecture decisions are recorded in [Workshop architecture](../architecture/shooter-workshop.md) and [ADR-027](../architecture/adr/ADR-027-shooter-workshop-immutable-ledger-reconciliation.md).

## Testing Strategy

- **Unit/service:** all five built-ins remain unchanged; four custom profiles have the specified lot counts, quantities, controls, status transitions and spending; Case item count and existing per-package rounding remain correct. Check zero, missing, mixed, overflow, maximum, revision conflict and invalid profile cases.
- **Package variation:** record purchases with different package sizes for different brands and for the same product; each purchase and lot must retain its own package count, units per package, total units and cost after later purchases.
- **Idempotency/replay:** identical and changed create retries; duplicate names and simultaneous creates; purchase/adjust/status retries, interrupted writes and replay projections; old operation hashes and history unaffected.
- **Integration/contract:** authenticated account-derived ownership; missing/invalid CSRF, cross-account IDs, forged profiles and custom IDs rejected; missing/unknown definition is explicit. Check actual Mongo serialization, unique index and duplicate-key translation, including mock parity.
- **Compatibility:** old data without custom fields; old client/new API before and after custom product creation; new client/old API; new client/new API with switch on/off; cached old PWA; custom mutation response normalization. Verify old-client conflict appears rather than incomplete stock or totals.
- **Component/action:** selection persists after definition creation, labels are not translated, all profile-specific fields and controls appear appropriately, default Bullet weight stays exclusive, Commercial ammunition uses supported quantity, offline and uncertain outcomes are visible, malformed submissions fail.
- **Domain boundary:** lookalike custom names and all profiles remain excluded from built-in recipe/production selections, server validation and dashboard totals; existing historical workflows remain valid.
- **End-to-end/accessibility:** create a definition, product and purchase; correct or empty/reopen as appropriate; verify spending, refresh and account isolation. Check mobile/desktop layout, keyboard/focus, error announcement and English/Italian. No external integration test is needed.

## Validation Record

- Backend Release build succeeded.
- Focused Workshop backend tests passed: 89 tests, covering service behavior, index operations and authenticated custom-type endpoint/compatibility cases.
- Follow-up BSON mapping regression test and authenticated custom-type endpoint test passed: 2 tests. The custom definition now uses the inherited `BaseEntity.CreationDateTime`, avoiding a duplicate BSON element mapping.
- Shared frontend service tests passed: 137 tests across 14 files. Workshop service tests are included (22 tests).
- Shooter Workshop client tests passed: 159 tests across 37 files, including the inventory custom-type component and action.
- Shared models and services builds and the Shooter Workshop production build succeeded.
- No live MongoDB integration was run; unique-index behavior was covered through the index manifest and mock/service path. No browser screenshot or desktop/mobile visual capture was performed. Those remain rollout verification items, not evidence of a failing automated check.
- Build output included existing dependency vulnerability/NU1510 warnings and unrelated nullable warnings. The frontend tests emitted existing-style hydration warnings and expected error-path logs; all tests passed.

## Migration And Rollback

- **MongoDB:** existing products remain untouched and resolve to built-ins; no backfill or inferred profiles. Before feature activation, provision and verify the unique account/name index with the established index initialization. New documents and custom products are forward-only until a separately designed export/conversion exists.
- **Deployment order:** compatible server to all instances with writes off → index verified → compatible client and PWA refresh path → exercise legacy conflict and capability → explicitly enable writes and monitor validation, index and projection errors. Reversing client deployment alone leaves old browsers blocked for affected accounts.
- **Rollback:** before any custom writes, disable the switch and roll back normally. After custom products exist, disable **new custom writes** but retain a compatible server that can read, project and explicitly protect them; do not roll back to the older binary or delete/convert records. Preserve existing custom reads on the compatible server. Restore service with a forward fix; any destructive migration or data recovery needs a separately reviewed plan and user approval.
- **API/auth/cache/config:** built-in contract remains available subject to the stated old-client gate. Existing account and CSRF behavior is unchanged; no cache migration or secret migration. Keep the rollout switch off if health, index, instance-version or compatibility evidence is missing.

## Open Questions

1. Is inventory-only custom typing sufficient, or must custom types be selectable in recipe/production workflows? The latter needs an explicit separate specification and safety/domain review.
2. Is the old-client update-required conflict acceptable after a user creates a custom product, including temporary loss of inventory-dependent screens until refresh?
3. Are the four proposed stock profiles and purchase-spending-only cost policy the intended choices? The behavior cannot be changed after a definition is created in this release.
