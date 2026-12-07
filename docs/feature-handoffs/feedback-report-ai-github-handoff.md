# Feedback and Booking report AI triage

**Status:** Proposed architecture for review; not implemented or validated against a live provider.

## Outcome

Once an hour BackOffice should assess newly submitted Workshop feedback and Shooter Booking reports with a dedicated Foundry deployment, automatically open a GitHub issue for a sufficiently clear code-related problem or a recurring temporary error, and show the result and issue link to authorized administrators. General feedback, requests, isolated temporary errors, moderation reports, and uncertain cases remain visible for human handling.

The user owns the target repository and will supply a token created by a repository administrator. They report there is no historical data and will configure a sibling Foundry deployment using Decision-1.1, deployment version 1. Only records created at or after a persisted activation cutoff are included; historical backfill is not automatic. The repository and provider are operator-configured. Classification does not change feedback status or moderate Booking content. Feedback and reports are untrusted, potentially sensitive text: local filtering reduces disclosure risk but does not guarantee anonymization or replace privacy and provider-policy approval.

## Current Evidence

- ServerAPI's `MorWalPizVideo.ServerAPI/Controllers/FeedbackController.cs` receives feedback; `MorWalPizVideo.Domain/Feedback/FeedbackService.cs` accepts only Workshop, bounds description to 4,000 characters, strips URL query/fragment, creates an expiry at 90 days, and records optional reporter identity. BackOffice's `MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs` serves permission-protected, no-store list/detail and revision-checked status actions. Public status contracts are separate.
- `MorWalPizVideo.ServerAPI/Controllers/Travel/TravelController.cs` and `MorWalPizVideo.Domain/Travel/TravelService.cs` accept authenticated, confirmed-account reports with a reason up to 1,000 characters. `MorWalPizVideo.Models/Models/Travel/TravelModels.cs` ties each to a content target and a moderation status: these are **content moderation reports**, not necessarily software bug reports. BackOffice's `MorWalPizVideo.BackOffice/Controllers/TravelReportsController.cs` reads Mongo directly and handles moderation; it replaces the full report on moderation. AI must not hide, dismiss, restore, or otherwise decide moderation.
- `MorWalPizVideo.BackOffice/Services/Ai/AiWorkflowService.cs` resolves registered prompt revisions, uses `IAiModelGateway`, validates responses, and stores metadata-only execution records. `AiPromptCatalog.cs` has a closed stage/schema registry and bootstrap baselines; `AiPromptOperationsService.cs` evaluates registered schemas. `LegacyAiWorkflowService.cs` is selected outside mock mode when AI orchestration is disabled. `Program.cs` currently wires a single `AzureOpenAIChatCompletionService` from `AzureConfig:OpenAi`; a second deployment is not selected by workflow. The user identifies the sibling as Decision-1.1 version 1; whether it supports this connector, chat endpoint, and structured output is unverified.
- `MorWalPizVideo.BackOffice/Services/DiagnosticsProblemStore.cs` has `DiagnosticsRedactor` for certain credential-bearing diagnostic patterns. It is not a general personal-data detector and does not establish that arbitrary feedback is safe for external disclosure.
- `Program.cs` registers the Hangfire server and recurring jobs only when `EnableHangFire` is enabled; `Configuration/HangfireConfiguration.cs` requires durable SQL storage. The checked-in `appsettings.json` enables Hangfire; effective deployed settings are unknown. Existing index startup is non-blocking, so correctness must not assume the manifest has successfully applied.
- `frontend/back-office-spa/src/routes/feedback/detail/Component.tsx` shows individual feedback. `frontend/back-office-spa/src/routes/travelReports/index.tsx` shows a Booking report table using direct fetch; shared typed `frontend/fe-packages/services/src/travelReportsService.ts` already exists and validates numeric enum values. The reported content has no established report-detail route in the inspected SPA.
- `docs/features/global-feedback.md`, `docs/architecture/shooter-travel.md`, and `docs/architecture/adr/ADR-020-backoffice-ai-prompt-orchestration.md` record retention, moderation, and AI privacy boundaries. None establishes permission to publish report text to GitHub.

## Proposed Design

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

- Proposed default: three **distinct source records** classified as `TemporaryError` with confidence at least 0.85 within a rolling 24-hour window trigger one GitHub issue. These are reports, not verified independent users or independent failures; retries of the same source ID count once. Maintain the existing per-day creation cap. The operator must explicitly approve these defaults before activation.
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

## Impacted Files

### Modify

