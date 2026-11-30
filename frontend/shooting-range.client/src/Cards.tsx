import { useCallback, useEffect, useState, type FormEvent } from "react";
import {
  adminCardRequests, adminCardSizes, adminUserCards, assignCard, cardUsage,
  decideCardRequest, myCards, requestCard, saveCardSizes, setCardPaid,
  type AdminUser, type CardProfile, type CardRequest, type CardUsagePage, type PunchCard,
} from "./api";
import { Shell, type SessionViewProps } from "./App";
import { bookingStatus } from "./schedule";

function message(reason: unknown): string {
  return reason instanceof Error ? reason.message : "Operazione non riuscita. Riprova.";
}

function CardHistory({ card, timeZone }: { card: PunchCard; timeZone: string }) {
  const [page, setPage] = useState(0);
  const [data, setData] = useState<CardUsagePage | null>(null);
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    setData(null);
    setError("");
    cardUsage(card.id, page, controller.signal).then(setData).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(message(reason));
    });
    return () => controller.abort();
  }, [card.id, page, revision]);
  return (
    <div>
      {error && <p role="alert">{error} <button type="button" onClick={() => setRevision((value) => value + 1)}>Riprova</button></p>}
      {!data && !error && <p role="status">Caricamento utilizzi...</p>}
      {data && (data.items.length ? (
        <>
          <ul>{data.items.map((item) => (
            <li key={item.bookingId}>
              {item.localDate} · {new Date(item.startUtc).toLocaleTimeString("it-IT", { timeZone, hour: "2-digit", minute: "2-digit" })}
              –{new Date(item.endUtc).toLocaleTimeString("it-IT", { timeZone, hour: "2-digit", minute: "2-digit" })}
              {" "}· Postazione {item.bayCode} · {bookingStatus(item.status)}
            </li>
          ))}</ul>
          <div className="action-group">
            <button type="button" disabled={page === 0} onClick={() => setPage(page - 1)}>Precedente</button>
            <span>Pagina {page + 1}</span>
            <button type="button" disabled={(page + 1) * data.pageSize >= data.totalCount} onClick={() => setPage(page + 1)}>Successiva</button>
          </div>
        </>
      ) : <p className="range-empty">Nessun utilizzo registrato.</p>)}
    </div>
  );
}

export function Profile({ account, onLogout, loggingOut }: SessionViewProps) {
  const [profile, setProfile] = useState<CardProfile | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [size, setSize] = useState("");
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const refresh = () => setRevision((value) => value + 1);
    window.addEventListener("focus", refresh);
    window.addEventListener("range-card-changed", refresh);
    return () => {
      window.removeEventListener("focus", refresh);
      window.removeEventListener("range-card-changed", refresh);
    };
  }, []);
  useEffect(() => {
    const controller = new AbortController();
    setProfile(null);
    setError("");
    myCards(controller.signal).then(setProfile).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(message(reason));
    });
    return () => controller.abort();
  }, [account.id, revision]);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError("");
    setNotice("");
    try {
      await requestCard(Number(size));
      setNotice("Richiesta tessera inviata.");
      setSize("");
      setRevision((value) => value + 1);
      window.dispatchEvent(new Event("range-card-changed"));
    } catch (reason) { setError(message(reason)); }
    finally { setBusy(false); }
  }
  return (
    <Shell account={account} onLogout={onLogout} loggingOut={loggingOut}>
      <section className="booking-heading"><h1>Il mio profilo</h1></section>
      <section className="range-panel">
        <h2>Le mie tessere</h2>
        {error && <p role="alert" className="range-error">{error} <button type="button" onClick={() => setRevision((value) => value + 1)}>Riprova</button></p>}
        {notice && <p role="status" className="range-success">{notice}</p>}
        {!profile && !error && <p role="status">Caricamento tessere...</p>}
        {profile && <>
          {profile.cards.length ? profile.cards.map((card) => (
            <details key={card.id}>
              <summary>{card.remaining} / {card.entrances} ingressi disponibili · {card.isPaid ? "Segnata come pagata" : "Da pagare"}</summary>
              <CardHistory card={card} timeZone={profile.timeZone} />
            </details>
          )) : <p className="range-empty">Non hai ancora tessere.</p>}
          <h3>Richiedi una tessera</h3>
          {profile.requests.some((item) => item.status === 0) ? (
            <p role="status">Hai una richiesta in attesa di approvazione.</p>
          ) : profile.sizes.length ? (
            <form onSubmit={submit}>
              <label>Numero di ingressi
                <select required value={size} onChange={(event) => setSize(event.target.value)} disabled={busy}>
                  <option value="">Seleziona</option>
                  {profile.sizes.map((value) => <option key={value} value={value}>{value}</option>)}
                </select>
              </label>
              <button type="submit" className="button button-primary" disabled={busy || !size}>Richiedi</button>
            </form>
          ) : <p className="range-empty">Nessuna tessera disponibile per la richiesta.</p>}
          {profile.requests.length > 0 && <ul>
            {profile.requests.map((item) => <li key={item.id}>{item.entrances} ingressi · {["In attesa", "Approvata", "Rifiutata"][item.status]}</li>)}
          </ul>}
        </>}
      </section>
    </Shell>
  );
}

