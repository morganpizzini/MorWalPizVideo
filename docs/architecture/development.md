# Development Architecture

## Goal

Developers should run core workflows without MongoDB, Key Vault, Blob Storage, YouTube, social networks, AI providers, email, or push infrastructure.

## Development Flags

Only these feature flags are enabled by default in development:

- `EnableDev`
- `EnableSwagger`

Development environment and `EnableDev` must both be true before fake authentication or permissive CORS is active. Production startup rejects development-only providers.
The BackOffice development diagnostics endpoint reports the effective value of every string constant declared by `MyFeatureFlags`; adding a flag does not require a separate diagnostics-field update.

## Scenario-Based Mocks

Current source uses `IMockScenario`, `IMockScenarioLifecycle`, named scenarios, and `BaseMockRepository<T>` to provide cloned, lock-protected in-memory collections initialized directly in C#.

When mock mode is enabled, scenario precedence is fixture lifecycle `Select(...)` override, then startup `MockScenario` configuration (or `FeatureManagement:MockScenario`), then `Primary`. Each host owns an isolated singleton lifecycle. `Reset()` restores the selected scenario baseline; `Reinitialize()` recreates the selected scenario instance, allowing tests to reuse a host safely.

Target scenario characteristics:

- Stable IDs and deterministic timestamps.
- Coherent relationships across content, channels, categories, products, carts, and users.
- Fresh isolated scenarios for tests.
- Explicit named scenarios: `Primary`, `Empty`, `Authorization`, `ExternalFailure`, and `LegacyCompatibility`.
- No real credentials or production-derived personal data.

Repository interfaces remain unchanged between Mongo and mock modes.

## MongoDB Indexes For Feature Changes

Every new or changed shared-platform Mongo query must be reviewed for its index
requirements, including filters, compound sort order, pagination tie-breakers,
and provider-specific behavior. When an index is needed, add or update its
definition in the executable BackOffice
[`MongoIndexOperationsService.Manifest`](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs),
including any feature-owned manifest that feeds it, in the same change as the
feature. Update the focused manifest and query tests. A repository-local
definition or a historical JSON snapshot alone is not picked up by the
post-deploy initializer; changing the endpoint itself is unnecessary when its
existing manifest-driven behavior already handles the definition.

Plan deployment of the updated BackOffice artifact and verification of the
required indexes before enabling or exposing the dependent functionality. The
BackOffice GitHub ZIP workflow invokes `POST /api/mongoindexes/initialize`
after deployment, but the operation is non-blocking and the workflow may not
run for changes outside its path filters. Check the per-index results, audit the
target database, and exercise the actual query against the target-compatible
provider; mock tests and a green pipeline are not proof that the query works.
For deployments outside that workflow, arrange the operator initialization and
verification explicitly. See [MongoDB Operations](mongo-operations.md) and
[ADR-034](adr/ADR-034-post-deploy-mongo-index-initialization.md).

## External Fakes

Provide deterministic implementations for:

- Blob upload/list/download and metadata (the current fake does not issue SAS URLs).
- YouTube metadata and uploads.
- Translator and AI completion.
- Discord, Telegram, Facebook, and Pinterest.
- reCAPTCHA and Web Push.
- Future transactional email.
- Clock/time behavior where expiry is tested.

Fakes support configurable latency, transient failure, permanent failure, malformed response, and cancellation. Do not scatter environment checks through controllers; select providers in composition roots.

VideoImporter’s fake BackOffice settings endpoint supports stateful per-channel
existing/missing settings plus `settings-auth`, `settings-transient`,
`settings-permanent`, `route-missing`, and `settings-malformed` scenarios.
Successful PUT responses are retained for subsequent GET requests. Desktop
tests must use the fake and temporary SQLite; they must not contact BackOffice,
Key Vault, or MongoDB. See [ADR-021](adr/ADR-021-video-importer-channel-settings.md).

