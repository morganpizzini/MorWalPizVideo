# Frontend Architecture

## Workspace Model

The frontend is a Yarn Classic workspace. Shared packages are built before applications:

1. `@morwalpizvideo/models`
2. `@morwalpizvideo/services`
3. `@morwalpiz/layout`
4. Application workspace

Shared packages are appropriate only when multiple applications genuinely consume the same contract, transport behavior, or presentation component.

The public client has an isolated account transport mode. It includes HttpOnly-cookie credentials and account CSRF headers, but never emits BackOffice bearer or channel context. Account session restoration and navigation are additive; current public routes remain unguarded.

## Shared Packages

### Models

Owns strict TypeScript API shapes. Models must represent public/admin DTOs rather than mirroring Mongo entities. Breaking changes require coordinated consumer review.

### Services

Owns:

- Endpoint constants and URL composition.
- Runtime `window.ENV` and build-time `VITE_*` API base resolution.
- Fetch-based HTTP behavior.
- Credential mode and token-provider injection.
- Shared domain API functions, organized behind the compatibility `apiService`
  facade into the stateful transport core and explicit context modules such as
  the BackOffice admin service. Direct imports from `apiService.ts` remain
  supported for compatibility.

Applications must not introduce direct `fetch` or Axios clients when this package already owns the call. Public applications set credentials to `omit`; authenticated applications use the established token/cookie flow. Service-worker network interception and downloads from arbitrary URLs issued by the API remain direct-fetch exceptions because they do not call a repository-owned endpoint.

### Layout

Owns reusable visual components used by more than one application. App-specific business workflows and routes remain local.

Public account recovery and email confirmation use shared `AccountMailPage`,
`AccountEmailNotice`, and deadline-based 60-second resend presentation. Models
own the typed contracts; services own account-CSRF transport and the dedicated
`account-mail-link` entry point. Each app imports that entry point first to capture
and remove sensitive fragments before routing/integrations, and owns its routes,
localization, and the closed `workshop` or `public-site` identifier. Layout does
not depend on services or application routing. See [ADR-031](adr/ADR-031-public-account-mail-confirmation.md).

The opt-in `@morwalpiz/layout/notifications` entry point exports the shared
toast provider, hook, and types. It uses React Bootstrap, so consumers must
provide compatible Bootstrap styles and mount the provider inside any required
localization context. The export is opt-in; importing the base layout package
does not mount a provider or add global styles. BackOffice retains its existing
`ToastNotification` import paths as compatibility re-exports.

The opt-in `@morwalpiz/layout/theme` stylesheet and appearance API own the shared
System/Light/Dark preference contract and semantic palette for the public,
Shooting Range, and Shooter Workshop clients. Preference is stored in
origin-local browser storage; it is not account data and does not synchronize
between applications. Each opted-in client loads a synchronous initial-theme
bootstrap before theme-sensitive styles, then the shared runtime handles device
changes, storage events, and the accessible selector. Existing consumers remain
unchanged unless they import the theme subpath.

## BackOffice SPA

- React 19 and React Router data routes.
- Protected root loader validates authentication.
- Feature routes use loaders, actions, and fetchers.
- Protected lazy loaders return a deferred `{ data: Promise<T> }` wrapper.
  Feature components consume `useResolvedLoaderData<T>()` inside the shared
  async boundary, not the wrapper returned by `useLoaderData`. The boundary
  renders rejected loads as errors, including promises that reject before mount.
- React Bootstrap, Lucide icons, shared services, and local reusable management components. Toasts use the shared opt-in layout notification provider through the existing BackOffice compatibility imports.
- The installable shell uses the same-origin `manifest.webmanifest` and the existing `/push-sw.js` registration. `beforeinstallprompt` is captured before router bootstrap and exposed only inside the authenticated shell; no offline cache or authenticated response caching is introduced.

Current authentication is secure HttpOnly cookie based with CSRF protection; the SPA neither stores a raw JWT nor sends browser Bearer headers. Real-browser cross-origin verification remains a release gate, not proof supplied by unit tests. Public video, Ask and Shooting ITA use isolated public transport; frozen shop retains its independent legacy instance. See [transport isolation](transport-isolation.md).

Administrative capabilities, including API-key and digital-artifact management, belong only here.

Platform email history and its unrecorded test-send utility use only the
BackOffice admin transport, with a dedicated global permission. List/detail
views disclose the best-effort recording, redaction and truncation, and render
archived content as inert text. See [ADR-032](adr/ADR-032-platform-email-history.md).

