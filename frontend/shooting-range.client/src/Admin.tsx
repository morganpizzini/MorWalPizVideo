import { useEffect, useState } from "react";
import { Link, useFetcher } from "react-router";
import { TabbedWorkspace, type TabbedWorkspaceTab } from "@morwalpiz/layout";
import { Shell, type SessionViewProps } from "./App";
import type { AdminUser, Bay, BookingPolicy, Closure, NoShowRule, RangeConfig } from "./api";
import { AdminCardSettings } from "./Cards";
import { RangeDeferred, RangeSkeleton, RouteSessionError } from "./Loading";
import type {
  ActionResult,
  AdminRouteData,
  SessionErrorData,
} from "./routeData";
import { accountStatus } from "./schedule";

type ClosureDraft = {
  localDate: string;
  bayId: string;
  reason: string;
};
const dayNames = [
  "Domenica",
  "Lunedi",
  "Martedi",
  "Mercoledi",
  "Giovedi",
  "Venerdi",
  "Sabato",
];

function TimeField({
  label,
  value,
  onChange,
}: {
  label: string;
  value: string | null;
  onChange: (value: string | null) => void;
}) {
  return (
    <label>
      {label}
      <input
        type="time"
        required
        step={60}
        value={value?.slice(0, 5) ?? ""}
        onChange={(event) =>
          onChange(event.target.value ? `${event.target.value}:00` : null)
        }
      />
    </label>
  );
}

export function ConfigForm({
  initial,
  busy,
  onSave,
  onDraftChange,
}: {
  initial: RangeConfig;
  busy: boolean;
  onSave: (config: RangeConfig) => Promise<void>;
  onDraftChange: (config: RangeConfig) => void;
}) {
  const [config, setConfig] = useState(initial);
  useEffect(() => setConfig(initial), [initial]);
  function updateConfig(value: RangeConfig) {
    setConfig(value);
    onDraftChange(value);
  }
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        void onSave({
          ...config,
          hourlyMinutes: config.sessionMode === 3 ? config.hourlyMinutes : 60,
        });
      }}
    >
      <fieldset className="form-grid" disabled={busy}>
        <legend>Calendario e sessioni</legend>
        <label>
          Nome del campo
          <input
            required
            maxLength={120}
            value={config.name}
            onChange={(event) =>
              updateConfig({ ...config, name: event.target.value })
            }
          />
        </label>
        <label>
          Fuso orario
          <input
            required
            value={config.timeZone}
            onChange={(event) =>
              updateConfig({ ...config, timeZone: event.target.value })
            }
          />
        </label>
        <label className="wide-field">
          Modalita
          <select
            value={config.sessionMode}
            onChange={(event) =>
              updateConfig({
                ...config,
                sessionMode: Number(
                  event.target.value,
                ) as RangeConfig["sessionMode"],
              })
            }
          >
            <option value={0}>Mattina o pomeriggio intero</option>
            <option value={1}>60 minuti, mattina e pomeriggio con pausa</option>
            <option value={2}>60 minuti, apertura continua</option>
            <option value={3}>Sessioni intere o intervalli consecutivi</option>
          </select>
        </label>
        {config.sessionMode === 2 ? (
          <>
            <TimeField
              label="Apertura continua"
              value={config.continuousStart}
              onChange={(value) =>
                updateConfig({ ...config, continuousStart: value })
              }
            />
            <TimeField
              label="Chiusura continua"
              value={config.continuousEnd}
              onChange={(value) =>
                updateConfig({ ...config, continuousEnd: value })
              }
            />
          </>
        ) : (
          <>
            <TimeField
              label="Apertura mattina"
              value={config.morningStart}
              onChange={(value) =>
                updateConfig({ ...config, morningStart: value ?? "" })
              }
            />
            <TimeField
              label="Chiusura mattina"
              value={config.morningEnd}
              onChange={(value) =>
                updateConfig({ ...config, morningEnd: value ?? "" })
              }
            />
            <TimeField
              label="Apertura pomeriggio"
              value={config.afternoonStart}
              onChange={(value) =>
                updateConfig({ ...config, afternoonStart: value ?? "" })
              }
            />
            <TimeField
              label="Chiusura pomeriggio"
              value={config.afternoonEnd}
              onChange={(value) =>
                updateConfig({ ...config, afternoonEnd: value ?? "" })
              }
            />
          </>
        )}
        <div className="wide-field">
          <span className="field-label">Giorni di apertura</span>
          <div className="check-group">
            {dayNames.map((name, day) => (
              <label className="check-label" key={day}>
                <input
                  type="checkbox"
                  checked={config.openingDays.includes(day)}
                  onChange={(event) =>
                    updateConfig({
                      ...config,
                      openingDays: event.target.checked
                        ? [...config.openingDays, day]
                        : config.openingDays.filter((value) => value !== day),
                    })
                  }
                />
                {name}
              </label>
            ))}
          </div>
        </div>
        <label>
          Rilascio priorità bay (giorni prima)
          <input
            type="number"
            min={0}
            max={365}
            required
            value={config.reservedReleaseDaysBefore}
            onChange={(event) =>
              updateConfig({
                ...config,
                reservedReleaseDaysBefore: Number(event.target.value),
              })
            }
          />
        </label>
        {config.sessionMode === 3 ? (
          <label>
            Durata intervallo
            <select
              value={config.hourlyMinutes}
              onChange={(event) =>
                updateConfig({ ...config, hourlyMinutes: Number(event.target.value) })
              }
            >
              <option value={60}>60 minuti</option>
              <option value={120}>120 minuti</option>
            </select>
          </label>
        ) : (
          <div>
            <span className="field-label">Durata slot orari</span>
            <output>60 minuti (fissa)</output>
          </div>
        )}
        {((config.sessionMode === 3 && initial.hourlyMinutes !== 60 && initial.hourlyMinutes !== 120) ||
          (config.sessionMode !== 3 && initial.hourlyMinutes !== 60)) && (
          <p role="alert" className="error wide-field">
            Durata precedente non valida: {initial.hourlyMinutes} minuti.
            Correggi la configurazione prima di accettare nuove prenotazioni.
          </p>
        )}
        <button type="submit" className="button button-primary">Salva configurazione</button>
      </fieldset>
    </form>
  );
}

