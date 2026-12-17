# Feedback and Booking report AI triage

**Status:** Source implementation is complete; production activation remains disabled pending the operator gates below. This handoff records implemented behavior and the remaining unverified deployment work.

## Verified implementation

- `FeedbackTriagePrivacyFilter` locally removes recognizable email, phone, IP, URL, address, identity-label, credential and token patterns; it holds structured/encoded, oversized, empty and insufficient inputs. This is heuristic redaction, not anonymization.
- The typed `feedback.triage/classify-feedback` prompt stage validates a closed category/confidence response. Non-mock composition routes this workflow to a separate configured Foundry gateway; it never falls back to the existing Chat deployment. Mock mode rejects enabling the feature and never registers real external work.
- BackOffice registers the hourly `feedback-report-ai-triage` Hangfire job, persistent keyset cursors with per-source activation cutoffs, deterministic triage records, lease claims, bounded retry/backoff, and a rolling 24-hour exact-match HMAC recurrence group. Feedback triage records have TTL expiry aligned to feedback expiry. Group digest/issue receipts have no TTL and require an approved retention policy.
- High-confidence code issues and qualifying repeated temporary errors use a fixed, content-free issue body. The configured GitHub client is scoped to the configured repository, validates returned issue URLs, disables redirects and resilience replay, and persists the attempt marker before POST. Unknown outcomes are searched and are not blindly retried.
- Admin feedback and Booking report endpoints add nullable triage summaries; the existing feedback detail and Booking report list display state/category and confirmed issue links. Public APIs, feedback status/revision/unread behavior and Booking moderation are unchanged.
- There is no in-product manual attach/retry control for unresolved GitHub outcomes. They remain visible as `Unknown`/`CreateAttemptStarted`; operators must investigate externally. Live Foundry/GitHub integration, privacy approval, production Mongo index state and real external writes remain unverified.

The approved recurrence threshold is three distinct source records at confidence
at least 0.85 within 24 hours. Defaults also cap issue creation to 10 per rolling
24 hours and work to 100 records per source/job run. Configuration can change
the confidence, recurrence and batch limits within validated bounds.

## Outcome

Once an hour BackOffice should assess newly submitted Workshop feedback and Shooter Booking reports with a dedicated Foundry deployment, automatically open a GitHub issue for a sufficiently clear code-related problem or a recurring temporary error, and show the result and issue link to authorized administrators. General feedback, requests, isolated temporary errors, moderation reports, and uncertain cases remain visible for human handling.

The user owns the target repository and will supply a token created by a repository administrator. They report there is no historical data and will configure a sibling Foundry deployment using Decision-1.1, deployment version 1. Only records created at or after a persisted activation cutoff are included; historical backfill is not automatic. The repository and provider are operator-configured. Classification does not change feedback status or moderate Booking content. Feedback and reports are untrusted, potentially sensitive text: local filtering reduces disclosure risk but does not guarantee anonymization or replace privacy and provider-policy approval.

## Current Evidence

