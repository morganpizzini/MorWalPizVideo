# Shooter Workshop shooting recipe filter handoff

Status: implemented; focused component tests and frontend build pass. Browser
visual verification pending.

## Outcome

When recording a shooting session, show only active recipes whose recorded
caliber matches the selected firearm's recorded caliber. For example, selecting
a firearm recorded as `.40 S&W` excludes recipes recorded as `9x19`. This is a
recordkeeping filter, not an assessment of ammunition or firearm compatibility.

Assumption: match free-text caliber values case-insensitively after removing
whitespace. Do not infer aliases, convert units, or equate differently written
calibers; users can correct the recorded caliber when labels differ.

## Current Evidence

- [ShootingSessions component](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/component.tsx)
  holds the selected firearm and ammunition rows in state. Every row currently
  lists all non-archived recipes, regardless of caliber. Changing the firearm
  does not update selected recipes.
- The same component supports multiple recipe rows, preselected firearms from
  the detail-page URL, untracked ammunition, and repeating historical sessions
  as new drafts. Corrections change quantities of existing recipe records and
  do not offer a recipe selector.
- The [loader](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/loader.ts)
  loads firearms and recipes through the existing offline-aware data path.
  Firearm and recipe caliber are free-text fields in their existing forms.
- [ShootingSessions action](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/action.ts)
  sends the selected IDs, quantities and calculated total using the existing
  request and offline queue. History and corrections use the same route.
- The [Workshop baseline](../architecture/shooter-workshop.md) describes the
  shared shooting workspace and repeat-draft behavior. Existing
  [component tests](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/component.test.tsx)
  currently cover dialog focus, not recipe filtering.

## Proposed Design

Derive the selected active firearm from the already loaded data and filter
active recipes by the normalized, nonempty caliber text. With no valid selected
firearm or no matching recipes, show no recipe choices and give an accessible,
localized explanation. Keep untracked-only sessions available.

On firearm change, preserve rows and quantities, but clear any selected recipe
that is no longer active and matching. Explain that affected rows require a new
selection or removal. Keep matching selections. Apply the same rule to repeated
drafts, including missing or archived firearms and recipes, without changing
historical sessions or corrections. Do not silently drop a row's quantity or
submit a total that excludes its recipe: require every existing row to have a
valid selection and positive quantity before submission. A user can remove an
unwanted row; do not make a recipe row mandatory for an untracked-only session.

Use the existing form and dialog as an Impeccable **Operate** refinement, not a
redesign. Apply the narrow `harden` workflow in implementation. No
Workshop-specific PRODUCT.md or DESIGN.md was found. Verify empty, populated,
and changed-firearm states at desktop and narrow widths, with keyboard and
screen-reader-friendly feedback.

## Impacted Projects

- `shooter-workshop.client`: shooting dialog, localized feedback and focused
  component tests.
- ServerAPI, Domain, Models, Contracts, shared frontend packages, databases and
  deployment configuration: no intended changes.

## Impacted Files

### Modify

- [ShootingSessions component](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/component.tsx):
  derive the filtered recipe list, reconcile draft rows and prevent invalid
  submission without changing historical corrections.
- [i18n.tsx](../../frontend/shooter-workshop.client/src/i18n.tsx): localized
  feedback for missing firearm, no matching recipes and cleared selections.
- [ShootingSessions component tests](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/component.test.tsx):
  render the real route with representative firearms, recipes and draft states.

### Add

None anticipated; keep matching logic local unless existing source shows a
genuinely reusable helper.

### Generated/Migration

None.

### Documentation

Update this handoff with actual changes, validation and risks. Update the
[Workshop baseline](../architecture/shooter-workshop.md) with the matching rule
and its recordkeeping-only limitation.

### Verify Only

- [ShootingSessions action](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/action.ts)
  and [route tests](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/route.test.ts):
  existing request, total, correction and offline queue semantics.
- [loader](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/loader.ts):
  existing online/offline data is sufficient; do not add a network dependency.
