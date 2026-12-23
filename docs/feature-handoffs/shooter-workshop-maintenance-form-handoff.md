# Shooter Workshop maintenance form handoff

Status: implemented; focused frontend/contract tests and builds pass. Browser
visual verification and deployment pending.

## Outcome

On the firearm detail page, permit saving a maintenance event without a
description. Make “Save event” a right-aligned primary action using the
existing grey-blue light theme and yellow dark theme. Merge the activity and
maintenance history cards into one maintenance-focused card; move “Record
session” to its header immediately before “Archive firearm”, remove the
“Record maintenance” navigation button and the now-redundant Shooting heading
and explanatory copy, and show maintenance event names rather than numeric enum
values. Preserve the existing maintenance semantics and other forms.
Assumption: optional description applies to this entry point; the separate
maintenance form need not change its policy.

## Current Evidence

- [FirearmDetail component](../../frontend/shooter-workshop.client/src/routes/FirearmDetail/component.tsx)
  marks description required and gives its submit button only the base button
  class. Its containing form is not a `.form-panel`, so the existing
  `.form-panel > .button-primary` alignment rule does not apply.
- [main.scss](../../frontend/shooter-workshop.client/src/main.scss) supplies
  the primary button and right-aligned `feedback-actions` styles. Shared
  [theme.scss](../../frontend/fe-packages/layout/src/styles/theme.scss)
  supplies grey-blue and yellow action colors for light and dark themes.
- [FirearmDetail action](../../frontend/shooter-workshop.client/src/routes/FirearmDetail/action.ts)
  already converts blank or whitespace-only descriptions to an empty string.
  However, [RecordWorkshopMaintenanceRequest](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs)
  has required validation, and the
  [Workshop controller](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs)
  is an API controller, so removing the browser requirement alone cannot
  deliver the request.
- [WorkshopService](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs)
  stores a trimmed, non-null description and hashes the serialized command for
  idempotency. The
  [maintenance entity](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs)
  and [TypeScript request model](../../frontend/fe-packages/models/src/workshop.ts)
  already use a non-null string.
- The detail action queues a bare request, while
  [offlineAction](../../frontend/shooter-workshop.client/src/routes/offlineAction.ts)
  expects it under a `request` property. The separate
  [Maintenance action](../../frontend/shooter-workshop.client/src/routes/Maintenance/action.ts)
  already queues the expected wrapper and independently requires description.
- The detail component currently renders activity and maintenance history in
  separate panels. The shooting link already points to the pre-targeted
  shooting route; the maintenance link navigates to the separate maintenance
  tab. Archived firearms hide the activity form and archive action, but retain
  maintenance history.
- The ServerAPI registers
  [EnumStringCompatJsonConverterFactory](../../MorWalPizVideo.Models/Converters/EnumStringCompatJsonConverterFactory.cs),
  which writes enums as numbers. The
  [event enum](../../MorWalPizVideo.Models/Models/Workshop/WorkshopEntities.cs)
  defines numeric values 0–6 in order: Inspection, Cleaning,
  ComponentMaintenance, Replacement, CounterAdjustment, General, Malfunction.
  The detail response sends maintenance entities directly, while the
  [service](../../frontend/fe-packages/services/src/workshopService.ts)
  normalizes projection state but not maintenance event types. The component
  translates and compares the raw event value as though it were a string, so
  a numeric malfunction also misses its alert styling.
- [offlineData.ts](../../frontend/shooter-workshop.client/src/services/offlineData.ts)
  may return previously cached detail responses directly. Their event types can
  therefore remain numeric even if future network responses are normalized.
- [Workshop architecture](../architecture/shooter-workshop.md) describes the
  detail route and its existing account, CSRF, history and idempotency
  boundaries. The supplied screenshot is evidence of the current dark-theme
  button; no new browser validation has been performed.

## Proposed Design

Allow an empty **string** in the existing maintenance request while retaining
the 2,000-character limit and non-null contract. Use explicit API validation
that permits empty strings without relying on removal of an attribute alone:
non-nullable ASP.NET model validation must not reintroduce a required rule.
Continue rejecting explicit null and keep existing serialized command identity
for all previously valid requests. Do not fabricate a description or change
the stored type.

Remove the description requirement only from the detail form. Use the existing
primary button and right-aligned actions wrapper; keep feedback, submitting
state and accessible label. Merge the two panels under a single “Maintenance
history” heading. In its header, keep the existing pre-targeted shooting link
immediately before the archive button, grouped with the existing responsive
actions pattern. Do not retain the old Shooting block or its copy; the
maintenance form and history list, empty state and pager remain within the
merged card. Keep the form and both header actions hidden for archived firearms
as they are today, while keeping history and pagination visible.

