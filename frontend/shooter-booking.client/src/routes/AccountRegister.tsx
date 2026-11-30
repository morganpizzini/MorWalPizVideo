import { useState, type FormEvent } from "react";
import { Link } from "react-router";
import { registerPublicAccount, getPublicAccountErrorMessage } from "@morwalpizvideo/services";

export default function AccountRegister() {
  const [username, setUsername] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [done, setDone] = useState(false);
  const [error, setError] = useState("");
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError("");
    try {
      await registerPublicAccount({ site: "travel", username, email, password, displayName: username, termsAccepted: true, privacyNoticeAcknowledged: true });
      setDone(true);
    } catch (requestError) { setError(getPublicAccountErrorMessage(requestError)); }
  };
  if (done) return <main className="booking-auth"><section className="booking-auth-panel"><h1>Check your email</h1><p>Confirm your address before using Shooter Booking.</p><Link to="/account/check-email" state={{ email }}>Request another confirmation email</Link><Link to="/account/login">Back to sign in</Link></section></main>;
  return (
    <main className="booking-auth">
      <form className="booking-auth-panel" onSubmit={submit}>
        <p className="booking-kicker">Shooter Booking</p><h1>Create account</h1>
        {error && <p role="alert" className="booking-error">{error}</p>}
        <label>Username<input value={username} onChange={e => setUsername(e.target.value)} required minLength={3} /></label>
        <label>Email<input type="email" value={email} onChange={e => setEmail(e.target.value)} required /></label>
        <label>Password<input type="password" value={password} onChange={e => setPassword(e.target.value)} required minLength={8} /></label>
        <button className="button button-primary" type="submit">Create account</button>
        <Link to="/account/login">Already registered</Link>
      </form>
    </main>
  );
}
