# Infrastructure

## Dependency Injection

Each host registers its own composition. Shared libraries expose interfaces and registration helpers only where a stable repeated pattern exists. Constructor injection is the default; static service location is transitional desktop debt.

Repository registration must keep Mongo and mock implementations aligned. Mock mode is permitted only in Development or Test.

## Configuration

Configuration sources include JSON, environment variables, user secrets, optional Key Vault, and runtime frontend environment injection.

Rules:

- Required production secrets fail startup when unavailable.
- Do not log connection strings, tokens, secret prefixes, or credential payloads.
- Key Vault failure must not silently downgrade a production host into insecure configuration.
- Environment-specific values remain outside source.

## Feature Flags

Development enables only:

- `EnableDev`
- `EnableSwagger`

Mocks and external fakes are selected through the explicit `MockScenario` profile rather than enabling every runtime feature flag. Fixture overrides use `IMockScenarioLifecycle.Select`; `Reset` restores the selected baseline and `Reinitialize` replaces the selected scenario without rebuilding a test host. Cache, output cache, Key Vault, Hangfire, and production integrations remain disabled locally unless a focused test requires them.

Feature flags currently include cache, output cache, mocks, Key Vault, Hangfire, CORS, development, and Swagger. The separate `FeedbackTriage:Enabled` option is an additional explicit opt-in and refuses mock mode. Consolidate flags where registration and middleware must move together.

## CORS And Hosts

### Local

Allow all development origins. Never carry this policy outside Development.

### Deployed

- ServerAPI allows `https://morwalpiz.com` without credentials for the current public frontend.
- BackOffice allows `https://morwalpiz-admin-spa.azurewebsites.net` with credentials.
- ShortLinks needs no browser CORS for redirects.
- `https://shorts.morwalpiz.com` is added to ServerAPI only if scripts hosted there call ServerAPI.

CORS does not replace host filtering. Configure actual Azure/custom hosts and trusted forwarded headers independently.

## Blob Storage

Separate containers by exposure:

- Public preview images (`ContainerName`): anonymous read remains enabled.
- Public sponsor and page previews (`SponsorContainerName` and `PageContainerName`): anonymous read remains enabled because current public DTOs compose direct preview URLs.
- Private digital originals and administrative uploads (`UploadContainerName`): no anonymous access.
- Private recovery copies (`RecoveryContainerName`): no anonymous access, restricted operator access, and a separate non-production account where practical.
- Social publishing media (`SocialAssetContainerName`): private access only; BackOffice uploads the asset and returns a short-lived read-only SAS URL to the authorized VideoImporter. With `BlobStorage:PreferManagedIdentity=true`, BackOffice uses `DefaultAzureCredential`, `GetUserDelegationKeyAsync`, and a blob-scoped read-only User Delegation SAS. `StorageAccountName`, `Endpoint`, the social asset container name, and the configured TTL are required; `StorageAccountKey` is not required in this path and is never logged.

ServerAPI issues short-lived, read-only SAS URLs after acquisition verification. Public DTOs never expose storage keys.

Operational controls:

- Prefer managed identity and least-privilege Blob roles over connection strings.
- Scope the BackOffice managed identity to `Storage Blob Data Contributor` on the storage account or the containers it writes, including `SocialAssetContainerName`, and grant `Storage Blob Delegator` at storage-account scope so it can call `GetUserDelegationKeyAsync`. The scope-protected Mongo collection migration/restore endpoints require Blob read/write access to `RecoveryContainerName`; grant that container role only when those routes are enabled. Otherwise do not grant the runtime identity recovery-container access.
- Scope ServerAPI Blob Data Reader to `ContainerName`, the only container it lists. Public sponsor/page previews remain anonymous compatibility reads and require no ServerAPI data role.
- Retain blob and container soft-deleted data and versions for 30 days.
- Delete temporary and recovery artifacts after 7 days through an approved lifecycle rule.
- Persist explicit content type plus SHA-256, size, and upload-time metadata; use the service ETag for recovery evidence and configure preview cache policy at the container/CDN boundary.
- Enforce social upload idempotency with the unique `(channelId, idempotencyKey)` Mongo index; normalize the key before lookup and persistence.
- Monitor capacity, latency, egress, authorization failures, and unusual downloads.
- Execute checksum-verified restores only through the private recovery container.
- Prefer managed identity with least-privilege Blob roles. A `StorageAccountName`/`StorageAccountKey` pair is retained only as an explicit Shared Key fallback when `PreferManagedIdentity=false`; it must come from environment configuration or Key Vault and must never be logged. When using Key Vault with managed identity, store no `StorageAccountKey` for the User Delegation SAS path; Key Vault needs connection strings/keys only if the fallback is deliberately selected.
- Follow `operations/phase5-activation-and-recovery.md` for restore, lifecycle, RBAC, and credential evidence.