export function BookingPolicyForm({
  initial,
  busy,
  onSave,
}: {
  initial: BookingPolicy;
  busy: boolean;
  onSave: (policy: BookingPolicy) => Promise<void>;
}) {
  const [policy, setPolicy] = useState(initial);
  useEffect(() => setPolicy(initial), [initial]);

  function updateRule(id: string, values: Partial<NoShowRule>) {
    setPolicy((current) => ({
      ...current,
      noShowRules: current.noShowRules.map((rule) =>
        rule.id === id ? { ...rule, ...values } : rule,
      ),
    }));
  }

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        void onSave(policy);
      }}
    >
      <fieldset className="form-grid booking-policy-form" disabled={busy}>
        <legend>Cancellazione e avvisi di mancata presenza</legend>
        <label>
          Giorni minimi prima della prenotazione
          <input
            type="number"
            min={0}
            max={3650}
            required
            value={policy.minimumCancellationDays}
            onChange={(event) => setPolicy({
              ...policy,
              minimumCancellationDays: Number(event.target.value),
            })}
          />
        </label>
        <p className="muted wide-field">
          Con 0 giorni si può annullare per tutta la data locale della prenotazione.
          Con 2 giorni si può annullare fino all'intera data locale di due giorni prima.
          Dopo la scadenza, il membro deve contattare il campo.
        </p>
        <div className="wide-field">
          <div className="section-heading">
            <h3>Regole di avviso</h3>
            <button
              type="button"
              className="button button-quiet"
              disabled={policy.noShowRules.length >= 20}
              onClick={() => setPolicy({
                ...policy,
                noShowRules: [...policy.noShowRules, {
                  id: crypto.randomUUID(),
                  occurrenceThreshold: 5,
                  windowDays: 90,
                  label: "",
                }],
              })}
            >
              Aggiungi regola
            </button>
          </div>
          <p className="muted">
            Gli avvisi informano gli amministratori e non impediscono prenotazioni o decisioni.
            Ogni regola mostra un avviso quando il numero raggiunge la soglia nella finestra indicata.
          </p>
          {policy.noShowRules.length ? (
            <ol className="booking-policy-rules">
              {policy.noShowRules.map((rule) => (
                <li key={rule.id}>
                  <label>
                    Descrizione breve
                    <input
                      required
                      maxLength={80}
                      value={rule.label}
                      onChange={(event) => updateRule(rule.id, { label: event.target.value })}
                    />
                  </label>
                  <label>
                    Mancate presenze
                    <input
                      type="number"
                      min={1}
                      max={1_000_000}
                      required
                      value={rule.occurrenceThreshold}
                      onChange={(event) => updateRule(rule.id, { occurrenceThreshold: Number(event.target.value) })}
                    />
                  </label>
                  <label>
                    Finestra (giorni)
                    <input
                      type="number"
                      min={1}
                      max={3650}
                      required
                      value={rule.windowDays}
                      onChange={(event) => updateRule(rule.id, { windowDays: Number(event.target.value) })}
                    />
                  </label>
                  <button
                    type="button"
                    className="button button-quiet"
                    aria-label={`Rimuovi regola ${rule.label || "senza descrizione"}`}
                    onClick={() => setPolicy({
                      ...policy,
                      noShowRules: policy.noShowRules.filter((item) => item.id !== rule.id),
                    })}
                  >
                    Rimuovi
                  </button>
                </li>
              ))}
            </ol>
          ) : (
            <p className="range-empty">Nessun avviso configurato.</p>
          )}
        </div>
        <button type="submit" className="button button-primary">Salva regole</button>
      </fieldset>
    </form>
  );
}