The global feedback list uses URL-backed pagination with 10, 20 or 50 items per
page. Feedback managers can select visible rows to serially update status with
each loaded revision or permanently delete them through the existing
single-record endpoints. Bulk operations report partial outcomes and revalidate;
they are not transactional and do not select rows across pages. See
[ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md).

The public-account directory follows the same visible-page selection and
sequential partial-outcome pattern for permission-gated disable. It reuses
the administrative account-directory transport and refreshes results after
mutations; selection does not span pages. Permanent deletion is visibly disabled
with an explanation, and the API blocks it without changing data until safe
cross-store cleanup is implemented. See the
[lifecycle handoff](../feature-handoffs/public-account-bulk-lifecycle-handoff.md).

Channel creation and global/self-service editing expose optional `publicBaseUrl`
configuration. QuickLinks detail generates an external `/quick-links/:url`
destination only when the selected accessible channel owns the record and has
a valid HTTP/HTTPS origin. It displays explicit configuration/ownership feedback
otherwise; there is no admin-relative or hardcoded-host fallback. Normal action
revalidation refreshes the root accessible-channel store after saves.

Channel editing keeps the stable tenant `channelId` out of editable identity
controls and allows authorized editors to change the YouTube binding. The form
derives the Studio URL rather than editing a persisted URL, round-trips the
Google Analytics link, and associates API field errors with controls. Channel
breadcrumbs display the document `id` while their links retain the stable
`channelId` route. Normal 204 mutations and warning-only 200 responses are
handled without requiring a redundant API `success` flag.

Video edit has no editable "Match Type". Edit and detail acknowledge attached
references as Empty Collection (0 videos), Single Video (1 video), or
Collection (N videos). Edit uses its existing reference state after successful
append/revalidation, not a pending draft or the compatibility wire type.
The list's existing reference-count URL rule is unchanged.

RBAC and admin user management are owned by this SPA and the BackOffice API. The `/rbac` route tree validates the HttpOnly-cookie session through `/api/auth/validate`: user lists and details require `users.view`, lifecycle mutations require the corresponding `users.create`, `users.update`, or `users.delete` leaf, and groups, memberships, and direct-permission assignments require `users.permissions.manage`. The SPA does not reproduce hierarchy rules; it consumes server-expanded permissions. `users.manage` provides the reviewed user-administration capabilities, while `backoffice.manageall` is the frontend global override. Header controls do not depend on cached display identity or localStorage authorization state; denied sessions redirect to `/forbidden` and invalid sessions to `/login`.

## Public Application

- React 19 with SSR, PWA behavior, SEO, analytics, and public routes.
- Hosted on Aruba at `https://morwalpiz.com`.
- Calls `https://morwalpiz-serverapi.azurewebsites.net` directly.
- Uses `credentials: omit` for ordinary public calls. Public account registration, sessions, and profile operations use a separate account client with `credentials: include` and CSRF; it strips BackOffice bearer and channel context.

Public account UI is additive and does not guard existing content or anonymous Web Push routes. Session restoration is server-authoritative through the HttpOnly account cookie. Production activation is currently blocked because the deployed anonymous account CSRF endpoint returns `401` despite current source/test metadata allowing anonymous access; see the public-account handoff for the required deployed-artifact and host-policy proof.

The public event-reservation journey is also additive: the homepage discovers
published events through ServerAPI and links by channel-unique slug. Existing
calendar-event-ID URLs redirect to the current slug where one is assigned and
remain usable for legacy aggregates. Event/profile routes fetch private
request state only after client-side account-session restoration. It reuses the
account transport for request creation and answer edits, preserving CSRF and
no-store behavior; private data is never part of shared SSR output.
BackOffice owns the separate channel-scoped configuration and moderation
experience, including editable slugs and duplicate-slug feedback. See
[ADR-035](adr/ADR-035-public-event-reservations.md) and the
[delivery record](../feature-handoffs/public-event-reservations-handoff.md).

Remove API-key administration routes from this application. Replace legacy `morwalpiz.it` canonical metadata with the authoritative domain.

Public calendar navigation consumes nullable response-only `matchVideoId` for
the YouTube action and `matchUrl` for collection navigation. Explicit null
means no single-video target; only responses with the field absent use the old
ID-equality rule during rolling deployment. No new route or authentication
requirement is introduced.

## Shooter Workshop

`frontend/shooter-workshop.client` is the implemented separate React/Vite workspace and
deployment unit for the private Workshop application. Its canonical browser origin is explicitly
`https://workshop.morwalpiz.com/`, mounted at `/`; it is not a route or runtime state
extension of `morwalpizvideo.client`. The workspace consumes
`@morwalpizvideo/models`, `@morwalpizvideo/services`, and `@morwalpiz/layout` and must
not import app-local public-client source.

