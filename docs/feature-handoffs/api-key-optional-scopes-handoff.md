# Optional API-key scopes and explicit endpoint requirements

## Outcome

Complete API-key scope management in BackOffice and replace the Mongo initialization action's inline scope check with a reusable method attribute. Scopes are optional metadata on keys, not a new global authorization requirement.

Compatibility interpretation: existing keys need no updates to retain their existing access. Endpoints that already require a scope continue to deny keys without it. In particular, an existing unscoped deployment key still needs `mongoindexes.initialize` to initialize indexes; an empty scope list must not bypass that requirement.

Status: implemented and locally validated. No database migration or API contract migration was required.

## Baseline Evidence (Before Implementation)

Paths below are relative to the repository root.

- `MorWalPizVideo.Models/Models/ApiKey.cs`: persisted `Scopes` already maps to MongoDB `scopes` and defaults to an empty list.
- `MorWalPizVideo.BackOffice/Controllers/ApiKeysController.cs`: create/update requests already accept optional scopes; create, list, and detail responses expose scopes. Update preserves scopes when omitted or null, and an explicit empty list clears them. Existing JWT administration permissions, channel ownership checks, and impersonation blocking apply.
- `MorWalPizVideo.BackOffice/Services/ApiKeyService.cs`: creation originally trimmed, lowercased, removed blank scope strings, and deduplicated. Validation reads the current key from the repository.
- `MorWalPizVideo.BackOffice/Authentication/ApiKeyAuthenticationHandler.cs`: validates key state, IP restrictions, and rate limits; updates LastUsed before authorization; emits one scope claim per stored scope. A used timestamp does not prove endpoint success.
- `MorWalPizVideo.BackOffice/Authentication/ApiKeyAuthAttribute.cs`: selects API-key authentication without requiring scopes.
- `MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs`: only Initialize originally checked `mongoindexes.initialize` inline. Audit, Apply, and Remove used API-key-only authorization.
- `MorWalPizVideo.BackOffice/Controllers/SocialAssetsController.cs` and `Controllers/VideoImporterSettingsController.cs`: other endpoints already enforce upload/read/write scopes inline. They must retain their current behavior.
- `frontend/back-office-spa/src/models/apiKey.ts`: detail DTO includes scopes, but create/update requests and create response types omit them.
- `frontend/back-office-spa/src/routes/apiKeys/form/Component.tsx` and `form/action.ts`: no scope field or submitted scopes. `detail/Component.tsx` does not display scopes.
- `MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs`: directly invokes Initialize to test denial and success. Attribute enforcement will require HTTP-pipeline coverage rather than relying on direct calls.
- `MorWalPizVideo.BackOffice.Tests/Infrastructure/BackOfficeWebApplicationFactory.cs`: replaces authentication with a Test scheme. New API-key pipeline tests must explicitly retain/register the real API-key handler rather than assuming the replacement exercises authentication.
- `MorWalPizVideo.BackOffice.Tests/Features/VideoImporterSettingsEndpointTests.cs`: existing integration scenarios cover distinct read/write scope denials and missing-key behavior.
- `MorWalPizVideo.BackOffice/MorWalPizVideo.BackOffice.csproj` targets .NET 11. The SPA manifest uses React 19, React Bootstrap, React Router 7, TypeScript, and Vitest.
- `docs/architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md` explicitly requires 401 for invalid keys and 403 for valid keys without the initialization scope.

## Implemented Design

### Optional scope lifecycle

Reuse the existing Mongo field and controller-local DTOs. Do not introduce a new scope datastore, catalog endpoint, RBAC permission hierarchy, or shared-package contract migration.

- Create without scopes, with null, or with an empty list produces an unscoped key.
- Update with omitted or null scopes preserves the stored list; an explicit empty list clears it.
- Normalize supplied scope values consistently on create and update: trim, invariant lowercase, remove blanks, and deduplicate. The API returns 400 for null elements.
- Keep scope strings open-ended to support existing and future endpoint capabilities. No wildcard, hierarchy expansion, or global administrator scope override.
- Extract only the existing normalization into a small BackOffice-owned helper reused by the create service and update controller. Do not move all key administration into a new service.
- Do not rewrite existing key documents or normalize their values opportunistically during authentication.

### Explicit endpoint authorization