BackOffice mock mode registers `DeterministicAiModelGateway` for the Chat
workflow interface and seeds prompt baselines in its in-memory scenario. The
authorized `api/chat`, `api/chat/translate`, and
`api/chat/transcript-analysis` routes therefore execute without Azure OpenAI
configuration or network access. The fake returns structured deterministic
responses regardless of the `EnableAiOrchestration` rollout flag. In non-mock
hosts the flag defaults off and retains the compatibility implementation;
operators initialize the stored baselines before enabling the new path. This
does not imply that other AI integrations (FAQ, Insights, Ask, or Script
Studio) use this fake.

## Local Application Matrix

| Application | Preferred local dependencies |
|---|---|
| BackOffice + SPA | In-memory scenario repositories, fake integrations, fake auth |
| ServerAPI + public/shop clients | Same scenario data, fake Blob, anonymous public behavior |
| ShortLinks | Canonical link scenario and in-memory visit tracking |
| Shooting ITA | Shared service mock or local ServerAPI |
| FreezerAnalysis API + SPA | `FeatureManagement:EnableDev` + `EnableMock` in Development, development-only account identity, scoped in-memory repository adapters over host-lifetime state, local IndexedDB for previously frozen field cards |
| VideoImporter | Temporary SQLite, fake BackOffice, fake YouTube |
| InsightScanner | Fake scan sources and fake BackOffice client |

## Dev Container Browser Setup

The repository Dev Container provides the .NET 11 SDK and Node 22. Its
post-create setup installs the frozen Yarn workspace, Playwright's Linux
browser dependencies, and the Chromium version resolved from the frontend
lockfile, and creates a local ASP.NET Core HTTPS development certificate.
Rebuild the container after changing its image or setup script.
Chromium being installed does not provide a browser tool to Copilot or
Impeccable; each agent/browser integration must separately be available in the
remote VS Code session.

The Shooter Workshop local API uses the existing Development configuration,
which enables its mock repositories. Register and sign in through the
Workshop UI; account sessions and Workshop mock records are in-memory and are
lost when ServerAPI restarts. Protected routes still require the real
PublicAccount session cookie and CSRF flow. Do not add a known development
password, bypass authentication, or save browser session state in the
repository.

## Configuration Hygiene

- Use user secrets for developer credentials that are genuinely required.
- Never commit local API keys, service-account files, connection strings, or production snapshots.
- Use documented placeholder values that cannot authenticate.
- Keep scenario data small enough for review.

## Test Strategy

### Unit

Pure domain transitions, validators, URI safety, acquisition rules, cache tag normalization, and mapping.

### Integration

WebApplicationFactory with test authentication and isolated mock scenarios. Exercise HTTP contracts, authorization, validation, cache coordination, and compatibility.

### Frontend

Vitest/Testing Library with route-aware helpers and mocked shared services. Test pending, success, empty, validation, and error states.

### BackOffice SPA Entity Template

New administrative entities should follow the route and component structure already used by `categories` and `galleries`. Register the feature in the BackOffice route manifest with an index route and a nested `:id` route:

- `/<entities>`: index page for the list and collection-level actions.
- `/<entities>/create`: create form.
- `/<entities>/:id`: detail page.
- `/<entities>/:id/edit`: edit form.

The `:id` route should use an outlet with its index child as the detail page and its `edit` child as the edit form. Keep the route modules colocated by responsibility (`index`, `detail`, and `form`), and export the component, loader, and action from each module's `index.ts` as appropriate. Use the existing lazy route registration in `frontend/back-office-spa/src/router/routes/lazy-index.ts` as the integration pattern.

#### List page

- Read the collection through the route loader and `useResolvedLoaderData`.
- Render the collection with the shared `GenericTable`, stable entity IDs, explicit `ColumnDef` columns, a useful search placeholder, and an empty-state message.
- Provide row actions for detail, edit, and delete. Destructive actions should use the existing fetcher plus confirmation modal pattern and show success or validation errors through the shared toast and error components.
- The page header is required: use `PageHeader` with the entity collection title and `createLink="./create"`.

#### Detail page

- Load one entity by route `id`; return a loading skeleton when the loader data is not available and render the entity details in `DetailPanel` or the nearest existing shared detail component.
- The page header is required: use `PageHeader` with the entity's display name, a link back to the collection, and an edit link. Include the existing delete callback/modal flow when the entity supports deletion.
- Keep detail-only operations, such as image management, on this page when they require an existing entity ID.

