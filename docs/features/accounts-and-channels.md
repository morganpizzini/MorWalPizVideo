# Accounts and channels

Consolidated 2026-11-09 and updated 2026-12-17. These are **reported delivery
records**, not fresh source or deployed verification. See the
[handoff map](../feature-handoffs/README.md#former-handoff-map),
[ADR-018](../architecture/adr/ADR-018-public-account-boundary.md),
[ADR-017](../architecture/adr/ADR-017-anonymous-web-push.md), and
[transport isolation](../architecture/transport-isolation.md).

## Public identity and blog interactions

Recorded implemented; production governance/browser/Mongo proof remains open:

- One global PublicAccount compatible with FreezerAnalysis, separate from staff.
  No channel-owned signup/account cloning, membership requirement, or cross-host
  cookie SSO. Active accounts are allowed unless restricted.
- Comment block prevents posting only, not approved comment reads or reactions.
  Portal revoke prevents authenticated comments/reactions, not public reading,
  global login/profile, or Freezer sessions. Flags are independent; restoring
  portal access does not clear a comment block.
- Account routes, canonical sharing, reactions with clearing, anonymous approved
  comments, safe global directory including zero-activity accounts, and selected-
  channel detail/access/moderation/article summaries were recorded delivered.
  The global BackOffice directory includes email for users with
  `publicaccounts.view`; channel-scoped interaction detail includes email for
  users with `blog.interactions.view` or `portalaccess.manage`. Both DTOs omit
  credentials. Additive stores are blogComments, blogReactions, and blogPortalAccess.
- BackOffice attempts the complete shared-platform index manifest at startup.
  Index failures are logged but do not block either API's startup or traffic;
  mock mode skips initialization. This policy supersedes the earlier
  feature-scoped fail-closed behavior; see
  [ADR-029](../architecture/adr/ADR-029-nonblocking-mongo-index-startup.md).

Owners: Models/Domain blog-interaction boundaries, shared contracts/services,
both API interaction controllers, BackOffice PublicAccountsController, public
account/provider/Interactions, and admin
[publicAccounts](../../frontend/back-office-spa/src/routes/publicAccounts/) and
[blogInteractions](../../frontend/back-office-spa/src/routes/blogInteractions/).

### BackOffice public-account lifecycle

The global public-account directory supports visible-page selection and
permission-gated bulk disable. Disable is idempotent, preserves account data,
and invalidates subsequent session validation. Separately authorized permanent
deletion is now implemented locally: BackOffice calls the protected
FreezerAnalysis cleanup endpoint, erases private account-linked records,
anonymizes retained shared blog/travel contributions, and removes the account
last. A failed owner cleanup does not return success.

The lifecycle mutation permissions are `publicaccounts.disable` and
`publicaccounts.delete`; `backoffice.manageall` implies both. Visible-page
disable mutations run sequentially and report partial failures. Deletion
can be requested by an account owner from the public-site and Workshop profiles.
Self-service disables access immediately, sends a recoverable email, and stores
the per-request retention deadline (seven days by default, beginning after SMTP
acceptance). A rate-limited restore link works only before the deadline and
before an erasure worker claims the request. BackOffice Hangfire retries due
cross-store cleanup. Offline device copies are not remotely erased; in-flight
writers may race with cleanup.
FreezerAnalysis and Workshop reject an invalid/deleted server session on
reconnect, display a warning, and keep device data local; queued actions remain
blocked until a valid account session is established.

See the [public-account lifecycle handoff](../feature-handoffs/public-account-bulk-lifecycle-handoff.md)
for implementation files, focused validation, and remaining operational gates.
Activation remains gated on protected token-key and FreezerAnalysis service
configuration, SMTP, production Hangfire storage/scheduling, and verification of
the deployed cross-host topology. No production data was erased.

### Workshop capability presentation marker

`PublicAccount.WorkshopCapabilityGuideSeenVersion` is an additive,
presentation-only field consumed by Shooter Workshop. New registrations persist
version `0`; legacy documents with a missing field are read as version `1`.
Workshop advances it monotonically through its authenticated,
CSRF-protected `capability-guide/seen` endpoint. It never grants authorization,
does not represent completion of account setup, and is omitted from no existing
consumer's required behavior. Profile updates use targeted persistence so they
cannot erase an independently advanced marker.

Exploration values **not established as delivered guarantees**: comments 1-2000
characters; 5/account/minute and 20/IP/minute; cursor default 20/max 50, batch 50;
tombstone retention/pagination. Older text hiding approved comments for blocked
authors is superseded by the confirmed readable behavior above.
Author-withdrawal API-versus-completion wording remains unresolved; public UI
withdrawal is not claimed implemented.

Evidence: backend BlogInteraction **5 passed**, models/services builds,
shared services **50 passed**, public article/interactions **5 passed**, public
and admin builds passed. ImageSharp advisories remained.

Gates: real Mongo/concurrent/startup-provider compatibility, shared deployed
account store across three hosts, browser/crawler/cookies, directory permission
assignment, named moderation/retention/privacy owner. No activation flag was
added. Replies, notifications, global admin and share analytics remain deferred.
Public-account disable and local recoverable/permanent deletion are implemented
as recorded above; cross-store activation remains gated on deployed configuration
and topology verification. Password recovery and email confirmation are
implemented locally; their separate deployment gates are recorded below.
Rollback disables API capability and UI together, retains restrictions/data,
and must never restore endpoints ignoring retained restrictions.

## Registration, legal evidence, session, and return URLs

- Terms acceptance and Privacy acknowledgement cross form/contract/controller/
  Domain; versions and UTC times are server-owned. Account/session IDs are
  ObjectId-compatible. Preserve `/privacy`, `/terms`, `/cookie-policy` redirect,
  display-name fallback/truncation, and profile session refresh.
- Despite its old filename, the public-accounts/anonymous-push handoff supplied
  no unique push implementation details. Its build/backend test invocations had
  no output/counts and do not establish passing evidence.
- November 7 delivery with November 8 follow-up: successful registration replaces
  history to `/account/login` with one-shot Italian status. Retain the API-issued
  registration session; no artificial logout or password in URL/state.
  Distinguish account creation from failed session refresh; never auto-repeat
  registration.
- Validate anonymous/authenticated session envelopes; refresh returns explicit
  success/failure and clears failed session. Login navigates only after an
  authoritative authenticated session.
- Account-only transport preserves status/field/JSON/empty-body errors for
  401/403/409/429/5xx, without staff recovery or header leakage.
  Normalize slashless paths so exact login/register do not acquire a second
  cached CSRF token overwriting the fresh header. Logout stays CSRF-protected.
  Mutations with an explicitly supplied CSRF header are not retried on
  `csrf_invalid`; transport-managed CSRF retries remain bounded to one attempt.
  This prevents a redundant login POST but does not repair third-party cookie
  rejection or establish deployed-origin login success.
  CSRF acquisition and session restore are no-store, including client cache bypass.
  ServerAPI output caching is opt-in; CSRF, session, and profile reads carry
  explicit `NoStore` metadata so a VNet-facing proxy cannot replay one account's
  token response to another browser.
- Return URLs are safe local paths, rejecting external/protocol-relative/auth
  loops. No wildcard credentialed CORS, JavaScript-readable session cookie,
  CSRF weakening, or bearer localStorage workaround.

Owners: [publicAccountService.ts](../../frontend/fe-packages/services/src/publicAccountService.ts),
[apiTransport.ts](../../frontend/fe-packages/services/src/apiTransport.ts),
public account routes/provider/header, ServerAPI PublicAccountController,
MVC PublicAccountAuthentication, and
[PublicAccountEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountEndpointTests.cs).

Initial evidence: 3 service/1 static UI test, services build; client typecheck was
blocked by stale PublicChannelSocialLink export. Final follow-up: **6 service,
8 account/return/header, 4 endpoint tests**, services/client builds and Release
backend test build passed. Counts are separate selections, not full-suite proof.
No live credentials used. Anonymous CSRF 200 and Secure/SameSite=None observation
supersede an old 401, not credentialed login proof.

Still required: exact-origin synthetic browser preflight/cookie/GET-session,
legal-owner review, deployed artifacts, persistent Data Protection keys, approved
index/duplicate audits, telemetry. Bundle rollback cannot undo accounts;
preserve the policy-aware registration requirement described below.

## Password recovery and email confirmation

Implemented locally for ServerAPI public accounts, Shooter Workshop, and the
public site. New ServerAPI registrations create no session until the user
confirms their email; an unconfirmed new account cannot log in. Legacy accounts
without confirmation state remain usable and receive a confirmation prompt
after online login. Freezer retains its separate registration/session behavior.
Shooter Booking also consumes the shared capability using the separately
configured `travel` site identifier; its host and rollout remain documented in
the [deployment record](../architecture/deployment.md).

ServerAPI exposes purpose-separated request and redemption endpoints for reset
and confirmation. Requests require account CSRF, have no-store responses,
bounded input and mandatory per-IP rate limits independent of login throttling.
Closed site identifiers select configured HTTPS origins and fixed paths; callers
cannot supply redirect URLs. Requests return queue admission, not proof of
delivery. A bounded in-process worker may lose queued mail on restart, so
durable delivery is not claimed. SMTP configuration and credentials remain
deployment-managed; none are stored in source.

Reset and confirmation use separate 32-byte random tokens stored only as hashes.
Reset tokens expire after 30 minutes and confirmation tokens after 24 hours;
latest issuance supersedes earlier links, and redemption is single-use. The
token fragment is captured before routing and kept in memory only. Sensitive
pages use no-store/no-referrer protections and avoid SSR hydration or third-party
initialization. Reset changes the password and security version, invalidating
existing server sessions; it does not erase prepared offline snapshots.
Confirmation binds the current normalized email without creating a session or
changing the password. Email changes invalidate both token purposes and the
confirmation binding.

Historical local evidence (not rerun here): a Release backend selection passed
43 tests with zero skips, including disposable-Mongo atomicity coverage; shared
mail transport/token tests passed 10; Workshop mail UI tests passed 4; public
site mail UI tests passed 1. Layout, Workshop, public/SSR builds and the focused
Freezer compatibility check passed. Controlled desktop/mobile Chromium flows
covered both sites with API calls intercepted; they do not prove live API,
SMTP, or deployed-origin behavior.

Pending release gates: provide protected SMTP settings, verify authenticated
TLS and controlled mailbox delivery, verify deployed-origin CSRF/cookie
behavior, and complete the coordinated registration cutover. No real SMTP,
Key Vault, production database write, or deployment was performed. Keep a
policy-aware backend during rollback; queue loss on restart remains an accepted
limitation. See [ADR-031](../architecture/adr/ADR-031-public-account-mail-confirmation.md)
for the accepted boundary and transport decision.

## Public channel social links

Recorded worktree implementation 2026-11-07:

- Channel.Socials is the sole authority, distinct from sharing/publishing secrets.
  Providers in deterministic order:
  telegram, discord, instagram, youtube, facebook, x, reddit, patreon.
  Do not infer profiles from menus, ChannelId, static fallbacks, or credentials.
- Normalize provider lowercase; duplicate last wins; blank removes row.
  Accept handles or approved provider-host HTTPS URLs; reject userinfo, control
  characters, lookalikes, and other schemes. Preserve valid paths/query/fragment,
  including Facebook profile.php. Omit an unsafe legacy entry individually with
  safe warning, not a fabricated profile or blanket empty success.
- Anonymous `GET /api/v1/channel/socials` resolves configured YouTubeChannelId,
  returns minimal provider/url DTO. Valid empty gives 200 empty; missing config/
  channel is explicit error. Cache is 300 seconds with channels invalidation.
  One credentialless public provider serves header/footer with distinct
  loading/error/retry/empty states.

Owners: Domain ChannelSocialLinks, shared public-social contract/types/endpoints,
ServerAPI ChannelSocialsController, BackOffice ChannelsController, public
social provider/SocialLinks/header/footer, and admin channel form.

Evidence: original terminology 2/2 compiled the affected .NET graph; full solution
interrupted by Windows/missing assets. Later SocialLinks **1/1**, header **3/3**,
Font Awesome 6.7.2 X-icon CDN presence and public build passed.
Integrated Release build/terminology+boundary **4/4** is stronger relevant proof.
Real profiles/cache round trip/deployment remain absent. Proposed admin legacy
warning/detail work was not evidenced in delivered file lists.
Deploy backend first; old editors cannot safely edit new providers. Retain socials
on rollback.

## Terminology null compatibility

Recorded backend/Models implementation 2026-11-07:

- Missing/null config/list is valid empty two-array response; null target may be
  compatible empty. Null mappings, missing/empty source, duplicate/corrupt
  structures are explicit errors, never filtered/defaulted away.
  Shared pure Models normalizer serves API plus new and legacy AI paths.
- GET corruption: **409 ProblemDetails**, code `channel_terminology_invalid`,
  no write. Authorized PUT/DELETE repairs; invalid request mappings/source gives
  400. Preserve 100 mappings, 80-character terms, case-insensitive duplicates.
  Empty AI config uses existing defaults; corruption fails before provider call.

Owners: [YTChannel.cs](../../MorWalPizVideo.Models/Models/YTChannel.cs),
Models normalizer, ChannelsController, BackOffice terminology and AI services.
Own 2/2 tests and later integrated **4/4** terminology/boundary + Release build
passed. The actual failed BSON/version remains unknown; malformed BSON may fail
before normalization. Proposed SPA reset/retry/mismatch/stale-response/Save gates
are **unconfirmed**, not delivered claims.
No backfill/index change; repair only through approved PUT/DELETE. Never collect
whole channel documents containing ciphertext; rollback can reopen null failures.

## Administrative channel transport

Recorded delivered 2026-11-09:

- Shared classifier scopes Partners, Campaigns, and Script Studio, including the
  global prompt because its controller requires a channel.
  Exact `/api/script-studio/quota` and descendants stay unscoped; segment-safe
  `quota-other` remains scoped.
- Wait for channel bootstrap before child loaders fetch; isolate channel
  generations. Missing/failed discovery is a local error with zero fetch.
  Preserve cookie/CSRF/server membership; public/account clients strip admin
  channel/bearer. Global directory/discovery stay unscoped; no per-loader hacks.

Owners: [apiTransport.ts](../../frontend/fe-packages/services/src/apiTransport.ts),
readiness tests, admin authLoader and Script Studio callers/controllers.
**20 readiness tests** and shared build passed; no deployed requests inspected.
Manual prefix drift remains debt. Bundle rollback restores the original failure.

## Channel identity and editing

Implemented in the worktree; deployment, real-browser, and persistent-Mongo
compatibility are not established:

- Keep Mongo document `Id` as the breadcrumb label and `ChannelId` as the stable
  tenant, ownership, authorization, route, and API-key key. Optional persisted
  `YTChannelId` is the editable YouTube binding; legacy records fall back to
  `ChannelId`. Scans use the effective binding but keep ownership/history under
  the stable key. No tenant transfer or content/history migration occurs.
- Shared responses derive the Studio URL from the effective binding. Channel
  Analytics input is preserved when omitted/null and explicitly cleared by
  blank input. Manual invalid values use field-keyed Validation Problem Details.
- Normal channel mutations and logo deletion return 204 after cache invalidation;
  cache degradation returns warning details, and logo upload retains its data
  response. The SPA supports both 204 and warning-only 200 responses, maps field
  errors to controls, and keeps stable channel route links under document-ID
  breadcrumbs.
- Focused evidence: backend channel/tenancy **37 passed**, shared transport
  **24 passed**, SPA channel/breadcrumb **28 passed**, shared and SPA builds
  passed. A broader backend selection found one unrelated QuickLinks test
  expecting 200 while the endpoint returns 204; that code was not changed.
- See [ADR-026](../architecture/adr/ADR-026-stable-channel-identity-and-youtube-binding.md)
  for the accepted identity boundary. Deployment, real-browser, and
  persistent-Mongo compatibility remain rollout gates.

## Public account directory sort

Recorded delivered/focused-tested 2026-11-09:

- Mongo and mock use ascending username only, removing secondary ID sort.
  Preserve database-side escaped search/count/skip-limit/cancellation, global
  permission without channel, response shape, page 1-10000 and size 1-50.
- Equal usernames have unspecified order; mock case-insensitivity versus Mongo
  collation remains deferred. No in-memory sorting, backfill, retry fallback,
  composite index, or startup-index workaround.

Owners: Domain repository implementations and
PublicAccountRepositoryTests in the backend test project.
**2 passed/0 failed** with existing ImageSharp advisories.
Provider single-field index support, initial/search/second-page requests remain
unverified. Query rollback restores the original failing compound query; no
data/index deletion is needed.