## MongoDB

MongoDB is externally managed by the project owner. Source must own index definitions and idempotent initialization or an explicit operational manifest. See [MongoDB Operations](mongo-operations.md).

## Caching

Output cache accelerates explicitly opted-in public projections. The ServerAPI must
not apply a global base policy: account/session/CSRF/profile reads are explicitly
marked `NoStore`, and account-owned Workshop reads remain uncached unless an
endpoint opts in with `[OutputCache]`. Memory cache is process-local and must not
be treated as distributed coherence. Cache registration, middleware, tags, and
eviction contracts are deployed as one feature.

## Jobs

Hangfire belongs to BackOffice and remains disabled by default. In disabled mode no server, recurring registration, dashboard, storage health probe, or Hangfire Mongo client is activated. Enabling it requires `ConnectionStrings:HangfireMongo` and `Hangfire:DatabaseName`; the Cosmos Mongo API storage provider uses Cosmos-specific polling and migration settings. BackOffice does not provision the database or run external infrastructure setup. `Hangfire:TestMode` defaults to true: it removes the app's known recurring schedules, then registers only a log-only job every five minutes and uses one worker. This mode does not remove already-enqueued jobs or suppress ad-hoc jobs enqueued by application actions, so use a fresh, isolated test database and do not exercise background-work features. Reservation publication is blocked while test mode is on because retention is not scheduled. Set test mode false only after approving the full recurring workload. The `/hangfire` dashboard is available only while enabled and requires an authenticated `admin` role. Existing recurring IDs and `YouTubeSyncCron` remain unchanged in full mode. The public-account deletion reconciliation schedule is registered only when `PublicAccount:Deletion:Enabled` is true and uses the same durable Hangfire store; it also requires an HTTPS FreezerAnalysis erasure endpoint and protected service key. Cosmos compatibility, restart durability, safe retries/idempotency, RU consumption, and exported telemetry with approved thresholds are mandatory activation gates; see `operations/phase5-activation-and-recovery.md`.

### Feedback and Booking triage

The optional `feedback-report-ai-triage` recurring job runs hourly only when
`FeedbackTriage:Enabled`, Hangfire, and `FeatureManagement:EnableAiOrchestration`
are all enabled. Mock mode rejects this option because the job writes to an
external GitHub repository. The per-source Mongo cursor persists the initial
UTC activation cutoff; changing the configured cutoff after first run does not
backfill or move that cursor.

Required settings and their `FeedbackTriage--...` Key Vault names are listed in
the [triage handoff](../feature-handoffs/feedback-report-ai-github-handoff.md#configuration-and-key-vault).
In addition to the existing Hangfire Cosmos Mongo API and Key Vault prerequisites, operators
must bootstrap the registered AI prompt, audit/apply the triage Mongo indexes,
verify the actual Foundry endpoint/structured-output support, and test a
fine-grained repository token with synthetic content before activation. No
provider health check or live external integration is implied by host startup.

## Resilience And Telemetry

ServiceDefaults configures standard HTTP resilience and OpenTelemetry. Add host-specific readiness checks for MongoDB, Blob Storage, job storage, and critical dependencies. Liveness must not depend on optional external providers.

## Email Extension Point

No email sender currently exists. When needed, define a provider-neutral transactional sender with a verified `@morwalpiz.com` identity, typed options, named `HttpClient`, mock sender, delivery webhook validation, and health/telemetry. Configure SPF, DKIM, DMARC, bounces, complaints, and suppression handling operationally.