# Shooter Travel / Booking

## Status

Target implementation and partial delivery record. Shooter Booking is an
authenticated public-account application served independently from Shooter
Workshop.

## Ownership

- Models owns Travel Mongo records and additive public-account contact fields.
- Domain owns Travel repositories, resolver services and read models.
- ServerAPI owns authenticated public reads, mutations and report intake.
- BackOffice owns platform-global report review and visibility moderation.
- `frontend/shooter-booking.client` owns the independent browser session and
  four-section dashboard.

## Security

- The current board service requires an unexpired, non-hidden active
  intention before returning other attendees; only the contact owner must opt
  in. An organized caller receives only their own intention.
- Editing a hidden review or intention preserves its hidden state. Other
  moderation and projection guarantees below remain target behavior pending
  completion and verification.
- Every Travel endpoint requires the public-account authentication scheme.
- Writes require CSRF and a confirmed email.
- Intention details and handles are visible only to attendees and only after
  the handle owner opts in.
- Reported content remains visible until a BackOffice manager hides it.
- Hidden targets are excluded from public reads and derived projections.

BackOffice optionally runs hourly AI triage for open reports. It may create a
content-free GitHub issue for a high-confidence code issue or a sufficiently
repeated exact-match temporary error. This automation does not hide, dismiss,
restore, or otherwise moderate the reported content. Triage state is stored in
separate BackOffice collections and is shown only in the permission-protected
admin report list/detail; the public Booking contract is unchanged. Privacy
filtering is heuristic, so provider approval and synthetic pre-production
validation remain required before activation. See
[Global Feedback](../features/global-feedback.md#backoffice-automated-triage)
and [ADR-033](adr/ADR-033-feedback-report-ai-github-triage.md).

## Data

Travel collections use the `travel*` prefix. Intention expiry is enforced by a
TTL index. Range and place coordinates use GeoJSON points and 2dsphere indexes.

## Account and deployment delivery

Booking now exposes forgot-password, reset-password, check-email and
confirm-email routes using the shared account-mail UI and services with
`site: "travel"`. Fragment tokens are scrubbed before router initialization,
consumed only after explicit action, and cleared after success. The nginx
token routes use `no-store` and `no-referrer`.

The dedicated Booking workflow validates nonempty tests and checked builds,
publishes SHA/latest images and deploys the SHA through the protected
`production` environment. Runtime `VITE_API_BASE_URL` is a root upstream
origin; the browser continues using same-origin `/api/`. See
[deployment architecture](deployment.md#shooter-booking-delivery) for variables,
runtime normalization, local evidence and operator release checks.

This delivery does not implement the proposed non-transactional moderation
recovery boundary, coordinate proximity, remaining dedupe or AI advisor. No
Mongo transaction context is introduced. Scenario-backed tests currently cover
the partial contact-privacy and visibility fixes; real Mongo index verification
remains requester-owned.