The BackOffice-owned `RequireApiKeyScopeAttribute` accepts one nonempty required scope, derives from the existing API-key authentication attribute, and contributes an ASP.NET authorization requirement through `IAuthorizationRequirementData`. A registered handler checks exact, case-insensitive scope values only on identities authenticated by the `ApiKey` scheme. The shared API-key scheme constant is used by the existing attribute, handler, and registration.

- A protected action requires an authenticated API-key identity and an exact, case-insensitive scope claim on that identity.
- Claims from a separate JWT identity must not satisfy the requirement for an unscoped API-key identity.
- Missing/invalid keys receive the existing API-key 401 challenge; authenticated API keys missing the scope receive 403 through the API-key scheme.
- A blank declared requirement is a programmer error, never a request-time allow-all.
- Apply the new attribute to Mongo Initialize and remove only its inline check. Keep its route, service availability, cancellation, and result handling unchanged.
- Keep the controller's existing API-key attribute; do not decorate Audit, Apply, or Remove with new requirements.
- Do not refactor the other already-scoped controllers in this slice. Their authorization is verify-only regression scope.

### Dashboard refinement

Use the existing form and detail layout, React Bootstrap controls, fetcher submission, route actions, error display, and shared admin HTTP helpers.

- Add an optional multiline Scopes field to create/edit, one scope per line, populated from the existing DTO.
- Explain that scopes are needed only for endpoints that explicitly require them; show `mongoindexes.initialize` as an example, not a default grant.
- Submit an explicit list from the form, including an empty list when the user clears the field. Preserve unfamiliar scopes loaded from the server.
- Keep frontend normalization consistent with the server, with the server authoritative.
- Extend app-local request/response types to match existing backend fields and use them for the submitted payload.
- Display scopes in detail as wrapping values, or an explicit "No scopes assigned" state. Do not label an unscoped key unrestricted.
- Preserve key creation/regeneration, rate limits, expiry, IP restrictions, channel selection, toasts, and navigation.

Impeccable implementation lens: Operate mode; refinement, not redesign. No BackOffice PRODUCT.md or DESIGN.md exists in the inspected frontend tree; the current form/detail source and Bootstrap conventions remain the incumbent context. The new field has a visible label and help text; assigned values wrap in the existing detail layout. Focused component tests cover edited values, multiple scopes, and the empty state. A browser screenshot at desktop/mobile breakpoints was not captured because this session had no authenticated BackOffice preview; visual overflow remains to be confirmed in the deployed/local authenticated UI. No new design system was introduced.

## Impacted Projects

- **MorWalPizVideo.BackOffice:** normalization, existing API-key DTO validation, authorization attribute/handler registration, and Mongo Initialize metadata.
- **frontend/back-office-spa:** local types, create/edit submission and controls, detail display, and focused tests.
- **MorWalPizVideo.BackOffice.Tests:** API-key lifecycle, isolated authorization-pipeline coverage, and Mongo action metadata tests.
- **Verify only:** Models and Domain persistence, MVC helpers, existing scoped SocialAssets/VideoImporter settings endpoints, API deployment workflow.
- **Not affected:** ServerAPI, ShortLinks, other SPAs, shared frontend packages, Windows clients, other contracts projects, AppHost, ServiceDefaults, and other deployment hosts. No dependencies or framework changes.

## Impacted Files

### Modify

- `MorWalPizVideo.BackOffice/Controllers/ApiKeysController.cs`: consistent normalization/validation of optional supplied scopes, preserving update semantics.
- `MorWalPizVideo.BackOffice/Services/ApiKeyService.cs`: reuse extracted normalization on creation.
- `MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs`: declarative Initialize requirement in place of inline logic.
- `MorWalPizVideo.BackOffice/Authentication/ApiKeyAuthAttribute.cs`: shared API-key scheme name.
- `MorWalPizVideo.BackOffice/Program.cs`: register the scope requirement handler.
- `frontend/back-office-spa/src/models/apiKey.ts`: optional request scopes and create-response scopes.
- `frontend/back-office-spa/src/routes/apiKeys/form/Component.tsx`: accessible optional scope input, edit initialization, and submit.
- `frontend/back-office-spa/src/routes/apiKeys/form/action.ts`: trimmed scope submission with explicit clear behavior.
- `frontend/back-office-spa/src/routes/apiKeys/detail/Component.tsx`: wrapping scope display and empty state.
- `MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs`: action metadata and direct initialize behavior.

