# Workshop recipe feedback fixes

Status: client fixes implemented; the reported API 500 remains for manual
exception review.

## Outcome

Recipe statuses are normalized at the shared Workshop API-service boundary,
so numeric `Active`/`Archived` values arrive in the client as strings.
Archived details no longer render an add-entry button; blank recipe notes are
omitted. Opening a recipe keeps the URL selection but loads its journal through
a separate router resource, without revalidating the Ammunition page resources.
The notes change applies to the read-only recipe detail, not editable fields or
journal table columns.

The journal HTTP 500 was deliberately not changed. Its exception and index
state remain for the user to verify manually.

## Implemented Changes

- [workshopService.ts](../../frontend/fe-packages/services/src/workshopService.ts)
  normalizes numeric 0/1 and existing `Active`/`Archived` string statuses for
  list, detail, create, and update responses. Unknown values throw explicitly.
- [workshopService.test.ts](../../frontend/fe-packages/services/src/workshopService.test.ts)
  verifies all recipe response paths and rejects unknown statuses.
- [Recipes/component.tsx](../../frontend/shooter-workshop.client/src/routes/Recipes/component.tsx)
  hides journal creation for archived recipes, omits blank notes, and fetches
  journal data independently from the page loader.
- [recipeJournalResource.ts](../../frontend/shooter-workshop.client/src/routes/recipeJournalResource.ts)
  owns the selected recipe journal request and returns visible errors without
  replacing the rest of the page.
- [config.tsx](../../frontend/shooter-workshop.client/src/routes/config.tsx)
  registers the resource route.
- [Ammunition/loader.ts](../../frontend/shooter-workshop.client/src/routes/Ammunition/loader.ts)
  skips page revalidation for tab/recipe selection and journal submissions;
  [Ammunition/component.tsx](../../frontend/shooter-workshop.client/src/routes/Ammunition/component.tsx)
  no longer passes journal data through the page loader.
- [component.test.tsx](../../frontend/shooter-workshop.client/src/routes/Recipes/component.test.tsx)
  and [route.test.ts](../../frontend/shooter-workshop.client/src/routes/Ammunition/route.test.ts)
  cover the intended UI and router regressions.
- [config.test.tsx](../../frontend/shooter-workshop.client/src/routes/config.test.tsx)
  includes the `resources/recipes/:recipeId/journal` resource route in the
  protected-shell route list and asserts it is a lazy, element-less route.
- [index.ts](../../frontend/fe-packages/models/src/index.ts) exports the
  existing `DeleteWorkshopShootingSessionRequest` type required by the
  in-progress shared service source, allowing the shared package build to
  complete.

## Validation

- `yarn --cwd frontend workspace @morwalpizvideo/services test src/workshopService.test.ts`
  — passed, 17 tests.
- `yarn --cwd frontend build:models && yarn --cwd frontend workspace @morwalpizvideo/services build && yarn --cwd frontend workspace shooter-workshop.client build`
  — passed.
- `npx vitest run` in `frontend/shooter-workshop.client` — passed, 31 files /
  117 tests. `npx tsc -p tsconfig.app.json --noEmit` — passed.
- The earlier `[vitest] Manual mocks require a factory function` error was a
  stale local install only: `frontend/node_modules/vitest/node_modules/@vitest/mocker`
  contained 2.1.9 instead of resolving the hoisted 3.2.6. A clean
  `yarn install --frozen-lockfile` does not produce that folder, so CI is
  unaffected. Local repair: delete `frontend/node_modules/vitest` and rerun
  `yarn install --frozen-lockfile --check-files`.
- CI's real failures were two test-only defects fixed here: the route-list
  assertion missed the new journal resource route, and the no-reload test
  queried the recipe button synchronously although its route loader renders
  the element asynchronously (now `findByRole`).
- No authenticated browser capture was run. The new route and rendering are
  build-verified, but visual behavior still needs browser verification.

## Current Evidence

- [WorkshopEntities.cs](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs)
  defines `Active` as enum value 0 and `Archived` as 1, with new recipes
  defaulting to active. [Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs)
  registers [EnumStringCompatJsonConverterFactory.cs](../../MorWalPizVideo.Models/Converters/EnumStringCompatJsonConverterFactory.cs),
  which writes numeric enums. The recipe endpoints return entities directly.
  [workshop.ts](../../frontend/fe-packages/models/src/workshop.ts) instead
  declares string statuses, and [Recipes/component.tsx](../../frontend/shooter-workshop.client/src/routes/Recipes/component.tsx)
  compares them to `Active`. Thus a numeric active status is misidentified as
  archived. The production selector has the same mismatch; the shooting
  selector already recognizes both representations.
- Before the client fix, the archived journal button was disabled but still
  rendered, and blank recipe notes showed a label with `Not set`.
- Before the client fix, selecting a recipe revalidated the main Ammunition
  loader and recreated its deferred resources. Selection now uses the separate
  journal resource described above; actual deployed browser behavior remains
  unverified.