- `MorWalPizVideo.BackOffice/Program.cs` — gated registrations, named gateway/client, recurring job and options.
- `MorWalPizVideo.BackOffice/Services/Ai/AiWorkflowService.cs`, `AiModelGateway.cs`, `AiPromptCatalog.cs`, `AiPromptOperationsService.cs` — registered stage, per-workflow model selection, structured validation, evaluation and deterministic fake.
- `MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs`, `TravelReportsController.cs` — permission-preserving batched admin projections and protected reconciliation actions. Preserve moderation's existing behavior; do not embed triage fields in `TravelReport`.
- `MorWalPizVideo.Domain/Interfaces/IRepository.cs`, `Repository.cs`, `MockRepository.cs`, and `MorWalPizVideo.Domain/Feedback/FeedbackService.cs` — focused feedback discovery if needed, aligned Mongo/mock behavior. Implement Booking discovery in the appropriate Domain Travel repository surface rather than coupling APIs.
- `MorWalPizVideo.Models/Constraints/DbCollections.cs` and `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs` — collection name and reviewed index manifest; verify actual collection-constant file name before editing if source differs.
- `MorWalPiz.Contracts/Contracts/FeedbackContracts.cs` and the existing Travel contract directory — additive admin DTOs and recovery request/response.
- `frontend/fe-packages/models/src/feedback.ts`, `travel.ts`, `frontend/fe-packages/services/src/feedbackService.ts`, `travelReportsService.ts` — typed optional projections and admin-only recovery calls.
- `frontend/back-office-spa/src/routes/feedback/detail/Component.tsx`, `frontend/back-office-spa/src/routes/travelReports/index.tsx` — accessible category, processing and issue-link states; retain existing navigation and permissions.
- Existing focused tests in `MorWalPizVideo.BackOffice.Tests/Features/FeedbackEndpointTests.cs`, `AiOrchestrationTests.cs`, and relevant shared-service/SPA tests — additive regression coverage.

### Add

- A focused BackOffice privacy filter, triage job/orchestrator, GitHub client, configuration and source-specific administrative reconciliation surface in existing service/controller directories.
- Typed triage and recurring-error group records and Domain-owned Mongo/mock repositories with atomic claims, state transitions and due-work/discovery queries; focused BackOffice tests for filtering, grouping, concurrency and external-write recovery.
- Booking route component tests and focused triage/GitHub transport tests alongside the owning packages. Add only the files needed by the chosen existing conventions.

### Generated/Migration

No generated schema migration. Add source-owned Mongo index definitions and update `docs/architecture/operations/mongo-index-manifest.phase4.json` if it mirrors the manifest; audit actual indexes before relying on them. Additive records need no historical data backfill.

### Documentation

Update `docs/features/global-feedback.md`, `docs/architecture/shooter-travel.md`, `docs/architecture/infrastructure.md`, `docs/architecture/security.md`, and `docs/architecture/admin-dashboard.md` with actual implementation and retention/operations. Add or amend an AI/integration ADR for the new provider boundary and controlled GitHub write; update ADR-020 where its stage/model assumptions change. Document Key Vault parameter names, activation and recovery without secret values. Update this handoff with real changes and validation.

### Verify Only

`MorWalPizVideo.ServerAPI/Controllers/FeedbackController.cs`, `MorWalPizVideo.ServerAPI/Controllers/Travel/TravelController.cs`, `MorWalPizVideo.Domain/Travel/TravelService.cs`, `MorWalPizVideo.Models/Models/Feedback.cs`, `MorWalPizVideo.Models/Models/Travel/TravelModels.cs`, `MorWalPizVideo.ServiceDefaults/Extensions.cs`, `frontend/back-office-spa/src/authorization/permissions.ts`, and existing deployment workflow/Key Vault configuration.

## Impact Matrix