### Add

- `MorWalPizVideo.BackOffice/Authentication/RequireApiKeyScopeAttribute.cs`: method/class requirement metadata.
- `MorWalPizVideo.BackOffice/Authentication/ApiKeyScopeAuthorizationHandler.cs`: API-key-identity-bound authorization.
- `MorWalPizVideo.BackOffice/Services/ApiKeyScopeNormalizer.cs`: normalization reused by create and update.
- `MorWalPizVideo.BackOffice.Tests/Features/ApiKeyScopeAuthorizationTests.cs`: identity isolation and HTTP 401/403/200 behavior, including unscoped legacy endpoints.
- `MorWalPizVideo.BackOffice.Tests/Features/ApiKeyScopeManagementTests.cs`: update preservation, normalization, rejection, and explicit clearing.
- `frontend/back-office-spa/src/routes/apiKeys/form/Component.test.tsx`, `form/action.test.ts`, and `detail/Component.test.tsx`: editing, payload, and detail-state coverage.

### Generated/Migration

None. The field and wire capability already exist.

### Documentation

- This handoff: record implemented files, validation results, and remaining operational evidence.
- `docs/architecture/security.md`: optional key scopes versus explicit endpoint enforcement, and LastUsed semantics.
- `docs/architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md`: describe declarative enforcement and how operators assign the deployment scope; retain the existing authorization decision.
- `docs/architecture/mongo-operations.md`: dashboard assignment of the initialization scope and verification of initialization results.

### Verify Only

- `MorWalPizVideo.Models/Models/ApiKey.cs`: existing defaults and BSON field.
- `MorWalPizVideo.BackOffice/Authentication/ApiKeyAuthAttribute.cs` and `ApiKeyAuthenticationHandler.cs`: existing authentication, claims, rate limits, and LastUsed behavior.
- `MorWalPizVideo.BackOffice/Authorization/AllowUserAuthorization.cs`: existing user policy provider remains unchanged.
- `MorWalPizVideo.BackOffice/Controllers/SocialAssetsController.cs` and `VideoImporterSettingsController.cs`: preserve existing requirements.
- `MorWalPizVideo.BackOffice.Tests/Features/VideoImporterSettingsEndpointTests.cs` and `ChannelTenancyAuthorizationTests.cs`: regression coverage.
- `MorWalPizVideo.BackOffice.Tests/Infrastructure/BackOfficeWebApplicationFactory.cs`: used for key-management HTTP tests; a small isolated TestServer verifies attribute authorization without changing shared test authentication.
- SPA API-key form/detail loaders and shared endpoint helpers: existing payloads already carry scopes.
- `.github/workflows/deploy-backoffice-api.yml`: existing secret/header and nonblocking initialization behavior.

## Impact Matrix

| Area | Decision |
|---|---|
| Backend/API | Complete existing optional input handling; declarative Mongo scope enforcement. No route changes. |
| Frontend/UI | Optional create/edit field and detail display within existing screens. |
| Database/Data | Reuse existing field. No backfill, index change, or key rotation. |
| Contracts/Models | App-local TypeScript alignment and validation of existing API fields only. |
| Authentication/Authorization | No global scope requirement; scope checks opt in per action and remain API-key-specific. Existing admin/channel checks unchanged. |
| Validation | Consistent supplied-list normalization and visible malformed-input errors. |
| Cache | No new caching or eviction; key validation already reads current repository state. |
| Configuration/Secrets | No new configuration. Never expose raw keys in tests, logs, screenshots, or handoff evidence. |
| Logging/Telemetry | Preserve existing authentication/admin logging. LastUsed means authentication, not successful endpoint execution. |
| Background Jobs | Not applicable. |
| Deployment/Operations | API and SPA normal deployment; give the dedicated deployment key its required scope through administration. |
| Backward Compatibility | Preserve unscoped-key access to actions without explicit scope requirements; preserve existing 403s on scoped actions. |

## Reuse Opportunities

Reuse the existing persisted Scopes field, API-key create/update/read DTOs, scope claim emission, API-key authentication attribute, admin permissions/channel checks, shared HTTP endpoints, Bootstrap form controls, fetcher error handling, and BackOffice test fixtures. Keep API-key scopes separate from the user RBAC permission expander despite constants sharing a file.