- ServerAPI's `MorWalPizVideo.ServerAPI/Controllers/FeedbackController.cs` receives feedback; `MorWalPizVideo.Domain/Feedback/FeedbackService.cs` accepts only Workshop, bounds description to 4,000 characters, strips URL query/fragment, creates an expiry at 90 days, and records optional reporter identity. BackOffice's `MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs` serves permission-protected, no-store list/detail and revision-checked status actions. Public status contracts are separate.
- `MorWalPizVideo.ServerAPI/Controllers/Travel/TravelController.cs` and `MorWalPizVideo.Domain/Travel/TravelService.cs` accept authenticated, confirmed-account reports with a reason up to 1,000 characters. `MorWalPizVideo.Models/Models/Travel/TravelModels.cs` ties each to a content target and a moderation status: these are **content moderation reports**, not necessarily software bug reports. BackOffice's `MorWalPizVideo.BackOffice/Controllers/TravelReportsController.cs` reads Mongo directly and handles moderation; it replaces the full report on moderation. AI must not hide, dismiss, restore, or otherwise decide moderation.
- `MorWalPizVideo.BackOffice/Services/Ai/AiWorkflowService.cs` resolves registered prompt revisions, uses `IAiModelGateway`, validates responses, and stores metadata-only execution records. `Program.cs` routes triage only to the independently configured sibling `AzureOpenAIChatCompletionService`; existing Chat stages retain their original gateway. The user identifies the sibling as Decision-1.1 version 1; connector, endpoint, authentication and structured-output compatibility remain unverified.
- `MorWalPizVideo.BackOffice/Services/DiagnosticsProblemStore.cs` has `DiagnosticsRedactor` for certain credential-bearing diagnostic patterns. It is not a general personal-data detector and does not establish that arbitrary feedback is safe for external disclosure.
- `Program.cs` registers Hangfire only when `EnableHangFire` is enabled; `Configuration/HangfireConfiguration.cs` requires a dedicated Cosmos DB Mongo API connection/database. `Hangfire:TestMode` defaults to true and suppresses these recurring jobs until explicitly disabled. Existing index startup is non-blocking, so correctness must not assume the manifest has successfully applied.
- `frontend/back-office-spa/src/routes/feedback/detail/Component.tsx` shows individual feedback. `frontend/back-office-spa/src/routes/travelReports/index.tsx` shows the Booking report table through the existing typed shared `getTravelReportPage` service. The reported content has no established report-detail route in the inspected SPA.
- `docs/features/global-feedback.md`, `docs/architecture/shooter-travel.md`, and `docs/architecture/adr/ADR-020-backoffice-ai-prompt-orchestration.md` record retention, moderation, and AI privacy boundaries. None establishes permission to publish report text to GitHub.

## Remaining activation blockers

1. The repository owner must approve target visibility and the fixed issue
   metadata/admin-link exposure. Use a fine-grained token limited to Issues
   read/write on the configured repository.
2. The data owner must approve forwarding locally filtered text to Foundry,
   including residual sensitive-data risk, provider retention, source expiry,
   and retention of repeat-group digests/issue receipts.
3. Verify the sibling Decision-1.1 endpoint, authentication, connector,
   deployment name, structured response, timeout, and rate limits with
   synthetic content. No live provider call has been performed.
4. Bootstrap the triage prompt baseline, audit/apply the triage Mongo indexes,
   and test the token plus issue creation/reconciliation in a private
   non-production GitHub repository.
5. Unknown GitHub outcomes have no in-product attach/retry control. Operators
   must investigate these externally; code deliberately does not retry an
   uncertain POST.

## Design and operational behavior

The following captures the accepted design. The verified implementation above
is authoritative where this design describes stronger future controls; known
gaps and deployment gates are listed explicitly below.

### Flow and policy

1. A separately enabled Hangfire recurring job runs hourly, with bounded work per run. It discovers eligible, unexpired feedback and Booking reports from the shared Mongo store, and records one durable triage item per source kind and source ID. It picks up retryable work separately from discovery.
2. With the source still present and eligible, locally filter the user description or report reason **before any provider call** as specified below. Send only the filtered text and source kind to the dedicated AI workflow; never send account IDs, reporter names, target content, target IDs, page URLs, user agents, contact details, cookies, or credentials. No use of private repository source, arbitrary tools, URLs, or external retrieval is authorized.
3. Use a closed, typed classification: `CodeIssue`, `GeneralFeedbackOrRequest`, `TemporaryError`, `ContentModeration`, or `NeedsHumanReview`. A structured model response supplies the category and a numeric confidence in the closed interval 0–1; application validation rejects missing, unknown, non-finite, or out-of-range values. A `CodeIssue` with confidence at least 0.85 is eligible for issue creation. A `TemporaryError` meeting that threshold is eligible only after the recurrence rule below is met. Other classifications remain visible without an issue. Confidence is a model assertion, not a calibrated probability; the threshold and a representative human-reviewed evaluation are production gates, not guarantees of correctness. Provider/format failures remain retryable and visibly failed; they are not classified as general feedback.
4. The application, not the model, decides whether to call GitHub. It builds a fixed, bounded issue title and body from source kind, opaque source ID, controlled classification, and a deterministic operation marker. If an operator-configured HTTPS BackOffice origin is approved, include an admin link to the feedback detail or Booking report list; the link requires existing BackOffice permissions. Do not copy model-generated text or user input into an issue. Never publish reporter or target identity, descriptions, prompts, model output, or other private information. The fixed template must still be understandable to an authorized administrator following the link. Repository visibility and access must be approved.
5. Show triage category, processing/error state, and issue number/link on feedback detail and the Booking report table, alongside existing review/status information. For repeated errors, every contributing and subsequently matched report points to the same issue. Only authorized BackOffice users see it; public feedback and Booking APIs must not expose it. The model never changes the existing human-owned status, revision, or moderation.

