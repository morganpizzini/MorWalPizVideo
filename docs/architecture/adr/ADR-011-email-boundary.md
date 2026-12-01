# ADR-011: Provider-Neutral Transactional Email

- **Status:** Accepted
- **Date:** 2026-08-01

## Context

The original decision deferred customer/shop email. Active account, newsletter
and form workflows now send email from ServerAPI and BackOffice. Their previous
separate `System.Net.Mail.SmtpClient` implementations did not support Aruba's
implicit TLS connection on port 465. Shop remains outside this change.

## Decision

Domain owns the neutral `IEmailSender` contract, message/result, MailKit SMTP
implementation, transport fake and `AddEmailDelivery` registration. Existing
account/newsletter interfaces remain thin feature adapters; they do not own
SMTP connections. This is shared in-process functionality, not a remote service.

Both hosts select the complete `PublicAccount:Mail:Smtp` configuration when
present, otherwise `Newsletter:Smtp`, using the same options instance for
sending and history metadata. Existing Key Vault keys remain unchanged.
TLS-enabled port 465 uses implicit TLS; other TLS ports require STARTTLS.
Default certificate verification is retained. Explicit legacy plaintext
configuration remains supported outside the account workflow.

Workflow ownership determines the host. Templates, account tokens, queue
admission, retry/suppression rules and best-effort history remain with their
current owners. The shared sender performs no automatic retries and translates
transport failures to the existing `System.Net.Mail.SmtpException` contract,
preserving SMTP status and cancellation semantics.

## Alternatives

- Bind directly to one vendor SDK: rejected because no provider precedent exists and portability is inexpensive at the boundary.
- Use mailbox SMTP unconditionally: rejected because delivery telemetry and webhook handling may be limited.
- New remote email microservice: rejected; existing shared Domain ownership
  provides centralization without new network/authentication/queue boundaries.

## Consequences

Both active hosts use one implementation and configuration policy. MailKit is
an additional Domain dependency. Sender verification, SPF/DKIM/DMARC and actual
mailbox delivery remain operational responsibilities; acceptance is not delivery.
See the [implementation record](../../feature-handoffs/aruba-smtps-handoff.md).

## Migration And Rollback

Drain old host instances when selecting implicit TLS: old binaries cannot use
port 465. Keep legacy configuration for compatibility; ServerAPI newsletter now
intentionally uses the shared section when available. There is no data migration.
Rolling back the old transport cannot restore delivery unless a working
STARTTLS configuration is independently available; prefer a forward fix.

## Validation

Focused transport tests cover implicit TLS, STARTTLS, certificate rejection,
no downgrade, authentication errors, SMTP status and cancellation. Host tests
verify shared/legacy selection and test/account delegation. Existing account,
history, newsletter delivery and form processing regressions pass; deployed
Key Vault access and actual delivery remain release checks.