Workshop API calls use the existing public-account transport: HttpOnly cookie
credentials and the account CSRF contract, without BackOffice bearer, API-key, or
channel context. All domain routes are protected by restored public-account session
state; login, registration, account-mail pages, legal, and session bootstrap are the anonymous exceptions.
The application owns its route loaders/actions, reconciliation indicators, and domain
workflows locally. It does not add Workshop product behavior to the BackOffice SPA.

Workshop route modules must keep server reads and mutations at the React Router
boundary. Register route-owned reads through a colocated `loader.ts`, register
route-owned mutations through a colocated `action.ts`, and export both through the
route's `index.ts` when the route manifest consumes that barrel. Components consume
loader data with React Router hooks and submit mutations with `useFetcher` and
`fetcher.Form` or `fetcher.submit`; they must not start API reads from render effects
or call Workshop mutation services directly from form callbacks. Keep local component
state only for ephemeral presentation state that is not part of the submitted form.
Actions own conversion from `FormData` to the shared service request contract,
including one idempotency key per user submission, and return structured success or
validation data for accessible feedback. Successful fetcher mutations use normal
route revalidation rather than a second component-owned reload path.

The client is a client-rendered private SPA. Its static container uses the existing
frontend Buildx/image-staging convention and receives the API origin through deployment
configuration rather than a committed URL. Local Aspire wiring exposes the Workshop
client explicitly at `http://localhost:5179` and points its development API proxy at
the ServerAPI HTTPS endpoint. Production account CORS must admit only the exact
`https://workshop.morwalpiz.com` origin.

The Workshop client is installable as a PWA. Its same-origin
`manifest.webmanifest`, application icons, and `workshop-sw.js` are served from the
static root. The worker precaches the application shell and linked static assets,
provides an SPA navigation fallback when offline, and bypasses API requests; it
does not cache authenticated API responses, handle Push, or use Background Sync.
The browser `beforeinstallprompt` event is captured before router bootstrap, while
the localized installation invitation and reopen control render only inside the
authenticated Workshop shell. Unsupported browsers retain their native
installation affordances without a custom prompt.

Offline data uses native IndexedDB in account-partitioned workspace records. A user
must sign in online and explicitly prepare the device to cache the supported route
datasets. The remembered account identity is not a credential: offline restoration
never stores the HttpOnly session cookie or a token, and the server session is
revalidated when connectivity returns. If that session is rejected while a
remembered offline account exists, the app routes to login with a warning and
does not continue authenticated actions or queued synchronization; cached device
data remains local. Shooting sessions, maintenance events,
catalogue create/archive, physical component creation, and component replacement
are queued locally with optimistic projections and client idempotency keys. On
reconnect, the foreground sync action sends operations serially through existing
authenticated APIs; server conflicts block that command and dependent work with a
visible abort reason. A component replacement is a remove-then-create sequence, not
an atomic server operation, and partial completion is reported. Confirmed sign-out
warns before deleting every local account workspace and pending command. Browser
storage persistence is requested during preparation when supported; the interface
warns when the browser does not grant it. Offline support is limited to prepared
datasets and the named operations; other views and operations remain network-bound.

Workshop localization is client-owned. The supported cultures are `it-IT` and
`en-GB`; the browser resolves the first visit from its language preferences and falls
back to Italian. An explicit selection is stored in browser-local Workshop storage and
does not roam with the public account. Culture state is mounted above authentication
and routing, so the anonymous login surface and authenticated shell share the same
selection. API routes, DTOs, timestamps, account contracts, and authorization remain
culture-neutral; locale-aware formatting is presentation-only.

The public Quick Links route `/quick-links/:url` is a standalone exception to
the public `Root` shell: it renders the configured page title and ordered link
destinations without site navigation, header, or footer. Its shared
`QuickLinksRenderer` supplies kind-based default icons, while configured
images/icons override defaults. Link kind values are persisted numeric
contracts; append new values without renumbering existing kinds.

## Shop Client

The shop is pre-production and on hold. Shared session cookies, checkout/order history and authenticated download regeneration below are intended target behavior, not a verified current release. Its existing legacy transport remains compatible and frozen.

Target workflow:

1. Load active artifact DTOs from ServerAPI.
2. Render public preview images in ordinary `<img>` elements.
3. Add an artifact to a server-owned anonymous cart.
4. Persist an order with price snapshots, including zero-price items.
5. Request or regenerate a 24-hour read-only SAS URL for the private original.