### Local privacy filtering

- Implement a deterministic, bounded local filter that never calls an external model or provider. Before classification, replace recognizable email addresses, phone numbers, IP addresses, URLs and query strings, postal-address patterns, account/identity labels, credential assignments, bearer/basic authorization, cookies, connection strings, recognizable API keys and token formats with generic placeholders. Use conservative matching and support common international formats; do not derive identity from the source record. No reporter or target fields are added to the payload.
- Reuse or extract proven credential-pattern logic from `DiagnosticsRedactor` where appropriate, but extend and test it for free-text use rather than treating its existing diagnostic substitutions as a privacy guarantee. Do not log, persist, or cache original or filtered text as triage artifacts. Original text remains in the existing source collection under its existing policy.
- Block provider submission and mark `NeedsHumanReview` with a safe reason code if the filter fails, input exceeds a safe bound, a supported detector still detects sensitive content after filtering, the remaining useful text is empty/too short, or suspicious structured dumps/credentials cannot be safely transformed. Avoid retrying unchanged blocked content indefinitely; display the privacy hold to authorized administrators without exposing text in logs.
- Names, addresses, health information, unusual identifiers, obfuscated secrets and context-dependent personal details cannot be reliably detected by deterministic patterns. A successful filter is **not proof** that no sensitive data remains. Production still requires the data owner's approval of the provider, data handling, retention and residual risk. Model instructions are not a privacy control. GitHub issues continue to contain neither source text nor model-generated text.

### Repeated temporary errors

- The user confirmed the proposed threshold: three **distinct source records** classified as `TemporaryError` with confidence at least 0.85 within a rolling 24-hour window trigger one GitHub issue. These are reports, not verified independent users or independent failures; retries of the same source ID count once. Maintain the existing per-day creation cap.
- Group conservatively using source kind plus a keyed HMAC-SHA-256 of locally filtered text after invariant case and whitespace normalization. Use exact normalized matches only; never use fuzzy or LLM-invented similarity, reporter identity, target ID, raw text, or query-bearing URLs. An input reduced to placeholders or without meaningful remaining text is ungroupable and requires human review. Similar but non-identical errors deliberately stay separate; placeholder normalization can also merge different reports, so this is not proof of a shared root cause.
- Persist only the keyed digest, distinct source IDs and timestamps needed for the rolling window, group state, marker and confirmed issue reference. Protect the HMAC key in Key Vault, never log it, and treat digests as sensitive derived data, not anonymous data. Evaluate on each newly classified record and on subsequent hourly passes so out-of-order processing cannot miss the rolling-window threshold. Use an atomic group claim and the same pre-send/unknown-outcome protocol as individual issues; group and source links are updated idempotently and reconciled after crashes.
- Once a group has a confirmed issue, link later exact matches to it instead of creating another, even if the issue was closed; do not automatically reopen it. Each source link respects its own retention/deletion. Retain the compact group receipt, digest and issue reference for deduplication under an explicitly approved retention policy; do not retain raw or filtered text. Never create a new issue merely because a source link or rolling-window count expired. For key rotation, pause recurrence processing on every instance, retain the previous key in a protected versioned key ring, and resume only once every worker uses the same active key and all retained prior keys for lookups. Search every retained version before creating a group; an existing match remains anchored to its original digest and receipt. Preserve older keys while any of their group receipts remain. If keys or consistent configuration are unavailable, fail closed for new automatic recurrence issues until an operator reconciles affected groups. Document and test this limitation.

