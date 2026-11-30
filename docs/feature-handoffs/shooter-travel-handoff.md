# Feature Handoff — Shooter Booking (match-trip companion app)

## Status
- **Draft** — awaiting user review. Not approved for implementation.

## Summary

A new React workspace, `frontend/shooter-booking.client`. It is
served at `https://booking.morwalpiz.com` and uses the
existing `MorWalPizVideo.ServerAPI` through the same public-account cookie
transport as Shooter Workshop. The app helps travelling sport shooters with four
problems: **where to sleep**, **where to eat**, **what to know about a shooting
range**, and **who to share a ride with** to a match. The home page is a
dashboard of four cards. Each card opens a section sub-app. Each section is a
community knowledge base. The app does not handle bookings, track locations, or
broker car capacity. Contact between shooters happens off-platform through the
social handles that each user publishes.

The workspace name and Booking hostname are decided. `api/v1/travel` is a
proposed internal API prefix. Despite the workspace name,
there is no reservation or booking functionality.

---

## Outcome

### Requested
- Create a new app in the current stack. It copies the Workshop login,
  registration, account-mail pages, profile, navbar/shell, layout, i18n, and
  appearance handling.
- Use the same ServerAPI and public-account credentials as Workshop, with a
  separate Booking browser session. Keep Workshop and the public site's login
  flows unchanged; cross-site single login is deferred to a separate session.
- **Night allocation**: a shared glossary of lodgings with ratings and hints.
  It is not a reservation system.
- **Food**: the same model for restaurants.
- **Shooting range feedback**: general tips ("improve this", "bring that",
  "good spot"). Ranges that are close to each other must be able to share
  nearby knowledge.
- **Transportation**: the user declares an intention to attend a match. The
  intention holds the user's turn hours, planned arrival and departure times,
  a coarse starting area, and a role (drive or accept a ride, default both).
  Other attendees discover each other and contact the user through social
  handles: Facebook, Instagram, or a WhatsApp *username* only. Phone numbers
  are never collected. The user can withdraw the intention.
- An AI model ("microsoft-decision-1", provided by the user) reduces duplicate
  matches.
- BackOffice administrators review user reports in the Platform section and
  can hide and restore reported content. Reporting alone does not hide it.
- The UI/UX must be clear and simple.

### Assumptions
- A1. Every section requires a signed-in public account. Write actions also
  require a confirmed email. Nothing is anonymous (see Risk R1).
- A2. The UI uses the same culture model as Workshop: `it-IT` is the default
  and `en-GB` is secondary.
- A3. The app is online-only. The Workshop offline outbox, IndexedDB snapshots,
  and service worker are **not** copied (see Proposed Design §1).
- A4. Reported content remains visible until an administrator hides it;
  hide is reversible and permanent deletion is out of scope. Reports remain
  available to authorized administrators. No AI content moderation.
- A5. The model connection is Azure OpenAI/Semantic Kernel, supplied via
  configuration. Verify the specific deployment's API and JSON response
  support before enabling it; the model name alone does not prove these.
- A6. The supplied ServerAPI is
  `https://morwalpiz-serverapi.azurewebsites.net/`; Booking follows Workshop's
  same-origin proxy pattern rather than changing the existing login topology.

### Corrections and improvements to the initial idea (for your review)
1. **Model ranges as geographic anchors, not as parents.** Lodgings and
   restaurants have their own coordinates. A range page shows (a) places
   explicitly linked to that range **and** (b) places within a radius of that
   range (default 25 km, adjustable). If two ranges are close, each one sees
   the other's places automatically. Nothing is duplicated and no "parent"
   is forced. This solves your "two close ranges" concern directly.
2. **Use a match-first context.** Shooters think "I'm going to match X". The
   dashboard should have an optional "My next match" strip based on the user's
   intentions. Each of the four cards then deep-links already filtered to that
   match's range. There are still four cards and no extra complexity.
3. **Treat the safety of what is published as a first-class concern.** A public
   list of "places where armed shooters sleep", combined with "who is away from
   home and when", could serve as a theft-targeting map. Mitigations:
   authenticated-only reads; no stay dates on lodging reviews; the
   "weapon-friendly / secure parking" attributes are worded neutrally; intention
   details and contact handles are visible **only to other attendees of the
   same match**; the starting area is coarse; intentions are purged
   automatically after the match.
4. **Add an "I'm organized" status next to "remove".** When a user has found a
   ride, they can mark the intention as organized. It disappears from matching
   but is kept for their own history until it expires. Deleting is still
   available.
5. **Contact handles need consent and scoped visibility.** Handles are shown
   only when the owner turns on "show my contacts to fellow attendees", and only
   on intentions for matches the viewer also attends. The server rejects
   phone-number-shaped values.