#### Create and edit form

- Reuse one form component for both modes where the fields and validation are shared. Detect the mode from the route parameter and populate edit values from the loader result.
- Submit through the established React Router `useFetcher`/`fetcher.Form` or `fetcher.submit` pattern and keep server validation authoritative. Render collection-level errors with `GenericErrorList` and field errors with `FieldError`.
- Disable controls while the mutation is pending, show a toast on success, and navigate to the detail page after create/update or back to the collection when that is the established entity flow. Preserve the existing confirmation-modal pattern for mutations that use it.
- The form page header is required: use `PageHeader` with a create title or an edit title that identifies the entity, plus the established back/cancel navigation.

#### Loader and data contract

- A collection loader returns the service/API collection result consumed by the list. An entity loader uses the route `id` and returns the service/API entity result, or `null` for create mode.
- Match the response shape already used by the owning service. Where an endpoint can return either a value or a `{ data: value }` envelope, normalize that shape at the route boundary before rendering rather than spreading response-shape checks through the component.
- The form loader must provide every reference collection needed to render controls, not just the entity (for example, the product form loads both the product and its categories).
- Keep mutation actions in the route module that owns the form or list operation. Use the shared service methods and preserve their request, response, validation, authentication, and cache behavior; do not introduce an ad hoc client in the component.

#### Images and file inputs

When an entity includes images, use a real file input with `accept="image/*"`; add `multiple` only when the entity supports multiple images. Keep selected files and upload state separate from the entity form state, disable the input and buttons while uploading, display server errors accessibly, and clear the input after a successful upload.

For create flows that accept images, include the files in the create form's `FormData` under the service's established field name. For edit/detail flows, prefer the existing entity-specific upload service after an ID exists, then refresh or update the loader-backed entity. Render previews from the returned public image data, enforce the server's image-count/validation limits in the UI, and provide the existing delete-image operation where supported. The `galleries/detail` and `channelNews/form` implementations are the repository examples for these two upload shapes.

### End To End

- BackOffice mutation to public cache refresh.
- Public catalog to anonymous cart to private download remains on hold with shop; no active test expansion.
- Short-link management to redirect and count.
- Desktop API-key submission to BackOffice remains an interactive/provider verification gate; existing Windows test suites now execute in CI.

Existing frontend Vitest and Windows VSTest runners execute in CI alongside backend HTTP tests. Real-browser desktop/mobile/SSR cookie/CSRF/CORS proof is still BLOCKED, not satisfied by Node or HTTP tests; see the [operational checklist](operations/phase5-activation-and-recovery.md).

`MorWalPizVideo.BackOffice.Tests` remains the owner of BackOffice, ServerAPI, shared, cross-API, and ShortLinks management/Reqnroll coverage. Host-owned redirect/resolution/click coverage lives in `MorWalPizVideo.ShortLinks.Tests`, while all five ShootingRange test files and their local fixtures/support live in `MorWalPizVideo.ShootingRange.Tests`. Reqnroll metadata remains declared in `.feature` sources and generated `.feature.cs` files must not be edited. Central CI runs all three backend test projects; deployment workflows use the dedicated host projects for ShortLinks and ShootingRange, while BackOffice and ServerAPI retain their existing mixed-project owner filters.

## Common Commands

Use project scripts and solution commands as defined by current manifests. Shared frontend packages build in models, services, layout order. Run the narrowest affected test/build first, then broaden to consumers. See the [test execution runbook](testing.md) for selected-test paths, exact commands, and CI-equivalent filters.

The [delivery/test matrix](deployment.md#delivery-and-test-matrix) lists actual runners and fresh pass/fail/not-run results. Empty active frontend suites fail (`--passWithNoTests=false`); filtered backend deployment suites emit TRX results and fail when the selected count is zero; desktop tests require Windows. `build-uncheck` is not a substitute for a failed TypeScript gate. CI changes do not authorize production operations.

## Documentation Discipline

New features update this guide and an ADR when they alter ownership, contracts, persistence, authentication, deployment, or operational policy.