export function BayForm({
  initial,
  users,
  mechanismTypes,
  busy,
  onSave,
  onDraftChange,
}: {
  initial: Bay;
  users: AdminUser[];
  mechanismTypes: { id: string; name: string }[];
  busy: boolean;
  onSave: (bay: Bay) => Promise<void>;
  onDraftChange: (bay: Bay) => void;
}) {
  const [bay, setBay] = useState(initial);
  const [prioritySearch, setPrioritySearch] = useState("");
  const [selectedPriorityUserId, setSelectedPriorityUserId] = useState("");
  useEffect(() => setBay(initial), [initial]);
  useEffect(() => {
    setPrioritySearch("");
    setSelectedPriorityUserId("");
  }, [initial]);
  function updateBay(value: Bay) {
    setBay(value);
    onDraftChange(value);
  }
  const prioritySearchTerm = prioritySearch.trim().toLowerCase();
  const availablePriorityUsers = users.filter((user) => {
    if (bay.whitelistUserIds.includes(user.id)) return false;
    const searchableName =
      `${user.firstName} ${user.lastName} ${user.username}`.toLowerCase();
    return searchableName.includes(prioritySearchTerm);
  });
  const selectedPriorityUser = users.find(
    (user) => user.id === selectedPriorityUserId,
  );
  function addPriorityUser() {
    if (!selectedPriorityUser || bay.whitelistUserIds.includes(selectedPriorityUser.id)) return;
    updateBay({
      ...bay,
      whitelistUserIds: [...bay.whitelistUserIds, selectedPriorityUser.id],
    });
    setPrioritySearch("");
    setSelectedPriorityUserId("");
  }
  function removePriorityUser(userId: string) {
    updateBay({
      ...bay,
      whitelistUserIds: bay.whitelistUserIds.filter((id) => id !== userId),
    });
  }
  function priorityUserLabel(userId: string) {
    const user = users.find((item) => item.id === userId);
    if (!user) return userId;
    const fullName = `${user.firstName} ${user.lastName}`.trim();
    return fullName ? `${fullName} (@${user.username})` : user.username;
  }
  function updateMechanism(
    index: number,
    update: Partial<Bay["mechanisms"][number]>,
  ) {
    updateBay({
      ...bay,
      mechanisms: bay.mechanisms.map((mechanism, position) =>
        position === index ? { ...mechanism, ...update } : mechanism,
      ),
    });
  }
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        void onSave(bay);
      }}
    >
      <fieldset className="form-grid" disabled={busy}>
        <legend>Bay {initial.code || "nuova"}</legend>
        <label>
          Codice
          <input
            required
            maxLength={40}
            value={bay.code}
            onChange={(event) => updateBay({ ...bay, code: event.target.value })}
          />
        </label>
        <label>
          Stato
          <select
            value={bay.status}
            onChange={(event) =>
              updateBay({ ...bay, status: Number(event.target.value) })
            }
          >
            <option value={0}>Disponibile</option>
            <option value={1}>Manutenzione</option>
            <option value={2}>Disabilitata</option>
          </select>
        </label>
        <label className="wide-field">
          Descrizione
          <input
            maxLength={1000}
            value={bay.description}
            onChange={(event) =>
              updateBay({ ...bay, description: event.target.value })
            }
          />
        </label>
        <label>
          Bersagli
          <input
            type="number"
            min={0}
            step={1}
            required
            value={bay.targets}
            onChange={(event) =>
              updateBay({ ...bay, targets: Number(event.target.value) })
            }
          />
        </label>
        <label>
          Paratie
          <input
            type="number"
            min={0}
            required
            value={bay.partitions}
            onChange={(event) =>
              updateBay({ ...bay, partitions: Number(event.target.value) })
            }
          />
        </label>
        <label>
          Piastre
          <input
            type="number"
            min={0}
            required
            value={bay.plates}
            onChange={(event) =>
              updateBay({ ...bay, plates: Number(event.target.value) })
            }
          />
        </label>
        <label>
          Popper
          <input
            type="number"
            min={0}
            step={1}
            required
            value={bay.pepper}
            onChange={(event) =>
              updateBay({ ...bay, pepper: Number(event.target.value) })
            }
          />
        </label>
        <div className="bay-dimension-fields">
          <span className="field-label">Dimensioni</span>
          <label>
            Altezza
            <input
              type="number"
              min="0.01"
              step="0.01"
              required={bay.width !== null}
              value={bay.height ?? ""}
              onChange={(event) =>
                updateBay({
                  ...bay,
                  height: event.target.value ? Number(event.target.value) : null,
                })
              }
            />
          </label>
          <label>
            Larghezza
            <input
              type="number"
              min="0.01"
              step="0.01"
              required={bay.height !== null}
              value={bay.width ?? ""}
              onChange={(event) =>
                updateBay({
                  ...bay,
                  width: event.target.value ? Number(event.target.value) : null,
                })
              }
            />
          </label>
        </div>
        <div className="wide-field">
          <span className="field-label">Utenti prioritari</span>
          <p className="muted">
            Possono prenotare la bay prima degli altri, fino al rilascio della priorità.
          </p>
          <div className="priority-user-controls">
            <label>
              Cerca utenti
              <input
                type="search"
                placeholder="Nome o username"
                value={prioritySearch}
                onChange={(event) => {
                  setPrioritySearch(event.target.value);
                  setSelectedPriorityUserId("");
                }}
              />
            </label>
            <label>
              Seleziona un utente
              <select
                aria-label="Seleziona un utente prioritario"
                value={selectedPriorityUserId}
                disabled={!availablePriorityUsers.length}
                onChange={(event) => setSelectedPriorityUserId(event.target.value)}
              >
                <option value="">Scegli un utente</option>
                {availablePriorityUsers.map((user) => {
                  const fullName = `${user.firstName} ${user.lastName}`.trim();
                  return (
                    <option key={user.id} value={user.id}>
                      {fullName ? `${fullName} (@${user.username})` : user.username}
                    </option>
                  );
                })}
              </select>
            </label>
            <button
              type="button"
              className="button button-primary"
              disabled={!selectedPriorityUser}
              onClick={addPriorityUser}
            >
              Aggiungi
            </button>
          </div>
          {!users.length ? (
            <p className="muted">Nessun utente disponibile.</p>
          ) : !availablePriorityUsers.length ? (
            <p className="muted">
              {prioritySearchTerm
                ? "Nessun utente corrisponde alla ricerca."
                : "Tutti gli utenti disponibili hanno già la priorità."}
            </p>
          ) : null}
          <ul className="priority-user-list" aria-label="Utenti prioritari">
            {bay.whitelistUserIds.map((userId) => (
              <li className="priority-user-pill" key={userId}>
                <span>{priorityUserLabel(userId)}</span>
                <button
                  type="button"
                  className="priority-user-remove"
                  aria-label={`Rimuovi ${priorityUserLabel(userId)} dai prioritari`}
                  onClick={() => removePriorityUser(userId)}
                >
                  <svg viewBox="0 0 16 16" aria-hidden="true">
                    <path d="m4 4 8 8m0-8-8 8" />
                  </svg>
                </button>
              </li>
            ))}
          </ul>
        </div>
        <div className="wide-field">
          <span className="field-label">Meccanismi</span>
          {bay.mechanisms.length > 0 && (
            <div className="mechanism-list">
              {bay.mechanisms.map((mechanism, index) => (
                <div className="mechanism-row" key={index}>
                  <label>
                    Tipo
                    <select
                      required
                      value={mechanism.type}
                      onChange={(event) =>
                        updateMechanism(index, { type: event.target.value })
                      }
                    >
                      <option value="">Seleziona un tipo</option>
                      {mechanismTypes.map((type) => (
                        <option key={type.id} value={type.name}>
                          {type.name}
                        </option>
                      ))}
                    </select>
                  </label>
                  <label>
                    Quantita
                    <input
                      type="number"
                      required
                      min={1}
                      step={1}
                      value={mechanism.quantity}
                      onChange={(event) =>
                        updateMechanism(index, {
                          quantity: Number(event.target.value),
                        })
                      }
                    />
                  </label>
                  <button
                    type="button"
                    className="button button-quiet"
                    aria-label={`Rimuovi meccanismo ${index + 1}`}
                    onClick={() =>
                      updateBay({
                        ...bay,
                        mechanisms: bay.mechanisms.filter(
                          (_, position) => position !== index,
                        ),
                      })
                    }
                  >
                    Rimuovi
                  </button>
                </div>
              ))}
            </div>
          )}
          {!mechanismTypes.length && (
            <p className="range-muted">Crea prima un tipo di meccanismo.</p>
          )}
          <button
            type="button"
            className="button button-quiet"
            disabled={!mechanismTypes.length}
            onClick={() =>
              updateBay({
                ...bay,
                mechanisms: [
                  ...bay.mechanisms,
                  { type: mechanismTypes[0].name, quantity: 1 },
                ],
              })
            }
          >
            Aggiungi meccanismo
          </button>
        </div>
        <button type="submit" className="button button-primary">
          Salva bay {bay.code}
        </button>
      </fieldset>
    </form>
  );
}

