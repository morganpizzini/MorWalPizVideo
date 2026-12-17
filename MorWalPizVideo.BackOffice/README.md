#### `CustomFormsController` — `api/customforms`
Dynamic form designer (text / select / checkbox / email / etc. — see `CustomFormEnums`). Public form submission is open via `POST /{id}/responses` (`[AllowAnonymous]`); authenticated response listing uses the standalone `customFormResponses` collection via `GET /{id}/responses`, ordered newest-first with duplicate response IDs suppressed. Form read contracts contain metadata and questions only; response records are not embedded. When Hangfire is enabled, `custom-form-response-email-job` runs every 10 minutes by default, backfills legacy embedded responses, and sends an HTML acknowledgement through the existing newsletter SMTP service when a valid email answer is present. Missing or invalid email answers are permanently skipped; transient send failures remain retryable.
# MorWalPizVideo.BackOffice — Project Documentation

The admin Web API powering the MorWalPizVideo platform. It exposes the management surface used by the `back-office-spa` (React 19) SPA and by the WPF `MorWalPiz.VideoImporter` desktop tool. It owns YouTube content lifecycle, translations, the digital shop, social distribution (Discord / Telegram ), insights (AI content planning), custom forms, sponsor management and the Shooting ITA vertical (competitions / user requests / push notifications).

Product category list reads use a channel-scoped service-level distributed read-through cache (`CacheKeys.ProductCategories`). The cache stores DTO response values with bounded sliding and absolute expiry, fails open to `DataService`, and is removed only after a successful category mutation. Product mutations retain their separate public product-cache reset and purge flow.

> Companion docs already in the repo: [API_KEY_AUTHENTICATION.md](API_KEY_AUTHENTICATION.md) · [HEALTH_CHECKS.md](HEALTH_CHECKS.md) · [docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md](../docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md) · [docs/GITHUB_PRODUCTION_DEPLOYMENT.md](../docs/GITHUB_PRODUCTION_DEPLOYMENT.md) · [memory-bank/](../memory-bank/)

---

## 1. Architecture at a Glance

```
┌─────────────────────┐   JWT cookie / Bearer    ┌──────────────────────────┐
│  back-office-spa    │ ───────────────────────► │                          │
│  (React 19)         │                          │   MorWalPizVideo         │
└─────────────────────┘                          │   .BackOffice            │
                                                 │   (ASP.NET Core 8)       │
┌─────────────────────┐    X-API-Key header      │                          │
│  VideoImporter WPF  │ ───────────────────────► │  ─ Controllers (33)      │
└─────────────────────┘                          │  ─ Services              │
                                                 │  ─ Hangfire jobs         │
                                                 │  ─ Health checks         │
                                                 └────────────┬─────────────┘
                                                              │
       ┌──────────────────┬──────────────────┬────────────────┼────────────────┐
       ▼                  ▼                  ▼                ▼                ▼
   MongoDB         Azure OpenAI       YouTube Data API   Azure Translator  Discord/Telegram/
   (or Mocks)      (Semantic Kernel)  v3                                   Facebook
```

### Project layout
| Folder | Purpose |
| ------ | ------- |
| [Program.cs](Program.cs) | Composition root: DI, auth, feature flags, Hangfire, health checks, Swagger, CORS. |
| [Authentication/](Authentication/) | `ApiKeyAuthenticationHandler`, `[ApiKeyAuth]` attribute, Swagger security filter. |
| [Configuration/](Configuration/) | Strongly-typed `IOptions<T>` POCOs (`AzureConfig`, …). |
| [Controllers/](Controllers/) | 33 controllers — see §3. |
| [Data/](Data/) | Seed JSON files used by the **Mock** repositories (`EnableMock=true`). |
| [Jobs/](Jobs/) | Hangfire recurring background jobs — see §5. |
| [Services/](Services/) | Application services (auth, chat AI, rate-limiting, image generation, Telegram/Discord/Facebook clients, factories). |
| [fonts/](fonts/) | Bundled fonts used by `UtilityController.GenerateTextImage`. |

### Cross-project dependencies
- **MorWalPizVideo.Domain** — repository interfaces + MongoDB implementations + `DataService` / `ExternalDataService` / `BlobService` / `AzureTranslatorService`.
- **MorWalPizVideo.Models** — domain entities, enums, JSON converters, constraint constants.
- **MorWalPizVideo.MvcHelpers** — `ApplicationControllerBase`, `BaseRequest<T>` / `BaseRequestId<T>` wrappers.
- **MorWalPizVideo.ServiceDefaults** — Aspire defaults (`AddServiceDefaults`, `MapDefaultEndpoints`).
- **MorWalPiz.Contracts** — DTO contracts shared with the public ServerAPI.

---

## 2. Cross-cutting Concerns

### 2.1 Authentication & Authorization
| Scheme | Where it applies | Notes |
| ------ | ---------------- | ----- |
| **JWT Bearer** (default) | Every controller inheriting [`ApplicationControllerBase`](../MorWalPizVideo.MvcHelpers/Controllers/ApplicationControllerBase.cs) — it carries `[Authorize]` at the class level. | Token read from `Authorization: Bearer …` **or** from the HttpOnly cookie `auth_token` (set by `/api/auth/login`). |
| **API Key** | Controllers/actions decorated `[ApiKeyAuth]` (notably `ChatController`). | Header `X-API-Key`. Hashed (SHA-256) at rest, rate-limited, optional IP whitelist + expiry. Managed via `/api/apikeys` and remains BackOffice-only. |
| **Anonymous** | Endpoints explicitly tagged `[AllowAnonymous]` (login, public form submission, user request submission, `/api/user/bootstrap-admin/{username}` bootstrap). | |

See [API_KEY_AUTHENTICATION.md](API_KEY_AUTHENTICATION.md) and [docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md](../docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md) (HttpOnly cookies, PBKDF2-SHA256 100k iterations, HSTS, CORS with credentials).

BackOffice user-management security model:
- User mutations (create/update/delete/status/password reset/set) are restricted to `group:admin`.
- Self-service profile endpoints are available to authenticated BackOffice users: `/api/user/me`, `/api/user/me` (PUT), `/api/user/me/password`.
- Authorization grants are resolved from groups and permissions, not role claims.

### 2.2 Channel tenancy and selected-channel model