### Durable state and external effects

- Use a separate BackOffice-owned Mongo triage collection, not embedded fields: the existing full-replacement Booking moderation path must not erase triage updates, and background processing must not increment feedback's user-visible revision/unread state. Choose a deterministic Mongo `_id` derived from source kind and source ID; the built-in unique `_id` index provides one record per source without relying on asynchronous index startup. Add verified discovery/work indexes to the source-owned index manifest.
- Persist source kind/ID, creation time, workflow version, state, category/confidence when valid, execution ID, attempt count, safe error code, due time, lease owner/expiry, a fencing version, immutable operation marker, and confirmed repository/issue number. Repeated-error groups additionally retain only the protected digest and bounded correlation metadata described above. Do not persist raw input, filtered text, output, token, or provider response text. Feedback triage expires no later than its source expiry; do not send expired/deleted feedback. Keep compact Booking triage records while their source exists so an unchanged long-lived report cannot be rediscovered and duplicated; document deletion and backup retention policy.
- Select records using stable creation-time plus ID keyset pagination and a persisted activation cutoff. Persist a scan cursor, wrap after reaching the end, and inspect bounded pages each hour; wraparound catches delayed/out-of-order inserts. Use a distinct due-work queue so failed or leased records are retried without starving discovery. Enforce bounded batch size, per-attempt timeout, retry/backoff, rate and daily issue limits; exhaustion becomes a visible operator-action state. Verify appropriate indexes and queue lag before enabling.
- Use atomic compare-and-set claims with expiring leases and fencing checks to prevent two workers from concurrently advancing the same item. Persist `CreateAttemptStarted` **before** the GitHub request; recheck source presence/eligibility and the fencing token immediately before this transition. A lease does not prove a remote request stopped. If the process crashes, times out, is cancelled, loses its lease, or cannot durably save the GitHub response after an attempt starts, mark/leave the outcome `Unknown`; never automatically repeat that POST, including after a lease expires or a Hangfire retry.
- The GitHub adapter reconciles unknown attempts by enumerating the configured repository's issues, including closed issues, using its fixed operation marker and checking the expected automation identity. Treat list/search failures, incomplete pagination, absent results, or multiple matches as ambiguous, not proof that no issue exists. A unique verified match records its issue number and resolves the state. If no unique match can be established, require an authorized operator to investigate and explicitly attach a verified matching issue or authorize a fresh attempt after verifying that the previous request cannot still succeed. Audit that action. Automatic recovery must not assume GitHub provides an idempotency key or exactly-once creation.
- Limit reconciliation actions to the existing `feedback.manage` or `travelreports.manage` permission for the relevant source; require cookie antiforgery and expected triage-state/version checks. Verify any attached issue belongs to the configured repository and matches the marker/identity; never accept an arbitrary URL. Display the unresolved state and a clear instruction to managers; view-only users see status without mutation controls. Design the action so an explicit operator decision, not a failed lookup, authorizes a subsequent attempt.
- Feedback can be deleted or expire while an external request is in flight. A final source check narrows but cannot eliminate this race across Mongo and GitHub. An already-created issue cannot be recalled by deleting feedback; this residual limitation and the deletion/retention procedure require privacy approval. Keep the issue template content-free to minimize that impact.

### AI and GitHub integration

