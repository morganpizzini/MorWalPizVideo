import { useEffect, useMemo, useRef, useState } from "react";
import { useFetcher, useLoaderData, useSearchParams } from "react-router";
import { Dialog, PageTitle, TabbedWorkspace } from "@morwalpiz/layout";
import type {
  WorkshopConsumptionRequest,
  WorkshopFirearm,
  WorkshopRecipe,
  WorkshopShootingSessionRecord,
} from "@morwalpizvideo/models";
import type { action } from "./action";
import { useI18n } from "../../i18n";
import { formatDateTime, localDateTimeInputValue } from "../../i18n-formatters";
import { useWorkshopAuth } from "../../auth/AuthProvider";
import { readWorkshopPreferences, writeWorkshopPreferences } from "../../services/workshopPreferences";
import { shootingErrorMessage } from "./feedback";
import Maintenance from "../Maintenance/component";
import { DeferredRoute, type DeferredRouteData } from "../shared";
import { ActivitySkeleton, PanelSkeleton } from "../../components/loading/LoadingPrimitives";
import type { ShootingSessionsLoaderData } from "./loader";

type RecipeRow = WorkshopConsumptionRequest & { key: string };

function normalizeCaliber(caliber: string) {
  return caliber.replace(/\s+/g, "").toLowerCase();
}

function matchingRecipesForFirearm(
  firearmId: string,
  firearms: WorkshopFirearm[],
  recipes: WorkshopRecipe[],
) {
  const firearm = firearms.find((item) => item.id === firearmId && !item.archived);
  const firearmCaliber = firearm ? normalizeCaliber(firearm.caliber) : "";
  return firearmCaliber
    ? recipes.filter((recipe) =>
        !isArchivedRecipe(recipe.status)
        && normalizeCaliber(recipe.caliber) === firearmCaliber,
      )
    : [];
}

export default function ShootingSessions() {
  const { data } = useLoaderData() as DeferredRouteData<ShootingSessionsLoaderData>;
  return <DeferredRoute data={data} fallback={<ShootingLoadingShell />}>{(resolved) => <ShootingSessionsContent data={resolved} />}</DeferredRoute>;
}

function ShootingLoadingShell() {
  const { t } = useI18n();
  return (
    <div>
      <PageTitle title={t("Shooting sessions")} subtitle={t("Record shooting sessions and maintain equipment history.")} />
      <TabbedWorkspace
        aria-label={t("Shooting workspace sections")}
        selectedKey="shooting"
        onSelectedKeyChange={() => undefined}
        tabs={[
          {
            key: "shooting",
            label: t("Shooting sessions"),
            panel: (
              <section className="panel">
                <div className="section-heading shooting-history-heading">
                  <h2>{t("Recent shooting sessions")}</h2>
                  <button className="button button-primary" type="button" disabled>+ {t("Record shooting")}</button>
                </div>
                <ActivitySkeleton />
              </section>
            ),
          },
          { key: "maintenance", label: t("Maintenance"), panel: <PanelSkeleton /> },
        ]}
      />
    </div>
  );
}