export function AdminCardSettings({ users }: { users: AdminUser[] }) {
  const [sizes, setSizes] = useState<number[] | null>(null);
  const [draft, setDraft] = useState("");
  const [userId, setUserId] = useState("");
  const [profile, setProfile] = useState<CardProfile | null>(null);
  const [entrances, setEntrances] = useState("");
  const [paid, setPaid] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    adminCardSizes(controller.signal).then((values) => {
      setSizes(values);
      setDraft(values.join(", "));
    }).catch((reason: unknown) => { if (!controller.signal.aborted) setError(message(reason)); });
    return () => controller.abort();
  }, [revision]);
  useEffect(() => {
    const controller = new AbortController();
    setProfile(null);
    if (userId) adminUserCards(userId, controller.signal).then(setProfile).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(message(reason));
    });
    return () => controller.abort();
  }, [userId, revision]);
  async function perform(action: () => Promise<unknown>, success: string) {
    if (busy) return;
    setBusy(true);
    setError("");
    setNotice("");
    try {
      await action();
      setNotice(success);
      setRevision((value) => value + 1);
      window.dispatchEvent(new Event("range-card-changed"));
    } catch (reason) { setError(message(reason)); }
    finally { setBusy(false); }
  }
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = draft.trim() ? draft.split(",").map((value) => Number(value.trim())) : [];
    if (values.some((value) => !Number.isInteger(value) || value < 1 || value > 10000) || new Set(values).size !== values.length) {
      setError("Inserisci numeri interi diversi tra 1 e 10000, separati da virgole.");
      return;
    }
    void perform(() => saveCardSizes(values), "Tipi di tessera salvati.");
  }
  return (
    <section className="range-panel">
      <h2>Tessere ingressi</h2>
      {error && <p role="alert" className="range-error">{error} <button type="button" onClick={() => setRevision((value) => value + 1)}>Riprova</button></p>}
      {notice && <p role="status" className="range-success">{notice}</p>}
      {sizes === null && !error && <p role="status">Caricamento tessere...</p>}
      {sizes !== null && <>
        <form onSubmit={save}>
          <label>Ingressi disponibili, separati da virgole
            <input value={draft} onChange={(event) => setDraft(event.target.value)} disabled={busy} placeholder="5, 10, 15" />
          </label>
          <button type="submit" className="button button-primary" disabled={busy}>Salva tipi</button>
        </form>
        <h3>Assegna e consulta tessere</h3>
        <label>Utente
          <select value={userId} onChange={(event) => setUserId(event.target.value)} disabled={busy}>
            <option value="">Seleziona</option>
            {users.filter((user) => user.status === 1).map((user) => <option key={user.id} value={user.id}>{user.firstName} {user.lastName} · {user.username}</option>)}
          </select>
        </label>
        {userId && !profile && !error && <p role="status">Caricamento tessere utente...</p>}
        {profile && <>
          {profile.cards.length ? <ul className="record-list">{profile.cards.map((card) => <li key={card.id}>
            <span>{card.remaining} / {card.entrances} ingressi · {card.isPaid ? "Segnata come pagata" : "Da pagare"}</span>
            <button type="button" disabled={busy} onClick={() => void perform(() => setCardPaid(card.id, !card.isPaid), "Stato della tessera aggiornato.")}>
              {card.isPaid ? "Segna da pagare" : "Segna pagata"}
            </button>
          </li>)}</ul> : <p className="range-empty">Nessuna tessera assegnata.</p>}
          <form onSubmit={(event) => {
            event.preventDefault();
            if (entrances && paid) void perform(() => assignCard(userId, Number(entrances), paid === "yes"), "Tessera assegnata.");
          }}>
            <label>Ingressi
              <select required value={entrances} onChange={(event) => setEntrances(event.target.value)} disabled={busy}>
                <option value="">Seleziona</option>
                {sizes.map((value) => <option key={value} value={value}>{value}</option>)}
              </select>
            </label>
            <label>Stato tessera
              <select required value={paid} onChange={(event) => setPaid(event.target.value)} disabled={busy}>
                <option value="">Seleziona</option><option value="yes">Pagata</option><option value="no">Da pagare</option>
              </select>
            </label>
            <button type="submit" className="button button-primary" disabled={busy || !entrances || !paid}>Assegna tessera</button>
          </form>
        </>}
      </>}
    </section>
  );
}

