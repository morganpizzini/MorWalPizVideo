# Number questions and reservation save: implementation handoff

Status: Deliveries A and B implemented and locally verified; staged deployment
and browser verification remain release tasks.

## Delivery History

Delivery A fixed existing reservation serialization and draft preservation.
Delivery B subsequently added Number support end to end.

### Delivery B: Changes And Validation

- Models, BSON known types and JSON converter add `NumberQuestion` (type 6);
  the shared invariant-decimal validator retains the existing `OpenAnswer`
  string format. No existing documents or enum values are rewritten.
- Both custom-form submission controllers and reservation create/update reject
  invalid or mismatched numeric answers. Reservation copying preserves the
  subtype with fresh IDs; history hides incompatible older answers without
  changing storage.
- Shared frontend models and question renderer support Number; both BackOffice
  editors expose it and custom-form detail displays its type.
- Backend ownership: `MorWalPizVideo.Models/Models/CustomFormEnums.cs`,
  `CustomFormQuestion.cs`, `NumberQuestionValidation.cs`, and
  `Converters/CustomFormQuestionJsonConverter.cs` define the wire/BSON type and
  rule; `MorWalPizVideo.Domain/ReservationEventService.cs` applies it to
  reservations; `MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs`
  filters history; each host's `Controllers/CustomFormsController.cs` validates
  its custom-form submissions.
- Frontend ownership: `frontend/fe-packages/models/src/CustomForm.ts` and
  `index.ts` expose the type; `frontend/fe-packages/layout/src/components/CustomFormQuestions.tsx`
  renders it; BackOffice `routes/customForms/form/Component.tsx`,
  `routes/customForms/detail/Component.tsx`, and
  `routes/reservationEvents/detail/Component.tsx` author and display it.
- Backend tests cover JSON/BSON and hierarchy discriminator round trips, numeric
  boundaries, both HTTP submission hosts, source copying, reservation
  validation, updates and history. Frontend tests cover both editor payloads,
  numeric rendering and public reservation submission.
- `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false`
  and focused `dotnet test` for `CustomFormResponseProcessingTests`,
  `NumberQuestionEndpointTests` and `ReservationEventTests`: passed 28 tests.
- `yarn --cwd frontend build:shared`, BackOffice and public client production
  builds passed. Focused reservation editor tests passed 24, custom-form editor
  test passed 1, and public question/reservation/history tests passed 8.
- No live browser capture, real Mongo deployment or staged cross-host rollout
  was performed. Existing ImageSharp advisories, Domain package warnings, and
  frontend chunk-size warnings remain.
- Rollout must deploy compatible API readers and public assets before authoring
  Number questions. An older API binary cannot read newly persisted Number BSON;
  follow the rollback precautions below.

### Delivery A: Cause And Fix

- Selecting short text omitted `_t: "TextInputQuestion"` even though the
  backend converter requires the discriminator. That branch now emits it, and
  the shared model union includes `TextInputQuestion`.
- On save failure, the editor previously reloaded the event and applied the
  saved response over the local draft. The reload was removed. Failed saves now
  leave the current draft and route in place and show an inline error plus a
  persistent danger notification tile. A 409 explicitly warns that reloading
  will discard the draft.
- Dirty drafts are no longer replaced by route revalidation or by a concurrent
  publication/moderation response. The original configuration revision stays
  attached to the draft so it cannot silently rebase after a concurrent change.
  Configuration inputs are disabled during save to prevent edits racing the
  in-flight request.
- The required checkbox now has an explicit input ID so its label is associated
  and can be found and used accessibly.
- Verification exercises all six existing types in the outgoing reservation
  configuration and round-trips all six polymorphic types through the backend
  JSON converter. This verifies discriminator mappings, not a deployed API.

  | Selector | Enum | Required discriminator | Extra fields |
  | --- | --- | --- | --- |
  | Open text | 0 | `OpenQuestion` | None |
  | Multiple choice | 1 | `MultipleChoiceQuestion` | Nonempty `options` for a valid save |
  | Single choice | 2 | `SingleChoiceQuestion` | Nonempty `options` for a valid save |
  | Yes/no | 3 | `BooleanQuestion` | None |
  | Email | 4 | `EmailQuestion` | None |
  | Short text | 5 | `TextInputQuestion` | None |

### Delivery A: Changes And Validation

Modified:

- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`:
  add the short-text discriminator; remove failure refresh; preserve dirty
  drafts across failed saves, revalidation, and concurrent event mutations;
  retain the draft revision; add persistent error notification; disable
  configuration controls while saving; associate the required checkbox label.
- `frontend/fe-packages/models/src/CustomForm.ts`: include
  `TextInputQuestion` in the discriminator type.
- `frontend/back-office-spa/src/routes/reservationEvents/routes.test.tsx`:
  test the six exact outgoing discriminator/type pairs, failed-save draft and
  route preservation, persistent notification, stale revision behavior, and
  dirty revalidation. Existing clean revalidation and other reservation route
  tests remain.
- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.test.tsx`:
  mount the editor under the existing toast provider.
- `MorWalPizVideo.BackOffice.Tests/Features/CustomFormResponseProcessingTests.cs`:
  round-trip all six current question subtypes and verify their serialized
  discriminators.

Validation performed:

- `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false --run src/routes/reservationEvents/routes.test.tsx src/routes/reservationEvents/detail/Component.test.tsx` — passed, 23 tests.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false --filter "FullyQualifiedName~CustomFormResponseProcessingTests.EverySupportedQuestionType_RoundTripsThroughPolymorphicJson"` — passed, 1 test.
- `yarn --cwd frontend workspace back-office-spa build` — passed TypeScript and production build. Existing large-chunk warnings remain.
- Prettier was run on the touched frontend TypeScript files.
- No live browser capture or deployed BackOffice HTTP PUT test was performed.
- The .NET test run reported existing ImageSharp vulnerability advisories and
  Domain `NU1510` package warnings; these are unrelated to the change.

No backend runtime behavior, Mongo schema, authentication, authorization, cache,
or deployment configuration changed. The actual converter was already
configured for all six subtypes. Reverting the client changes restores the
short-text serialization and draft-reset bugs; no data migration is needed.
Number's cross-host compatibility and rollback plan below applies to Delivery B.

## Outcome

Fix reservation question serialization and preserve drafts after failed saves.
Support signed and fractional Number questions across custom forms and
reservations without per-question minimum, maximum, or unit.

## Original Evidence

- `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`:
  short-text now emits `_t: "TextInputQuestion"`. The reservation service still
  forwards the request unchanged.
- `MorWalPizVideo.Models/Converters/CustomFormQuestionJsonConverter.cs` requires
  `_t` and maps `TextInputQuestion` to its concrete record. Both API hosts
  register the converter. The reported `questionType: 5` identifies TextInput
  and the supplied question lacks `_t`; deserialization therefore fails before
  the controller or form validation executes. The separate `request` error is
  consistent with the body failing to bind, not evidence that a nested request
  object is required.
- `MorWalPizVideo.Domain/ReservationEventService.cs` permits saving an empty
  slots array; publication separately requires a future slot. A corrected
  discriminator does not bypass revision, authorization, time-zone, or other
  domain checks.
- Before Delivery B, `MorWalPizVideo.Models/Models/CustomFormEnums.cs` and
  `frontend/fe-packages/models/src/CustomForm.ts` defined question values 0–5
  without Number. Delivery A added the already supported `TextInputQuestion`
  discriminator to the frontend union.
- `frontend/back-office-spa/src/routes/customForms/form/Component.tsx` constructs
  discriminators on submit. The reservation editor constructs them on type
  change. `frontend/fe-packages/layout/src/components/CustomFormQuestions.tsx`
  renders questions for public forms, reservation creation, and history edits.
- `ReservationEventService.CopyQuestion` explicitly enumerates supported
  subtypes; `ValidateAnswer` checks question/answer compatibility.
  `MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs` filters
  incompatible historical answers. ServerAPI and BackOffice each have custom
  form submission validation. Adding a dropdown alone would leave these paths
  incomplete.
- `docs/architecture/frontend-custom-forms.md` and
  `docs/architecture/adr/ADR-035-public-event-reservations.md` describe the
  existing form and reservation boundaries. Source above is authoritative.

## Delivery B Design

1. Delivery A completes the existing-type fix. Keep the converter's required
   `_t` contract, including its string and Mongo hierarchy array forms; do not
   infer a type for malformed requests. With the discriminator included, the
   example can save if the event, revision, authorization, and remaining
   validations are valid.
2. Append `Number = 6` to both question enums without renumbering existing
   values. Add `NumberQuestion` to the Mongo known types, JSON converter
   read/write, and TypeScript question union. Reservation copying must preserve
   this type and maintain existing stable-ID and form-version rules.
3. Reuse `OpenAnswer` and its string `textResponse`, rather than introducing a
   new persisted answer discriminator. Treat a nonempty answer as an invariant
   decimal number, including optional sign, fractional component, and exponent;
   reject malformed values, non-finite values, and values outside .NET decimal
   range. Preserve the submitted string for display. An optional blank is
   allowed; a required blank is rejected; zero is a valid answer. Use one
   shared, culture-invariant validation rule available to Domain, Contracts,
   and both controllers; never rely solely on browser validation. This is not
   intended for arbitrary-precision, localized comma notation, or identifiers
   whose leading zeros are semantically significant.
4. Render a numeric input with fractional values enabled in the shared layout,
   retaining the existing empty/required and answer-submission conventions.
   Add Number to both admin selectors and their serialized question payloads;
   show an appropriate type badge in custom-form detail.
5. Apply the same number/type checks to public custom-form submission,
   BackOffice custom-form submission, and reservation create/update. For
   reservation history visibility, expose an existing `OpenAnswer` for a
   Number question only if its nonblank value meets the numeric rule; otherwise
   retain it in storage but hide it as incompatible, matching the existing
   visibility policy. Allow compatible answers to remain visible. Do not
   mutate historical data.
6. Preserve unsaved reservation drafts when a save fails validation or the
   network fails. Handle a revision conflict explicitly without silently
   overwriting drafts; keep the existing visible error and let the user reload.

Material alternative: a new numeric answer subtype offers numeric storage but
requires answer converter, persisted BSON, hashing, history, display, and
rolling-deployment changes. Reusing the established open answer is smaller and
preserves the answer contract.

UI direction: refinement, not redesign. BackOffice editors are Operate surfaces;
public form/booking inputs are task-oriented as well. No BackOffice `PRODUCT.md`
or `DESIGN.md` was found; retain its existing React Bootstrap controls. The
public client has `frontend/morwalpizvideo.client/DESIGN.md`; implementation
should inspect it and use the installed Impeccable `harden` workflow without
changing visual identity. Verify rendered admin and public controls on desktop
and narrow mobile, keyboard and screen-reader labels, required/invalid feedback,
zero, decimal entry, and 200% zoom.

## Impacted Projects

- `MorWalPizVideo.Models`: question enum/subtype, BSON/JSON support, shared
  numeric validation.
- `MorWalPizVideo.Domain`: reservation copy and answer validation.
- `MorWalPiz.Contracts`: historical answer visibility.
- `MorWalPizVideo.BackOffice` and `MorWalPizVideo.ServerAPI`: authoritative
  custom-form submission checks.
- `MorWalPizVideo.BackOffice.Tests`: serializer, domain, and HTTP regression
  coverage for both hosts.
- `@morwalpizvideo/models`, `@morwalpiz/layout`, `back-office-spa`: question
  contract, public controls, and both editors.
- `morwalpizvideo.client`: public forms, reservation and account-history
  consumers; primarily focused regression tests and visual verification.
- Deployment: coordinate both API hosts and the admin/public frontends before
  allowing Number documents to be authored. No standalone tool is affected.

## Impacted Files

### Modify

- `MorWalPizVideo.Models/Models/CustomFormEnums.cs`,
  `MorWalPizVideo.Models/Models/CustomFormQuestion.cs`, and
  `MorWalPizVideo.Models/Converters/CustomFormQuestionJsonConverter.cs`: enum,
  concrete question, BSON registration, and JSON discrimination.
- `MorWalPizVideo.Domain/ReservationEventService.cs`: copy Number questions and
  validate answers without changing revision or idempotency behavior.
- `MorWalPiz.Contracts/Contracts/ReservationContractUtils.cs`: compatible
  Number-answer projection.
- `MorWalPizVideo.BackOffice/Controllers/CustomFormsController.cs` and
  `MorWalPizVideo.ServerAPI/Controllers/CustomFormsController.cs`: reject
  wrong-type and invalid numeric custom-form answers.
- `frontend/fe-packages/models/src/CustomForm.ts` and its `index.ts` barrel:
  type/discriminator and exported Number question.
- `frontend/fe-packages/layout/src/components/CustomFormQuestions.tsx`: numeric
  input and empty OpenAnswer.
- `frontend/back-office-spa/src/routes/customForms/form/Component.tsx`,
  `frontend/back-office-spa/src/routes/customForms/detail/Component.tsx`, and
  `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.tsx`:
  selectors, serialization, display, short-text fix, and draft preservation.
- Existing focused tests:
  `MorWalPizVideo.BackOffice.Tests/Features/CustomFormResponseProcessingTests.cs`,
  `MorWalPizVideo.BackOffice.Tests/Features/ReservationEventTests.cs`,
  `frontend/back-office-spa/src/routes/reservationEvents/detail/Component.test.tsx`,
  `frontend/back-office-spa/src/routes/reservationEvents/routes.test.tsx`, and
  `frontend/morwalpizvideo.client/src/routes/customForms/Questions.test.tsx`.

### Add

- A small, pure numeric-validation helper under `MorWalPizVideo.Models` using
  the existing project dependency direction.
- Focused BackOffice host/API regression tests in
  `MorWalPizVideo.BackOffice.Tests/Features/` and editor tests beside
  `frontend/back-office-spa/src/routes/customForms/form/`, using existing
  fixtures and naming conventions.

### Generated/Migration

None. The additive Mongo subtype is written only when a Number question is
created; existing documents need no backfill.

### Documentation

Update `docs/architecture/frontend-custom-forms.md` for the numeric question,
answer format, and discriminator, and this handoff with actual implementation,
validation, and remaining risks. Update ADR-035 only if implementation changes
its reservation ownership, data transition, or compatibility decision.

### Verify Only

- `frontend/fe-packages/services/src/reservationService.ts`: transport should
  remain unchanged and forward the corrected typed request.
- `frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx`,
  `frontend/morwalpizvideo.client/src/routes/account/ReservationHistory.tsx`,
  `frontend/fe-packages/layout/src/components/CustomFormRenderer.tsx`: ensure
  OpenAnswer-based required handling and display remain correct.
- `frontend/morwalpizvideo.client/src/routes/survey/Component.tsx`,
  `frontend/morwalpizvideo.client/src/routes/pages/Component.tsx`, and
  `frontend/morwalpizvideo.client/src/routes/sponsors/Component.tsx`: shared
  renderer consumers; retain sponsor's existing identity restrictions.
- `MorWalPizVideo.BackOffice/Program.cs` and
  `MorWalPizVideo.ServerAPI/Program.cs`: existing converter registrations.
- `MorWalPizVideo.BackOffice.Tests/Features/ReservationEventEndpointTests.cs`
  and existing host fixtures: reuse where applicable; current endpoint tests
  shown here target ServerAPI, not the BackOffice PUT.

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | Add question subtype and numeric validation across both form APIs and reservation domain. Existing routes unchanged. |
| Frontend/UI | Two admin selectors and shared public input; preserve existing layout and accessible feedback. |
| Database/Data | Additive BSON question discriminator; answers remain existing strings. No rewrite. |
| Contracts/Models | Append question enum value 6; add subtype and discriminator; existing values and answer contract unchanged. |
| Authentication/Authorization | No policy change. BackOffice PUT remains channel-scoped and permission-protected; public reservation writes retain account/CSRF checks. |
| Validation | Server is authoritative for numeric syntax/range, requiredness, and answer type. Preserve other form checks. |
| Cache | Reservation responses are no-store; retain existing custom-form mutation eviction and public read tags. No new cache keys. |
| Configuration/Secrets | None. No credentials or new defaults. |
| Logging/Telemetry | Preserve existing structured failure handling; do not log answer contents. |
| Background Jobs | No new jobs; existing response email job can display OpenAnswer text. |
| Deployment/Operations | All readers must understand the new BSON subtype before writers create it. Existing reservation activation gates remain. |
| Backward Compatibility | Old data and answer representations remain compatible with new readers; old binaries/clients cannot be assumed to read or render new question types. |

## Reuse Opportunities

Reuse `OpenAnswer`, both existing JSON converters, Mongo known-type attributes,
`CustomFormQuestions`, existing form and reservation transport, reservation CAS
and source-copy logic, mock repositories, and existing host/component fixtures.
Avoid a separate numeric answer hierarchy or a duplicate renderer.

## Risks

| Rank | Cause and affected surface | Mitigation and verification signal |
| --- | --- | --- |
| High | Old API binaries may fail to deserialize newly persisted BSON Number questions, including embedded reservation copies. | Deploy compatible readers first; prevent authoring until both hosts and frontends are ready. Verify reads and rollback recovery with real BSON round trips. |
| High | Client-only numeric checks allow forged invalid answers or wrong answer types. | Apply one server rule to all three submission paths; HTTP tests reject malformed and wrong-type values, including optional questions. |
| Medium | Editing an existing text question into Number may reveal a historical nonnumeric answer or discard data. | Keep historical data intact; filter incompatible answers from projection and test valid/invalid transitions and version handling. |
| Medium | Later edits could reintroduce a failure refresh or silently rebase a stale draft. | Keep Delivery A's draft-preservation and revision behavior covered by regression tests. |
| Medium | Locale and numeric precision expectations differ from invariant decimal input. | Explain the chosen format and test decimal, exponent, range boundaries, zero, and mobile input; confirm assumptions before changing semantics. |
| Medium | Cached public forms or stale clients cannot render Number. | Keep existing eviction; verify deployment/cache refresh and loaded clients before authoring. |
| Low | Publication still fails with no future slot even when saving works. | Preserve distinct save/publish rules and cover both outcomes. |

## Technical Debt

- The affected TypeScript discriminator union now includes TextInput. Avoid
  unrelated type cleanup.
- Existing public custom-form type checks do not explicitly cover TextInput.
  Review public behavior as part of Number delivery only if that feature needs
  broader validation; do not expand this reservation fix.
- The reservation editor's failure refresh and short-text discriminator bugs
  are fixed in Delivery A.

## Delivery B Implementation Roadmap

Delivery A preceded this work.

1. **Contracts and reader readiness:** implement the additive Number subtype,
   enums, JSON/BSON and shared numeric rule. Verify old and new representations,
   including existing `_t` array compatibility.
2. **Server behavior:** extend reservation copy/validation and historical
   visibility; add numeric validation to both form-submission controllers.
   Verify required, optional, malformed, mismatched and historical cases before
   exposing the new editor option.
3. **Client behavior:** add Number to both editors, typed serialization and
   shared input; retain Delivery A's draft-preservation behavior.
4. **Delivery:** update the feature documentation, build shared packages in
   dependency order and affected clients, run focused tests and rendered
   responsive/accessibility checks. Stop at this scope; other form cleanup and
   reservation activation require separate approval.

An independent post-validation review is warranted because the new persisted
polymorphic type crosses both hosts and affects rollback; the user chooses
whether to request it.

## Testing Strategy

- Serializer/BSON: round-trip Number and TextInput, string and hierarchy-array
  discriminators; retain existing enum values and reject missing/unknown `_t`.
- BackOffice host: authenticated, channel-scoped configuration PUT with the
  reported revision/question/empty-slots shape plus TextInput `_t`; assert
  successful persisted/reloaded configuration for a matching revision. Test
  stale revision and missing `_t` separately. Empty slots are saveable but not
  publishable.
- Domain: Number creation, source-form copy with fresh IDs, form versioning,
  required/optional numeric answers, zero, signs, fraction, exponent, limits,
  malformed and non-finite values, wrong answer type, and historical projection.
- Both custom-form HTTP paths and public reservation create/update: valid
  numbers succeed; invalid input is rejected without persisting it. Preserve
  auth, tenant isolation, CSRF, and other existing validation tests.
- Admin components: select Number, save and inspect exact `_t`/type; change to
  TextInput and verify its discriminator; preserve drafts after failed saves.
- Public component and flow: render number input, submit and edit zero/decimal,
  reject invalid/empty required input, allow blank optional input, and display
  stored answers. Exercise shared form, reservation, and history paths.
- Run focused backend tests and frontend suites, then affected builds using
  existing runbooks; no overlapping .NET build/test writes. Check desktop and
  mobile rendering, keyboard, labels, accessible errors, and zoom.

## Migration And Rollback

No Mongo backfill, SQLite migration, auth migration, or new configuration is
needed. First deploy all compatible API readers and public/admin frontend
readers while no Number questions exist. Verify both hosts and public assets,
then allow administrators to author Number questions. Honor existing custom
form cache invalidation and reservation publication gates.

Once Number documents exist, rolling either API back to a binary without the
new BSON type can break reads; disabling authoring alone does not remove those
documents. Prefer a forward fix. A rollback requires first inventorying all
custom forms and reservation aggregates containing the subtype, a reviewed
conversion or restore plan that preserves answers and form versions, and
verification before reverting either reader. Do not perform an unreviewed
destructive data rewrite. Rolling back just the editor also leaves public
readers responsible for already-persisted Number questions.

## Remaining Constraints

- Numeric values use invariant decimal syntax and the .NET decimal range;
  locale-comma input and arbitrary-precision numbers are not supported.