export function ShootingSessionsContent({ data }: { data: ShootingSessionsLoaderData }) {
  const { t } = useI18n();
  const { session } = useWorkshopAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const [activeTab, setActiveTab] = useState(searchParams.get("tab") === "maintenance" ? "maintenance" : "shooting");
  const fetcher = useFetcher<typeof action>();
  const [firearmId, setFirearmId] = useState(searchParams.get("firearmId") ?? "");
  const [effectiveAt, setEffectiveAt] = useState(localDateTimeInputValue());
  const [notes, setNotes] = useState("");
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());
  const [untracked, setUntracked] = useState("0");
  const [records, setRecords] = useState<RecipeRow[]>([]);
  const [draftNotice, setDraftNotice] = useState(false);
  const [showForm, setShowForm] = useState(false);
  const [historyNotice, setHistoryNotice] = useState("");
  const { firearms, recipes, sessions } = data;
  const selectedFirearm = firearms.find((firearm) => firearm.id === firearmId && !firearm.archived);
  const availableRecipes = useMemo(
    () => matchingRecipesForFirearm(firearmId, firearms, recipes),
    [firearmId, firearms, recipes],
  );
  const availableRecipeIds = useMemo(() => new Set(availableRecipes.map((recipe) => recipe.id)), [availableRecipes]);
  const trackedRounds = records.reduce((sum, record) => sum + Math.max(0, record.quantity), 0);
  const totalRounds = trackedRounds + Math.max(0, Number(untracked) || 0);
  const hasIncompleteRecipeRows = records.some((record) =>
    !availableRecipeIds.has(record.recipeId)
    || !Number.isSafeInteger(record.quantity)
    || record.quantity <= 0,
  );
  const canSubmit = fetcher.state === "idle"
    && totalRounds > 0
    && Number.isSafeInteger(Number(untracked))
    && Number(untracked) >= 0
    && !hasIncompleteRecipeRows;
  const processedResult = useRef<unknown>(null);
  const changeFirearm = (nextFirearmId: string) => {
    const eligibleRecipeIds = new Set(
      matchingRecipesForFirearm(nextFirearmId, firearms, recipes).map((recipe) => recipe.id),
    );
    setFirearmId(nextFirearmId);
    setRecords((current) => current.map((record) => eligibleRecipeIds.has(record.recipeId)
      ? record
      : { ...record, recipeId: "" }));
  };
  useEffect(() => {
    if (fetcher.state !== "idle" || !fetcher.data?.ok || !("intent" in fetcher.data) || fetcher.data.intent !== "record" ||
        fetcher.data === processedResult.current) return;
    processedResult.current = fetcher.data;
    if (session.account?.id && firearmId && records[0]?.recipeId) {
      const preferences = readWorkshopPreferences(session.account.id);
      writeWorkshopPreferences(session.account.id, {
        ...preferences,
        lastRecipeByFirearm: { ...preferences.lastRecipeByFirearm, [firearmId]: records[0].recipeId },
      });
    }
    setIdempotencyKey(crypto.randomUUID());
    setNotes("");
    setRecords([]);
    setUntracked("0");
    setEffectiveAt(localDateTimeInputValue());
    setDraftNotice(false);
    setShowForm(false);
  }, [fetcher.state, fetcher.data, session.account?.id, firearmId, records]);

  const repeatSession = (record: WorkshopShootingSessionRecord) => {
    const nextFirearmId = record.session.firearmId;
    const nextRecipeIds = new Set(
      matchingRecipesForFirearm(nextFirearmId, firearms, recipes).map((recipe) => recipe.id),
    );
    setFirearmId(nextFirearmId);
    setEffectiveAt(localDateTimeInputValue());
    setNotes(record.session.notes ?? "");
    setUntracked(String(record.session.untrackedAmmunition));
    setRecords(record.session.consumptionRecords
      .filter((item) => item.recipeId && item.quantity > 0)
      .map((item) => ({
        key: crypto.randomUUID(),
        recipeId: item.recipeId && nextRecipeIds.has(item.recipeId) ? item.recipeId : "",
        quantity: item.quantity,
      })));
    setIdempotencyKey(crypto.randomUUID());
    setDraftNotice(true);
    setActiveTab("shooting");
    setShowForm(true);
  };

  return (
    <div>
      <PageTitle title={t("Shooting sessions")} subtitle={t("Record shooting sessions and maintain equipment history.")} />
      <TabbedWorkspace
        aria-label={t("Shooting workspace sections")}
        selectedKey={activeTab}
        onSelectedKeyChange={(key) => {
          setActiveTab(key);
          setSearchParams(key === "maintenance" ? { tab: key } : {});
        }}
        tabs={[
          {
            key: "shooting",
            label: t("Shooting sessions"),
            panel: <>
      <Dialog open={showForm} title={t("Record shooting")} closeLabel={t("Close")} onClose={() => setShowForm(false)}>
      <fetcher.Form method="post" className="panel form-panel shooting-sessions-form">
        <input type="hidden" name="intent" value="record" />
        <input type="hidden" name="totalRounds" value={totalRounds} />
        <input type="hidden" name="idempotencyKey" value={idempotencyKey} />
        <input type="hidden" name="ammunitionRecords" value={JSON.stringify(records
          .filter((record) => record.recipeId && record.quantity > 0)
          .map(({ key: _key, ...record }) => record))} />
        <input type="hidden" name="usageSegments" value="[]" />
        <label>
          {t("Firearm")}
          <select required name="firearmId" value={firearmId} onChange={(event) => changeFirearm(event.target.value)}>
            <option value="">{t("Select firearm")}</option>
            {firearms.filter((firearm) => !firearm.archived).map((firearm) => (
              <option value={firearm.id} key={firearm.id}>{firearm.nickname || `${firearm.manufacturer} ${firearm.model}`}</option>
            ))}
          </select>
        </label>
        {!selectedFirearm ? (
          <p className="status-note" role="status">{t("Select a firearm to see matching recipes.")}</p>
        ) : availableRecipes.length === 0 ? (
          <p className="status-note" role="status">{t("No active recipes match this firearm's caliber.")}</p>
        ) : null}
        <div className="form-grid">
          <label>{t("Effective date and time")}<input name="date" type="datetime-local" required value={effectiveAt} onChange={(event) => setEffectiveAt(event.target.value)} /></label>
          <label>{t("Untracked ammunition")}<input name="untrackedAmmunition" type="number" min="0" required value={untracked} onChange={(event) => setUntracked(event.target.value)} /></label>
          <div className="calculated-field"><span>{t("Total rounds")}</span><strong>{totalRounds}</strong></div>
        </div>
        <label>{t("Notes")}<input name="notes" value={notes} onChange={(event) => setNotes(event.target.value)} /></label>
        <AmmunitionFields records={records} recipes={availableRecipes} onChange={setRecords} />
        {draftNotice && <p className="status-note" role="status">{t("Repeated session loaded as a new unsaved draft.")}</p>}
        {hasIncompleteRecipeRows && (
          <p className="status-note" role="status">
            {t("Choose a matching recipe for each ammunition row or remove incomplete rows before saving.")}
          </p>
        )}
        {fetcher.state === "idle" && fetcher.data && !fetcher.data.ok && (
          <p className="form-error" role="alert">{shootingErrorMessage(fetcher.data.error, recipes, t)}</p>
        )}
        <button className="button button-primary" disabled={!canSubmit}>
          {fetcher.state === "submitting" ? t("Saving…") : t("Record session")}
        </button>
      </fetcher.Form>
      </Dialog>
      <ShootingHistory
        sessions={sessions}
        firearms={firearms}
        recipes={recipes}
        onRepeat={repeatSession}
        onRecord={() => setShowForm(true)}
        notice={historyNotice}
        onNotice={setHistoryNotice}
      />
            </>,
          },
          {
            key: "maintenance",
            label: t("Maintenance"),
            panel: <Maintenance embedded data={{ firearms, definitions: data.definitions, inventory: data.inventory }} />,
          },
        ]}
      />
    </div>
  );
}