Normalize known numeric, numeric-string and named event types at the
firearm-detail presentation boundary so it also covers existing offline-cached
responses, without changing the ServerAPI wire format or globally shared
models. Translate the normalized name and use it for malfunction styling.
Supply readable localized labels for all seven known values, including
CounterAdjustment and Malfunction. For an unsupported value show a localized
explicit unknown-type label with the original value; never mislabel it as a
known event. Ensure event name and date have visible separation.

Queue future detail submissions in the same wrapped
shape as the existing maintenance action, and make replay accept the already
queued bare detail shape as well as the wrapped shape without changing
idempotency keys. Do not silently drop malformed commands.

This is an Impeccable **Operate** refinement, not a redesign. Use the narrow
`layout`/`polish` workflow during implementation. No Workshop-specific
PRODUCT.md or DESIGN.md was found. Verify the form in both themes and on a
narrow viewport; retain visible focus and keyboard submission.

## Impacted Projects

- `shooter-workshop.client`: detail form, offline replay compatibility and
  focused tests.
- `MorWalPiz.Contracts`: maintenance request validation.
- `MorWalPizVideo.ServerAPI`: existing endpoint accepts the expanded contract;
  targeted behavior tests verify it.
- `MorWalPizVideo.BackOffice.Tests`: existing server/domain test host for
  behavior validation. No BackOffice product change.
- Shared models, services, Domain and Models: verify compatibility only; no
  intended code changes. ServerAPI and Workshop frontend are independently
  deployed, requiring server-first rollout.

## Impacted Files

### Modify

- [WorkshopContracts.cs](../../MorWalPiz.Contracts/Contracts/Workshop/WorkshopContracts.cs):
  permit empty, non-null description on the used request only; retain length
  validation.
- [FirearmDetail component](../../frontend/shooter-workshop.client/src/routes/FirearmDetail/component.tsx):
  merge panels, relocate actions, normalize and display event names, and use
  an optional field and correctly aligned primary action.
- [i18n.tsx](../../frontend/shooter-workshop.client/src/i18n.tsx): localized
  labels for event names and unsupported values where absent.
- [main.scss](../../frontend/shooter-workshop.client/src/main.scss): only if
  existing action grouping and timeline spacing do not meet the responsive
  layout requirements.
- [FirearmDetail action](../../frontend/shooter-workshop.client/src/routes/FirearmDetail/action.ts):
  queue the canonical request wrapper.
- [offlineAction.ts](../../frontend/shooter-workshop.client/src/routes/offlineAction.ts):
  support replay of already queued bare detail requests as well as wrapped
  requests, with explicit failure for invalid payloads.
- [FirearmDetail component tests](../../frontend/shooter-workshop.client/src/routes/FirearmDetail/component.test.tsx)
  and [offlineAction tests](../../frontend/shooter-workshop.client/src/routes/offlineAction.test.ts):
  cover the merged panel, event names, archived state, affected interaction and
  both queue shapes.
- [WorkshopServiceTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/WorkshopServiceTests.cs):
  validates empty and maximum-length descriptions and rejects null and
  over-limit values.
- [PublicAccountEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountEndpointTests.cs):
  verifies an authenticated, CSRF-protected maintenance API request accepts and
  returns an empty description.

### Add

- Focused firearm-detail action coverage alongside the existing route tests if
  needed to prove an empty description is sent and queued correctly.
- Focused ServerAPI endpoint behavior coverage in the existing
  `MorWalPizVideo.BackOffice.Tests` test project, using its current ServerAPI
  fixture and authentication/CSRF conventions.

### Generated/Migration

None; persisted description remains a string.

### Documentation

Update this handoff with actual changes, verification and residual risk. Update
the [Workshop baseline](../architecture/shooter-workshop.md) to record the
expanded maintenance contract and server-first rollout; no ADR is anticipated.

### Verify Only

- [WorkshopService.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopService.cs):
  string trimming and original idempotency hashing remain unchanged.
- [Maintenance action](../../frontend/shooter-workshop.client/src/routes/Maintenance/action.ts):
  its existing required-description behavior remains unchanged.
- [workshop.ts](../../frontend/fe-packages/models/src/workshop.ts) and
  [workshopService.ts](../../frontend/fe-packages/services/src/workshopService.ts):
  retain non-null string request and transport shape.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Accept empty string on the existing authenticated maintenance endpoint. |
| Frontend/UI | One maintenance card, header actions, localized event names, optional description, right-aligned themed primary button. |
| Database/Data | Empty string stored; no schema migration or fabricated content. |
| Contracts/Models | Relax validation for empty strings; retain non-null string and maximum length. |
| Authentication/Authorization | No change to account isolation or CSRF. |
| Validation | Keep target, date, key and length rules; explicit null remains invalid. |
| Cache | No change. |
| Configuration/Secrets | No change. |
| Logging/Telemetry | Preserve existing error reporting and offline conflict visibility. |
| Background Jobs | No change; client offline replay requires compatible payload handling. |
| Deployment/Operations | Deploy API before UI; confirm endpoint acceptance before frontend rollout. |
| Backward Compatibility | Existing nonempty requests, offline detail snapshots and queued commands remain usable; payload and idempotency identity stay unchanged. |

