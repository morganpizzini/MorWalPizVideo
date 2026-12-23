# Shooter Workshop production form alignment handoff

Status: implemented; focused tests and frontend build pass. Browser visual
verification pending.

## Outcome

Align each inventory checkbox with its label, keep each explanatory message
with its checkbox without shifting unrelated controls, and make the disabled
bullet selector visibly disabled in both light and dark themes. Preserve
existing create/edit behavior. Assumption: this is an interface refinement,
not a change to inventory or production rules.

## Current Evidence

- [ProductionForm](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx)
  renders checkbox labels and conditional status messages as separate children
  of a two-column form grid. A displayed message therefore occupies a grid cell
  and shifts subsequent controls. The global label rule stacks its contents,
  while the global input rule gives the checkbox full width.
- The bullet selector already uses native disabled state when bullet tracking is
  off. The handler clears its selection and allocations, and an empty hidden
  field preserves the existing submission shape.
- [main.scss](../../frontend/shooter-workshop.client/src/main.scss) styles
  regular controls with the same theme-aware surface and text regardless of
  disabled state; only buttons have a disabled rule. Its form grid collapses at
  560px.
- [AmmunitionPanel.test.tsx](../../frontend/shooter-workshop.client/src/routes/Ammunition/AmmunitionPanel.test.tsx)
  already checks that opting out disables the selector. Both the
  [Ammunition](../../frontend/shooter-workshop.client/src/routes/Ammunition/component.tsx)
  and [Recipe Production](../../frontend/shooter-workshop.client/src/routes/RecipeProduction/component.tsx)
  routes use the same form.
- The [Workshop baseline](../architecture/shooter-workshop.md) defines the
  existing independent tracking modes and accounting behavior. The supplied
  screenshot demonstrates the light-theme layout problem; no new browser
  observation has been performed.

## Proposed Design

Keep the current labels and native checkbox controls. Put each checkbox label
and its conditional status message in one grid item, so messages cannot move
the other checkbox into another column. Use narrowly scoped form styles to
place each checkbox beside its text at its intrinsic width; allow localized
text to wrap naturally. Give the disabled bullet selector a clearly muted,
theme-aware background and text treatment distinct from its enabled state,
without relying on hover or making its value illegible. Retain the native
disabled attribute, keyboard behavior, and existing status messages.

Impeccable direction: **Operate**, refinement rather than redesign; apply the
narrow `layout` workflow during implementation. No Workshop-specific PRODUCT.md
or DESIGN.md was found. Preserve the existing visual system. Capture the form
in both themes at desktop and narrow widths, with the options both on and off;
check keyboard operation, wrapping, and accessible names.

## Impacted Projects

- `shooter-workshop.client`: shared form, scoped styles, and focused tests.
- Other applications, shared packages, services, and deployment surfaces:
  no intended changes.

## Impacted Files

### Modify

- [ProductionForm.tsx](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx):
  group each checkbox and its message while preserving logic and field names.
- [main.scss](../../frontend/shooter-workshop.client/src/main.scss): scoped
  checkbox layout and disabled-select styling using existing appearance tokens.
- [AmmunitionPanel.test.tsx](../../frontend/shooter-workshop.client/src/routes/Ammunition/AmmunitionPanel.test.tsx):
  verifies explanatory text stays with the option, the bullet selector
  disables, and re-enabling clears the selection and message.

### Add

None identified.

### Generated/Migration

None; no schema or generated artifact changes.

### Documentation

Update this handoff with actual changes, validation, and residual risks.

### Verify Only

- [Ammunition component](../../frontend/shooter-workshop.client/src/routes/Ammunition/component.tsx)
  and [Recipe Production component](../../frontend/shooter-workshop.client/src/routes/RecipeProduction/component.tsx):
  verify the shared form in both entry contexts, including edit where available.
- [Workshop baseline](../architecture/shooter-workshop.md): existing behavior
  remains unchanged; no architecture or ADR update is expected.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | None. |
| Frontend/UI | Scoped alignment, grouping and disabled appearance. |
| Database/Data | None; do not alter allocation or recorded data semantics. |
| Contracts/Models | None; preserve submitted fields and hidden input. |
| Authentication/Authorization | None. |
| Validation | Preserve native required/disabled and existing submit gating. |
| Cache | None. |
| Configuration/Secrets | None. |
| Logging/Telemetry | None. |
| Background Jobs | None. |
| Deployment/Operations | Normal frontend deployment only; no coordinated API rollout. |
| Backward Compatibility | Preserve capability gating, both routes, edit state and existing form payload. |

## Reuse Opportunities

Reuse native labelled inputs, existing status text, theme appearance tokens,
responsive grid, the shared production form, and its existing test harness.
Do not introduce a shared component or change global form styles.

## Risks

- **Medium — layout and accessibility:** messages, long translations or a
  narrow viewport could separate labels or overlap controls. Group related
  elements, maintain DOM order and native labels, and inspect both widths.
- **Medium — disabled appearance:** theme tokens or opacity alone may make the
  state indistinct or text unreadable. Compare enabled and disabled states in
  both themes, including keyboard focus and legibility.
- **Medium — form behavior:** a structural edit could change submission or
  restore behavior. Preserve the existing handlers and hidden fields; test
  checkbox toggling and selector re-enablement.
- **Low — shared form:** both route contexts and edit mode are affected. Verify
  both entry points and a representative persisted edit.

Security, data integrity, cache coherence and external-service behavior have no
intended change.

## Technical Debt

Global label/input selectors apply broadly and caused the styling collision.
Avoid a global cleanup now; isolate this fix to the production form.

## Implementation Roadmap

Implemented: the shared form groups each checkbox with its own explanation and
uses scoped inline checkbox and theme-aware disabled select styles. Existing
tracking handlers and form fields are unchanged. Updated files are
[ProductionForm.tsx](../../frontend/shooter-workshop.client/src/routes/ProductionForm.tsx),
[main.scss](../../frontend/shooter-workshop.client/src/main.scss), and
[AmmunitionPanel.test.tsx](../../frontend/shooter-workshop.client/src/routes/Ammunition/AmmunitionPanel.test.tsx).

Validation: focused Workshop frontend tests passed (27 total across the
production, firearm detail, offline replay and shooting-session component
suites). The Workshop frontend production build and Impeccable layout scan
passed. Desktop/mobile light/dark browser captures remain pending.

An independent review is not necessary for this bounded UI-only change.

## Testing Strategy

- Component: verify independent checkbox toggles and corresponding status
  messages, native selector disabled/re-enabled state, and unchanged hidden
  values and submit eligibility. Existing tests cover the combined opt-out.
- Visual/browser: verify checkbox/text alignment, stable grouping and
  enabled-versus-disabled appearance in light and dark themes, at desktop and
  mobile widths, including longer localized text and keyboard use. A jsdom test
  cannot prove visual alignment or theme contrast.
- Integration/contract/security/migration/end-to-end: no new behavior in those
  layers; existing form behavior and focused app build are the relevant gates.

## Migration And Rollback

No data, contract, cache, authentication or configuration migration is
required. Deploy the frontend normally; roll back the frontend artifact if
visual or functional regressions occur.

## Open Questions

None identified.