function AmmunitionFields({
  records,
  recipes,
  onChange,
}: {
  records: RecipeRow[];
  recipes: WorkshopRecipe[];
  onChange: (records: RecipeRow[]) => void;
}) {
  const { t } = useI18n();
  return (
    <fieldset>
      <legend>{t("Ammunition records")}</legend>
      {records.map((record, index) => (
        <div className="shooting-ammunition-row" key={record.key}>
          <label>{t("Recipe")}
            <select required value={record.recipeId} onChange={(event) => {
              const next = [...records]; next[index] = { ...record, recipeId: event.target.value }; onChange(next);
            }}>
              <option value="">{t("Select recipe")}</option>
              {recipes.map((recipe) => <option value={recipe.id} key={recipe.id}>{recipe.name} · {recipe.caliber}</option>)}
            </select>
          </label>
          <label>{t("Quantity")}<input type="number" min="1" required value={record.quantity || ""} onChange={(event) => {
            const next = [...records]; next[index] = { ...record, quantity: Number(event.target.value) }; onChange(next);
          }} /></label>
          <button type="button" className="button button-quiet" onClick={() => onChange(records.filter((_, itemIndex) => itemIndex !== index))}>{t("Remove")}</button>
        </div>
      ))}
      <button
        type="button"
        className="button button-quiet"
        disabled={recipes.length === 0}
        onClick={() => onChange([...records, { key: crypto.randomUUID(), recipeId: "", quantity: 0 }])}
      >
        + {t("Ammunition record")}
      </button>
    </fieldset>
  );
}

function isArchivedRecipe(status: WorkshopRecipe["status"]) {
  const normalizedStatus = String(status).toLowerCase();
  return normalizedStatus === "archived" || normalizedStatus === "1";
}