`GET /api/channels/accessible` returns the channels accessible to the effective identity for the BackOffice selector. The global `GET /api/channels` catalog and channel creation require the dedicated `channels.admin` permission; `backoffice.manageall` continues to bypass that check. The BackOffice SPA keeps one selected channel in its selector and sends it as `X-Channel-Id` to scoped resources. The selection is cleared or replaced with the first accessible channel when it becomes stale; no accessible channels is a valid empty state.

Scoped resources include videos, categories, images, calendar events, compilations, short links, query links, insights, dashboard data, and API-key management. A missing header is `400`; an unknown or inaccessible channel is `404`. API keys are channel-bound and cannot use impersonation. Administrators may select any channel, while ordinary users receive their owned channels.

The SPA header exposes a self-service channel link for the currently selected channel. It never accepts a channel ID in that route. Channel detail, update, delete, and logo operations continue to enforce the existing route-ID ownership checks; Pages and Navigation remain selected-channel scoped and retain their existing permissions and `X-Channel-Id` enforcement.

Video owners and collaborators can read a video through an accessible channel, but collaborator access is read-only. Compilation management remains scoped to the selected channel, while a compilation may include videos readable through other accessible channels. Public compilation URLs are anonymous and globally resolved, independent of the administrative channel context. Short-link management remains scoped even though public short-link resolution is global.

### 2.3 Feature Flags (`Microsoft.FeatureManagement`)
Configured under `FeatureManagement` in `appsettings*.json`.

| Flag | Effect when enabled |
| ---- | ------------------- |
| `EnableMock` | Swaps every repository + most external services for the code-initialized `PrimaryScenario`. Lets the API run with no MongoDB / no third-party creds. |
| `EnableHangFire` | Disabled by default. When enabled, requires dedicated Cosmos Mongo configuration, registers the server, and mounts `/hangfire` for direct authenticated admins only (not during impersonation). |
| `EnableSwagger` | Mounts Swagger UI at `/swagger` with both `Bearer` and `ApiKey` security schemes. |
| `EnableKeyVault` | Loads secrets from Azure Key Vault (URL in `KeyVaultUrl`) using the App Service managed identity through `DefaultAzureCredential`. Production startup fails if the provider cannot load or required settings are missing. |
| `EnableCors` | Diagnostic-only flag surfaced via `ConfigTestController`. CORS itself always fails closed to the strict `MorWalPizPolicy` (admin SPA origin only, credentials enabled) outside `Development`, which uses a permissive dev-only policy instead. |
| `EnableVideoBulkImport` | Enables bulk video import discovery and mutation through `import-candidates`, `import-targets`, and `bulk-import`. Single `ImportVideo` remains available when this flag is disabled. |
| `EnableAiOrchestration` | Enables Chat's stored immutable prompt revisions. Defaults to `false`; leave it disabled until the production prompt catalog is initialized and the release gate is met. Mock mode always executes the deterministic orchestration implementation. |
| `EnableAiOrchestration` | Routes Chat through immutable prompt revisions and typed workflows. Defaults to `false`; the compatibility fallback remains active until baselines are operator-initialized and the new path is deliberately enabled. Mock mode always exercises the deterministic orchestration path. |

Chat prompt orchestration uses the separate `AiOrchestration` configuration
section in `appsettings.json`. Model timeout, batch/input limits, explicit
execution/evaluation retention, evaluation sample/latency policy, and canary
sample/failure/latency thresholds are non-secret settings. Production
activation is disabled by default with `AiOrchestration:ActivationEnabled`;
set it only after the data policy, Mongo index application, evaluation
thresholds, and rollout evidence have been reviewed. Prompt initialization in
production is an operator-invoked action, not startup behavior.

YouTube comment analysis is submitted from the existing Insights comments page. Each request is stored in the channel-scoped `insightCommentAnalysisRuns` collection with only the topic/source/request context required for a later manual reschedule. When `EnableHangFire` is enabled and Hangfire is available, the request is queued and the SPA polls its status. When Hangfire is disabled or unavailable, the API explicitly uses the synchronous analysis fallback. Runs transition through `Pending`, `Running`, `Completed`, or terminal `Rejected`; failed runs are not retried automatically. An authorized user can use the run's reschedule action to create a new request from the saved context. Comment bodies and transient author identity are never persisted in the run record.

### 2.3 Health Checks
Exposed at `/health`, `/health/live`, `/health/ready`, `/health/startup` and (dev) `/alive`. Hangfire storage and processing probes are registered only when `EnableHangFire` is enabled. Full details in [HEALTH_CHECKS.md](HEALTH_CHECKS.md).

### 2.4 Request/Response Conventions
- Routes follow `api/[controller]` by convention (provided by `ApplicationControllerBase`).
- Request bodies are typically wrapped in either a plain DTO or one of the helpers:
  - `BaseRequest<T>` — body only.
  - `BaseRequestId<T>` — id from route + body.
- JSON serializer registers custom converters for `CustomFormQuestion` / `CustomFormAnswer` (polymorphic by `QuestionType` / `AnswerType`).
- AI / Chat endpoints use Semantic Kernel + Azure OpenAI (`AzureConfig.OpenAi`).

### 2.5 Script Studio

Script Studio is available at `/api/script-studio` for users with the dedicated
`scripts.studio` permission and a resolved `X-Channel-Id`. Scripts, prompts,
examples, styles, context, and explicitly saved results are stored per channel;
the API never trusts the client channel and applies the existing channel
middleware to every scoped operation. Generation is synchronous and supports
`expand`, `rewrite`, and `structure` in plain text or Markdown.

Each attempted generation consumes one monthly request atomically, including
failed model calls. A missing or legacy quota is treated as zero. Periods are
UTC `yyyy-MM`; changing a limit does not reset usage. Global prompt editing
requires `scripts.globalprompt.manage`, and quota changes require
`scripts.quota.manage`; neither operation uses `users.permissions.manage`.
The global prompt is returned only to users with
`scripts.globalprompt.manage` and is prepended to every generation request.
Generated text is returned as the current draft only and never overwrites saved
content unless the user explicitly saves it. Metadata-only generation audit
records expire after 60 days and contain no prompt, script, example, or output
content.

The BackOffice SPA exposes the workflow at `/script-studio`. Users can edit the
latest channel draft, choose an operation and format, review the generated text,
explicitly apply it to the draft, copy it, or download it as `.txt` or `.md`.
The SPA does not request or expose the global administrative prompt to ordinary
Script Studio users.