- Journal GET reaches [WorkshopController.cs](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs),
  then [WorkshopService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs)
  and the account-and-recipe query in
  [WorkshopRepository.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs).
  Existing [endpoint tests](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountEndpointTests.cs)
  exercise the mock-backed success path, not the production Mongo query.
  The reported 500 is not reproduced or explained by available source evidence;
  its server exception and deployed environment remain unknown.
- The supplied response contains the generic production exception-handler
  title, `An unexpected error occurred`, and trace ID
  `00-88d9e28b08371b3681819050707d9bdf-fcd44a2f94e1ad43-03`.
  This confirms an unhandled server failure, not its cause. Correlate ServerAPI
  exception telemetry with trace ID `88d9e28b08371b3681819050707d9bdf`.
  The journal query index is declared as
  `ix_workshop_recipejournal_account_recipe_date` under manifest key
  `recipejournal.account_recipe_date`, and BackOffice includes the Workshop
  manifest in its index operations. Its presence in the deployed database is
  unverified. Missing indexes usually affect performance on native MongoDB;
  some Mongo-compatible providers enforce sort-index requirements and may
  reject this query. Verify the actual provider and exception before attributing
  this failure to startup indexing.

## Deferred API 500 Investigation

- The API error has not been attributed to an index or backend operation.
  Correlate a sanitized server exception with the supplied trace ID; determine
  whether failure occurs during recipe lookup, Mongo query/sort,
  deserialization, contract projection, or elsewhere. Reproduce the actual
  failure with the Mongo-backed repository or the relevant dependency, add a
  regression test, and fix only the evidenced cause. Do not turn failures into
  empty journals or weaken account isolation.
- UI direction: **Operate**, refinement rather than redesign. No Workshop
  PRODUCT.md or DESIGN.md was found; existing Workshop UI remains the
  authority. The implementation preserves that UI. Authenticated browser,
  desktop/mobile, and keyboard/focus verification remain pending.

## Impacted Projects

- `@morwalpizvideo/services`: normalize recipe responses.
- `shooter-workshop.client`: details, journal resource routing, selection and
  regression coverage; verify production and shooting consumers.
- ServerAPI, Domain and BackOffice.Tests: investigate the journal failure;
  modify the owning layer only if runtime evidence requires it. Backend tests
  cover the actual failure and existing authentication boundaries.
- Models, Contracts, database, deployment and other frontend consumers:
  verify compatibility; no intentional contract or infrastructure change.

## Impacted Files

### Modify

- [workshopService.ts](../../frontend/fe-packages/services/src/workshopService.ts)
  and [workshopService.test.ts](../../frontend/fe-packages/services/src/workshopService.test.ts):
  response normalization and wire-shape regression tests.
- [Recipes/component.tsx](../../frontend/shooter-workshop.client/src/routes/Recipes/component.tsx)
  and [component.test.tsx](../../frontend/shooter-workshop.client/src/routes/Recipes/component.test.tsx):
  status-dependent actions, notes, journal feedback and accessible dialog.
- [Ammunition/loader.ts](../../frontend/shooter-workshop.client/src/routes/Ammunition/loader.ts),
  [Ammunition/component.tsx](../../frontend/shooter-workshop.client/src/routes/Ammunition/component.tsx),
  [Ammunition/route.test.ts](../../frontend/shooter-workshop.client/src/routes/Ammunition/route.test.ts)
  and [config.tsx](../../frontend/shooter-workshop.client/src/routes/config.tsx):
  isolated journal loading and navigation revalidation.
- [ShootingSessions/component.tsx](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/component.tsx):
  verify the existing numeric-status compatibility helper remains correct
  alongside shared response normalization.

### Add

- [recipeJournalResource.ts](../../frontend/shooter-workshop.client/src/routes/recipeJournalResource.ts):
  route-local journal loader with visible failure data.
- A focused Mongo-backed regression in the existing BackOffice test project
  when the failure mechanism and available disposable test environment are
  established.

### Generated/Migration

None expected. Any data repair or index change requires separate evidence and
an explicit compatibility and operational review.

### Documentation

- Update this handoff with the verified 500 cause, actual changes, validation,
  deployment evidence and remaining risk. Update
  [shooter-workshop.md](../architecture/shooter-workshop.md) and its ADR only
  if implementation changes an existing architectural decision.

### Verify Only

- [WorkshopController.cs](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs),
  [WorkshopRepository.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs),
  [WorkshopService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs),
  [WorkshopServiceTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/WorkshopServiceTests.cs),
  [PublicAccountEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountEndpointTests.cs):
  ownership, error, retry, and archive invariants; modify the evidenced fault
  owner and relevant tests if needed.
- [ProductionForm.tsx](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx),
  [workshop.ts](../../frontend/fe-packages/models/src/workshop.ts) and shared
  service consumers: verify unchanged string-facing contract.