## Reuse Opportunities

Reuse `button-primary`, `feedback-actions`, existing theme tokens,
`runOrQueueOffline`, the maintenance request wrapper and current
account-scoped replay and test fixtures. Avoid new design tokens or APIs.
Reuse `record-actions`, existing timeline, pagination and translation patterns.

## Risks

- **High — offline data:** bare detail commands cannot currently be replayed.
  Accept both known queue shapes without rewriting keys; prove old and new
  commands sync once and malformed payloads remain visibly blocked.
- **Medium — validation:** API implicit required validation could still reject
  empty strings, or relaxed validation could permit null into domain trimming.
  Exercise real endpoint validation for empty, whitespace-normalized, null and
  over-limit values.
- **Medium — rollout:** an older API rejects new blank submissions. Deploy API
  first, then frontend; verify the deployed endpoint before frontend release.
- **Medium — idempotency:** changing normalization or serialized command shape
  can conflict with existing retries. Preserve command serialization and
  nonempty request handling; test same-key retry and conflict behavior.
- **Low — appearance:** a base button or a disabled state can obscure the
  intended theme. Verify both themes, right alignment, submitting state and
  focus in the browser.
- **Medium — history correctness:** numeric or cached enum values can display
  incorrectly or suppress malfunction highlighting. Normalize both cached and
  live values at rendering and test all enum values, unknown values and
  localized names.
- **Low — merged card:** hiding the form for archived firearms must not hide
  history, empty state or pagination; test both archive states and narrow
  header wrapping.

No cache, external-service or new authorization risk is anticipated.

## Technical Debt

The existing detail offline payload mismatch is directly coupled to reliable
submission and must be fixed here. The separate maintenance form requires a
description; leave it unchanged unless the user expands scope. Do not change
the unused parallel maintenance request DTO merely for consistency.

## Implementation Roadmap

Implemented: the request uses `Required(AllowEmptyStrings = true)` while
retaining the length limit; the detail form accepts empty descriptions and
uses the existing themed primary action aligned right. Its maintenance form and
history share a panel; the pre-targeted shooting action precedes Archive in the
header, and the old Shooting copy and Record maintenance link are gone. Known
numeric, numeric-string and named event types are normalized at display time,
including cached values; malfunction and unknown values remain explicit.
New detail submissions queue the canonical request wrapper, while replay
accepts both new wrapped and legacy bare payloads. The separate maintenance
form remains unchanged.

Validation: five focused frontend suites passed (27 tests); the Workshop
request-validation test passed; the .NET test project and Workshop frontend
production build succeeded. The Impeccable layout scan reported no findings.
The authenticated ServerAPI endpoint integration test also passed, together
with request attribute validation. Browser theme/viewport captures and
server-first deployment verification remain pending.

An independent review is optional for this small cross-boundary change;
validation of contract and offline compatibility is the essential gate.

## Testing Strategy

- Server integration: submit authenticated, CSRF-valid empty-string and
  nonempty descriptions; verify successful persistence and readback. Reject
  explicit null and more than 2,000 characters, and preserve target validation.
  Retry the same key and payload without duplication; changed payload with the
  same key conflicts. Test through the real controller/model-validation path.
- Frontend component/action: an active firearm form accepts a blank field,
  submits an empty string, preserves nonempty input and shows existing feedback.
  Verify disabled/submitting state and the primary-action class. Check a single
  maintenance card, header action order and URLs, absent obsolete copy/button,
  archived history and pagination. Render numeric, numeric-string and named
  event types, all known mappings and unknown values; check localized text,
  event/date separation and numeric malfunction alert styling. Include an
  offline-cached numeric event.
- Offline: queue a blank detail event, replay it once, and verify both legacy
  bare and existing wrapped payloads retain the original key; malformed
  commands remain blocked and reported.
- Browser: compare merged-card hierarchy, header wrapping, event/date spacing,
  alignment, primary colors, focus and disabled appearance in light/dark and
  desktop/narrow states. Automated DOM tests alone do not prove visual appearance.
- Migration and end-to-end: no data migration; a deployed server-first smoke
  check with an empty description proves the cross-deployment boundary.

## Migration And Rollback

Deploy the accepting API first, then the frontend. Existing records are
unchanged and no backfill is required. Roll back the frontend first if needed.
Rolling back the API while new clients or offline queues can send empty
descriptions will cause validation failures; keep the API change until such
clients are retired or queued commands are resolved. Existing empty records
remain valid strings for old readers.

## Open Questions

None identified.