| Area | Decision |
|---|---|
| Backend/API | BackOffice owns job, triage state, external write and protected admin projection; public intake stays unchanged. |
| Frontend/UI | Refine existing admin feedback detail and Booking report list, not redesign. Use existing React Bootstrap conventions; no shared layout component is needed. |
| Database/Data | Add compact triage and recurring-error group state, fenced atomic claims and index manifest. Preserve moderation records and feedback's 90-day expiry; derived group digest retention requires explicit approval. |
| Contracts/Models | Add nullable admin-only triage projections; preserve existing enums and public DTOs. Treat absent triage as `Not processed`. |
| Authentication/Authorization | Retain `feedback.view/manage` and `travelreports.view/manage`; management actions require CSRF and reject unauthorized users. External identity is a scoped GitHub token. |
| Validation | Local filtering and privacy holds precede provider use; strict model category/confidence, exact recurrence matching and known repository issue identity; untrusted input is never instructions. |
| Cache | Existing admin endpoints are no-store; no output-cache tags or cross-API invalidation are required. |
| Configuration/Secrets | Separate opt-in feature, validated dedicated Foundry and GitHub settings; fail closed without secrets or approvals. |
| Logging/Telemetry | Safe IDs, execution, category, stage, attempts, duration, queue age and stable failure codes; no user/model text or provider exception bodies. Alert on unknown outcomes, errors, stalled queue and caps. |
| Background Jobs | Hourly recurring Hangfire job, durable SQL storage and Mongo state; claims and external-write state remain authoritative even under retries and multiple instances. |
| Deployment/Operations | Index, prompt bootstrap, provider compatibility, privacy and token approval precede activation. No live integration/deployment is implied by this plan. |
| Backward Compatibility | Disabled by default; nullable additions and a separate collection preserve old source records and public responses. Old BackOffice versions will not display triage. |

## Configuration and Key Vault

The following are proposed configuration keys, not existing configuration. With the standard Azure Key Vault configuration provider, hierarchical `:` becomes `--` in Key Vault secret names. Operators may place non-secret values in protected environment configuration instead of Key Vault. Never commit values.

| Configuration key | Key Vault name | Purpose |
|---|---|---|
| `FeedbackTriage:Enabled` | `FeedbackTriage--Enabled` | Explicit opt-in; default false. Requires Hangfire and AI orchestration enabled. |
| `FeedbackTriage:ActivationCutoffUtc` | `FeedbackTriage--ActivationCutoffUtc` | Approved UTC starting point, persisted on first activation and not reset on restart or flag toggles. |
| `FeedbackTriage:Foundry:Endpoint` | `FeedbackTriage--Foundry--Endpoint` | HTTPS endpoint compatible with the selected connector. |
| `FeedbackTriage:Foundry:DeploymentName` | `FeedbackTriage--Foundry--DeploymentName` | Actual sibling deployment name for Decision-1.1 version 1; the deployment name is operator-defined and need not equal the model name. |
| `FeedbackTriage:Foundry:ApiKey` | `FeedbackTriage--Foundry--ApiKey` | Foundry credential if the verified connector uses API-key authentication. |
| `FeedbackTriage:GitHub:Owner` | `FeedbackTriage--GitHub--Owner` | Exact repository owner. |
| `FeedbackTriage:GitHub:Repository` | `FeedbackTriage--GitHub--Repository` | Exact repository name; no user-controlled repository selection. |
| `FeedbackTriage:GitHub:Token` | `FeedbackTriage--GitHub--Token` | User-provided fine-grained token, Issues read/write only for that repository. |
| `FeedbackTriage:Recurrence:HmacKey` | `FeedbackTriage--Recurrence--HmacKey` | Operator-generated high-entropy secret, dedicated to keyed repeat-error fingerprints; protect and rotate with the documented continuity process. |
| `FeedbackTriage:AdminOrigin` | `FeedbackTriage--AdminOrigin` | Optional approved HTTPS BackOffice SPA origin for issue links. |

`FeatureManagement:EnableHangFire`, `ConnectionStrings:HangfireConnection`, `FeatureManagement:EnableAiOrchestration`, and existing Key Vault identity/provider configuration remain prerequisites, not new secrets. Use separate safe defaults for batch size, limits and retry policy; validate options when enabled and expose configuration failures without logging values. Confirm the actual Foundry resource/API credential type and GitHub permissions before provisioning; do not assume an Azure OpenAI API key works with this deployment. Credential rotation and revocation must be operationally documented.

The initial HMAC key has a stable version identifier in non-secret configuration; protected versioned prior-key entries must be provisioned during rotation, with no removal while associated receipts are retained. Before release, document the concrete key-ring names and configuration binding adopted by implementation; never embed prior key material in the handoff.

## Reuse Opportunities

Reuse or extract applicable `DiagnosticsRedactor` credential patterns with expanded tests, without representing it as comprehensive PII filtering. Reuse `IAiPromptCatalog`, workflow execution records, prompt lifecycle/evaluation and deterministic gateway; existing Hangfire SQL storage and jobs; `TimeProvider` and Mongo/mock patterns; feedback and travel permissions; admin HTTP transport and shared Travel report service; Mongo manifest/audit; React Bootstrap alerts and tables. Do not add a generic agent framework, give the LLM tools, or duplicate the shared API client.