- Extend the existing orchestration with a registered triage workflow, baseline prompt, typed input/output, schema/evaluation validation, deterministic fake, and metadata-only telemetry. Treat submitted text as data rather than instructions. Use the existing workflow stage machinery; keep the new feature disabled unless orchestration is available and the triage baseline has been bootstrapped. Do not silently use `LegacyAiWorkflowService` or the existing Chat deployment for triage. Preserve existing Chat workflows and their model binding.
- Route this workflow explicitly to a dedicated named/keyed model gateway configured with its own deployment and endpoint/key, leaving the current Chat gateway unchanged. Extend prompt evaluation to select the same gateway for this stage. Validate the exact Foundry endpoint, authentication, deployment name, connector, response schema support, timeout, and rate limits with the provider before enabling. If the deployment cannot support the chosen structured-output contract, leave the feature disabled until a separately reviewed compatible adapter is implemented; do not fall back silently.
- Use a dedicated factory-managed GitHub HTTP client, fixed HTTPS `api.github.com` host, configured owner/repository, API version and User-Agent, and a GitHub fine-grained token limited to that one repository's Issues read/write permission, plus repository metadata read if required by GitHub. The user will provide a token from a repository administrator; administrator ownership does not require the token itself to have administrative permissions. Confirm the effective token permissions with a non-production repository. Do not put bearer tokens in URLs or logs; do not follow redirects with credentials to another host.
- `ServiceDefaults/Extensions.cs` adds a standard resilience handler to HTTP clients. Explicitly ensure GitHub issue-creation POSTs have **no automatic HTTP retry, hedging, or redirect replay**; safe GET reconciliation may use bounded retry. This is separate from Hangfire retries and is essential to the unknown-outcome rule.

## Impacted Projects

- **BackOffice:** local privacy filter, job, repeat-error grouping, options, workflow integration, GitHub adapter, admin projections/recovery, dependency injection, feature gating, operational visibility.
- **Models and Domain:** durable triage and repeat-group records and Mongo/mock repositories plus bounded source discovery; no public entity or moderation mutation.
- **MorWalPiz.Contracts:** additive admin feedback triage projection and a typed Booking admin projection/reconciliation contract; public contracts remain unchanged.
- **BackOffice.Tests:** deterministic AI/GitHub, source-discovery, persistence, authorization, idempotency and recovery tests.
- **BackOffice SPA and shared models/services:** additive UI, types, authenticated API transport and tests. Existing Booking direct fetch should be replaced only in the touched route with its existing shared service.
- **ServerAPI and Booking/Workshop clients:** verify-only for unchanged intake/public responses and shared Mongo compatibility. **ServiceDefaults:** verify inherited resilience configuration; change only if the dedicated client cannot locally suppress unsafe retry.
- **Deployment:** BackOffice Key Vault, Foundry deployment, GitHub repository/token, durable Hangfire and Mongo index rollout. No AppHost topology change required.

## Implementation file map

- **BackOffice:** `Program.cs`; `Services/FeedbackTriageJob.cs`,
  `Services/FeedbackTriageStore.cs`; `Services/Ai/FeedbackTriagePrivacyFilter.cs`,
  `AiWorkflowService.cs`, `AiModelGateway.cs`, `AiPromptCatalog.cs`, and
  `AiPromptOperationsService.cs`; `Controllers/FeedbackController.cs` and
  `TravelReportsController.cs`; `Services/MongoIndexOperationsService.cs`.
- **Models/contracts:** `MorWalPizVideo.Models/Models/FeedbackTriage.cs`,
  `Models/Constraints/DbCollections.cs`,
  `MorWalPiz.Contracts/Contracts/FeedbackContracts.cs`, and
  `Contracts/Travel/TravelContracts.cs`. No Domain repository or public intake
  contract changes were needed.
- **Tests:** `FeedbackTriagePrivacyFilterTests.cs`,
  `FeedbackTriageWorkflowTests.cs`, `FeedbackTriageGitHubClientTests.cs`, and
  the triage manifest assertions in `MongoIndexOperationsTests.cs`.
- **BackOffice SPA/shared frontend:** models in `feedback.ts`, `travel.ts`, and
  `index.ts`; triage shape validation in `travelReportsService.ts`; feedback
  detail and Booking report list views, plus focused component/service tests.
- **Architecture/handoff:** Global Feedback, Shooter Travel, Infrastructure,
  Security, Admin Dashboard, Mongo operations, ADR-020, new ADR-033, and this
  handoff.
- No generated migration or lockfile change. The new Mongo indexes are in the
  executable manifest; the historical phase-4 sample JSON was not altered.

## Impact Matrix