The client never receives a storage key. Payment provider and refund flows are not part of the current perimeter.

This workflow remains target design context rather than active roadmap scope.

## Shooting ITA

Shooting ITA is in scope and reuses shared layout and service behavior. Current maintained routes include home and focused video/category views. Its unused hard-coded Axios placeholder and dependency have been removed; maintained API calls use `@morwalpizvideo/services`. Preserve its local category derivation where the behavior is application-specific.

The public QuickLinks route accepts `/quick-links/:url`, matching BackOffice
destinations and the public client. The existing `/quick-link/:custom-linktree`
URL remains a compatibility alias to the same component and channel-filtered
`api/shit/quicklinks` loader; API authorization and visibility are unchanged.

## FreezerAnalysis SPA

`frontend/FreezerAnalysis.spa` is a React 19/Vite PWA in the Yarn workspace. It uses React Router routes, typed feature DTOs, and an app-specific `createApiClient({ mode: "account", baseUrl: VITE_FREEZER_API_BASE_URL })` instance from `@morwalpizvideo/services`. This keeps cookies, CSRF, error parsing, and credential isolation in the shared transport while targeting the separate FreezerAnalysis host.

The service worker precaches only the app shell and static assets; it does not cache API responses. The field snapshot and queued field events use account-partitioned IndexedDB records. Queued operations retain client-generated IDs and are reconciled through the API's idempotent field-event endpoint. Offline access is limited to previously cached snapshots; authentication and server mutations still require the API. On reconnect, an invalid server session for a remembered account routes to login with an explicit warning; cached data stays on-device, and protected routes/queued work remain unavailable until a valid session is established. BackOffice public-account deletion does not clean FreezerAnalysis's separate analysis database or private object storage.

The route bootstrap imports its route-facing surface from
`FreezerAnalysis.spa/src/routes/config.tsx`. Implementations are owned by
feature modules under `src/routes/` (`layout`, `account`, `matches`, `profile`,
`identity-review`, `match-detail`, `verification`, and `field`); the
compatibility `src/routes.tsx` file contains exports only. These modules share
the existing session and loader contracts without changing URLs,
authentication, offline snapshots, or loader behavior.

## State Management

The BackOffice SPA uses its local Zustand app store for information needed across the protected shell lifetime: logged-user display identity, server-effective permissions, session status, feature flags, accessible channels, and the selected channel id. The protected root loader hydrates this store once after session validation; feature state comes from the unscoped `GET /api/features` endpoint. The store is a UI snapshot, not an authentication authority: the HttpOnly cookie, CSRF handling, `authService` validation, and server authorization remain authoritative.

`ChannelContext` is a compatibility facade over the app store. It validates channel ids against accessible channels, persists valid selection through `@morwalpizvideo/services` (which owns `X-Channel-Id`), and revalidates channel-scoped routes. Logout and 401 handling reset the store. Do not duplicate these values in route components or local storage.

Use router loader/action/fetcher state for route-owned request data, local component state for ephemeral form and presentation state, and contexts only for compatibility or genuinely scoped providers. Do not import React Router into the store or add a second repository-wide state owner.

Products and product categories use the same central selector as the other
channel-scoped BackOffice resources. The shared service client adds
`X-Channel-Id` for both `/api/products` and `/api/productcategories`; their
loaders revalidate on selector changes and reject `channel_context` envelopes
instead of treating them as catalog DTOs. Request DTOs contain no channel id.

## Configuration

- Runtime Docker injection: `window.ENV.VITE_API_BASE_URL`.
- Vite build-time fallback: `VITE_API_BASE_URL`.
- Relative paths are development-only through Vite proxying for the public client.
- The Workshop production image builds the SPA with a relative API base and proxies
  `/api/` through its nginx ingress to the environment-owned ServerAPI upstream,
  keeping account/session cookies first-party to `workshop.morwalpiz.com`.
- The Aruba deployment must publish the Azure ServerAPI base URL.

Shop configuration differences remain frozen compatibility debt; no alignment change is authorized while the hold applies.

## Testing

All six active applications and shared services have Vitest suites executed by central CI using their own configs; BackOffice, Shooting ITA and Shoot Recorder additionally use Testing Library/jsdom. Public video has existing Blog coverage; Ask and Range include SSR/session tests. Empty suites fail. See the [delivery/test matrix](deployment.md#delivery-and-test-matrix). Existing tests do not imply complete UI/browser coverage. Shop tests are not expanded while on hold.