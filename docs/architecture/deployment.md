# Deployment Architecture

## Production Topology

```mermaid
flowchart LR
    Browser[Browser] -->|HTTPS| Aruba[Aruba: morwalpiz.com]
    Aruba -->|Static/SSR frontend delivery| Browser
    Browser -->|CORS HTTPS| API[Azure App Service: morwalpiz-serverapi.azurewebsites.net]
    Admin[Admin browser] -->|HTTPS| AdminSpa[Azure: morwalpiz-admin-spa.azurewebsites.net]
    AdminSpa -->|Credentialed CORS + CSRF| BO[Azure: morwalpiz-admin.azurewebsites.net]
    FreezerUser[FreezerAnalysis user] -->|HTTPS| FreezerSpa[Azure: FreezerAnalysis SPA]
    FreezerSpa -->|Credentialed CORS + CSRF| FreezerAPI[Azure: FreezerAnalysis API]
    Shooter[Range user] -->|HTTPS| ShootingClient[Azure App Service: Shooting Range SSR client]
    ShootingClient -->|Credentialed CORS + CSRF| ShootingAPI[Shooting Range API]
    WorkshopUser[Workshop user] -->|HTTPS| Workshop[https://workshop.morwalpiz.com]
    Workshop -->|Same-origin /api proxy + CSRF| API
    Follower[Follower] -->|HTTPS| Shorts[shorts.morwalpiz.com / ShortLinks]
    API --> Mongo[(MongoDB)]
    BO --> Mongo
    Shorts --> Mongo
    API --> Blob[(Azure Blob Storage)]
    BO --> Blob
    BO --> Vault[Azure Key Vault]
    ShootingAPI --> RangeSql[(SQL Server)]
```

There is no source-backed production reverse proxy from `morwalpiz.com` to ServerAPI. The browser calls Azure ServerAPI directly. Relative `/api` proxy behavior is local-development behavior only.

## Public Hosts

- `https://morwalpiz.com`: canonical public frontend on Aruba.
- `https://morwalpiz-serverapi.azurewebsites.net`: public API.
- `https://morwalpiz-admin-spa.azurewebsites.net`: BackOffice SPA.
- The BackOffice SPA image must publish `manifest.webmanifest`, `icon-192.svg`, `icon-512.svg`, and `push-sw.js` as real static files. Nginx serves the manifest and push worker with their own MIME types, 404 behavior, and revalidation policy; the worker is intentionally excluded from immutable asset caching.
- `https://morwalpiz-admin.azurewebsites.net`: BackOffice API; credentialed CORS accepts only the BackOffice SPA origin.
- FreezerAnalysis API and SPA hosts are environment-managed Azure Web Apps; the SPA receives the API origin through `VITE_FREEZER_API_BASE_URL` at image build time.
- `https://shorts.morwalpiz.com`: branded redirects.
- `https://workshop.morwalpiz.com`: dedicated private Shooter Workshop SPA origin.
  Production uses the image's same-origin `/api/` proxy to ServerAPI; direct
  credentialed CORS remains a controlled rollback/diagnostic path and admits exactly
  this origin when enabled.
- Shooter Booking's host is environment-managed. Its dedicated workflow deploys
  a commit-SHA image to `TRAVEL_CLIENT_APP_NAME`; the browser uses same-origin
  `/api/`, proxied to the root origin in runtime `VITE_API_BASE_URL`.
- Shooting Range client and API hosts are environment-managed Azure App Services; the client receives the API origin through runtime `API_BASE_URL`.

The browser session between the admin SPA and BackOffice API is the Secure, HttpOnly `auth_token` cookie with `SameSite=None`; unsafe cookie requests carry the CSRF token from `/api/auth/csrf`. The SPA does not read `localStorage.authToken` or send a browser Bearer header. API-key headers remain supported for VideoImporter, InsightScanner, and other explicitly machine-authenticated callers.

Before enabling platform email history, verify that both sending hosts use the
same intended Mongo database, audit its history indexes and access controls,
and deploy the BackOffice reader before the SPA. Mixed host versions and
history-write failures leave gaps. Real SMTP, privacy/backup policy and deployed
database/index verification remain rollout gates; see [ADR-032](adr/ADR-032-platform-email-history.md).

Shooting Range is not publicly exposed yet but is expected to be soon. Its API and client workflows remain bound to the GitHub `production` environment. Before public exposure, the release must satisfy the authorization, CORS, CSRF, account-state, response-contract, SQL Server readiness, and booking-integrity gates in [Shooting Range Booking](../shooting-range-architecture.md).

