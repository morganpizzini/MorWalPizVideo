import { NavLink, Outlet, useLocation, useNavigate } from "react-router";
import { useEffect } from "react";
import { useBookingAuth } from "../auth/AuthProvider";
import { AppearanceSelector } from "@morwalpiz/layout";

const nav = [
  ["Dashboard", "/"], ["Ranges", "/ranges"], ["Lodging", "/lodging"],
  ["Food", "/food"], ["Rides", "/rides"],
] as const;

export default function AppShell() {
  const { loading, session, logout } = useBookingAuth();
  const navigate = useNavigate();
  const location = useLocation();
  useEffect(() => {
    if (!loading && !session.authenticated) {
      void navigate(`/account/login?returnUrl=${encodeURIComponent(location.pathname + location.search)}`, { replace: true });
    }
  }, [loading, location.pathname, location.search, navigate, session.authenticated]);
  if (loading) return <main className="booking-loading" role="status">Loading your travel workspace…</main>;
  if (!session.authenticated) return null;
  return (
    <div className="booking-shell">
      <header className="booking-header">
        <NavLink className="booking-brand" to="/" aria-label="Shooter Booking dashboard">
          <span>SB</span><strong>Shooter Booking</strong>
        </NavLink>
        <div className="booking-header-actions">
          <AppearanceSelector
            label="Appearance"
            systemLabel="System"
            lightLabel="Light"
            darkLabel="Dark"
            persistenceErrorMessage="The appearance preference could not be saved."
          />
          <NavLink className="button button-quiet" to="/account/profile">Profile</NavLink>
          <button className="button button-quiet" type="button" onClick={async () => { await logout(); await navigate("/account/login"); }}>Sign out</button>
        </div>
      </header>
      <main className="booking-main"><Outlet /></main>
      <nav className="booking-mobile-nav" aria-label="Travel sections">
        {nav.map(([label, path]) => <NavLink key={path} to={path} end={path === "/"}>{label}</NavLink>)}
      </nav>
      <nav className="booking-desktop-nav" aria-label="Travel sections">
        {nav.map(([label, path]) => <NavLink key={path} to={path} end={path === "/"}>{label}</NavLink>)}
      </nav>
    </div>
  );
}
