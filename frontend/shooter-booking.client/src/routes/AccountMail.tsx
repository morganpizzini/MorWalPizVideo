import { useState } from "react";
import { useLocation } from "react-router";
import { AccountMailPage } from "@morwalpiz/layout";
import {
  confirmPublicEmail,
  getPublicAccountMailErrorMessage,
  requestPublicEmailConfirmation,
  requestPublicPasswordReset,
  resetPublicPassword,
} from "@morwalpizvideo/services";
import { clearAccountMailLink, getAccountMailLink } from "@morwalpizvideo/services/account-mail-link";

export default function AccountMail() {
  const location = useLocation();
  const [link] = useState(getAccountMailLink);
  const mode = location.pathname === "/account/forgot-password" ? "request-reset"
    : location.pathname === "/account/reset-password" ? "reset"
      : location.pathname === "/account/check-email" ? "check-email" : "confirm";

  return (
    <div className="booking-account-mail">
      <AccountMailPage
        key={mode}
        mode={mode}
        t={message => message}
        link={link}
        initialEmail={typeof location.state?.email === "string" ? location.state.email : ""}
        initiallyRequested={location.state?.confirmationEmailStatus === "requested"}
        requestPath={mode === "confirm" ? "/account/check-email" : "/account/forgot-password"}
        submitClassName="button button-primary"
        errorMessage={getPublicAccountMailErrorMessage}
        onRequest={email => mode === "request-reset"
          ? requestPublicPasswordReset({ email, site: "travel" })
          : requestPublicEmailConfirmation({ email, site: "travel" })}
        onConsume={async (token, password) => {
          if (mode === "reset") await resetPublicPassword({ ...token, password });
          else await confirmPublicEmail(token);
          clearAccountMailLink();
        }}
      />
    </div>
  );
}