function ClosureForm({
  bays,
  busy,
  onSave,
  closure,
  onDraftChange,
}: {
  bays: Bay[];
  busy: boolean;
  closure: ClosureDraft;
  onDraftChange: (closure: ClosureDraft) => void;
  onSave: (closure: {
    localDate: string;
    bayId: string | null;
    isClosed: boolean;
    reason: string;
  }) => Promise<void>;
}) {
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        void onSave({
          ...closure,
          bayId: closure.bayId || null,
          isClosed: true,
        });
      }}
    >
      <fieldset className="form-grid" disabled={busy}>
        <legend>Nuova chiusura</legend>
        <label>
          Data
          <input
            type="date"
            required
            value={closure.localDate}
            onChange={(event) =>
              onDraftChange({ ...closure, localDate: event.target.value })
            }
          />
        </label>
        <label>
          Campo o bay
          <select
            value={closure.bayId}
            onChange={(event) =>
              onDraftChange({ ...closure, bayId: event.target.value })
            }
          >
            <option value="">Tutto il campo</option>
            {bays.map((bay) => (
              <option key={bay.id} value={bay.id}>
                {bay.code}
              </option>
            ))}
          </select>
        </label>
        <label className="wide-field">
          Motivo
          <input
            required
            maxLength={1000}
            value={closure.reason}
            onChange={(event) =>
              onDraftChange({ ...closure, reason: event.target.value })
            }
          />
        </label>
        <button type="submit" className="button button-primary">Aggiungi chiusura</button>
      </fieldset>
    </form>
  );
}