6. **Deduplicate in layers, with AI as advice only.** First, deterministic
   normalization and a unique key. Second, a candidate list ("is it one of
   these?") before creation. Third, the AI ranks the candidates. The AI never
   merges or blocks on its own. Ranges get the same treatment, because they
   carry the same duplicate risk as matches.
7. **Store times as local match time.** Turn, arrival, and departure times are
   local clock values (`HH:mm`) on a match date in the match's time zone
   (default `Europe/Rome`). This avoids UTC and daylight-saving surprises for
   events that are only ever discussed in local time.
8. **Ratings use structure plus free text.** A 1–5 overall rating, a few
   section-specific tags (lodging: quiet, secure parking, shooter-friendly host,
   price band; food: group-friendly, late opening, price band, near range), and
   a comment. Each account has one review per place, which it can update.
   Range feedback consists of several short typed tips (Improve / Bring /
   Good to know / Positive).

---

## Current Evidence

| Fact | Evidence |
| --- | --- |
| The Workshop SPA is a standalone Yarn workspace on React 19, React Router 7, Bootstrap, and the shared packages | [package.json](../../frontend/shooter-workshop.client/package.json), [frontend/package.json](../../frontend/package.json) workspaces list |
| Workshop routes use lazy `Component`/`loader`/`action` modules under a protected `AppShell` | [routes/config.tsx](../../frontend/shooter-workshop.client/src/routes/config.tsx) |
| Auth is a cookie session through `@morwalpizvideo/services` public-account functions; the token never reaches JS | [AuthProvider.tsx](../../frontend/shooter-workshop.client/src/auth/AuthProvider.tsx), [publicAccountService.ts](../../frontend/fe-packages/services/src/publicAccountService.ts) |
| The Workshop AuthProvider and AppShell are tightly coupled to offline storage, sync, install prompt, and the capability wizard | [AppShell.tsx](../../frontend/shooter-workshop.client/src/layouts/AppShell.tsx) imports `offlineStore`, `CapabilityWizard`, `InstallPrompt`, `offlineAction` |
| The account "site" is a closed set `"workshop" \| "public-site"` | [publicAccount.ts](../../frontend/fe-packages/models/src/publicAccount.ts); `PublicAccountController.Register`/`Login` site checks in [PublicAccountController.cs](../../MorWalPizVideo.ServerAPI/Controllers/PublicAccountController.cs) |
| Mail links resolve the site origin from a hard-coded switch and require exact origins | `AccountMailOptions.GetOrigin` / `HasValidOrigins` in [AccountMailDelivery.cs](../../MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs); `PublicAccount:Mail:WorkshopOrigin` in ServerAPI `appsettings.json` |
| The credentialed CORS policy `public-account` lists exact origins, including `workshop.morwalpiz.com` | [ServerAPI Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs) CORS block |
| Account cookies omit the Domain attribute and are host-only; CSRF compares an HttpOnly cookie to the returned header token | [PublicAccountAuthentication.cs](../../MorWalPizVideo.MvcHelpers/Authentication/PublicAccountAuthentication.cs), [PublicAccountController.cs](../../MorWalPizVideo.ServerAPI/Controllers/PublicAccountController.cs) |
| Workshop's same-origin proxy and the public site's direct API do not share a browser cookie host. The documented direct production API is an `azurewebsites.net` host, not a same-site `morwalpiz.com` host | [deployment.md](../architecture/deployment.md), [nginx.conf.template](../../frontend/shooter-workshop.client/nginx.conf.template) |
| The shared account transport includes credentials, resolves its base URL from runtime/build configuration, and caches CSRF tokens per API base | [apiTransport.ts](../../frontend/fe-packages/services/src/apiTransport.ts), [publicAccountService.ts](../../frontend/fe-packages/services/src/publicAccountService.ts) |
| Feature controllers use `[EnableCors("public-account")]`, `[Authorize(AuthenticationSchemes = PublicAccountSecurity.Scheme)]`, a per-mutation CSRF check (`PublicAccountSecurity.HasValidCsrf`), and `AccountId()` taken from `ClaimTypes.NameIdentifier` | [WorkshopController.cs](../../MorWalPizVideo.ServerAPI/Controllers/Workshop/WorkshopController.cs) |
| The fallback authorization policy requires an authenticated user | ServerAPI `Program.cs` `AddAuthorization` |
| The Workshop domain is a single service plus a generic account-scoped repository (Mongo + mock) and a feature-owned index manifest | [WorkshopRepository.cs](../../MorWalPizVideo.Domain/Workshop/WorkshopRepository.cs) (`IWorkshopRepository`, `WorkshopMockRepository`, `WorkshopMongoIndexes`) |
| Feature index manifests are applied by the BackOffice central non-blocking index operations | `MongoIndexOperationsService` consumes `WorkshopMongoIndexes.Manifest` in [MongoIndexOperationsService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs); covered by `MongoIndexOperationsTests` |
| `PublicAccount` is a shared Mongo record; additive fields use read-tolerant defaults (e.g. `WorkshopCapabilityGuideSeenVersion = 1`) | [PublicAccount.cs](../../MorWalPizVideo.Models/Models/PublicAccount.cs); [ADR-018](../architecture/adr/ADR-018-public-account-boundary.md) |
| Profile updates use targeted fields and a separate monotonic endpoint for the guide marker | [shooter-workshop.md](../architecture/shooter-workshop.md) "capability wizard" paragraph; `PublicProfileController` |
| Feedback submission only accepts `Application == "Workshop"` | [FeedbackService.cs](../../MorWalPizVideo.Domain/Feedback/FeedbackService.cs) |
| The BackOffice Platform menu already contains Feedback, with permission-gated list and detail routes | [adminMenu.ts](../../frontend/back-office-spa/src/layouts/adminMenu.ts), [FeedbackController.cs](../../MorWalPizVideo.BackOffice/Controllers/FeedbackController.cs), [global-feedback.md](../features/global-feedback.md) |
| Blog comment moderation uses a separate privileged BackOffice endpoint, revision checks and actor attribution; public API and administrative API are distinct hosts | [BlogInteractionsController.cs](../../MorWalPizVideo.BackOffice/Controllers/BlogInteractionsController.cs) |
| ServerAPI already has an AI integration: Semantic Kernel `IChatCompletionService` (Azure OpenAI config) with an `Unavailable…` fallback in mock mode, plus JSON-only response parsing | ServerAPI `Program.cs`, [AskModerationProvider.cs](../../MorWalPizVideo.ServerAPI/Services/AskModerationProvider.cs), [AskModeration.cs](../../MorWalPizVideo.Domain/AskModeration.cs) |
| BackOffice has a gateway abstraction with timeout and a deterministic fallback | [AiModelGateway.cs](../../MorWalPizVideo.BackOffice/Services/Ai/AiModelGateway.cs) (`IAiModelGateway`, `DeterministicAiModelGateway`) |
| A `Competition` entity exists (Shooting ITA: admin-curated, with stages and evaluations), but it is not community-created | [Competition.cs](../../MorWalPizVideo.Models/Models/Competition.cs) |
| `MorWalPizVideo.ShootingRange` is a separate SQL Server, multi-tenant booking product for range operators. It is unrelated to community range knowledge | [ShootingRange Program.cs](../../MorWalPizVideo.ShootingRange/Program.cs) |
| Local orchestration: AppHost registers each SPA with `AddJavaScriptApp`, `ASPNETCORE_URLS` → ServerAPI, and a fixed port (Workshop 5179) | [AppHost Program.cs](../../MorWalPizVideo.AppHost/Program.cs) |
| Production Workshop uses an nginx same-origin `/api/` reverse proxy so the cookie stays first-party | [nginx.conf.template](../../frontend/shooter-workshop.client/nginx.conf.template), ADR-018 |
| CI and deploy: the workspace matrix and image list in `ci.yml`; Workshop has a dedicated deploy workflow | [.github/workflows/ci.yml](../../.github/workflows/ci.yml), [deploy-shooter-workshop-client.yml](../../.github/workflows/deploy-shooter-workshop-client.yml) |
| Design context: no `DESIGN.md`/`PRODUCT.md` for Workshop; brand context is in `morwalpizvideo.client/DESIGN.md`; Workshop tokens are in [shooter-workshop.md §13](../architecture/shooter-workshop.md) | glob result |

---

## Proposed Design

### 0. Account and session boundary

Booking reuses the existing public-account identity, registration, login and
session service. Existing public accounts can sign in with the same credentials,
but signing in to Workshop or the public site does not sign in to Booking.
Booking login creates a separate server session and host-only HttpOnly cookie;
logging out of Booking revokes that session, not the other sites' sessions.

Use the Workshop production pattern: browser calls to Booking's same-origin
`/api/` proxy reach `https://morwalpiz-serverapi.azurewebsites.net/`; the
browser sees `booking.morwalpiz.com` as the cookie host. Preserve CSRF,
secure-cookie and no-store semantics, exact-origin CORS for any explicitly
supported direct mode, and no browser-readable session token. Verify proxy
forwarding and HTTPS with real-browser evidence. Add Booking to the account
mail site allowlist and exact-origin configuration without altering existing
origins or their mail availability.

Do not migrate Workshop or the public site's cookies, transport, configuration,
or offline behavior. A shared login, custom API alias, parent-domain cookie,
and SSO migration are outside this handoff and require separate approval.

### 1. Frontend application (`frontend/shooter-booking.client`)

**Copy, then trim.** Workshop's shell and account pages are app-local, so this
follows your "copy" instruction. Copy these:

- `auth/AuthProvider.tsx`, **with all offline-store branches removed**. Keep
  `session/loading/error/refresh/login/logout/updateSession`.
- Routes `AccountLogin`, `AccountRegister`, `AccountMail` (forgot/reset/check/
  confirm), `AccountProfile`, and `AccountLegalRedirect`. Change every `site`
  value to the new `"travel"` site.
- `layouts/AppShell.tsx`, reduced to: brand, `LanguageSelector`,
  `AppearanceSelector`, profile link, sign-out, desktop navigation plus a mobile
  bottom navigation for the four sections, `AccountEmailNotice`, and `Outlet`.
  **Remove** the offline fetcher, sync alerts, capability wizard, and install
  prompt.
- `i18n.tsx`, `i18n-formatters.ts`, `components/LanguageSelector.tsx`,
  `components/States.tsx`, `components/WorkshopForm.tsx` (rename to
  `TravelForm`), `main.scss` tokens, `viteServerConfig.ts` (new standalone
  port), `vite.config.ts`, `vitest.config.ts`, the `tsconfig*` files,
  `index.html`, `Dockerfile`, and `nginx.conf.template` (preserve no-store
  account routes and Workshop-style same-origin `/api/` proxy to ServerAPI).
- `components/feedback/FeedbackProvider.tsx`, only if module M1-d is accepted.

**Do not copy:** `services/offline*`, `routes/offlineAction.ts`,
`services/installPrompt.ts`, `CapabilityWizard`, the service worker/PWA
manifest, or any Workshop domain routes.

**Route map** (React Router data routes, colocated `loader.ts`/`action.ts`,
fetcher submissions, deferred `Await` regions as in Workshop):

| Path | Purpose |
| --- | --- |
| `/` | Dashboard: four section cards plus an optional "My next match" strip |
| `/ranges`, `/ranges/:rangeId` | Range search; range detail shows tips and, as tabs, nearby lodging and food |
| `/lodging`, `/lodging/:placeId` | Lodging list (filter by range/match context or text) and detail with reviews |
| `/food`, `/food/:placeId` | Same as lodging, with type `Food` |
| `/rides`, `/rides/matches/:matchId` | "My matches" list, find/create a match wizard, match board (attendees, compatibility) |
| `/account/*`, `/privacy`, `/terms`, `/cookie-policy` | Copied account and legal routes |
| `/account/profile` | Copied profile **plus** a contact-handles panel |

**Query-string context.** `?range=<id>` / `?match=<id>` carry the match-first
context between cards. The context is URL state only, with no global store.

**UX principles.** Mobile-first: users open this on the road. Every list has a
single primary action ("Add a place", "I'm going to this match"). Creation is a
short dialog that uses the shared layout `Dialog`. The duplicate check appears
inline as "Did you mean…?" cards before the final confirmation.

### 2. Backend (ServerAPI + Domain + Models + Contracts)

The backend follows the Workshop vertical exactly: Models → Domain service and
repository (Mongo + mock) → Contracts DTOs → a ServerAPI controller with the
public-account scheme, `public-account` CORS, and CSRF on mutations.

**Collections** (new `DbCollections` constants, all prefixed `travel`):

| Collection | Content |
| --- | --- |
| `travelRanges` | Name, `normalizedName`, address text, `location` GeoJSON point (optional), region/province, aliases, `createdByAccountId`, revision, `mergedIntoId` (for future merges) |
| `travelRangeTips` | `rangeId`, `accountId`, type (Improve/Bring/GoodToKnow/Positive), text (≤ 1000), `createdAt`, `updatedAt`, `reportCount` |
| `travelPlaces` | Type (Lodging/Food), name, `normalizedName`, address text, `location` (optional), `linkedRangeIds[]`, optional website URL, aggregated `stats` (avg, count, tag counts), `createdByAccountId`, revision |
| `travelPlaceReviews` | `placeId`, `accountId` (unique pair), rating 1–5, tags[], comment (≤ 2000), timestamps, `reportCount`. **No stay dates** |
| `travelMatches` | `rangeId`, name, `normalizedName`, `startDate`, `endDate`, discipline (optional: IPSC/IDPA/other), `timeZone`, `dedupeKey`, `createdByAccountId`, optional `competitionId` (future link to Shooting ITA `Competition`) |
| `travelIntentions` | `matchId`, `accountId` (unique pair), role (Drive/Ride/Either; default Either), `turnDate`, `turnStart`/`turnEnd`, `arriveBy`, `leaveAfter` (local `HH:mm`), `startArea` text + `normalizedStartArea` + optional coarse point, notes (≤ 500), status (Active/Organized), `expiresAt` |
| `travelReports` | Target kind/id, reporter account, reason, created time, review status, revision and moderator audit fields. Unique per reporter and target; no TTL in v1 pending a retention decision |

**Account contact handles.** These are an additive field on `PublicAccount`:
`contactHandles` (a list of `{ platform: Facebook|Instagram|WhatsApp, handle }`,
at most one per platform) and `shareContactsWithAttendees` (bool, default
false). They are written only through a new **targeted** account-domain method
and endpoint, following the capability-guide precedent, so profile updates
cannot overwrite them. The method validates per-platform handle syntax and
rejects phone-like values: mostly digits, a leading `+`, or `wa.me/<digits>`
shapes. These fields are exposed **only** in travel attendee projections, never
in `PublicAccountSummaryContract`, except to the owner. The owner's view comes
from a dedicated `GET` on the same endpoint.

**Proximity.** A `2dsphere` index on `travelRanges.location` and
`travelPlaces.location`. The range-detail read returns places where
`linkedRangeIds` contains the range **or** `location` is within *R* km of the
range's point. Results are de-duplicated and sorted by distance, then rating.
Places and ranges without coordinates still work through explicit links and
text search. The user accepted device position or a pasted maps link without
external geocoding. Request device permission only on explicit action and make
clear that this records the place, not the user's home or a live location.
Extract coordinates only from supported, explicit coordinate-bearing HTTPS map
URLs; do not follow redirects or fetch user-supplied URLs. Reject unsupported,
shortened or ambiguous links with a clear error and allow manual latitude and
longitude entry or an explicit range link instead. Confirm the point before
saving; do not claim all map links can be parsed.

**Match and range deduplication (`TravelEntityResolver` in Domain).**
1. *Normalize*: case-fold, strip diacritics/punctuation/stop words
   ("gara", "match", "trofeo" kept as configurable lists), collapse whitespace,
   and normalize ordinals and years.
2. *Deterministic key*: matches use `rangeId + startDate + normalizedName`;
   ranges use `normalizedName + region` only as a candidate lookup. A unique index on the match
   `dedupeKey` catches the exact case and returns 409 together with the existing
   entity.
3. *Candidates*: a bounded query (same range, ±3 days; or same region for
   ranges; plus a text/trigram-like token overlap) returns at most 8 candidates.
4. *AI advice*: an `ITravelMatchAdvisor` receives the user's typed input and the
   candidates **as data**. It must return strict JSON: `{ candidateId | null,
   confidence, reason }`. The `candidateId` must belong to the supplied set.
   Anything else is discarded. The call has a hard timeout (e.g. 4 s), is
   controlled by a feature flag, and falls back to deterministic ranking. The
   UI presents the result as "Probably the same as X — join it?". The user can
   still create a new entity, except when the deterministic key collides.
   The same user-confirmed flow applies to user-created ranges: the advisor
   evaluates bounded range candidates including case and slightly different
   names; it does not autonomously merge or prevent creation. Exact-name keys
   are not sufficient to establish identity for distinct ranges in one region:
   surface collisions for confirmation rather than force a merge.
   If the advisor is unavailable or times out, explicitly tell the user that
   AI checking is unavailable and show deterministic candidates; do not imply
   that a semantic check succeeded.

The preflight endpoint is `POST travel/matches/resolve` (and
`travel/ranges/resolve`). It returns candidates plus advice and never writes.
The create endpoint re-runs the deterministic check server-side.

**AI integration.** Put a new `ITravelMatchAdvisor` interface in Domain, with
`Unavailable`/deterministic and model-backed implementations in ServerAPI
`Services/`. Register the model-backed implementation only when the feature flag
and configuration are present, using the existing Azure OpenAI/Semantic Kernel
configuration and Ask moderation pattern. The user will supply the model
deployment through configuration. Do **not**
reuse the Ask `IChatCompletionService` singleton if "microsoft-decision-1"
runs on a different endpoint or deployment. Give it its own keyed registration
and configuration section (`Travel:MatchAdvisor:*`). Secrets come from Key
Vault/App Service settings only. Confirm deployment protocol and structured
response support against the real configured model before release; the model
name alone proves neither. Send only bounded range/match names and context,
never contacts, ride details, or other private fields. Log the outcome
(hit/miss/timeout/invalid) without logging user text.

**Ride matching (read model, no algorithm service).**
`GET travel/matches/{id}/board` returns the caller's own intention and the
other **active** intentions. Each intention has a computed `compatibility`:
- role complement (a driver and a rider score higher than two riders);
- start-area match: same normalized area, or distance below a threshold when
  points exist;
- time-window fit: `arriveBy` and `leaveAfter` within ±60 min, and the same
  `turnDate`.

The board sorts by compatibility and shows contact handles only when
`shareContactsWithAttendees` is true **and** the caller has an active intention
on the same match. The UI groups the results into three buckets: "Best fit",
"Same area", and "Others". Contact buttons open `instagram.com/<handle>` and
`m.me/<handle>`. WhatsApp shows a copyable handle until WhatsApp username deep
links are stable.

**Lifetime.** `expiresAt` = match `endDate` + 7 days. A Mongo TTL index purges
intentions. Matches and ranges persist. Withdraw is a hard delete. Organized is
a status flag.

**Dashboard.** `GET travel/dashboard` returns four card summaries (counts only)
and the caller's next active intention, from which the match-first context is
derived.

**Controllers.** Use one `TravelController` per section under
`api/v1/travel/...` (`TravelRangesController`, `TravelPlacesController`,
`TravelMatchesController`, `TravelDashboardController`), or a single controller
if you prefer Workshop's style. The recommendation is per-section controllers
to keep files bounded. All controllers use the attribute set copied from
`WorkshopController`. Mutations require CSRF and a confirmed email. They return
`ValidationProblem` / `Conflict` / `NotFound` problem details, as Workshop does.

**Endpoints (v1).**
- Ranges: `GET ranges?query=&near=`, `GET ranges/{id}` (detail with tips and
  nearby places summary), `POST ranges/resolve`, `POST ranges`,
  `POST ranges/{id}/tips`, `PUT|DELETE ranges/{id}/tips/{tipId}` (author only).
- Places: `GET places?type=&rangeId=&matchId=&query=`, `GET places/{id}`
  (with paged reviews), `POST places`, `PUT places/{id}` (creator, with
  revision), `PUT places/{id}/reviews/mine` (upsert), `DELETE places/{id}/reviews/mine`.
- Matches and rides: `GET matches?rangeId=&from=&to=&query=`, `GET matches/mine`,
  `POST matches/resolve`, `POST matches`, `GET matches/{id}/board`,
  `PUT matches/{id}/intentions/mine` (upsert), `POST matches/{id}/intentions/mine/organized`,
  `DELETE matches/{id}/intentions/mine`.
- Account: `GET|PUT api/v1/profile/contacts`.
- Reports: `POST travel/reports`.
- Dashboard: `GET travel/dashboard`.

### 3. Platform report review and moderation

Add **Platform → Shooter Booking reports** to the existing BackOffice sidebar,
with a paginated, filterable list and detail screen following the Feedback
route/loader/action and React Bootstrap patterns. Show target type, safe
content preview, reason, reporter, received time, current visibility, review
state and moderation actor/time. Reports remain visible to authorized staff,
including resolved/dismissed entries; filters must not silently erase them.
Render submitted text as text, not HTML. Show an explicit missing/deleted or
expired target state rather than a broken link; do not expose social handles,
private contact details or unrelated Workshop data to report viewers.

Reporting **never automatically hides** the target. An authorized manager can
choose **Hide content** or **Keep visible / dismiss report**, with a
confirmation for hiding. A hidden target remains in the admin detail view and
may be restored; it is excluded from user reads, search, dashboard counts,
nearby results, match boards and review aggregates immediately. Use a
server-controlled visibility field separate from report status, and never allow
author edits to unhide it. V1 supports reversible hide/restore only; permanent
administrative deletion is out of scope. Existing author deletion and retention
expiry remain separate operations and may still make content unavailable.

Support reports for user-created ranges, places, range tips, place reviews,
matches and ride intentions. On hidden ranges or matches preserve dependent
records and references: do not cascade-delete; prevent new use through the
hidden parent and show an unavailable state to affected owners without exposing
other people’s data. A hidden intention is absent from the board and cannot
expose contacts. Existing deletion/expiry of an intention leaves its report
reviewable with a missing-target state. Hiding a review excludes it from both
the list and aggregate count/rating; restoring it restores those projections.
Use authoritative visibility-filtered reads or a concurrency-safe,
reconcilable aggregate strategy; do not update a counter and hide separately
with no recovery mechanism.

The ServerAPI owns authenticated report intake; BackOffice owns the
platform-global administrative list/detail and moderation mutations, using
the same Mongo database through Domain repositories (no API-to-API project
reference). Add dedicated `travelreports.view` and `travelreports.manage`
permissions, with manage implying view via the existing permission expander;
grant them only to reviewed administrator groups. Apply the server-side
permission checks as well as SPA navigation and route guards; no channel scope
or public-account role grants administrative access. Keep authenticated unsafe
BackOffice cookie calls behind its existing CSRF boundary. Require revisions on
moderation, return a conflict on stale state, and record moderator ID, time,
action and prior/new visibility. Repeat identical decisions safely; concurrent
author deletion or expiration returns a clear target-unavailable result.
Admin responses are no-store. Log identifiers and outcomes, not submitted text.

Proposed administrative API: BackOffice `GET /api/v1/travel-reports` and
`GET /api/v1/travel-reports/{id}` for authorized viewers, and a
revision-checked `PUT /api/v1/travel-reports/{id}/moderation` for authorized
managers. Report status and target visibility are distinct. If a target is
hidden or restored successfully, all open reports for it remain visible and
can be individually reviewed. Persist moderation decisions reliably: do not
report success after updating only the report or only the target. Use an atomic
target transition as the source of truth with an idempotent audit/review
update and explicit recovery of partial failures, or a supported transaction.

### Alternatives considered
| Alternative | Why not (now) |
| --- | --- |
| Reuse the Shooting ITA `Competition` for matches | It is admin-curated, carries stages/evaluations, and is owned by a different product. Community-created rows would pollute it. An optional `competitionId` link keeps a future bridge open |
| Range as the parent of places | This fails your "close ranges" case and duplicates entries. Geo proximity plus optional links handles it |
| Put the feature in the `MorWalPizVideo.ShootingRange` service | That service uses SQL Server, is multi-tenant, and is operator-facing, with different auth. It would break the "same infrastructure as Workshop" requirement |
| Extract a shared `@morwalpiz/layout` account shell now | This would be the second consumer, so extraction is justified. However, it means refactoring Workshop during this feature. It is deferred as debt TD-1 |
| AI auto-merge | Silent wrong merges would corrupt ride boards. Advice-only is safer |
| Shared login or parent-domain session cookie | Deferred by the user; Booking uses its own host-only session without changing existing sites |

---

## Impacted Projects

| Project | Reason |
| --- | --- |
| `MorWalPizVideo.Models` | Travel entities, moderation visibility and audit fields, permission keys, collection constants, additive account contacts |
| `MorWalPizVideo.Domain` | Travel service, repository + mock, resolver, moderation and permissions, index manifest; account contacts; optional feedback allowlist |
| `MorWalPiz.Contracts` | Travel, moderation and contacts DTOs |
| `MorWalPizVideo.ServerAPI` / `MorWalPizVideo.MvcHelpers` | Travel controllers, DI, exact-origin CORS, account/CSRF scheme verification, mail site origin, advisor configuration and implementation |
| `MorWalPizVideo.BackOffice` | Permission-gated platform-wide report review and moderation API, shared-store DI and index manifest. Optionally adjust global feedback application filter |
| `MorWalPizVideo.BackOffice.Tests` | ServerAPI and BackOffice report/moderation behavior, permissions, cross-host integration and index-manifest tests |
| `MorWalPizVideo.AppHost` | New `AddJavaScriptApp` resource |
| `frontend/fe-packages/models` | Travel types; `PublicAccountSite` gains `"travel"`; contact-handle types |
| `frontend/fe-packages/services` | Travel endpoints and `travelService`; contacts calls; preserve existing account/public/admin transport behavior |
| `frontend/fe-packages/layout` | Verify only (reuse `Dialog`, `TabbedWorkspace`, `AppearanceSelector`, `AccountEmailNotice`, toasts) |
| `frontend/shooter-booking.client` (new) | The application |
| `frontend/back-office-spa` | Platform report review routes, navigation, permissions, UI and tests |
| `frontend/shooter-workshop.client` | Verify only: copy source and regression-check login, proxy and offline behavior |
| `frontend/morwalpizvideo.client` | Verify only: preserve current login and public transport |
| `.github/workflows` and API hosting | Booking CI/image staging, Booking DNS/TLS and reverse proxy to existing ServerAPI |

---

## Impacted Files

### Modify
- `MorWalPizVideo.Models/Models/PublicAccount.cs`: additive `contactHandles` and `shareContactsWithAttendees`, with tolerant defaults.
- `MorWalPizVideo.Models/Constraints/DbCollections.cs`: travel collection names.
- `MorWalPizVideo.Models/Constraints/AuthorizationKeys.cs` and `MorWalPizVideo.Domain/Security/AuthorizationPermissionExpander.cs`: report-view/manage keys and directional implication; verify permission catalog and seed/access behavior.
- `MorWalPizVideo.Domain/Accounts/PublicAccountService.cs` (and its interface): targeted get/set contacts with validation.
- `MorWalPizVideo.Domain/Feedback/FeedbackService.cs` (module M1-d, optional): allow the `"Travel"` application value and persist the actual value instead of the hard-coded `"Workshop"`.
- `MorWalPizVideo.ServerAPI/Program.cs`: CORS `public-account` origin, Travel DI (Mongo/mock branches), advisor registration behind a flag, `travel-write` rate-limit policy.
- `MorWalPizVideo.ServerAPI/Controllers/PublicAccountController.cs`: accept site `"travel"` in register/login; contacts endpoints on `PublicProfileController`.
- `MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs`: `TravelOrigin`, `GetOrigin("travel")`, validity rule.
- `MorWalPizVideo.ServerAPI/appsettings.json` (+ Development): `PublicAccount:Mail:TravelOrigin`, `Travel:*` non-secret settings, feature flags.
- `MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs`: include the travel manifest.
- `MorWalPizVideo.BackOffice/Program.cs`: register the shared Travel repository
  and moderation service in both Mongo and mock branches.
- `MorWalPizVideo.AppHost/Program.cs`: register `shooter-booking` (proposed port 5181; verify free).
- `frontend/package.json`: workspace entry and `dev:shooter-booking-client` script.
- `frontend/fe-packages/models/src/publicAccount.ts` and index: `"travel"` site, contact types.
- `frontend/fe-packages/services/src/endpoints-frontend.ts`, `index.ts`: travel endpoints and exports; reuse existing account transport.
- `frontend/back-office-spa/src/layouts/adminMenu.ts`,
  `src/router/routes/lazy-index.ts`, `src/authorization/permissions.ts` and
  route guard/tests: permission-gated Platform navigation and review routes.
- Shared models/services package exports and backend endpoint definitions:
  report-review DTOs and BackOffice-transport calls.
- `MorWalPizVideo.ServerAPI/Controllers/PublicAccountMailController.cs`, account mail tests and `frontend/fe-packages/services/src/accountMailLink.ts`: verify/update all site validation and return-link handling.
- `.github/workflows/ci.yml`: workspace/test matrix, image list, build branch for the new app.

### Add
- `MorWalPizVideo.Models/Models/Travel/*`: range, tip, place, review, match, intention, report records and enums.
- `MorWalPizVideo.Domain/Travel/TravelService.cs`: section use cases, validation, ownership.
- `MorWalPizVideo.Domain/Travel/TravelRepository.cs`: interface, Mongo and mock implementations, `TravelMongoIndexes` (geo, unique, TTL).
- `MorWalPizVideo.Domain/Travel/TravelEntityResolver.cs` + `ITravelMatchAdvisor` (+ unavailable implementation).
- `MorWalPiz.Contracts/Contracts/Travel/*`: request/response DTOs, including the attendee board projection.
- `MorWalPizVideo.ServerAPI/Controllers/Travel/*`: section controllers.
- `MorWalPizVideo.BackOffice/Controllers/TravelReportsController.cs`: guarded
  platform-global report list/detail and moderation.
- `MorWalPizVideo.ServerAPI/Services/TravelMatchAdvisor.cs`: model-backed advisor.
- `frontend/fe-packages/models/src/travel.ts`, `frontend/fe-packages/services/src/travelService.ts` (+ test).
- `frontend/shooter-booking.client/**`: copied and trimmed shell plus section routes and tests.
- `frontend/back-office-spa/src/routes/travelReports/`: list and detail route
  modules, loaders, actions and focused component tests.
- `.github/workflows/deploy-shooter-booking-client.yml`: modelled on the Workshop deploy workflow; match current image-staging policy, not assumptions from workflow comments.
- `MorWalPizVideo.BackOffice.Tests/Features/Travel*Tests.cs` (+ Reqnroll features if that suite's convention applies).

### Generated/Migration
- No migration framework. New indexes are added through the central manifest; no backfill is needed (see Migration).

### Documentation
- `docs/architecture/shooter-travel.md` (new feature record), `docs/architecture/README.md` (link), `deployment.md`, `security.md` (data-exposure rules), `api-design.md` (new prefix).
- New ADR for community knowledge and ride matching: geo anchoring, advisory AI,
  attendee-scoped contact visibility, report management and moderation.
- ADR-018: document Booking's separate host-only account session and origin;
  preserve the existing public-site and Workshop boundaries.
- This handoff.

### Verify Only
- `MorWalPizVideo.MvcHelpers/Authentication/PublicAccountAuthentication.cs`
  (verify existing cookie and CSRF semantics), Workshop and public-client
  authentication and deployment configuration (unchanged),
  `frontend/fe-packages/layout`,
  `MorWalPizVideo.ServerAPI/Services/AskModerationProvider.cs` (pattern),
  `MorWalPizVideo.BackOffice` feedback list UI/filter if M1-d is accepted.

---

## Impact Matrix

| Area | Impact |
| --- | --- |
| Backend/API | ServerAPI travel/report intake; BackOffice report listing and moderation; site `"travel"` and contacts |
| Frontend/UI | New Booking SPA and BackOffice Platform report screen; existing-site login UIs unchanged |
| Database/Data | 7 new collections; additive `PublicAccount` fields; 2dsphere, unique, and TTL indexes |
| Contracts/Models | New Travel DTOs; contact DTOs kept out of the general account summary |
| Authentication/Authorization | Booking uses the shared public account with its own host-only session and CSRF; no SSO or existing-site login changes. BackOffice reports require distinct view/manage permissions and BackOffice auth/CSRF |
| Validation | Server-authoritative: length limits, rating range, enum values, `HH:mm` format, date ranges (end ≥ start, within the next 18 months), handle syntax and phone rejection, coordinate bounds, URL scheme `https` only. Client: native constraints plus accessible errors |
| Cache | Account-scoped reads and admin reports are no-store. Never serve hidden content from a cache; recompute or safely reconcile visible review aggregates. No shared output-cache tags or PWA response caching |
| Configuration/Secrets | `TravelOrigin`, CORS origin, `Travel:MatchAdvisor:{Endpoint,Deployment,TimeoutSeconds}` with the key in Key Vault only, feature flags `EnableTravel` (controller gate) and `EnableTravelMatchAdvisor`, GitHub vars `TRAVEL_API_BASE_URL` and `TRAVEL_CLIENT_APP_NAME` |
| Logging/Telemetry | Structured resolver outcomes and moderation actor/target/action/visibility audit; no user free text or handles in logs |
| Background Jobs | None. TTL index handles expiry. Aggregate review stats are recomputed synchronously on review upsert/delete |
| Deployment/Operations | Booking host and image, same-origin API proxy, BackOffice rollout, shared Mongo verification and Booking browser authentication validation |
| Backward Compatibility | Additive account data; Booking requires its own login. Existing site origins, cookie sessions and mail availability remain unchanged |

---

## Reuse Opportunities
- **Public-account stack**: `PublicAccountSecurity` scheme/CSRF, `accountApiService`, `getPublicAccountSession`/`login`/`register`/mail functions, `AccountEmailNotice`, account-mail routes.
- **Workshop controller and repository shape**: attribute set, `AccountId()`/`HasCsrf()` helpers, `WorkshopValidationException`→`ValidationProblem` mapping, revision-guarded replace, mock-scenario repository pattern, index-manifest record type.
- **Layout package**: `Dialog`, `TabbedWorkspace`, `AppearanceSelector`, toast notifications, theme tokens.
- **BackOffice Platform**: reuse Feedback's permission-filtered sidebar, route
  loaders/actions, pagination, revision conflicts and no-store API patterns;
  keep content reports separate from the existing global feedback collection.
- **AI**: the Ask moderation provider pattern (strict JSON, defensive parse, unavailable fallback) and the BackOffice gateway timeout pattern. Do not add AI content moderation in v1.
- **Test infrastructure**: `ServerApiWebApplicationFactory`, `PublicAccountTestFlow`, `MongoIndexOperationsTests` manifest assertions, Workshop Vitest route helpers and `test/setup.ts`.
- **Deployment**: Workshop Dockerfile, nginx template, deploy workflow, and the `build-container-image` action.

---

## Risks

| Rank | Risk | Cause / surface | Mitigation | Verification signal |
| --- | --- | --- | --- | --- |
| High | Physical-security exposure | Lodging data plus intentions reveal where armed shooters are and when homes are empty | Auth-only reads; no stay dates; coarse start area; attendee-scoped intentions and contacts; TTL purge; neutral wording | Tests: a non-attendee gets no handles or intention details; an anonymous user gets 401 on every travel endpoint |
| High | Booking authentication or cross-origin exposure | The API hostname is cross-site and proxy/cookie settings may be misconfigured | Booking same-origin proxy, host-only cookie, exact CORS and CSRF; no existing-site transport changes | HTTPS browser verifies Booking login/logout, cookie flags and rejected untrusted origins; existing-site sessions still work independently |
| High | Personal data and phone leakage | Free-text handles and notes | Handle syntax validation plus phone rejection; notes length cap; opt-in sharing; contacts excluded from the general summary | Negative tests with `+39…`, `wa.me/39…`, and digit-only handles |
| Medium | Duplicate matches/ranges | Free-text creation | Layered resolver; unique `dedupeKey`; preflight UI | Tests for case/diacritic variants that collide; resolver returns the existing candidate |
| Medium | AI misuse or failure | Prompt injection in user text; latency; outages | Data-only prompt, strict schema, candidate-id whitelist, timeout, flag, deterministic fallback | Tests: invalid or foreign IDs are discarded; a timeout falls back; mock mode uses the unavailable advisor |
| Medium | Abusive or defamatory UGC | Reports do not automatically hide content | Report flow, rate limits and permission-gated Platform review/hide with assigned staff | Report-to-hide browser walkthrough, permission tests and visible-until-hidden behavior |
| High | Hidden content leaks or review aggregates diverge | Reported content is referenced across routes and derived statistics | Server-authoritative visibility filtering, no-store reads, concurrency-safe aggregate/reconciliation, preserve references and audit | List/detail/search/nearby/board/aggregate tests before and after hide and restore, including concurrent edits |
| Medium | Mail and site regression | Extending `HasValidOrigins` | Allow `TravelOrigin` to be empty, which disables travel mail only, or deploy configuration first | Existing `PublicAccountMailTests` stay green; travel-site mail test |
| Medium | Geo index operations | 2dsphere through the generic manifest; documents with a null `location` | Store `location` only when present (omit the field rather than null); verify the manifest/apply path supports non-numeric key specs | `MongoIndexOperationsTests` for the travel manifest; `$geoNear` query test against real Mongo or documented mock behavior |
| Low | Copied-shell drift | Two app-local copies of the account shell | Debt TD-1; copy only the trimmed subset | Both apps' account tests pass |
| Low | Local time ambiguity | Multi-day matches, DST | Local `HH:mm` plus `turnDate` plus `timeZone` | Validation tests for invalid times and a `turnDate` outside the match range |

---

## Technical Debt
- **TD-1 Duplicate account shell** (Workshop and Travel). Not blocking. Defer: extract a shared account-routes/auth-shell module into `@morwalpiz/layout` (or an account package) after Travel ships, because two consumers will then exist.
- **TD-2 Hard-coded site and application switches** (`site is "workshop" or "public-site"`, `GetOrigin` switch, Feedback `"Workshop"`). This must be touched now. Isolate it: add `"travel"` minimally. A table-driven site registry is a follow-up.
- **TD-3 `HasValidOrigins` exact-match rule.** Touched now. Keep exact-origin semantics; do not loosen it into pattern matching.
- **TD-4 Community moderation surface.** Address now: the user requested a
  Platform review layout and administrator hide/remove workflow.
- **TD-5 Workshop docs/handoff sprawl.** Not related; leave as is.

---

## Implementation Roadmap

Modules are dependency-ordered. Each ends at a validation gate. The implementer
stops at the end of the accepted module set. M3's deterministic resolver is
an internal milestone, not completion of the requested model-backed range
deduplication; M6 and its compatibility/quality gate are required for the
full requested release.

**M0 — Decisions and documentation scaffold**
1. Verify model deployment compatibility. Draft the feature ADR and
   `docs/architecture/shooter-travel.md`; update ADR-018 for the additional
   independent Booking account origin.
   *Gate:* user approval of the ADR.

**M1 — Platform enablement (account site, contacts, config)**
2. a. Models/Contracts/Domain: additive `PublicAccount` contact fields; targeted service method with validation; contacts DTOs.
   b. ServerAPI: site `"travel"` in register/login validation; `TravelOrigin` in mail options (empty means travel mail is unavailable, while the other sites are unaffected); CORS origin; contacts endpoints with CSRF; feature flag `EnableTravel`.
   c. Shared frontend: `PublicAccountSite` gets `"travel"`; contacts types and service calls. Preserve existing account/public/admin transport and both existing sites' authentication configuration.
   d. *(Optional)* Feedback allowlist gets `"Travel"`, persisting the actual value; verify the BackOffice feedback list filter.
   *Gate:* existing PublicAccount, PublicAccountMail, Feedback, Workshop and public-client tests/builds green. New tests: site registration/mail, contacts validation and exclusion from summaries. Verify original sites' sessions, account mail and Workshop offline behavior remain unchanged.

**M2 — Frontend scaffold**
3. Create `shooter-booking.client` by copying and trimming per Design §1. Add the workspace and dev script, AppHost resource, CI matrix entries, Dockerfile/nginx, and deployment workflow consistent with current image-staging policy. Dashboard with four static cards; profile contacts panel.
   *Gate:* app tests (login redirect, sign-out, account routes use site `"travel"`, contacts form validation), build and real HTTPS Booking proxy/cookie/CSRF validation. Verify same credentials work independently on Booking and Workshop and Booking logout leaves the Workshop session valid. Impeccable `shape` brief agreed before section UIs.

**M3 — Ranges and range tips**
4. Backend: range and tip models, repository + mock, deterministic resolver (ranges), indexes (candidate lookup, 2dsphere, `rangeId`), controller endpoints, `travel-write` rate limit, confirmed-email guard. Similar names in one region are candidates, not a uniqueness constraint on real-world identity.
5. Frontend: `/ranges` search, resolve-then-create dialog, detail with typed tips and author edit/delete.
   *Gate:* behavior tests for CRUD, ownership 403/404, CSRF 403, unconfirmed-email rejection, similar range suggestions, distinct similarly named ranges, and manifest tests.

**M4 — Lodging and food**
6. Backend: places, reviews (unique per account), stats recompute, proximity read (links ∪ radius), reports endpoint.
7. Frontend: `/lodging` and `/food` lists sharing a component with type-specific tags, detail, and a review upsert dialog; range-detail tabs for nearby places.
   *Gate:* tests for the review upsert idempotency, the stats after upsert/delete, the near-range union with no duplicates, and the "two close ranges both see the place" scenario.

**M5 — Matches and rides**
8. Backend: matches (deterministic dedupe), intentions (upsert/organized/delete, TTL `expiresAt`), board projection with compatibility and attendee-scoped contacts, dashboard endpoint.
9. Frontend: `/rides` "my matches", find-or-create wizard (range → date → name → "did you mean"), intention form (role, turn date and times, arrive/leave, start area, notes), match board with buckets and contact buttons, dashboard "next match" strip and context links.
   *Gate:* tests for visibility rules (non-attendee, sharing off, organized hidden), time validation, an expired intention excluded, and the board sort.

**M5b — Platform report review** (after M3–M5 domain targets)
9b. Add dedicated report permissions, BackOffice shared-store DI, no-store
    administrative API, audit and revision-checked hide/restore. Build the
    Platform sidebar item and paginated list/detail routes; connect public
    report controls for each supported target. Ensure hiding is authoritative
    on every ServerAPI read and aggregates, including expired/missing targets.
    *Gate:* report does not hide content, permitted administrators can review
    and hide/restore, denied users cannot list or mutate, stale actions return
    conflicts, and all public projections honor visibility without cascading
    deletion. BackOffice and ServerAPI must point to the same store. Release
    requires M5b; it is not optional.

**M6 — AI match advisor**
10. Domain `ITravelMatchAdvisor` + unavailable implementation; ServerAPI model-backed implementation for configured "microsoft-decision-1" behind `EnableTravelMatchAdvisor`; plug into the resolve endpoints for both user-created matches and ranges; telemetry.
    *Gate:* unit tests with a fake model for valid advice, slightly different range names, a foreign ID discarded, malformed JSON, a timeout fallback, and mock mode; verify configured deployment compatibility and evaluate a labelled set before enabling suggestions.

**M7 — Hardening and release**
11. Impeccable `audit` + `polish` on the four sections; responsive and accessibility checks; security doc update; deployment doc; ADR finalized; this handoff updated with the actual implementation.
    *Gate:* visual evidence (below); full ServerAPI test run for touched suites; deployed CSP/cookie evidence for the new subdomain.

**Impeccable lens.** Surface: new authenticated app in **Operate** mode
(mobile-first, used on the road). Incumbent context: Workshop tokens
([shooter-workshop.md §13](../architecture/shooter-workshop.md)) and
`morwalpizvideo.client/DESIGN.md`. This is a **refinement** of the Workshop
visual system, not a redesign. Commands: `shape` before M3 (layouts for the
dashboard, list/detail, resolve dialog, board), `audit`/`polish` in M7. Minimum
evidence: screenshots of the dashboard, a list, a detail, the resolve dialog,
and the board at 360 px, 768 px, and 1280 px in light and dark themes; keyboard
path through create and resolve; visible focus; status not conveyed by colour
alone; rating input usable with a screen reader.

The additional BackOffice Platform reports screen is also **Operate** and a
refinement, not a redesign: use the existing BackOffice sidebar, Feedback
table/detail, React Bootstrap, permission-filtered actions and conventions.
Include a report list and detail at narrow/mobile and desktop widths; verify
keyboard access, visible focus, confirmation, conflict, unavailable target,
loading and error states. Plan `shape` for workflow and `audit`/`harden` before
release; no new `PRODUCT.md` or `DESIGN.md` is required for this refinement.

**Review recommendation.** This is a substantial cross-boundary feature (new
app, account model change, AI, privacy rules). An independent
`MorWalPiz Code Reviewer` pass after M1 and after M5/M6 is warranted. The
privacy and visibility rules are the highest-value review targets.

---

## Testing Strategy
- **Backend behavior** (`MorWalPizVideo.BackOffice.Tests`, ServerAPI factory and `PublicAccountTestFlow`):
  - Auth: anonymous 401 on every travel route; missing CSRF 403; unconfirmed email 403 on writes.
  - Ownership: editing another user's tip, review, or intention returns 403/404.
  - Validation negatives: rating 0/6, oversized text, bad `HH:mm`, end < start, `turnDate` outside the match, phone-shaped handles, non-https URL.
  - Dedupe: case, diacritic, and whitespace variants collide; resolve returns candidates; create returns 409 with the existing ID.
  - Proximity: links ∪ radius with no duplicates; places without a location are still linked.
  - Board: visibility matrix (attendee or not, sharing on/off, organized/active, expired).
  - Indexes: the travel manifest appears in central operations, plus names and uniqueness.
  - Account isolation: Booking host-only cookie flags, origin/preflight
    allowlist, CSRF failures and revocation of the Booking session only.
    Existing Workshop/public-site login and offline behavior remain unchanged.
  - Reports: creation leaves each supported target visible; BackOffice viewer
    reads but cannot mutate; manager hides/restores; anonymous, public-account,
    wrong-permission and CSRF-invalid callers are denied. Exercise stale
    revisions, duplicate reports, target expiry/deletion, concurrent author
    edits, partial storage failures and idempotent retry.
  - Moderation: hidden records disappear from all public read and derived
    projections, including review totals, and reappear correctly after restore;
    hidden ranges/matches preserve related records without accidental disclosure.
- **Unit**: normalizer, compatibility scoring, handle validator, advisor response parsing and whitelist.
- **Frontend** (Vitest/Testing Library in the new app):
  - Shell redirect when signed out; sign-out; account routes send `site: "travel"`.
  - Contacts form.
  - Resolve dialog flows: pick existing, create new, AI suggestion displayed, AI unavailable.
  - Intention form validation; board buckets; organized/remove actions.
  - Dashboard cards and context propagation.
- **BackOffice frontend**: Platform menu and route permissions, paged list and
  detail, accessible hide confirmation and restore, view-only mode, stale
  conflict, report/target unavailable, loading/error and resolved reports.
- **Shared packages**: `travelService` uses `accountApiService` and CSRF headers, following `workshopService.test.ts`.
- **Contract**: the TS models mirror the Contracts DTOs. Verify serialization of enums with the existing `EnumStringCompatJsonConverterFactory`.
- **End-to-end**: real-browser HTTPS release gate for Booking registration,
  login, restore and logout through its proxy, untrusted origins, and independent
  Workshop sessions. Verify two accounts on the same match find each other and
  a non-attendee cannot see their details; submit a report, confirm the target
  is still visible, then hide and restore it from BackOffice.

---

## Migration And Rollback
- **MongoDB**: additive. New collections start empty. `PublicAccount` gets new optional fields with tolerant defaults, so no backfill is needed. Indexes are applied through the existing non-blocking BackOffice manifest and audit/apply surface. Rollback means disabling `EnableTravel`; leaving the collections and indexes is harmless. Dropping them is an explicit operator action.
- **TTL**: purging intentions is irreversible by design. User requested no new Terms or Privacy Notice version; verify the existing notices cover the feature's actual handling before launch. Do not claim legal sufficiency.
- **API contracts**: new endpoints only. Adding the site value is additive. Older clients never send `"travel"`.
- **Auth/CORS**: deploy additive Booking site/mail support and exact origin,
  then Booking DNS/TLS and the same-origin proxy. Existing site sessions and
  configuration remain untouched; Booking requires its own login. Roll back
  Booking exposure independently without changing Workshop or public-site
  cookies. Cross-site single login requires a later separately approved plan.
- **Mail config**: set `TravelOrigin` before enabling travel registration. Until then, travel registration returns 503 for mail unavailability, while Workshop and the public site are unaffected.
- **AI**: off by default. Enable after an offline evaluation. Rollback means turning off the flag, which restores deterministic-only behavior.
- **Reports**: new collections and visibility fields are additive; missing
  visibility means visible. Deploy visibility-aware reads before allowing
  moderation writes. On rollback, disable report intake and moderation first;
  do not roll back to readers that ignore hidden status, which would expose
  hidden content. Retain reports and audit records; retention is undecided.
- **Cache**: not applicable, because no shared output-cache tags are introduced.

---

## Open Questions
1. Confirm who receives the new report permissions and the report/audit
   retention policy. The proposed internal `travel` API/site identifier is
   provisional.

---

## User Review Notes
- 2026-11-28: Workspace name `shooter-booking.client`; device position and
  pasted map links accepted; model supplied via configuration like the
  existing integration; no new Terms/Privacy version; user-created ranges
  receive decision-1 duplicate suggestions. The original one-login and
  report-only decisions were superseded below. These decisions do not by
  themselves approve implementation of the entire draft.
- 2026-11-29: Booking hostname `booking.morwalpiz.com`; existing ServerAPI
  `morwalpiz-serverapi.azurewebsites.net`; Azure OpenAI/Semantic Kernel model
  connection; add Platform report review. Latest decision supersedes the
  earlier one-login request: keep Workshop and the public-site login unchanged
  and defer cross-site login to another session. Reported content remains
  visible until hidden; admin hide/restore is sufficient, with no permanent
  administrative deletion in scope.
_Additional notes, scope changes, or approvals may be added here._

## Real Implementation Notes
- 2026-11-29: Initial implementation added Shooter Booking account enablement,
  travel Mongo models and collections, ServerAPI travel endpoints, account
  contact-handle validation, Mongo index manifest entries, and AppHost/CI
  workspace registration.
- Added the `shooter-booking.client` standalone React workspace, a trimmed
  account shell, dashboard, ranges, lodging/food, rides, profile contacts and
  production build configuration.
- Added BackOffice travel-report permissions and a platform report list API/UI
  backed by the shared Mongo store.
- ServerAPI and BackOffice projects and the Booking/BackOffice frontend builds
  compile. Real-browser Booking proxy/cookie proof and deployed DNS/TLS remain
  release gates.

## Residual Risks
- Model-backed `microsoft-decision-1` advice, deployment-specific JSON
  compatibility checks and labelled offline evaluation are not implemented.
- The Booking SPA is online-only and needs real HTTPS proxy, cookie, CSRF and
  independent-session browser verification.
- The report UI is currently a list; detail/moderation actions remain to be
  completed in a subsequent focused pass.
- Backend tests for travel visibility, dedupe, proximity, moderation and contact
  privacy are not yet present.

## Backend Test Handoff — 2026-11-29

**Scope and approval.** Add focused automated backend tests for the five
residual-risk areas above. The existing document is a draft target, not proof
that every behavior is implemented or approved. First identify failures against
the target; do not weaken privacy assertions to match current behavior. A
tests-only request does not authorize production fixes: report failing cases
and request approval for fixes, or explicitly authorize tightly scoped fixes
before implementation. No frontend or model-backed advisor work is included.

**Current source evidence.**
- `TravelService.GetBoardAsync` returns other unexpired intentions even when
  the caller has no intention; it additionally requires the caller to opt in
  before displaying another attendee's contacts. The target restricts
  intention details to fellow attendees and describes the contact owner's
  consent, not reciprocal consent.
- `TravelRepository.SearchPlacesAsync` and its mock filter by explicit range
  links, not geographic radius; both accept but do not use `matchId`.
- Range creation stores the original region while range resolution compares it
  with a normalized region. Match creation performs a pre-insert lookup;
  the Mongo unique index is needed to protect concurrent inserts.
- `TravelReportsController` uses MongoDB directly. Its moderation path changes
  target visibility and then replaces the report without checking the replace
  result; it does not recalculate review aggregates. These are risks to test,
  not proof that the target's consistency and recovery guarantees hold.
- Search found no Travel-specific tests under
  `MorWalPizVideo.BackOffice.Tests` at this review. The advisor remains
  unimplemented; deterministic deduplication tests need no LLM credentials.

**Cases and test ownership.** Use the existing xUnit
`MorWalPizVideo.BackOffice.Tests` project and its server API factory,
`PublicAccountTestFlow`, scenario repositories and BackOffice permission
fixture where applicable. Use isolated accounts and test data; apply the
existing ServerAPI/BackOffice/CrossApi category traits so deployment filters
select the right tests.

1. **Visibility and contacts:** anonymous denial; an authenticated
   non-attendee and an attendee of a different match cannot see intention
   details or handles; active same-match attendees see only permitted
   intentions, and another owner's handles only after that owner opts in.
   Exercise sharing off, active/organized/expired/hidden viewer and target,
   missing match and independent account sessions. Assert the serialized HTTP
   response, not only an internal property, contains no forbidden data.
   Confirm with the user whether viewing contacts should also require the
   viewer to opt in, and define the owner-facing organized/expired view.
2. **Handle validation and privacy:** owner-only contacts endpoint, CSRF,
   valid supported usernames, duplicate platforms, unsupported platforms and
   phone-shaped values including plus-prefixed, numeric and `wa.me` forms.
   Check session/account summaries and unrelated responses exclude handles.
3. **Dedupe:** match creation rejects a normalized case/diacritic/whitespace
   duplicate for the same range and date with 409 and existing ID; distinct
   range/date combinations remain allowed. Range resolution returns bounded
   same-region candidates across case and diacritic differences without
   blocking distinct real-world ranges. Verify simultaneous duplicate match
   creation against the actual Mongo unique index, including HTTP conflict
   handling; a mock alone cannot establish that guarantee.
4. **Proximity:** explicit link, inside/outside the selected radius, exact
   boundary, a place both linked and nearby appearing once, locationless
   explicit links, two nearby ranges, hidden places and match context. Use
   controlled coordinates and assert distance/rating ordering where defined.
   Test the actual geographic query with a disposable MongoDB; scenario tests
   alone cannot prove 2dsphere behavior.
5. **Reports and moderation:** reporting leaves content visible; view/manage,
   unauthorized and CSRF permissions; hide/restore for range, place, tip,
   review, match and intention; list/detail/search/dashboard/board and review
   aggregate effects; preserved dependent records; stale revision, missing or
   expired target, parallel decisions, partial failure and retry. Check audit
   attribution and no-store responses. Exercise the shared store across both
   API hosts using isolated MongoDB where necessary.

**Infrastructure and gates.** Mock-mode ServerAPI is useful for service and
HTTP tests, but BackOffice moderation directly depends on `IMongoDatabase` and
cannot be proven by the Travel mock. Follow the existing opt-in disposable
Mongo pattern in `PublicAccountMailMongoTests`; never point tests at a shared
or production database. Use unique test databases and safely scoped cleanup.
Report skipped Mongo scenarios separately; do not call them passed. Use .NET 11,
build once and run focused tests without rebuilding, with no overlapping .NET
builds/tests in the checkout, as described in the testing runbook. Check test
discovery and report exact filters, results and unresolved failures; broaden to
the relevant ServerAPI, BackOffice and cross-API gates when the focused cases
pass. Independent review is warranted for privacy and moderation fixes.

**Decisions needed from the requester.** Specify tests-only versus tests plus
focused fixes; whether a disposable Mongo instance is available for the
real-store gate; board access/owner behavior for organized, expired or hidden
intentions and whether consent is reciprocal; and whether the draft's default
25 km radius and boundary/sort rules are accepted. None requires an LLM API key.

## Follow-up Decisions — 2026-11-29

These notes supersede the preceding test-handoff statements where they conflict:
the requester authorizes tests **and focused fixes**, prefers all test
scenarios to run in memory rather than requiring MongoDB, accepts a **25 km
default**, wants location links converted to stored coordinates and chooses
owner-only contact consent.

### In-memory tests and their limits

- The existing `TravelMockRepository` uses `IMockScenario`, but the current
  scenario initialization does not register the Travel collections. Initialize
  the required collections and isolate scenario data between tests.
- BackOffice `TravelReportsController` currently depends directly on
  `IMongoDatabase`; use a narrowly scoped shared moderation/repository boundary
  with Mongo and scenario-backed implementations so public reporting and
  administrative moderation can exercise the same isolated in-memory store.
  Avoid pretending that an unrelated Mongo client mock exercises the real
  query. Preserve permission, antiforgery, revision, visibility and audit rules.
- Use in-memory service and HTTP tests by default, with no external database,
  Azure, network or real user data. Cover both API hosts against the same
  scenario. Include a deterministic failure-injection test for partial
  moderation writes and retry; do not report success for a partial change.
- A mock cannot verify Mongo geospatial queries, indexes, TTL, unique-index
  races or actual multi-process atomicity. Do not silently call these proven.
  The requester will validate real Mongo index behavior after deployment;
  report it as a pending operator-owned gate, not a passed test. Do not require
  Mongo for the ordinary in-memory test suite. Prefer an isolated database and
  non-destructive checks; never run destructive tests against production
  collections. Index checks alone do not prove geo-query parity, TTL timing,
  uniqueness races or cross-process moderation atomicity: identify these
  separately as unverified until individually demonstrated.

### Coordinates and proximity

Ranges and places already accept latitude and longitude and persist GeoJSON
coordinates in `TravelService`; no conversion to an address is required.
Use these existing fields and validate finite coordinate pairs and latitude/
longitude bounds. Implement the range view as the union of explicitly linked
places and places within **25 km by default**, deduplicated and ordered
consistently as described in the proximity section. Retain linked places
without coordinates. Use spherical distance math for the in-memory
implementation; production must use a bounded, scalable Mongo query rather
than loading an entire collection into memory. Check distance boundary cases
and equivalent results between implementations when real Mongo is available.

For pasted map links, extract coordinates only from supported HTTPS URL
formats that actually contain an unambiguous point, validate and show the
coordinates for confirmation, and store the resulting point, not the URL as
the location. If the link is shortened, tell the user to supply a link with
coordinates or enter the coordinates manually. Reject ambiguous, unsupported
and address-only links with a clear message; manual entry remains available. Do not fetch
links or follow redirects. An address or opaque link cannot reliably be
converted without a separate geocoding service and its privacy/cost decision.
The current Booking frontend has no identified coordinate-link parser; this is
frontend work and requires its own focused tests and accessible feedback.

### Contact consent decision

If Alice and Bob both attend the same match and Alice enables sharing, an
**owner-only opt-in** lets Bob see Alice's handle even if Bob does not share
his own. **Reciprocal opt-in** requires Bob to enable his own sharing first.
The requester chose **owner-only**: Bob may view Alice's shared handle even
when Bob has not shared his own, provided both have valid active intentions
for the same match. The application does not broker messages or handle social
acceptance or blocking. A non-attendee must never receive another person's
intention details or handles. An organized, expired or hidden intention must
not grant viewer access to other attendees' details. Preserve an owner's
separate access to their own organized intention without exposing others.

### AI connection settings

The Travel model-backed advisor is not implemented. Existing ServerAPI Ask
integration currently reads `AzureConfig:OpenAi:DeploymentName`,
`AzureConfig:OpenAi:OpenAiEndpoint` and `AzureConfig:OpenAi:OpenAiKey`.
Their Azure Key Vault secret names replace each colon with `--`. Enabling
Key Vault also requires the existing `FeatureManagement:EnableKeyVault` flag,
`KeyVaultUrl` and an identity authorized to read secrets. These existing
settings configure Ask, not Travel; changing them could affect Ask.

The earlier proposed `Travel:MatchAdvisor` configuration is not wired up.
Before implementing that separate feature, decide and document its endpoint,
deployment, timeout, feature flag and credential configuration; use a
separate credential secret and keyed client when the deployment differs.
The actual Azure deployment name need not equal the model name. Verify the
deployed model's endpoint protocol, authentication and structured-response
support before enabling it. Store keys only in Key Vault or protected runtime
settings; never ask the requester to paste credentials into chat or source.
In-memory tests use a fake advisor and do not require any AI credentials.

### Implementation boundary and gates

For the newly authorized work, implement the five backend test areas and only
the behavior fixes needed for them, plus the requested coordinate-entry/link
handling. The distinct AI advisor module below is an additional design and
requires implementation; do not deploy, backfill, or make unrelated changes.
Start with the focused test project and existing app-specific frontend tests
for any coordinate UI; then run the nearest relevant regression gates, without
overlapping .NET builds. Report tests run, operator-owned real-Mongo evidence
and any risks. Obtain independent review for privacy and moderation changes.
This note records scope and is not evidence that implementation or validation
has occurred.

## Follow-up — AI Duplicate Advice For Places

The requester clarified that the backend LLM connection is for duplicate
suggestions for ranges and places, including lodging/hotels and restaurants.
This expands the earlier range/match advisor target to include place
resolution; retain match suggestions from the earlier handoff. Current source
has range and match preflight endpoints and a place creation endpoint, but no
place preflight or model-backed Travel advisor. Current create requests and
responses must remain usable by existing clients.

### Connection parameters

The following are **proposed Travel-specific configuration names**, not
settings currently read by the application:

| Configuration key | Purpose |
| --- | --- |
| `Travel:MatchAdvisor:Endpoint` | Provider endpoint for the deployed model; use the endpoint form supported by the selected SDK. |
| `Travel:MatchAdvisor:Deployment` | Actual deployment name, which may differ from the model name. |
| `Travel:MatchAdvisor:ApiKey` | Secret credential; supply through Key Vault or protected runtime configuration, never committed appsettings or chat. |
| `Travel:MatchAdvisor:TimeoutSeconds` | Bounded request timeout; initially 4 seconds, subject to deployment compatibility. |
| `FeatureManagement:EnableTravelMatchAdvisor` | Enable the model-backed advisor only after compatibility and quality gates; default off. |

For Azure Key Vault, configuration separators map to `--` in secret names;
the existing `KeyVaultUrl`, `FeatureManagement:EnableKeyVault` and authorized
application identity govern vault access. Do not change the existing Ask
deployment settings to configure Travel. No temperature, token limit or API
version is assumed: verify which settings and request/structured-response
protocol the actual `microsoft-decision-1` deployment supports. If it is not
compatible with the Azure OpenAI Semantic Kernel connector, select a supported
provider/connector in a separate decision rather than claiming the above
values alone will connect. Endpoint and deployment can be supplied as
non-secret configuration; a credential must remain in protected storage.

### Design, boundaries and verification

1. Reuse deterministic normalization and bounded candidates for matches and
   ranges; add same-type lodging/food candidates using name plus available
   location/address context. Distinct businesses may have identical names:
   return suggestions, not a name-only unique constraint. Exclude hidden
   targets, bound candidate count and query cost, and handle missing
   coordinates without treating unrelated places as duplicates.
2. Add a dedicated place resolve request/response and endpoint in the existing
   Travel contracts and controller. Add corresponding repository/mock and shared
   frontend service/model support. Keep the existing range/match preflight
   response shapes compatible or explicitly version any replacement; do not
   silently break existing consumers. Preflight never writes.
3. Use a separate configured advisor client, candidate-ID whitelist, strict
   structured response, timeout, feature flag and deterministic fallback.
   Send only the minimum bounded place/range/match data necessary; never send
   account handles, intentions, notes or unrelated reviews. Treat input as
   untrusted data and do not log submitted text. Invalid output, foreign IDs,
   timeouts and unavailable providers must be shown as AI unavailable, not as
   proof that no duplicate exists.
4. Present candidates as a user decision before creation for range, lodging,
   food and match flows. AI never merges, deletes or blocks a creation by
   itself; preserve the existing deterministic match-conflict rule. Show
   unavailable and retry states. Backend validation remains authoritative.
5. Test deterministic candidate selection, same-name distinct places,
   cross-type isolation, missing/invalid coordinates, candidate limits, hidden
   targets, valid fake-model advice, malformed output, foreign IDs, timeout,
   disabled/unconfigured mode and preserved existing contracts. Frontend tests
   cover choosing an existing item, continuing with a new one and fallback
   feedback. Evaluate labelled cases and verify real deployment protocol and
   credentials before enabling AI; the operator supplies deployed evidence.

**Frontend planning lens:** Booking is an authenticated mobile-first Operate
surface; this is a refinement of the existing Workshop-derived style, not a
redesign. Apply Impeccable `shape` to the coordinate and duplicate-check
flow, then `harden` it. Check the resolve and invalid-link states on narrow
and desktop layouts, with keyboard access, clear focus and accessible errors.
No new design-system artifact is required.

**Rollout:** ship the additive API and UI with AI disabled; deterministic
candidates still work. Enable AI only after compatibility and labelled
evaluation, and turn the flag off to roll back to deterministic suggestions.
No Mongo data migration is assumed; any new production indexes require
separate operator verification. Independent review is warranted for provider
data minimization, contact privacy and moderation consistency.

## Partial Implementation — 2026-11-29

- `BaseScenario` now initializes Travel collections for in-memory tests.
- `TravelService` restricts board results to active same-match attendees,
  applies owner-only contact sharing, allows an organized caller to see only
  their own intention, and preserves moderation visibility on review and
  intention edits.
- `PublicAccountService` rejects formatted phone numbers and full `wa.me`
  URLs as contact handles. `TravelServiceTests` covers these changes with
  isolated scenarios.
- Focused Release build and `TravelServiceTests` passed (17 tests). The build
  reported existing ImageSharp dependency advisory warnings.
- A separate proximity probe failed before reaching the distance calculation:
  the scenario's JSON cloning cannot deserialize a non-null Mongo GeoJSON
  point. That probe was removed from the delivered suite; coordinate-aware
  mock cloning and proximity remain unfinished.
- Dedupe, full moderation and HTTP privacy tests, coordinate UI, and the AI
  advisor are not implemented by this pass. BackOffice moderation still writes
  directly through `IMongoDatabase`; its target and report updates are not an
  atomic transaction and review aggregates are not reconciled on moderation.
  The shared Mongo/scenario moderation boundary and its failure-recovery
  approach require an explicit architectural decision before changing that
  ownership. Do not treat this partial work as release-ready.
- No real Mongo or deployed checks were run. The requester owns the real Mongo
  index verification gate; geo-query parity and concurrency remain unverified.

## Follow-up — Non-Transactional Moderation And Booking Deployment

### Decisions and scope

- The application cannot create a MongoDB transaction context. Do not require
  Mongo transactions, replica-set transactions, or transaction-capable mocks.
  Complete moderation with single-document atomic operations, idempotency and
  explicit reconciliation as described below.
- The requester wants a dedicated Booking deployment workflow like Workshop's.
  This authorizes preparing the workflow, not invoking it, deploying now, or
  removing production environment approvals. No source or workflow changes
  were made in this planning pass.

### Evidence and deployment implications

- [Workshop's workflow](../../.github/workflows/deploy-shooter-workshop-client.yml)
  runs a nonempty client test and build gate, builds and pushes SHA and
  `latest` images using the shared Buildx action, then runs the Azure Web App
  deployment step in the `production` environment. That step is **enabled in
  source**, despite its image-staging comment and the older deployment-guide
  description. Deployed behavior and environment approvals remain unverified.
- There is currently no Booking-specific deployment workflow. The Booking
  workspace is already present in the central CI test/build and container
  matrices and in AppHost.
- [Booking's Dockerfile](../../frontend/shooter-booking.client/Dockerfile)
  deliberately builds the browser bundle with an empty API base so requests
  stay same-origin. Its nginx template reads `VITE_API_BASE_URL` **at container
  runtime**. The build argument does not itself persist as a runtime
  environment variable; provision the backend origin in the Booking App
  Service's protected runtime settings as well as supplying the build
  argument required by the Dockerfile. Confirm the effective proxy route,
  including `/api` path handling, with a running container rather than
  assuming that the build argument configures nginx.
- The central CI image matrix currently provides no build argument for
  Booking or Workshop even though both Dockerfiles require a nonempty value.
  Correct the Booking matrix entry for a non-secret test origin; do not
  silently skip its image gate. Workshop's existing matrix mismatch is
  separate unless directly needed to preserve the central gate.
- The current Booking router only defines login, register, profile and feature
  routes; it has no account email-confirmation or password-reset route.
  Registration sends users to email confirmation. A successful image build
  does not prove that new users can complete this flow. Complete the missing
  account routes and verify them before opening Booking to users.
- `PublicAccount:Mail:TravelOrigin`, the Booking host's DNS/TLS and
  `VITE_API_BASE_URL` runtime setting are operator-managed prerequisites.
  Keep the Workshop origin, cookie host and existing transport unchanged.
  Neither the Booking workflow nor its client image deploys ServerAPI or
  BackOffice; their compatible releases and shared Mongo database must be
  verified independently.

### Non-transactional moderation implementation contract

1. Use a Domain-owned moderation repository with Mongo and scenario-backed
   implementations, registered in the existing BackOffice feature branches.
   The BackOffice controller retains authorization, antiforgery and no-store
   semantics; ServerAPI reads the same visibility state from the shared store.
2. Make each target's conditional, single-document visibility transition the
   authoritative operation. Persist a stable operation identity, expected
   target revision, action, actor and pending audit/report completion state
   alongside that transition, using compare-and-set. Do not accept a later
   conflicting decision while that target has unreconciled work. Protect the
   state from concurrent author replacement, expiry or deletion.
3. Idempotently complete the report/audit update and clear the pending marker
   only after durable confirmation. A failure after the target transition must
   return an explicit non-success or pending response, not a success-shaped
   fallback. Repeated requests with the same operation identity must reconcile
   the original decision; stale or competing decisions must conflict.
   Preserve enough information to recover after a process restart. Expose a
   safe operator retry/reconciliation path through existing ownership patterns;
   do not rely on an in-memory queue for durability.
4. Ensure review lists and aggregates derive from authoritative visible
   reviews or use a concurrency-safe, recoverable projection. A hidden or
   restored review must not leave a stale public count/rating. Protect hidden
   parents and every list/detail/search/dashboard/board projection.
5. Add in-memory tests for hide/restore, permissions, stale revisions, retries,
   failures after each durable stage, concurrent competing decisions and
   deletion/expiry. Explicitly document that mock tests cannot prove actual
   multi-process Mongo atomicity. The requester owns real-index verification;
   production concurrency and recovery evidence remain separate gates.

### Booking workflow implementation and validation gates

1. Add `.github/workflows/deploy-shooter-booking-client.yml`, following the
   Workshop trigger and job pattern but using Booking paths, workspace,
   Dockerfile, image name, registry cache and Booking-specific variables.
   Include the nginx template, shared packages, workspace manifests/lockfile,
   shared Buildx action and the workflow itself in relevant path filters.
2. Validate locked dependencies, shared packages, nonempty Booking tests and
   the checked Booking build before any registry login, image push or Azure
   deployment. Extend Booking tests beyond the existing Vite configuration
   tests to cover the account flow and runtime configuration.
3. Build/push SHA-addressed and `latest` images with the existing composite
   action, registry authentication, production environment and least-required
   permissions. Deploy the immutable SHA to the Booking App Service using its
   dedicated app-name variable, mirroring the active Workshop deployment
   step. Do not deploy from pull requests or bypass protected-environment
   approvals. Do not embed credentials or service configuration in the image.
4. Verify YAML and path filters, CI selection, nonempty tests, checked build and
   a clean Booking image build using an explicit non-secret build origin.
   Verify container startup with the runtime proxy origin and `/api` routing.
   Separately verify production DNS/TLS, backend/mail configuration and
   real-browser registration, confirmation, login, CSRF, secure cookies and
   independent Workshop sessions. These checks are release gates, not claims
   of current deployed success. The existing incomplete privacy, moderation,
   proximity and AI work remains a separate release blocker.
5. Update [deployment architecture](../architecture/deployment.md) to describe
   the source-verified Workshop deployment step, Booking workflow, build versus
   runtime proxy setting, release gates and operator-owned index checks. Do not
   claim that either application is deployed or ready without hosted evidence.
   Roll back the Booking App Service to a known prior SHA; never roll readers
   back to code that ignores moderation visibility.

**Review:** Independent review is warranted for the non-transactional
visibility/audit recovery and deployment boundary. The requester decides when
to run it.

### Applied Booking delivery changes

The deployment/account prerequisite slice is implemented. It is not completion
of the remaining Travel feature.

- Added [Booking deployment workflow](../../.github/workflows/deploy-shooter-booking-client.yml):
  relevant main pushes/manual dispatch, locked install, shared builds, nonempty
  tests and checked build before cloud steps; protected production publishing,
  per-image cache, SHA/latest tags and immutable SHA deployment.
- The workflow discovers the Booking Web App resource group and sets only its
  runtime API origin. Required variables are
  `AZURE_CONTAINER_REGISTRY_LOGIN_SERVER`, `TRAVEL_CLIENT_APP_NAME` and
  `TRAVEL_API_BASE_URL` (HTTPS root origin, optional final slash). Existing Azure
  identity secrets and federation/registry permissions are reused.
- Updated [Booking Dockerfile](../../frontend/shooter-booking.client/Dockerfile)
  to install Yarn Classic explicitly on Node 26 and source
  [runtime origin validation](../../frontend/shooter-booking.client/19-api-origin.envsh)
  before nginx substitution. The browser's empty build-time API base is
  preserved. Runtime origin normalization preserves `/api` and query strings.
- Updated [central CI](../../.github/workflows/ci.yml) to supply Booking's required
  non-secret API build argument. The pre-existing Workshop image matrix's
  missing build argument remains separate.
- Added [shared account-mail wrapper](../../frontend/shooter-booking.client/src/routes/AccountMail.tsx),
  registered all four mail routes, and capture/scrub fragments before router
  initialization. Login and registration expose recovery/confirmation links.
  Scoped styles preserve Booking's current appearance. Mail requests specify
  `site: "travel"`; token clearing happens only after successful consumption.
- Added six [account-mail tests](../../frontend/shooter-booking.client/src/routes/AccountMail.test.tsx)
  and eight [runtime proxy tests](../../frontend/shooter-booking.client/src/runtimeProxy.test.ts).
  Declared missing test/Node type dependencies in the owning package and updated
  the workspace lockfile through Yarn. Removed an unused `qrcode` manual chunk
  copied from Workshop that prevented a clean Booking build.
- Updated [Travel architecture](../architecture/shooter-travel.md) and
  [deployment architecture](../architecture/deployment.md) with current behavior,
  the source-enabled Workshop deployment, required configuration and release
  checks.

**Validation performed**

- The shared host's `yarn workspace shooter-booking.client test
  --passWithNoTests=false` still fails before account tests because Vitest 3.2.6
  resolves a stale nested 2.1.9 mocker. A frozen forced install did not remove
  that stale artifact. The tests were not weakened or suppressed.
- Clean Docker dependency installation exposed missing declared test/Node
  types and the unused QR chunk; these were fixed at their owning layers.
- `docker build --build-arg VITE_API_BASE_URL=https://api.example.test
  --target builder -f frontend/shooter-booking.client/Dockerfile ... frontend`
  passed, including dependency-ordered shared builds and
  `VITE_API_BASE_URL= yarn build` (`tsc -b && vite build`).
- Running `yarn test --passWithNoTests=false` inside that clean builder passed:
  **3 files, 17 tests, zero failures**.
- Building the final nginx image with the same explicit argument passed.
  Dependencies were installed from scratch during this validation; the final
  image reused those proven builder layers.
- Isolated nginx/stub-upstream containers passed: origins with/without final
  slash, complete `/api/v1/travel/...` path/query forwarding, SPA delivery for
  all four account routes, `no-store`/`no-referrer` on token routes, and startup
  rejection for missing/path/credentials/query origins. Temporary containers
  and network were removed.
- Workflow YAML structural assertions passed for triggers, production
  environment, validation prerequisite, shared action filters, runtime setting
  step, SHA deployment and Booking's CI argument. No actionlint/hosted GitHub
  run was performed.
- Impeccable desktop/mobile capture was attempted but could not run because
  Chrome/Chromium is unavailable. Visual browser proof remains open.
- Earlier **17 backend TravelService tests** remain the recorded proof for the
  partial backend changes; no backend code changed in this delivery slice.
  Broad suites, formatting and lint remain downstream automatic checks.

**Release and remaining implementation**

No image was published and no Azure deployment occurred. Configure production
approvals, host DNS/TLS, runtime API origin and
`PublicAccount:Mail:TravelOrigin`; independently release compatible backend
hosts and verify shared storage, actual email, HTTPS account flows,
cookies/CSRF and separate Workshop sessions.

The non-transactional moderation/reconciliation contract above is still a
target, not implemented behavior. GeoJSON-compatible scenario cloning, 25 km
coordinate proximity, coordinate-link/manual-entry UI, deterministic dedupe
and the Travel AI advisor also remain unfinished. No Mongo transaction context
was added. The requester retains real Mongo index verification.
