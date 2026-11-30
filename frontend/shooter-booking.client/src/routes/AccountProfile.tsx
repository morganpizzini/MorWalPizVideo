import { useEffect, useState, type FormEvent } from "react";
import { getPublicAccountContacts, updatePublicAccountContacts } from "@morwalpizvideo/services";
import type { PublicAccountContacts } from "@morwalpizvideo/models";
import { useBookingAuth } from "../auth/AuthProvider";

export default function AccountProfile() {
  const { session } = useBookingAuth();
  const [contacts, setContacts] = useState<PublicAccountContacts>({ contactHandles: [], shareContactsWithAttendees: false });
  const [error, setError] = useState("");
  useEffect(() => { void getPublicAccountContacts().then(setContacts).catch(e => setError(e instanceof Error ? e.message : "Could not load contacts.")); }, []);
  const save = async (event: FormEvent) => {
    event.preventDefault();
    setError("");
    try { setContacts(await updatePublicAccountContacts(contacts)); } catch (e) { setError(e instanceof Error ? e.message : "Could not save contacts."); }
  };
  const setHandle = (platform: "Facebook" | "Instagram" | "WhatsApp", handle: string) =>
    setContacts(current => ({
      ...current,
      contactHandles: [
        ...current.contactHandles.filter(item => item.platform !== platform),
        ...(handle ? [{ platform, handle }] : []),
      ],
    }));
  return (
    <div className="booking-page">
      <header className="booking-page-header"><p className="booking-kicker">Account</p><h1>{session.account?.displayName || session.account?.username}</h1></header>
      <section className="booking-panel">
        <h2>Contact handles</h2>
        {error && <p role="alert" className="booking-error">{error}</p>}
        <form onSubmit={save}>
          {(["Facebook", "Instagram", "WhatsApp"] as const).map(platform => (
            <label key={platform}>{platform}<input value={contacts.contactHandles.find(item => item.platform === platform)?.handle ?? ""}
              onChange={event => setHandle(platform, event.target.value)} /></label>
          ))}
          <label className="booking-check"><input type="checkbox" checked={contacts.shareContactsWithAttendees}
            onChange={event => setContacts(current => ({ ...current, shareContactsWithAttendees: event.target.checked }))} />
            Show my contacts to fellow attendees</label>
          <button className="button button-primary" type="submit">Save contacts</button>
        </form>
      </section>
    </div>
  );
}