- [FirearmDetail component](../../frontend/shooter-workshop.client/src/routes/FirearmDetail/component.tsx):
  pre-targeted shooting URL continues to select the firearm.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | No new server-side matching or validation. |
| Frontend/UI | Filter creation/draft recipe choices and explain empty or invalid selections. |
| Database/Data | No changes to existing records or stored caliber values. |
| Contracts/Models | No request, response or model shape changes. |
| Authentication/Authorization | None. |
| Validation | Require each displayed recipe row to be complete and match the current selected firearm before submitting. |
| Cache | Existing offline snapshots are used as available; no migration or cache invalidation. |
| Configuration/Secrets | None. |
| Logging/Telemetry | Existing failure feedback remains. |
| Background Jobs | None; existing offline replay unchanged. |
| Deployment/Operations | Normal frontend deployment. |
| Backward Compatibility | History, quantity corrections, payloads and untracked-only sessions remain supported. |

## Reuse Opportunities

Reuse the loaded firearm/recipe collections, existing active-recipe filtering,
dialog, local state, translated status messages, offline-aware loader and
component-test tooling. Do not add a caliber catalogue or external lookup.

## Risks

- **Medium — data loss or inaccurate totals:** changing firearms or repeating a
  session can leave stale recipe selections. Clear only invalid IDs, retain row
  quantities, explain the required action, and block submission until rows are
  completed or removed; verify payload and total.
- **Medium — inconsistent labels:** free-text values may describe the same
  caliber differently. Match only case/whitespace variants, clearly explain
  no matches, and do not infer equivalence.
- **Medium — stale offline data:** local firearm or recipe values may be
  outdated. Apply the same filter to loaded cached data, preserve normal
  offline behavior, and avoid presenting the filter as authoritative
  compatibility validation.
- **Low — history regression:** archived recipes or firearms can occur in
  repeated drafts. Preserve existing history and correction views; explicitly
  resolve invalid rows in new drafts.

No new security, cache-coherence, external-service or data-migration risk is
anticipated.

## Technical Debt

Calibers are user-entered text, not canonical identifiers. Alias management and
server-enforced consistency are outside this request; do not add either as
implicit scope. Existing historical mismatches must not be rewritten.

## Implementation Roadmap

Implemented in
[ShootingSessions/component.tsx](../../frontend/shooter-workshop.client/src/routes/ShootingSessions/component.tsx):
active recipe options now match the selected active firearm's nonempty caliber
after case and whitespace normalization. Changing firearms and repeating
historical sessions clear only ineligible recipe IDs, preserving row quantities;
incomplete rows block submission and have localized recovery text. Untracked-only
sessions and correction/history behavior are unchanged.

Validation: the focused Workshop frontend suites passed (27 total tests), with
component coverage for normalized matching, archived recipes and changing
firearms without losing quantities. The Workshop frontend production build and
Impeccable layout scan passed. Desktop/narrow browser inspection remains
pending.

An independent review is not necessary for this bounded frontend change.

## Testing Strategy

- Component: matching and mismatched calibers; case/whitespace differences;
  nonempty-only matching; archived recipes; missing firearm; no matches; multiple
  rows; firearm changes retaining matching selections and quantities while
  blocking invalid ones; row removal; untracked-only submission.
- Drafts: preselected firearm, repeated matching session, repeated session with
  missing/archived firearm or recipe, and a historical mismatch. Confirm no
  silent row loss and that total and submitted records agree.
- Regression: route action test for unchanged request shape; verify offline
  loaded data and no new network lookup; preserve history and corrections.
- Browser: desktop and narrow widths, focus and keyboard interaction,
  localized feedback and long caliber labels.
- Backend, contract, security and migration: no new behavior in those layers.

## Migration And Rollback

No data, schema, API or configuration migration is required. Deploy or roll
back the frontend normally. Existing sessions and queued operations are not
rewritten.

## Open Questions

None identified. The deliberately narrow text-matching assumption above can be
revised before implementation if the user wants a different matching policy.