function ShootingHistory({
  sessions,
  firearms,
  recipes,
  onRepeat,
  onRecord,
  notice,
  onNotice,
}: {
  sessions: WorkshopShootingSessionRecord[];
  firearms: WorkshopFirearm[];
  recipes: WorkshopRecipe[];
  onRepeat: (record: WorkshopShootingSessionRecord) => void;
  onRecord: () => void;
  notice: string;
  onNotice: (notice: string) => void;
}) {
  const { t } = useI18n();
  const labels = useMemo(() => new Map(firearms.map((firearm) => [firearm.id, firearm.nickname || `${firearm.manufacturer} ${firearm.model}`])), [firearms]);
  return (
    <section className="panel">
      <div className="section-heading shooting-history-heading">
        <h2>{t("Recent shooting sessions")}</h2>
        <button className="button button-primary" type="button" onClick={onRecord}>+ {t("Record shooting")}</button>
      </div>
      {notice && <p className="form-success" role="status">{notice}</p>}
      {sessions.length === 0 ? <p>{t("No shooting sessions recorded.")}</p> : (
        <div className="shooting-session-list">
          {sessions.map((session) => (
            <ShootingRow
              key={session.session.id}
              record={session}
              recipes={recipes}
              firearmLabel={labels.get(session.session.firearmId) ?? t("Firearm")}
              onRepeat={onRepeat}
              onNotice={onNotice}
            />
          ))}
        </div>
      )}
    </section>
  );
}