## Risks

| Rank | Risk and affected surface | Mitigation and verification signal |
|---|---|---|
| High | Local filtering misses sensitive free text sent to Foundry; GitHub may be public. | Local redaction and privacy holds, data-owner/privacy approval, provider terms and retention review, no user/model text in issues; adversarial synthetic tests and explicit residual-risk acceptance. No detector guarantees anonymity. |
| High | Unknown GitHub POST outcome, HTTP/Hangfire retry, or multi-instance overlap creates duplicates. | Pre-send durable marker, no POST retry, fenced claims, unknown state and conservative reconciliation; fault-injection tests at every crash boundary. |
| High | Model misclassifies moderation or prompt-injected content as code. | Closed schema, no tools, threshold and representative human-reviewed dataset, per-day cap, no status/moderation mutation; compare false-positive cases before activation. |
| High | Foundry model/connector or structured output unsupported. | Dedicated deployment spike and real controlled structured-response proof; no fallback to another model. |
| High | Repeated-error grouping merges unrelated reports, loses receipt on key rotation, or creates duplicate issues. | Exact normalized filtered-text HMAC, minimum meaningful input, threshold and single fenced group receipt; approve retention and test collisions, overlap, key rotation and crash recovery. |
| Medium | Feedback deletion/expiry races an external write and issue persists after source removal. | Recheck before send, content-free issue, explicit deletion policy and privacy acceptance; exercise deletion at each processing stage. |
| Medium | Jobs stall, miss late inserts, or use missing indexes. | Cursor wrap, due-work queue, queue lag telemetry and actual index audit; test restart, delayed insertion and backlog drain. |
| Medium | Existing Booking full replacement loses fields or admin actions race automation. | Separate triage collection; no automated moderation/status changes; exercise concurrent moderation and triage. |
| Medium | Untrusted issue URL or excess GitHub permissions. | Fixed repo/host, server-generated URL and narrow token; authorization and hostile URL/redirect tests. |
| Low | Additional UI data diverges between old and new clients. | Optional admin fields and no public contract changes; old/new compatibility checks. |

## Technical Debt

- Booking report UI currently uses direct fetch despite an existing shared service and numeric enum types; use that service when touching the route, but do not undertake a broader transport rewrite.
- Booking moderation uses full replacement and its existing non-transactional target/report update boundary is documented as incomplete. Separate triage storage avoids expanding that debt; broader moderation repair is out of scope.
- AI orchestration currently shares a single model gateway and legacy fallback; isolate the new stage without migrating unrelated AI features.
- Index startup is non-blocking; this feature must verify correctness-critical readiness independently rather than treating startup as proof.

## Implementation Roadmap

1. **Admission gate:** confirm repository visibility, privacy/legal basis, provider data handling and approved cutoff. Verify the actual Decision-1.1 version 1 deployment supports the gateway and schema with non-sensitive test data. Approve a synthetic privacy-filter test corpus, recurrence/group-retention policy, evaluation dataset and 0.85 threshold or revise the policy before activation.
2. **State and discovery:** add compact triage and recurrence-group records, deterministic IDs, Mongo/mock repositories, bounded cursor scans and atomic fenced claims. Verify no duplicates with parallel workers and delayed inserts; audit required indexes.
3. **Privacy filter and AI stage:** add local filtering and privacy holds before the registered typed workflow, prompt bootstrap/evaluation, deterministic fake and dedicated model routing. Verify filtered provider payloads, existing Chat's original deployment, no legacy triage, and invalid outputs fail closed.
4. **GitHub adapter and job:** register opt-in job and constrained client; add exact-match recurrence grouping, explicit state transitions, no POST retry, conservative reconciliation and operator recovery. Verify all crash, lease, retry, grouping and throttle cases with fake HTTP and persistent storage.
5. **Contracts and UI:** expose batched, permission-scoped admin triage data and CSRF-protected recovery actions; add the existing feedback detail and Booking list presentation. Preserve public responses, existing status and moderation, and accessible layouts.
6. **Documentation and operational validation:** document exact provisioned keys and index/retention/recovery process. Test against a controlled non-production Foundry deployment and private test repository with synthetic content; review model results and duplicate handling. Update this handoff with actual evidence.
7. **Production rollout:** confirm gates, then enable with a fixed cutoff and low cap; monitor queue age, failed/unknown states and issue quality. Increase limits only after human review. Independent post-validation review is warranted because this introduces AI-driven external writes and private-data processing.