The shop remains pre-production and on hold. Existing shop workflows or runtime artifacts do not imply approval to deploy or evolve it; deployment automation must be reviewed when the hold is eventually lifted.

Other Azure application names and custom bindings are environment-managed and must be inventoried before deployment changes.

## Container Image Staging

Deployment workflows run validation first, then build and push a commit-SHA image and a mutable `latest` tag to the configured Azure Container Registry. Buildx imports and exports a per-image `buildcache` registry reference. BackOffice API, ServerAPI, and ShortLinks also retain their existing ZIP-package deployments to Azure Web Apps in separate jobs. Their test gates are prerequisites for both jobs. ServerAPI runs its anonymous account bootstrap smoke test after the package deployment. The Azure image-deployment step remains explicitly skipped in these workflows.

After a successful BackOffice ZIP deployment, the workflow waits up to five
minutes for `https://morwalpiz-admin.azurewebsites.net/health/ready`, then
calls `POST /api/mongoindexes/initialize` once over HTTPS. The production
GitHub environment must define the `MONGO_INDEX_INITIALIZATION_API_KEY` secret
for an API key with the `mongoindexes.initialize` scope. Redirects are not
followed. Missing secret, readiness timeout, HTTP/network error, or
unverified indexes generate a workflow warning and summary but do not fail the
pipeline; test, build, and deployment failures still block it. A green deploy
does not prove indexes were created: on initialization errors, the step
summary includes the complete endpoint response, including provider exception
messages and inner exception messages, to support diagnosis; it omits stack
traces. The detailed response is
restricted to the authenticated initialization call but may expose internal
implementation details; treat the workflow summary accordingly. Use the
authenticated audit endpoint after any warning. Warnings from apply attempts
that are subsequently verified are also included in the summary. Calls outside
this GitHub workflow require operator action.

Shooting Range is an active exception: its workflow deploys the commit-SHA image after the mock and disposable SQL Server gates pass. Shooter Workshop's image deployment is also enabled in source, despite its workflow's stale image-only comment. Shooter Booking follows that active deployment pattern after nonempty client tests and a checked build. FreezerAnalysis image deployment remains skipped while image-only staging is prepared. Resuming any disabled deployment path requires verifying runtime configuration, health/readiness, and rollback. No image cleanup is performed by these workflows. The shop workflow follows image-only staging, but this does not lift its product or runtime hold.

### Shooter Booking delivery