## Impact Matrix

| Area | Impact |
|---|---|
| Backend/API | Diagnose reported GET 500; no endpoint or wire format change planned. |
| Frontend/UI | Repair status, notes, archive visibility and navigation; no redesign. |
| Database/Data | No schema or data changes planned; inspect Mongo query and actual exception. |
| Contracts/Models | Normalize numeric/string status to existing string-facing model. |
| Authentication/Authorization | Keep account-derived ownership, archived-write rejection and CSRF unchanged. |
| Validation | Unsupported statuses produce an explicit error; no invented default. |
| Cache | No new cache; ensure journal refreshes after a successful mutation. |
| Configuration/Secrets | No changes; sanitize operational evidence. |
| Logging/Telemetry | Use existing server exception correlation; avoid recording private note content. |
| Background Jobs | Not applicable. |
| Deployment/Operations | If backend fix is needed, deploy it before frontend and verify authenticated journal reads. |
| Backward Compatibility | Preserve existing API payloads, URL selection, entries and retry semantics. |

## Reuse Opportunities

Reuse shared account transport and its error handling, existing `Dialog`,
React Router fetchers, translations, route tests, and account/CSRF fixtures.
Avoid a global enum serialization change, additional HTTP client, persistent
cross-account cache, or journal data duplication.

## Risks

| Rank | Risk | Mitigation and verification signal |
|---|---|---|
| High | Unknown journal 500 remains in production. | Obtain sanitized exception, reproduce against actual dependency and verify a successful authenticated GET; do not claim a fix before then. |
| High | Journal data leaks between recipes or accounts. | Retain server ownership checks; test cross-account 404 and rapid selection with out-of-order results. |
| Medium | An unknown status grants an unsafe action. | Reject unsupported representations; test both statuses and unexpected input. |
| Medium | Selection changes lose deep links, drafts, or successful refresh. | Test history, query preservation, failed saves, selection races and post-save journal refresh. |
| Medium | Mock tests miss Mongo-specific failures. | Include a real Mongo-backed reproduction when feasible and separately report any unavailable environment. |
| Low | Release or rollback causes representation drift. | Preserve server wire contract and persisted documents; independently roll back client and narrowly scoped backend fix. |

## Technical Debt

The shared TypeScript recipe status contract still names the normalized string
values while ServerAPI serializes enums numerically. The shared service now
normalizes this boundary and rejects unknown values. Wider Workshop enum
inconsistencies are deferred. The existing mock endpoint test does not validate
the Mongo journal read; isolate that gap to this failure rather than
redesigning the entire test infrastructure.

## Implementation Roadmap

1. **Done:** normalize recipe statuses for every recipe response, accepting
   numeric 0/1 and existing `Active`/`Archived` strings while rejecting unknown
   values.
2. **Done:** hide archived journal creation, omit blank recipe notes, and
   separate journal loading from the page loader.
3. **Done:** Workshop route/component tests pass (117/117).
   **Pending:** verify the UI in an authenticated browser at desktop and
   mobile sizes.
4. **Deferred at user request:** inspect the supplied trace's server exception,
   verify the deployed Mongo provider/index state, and change the backend only
   if that evidence identifies a cause. Do not infer the 500 is an index issue.

## Testing Strategy

- Shared service: numeric active/archived, equivalent strings, invalid values,
  list and individual/mutation responses.
- Component: active and archived actions, no archived add button, existing
  archived entries visible, blank/null/whitespace and nonempty recipe notes.
- Router: initial deep link, open/close/back/forward, unchanged other search
  parameters, no full resource reload on selection, slow and out-of-order
  journal responses, visible load failure, successful save refresh, failed
  save preserves draft and retry identity.
- Backend: reproduce the exact observed 500 against the relevant dependency;
  check empty and populated journal, active and archived owner reads,
  unauthorized/cross-account requests, CSRF, and archived create rejection.
  Existing mock tests supplement but do not replace Mongo-specific evidence.
- Browser: authenticated smoke test, network/document navigation observation,
  focus/keyboard, and desktop/mobile layout. No migration test is expected
  unless diagnosis establishes a data change is necessary.

## Migration And Rollback

No Mongo, SQLite, API, authentication, cache or configuration migration is
planned. Existing journal records must remain untouched. If a backend repair
is needed, deploy it first, verify owner reads and monitor errors, then deploy
the frontend. Roll back the frontend independently; roll back the backend
without deleting journal data. Reassess this sequence if investigation finds
an incompatible data or deployment issue.

## Open Questions

- What is the sanitized exception or correlation evidence for the journal 500,
  associated with the supplied trace ID, and does it occur for empty journals,
  populated journals, or both?
- Which MongoDB provider serves the failing environment, and is the declared
  compound journal index present with the expected keys in that same database?
- Is an authenticated representative Mongo-backed environment available for
  reproduction and post-deployment verification?