function ShootingRow({
  record,
  recipes,
  firearmLabel,
  onRepeat,
  onNotice,
}: {
  record: WorkshopShootingSessionRecord;
  recipes: WorkshopRecipe[];
  firearmLabel: string;
  onRepeat: (record: WorkshopShootingSessionRecord) => void;
  onNotice: (notice: string) => void;
}) {
  const { culture, t } = useI18n();
  const { session } = record;
  const fetcher = useFetcher<typeof action>();
  const [editing, setEditing] = useState(false);
  const [manageOpen, setManageOpen] = useState(false);
  const [quantities, setQuantities] = useState<Record<string, number>>(() =>
    session.consumptionRecords.reduce<Record<string, number>>((result, item) => {
      if (item.recipeId) result[item.recipeId] = (result[item.recipeId] ?? 0) + item.quantity;
      return result;
    }, {}),
  );
  const [error, setError] = useState("");
  const processedResult = useRef<unknown>(null);
  useEffect(() => {
    if (fetcher.state !== "idle" || !fetcher.data || fetcher.data === processedResult.current) return;
    processedResult.current = fetcher.data;
    if (!fetcher.data.ok) {
      setError(fetcher.data.error);
      return;
    }
    setError("");
    if ("intent" in fetcher.data) {
      if (fetcher.data.intent === "correct") setEditing(false);
      if (fetcher.data.intent === "archive") {
        setManageOpen(false);
        onNotice(t("Shooting session archived. It remains visible and included in totals."));
      }
      if (fetcher.data.intent === "delete") {
        setManageOpen(false);
        onNotice(t("Shooting session deleted."));
      }
    }
  }, [fetcher.state, fetcher.data, onNotice, t]);
  const editable = Boolean(session.operationId) && !record.superseded && !session.correctionOfId && !session.archived;
  const trackedTotal = Object.values(quantities).reduce((sum, quantity) => sum + Math.max(0, quantity), 0);
  const correctedTotal = trackedTotal + session.untrackedAmmunition;
  const save = (nextQuantities = quantities) => {
    if (!session.operationId) return;
    const nextTrackedTotal = Object.values(nextQuantities).reduce((sum, quantity) => sum + Math.max(0, quantity), 0);
    const nextTotal = nextTrackedTotal + session.untrackedAmmunition;
    if (nextTotal <= 0) {
      setError(t("A shooting session must include at least one round. Use Delete to remove it."));
      return;
    }
    setError("");
    fetcher.submit({
      intent: "correct",
      originalOperationId: session.operationId,
      replacementShooting: JSON.stringify({
        firearmId: session.firearmId,
        date: session.date,
        totalRounds: nextTotal,
        untrackedAmmunition: session.untrackedAmmunition,
        ammunitionRecords: Object.entries(nextQuantities)
          .filter(([, quantity]) => quantity > 0)
          .map(([recipeId, quantity]) => ({ recipeId, quantity })),
        usageSegments: [],
        idempotencyKey: crypto.randomUUID(),
      }),
      idempotencyKey: crypto.randomUUID(),
    }, { method: "post" });
  };
  const manage = (intent: "archive" | "delete") => {
    setError("");
    onNotice("");
    fetcher.submit({
      intent,
      sessionId: session.id,
      idempotencyKey: crypto.randomUUID(),
    }, { method: "post" });
  };
  return (
    <>
    <article className="shooting-session-row">
      <div className="shooting-session-details">
        <div className="shooting-session-meta">
          <h3 className="shooting-session-firearm">{firearmLabel}</h3>
          <time dateTime={session.date}>{formatDateTime(session.date, culture)}</time>
        </div>
        {editing ? (
          <fieldset>
            <legend>{t("Correct ammunition quantities")}</legend>
            {Object.entries(quantities).map(([recipeId, quantity]) => (
              <label key={recipeId}>
                {recipes.find((recipe) => recipe.id === recipeId)?.name ?? recipeId}
                <input
                  type="number"
                  min="0"
                  value={quantity}
                  onChange={(event) => setQuantities((current) => ({ ...current, [recipeId]: Number(event.target.value) }))}
                />
              </label>
            ))}
            <p>{t("Untracked ammunition")}: {session.untrackedAmmunition} ({t("unchanged")})</p>
            <strong>{t("Total rounds")}: {correctedTotal}</strong>
          </fieldset>
        ) : (
          <div className="shooting-session-round-count">
            <strong className="shooting-session-rounds">{session.totalRounds} {t("rounds")}</strong>
            {session.archived && <span className="shooting-session-archived">{t("Archived")}</span>}
          </div>
        )}
        {error && <p className="form-error shooting-session-error" role="alert">{error}</p>}
      </div>
      <div className="shooting-session-actions">
        <button type="button" className="button button-quiet" disabled={fetcher.state !== "idle"} onClick={() => onRepeat(record)}>{t("Repeat as draft")}</button>
        {editing ? <>
          <button type="button" className="button" disabled={fetcher.state !== "idle"} onClick={() => save()}>{t("Save")}</button>
          <button type="button" className="button button-quiet" onClick={() => setEditing(false)}>{t("Cancel")}</button>
        </> : editable && <>
          <button type="button" className="button button-quiet" disabled={fetcher.state !== "idle"} onClick={() => {
            setQuantities(session.consumptionRecords.reduce<Record<string, number>>((result, item) => {
              if (item.recipeId) result[item.recipeId] = (result[item.recipeId] ?? 0) + item.quantity;
              return result;
            }, {}));
            setEditing(true);
          }}>{t("Edit")}</button>
        </>}
        {!editing && (
          <button
            type="button"
            className="button button-quiet"
            disabled={fetcher.state !== "idle"}
            onClick={() => setManageOpen(true)}
          >
            {t(session.archived ? "Delete" : "Archive or delete")}
          </button>
        )}
      </div>
    </article>
    <Dialog
      open={manageOpen}
      title={t(session.archived ? "Delete shooting session?" : "Archive or delete shooting session?")}
      closeLabel={t("Close")}
      onClose={() => {
        if (fetcher.state === "idle") setManageOpen(false);
      }}
    >
      <div className="form-panel">
        <p>{t(session.archived
          ? "Deleting permanently removes this session from the list. Its audit history remains."
          : "Archive keeps this session in history and totals but prevents editing. Delete permanently removes it and reverses its active totals.")}</p>
        <div className="shooting-session-actions">
          {!session.archived && (
            <button type="button" className="button button-quiet" disabled={fetcher.state !== "idle"} onClick={() => manage("archive")}>
              {t("Archive")}
            </button>
          )}
          <button type="button" className="button" disabled={fetcher.state !== "idle"} onClick={() => manage("delete")}>
            {fetcher.state !== "idle" ? t("Saving…") : t("Delete permanently")}
          </button>
          <button type="button" className="button button-quiet" disabled={fetcher.state !== "idle"} onClick={() => setManageOpen(false)}>
            {t("Cancel")}
          </button>
        </div>
      </div>
    </Dialog>
    </>
  );
}