export function Admin({
  account,
  onLogout,
  loggingOut,
}: Partial<SessionViewProps> = {}) {
  const [selectedTab, setSelectedTab] = useState("config");
  const [configDraft, setConfigDraft] = useState<RangeConfig | null>(null);
  const [bayDrafts, setBayDrafts] = useState<Record<string, Bay>>({});
  const [closureDraft, setClosureDraft] = useState<ClosureDraft>({
    localDate: "",
    bayId: "",
    reason: "",
  });
  const [newBay, setNewBay] = useState<Bay | null>(null);
  const [mechanismTypeName, setMechanismTypeName] = useState("");
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const routeFetcher = useFetcher<AdminRouteData | SessionErrorData | null>();
  const actionFetcher = useFetcher<ActionResult>();
  const busy = actionFetcher.state !== "idle";

  useEffect(() => {
    routeFetcher.load("/admin");
  }, [account?.id, routeFetcher.load]);

  useEffect(() => {
    const result = actionFetcher.data;
    if (!result) return;
    setError("");
    if (result.success) {
      setNotice(result.message);
      if (result.intent === "save-config") setConfigDraft(null);
      if (result.intent === "save-booking-policy") routeFetcher.load("/admin");
      if (result.intent === "create-mechanism-type") {
        setMechanismTypeName("");
        routeFetcher.load("/admin");
      }
      if (result.intent === "save-bay" && result.entityId) {
        setBayDrafts((value) => {
          const next = { ...value };
          delete next[result.entityId!];
          return next;
        });
        setNewBay((value) => value?.id === result.entityId ? null : value);
      }
      if (result.intent === "add-closure") {
        setClosureDraft({ localDate: "", bayId: "", reason: "" });
      }
    } else {
      setNotice("");
      setError(result.message);
    }
  }, [actionFetcher.data]);

  const routeError =
    routeFetcher.data && "sessionError" in routeFetcher.data
      ? routeFetcher.data.sessionError
      : null;
  const routeData =
    routeFetcher.data && "core" in routeFetcher.data
      ? routeFetcher.data
      : null;

  function perform(intent: string, payload?: object) {
    if (busy) return;
    const formData = new FormData();
    formData.set("intent", intent);
    if (payload) formData.set("payload", JSON.stringify(payload));
    setError("");
    setNotice("");
    actionFetcher.submit(formData, { method: "post", action: "/admin" });
  }

  function createBay() {
    setNewBay({
      id: crypto.randomUUID(),
      creationDateTime: new Date().toISOString(),
      code: "",
      description: "",
      mechanisms: [],
      targets: 0,
      partitions: 0,
      plates: 0,
      pepper: 0,
      height: null,
      width: null,
      status: 0,
      reservedUntilUtc: null,
      whitelistUserIds: [],
    });
  }

  return (
    <Shell
      account={account ?? null}
      onLogout={onLogout}
      loggingOut={loggingOut}
    >
      <section className="booking-heading">
        <div>
          <h1>Amministrazione</h1>
          <p className="range-muted">Gestisci calendario, postazioni e richieste.</p>
        </div>
        <Link className="button button-quiet" to="/">Prenotazioni</Link>
      </section>
      {busy && <p className="range-pending" role="status">Salvataggio in corso...</p>}
      {notice && <p className="range-success" role="status">{notice}</p>}
      {error && (
        <p role="alert" className="range-error">{error}</p>
      )}
      {routeError && (
        <RouteSessionError
          message={routeError.message ?? "Sessione non disponibile."}
          status={routeError.status}
          onRetry={() => routeFetcher.load("/admin")}
        />
      )}
      {!routeError && !routeData && (
        <RangeSkeleton rows={5} label="Caricamento amministrazione..." />
      )}
      {!routeError && routeData && (
        <RangeDeferred
          resolve={routeData.core}
          fallback={<RangeSkeleton rows={5} label="Caricamento amministrazione..." />}
          onRetry={() => routeFetcher.load("/admin")}
        >
          {(core) => {
            const tabs: TabbedWorkspaceTab[] = [
              {
                key: "cards",
                label: "Tessere",
                panel: <AdminCardSettings users={core.users} />,
                disabled: busy,
              },
              {
                key: "config",
                label: "Calendario",
                panel: (
                  <section className="range-panel">
                    <h2>Configurazione del campo</h2>
                    <ConfigForm
                      initial={configDraft ?? core.config}
                      busy={busy}
                      onDraftChange={setConfigDraft}
                      onSave={async (config) => perform("save-config", config)}
                    />
                  </section>
                ),
                disabled: busy,
              },
              {
                key: "mechanism-types",
                label: "Meccanismi",
                panel: (
                  <section className="range-panel">
                    <h2>Tipi di meccanismo</h2>
                    <p className="range-muted">
                      Crea i tipi disponibili per la configurazione delle postazioni.
                    </p>
                    <form
                      className="mechanism-type-form"
                      onSubmit={(event) => {
                        event.preventDefault();
                        perform("create-mechanism-type", { name: mechanismTypeName });
                      }}
                    >
                      <label>
                        Nome del tipo
                        <input
                          required
                          maxLength={80}
                          value={mechanismTypeName}
                          onChange={(event) => setMechanismTypeName(event.target.value)}
                        />
                      </label>
                      <button
                        type="submit"
                        className="button button-primary"
                        disabled={busy || !mechanismTypeName.trim()}
                      >
                        Crea tipo
                      </button>
                    </form>
                    {core.mechanismTypes.length ? (
                      <ul className="record-list">
                        {core.mechanismTypes.map((type) => (
                          <li key={type.id}><strong>{type.name}</strong></li>
                        ))}
                      </ul>
                    ) : (
                      <p className="range-empty">
                        Nessun tipo creato. Aggiungi un tipo per configurare i meccanismi delle postazioni.
                      </p>
                    )}
                  </section>
                ),
                disabled: busy,
              },
              {
                key: "booking-policy",
                label: "Prenotazioni",
                panel: (
                  <section className="range-panel">
                    <h2>Regole delle prenotazioni</h2>
                    <BookingPolicyForm
                      initial={core.bookingPolicy}
                      busy={busy}
                      onSave={async (policy) => perform("save-booking-policy", policy)}
                    />
                  </section>
                ),
                disabled: busy,
              },
              {
                key: "bays",
                label: "Postazioni",
                panel: (
                  <section className="range-panel">
                    <div className="section-heading mb-2">
                      <h2>Postazioni</h2>
                      <button
                        type="button"
                        disabled={busy || !!newBay}
                        className="button button-quiet"
                        onClick={createBay}
                      >
                        Nuova postazione
                      </button>
                    </div>
                    {!core.bays.length && !newBay && (
                      <p className="range-empty">Nessuna postazione configurata.</p>
                    )}
                    {core.bays.map((bay) => (
                      <details key={bay.id}>
                        <summary>
                          Postazione {bay.code} ·{" "}
                          {["Disponibile", "Manutenzione", "Disabilitata"][bay.status] ?? "Stato sconosciuto"}
                        </summary>
                        <BayForm
                          initial={bayDrafts[bay.id] ?? bay}
                          users={core.users}
                          mechanismTypes={core.mechanismTypes}
                          busy={busy}
                          onDraftChange={(value) => setBayDrafts((drafts) => ({ ...drafts, [bay.id]: value }))}
                          onSave={async (value) => perform("save-bay", value)}
                        />
                      </details>
                    ))}
                    {newBay && (
                      <>
                        <BayForm
                          initial={newBay}
                          users={core.users}
                          mechanismTypes={core.mechanismTypes}
                          busy={busy}
                          onDraftChange={setNewBay}
                          onSave={async (value) => perform("save-bay", value)}
                        />
                        <button
                          type="button"
                          className="button button-quiet"
                          disabled={busy}
                          onClick={() => setNewBay(null)}
                        >
                          Annulla nuova postazione
                        </button>
                      </>
                    )}
                  </section>
                ),
                disabled: busy,
              },
              {
                key: "closures",
                label: "Chiusure",
                panel: (
                  <section className="range-panel">
                    <h2>Chiusure</h2>
                    <ClosureForm
                      bays={core.bays}
                      busy={busy}
                      closure={closureDraft}
                      onDraftChange={setClosureDraft}
                      onSave={async (value) => perform("add-closure", value)}
                    />
                    <RangeDeferred
                      resolve={routeData.closures}
                      fallback={<RangeSkeleton rows={3} label="Caricamento chiusure..." />}
                      onRetry={() => routeFetcher.load("/admin")}
                    >
                      {(closures) => closures.length ? (
                        <ul className="record-list">
                          {closures.map((closure) => (
                            <li key={closure.id}>
                              <span>
                                {closure.localDate} ·{" "}
                                {closure.bayId
                                  ? (core.bays.find((bay) => bay.id === closure.bayId)?.code ?? closure.bayId)
                                  : "Tutto il campo"}{" "}
                                · {closure.reason}
                              </span>
                              <strong>{closure.isClosed ? "Chiuso" : "Nessuna chiusura"}</strong>
                              {closure.isClosed && (
                                <button
                                  type="button"
                                  className="button button-quiet"
                                  disabled={busy}
                                  onClick={() => perform("save-closure", { ...closure, isClosed: false })}
                                >
                                  Riapri
                                </button>
                              )}
                            </li>
                          ))}
                        </ul>
                      ) : <p className="range-empty">Nessuna eccezione al calendario.</p>}
                    </RangeDeferred>
                  </section>
                ),
                disabled: busy,
              },
              {
                key: "accounts",
                label: "Account",
                panel: (
                  <section className="range-panel">
                    <h2>Account</h2>
                    <ul className="record-list">
                      {core.users.map((user) => (
                        <li key={user.id}>
                          <span>
                            <strong>{user.firstName} {user.lastName}</strong> · {user.username} · {accountStatus(user.status)}
                            {user.forcePasswordChange && " · Cambio password richiesto"}
                          </span>
                          {user.status === 0 && (
                            <button
                              type="button"
                              className="button button-primary"
                              disabled={busy}
                              onClick={() => perform("approve-user", { id: user.id })}
                            >
                              Approva {user.username}
                            </button>
                          )}
                        </li>
                      ))}
                    </ul>
                  </section>
                ),
                disabled: busy,
              },
            ];
            return (
              <TabbedWorkspace
                aria-label="Sezioni di amministrazione"
                tabs={tabs}
                selectedKey={selectedTab}
                onSelectedKeyChange={setSelectedTab}
                className="range-admin-tabs"
                tabListClassName="range-admin-tabs__list"
                tabClassName="range-admin-tabs__tab"
                panelClassName="range-admin-tabs__panel"
              />
            );
          }}
        </RangeDeferred>
      )}
    </Shell>
  );
}