export function PendingCardRequests({ users, onChange }: { users: AdminUser[]; onChange: () => void }) {
  const [requests, setRequests] = useState<CardRequest[] | null>(null);
  const [error, setError] = useState("");
  const [paid, setPaid] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  const refresh = useCallback(() => setRevision((value) => value + 1), []);
  useEffect(() => {
    window.addEventListener("focus", refresh);
    return () => window.removeEventListener("focus", refresh);
  }, [refresh]);
  useEffect(() => {
    const controller = new AbortController();
    adminCardRequests(controller.signal).then((items) => { setRequests(items); setError(""); }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(message(reason));
    });
    return () => controller.abort();
  }, [revision]);
  async function decide(id: string, approved: boolean) {
    if (busy || (approved && !paid[id])) return;
    setBusy(true);
    setError("");
    try {
      await decideCardRequest(id, approved, approved ? paid[id] === "yes" : null);
      refresh();
      onChange();
      window.dispatchEvent(new Event("range-card-changed"));
    } catch (reason) { setError(message(reason)); }
    finally { setBusy(false); }
  }
  if (!error && requests?.length === 0) return null;
  return <section className="range-panel">
    <h2>Richieste tessera</h2>
    {error && <p role="alert" className="range-error">{error} <button type="button" onClick={refresh}>Riprova</button></p>}
    {!requests && !error && <p role="status">Caricamento richieste...</p>}
    {requests && <ul className="record-list">{requests.map((item) => {
      const user = users.find((value) => value.id === item.userId);
      return <li key={item.id}>
        <span>{user ? `${user.firstName} ${user.lastName} · ${user.username}` : item.userId} · {item.entrances} ingressi</span>
        <label>Stato tessera
          <select value={paid[item.id] ?? ""} onChange={(event) => setPaid({ ...paid, [item.id]: event.target.value })} disabled={busy}>
            <option value="">Seleziona</option><option value="yes">Pagata</option><option value="no">Da pagare</option>
          </select>
        </label>
        <div className="action-group">
          <button type="button" disabled={busy || !paid[item.id]} onClick={() => void decide(item.id, true)}>Approva</button>
          <button type="button" disabled={busy} onClick={() => void decide(item.id, false)}>Rifiuta</button>
        </div>
      </li>;
    })}</ul>}
  </section>;
}