Relevant configuration is under `ScriptStudio` in `appsettings*.json`:

| Key | Description | Default |
| --- | --- | --- |
| `ScriptStudio:GlobalPromptMaxLength` | Maximum length of the global administrative prompt, in characters. | `4000` |
| `ScriptStudio:PrettifyMaxLength` | Maximum article content length accepted by the Blog prettify operation. | `30000` |
| `ScriptStudio:PrettifyInstructionsMaxLength` | Maximum optional instruction length for Blog prettify. | `2000` |
| `ScriptStudio:AuditRetentionCron` | Hangfire schedule for deleting expired Script Studio audit records. | `0 2 * * *` |

When Hangfire is enabled, `script-studio-audit-retention-job` runs using
`ScriptStudio:AuditRetentionCron`. The retention period itself is fixed at 60
days. The Azure OpenAI deployment is the existing `AzureConfig:OpenAi`
deployment used by the BackOffice AI services; credentials must remain in
protected configuration (environment variables, user secrets, or Key Vault).

---

## 3. Controllers Reference

> Notation: routes are shown relative to the host. Unless stated otherwise, the controller inherits `ApplicationControllerBase` ⇒ base route `api/[controller]` and class-level `[Authorize]` (JWT required).

### 3.1 Authentication & Identity

#### `AuthController` — `api/auth` *(anonymous)*
Login/logout/validate. Sets an `auth_token` HttpOnly Secure SameSite=None cookie on success for the separate HTTPS admin SPA origin; the JWT is not returned in the response body. Unsafe requests carrying this cookie require the `X-CSRF-TOKEN` value issued by `/csrf`, except for endpoints explicitly configured with the `ApiKey` authentication scheme. Those endpoints still require a valid API key and do not use cookie CSRF validation.
| Verb | Route | Method | Purpose |
| ---- | ----- | ------ | ------- |
| POST | `/login` | `Login(LoginRequest)` | Username + password. Rate-limited via `IRateLimitingService`; logs attempt to `LoginAttempt`. |
| GET | `/csrf` | `IssueCsrfToken()` | Issues and stores the antiforgery token used by the shared browser client. |
| POST | `/logout` | `Logout()` | Clears the `auth_token` cookie. |
| POST | `/validate` | `ValidateToken()` | Validates the `auth_token` cookie's signature & expiry. |

#### `UserController` — `api/user`
Admin user lifecycle + self-service profile endpoints + controlled first-admin bootstrap. The bootstrap endpoint is anonymous at the authentication layer but requires a deployment secret and can run only while no active user has BackOffice access. The BackOffice SPA surfaces these admin lifecycle operations inside the protected `/rbac` screen alongside groups and direct permissions.
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| GET | `/` | List all users visible to BackOffice administrators. |
| GET | `/{id}` | Get user by id. |
| POST | `/bootstrap-admin/{username}` *(secret-gated anon)* | Add existing active user to the `admin` group, create that group when missing, and ensure it contains `canaccessbackoffice`. Requires `X-Bootstrap-Secret`. |
| POST | `/` | Create user (`CreateUserRequest`). |
| PUT | `/{id}` | Update user. |
| PUT | `/{id}/status` | Activate/deactivate. |
| PUT | `/{id}/password/reset` | Admin reset/set a managed user's password. |
| PUT | `/{id}/password/set` | Alias of password reset for admin tooling compatibility. |
| DELETE | `/{id}` | Delete user. |
| GET | `/me` | Get the authenticated user's own profile. |
| PUT | `/me` | Update the authenticated user's username/email. |
| PUT | `/me/password` | Change the authenticated user's password with current-password verification. |

Bootstrap configuration uses `BootstrapSettings:Secret` from protected configuration (environment variable, user secrets, Key Vault, or deployment secret store). Empty secret disables the endpoint. The operation does not create users or passwords, returns `401` for a missing/invalid secret, `404` for an unknown username, and `409` after initial BackOffice access already exists.