| Area | Decision |
|---|---|
| Backend/API | BackOffice owns job, triage state, external write and protected admin projection; public intake stays unchanged. |
| Frontend/UI | Refine existing admin feedback detail and Booking report list, not redesign. Use existing React Bootstrap conventions; no shared layout component is needed. |
| Database/Data | Add separate triage/group state, lease claims, pre-POST conditional state transition and index manifest. Feedback triage records expire with feedback; derived group digest/issue receipt retention requires explicit approval. |
| Contracts/Models | Add nullable admin-only triage projections; preserve existing enums and public DTOs. Treat absent triage as `Not processed`. |
| Authentication/Authorization | Existing `feedback.view/manage` and `travelreports.view/manage` permissions continue to protect admin projections. No triage recovery mutation endpoint exists. External identity is a scoped GitHub token. |
| Validation | Local filtering and privacy holds precede provider use; strict model category/confidence, exact recurrence matching and known repository issue identity; untrusted input is never instructions. |
| Cache | Existing admin endpoints are no-store; no output-cache tags or cross-API invalidation are required. |
| Configuration/Secrets | Separate opt-in feature, validated dedicated Foundry and GitHub settings; fail closed without secrets or approvals. |
| Logging/Telemetry | Warning logs use safe record identifiers/error codes and omit report/model text and provider bodies. Queue-age/attempt metrics and alerting are not implemented. |
| Background Jobs | Hourly Hangfire job, dedicated Mongo storage, Mongo cursors and state/lease claims. Multi-instance fault-injection and Cosmos RU verification remain outstanding. |
| Deployment/Operations | Index, prompt bootstrap, provider compatibility, privacy and token approval precede activation. No live integration/deployment is implied by this plan. |
| Backward Compatibility | Disabled by default; nullable additions and a separate collection preserve old source records and public responses. Old BackOffice versions will not display triage. |

## Configuration and Key Vault

The following are proposed configuration keys, not existing configuration. With the standard Azure Key Vault configuration provider, hierarchical `:` becomes `--` in Key Vault secret names. Operators may place non-secret values in protected environment configuration instead of Key Vault. Never commit values.

| Configuration key | Key Vault name | Purpose |
|---|---|---|
| `FeedbackTriage:Enabled` | `FeedbackTriage--Enabled` | Explicit opt-in; default false. Requires Hangfire and AI orchestration enabled. |
| `FeedbackTriage:ActivationCutoffUtc` | `FeedbackTriage--ActivationCutoffUtc` | Required UTC starting point, persisted independently for Feedback and TravelReport on first job run; subsequent configured changes do not move existing cursors. |
| `FeedbackTriage:Foundry:Endpoint` | `FeedbackTriage--Foundry--Endpoint` | HTTPS endpoint compatible with the selected connector. |
| `FeedbackTriage:Foundry:DeploymentName` | `FeedbackTriage--Foundry--DeploymentName` | Actual sibling deployment name for Decision-1.1 version 1; the deployment name is operator-defined and need not equal the model name. |
| `FeedbackTriage:Foundry:ApiKey` | `FeedbackTriage--Foundry--ApiKey` | Required for the current Azure OpenAI connector; verify the sibling deployment supports this authentication method before activation. |
| `FeedbackTriage:GitHub:Owner` | `FeedbackTriage--GitHub--Owner` | Exact repository owner. |
| `FeedbackTriage:GitHub:Repository` | `FeedbackTriage--GitHub--Repository` | Exact repository name; no user-controlled repository selection. |
| `FeedbackTriage:GitHub:Token` | `FeedbackTriage--GitHub--Token` | User-provided fine-grained token, Issues read/write only for that repository. |
| `FeedbackTriage:Recurrence:HmacKey` | `FeedbackTriage--Recurrence--HmacKey` | Operator-generated high-entropy secret, dedicated to keyed repeat-error fingerprints; protect and rotate with the documented continuity process. |
| `FeedbackTriage:AdminOrigin` | `FeedbackTriage--AdminOrigin` | Required approved HTTPS BackOffice SPA origin without credentials, path, query, or fragment; used for links in issue bodies. |

