import { useState, type FormEvent, type ReactNode } from "react";
import { useLocation } from "react-router";
import { AccountForm, AccountMailPage, AppearanceSelector } from "@morwalpiz/layout";
import { confirmPublicEmail, requestPublicEmailConfirmation, requestPublicPasswordReset, resetPublicPassword, getPublicAccountMailErrorMessage, restorePublicAccountDeletion } from "@morwalpizvideo/services";
import { getAccountMailLink, clearAccountMailLink } from "@morwalpizvideo/services/account-mail-link";
import type { PublicAccountTokenRequest } from "@morwalpizvideo/models";
import { LanguageSelector } from "../components/LanguageSelector";
import { useI18n } from "../i18n";

export default function AccountMail() {
  const { t } = useI18n();
  const location = useLocation();
  const [link] = useState(getAccountMailLink);
  const mode = location.pathname === "/account/forgot-password" ? "request-reset" : location.pathname === "/account/reset-password"
    ? "reset" : location.pathname === "/account/check-email" ? "check-email"
      : location.pathname === "/account/restore-deletion" ? "restore-deletion" : "confirm";
  const header = (
    <div className="account-header-controls">
      <LanguageSelector />
      <AppearanceSelector label={t("Appearance")}
        systemLabel={t("System")} lightLabel={t("Light")} darkLabel={t("Dark")}
        persistenceErrorMessage={t("Your appearance choice will last only for this visit because browser storage is unavailable.")} />
    </div>
  );
  if (mode === "restore-deletion") {
    return <RestoreDeletionPage link={link} header={header} />;
  }
  return <AccountMailPage key={mode} mode={mode} t={t} link={link} initialEmail={typeof location.state?.email === "string" ? location.state.email : ""}
    initiallyRequested={location.state?.confirmationEmailStatus === "requested"}
    requestPath={mode === "confirm" ? "/account/check-email" : "/account/forgot-password"}
    submitClassName="button button-primary"
    header={header}
    errorMessage={(error) => t(getPublicAccountMailErrorMessage(error))}
    onRequest={(email) => mode === "request-reset"
      ? requestPublicPasswordReset({ email, site: "workshop" })
      : requestPublicEmailConfirmation({ email, site: "workshop" })}
    onConsume={async (token, password) => {
      if (mode === "reset") await resetPublicPassword({ ...token, password });
      else await confirmPublicEmail(token);
      clearAccountMailLink();
    }} />;
}

function RestoreDeletionPage({
  link,
  header,
}: {
  link: PublicAccountTokenRequest | null;
  header: ReactNode;
}) {
  const { t } = useI18n();
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!link || pending) return;
    setError("");
    setPending(true);
    try {
      await restorePublicAccountDeletion(link);
      clearAccountMailLink();
      setMessage(t("Your deletion request was cancelled. Sign in to continue."));
    } catch (requestError) {
      setError(t(getPublicAccountMailErrorMessage(requestError)));
    } finally {
      setPending(false);
    }
  };

  return (
    <AccountForm
      title={t("Restore account")}
      submitLabel={t("Cancel deletion")}
      pendingLabel={t("Restoring account…")}
      submitClassName="button button-primary"
      header={header}
      onSubmit={(event) => void submit(event)}
      error={error || (!link ? t("This recovery link is missing or invalid.") : "")}
      message={message}
      submitDisabled={!link || !!message}
    >
      <p>
        {t("You can restore your account with this link before the retention deadline. Opening the link alone does not restore it.")}
      </p>
      {message && <a href="/account/login">{t("Sign in")}</a>}
    </AccountForm>
  );
}