#### `ApiKeysController` — `api/apikeys`
CRUD for service-to-service API keys (model: [`ApiKey`](#52-apikey)). The plaintext key is returned **only at create/regenerate** time. This surface remains BackOffice-only and protected by explicit authenticated admin access. See [API_KEY_AUTHENTICATION.md](API_KEY_AUTHENTICATION.md).

#### Digital artifact management routes
- Admin-only routes: `/api/admin/shop/products` and `/api/admin/shop/categories`
- Legacy BackOffice aliases: `/api/shop/products` and `/api/shop/categories`

The admin routes are the explicit BackOffice boundary for digital artifact management. The legacy `/api/shop/*` routes remain active as compatibility aliases but are now clearly protected and documented as legacy aliases. Public ServerAPI shop routes under `/api/shop/*` remain anonymous and route-owned by the public host.
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| POST | `/` | Create key (returns plaintext once). |
| GET | `/` | List metadata for all keys (no plaintext). |
| GET | `/{id}` | Get key metadata. |
| PUT | `/{id}` | Update name/limits/IPs/expiry. |
| POST | `/{id}/toggle` | Enable/disable without deleting. |
| POST | `/{id}/regenerate` | Replace the secret (returns new plaintext). |
| DELETE | `/{id}` | Remove key. |

### 3.2 Video Domain

#### `VideosController` — `api/videos`
Core surface for managing the YouTube content catalog.
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| GET | `/` | List every `YouTubeContent`. |
| GET | `/{id}` | Fetch a single content document. |
| PUT | `/{id}` | Update editable metadata. |
| POST | `/Translate` | Batch-translate the titles/descriptions of the given video ids via Azure Translator. |
| POST | `/ImportVideo` | Import a single YouTube video by id (fetches metadata + thumbnail). |
| POST | `/{id}/refresh-youtube` | Re-pull stats from the YouTube Data API for one item. |
| POST | `/{id}/publish-social` | Push the video to the configured social channels (`PublishSocialRequest`). |

#### `ChannelsController` — `api/channels`
Manage tracked YouTube channels ([`YTChannel`](#510-channels-and-creator-tracking)).

Channel create, update, delete, logo upload, and logo removal return `200 OK` JSON with `success: true` and a `cacheInvalidation` object. Its `status` is `completed` when all existing reset/purge calls finish, or `failed` with the stable warning code `public_cache_invalidation_failed` and a safe user-facing message when persistence succeeded but public cache invalidation failed. Cache failure does not roll back the mutation or change authentication, validation, cache keys, or invalidation order.

#### `ChannelNewsController` — `api/channelnews`
Channel-scoped editorial CRUD. `POST /` and `PUT /{id}` accept `ChannelNewsRequest`; `POST /{id}/status` accepts `ChannelNewsStatusRequest`; all responses use `ChannelNewsContract`. `GET /` and `GET /{id}` require the channel-news view/manage permission, while mutations require the corresponding create/update/delete/manage permission. The selected `X-Channel-Id` is validated server-side.

| Verb | Route | Purpose |
| ---- | ----- | ------- |
| GET | `/` or `/{id}` | List or read admin ChannelNews for the selected channel. |
| POST | `/` | Create draft, scheduled, published, or archived news. Scheduled items require UTC publication time. |
| PUT | `/{id}` | Update editorial fields; HTML is allowlist-sanitized before persistence. |
| POST | `/{id}/status` | Validate and transition status; scheduled transitions require publication time. |
| POST | `/{id}/images` | Upload up to 10 total images as multipart `files`; server decode/resizes proportionally with no upscaling and long side <=1920. |
| DELETE | `/{id}/images/{imageIndex}` | Delete an ordered image and its blob. |
| DELETE | `/{id}` | Delete the news item. |

The BackOffice SPA provides a native `contentEditable` WYSIWYG editor, hidden HTML form submission, ordered image previews/metadata, upload errors, and image deletion. No application byte-size limit is added. Public Shooting ITA output is anonymous at `/api/shit/channelnews` and `/api/shit/channelnews/{id-or-slug}`; it filters to `IsSHIT` channels and published/due scheduled items, excludes storage/admin fields, and falls back to `/images/logo-150.png` when a channel logo is absent. Channel logo PNG upload/removal is independent of channel JSON mutation, so a logo failure is reported without rolling back `IsSHIT` or presentation fields. All affected mutations reset `CacheKeys.ChannelNews` internally and purge the lowercase `ApiTagCacheKeys.ChannelNews` output tag.

#### `CategoriesController` — `api/categories`
CRUD for content categories used to tag videos / events / collections.

#### `CompilationsController` — `api/compilations`
Curated playlist-like groupings of `VideoRef` (model: [`Compilation`](#54-content-grouping)).

#### `QuickLinksController` — `api/quicklinks`
Manages generic standalone link pages. Each page keeps a stable admin ID while its normalized public slug, title, subtitle, ordered links, and optional display metadata remain editable.
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| GET | `/` | List QuickLinks pages. |
| GET | `/{id}` | Fetch one page by stable ID. |
| POST | `/` | Create a page after slug, kind, and safe-target validation. |
| PUT | `/{id}` | Update editable page metadata and ordered links. |
| DELETE | `/{id}` | Delete a page. |

The anonymous ServerAPI read surface is `GET /api/quicklinks/{url}`. The public client renders it at `/quick-links/:url` outside the Root shell.

#### `YouTubeVideoLinksController` — `api/youtubevideolinks`
Separate read-only historical link source; it is not used by the public QuickLinks route.
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| GET | `/{matchId}/links` | Return linktree items for a match (short link and direct URL fields included when present). |
| GET | `/image/{imageName}` | Serve creator profile image. |

#### `PublishScheduleController` — `api/publishschedule`
Scheduled publication entries (a `VideoId` × date × message × query-link list).

### 3.3 Sponsorships, Pages & Bio Links

#### `SponsorsController` — `api/sponsors`
CRUD for `Sponsor`. Accepts `multipart/form-data` (`[FromForm]`) so a logo file can be uploaded inline.

#### `SponsorAppliesController` — `api/sponsorapplies`
Read-only listing of sponsor application submissions (`SponsorApply`). Submissions are created from the public ServerAPI; this endpoint only surfaces them to admins.

#### `PagesController` — `api/pages`
Manage CMS-style pages that bundle Reel/Short ids (`Page.VideoReelIds`, `Page.ShortReelIds`).

#### `BioLinksController` — `api/biolinks`
Linktree-style entries. Add / update / **toggle** enabled state / delete by title.

#### `ShortLinksController` — `api/shortlinks`
Branded URL shortener entries (`ShortLink`, `LinkType` discriminator) — used by Discord/Telegram publishing flows.

#### `QueryLinksController` — `api/querylinks`
Templated query-string snippets attached to a `PublishSchedule` (used for UTM / tracking).

### 3.4 Calendar & Custom Forms

#### `CalendarEventsController` — `api/calendarevents`
CRUD for `CalendarEvent` plus `GET /by-title/{title}` lookup. Events can link to a related match (`MatchId`, `MatchUrl`).

#### `CustomFormsController` — `api/customforms`
Dynamic form designer (text / select / checkbox / etc. — see `CustomFormEnums`). Public form submission is open via `POST /{id}/responses` (`[AllowAnonymous]`); listing the responses requires auth.

Form lifecycle and access are explicit: `Draft`, `Online`, `Disabled`, `Archived`, or `Deleted`, with `Direct` and `SurveyOnly` access modes. Delete is a soft delete and returns `409 Conflict` while a channel Survey references the form. Legacy forms missing lifecycle/access fields retain the effective `Active`/direct behavior.

#### `SurveysController` — `api/surveys`
Channel-scoped CRUD for time-windowed Surveys. A Survey references existing eligible forms in the same channel and can be archived through `DELETE`. Public read routes are exposed by ServerAPI at `/api/surveys/active` and `/api/surveys/url/{url}`; public clients submit SurveyOnly forms with the Survey ID.

#### `ConfigurationController` — `api/configuration`
Key/value store for `MorWalPizConfiguration`. Supports lookup by id or by key (`/key/{key}`).

### 3.5 Shop (Digital Products)

The shop has its own URL namespace (`api/shop/...`) and **does not** inherit `ApplicationControllerBase`, so its endpoints are by default anonymous unless explicitly secured.

#### `ShopCatalogController` — `api/shop/catalog` *(anonymous)*
Browseable storefront — list products, get product, list categories.

#### `ShopCartController` — `api/shop/cart` *(anonymous, customer scoped)*
Cart operations keyed by `customerId` query string: get, add item, remove item, checkout.

#### `ShopAuthController` — `api/shop/auth` *(anonymous)*
Customer (not admin) login by email (`EmailLoginRequest` → `LoginResponse`). Returns a customer-facing token used by the shop SPA.

#### `ProductsController` — `api/products`
Legacy/admin CRUD for the catalog `Product` model (distinct from `DigitalProduct`).

#### `ProductCategoriesController` — `api/productcategories`
Admin CRUD for product categories.

### 3.6 AI / Insights / Utilities

Comment analysis accepts an optional `sourceKind` describing the analyzed video, not the generated insight: `Content` is for long-form or context-heavy videos and `ShortContent` is for short-form videos. Legacy requests that omit it resolve to `ShortContent`; the dedicated short-content scan always uses `ShortContent`. AI comment affinity scores are stored in `AIRelevanceScore`, normalized to `[0,1]`; missing, invalid, or non-finite values fall back to `0.5`, while numeric values outside the range are clamped.

AI comment analysis also receives the YouTube video title and description as transient context alongside the topic, seed arguments, source kind, and comments. The description is limited to 4,000 characters for the prompt, is never persisted or returned by the insights API, and an empty description is used when metadata retrieval fails so analysis can continue.

#### `ChatController` — `api/chat` *(API key)*
VideoImporter compatibility routes backed by the typed BackOffice AI workflow
service and `IAiModelGateway`. Production uses the existing Azure OpenAI
configuration; mock mode uses deterministic responses and does not call the
network. Successful responses return an additive `X-AI-Execution-Id` header.
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| POST | `/` | `GetReviewDetails(ReviewRequest)` — review video metadata and translations, preserving the legacy response shape. |
| POST | `/translate` | `TranslateVideoContent(VideoTranslationRequest)` — translate title and description. |
| POST | `/transcript-analysis` | `AnalyzeTranscript(TranscriptAnalysisRequest)` — create SEO description and metadata options. |

The versioned administrative API is under `/api/v1/ai/workflows`. It supports
operator bootstrap, immutable revision creation/history, consented evaluation
cases, baseline/candidate comparison, candidate generation, canary control,
rollback, and metadata-only execution history. `ai.prompts.view`, `.edit`,
`.evaluate`, and `.activate` permissions are separate; administrative actions
are blocked during impersonation. The SPA surface is **AI workflows**.

#### `InsightsController` — `api/insights`
Content-planning suite: AI agent–driven topic monitoring → news scanning → content plan generation. `InsightNewsItem` is a single shared collection for both AI-discovered news (`Content`) and YouTube-comment-derived ideas (`ShortContent`), distinguished by the `sourceKind` field.
| Resource | Endpoints |
| -------- | --------- |
| Topics (`InsightTopic`) | `GET /topics`, `GET /topics/{id}`, `GET /topics/{id}/export`, `POST /topics`, `PUT /topics/{id}`, `DELETE /topics/{id}`, `POST /topics/{id}/scan-news`, `POST /topics/{id}/scan-short-content`, `POST /topics/{id}/analyze-comments` |
| News items (`InsightNewsItem`) | `GET /news?sourceKind=`, `GET /topics/{id}/news?status=&sourceKind=`, `GET /news/{id}`, `PUT /news/{id}/review`, `DELETE /news/{id}` |
| Content plans (`InsightContentPlan`) | `POST /content-plans`, `GET /content-plans`, `GET /topics/{id}/content-plans`, `GET /content-plans/{id}`, `PUT /content-plans/{id}`, `DELETE /content-plans/{id}` |

The BackOffice SPA exports a topic from its detail page with `GET /topics/{id}/export`. The UTF-8 CSV has one stable header row and separate topic, news, and content-plan rows; values containing commas, quotes, or line breaks are RFC 4180 escaped. Content plans can be generated only from multiple or single `Accepted` news items belonging to the selected channel and topic.

Implemented through `IInsightAgentService` (`InsightAgentService` in prod, `MockInsightAgentService` in mock) and `IInsightIngestionService` (dedup/cursor pipeline, also used by `POST /topics/{id}/manual-scan`). `POST /topics/{id}/scan-short-content` fetches new YouTube comments per video since the last processed comment (tracked on the `YTChannel`), derives ShortContent ideas via AI, and persists them as `InsightNewsItem` records — replacing the retired `ScraperController`. It uses standard backoffice authentication (JWT/cookie), same as the rest of this controller, since it is called from the admin SPA.

#### `UtilityController` — `api/utility`
| Verb | Route | Purpose |
| ---- | ----- | ------- |
| POST | `/generate-text-image` | Render a text-on-background PNG (uses bundled fonts). |
| GET | `/fonts` | List available font families packaged under [fonts/](fonts/). |

#### `QRCodeController` — `api/qrcode`
Generates a QR code for arbitrary `data`, with an optional center logo `IFormFile`.

#### `ImageUploadController` — `api/imageupload`
Uploads to blob storage (Azure Blob in prod, `BlobServiceMock` in mock). Supports single (`/upload`) or batch (`/upload-multiple`) uploads, scoped to a `folderName` and optionally placed under a per-match folder.

> `ScraperController` (`api/scraper`) has been retired. Its comment-scraping/idea-extraction logic was migrated into `InsightsController`'s `POST /topics/{id}/scan-short-content`, which stores results as `ShortContent`-kind `InsightNewsItem`s instead of on the `YTChannel.Videos[].VideoIdeas` list.

### 3.7 Social Distribution

Social publishing is available through channel-scoped video and short-link operations. Every request requires `X-Channel-Id`; Telegram, Discord, and Facebook destinations and encrypted credentials are loaded from that selected channel. The former direct `api/telegram` and `api/discord` endpoints have been removed.

`POST /api/Videos/{id}/publish-social` publishes to every configured provider and reports each provider as `published`, `skipped`, or `failed`. `POST /api/ShortLinks/{id}/share` targets one provider and returns `409 social_provider_not_configured` when that provider is not configured for the selected channel.

### 3.8 Shooting ITA Vertical

Sub-domain for the shooting-competition platform (see `memory-bank/progress.md`).

#### `UserRequestsController` — `api/userrequests`
| Verb | Route | Auth | Purpose |
| ---- | ----- | ---- | ------- |
| POST | `/` | Anonymous | Public submission of a feature request (`SubmitUserRequestDto`). |
| GET | `/?status=` | JWT | List requests, optionally filtered by `UserRequestStatus`. |
| GET | `/{id}` | JWT | Get one. |
| PATCH | `/{id}/status` | JWT | Moderate (`ModerateUserRequestDto` — status + admin note). |
| DELETE | `/{id}` | JWT | Remove. |

Related models live in Domain: `Competition`, `Stage`, `StageEvaluation`, `UserChannel`, `UserChannelOwner`, `PushSubscriptionInfo`. The competitions & push-subscription endpoints are served by other projects (`MorWalPizVideo.ServerAPI`) but share the same MongoDB collections.

---

## 4. Models Reference (`MorWalPizVideo.Models/Models`)

All persisted entities derive from [`BaseEntity`](../MorWalPizVideo.Models/Models/BaseEntity.cs) which provides `string Id` (Mongo `_id`) and `DateTime CreationDateTime`.

### 4.1 Core video graph
| Model | Role |
| ----- | ---- |
| [`YouTubeContent`](../MorWalPizVideo.Models/Models/YouTubeContent.cs) | **Aggregate root.** A collection (root video + sub-videos). Fields: `ContentId`, `Title`, `Description`, `Url`, `ThumbnailVideoId` (id of the video used as poster), `VideoRefs[]`, `Categories[]`, `ContentType` (enum `YoutubeContentType`), `YouTubeVideoLinks[]?`, legacy `ShortLinks[]` (archival only), `IsPrivate` (gates access for Shooting ITA). Canonical shortlinks are standalone records. |
| [`Video`](../MorWalPizVideo.Models/Models/Video.cs) | Full video metadata: `YoutubeId`, `Title`, `Description`, view/like/comment counters, `PublishedAt`, `Thumbnail`, `Duration`, `Categories[]`, `IsPrivate`. |
| [`VideoRef`](../MorWalPizVideo.Models/Models/VideoRef.cs) | Lightweight reference embedded inside a `YouTubeContent.VideoRefs[]` — avoids duplicating a full `Video`. |
| [`VideoContent`](../MorWalPizVideo.Models/Models/VideoContent.cs) | Projection/DTO used for cross-API responses. |
| [`VideoDisplayItem`](../MorWalPizVideo.Models/Models/VideoDisplayItem.cs) | Display polymorphism: single video vs. collection (`enum ContentType`). |
| [`YouTubeVideoLink`](../MorWalPizVideo.Models/Models/YouTubeVideoLink.cs) | External creator cross-promo entry (creator name, video id, profile image, optional `ShortLink`). |

### 4.2 Categorization & cross-cutting
| Model | Role |
| ----- | ---- |
| [`Category`](../MorWalPizVideo.Models/Models/Category.cs) | Top-level category (id, title, description). |
| [`CategoryRef`](../MorWalPizVideo.Models/Models/CategoryRef.cs) | Lightweight embedded reference. |
| [`ShortLink`](../MorWalPizVideo.Models/Models/ShortLink.cs) | Branded shortener entry with `ClicksCount` + `LinkType` enum (target type). |
| [`QueryLink`](../MorWalPizVideo.Models/Models/QueryLink.cs) | Reusable query-string template (UTM/tracking) attached to a `PublishSchedule`. |
| [`Page`](../MorWalPizVideo.Models/Models/Page.cs) | Channel-owned CMS page with a globally unique public URL, Draft/Published state, sanitized HTML, and Blob-backed inline image metadata. |
| [`ChannelNavigation`](../MorWalPizVideo.Models/Models/ChannelNavigation.cs) | Channel-owned header/footer navigation configuration projected to the single-site public navigation. |
| [`Compilation`](../MorWalPizVideo.Models/Models/Compilation.cs) | Editor-curated grouping of `VideoRef[]` with title/description/url. |
| [`PublishSchedule`](../MorWalPizVideo.Models/Models/PublishSchedule.cs) | Scheduled publication: `VideoId`, `QueryStringIds[]`, `Message`, `Date`. |
| [`MorWalPizConfiguration`](../MorWalPizVideo.Models/Models/MorWalPizConfiguration.cs) | Generic key/value runtime configuration. |

### 4.3 Sponsors & calendar
| Model | Role |
| ----- | ---- |
| [`Sponsor`](../MorWalPizVideo.Models/Models/Sponsor.cs) | Sponsor record (logo, name, links, contract metadata). |
| [`SponsorApply`](../MorWalPizVideo.Models/Models/SponsorApply.cs) | Inbound sponsor application form (submitted via ServerAPI). |
| [`CalendarEvent`](../MorWalPizVideo.Models/Models/CalendarEvent.cs) | Scheduled event: title, description, start/end, categories, optional `MatchId`/`MatchUrl`. |

### 4.4 Custom forms (dynamic schema)
| Model | Role |
| ----- | ---- |
| [`CustomForm`](../MorWalPizVideo.Models/Models/CustomForm.cs) | Form definition + `Active` flag + `Questions[]` + collected `Responses[]`. |
| [`CustomFormQuestion`](../MorWalPizVideo.Models/Models/CustomFormQuestion.cs) | Single question — typed by `QuestionType`. |
| [`QuestionOption`](../MorWalPizVideo.Models/Models/QuestionOption.cs) | Option for choice-type questions. |
| [`CustomFormResponse`](../MorWalPizVideo.Models/Models/CustomFormResponse.cs) | A submission (response id + `SubmittedAt` + `Answers[]`). |
| `CustomFormAnswer` (in `CustomFormResponse.cs`) | Polymorphic answer (text / single id / multiple ids) discriminated by `AnswerType`. |
| [`CustomFormEnums`](../MorWalPizVideo.Models/Models/CustomFormEnums.cs) | `QuestionType` & `AnswerType` enums; deserialization handled by custom JSON converters registered in `Program.cs`. |

### 4.5 Shop
| Model | Role |
| ----- | ---- |
| [`DigitalProduct`](../MorWalPizVideo.Models/Models/DigitalProduct.cs) | Sellable item: `Name`, `Description`, `PreviewImageUrl`, `ContentStorageKey` (blob storage key for the deliverable), `CategoryIds[]`, `Price`, `IsActive`, `UpdatedAt`. |
| [`Product`](../MorWalPizVideo.Models/Models/Product.cs) | Legacy product entity (still used by `ProductsController`). |
| [`Customer`](../MorWalPizVideo.Models/Models/Customer.cs) | Shop user (`Email`, `Name`, `LastLoginAt`, `NewsletterAccepted`, `TermsAccepted`, `TermsAcceptedAt`). |
| [`Cart`](../MorWalPizVideo.Models/Models/Cart.cs) | Customer cart with `Items[]` (`CartItem`: `ProductId`, `ProductName`, `Quantity`, `Price`) + `IsCompleted` + `CompletedAt`. |

### 4.6 Insights (AI content planning)
| Model | Role |
| ----- | ---- |
| [`InsightTopic`](../MorWalPizVideo.Models/Models/InsightTopic.cs) | Topic the agent monitors. `Title`, `Description`, `SeedArguments[]`, `PreferredSources[]`. |
| [`InsightNewsItem`](../MorWalPizVideo.Models/Models/InsightNewsItem.cs) | A scanned article: `TopicId`, `Title`, `Summary`, `SourceUrl`, `SourceName`, `Status` (`InsightNewsStatus`), `StarRating`, `AIRelevanceScore`, `DiscoveredAt`. |
| [`InsightContentPlan`](../MorWalPizVideo.Models/Models/InsightContentPlan.cs) | Generated plan: `TopicId`, `Title`, `Type` (`ContentPlanType`), `Outline`, `GeneratedFromNewsItemIds[]`, `TargetPlatforms[]`, `GeneratedAt`. |

### 4.7 Identity, auth & security
| Model | Role |
| ----- | ---- |
| [`User`](../MorWalPizVideo.Models/Models/User.cs) | Admin user — `Username`, `Email`, `PasswordHash`, `Salt`, `LastLogin`, `IsActive`, `Role`, `CanAccessBackoffice`, `PushSubscriptions[]`. |
| `PushSubscriptionInfo` (in `User.cs`) | Web Push subscription (`Endpoint`, `P256dh`, `Auth`, `CreatedAt`). |
| [`LoginAttempt`](../MorWalPizVideo.Models/Models/LoginAttempt.cs) | Audit row: `IpAddress`, `Username`, `IsSuccessful`, `AttemptTime`, `UserAgent`, `FailureReason`. |
| [`ApiKey`](../MorWalPizVideo.Models/Models/ApiKey.cs) | Service key — `Key` (SHA-256 hash), `Name`, `Description`, `IsActive`, `LastUsedAt`, `ExpiresAt`, `RateLimitPerMinute`, `AllowedIpAddresses[]`. |

### 4.8 Shooting ITA vertical
| Model | Role |
| ----- | ---- |
| [`Competition`](../MorWalPizVideo.Models/Models/Competition.cs) | Top-level competition (`Name`, dates, `OrganizerId`, `Status` enum, `Type` enum, `MaxParticipants`, `RegistrationDeadline`, `Rules`, `Stages[]`, `ImageUrl`, `WebsiteUrl`). |
| `Stage` (same file) | Stage within a competition (`StageNumber`, `TargetCount`, `RoundCount`, `MinScore`, `MaxScore`, `TimeLimitSeconds`, `Briefing`, `Order`, `Images[]`, `Evaluations[]`, `Stats`). |
| `StageEvaluation` (same file) | Public rating: `UserId`, `Username`, `Rating`, `Comment`, `CreatedAt`. |
| `StageStats` (same file) | Aggregate: `AverageRating`, `TotalReviews`. |
| [`UserChannel`](../MorWalPizVideo.Models/Models/UserChannel.cs) | Link between an admin user and a competition channel (`UserId`, `ChannelId`, `IsActive`). |
| [`UserRequest`](../MorWalPizVideo.Models/Models/UserRequest.cs) | Public feature/idea request: `Name`, `Email`, `Topic`, `Description`, `Status`, `AdminNote`, `Votes`. |

### 4.9 Channels & creator tracking
| Model | Role |
| ----- | ---- |
| [`YTChannel`](../MorWalPizVideo.Models/Models/YTChannel.cs) | Tracked YouTube channel with `Videos[]`, encrypted per-channel social publishing configuration, and legacy `ShortLinks[]` (archival only). Canonical shortlinks are standalone records. |
| `YouTubeVideo` (same file) | Snapshot used by scraper: `VideoId`, `Title`, `LastCommentDate`, `VideoIdeas[]`. |
| `VideoIdea` (same file) | AI-extracted idea from comments: `Idea`, `CommentExcerpt`, `CreationDate`, `Sentiment`. |
| [`Competition` enums](../MorWalPizVideo.Models/Models/Competition.cs) | `CompetitionType`, `CompetitionStatus`. |

---

## 5. Background Jobs (Hangfire)

Registered in `Program.cs` only when `EnableHangFire = true`. Checked-in configuration keeps it disabled. Enabling requires `ConnectionStrings:HangfireMongo` (secret) and `Hangfire:DatabaseName` (the dedicated Cosmos Mongo API database name); startup fails if either is missing. `Hangfire:TestMode` defaults to true and registers only a harmless log-only job every five minutes with one worker. This limits recurring registrations, not ad-hoc jobs enqueued by user actions. Reservation publication stays disabled in test mode because retention is not scheduled. Set test mode false only after reviewing and verifying every recurring job. The `/hangfire` dashboard requires an authenticated direct `admin` session and rejects impersonated sessions.

| Job | File | Schedule | What it does | What it could do later |
| --- | ---- | -------- | ------------ | ---------------------- |
| `news-job` | [Jobs/NewsJobs.cs](Jobs/NewsJobs.cs) | `0 18 * * 0` (Sunday 18:00) | **Stub.** Intended to roll up the week's shorts + videos, compose a CMS page using the current Pages surface, and broadcast a Telegram + Discord post. | Implement the actual pipeline; persist a `Page`; emit via `ITelegramService`/`IDiscordService`. |
| `youtube-sync-job` | [Jobs/YouTubeSyncJob.cs](Jobs/YouTubeSyncJob.cs) | `0 3 * * *` (daily 03:00 UTC, overridable via `YouTubeSyncCron`) | Iterates every `YouTubeContent`, refreshes title/description/thumbnail/stats from the YouTube Data API via `IExternalDataService.FetchMatches()`. | Add per-content quota tracking; partial sync filters; failure notifications. |

Jobs emit provider-neutral structured started, completed, and failed log events through the existing logging/OpenTelemetry path. A production telemetry backend, thresholds, alert evidence, safe retry/idempotency review, and restart-durability proof remain mandatory activation gates.

---

## 6. Services Layer

Under [Services/](Services/) — registered in `Program.cs`. Most have a matching `*Mock` implementation in `MorWalPizVideo.Domain` used when `EnableMock` is on.

| Service | Purpose |
| ------- | ------- |
| `IJwtService` / `JwtService` | Token issuance & validation (HS256, settings under `JwtSettings`). |
| `IRateLimitingService` / `RateLimitingService` | Per-IP login rate limiting (config: `SecuritySettings.MaxLoginAttempts`, `LockoutDurationMinutes`). |
| `IApiKeyService` / `ApiKeyService` | Hash/verify/generate API keys; manage CRUD via repository. |
| `IApiKeyRateLimitingService` / `ApiKeyRateLimitingService` | Sliding-window per-key rate limiter (`ConcurrentDictionary`). |
| `IDiscordService` / `DiscordService` | Discord posting with the selected channel's destination and encrypted bot token. |
| `ITelegramService` / `TelegramService` | Telegram posting with the selected channel's chat ID and encrypted bot token. |
| `IFacebookService` / `FacebookService` | Facebook posting with the selected channel's page ID and encrypted access token. |
| `ISocialPublishingSecretProtector` | Authenticated AES-GCM protection for credentials stored on channel documents; requires `SocialPublishing:EncryptionKey`. |
| `IImageGenerationService` / `ImageGenerationService` | PNG generation (text-on-image, QR composition). |
| `IInsightAgentService` / `InsightAgentService` | AI agent for the Insights pipeline (Azure OpenAI via Semantic Kernel). |
| `ICrossApiService` / `CrossApiService` | Calls the named HttpClient `MorWalPiz` (internal API base = `SiteUrl + "api/"`). |
| `HealthCheckService` | Programmatic health-check registration (see [HEALTH_CHECKS.md](HEALTH_CHECKS.md)). |

### Repositories (provided by `MorWalPizVideo.Domain`)
Mock vs MongoDB registration is performed in `Program.cs` based on `EnableMock`. Each entity has its own `IxxxRepository` + `xxxRepository` + `xxxMockRepository` triad — e.g. `IProductRepository`, `IYouTubeContentRepository`, `IApiKeyRepository`, `IUserRequestRepository`, etc. Mock implementations share the singleton, code-initialized `PrimaryScenario`.

---

## 7. Running Locally

```pwsh
# Restore + build the whole solution
dotnet build MorWalPizVideo.sln

# Run only the BackOffice API
dotnet run --project MorWalPizVideo.BackOffice

# Run via Aspire AppHost (recommended — wires service defaults & dependencies)
dotnet run --project MorWalPizVideo.AppHost
```

### Recommended dev configuration
Enable mocks + swagger to avoid needing MongoDB and external credentials:
```json
{
  "FeatureManagement": {
    "EnableMock": true,
    "EnableSwagger": true,
    "EnableHangFire": false,
    "EnableKeyVault": false,
    "EnableCors": false
  }
}
```

### Tests
```pwsh
dotnet test MorWalPizVideo.BackOffice.Tests\MorWalPizVideo.BackOffice.Tests.csproj
```
Uses Reqnroll (SpecFlow successor) with `Features/` + `StepDefinitions/` + `Infrastructure/` (custom `WebApplicationFactory`).

---

## 8. Roadmap — "What Can Still Be Built"

Items collected from `memory-bank/progress.md`, in-code TODOs, and stub jobs:

### Functional
- **Finish `NewsJobs.ExecuteAsync`** — currently logs only. Needs: weekly content aggregation → `Page` creation → Telegram/Discord publishing.
- **Products & Sponsors admin UI** — backend complete, SPA wiring in progress (see Progress doc).
- **Bulk operations UI** — extend `VideosController` batch endpoints with progress/streaming responses.
- **Refresh tokens / shorter JWT expiry** — currently single 24 h JWT (see [docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md §Future](../docs/AUTHENTICATION_SECURITY_IMPROVEMENTS.md)).
- **Argon2id password hashing** for new users (currently PBKDF2-SHA256 100k).
- **Per-key quota analytics** on top of `IApiKeyRateLimitingService` (persist usage to MongoDB).
- **Configurable cron for `news-job`** (mirror what `youtube-sync-job` does with `YouTubeSyncCron`).
- **Migrate `Product` → `DigitalProduct`** and retire the legacy `ProductsController`.

### Operational
- **Wire `VITE_VAPID_PUBLIC_KEY`** in SPA `.env` for Web Push.
- **Comprehensive API docs** — Swagger is enabled but lacks XML comments on most controllers; add `<GenerateDocumentationFile>` and `IncludeXmlComments(...)`.
- **CSP headers + tighter CORS** in production.
- **Test coverage uplift** from ~70 % → 85 % (target tracked in `memory-bank/progress.md`).
- **Database query optimization** + indexes audit on MongoDB collections.
- **Monitor failed login attempts** (`LoginAttempt` data is captured — surface alerts).

### Architectural
- Externalize the mock dataset into a fixture project so seeds aren't shipped with the API binary.
- Split the Shooting ITA vertical into its own ASP.NET project once the surface grows.
- Replace `[ApiKeyAuth]` polling with proper ASP.NET `AuthorizationPolicy` (already partially done — handler exists, just needs uniform `[Authorize(AuthenticationSchemes = "ApiKey")]`).

---

## 9. Appendix — Files Cheat Sheet

| Need to… | Look at |
| -------- | ------- |
| Add a new endpoint | Create a controller in [Controllers/](Controllers/) extending `ApplicationControllerBase`. |
| Add a new entity | Add POCO in `MorWalPizVideo.Models/Models/`, define `IxxxRepository` + Mongo + Mock impls in `MorWalPizVideo.Domain`, register both in `Program.cs`. |
| Add a recurring job | Drop a class in [Jobs/](Jobs/) and register it through the injected `IRecurringJobManager` in `HangfireRecurringJobRegistration`. |
| Protect with an API key | Decorate the action or controller with `[ApiKeyAuth]`. |
| Allow anonymous access | Add `[AllowAnonymous]` on the action (the base class enforces `[Authorize]`). |
| Add a health probe | Extend `HealthCheckService.ConfigureHealthChecks` and tag with `live` / `ready` / `startup`. |
| Add a feature flag | Add to `FeatureManagement` in appsettings and the `MyFeatureFlags` constants. |