`FeatureManagement:EnableHangFire`, `ConnectionStrings:HangfireMongo`,
`Hangfire:DatabaseName`,
`FeatureManagement:EnableAiOrchestration`, and existing Key Vault identity/provider
configuration remain prerequisites. `ActivationCutoffUtc` must parse as a UTC
timestamp, for example `2026-12-07T00:00:00Z`; use the intended approved start
time rather than a local timestamp. `FeedbackTriage:Enabled` defaults to false.
The optional bounded values are `BatchSize` (default 100, range 1–250),
`IssueLimitPerDay` (default 10, range 1–100),
`ConfidenceThresholdPercent` (default 85, range 50–100),
`RecurrenceCount` (default 3, range 2–20), and
`RecurrenceWindowHours` (default 24, range 1–168).

`Recurrence:HmacKey` is consumed as its literal UTF-8 bytes, not base64-decoded,
and must contain at least 32 bytes. Keep it stable while group receipts are
retained. There is no multi-version key ring; rotation can split groups and
must be coordinated while triage is paused. Confirm the actual Foundry
resource/API credential type and GitHub permissions before provisioning; do
not assume an Azure OpenAI API key works with this deployment. Credential
rotation and revocation must be operationally documented.

Do not include secret values in this handoff. No historical source records are
backfilled; the first persisted cursor cutoff is the configured activation
timestamp. Existing cursors survive restarts, feature toggles and configured
cutoff changes.

## Reuse Opportunities

Reuse or extract applicable `DiagnosticsRedactor` credential patterns with expanded tests, without representing it as comprehensive PII filtering. Reuse `IAiPromptCatalog`, workflow execution records, prompt lifecycle/evaluation and deterministic gateway; existing Hangfire Mongo storage and jobs; `TimeProvider` and Mongo/mock patterns; feedback and travel permissions; admin HTTP transport and shared Travel report service; Mongo manifest/audit; React Bootstrap alerts and tables. Do not add a generic agent framework, give the LLM tools, or duplicate the shared API client.

## Risks

| Rank | Risk and affected surface | Mitigation and verification signal |
|---|---|---|
| High | Local filtering misses sensitive free text sent to Foundry; GitHub may be public. | Local redaction and privacy holds, data-owner/privacy approval, provider terms and retention review, no user/model text in issues; adversarial synthetic tests and explicit residual-risk acceptance. No detector guarantees anonymity. |
| High | Unknown GitHub POST outcome, HTTP/Hangfire retry, or multi-instance overlap creates duplicates. | Pre-send durable marker, no POST retry, state/lease claims and conservative marker reconciliation. Fault-injection and multi-instance Mongo tests remain outstanding. |
| High | Model misclassifies moderation or prompt-injected content as code. | Closed schema, no tools, threshold and representative human-reviewed dataset, per-day cap, no status/moderation mutation; compare false-positive cases before activation. |
| High | Foundry model/connector or structured output unsupported. | Dedicated deployment spike and real controlled structured-response proof; no fallback to another model. |
| High | Repeated-error grouping merges unrelated reports, loses receipt on key rotation, or creates duplicate issues. | Exact normalized filtered-text HMAC, minimum meaningful input, threshold and conditional group claim. Placeholder normalization can merge distinct reports; key rotation has no key ring and requires a paused operational procedure. |
| Medium | Feedback deletion/expiry races an external write and issue persists after source removal. | Recheck before send, content-free issue, explicit deletion policy and privacy acceptance; exercise deletion at each processing stage. |
| Medium | Jobs stall, miss late inserts, or use missing indexes. | Cursor wrap, due-work query and source-owned indexes; audit actual indexes before activation. Queue-lag telemetry and delayed-insert/backlog integration tests are not implemented. |
| Medium | Existing Booking full replacement loses fields or admin actions race automation. | Separate triage collection; no automated moderation/status changes; exercise concurrent moderation and triage. |
| Medium | Untrusted issue URL or excess GitHub permissions. | Fixed repo/host, server-generated URL and narrow token; authorization and hostile URL/redirect tests. |
| Low | Additional UI data diverges between old and new clients. | Optional admin fields and no public contract changes; old/new compatibility checks. |

## Technical Debt