[Booking's workflow](../../.github/workflows/deploy-shooter-booking-client.yml)
runs on relevant `main` pushes or manual dispatch. It validates locked workspace
dependencies, dependency-ordered shared builds, nonempty Booking tests and the
checked client build before registry authentication. Publishing/deployment use
the GitHub `production` environment, per-image registry caching and the immutable
commit-SHA tag. Configure environment approvals before merging: the workflow is
active automation, not a declaration that the Travel feature is release-ready.

Required variables are `AZURE_CONTAINER_REGISTRY_LOGIN_SERVER`,
`TRAVEL_CLIENT_APP_NAME` and `TRAVEL_API_BASE_URL`. The API value must be an HTTPS
root origin, optionally ending in `/`, without `/api`, credentials or query.
Existing Azure identity secrets are `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET`,
`AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`; federated Azure login and registry
access must be configured for the production identity. The workflow discovers the
Web App resource group and changes only the `VITE_API_BASE_URL` app setting.

The Docker build requires a nonempty API build argument, but deliberately builds
the browser with an empty API base. The build argument does **not** configure
nginx at runtime. The image sources its origin-validation script before nginx
template substitution; this removes an optional trailing slash so `/api/...`
and query strings reach ServerAPI unchanged. Missing or malformed runtime
configuration fails startup explicitly. Central CI supplies a non-secret test
origin for Booking's clean image build.

Booking reuses the shared account-mail page and services for confirmation and
password recovery, with `site: "travel"`. Token fragments are captured and
scrubbed before router initialization; confirmation requires a user action.
Token routes receive `no-store` and `no-referrer` headers. Configure
`PublicAccount:Mail:TravelOrigin` on the backend, the corresponding account/mail
feature settings and DNS/TLS independently. This client workflow does not deploy
ServerAPI or BackOffice and does not require or introduce Mongo transactions.

Local evidence: the clean Node 26/Yarn builder passed 17 Booking tests and the
checked shared/client builds; the final nginx image built successfully. Isolated
container smoke checks passed for both slash variants, API path/query
preservation, all four account routes, token-route headers and invalid-origin
startup failures. Workflow YAML was checked structurally, not with actionlint or
a hosted run. The shared host's stale nested Vitest mocker still prevents its
local account test suite; the clean container proves those tests pass with the
locked dependency graph. Browser captures could not run because Chromium is
unavailable.

No image was pushed and no cloud deployment was performed. Hosted authentication,
secure-cookie/CSRF behavior, mail delivery, DNS/TLS and independent Workshop
sessions remain release checks. The unfinished Travel proximity, dedupe, AI and
non-transactional moderation/recovery work remains a separate feature blocker.
The requester owns real Mongo index verification. Roll back the client using a
known prior SHA; do not roll backend readers back to versions that ignore hidden
content.

## Local Orchestration

Aspire AppHost starts:

- ServerAPI, public client, and the on-hold shop client for local compatibility.
- BackOffice and BackOffice SPA.
- ShortLinks.
- Shooting Range API and client.
- Shooter Workshop client at the explicit `http://localhost:5179` endpoint, connected
  to ServerAPI for local account/API proxying.

It does not provision MongoDB, Key Vault, Shooting ITA, or either WPF application. Developers supply those dependencies or use mocks/fakes.

Local development keeps the relative `/api` Vite proxy and Development credentialed CORS behavior. The Workshop client uses its explicit `http://localhost:5179` origin; production uses the same-origin `/api/` proxy and retains `https://workshop.morwalpiz.com` in the ServerAPI credentialed CORS allow-list for controlled rollback and browser diagnostics. The production public frontend continues to call ServerAPI directly, while only the BackOffice SPA uses credentialed cross-origin calls to the BackOffice API.

## CI Baseline

Current central CI builds the active frontend applications plus the Workshop delivery
path, five backend hosts, both Windows clients, and Aspire AppHost. It executes the
existing backend/YouTubeUtilities, frontend workspace suites (including
`shooter-workshop.client`) and two Windows desktop suites, plus clean Buildx builds of
all five API Dockerfiles and the staged Workshop SPA image without pushing it.
Deployment workflows use the shared local composite action to push images after their
validation gates. Jobs fail on errors; frontend/desktop test gates reject empty
collections. Matrix `fail-fast: false` collects independent failures; it does not
permit failure. Delivery wiring does not claim that Workshop product implementation is
complete.

The Back Office, FreezerAnalysis, public client, Shooter Booking, Shooting Range, and
Workshop SPA deployment workflows publish Vitest JUnit results as GitHub Checks and
upload the report as a run artifact when Vitest produces it. Their job summaries state
the test outcome and whether a report is available; raw ANSI test output is kept in
the step logs. The Shop client currently has no test script or test files, so its
workflow reports build validation only and does not claim test results.

FreezerAnalysis Chromium dependency installation is pinned to Ubuntu 24.04, which is supported by its Playwright version. Its Node image supplies Yarn directly. Linux test-result publishers do not create PR comments, while Windows test jobs upload TRX reports as artifacts because the publisher action requires a Linux runner.

The BackOffice and ServerAPI deployment workflows use the mixed `MorWalPizVideo.BackOffice.Tests` project with stable group filters before image publishing. BackOffice runs `BackOffice`, `Shared`, and `CrossApi`; ServerAPI runs `ServerAPI`, `Shared`, and `CrossApi`. ShortLinks has a focused gate in `MorWalPizVideo.ShortLinks.Tests`, containing only host-owned redirect/resolution/click coverage; BackOffice-owned management and Reqnroll coverage remains in the mixed project. ShootingRange uses `MorWalPizVideo.ShootingRange.Tests` for both mock and real-Mongo gates. Each active focused job rejects an empty test list. Neither workflow creates a separate ServerAPI test project. A failed validation job prevents image publication.

Required improvements for active surfaces:

- Keep shared frontend packages built in dependency order.
- Keep AppHost build verification and the active backend test projects green.
- Keep central CI's full `MorWalPizVideo.BackOffice.Tests` regression gate plus the dedicated ShortLinks and ShootingRange projects. Keep BackOffice and ServerAPI image publication gated by their owner-specific mixed-project filters plus `Shared`/`CrossApi` coverage, and retain the independent `MorWalPizVideo.YouTubeUtilities.Tests` gate; path filters include `MorWalPizVideo.YouTubeUtilities/**` so shared YouTube changes cannot publish without those tests passing.
- Require focused Shooting Range API authorization/integrity tests and non-empty client tests before image publication.
- Keep clean PR-time Docker builds for every active SPA image and the existing API Dockerfiles.
- Add secret scanning, dependency/security review, and documentation link validation.

### Delivery And Test Matrix

| Owner/surface | Central gate | Delivery gate | Local evidence / status |
|---|---|---|---|
| BackOffice, ServerAPI, ShortLinks, Range | .NET 11 Release builds; full `BackOffice.Tests`, `ShortLinks.Tests`, and `ShootingRange.Tests` regression | BackOffice: `BackOffice|Shared|CrossApi`; ServerAPI: `ServerAPI|Shared|CrossApi`; ShortLinks host tests before image publication; Range dedicated mock and disposable SQL Server gates before image publication | Migration validation is recorded below; production qualification remains separate |
| YouTubeUtilities | Existing xUnit suite | Both publishing APIs retain tests and dependency path filters | PASS: 6 passed, 0 failed, 0 skipped |
| AppHost | .NET 11 Release build | Local orchestration, not a production deployable | PASS: local Release build on SDK 11.0.100; hosted/local orchestration remains unverified |
| Shared models/services/layout | `yarn --cwd frontend build:shared` in dependency order | Required before active frontend checks | PASS |
| Shooter Workshop | `shooter-workshop.client` CI test/build matrix entry; SPA image and dedicated workflow | SHA image deployment is enabled after nonempty client tests/build; complete acceptance, browser proof and host configuration remain release gates | Implementation and delivery wiring present; production/release evidence remains open |
| Shooter Booking | `shooter-booking.client` CI test/build matrix entry; clean SPA image build | SHA image deployment after nonempty client tests, checked build and production environment gate | 17 tests, clean checked image build and local nginx smoke checks pass; unfinished feature and hosted release checks remain open |
| Shared services | `yarn --cwd frontend workspace @morwalpizvideo/services test --passWithNoTests=false` | Admin/Ask/public-video workflows also execute this suite | PASS: 2 files, 18 tests; config collects `src/**/*.test.ts`, including transport tests |
| BackOffice SPA | `yarn --cwd frontend workspace back-office-spa test --passWithNoTests=false`; checked `build` | Test job and checked build required via `needs: test` before image/publish | Tests PASS: 63 files, 290 tests; full typecheck remains a failed gate, not replaced by `build-uncheck` |
| Ask | `yarn --cwd frontend workspace ask.client test --passWithNoTests=false`; `build:all` | Tests/shared transport/checked client+SSR build before Azure login | FAIL: 1 file, 2 passed/2 failed; existing SSR error-propagation failures |
| Public video | `yarn --cwd frontend workspace morwalpizvideo.client test --passWithNoTests=false`; `build:all` | Tests/shared transport/checked client+SSR build before Azure login | PASS: 1 file, 4 tests; legacy API-key lint gate remains failed separately |
| Shooting ITA | `yarn --cwd frontend workspace shooting-ita-frontend test --passWithNoTests=false`; `build:all` | No new deployment introduced | PASS: 12 files, 32 tests |
| Range client | `yarn --cwd frontend workspace shooting-range.client test --passWithNoTests=false`; `build:all` | Existing nonempty tests and checked client/SSR build before image push | PASS: 4 files, 26 tests; browser release evidence still BLOCKED |
| Shoot Recorder | `yarn --cwd frontend workspace shoot-recorder test --passWithNoTests=false`; checked `build` | No new deployment introduced | PASS: 6 files, 16 tests |
| InsightScanner.Tests | Windows only, xUnit 2/VSTest, Release/AnyCPU; TRX executed count must be positive | No desktop deployment introduced | PASS: 4 passed, 0 failed, 0 skipped |
| VideoImporter.Tests | Windows only, xUnit 2/VSTest, Release/AnyCPU; TRX executed count must be positive | No desktop deployment introduced | PASS: 9 passed, 0 failed, 0 skipped |
| VideoImporter installer | Manual `Build VideoImporter installer` workflow; Windows tests, self-contained x64 publish, pinned Inno Setup, versioned artifact (90-day retention) | Operator downloads and runs the per-user installer; no automatic deployment or release publication | Workflow and packaging authored; hosted build and Windows install/update not yet verified |
| API Dockerfiles | Shared Buildx composite action, clean build, push disabled | Five API Dockerfiles preserve transitive manifests and use BuildKit cache mounts where applicable | Clean image build NOT RUN locally: Docker daemon unavailable |
| Active SPA images | Shared Buildx composite action builds BackOffice, Ask, public video, Shooting Range, and FreezerAnalysis SPA images without pushing | SPA deployment workflows call the same action to build and push | Clean image build NOT RUN locally: Docker daemon unavailable |
| Shop and standalone utilities | No test expansion or new gate | Shop image is staged only; Azure deployment remains skipped and the product hold remains | NOT RUN; historical shop Sass failure is not fixed or bypassed |

The frontend counts and legacy .NET test results above are from the 2026-10-01 local-runner snapshot, not fresh GitHub/Linux results or browser proof. At that time, the local SDK was `10.0.400-preview.0.26322.102` and CI selected `10.0.x`; CI restores first and uses `--no-restore`. Current .NET 11 validation is recorded below. Neither snapshot proves hosted runtime, browser, container, or production compatibility. See [transport isolation](transport-isolation.md) and [Windows applications](windows-apps.md) for other build/typecheck/lint evidence. Deployment workflow path filters include workspace manifests/lockfile and Dockerfiles; API paths include transitive YouTubeUtilities dependencies where required.

Additional fresh checks: `yarn --cwd frontend/back-office-spa tsc -b --pretty false` FAILS with the same eight unrelated Toast/product/sponsor errors. `yarn --cwd frontend/morwalpizvideo.client eslint src/services/apiKeys.ts` FAILS with seven existing `no-explicit-any` errors. No errors were suppressed or fixed outside scope. Desktop suites now pass with 4 and 9 executed tests. Parsed YAML validates changed workflow paths, runners and test/build ordering before cloud steps; no GitHub jobs were executed locally. The remaining frontend failures and browser/container/cloud gates mean this is not an all-green release certification. Lint remains a required release-review check even where a legacy workflow does not automate it.

## Container Baseline

API Dockerfiles use .NET 11 SDK/runtime images pinned to the `resolute` Ubuntu 26.04 variant, copy transitive project manifests before restore, and use BuildKit NuGet cache mounts. FreezerAnalysis additionally uses a BuildKit Yarn cache mount while building its bundled SPA and installs PowerShell from the matching Ubuntu 26.04 Microsoft package feed. CI builds all five API Dockerfiles and active SPA images with Buildx and does not push test images. BackOffice, ServerAPI and ShortLinks retain ZIP deployment while their image deployments remain disabled; Shooting Range currently has an enabled image deployment step, while FreezerAnalysis image deployment remains disabled. Confirm protected-environment approval before release. Local clean image builds were not completed because the shared filesystem was nearly full; hosted builds remain required. Credential context/publish exclusions do not invalidate historical artifacts; operator review remains required.

### .NET 11 migration status (2026-11-23)

All 21 C# project targets, the .NET 11 CI SDK selectors, API Docker SDK/runtime
images, runtime-aligned Microsoft package references, and FreezerAnalysis
Playwright output paths have been retargeted to .NET 11. The local
`MorWalPizVideo.BackOffice.Tests` Release graph built successfully and its full
suite passed with 771 passed, 2 skipped, and 0 failed on SDK 11.0.100/runtime
11.0.0. Aspire AppHost restore/build and local container-image validation are
not yet complete: the 29 GB shared filesystem had 345 MB free and restore/image
operations failed with “No space left on device.” No application image or
production artifact was published or deployed by this work. Remaining test,
Windows, clean-image, hosted-runtime, and mixed-version gates are not satisfied
by the local BackOffice test result.

Frontend containers use each application's established runtime/build-time configuration. The shop client's existing runtime injection is retained but receives no active evolution while the hold applies.

The public MorWalPizVideo client container uses Node 26 Alpine, Buildx, and the existing Azure Container Registry BuildKit cache reference. Its Dockerfile uses builder-local locked Yarn/npm cache mounts and dependency-ordered shared-package layers; the deployment workflow retains the SHA/latest image tags, ACR cache import/export, and deployment by immutable SHA. The ACR cache provides cross-run BuildKit layer reuse; the builder-local package mounts are not treated as a cross-run cache backend. The workflow uses `docker/build-push-action@v6`. ServerAPI Docker caching remains on hold and is not implied by this client path.

## Release Order

For cross-cutting changes:

1. Deploy backward-compatible Models/Domain/Contracts behavior.
2. Verify Mongo indexes through the post-deploy initialization result and authenticated audit endpoint; the BackOffice GitHub ZIP workflow attempts initialization, but it does not make index failure a deployment gate.
3. Deploy the Shooting Range API and verify `/health` and `/health/ready`.
4. Before public exposure, verify deny-by-default authorization, the configured client origin, CSRF/login/session restoration, manually inserted administrator access, safe DTOs, and booking invariants.
5. Deploy the Shooting Range client with its immutable image SHA and verify runtime `API_BASE_URL` against the API.
6. Deploy other active frontend and desktop consumers.
7. Observe legacy route/data usage.
8. Remove compatibility paths only after a defined zero-use window.

## Health And Rollback

- Liveness checks process responsiveness only.
- Readiness checks critical stores required by that host.
- Optional external-provider failures are reported without necessarily failing liveness.
- Rollback artifacts and configuration are retained for every release.
- Shooting Range container images and API releases are addressed by immutable commit SHA; a previous SHA can be redeployed manually.
- Database changes are additive until rollback risk has passed.
- Blob migrations copy and checksum before switching references; old locations remain read-only during verification.

## Blob Deployment Policy

Configure `BlobStorage:Endpoint` to the Blob service HTTPS endpoint and keep `PreferManagedIdentity=true` in production. `DefaultAzureCredential` is used by the singleton service client. `BlobStorage:ConnectionString` remains an environment-managed local-development and rollback fallback; never store it in source or evidence.

For social asset SAS, configure the BackOffice managed identity with `Storage Blob Data Contributor` on the upload scope and `Storage Blob Delegator` at the storage-account scope. Also configure `BlobStorage:StorageAccountName`, `BlobStorage:SocialAssetContainerName`, and the existing SAS TTL settings. Managed identity uses User Delegation SAS and does not require `StorageAccountKey`; if the explicit Shared Key fallback is selected with `PreferManagedIdentity=false`, keep `StorageAccountKey` only in environment configuration or Key Vault and never log it.

Apply and independently verify these Azure controls before production sign-off:

- Keep match, sponsor, and page preview containers anonymously readable to preserve current direct public URLs.
- Keep originals/uploads and temporary administrative content private.
- Keep recovery private in a separate non-production account where practical, with operator-only access.
- Grant BackOffice Blob Data Contributor only on containers it writes and ServerAPI Blob Data Reader only on the match preview container it lists.
- Enable blob soft delete, container soft delete, and old-version retention for 30 days.
- Delete abandoned temporary and recovery artifacts after 7 days with lifecycle management.
- Prove restore by comparing SHA-256 before and after an authorized private-container restore.

Credential rotation is a separate administrator-owned change from destructive cleanup. Do not combine rotation, lifecycle deletion, or recovery-object cleanup in one irreversible deployment.

## Hangfire Activation

Checked-in BackOffice configuration keeps `FeatureManagement:EnableHangFire=false`. When enabled, startup requires the secret `ConnectionStrings:HangfireMongo` and non-secret `Hangfire:DatabaseName`; the provider targets the Cosmos DB Mongo API with a Cosmos-specific storage configuration. Set the secret through Key Vault (`ConnectionStrings--HangfireMongo`) or an environment variable (`ConnectionStrings__HangfireMongo`), never source or appsettings. `Hangfire:TestMode` defaults to true, removes this application's known recurring schedules and registers only the harmless storage test recurring job; it does not delete already-enqueued jobs or block explicit application actions from enqueuing more. Use a fresh, isolated test database and keep reservations disabled in test mode. Deployment automation does not provision the database or implicitly authorize production activation. Before setting test mode false, prove Cosmos Mongo API compatibility, cost/RU behavior, restart durability, retries/idempotency and operational alerts. Preserve existing recurring IDs and `YouTubeSyncCron`.

Before production activation, operators must verify admin-only `/hangfire` access, review retries and idempotency for each recurring job, prove continuity across restart, measure Cosmos RU use, and demonstrate exported structured job telemetry with agreed thresholds and alerts. Source-level logging and local tests do not satisfy those deployment gates. Record evidence through `operations/phase5-activation-and-recovery.md`.

## Operational Unknowns

The repository does not prove deployed Azure settings, custom-domain bindings, TLS certificates, active flags, Blob access levels, or externally created Mongo indexes. Deployment runbooks must inventory these before execution. The [release evidence checklist](operations/phase5-activation-and-recovery.md#release-evidence-checklist-2026-10-01) is BLOCKED until independent artifacts and approvals exist; completing docs/CI authoring is not production approval.