## Risks

- **High - authorization bypass:** treating an empty scope list as unrestricted would open protected Mongo operations. Mitigation: no empty-list bypass; prove 401/403/allowed behavior through HTTP.
- **High - mixed-identity grant:** a scope on a JWT identity could satisfy an unscoped key. Mitigation: check the authenticated API-key identity only; test both mixed and JWT-only principals.
- **Medium - silent scope loss:** editing a key could erase capabilities. Mitigation: prefill all existing values, preserve unknown strings, distinguish omitted update from explicit clear, and test round trips.
- **Medium - misleading deployment success:** HTTP 403 can coexist with LastUsed and a successful deployment. Mitigation: documentation and an operator verification of the initialization summary; do not weaken the workflow's accepted behavior.
- **Medium - test false confidence:** direct action calls bypass attributes and the shared factory replaces authentication. Mitigation: an isolated TestServer exercises the authorization middleware with the ApiKey scheme identity and proves 401, 403, and allowed behavior.
- **Low - data compatibility:** old records lack the field. Mitigation: retain the existing empty default and add a focused legacy deserialization check.
- External-service risk: no new external integration. Existing Mongo index application risks and privileged legacy audit/apply/remove access remain unchanged.

## Technical Debt

- Already-scoped SocialAssets and VideoImporter settings actions duplicate scope checks. Nonblocking; defer conversion to avoid expanding authorization changes.
- Controller-local API-key contracts and app-local TypeScript duplication remain. Do not migrate shared contracts for this feature.
- LastUsed updates are fire-and-forget and replace a record through the repository; concurrent metadata mutation merits a separate focused concurrency investigation, not an unverified redesign here.
- Detail regeneration error handling and loader error translation have unrelated limitations. Leave unchanged.

## Validation Performed

- Backend: built `MorWalPizVideo.BackOffice.Tests` in Release, then ran the focused `ApiKeyScopeAuthorizationTests`, `ApiKeyScopeManagementTests`, `MongoIndexOperationsTests`, and `VideoImporterSettingsEndpointTests` filter without rebuilding. Result: 41 passed, 0 failed.
- Authorization coverage includes no-key 401; unscoped/wrong-scope 403 on the protected operation; case-insensitive exact match allowed; unscoped key allowed on a legacy API-key-only operation; and a JWT scope not satisfying the API-key requirement.
- Key lifecycle coverage includes omitted scope preservation, trimming/case normalization/deduplication, null-item 400, and explicit empty-list clearing.
- Frontend: ran Prettier on seven changed SPA files, then three focused Vitest files (5 tests passed) and `tsc -b --pretty false` (passed).
- Backend build reports existing NuGet vulnerability advisories for ImageSharp and existing domain/test warnings; no warning in the changed backend files remains.
- No browser screenshot or responsive visual capture was performed because an authenticated BackOffice preview was unavailable. No production deployment or Mongo-provider initialization was run.
- Full backend/SPA suites and repository-wide formatting/lint remain outside this focused validation.

## Migration And Rollback

No MongoDB schema migration, data backfill, SQLite change, cache migration, auth-token transition, or configuration migration is needed. The scopes field and API contracts already exist and tolerate absent scopes. Existing keys do not require rotation.

Deploy the backend first, then the SPA. The old SPA omits scopes on update and therefore preserves them. The updated SPA uses fields already understood by the current API. No feature flag is required.

Assign `mongoindexes.initialize` to the dedicated deployment key through the API-key edit screen before expecting the post-deploy call to succeed. This is a targeted capability grant, not a bulk key migration or key rotation. Monitor initialization HTTP/result summaries, not LastUsed alone. The key also retains legacy index-operation access as documented in ADR-034.

Rolling back UI or attribute implementation leaves saved scope values readable by the existing system. Remove an accidentally assigned scope through authorized administration; rotate/revoke only if key compromise warrants it. Rolling back application code does not remove Mongo indexes already created by initialization.

## Open Questions

None blocking under the compatibility interpretation above. If "existing keys need no updates" is intended to let unscoped keys call explicitly scope-protected endpoints, that is a different authorization policy and must be approved explicitly rather than inferred.