Implementation stops at triage, safe issue creation, admin visibility and recovery. No automatic source moderation, status updates, issue closing/synchronization, historical backfill, model access to source code, or broader admin redesign is included.

## Testing Strategy

- **Unit:** category boundaries, schema failures, injection text, synthetic emails, phone numbers, IPs, URLs, credential formats, malformed/obfuscated data, overlong input and redaction-only content; inspect captured provider payloads and prove privacy holds do not call the provider. Test exact grouping, distinct-source counting, 24-hour boundaries, normalization, false matches and ungroupable input, deterministic issue template, URL/owner validation, and no secrets in logs. The fake stage routes to the dedicated gateway. Tests cannot establish complete PII detection.
- **Integration/behavior:** BackOffice test project covers eligible new records from both sources, non-code and moderation categories, two versus three repeated reports, same-ID retries, late/out-of-order classification, group concurrency, links to one issue, retention and key-rotation fail-closed behavior, unset/disabled features, provider outages, retry caps, deletion/expiry, no changes to human status/revision and preserved source responses. Include actual Mongo atomicity/index behavior in an isolated integration environment, not only an in-memory fake.
- **External effect:** simulate successful POST, rejected request, timeout after remote creation, process death before/after POST and before receipt save, lease expiry, simultaneous workers, empty/incomplete/multiple reconciliation matches, and verified operator attach/retry. Assert no second POST on an unknown outcome and no unsafe handler retry.
- **Contract/security:** old admin records with no triage, existing numeric Booking enums, no triage in public endpoints, view/manage permission matrix, CSRF, fixed-host redirects, configured-repository issue checks and low-privilege token. Inspect actual issue payload to prove absence of free text and sensitive metadata.
- **Component:** feedback and Booking display with no result, each category, pending/failure/unknown, link and permission-restricted recovery; responsive table, keyboard access, readable errors and external-link behavior. Shared service tests retain malformed-response coverage.
- **End-to-end/operations:** synthetic input through intake, hourly job, dedicated model, private test GitHub repo, admin link and recovery; verify restart, multiple workers, caps, metrics and release cutoff. No production data is used without the explicit privacy gate.

For frontend delivery, use the installed Impeccable workflow as a **refinement** of the BackOffice `Operate` surface, not a redesign: inspect local product/design context (no BackOffice `PRODUCT.md` or `DESIGN.md` was found), then apply the narrow `harden`/`adapt` review. Capture desktop and narrow-screen evidence for both existing surfaces and check keyboard, visible state, contrast, screen-reader labels and safe links. No new design artifact is required.

## Migration And Rollback

- Mongo is additive: deploy compatible readers first, audit/apply indexes, bootstrap the new prompt stage, set an approved cutoff, then enable the job. No old documents need rewriting. Pause on missing index/provider/credential evidence.
- Disabling the feature must prevent both new discovery and execution of already-enqueued/retried work; remove or disable the recurring registration and enforce the flag again inside every job invocation. Preserve triage records, cutoff, confirmed receipts and unknown outcomes for reconciliation. Re-enabling resumes the same cutoff, not a fresh one.
- Disabling does not delete or close GitHub issues, undo disclosure, cancel a request already in flight, or reverse human moderation. Reconcile all in-flight/unknown effects and use the documented privacy/deletion process. Retain group receipts and HMAC key access for the approved deduplication period; lost or rotated keys require reconciliation before repeat-error creation resumes. Roll back application versions only after confirming older readers tolerate additions; retain the collection and indexes.
- No SQLite, authentication, public API, or cache migration is required. Rotate/revoke the GitHub token independently if compromised; do not log it or store its value in the handoff.

## Open Questions

1. Is the target repository private or public, and does the owner approve the fixed content-free issue and admin-link disclosure for that visibility? Repository ownership is confirmed; visibility is not.
2. Does the applicable privacy notice and provider agreement permit forwarding **locally filtered** feedback and Booking report reasons to Foundry, with the remaining risk of undetected sensitive data? Who approves retention, deletion and derived group-receipt retention?
3. What exact Foundry endpoint, authentication and deployment name will be provisioned, and does the user's Decision-1.1 version 1 deployment support the required connector and structured response? Verify with synthetic data.
4. Are the proposed recurrence defaults—three separate reports with exact filtered-text matches within 24 hours—and the conservative no-new-issue policy after a group has a receipt acceptable? The user confirmed that recurring temporary errors should create issues; the exact matching rule and threshold remain proposals.