- The Booking report route now uses the existing shared service and preserves numeric enum validation.
- Booking moderation uses full replacement and its existing non-transactional target/report update boundary is documented as incomplete. Separate triage storage avoids expanding that debt; broader moderation repair is out of scope.
- The general AI orchestration still has its existing Chat gateway and legacy fallback. Triage uses a separate routed deployment without migrating unrelated AI features.
- The post-deploy index endpoint is non-blocking to deployment; audit/apply correctness-critical indexes before enabling. The feature does not currently enforce index readiness at runtime. See [ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md).

## Remaining rollout sequence

1. Approve the privacy, repository-visibility and derived-data retention boundaries.
2. Provision Key Vault values, enable Hangfire and AI orchestration, bootstrap
   the triage prompt baseline, and audit/apply the triage indexes.
3. Use synthetic input with the sibling Foundry deployment and a private
   non-production GitHub repository. Verify model schema, issue body privacy,
   recurrence and unknown-outcome reconciliation.
4. Enable the feature with an approved UTC cutoff and default caps. Review
   initial model classifications and generated issues before increasing limits.

No automatic source moderation, status updates, issue closing/synchronization,
historical backfill, model access to source code, or broader admin redesign is
included. There is no in-product recovery action for ambiguous GitHub outcomes.

## Validation performed and remaining test gaps

- `dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore -m:1 -p:BuildInParallel=false` passed. It reports existing ImageSharp vulnerability advisories, package-pruning notices, and nullable warnings.
- `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "FullyQualifiedName~FeedbackTriage|FullyQualifiedName~MongoIndexOperationsTests|FullyQualifiedName~FeedbackEndpointTests"` passed: 54 passed, 0 failed.
- Focused privacy-filter, triage workflow-routing, Mongo-index manifest and
  GitHub configured-repository URL tests are included in that backend run.
- Shared models/services TypeScript builds; focused `travelReportsService`
  tests (5), feedback/Booking UI tests (3), and the BackOffice SPA production
  build passed.
- These checks do not prove actual Mongo atomicity/index state, Foundry
  compatibility, credential permissions, a live issue write, or visual
  screenshots at deployed breakpoints.

Remaining tests should cover real Mongo cursors/TTL/claims, recurrence boundaries
and concurrent attempts, plus fault injection around GitHub POST and response
persistence. External provider tests must use synthetic content only.

## Migration And Rollback

- Mongo is additive: deploy compatible readers first, audit/apply indexes, bootstrap the new prompt stage, set an approved cutoff, then enable the job. No old documents need rewriting. Pause on missing index/provider/credential evidence.
- Disabling the feature must prevent both new discovery and execution of already-enqueued/retried work; remove or disable the recurring registration and enforce the flag again inside every job invocation. Preserve triage records, cutoff, confirmed receipts and unknown outcomes for reconciliation. Re-enabling resumes the same cutoff, not a fresh one.
- Disabling does not delete or close GitHub issues, undo disclosure, cancel a request already in flight, or reverse human moderation. Reconcile all in-flight/unknown effects and use the documented privacy/deletion process. Retain group receipts and HMAC key access for the approved deduplication period; lost or rotated keys require reconciliation before repeat-error creation resumes. Roll back application versions only after confirming older readers tolerate additions; retain the collection and indexes.
- No SQLite, authentication, public API, or cache migration is required. Rotate/revoke the GitHub token independently if compromised; do not log it or store its value in the handoff.

## Open Questions

1. Is the target repository private or public, and does the owner approve the fixed content-free issue and admin-link disclosure for that visibility? Repository ownership is confirmed; visibility is not.
2. Does the applicable privacy notice and provider agreement permit forwarding **locally filtered** feedback and Booking report reasons to Foundry, with the remaining risk of undetected sensitive data? Who approves retention, deletion and derived group-receipt retention?
3. What exact Foundry endpoint, authentication and deployment name will be provisioned, and does the user's Decision-1.1 version 1 deployment support the required connector and structured response? Verify with synthetic data.
4. The user confirmed the three-distinct-report/24-hour recurrence threshold. The remaining operator decision is how long compact repeat-group digests and issue receipts may be retained.
