import { useState, type FormEvent } from "react";
import { Link, useNavigate, useSearchParams } from "react-router";
import { loginPublicAccount, getPublicAccountErrorMessage } from "@morwalpizvideo/services";
import { useBookingAuth } from "../auth/AuthProvider";

export default function AccountLogin() {
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { updateSession } = useBookingAuth();
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError("");
    try {
      const session = await loginPublicAccount({ site: "travel", identifier, password });
      updateSession(session);
      if (!session.authenticated) {
        void navigate("/account/check-email", { replace: true });
        return;
      }
      void navigate(searchParams.get("returnUrl") || "/", { replace: true });
    } catch (requestError) { setError(getPublicAccountErrorMessage(requestError)); }
  };
  return (
    <main className="booking-auth">
      <form className="booking-auth-panel" onSubmit={submit}>
        <p className="booking-kicker">Shooter Booking</p><h1>Sign in</h1>
        {error && <p role="alert" className="booking-error">{error}</p>}
        <label>Email or username<input value={identifier} onChange={e => setIdentifier(e.target.value)} required autoComplete="username" /></label>
        <label>Password<input type="password" value={password} onChange={e => setPassword(e.target.value)} required autoComplete="current-password" /></label>
        <button className="button button-primary" type="submit">Sign in</button>
        <Link to="/account/forgot-password">Forgot your password?</Link>
        <Link to="/account/register">Create an account</Link>
      </form>
    </main>
  );
}
