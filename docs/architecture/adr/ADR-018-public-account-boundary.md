# ADR-018: Public Account Boundary

## Status

Implemented locally; production rollout evidence remains open.

## Decision

Public self-service accounts use separate `PublicAccount` and `PublicAccountSession` MongoDB collections and a dedicated `PublicAccount` cookie authentication scheme in ServerAPI. Domain owns password hashing, normalized identity lookup, fixed session expiry, revocation, and security-version revalidation. Contracts expose only safe account summaries.

The global BackOffice account directory additionally exposes account email to
callers authorized with `publicaccounts.view`. Channel-scoped BackOffice
interaction details expose email to callers with `blog.interactions.view` or
`portalaccess.manage`. Public interaction DTOs do not expose email; credentials
remain excluded from all of these responses.

Registration requires both Terms acceptance and Privacy Notice acknowledgement. The accepted legal versions and server-generated UTC timestamps are persisted on the account; clients cannot provide or override this evidence. Account and session identifiers are generated as MongoDB-compatible `ObjectId` strings so the existing BSON representation remains unchanged.

The account transport is isolated from the anonymous public transport and BackOffice transport. Account requests use credentialed HttpOnly cookies and CSRF headers, while public content and anonymous Web Push continue using `credentials: omit`. Existing public routes remain anonymous and are not guarded until a future restricted feature requires it.

## Consequences

Registration, login, session restore, profile update, and logout are additive endpoints. Unique normalized username/email indexes and a session expiry TTL index are source-managed through the existing Mongo index operations. Registration and login have separate fixed-window IP rate-limit policies, with registration intentionally stricter. Push subscriptions remain browser-scoped and are not linked to accounts.

The Workshop production SPA uses a same-origin `/api/` reverse proxy to keep the
public-account cookie first-party to `workshop.morwalpiz.com`. The direct
credentialed API origin remains an explicitly configured rollback/diagnostic mode;
neither mode permits JavaScript-readable session tokens.

Production still requires exact-origin browser evidence, persistent Data Protection key storage, duplicate audits, approved index application, and deployment telemetry before this decision is considered operationally complete.
