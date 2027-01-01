import { Dialog, EmptyState, PageTitle } from "@morwalpiz/layout";
import type {
  WorkshopComponentDefinition,
  WorkshopCustomSupplyBehavior,
  WorkshopInventory,
  WorkshopPhysicalComponent,
} from "@morwalpizvideo/models";
import { useCallback, useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { Link, useLoaderData, useFetcher, useFetchers } from "react-router";
import { useI18n } from "../../i18n";
import { formatDate, formatNumber, localDateInputValue } from "../../i18n-formatters";
import { DeferredRoute } from "../shared";
import type { InventoryActionResult } from "./action";
import type { InventoryLoaderData, InventoryRouteData } from "./loader";

type MutationState = "idle" | "busy" | "uncertain";
const builtInProductTypes = ["Primer", "Bullet", "Powder", "Case", "CommercialAmmunition"] as const;
type InventoryDialog =
  | { kind: "component-price"; component: WorkshopPhysicalComponent }
  | { kind: "edit-product"; product: WorkshopInventory["products"][number] }
  | { kind: "adjust-stock"; lot: WorkshopInventory["lots"][number]; productType: WorkshopInventory["products"][number]["type"] }
  | { kind: "lot-status"; lot: WorkshopInventory["lots"][number] };

function currencyAmount(amount: number, currency: string, culture: string) {
  return `${new Intl.NumberFormat(culture, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(amount)} ${currency}`;
}

function supplyBehavior(
  type: WorkshopInventory["products"][number]["type"],
  customBehavior?: WorkshopCustomSupplyBehavior | null,
): WorkshopCustomSupplyBehavior | null {
  if (type === "Custom") return customBehavior ?? null;
  if (type === "Primer" || type === "Bullet") return "packagedCountedUnits";
  if (type === "Powder" || type === "CommercialAmmunition") return "individualPackages";
  if (type === "Case") return "countedStockWithStatus";
  return null;
}

function supplyTypeLabel(
  type: WorkshopInventory["products"][number]["type"],
  customName: string | null | undefined,
  translate: (key: string) => string,
): string {
  return type === "Custom" ? customName ?? translate("Custom") : translate(type);
}

function LoadingError() {
  const { t } = useI18n();
  return (
    <div className="state state-error" role="alert">
      <strong>{t("Inventory could not be loaded.")}</strong>
      <p>{t("Reconnect and reload this page to inspect the latest inventory.")}</p>
    </div>
  );
}

function InventoryMutationForm({
  intent,
  mutationId,
  label,
  blocked,
  reportState,
  onSuccess,
  confirmMessage,
  children,
}: {
  intent: string;
  mutationId: string;
  label: string;
  blocked: boolean;
  reportState: (id: string, state: MutationState) => void;
  onSuccess?: (result: Extract<InventoryActionResult, { ok: true }>) => void;
  confirmMessage?: string;
  children: ReactNode;
}) {
  const { t } = useI18n();
  const fetcher = useFetcher<InventoryActionResult>();
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());
  const [uncertain, setUncertain] = useState(false);
  const [visibleResult, setVisibleResult] = useState<InventoryActionResult>();
  const lastResult = useRef(fetcher.data);

  useEffect(() => {
    if (fetcher.state !== "idle") {
      reportState(mutationId, "busy");
      setVisibleResult(undefined);
      return;
    }
    if (fetcher.data && fetcher.data !== lastResult.current) {
      lastResult.current = fetcher.data;
      setVisibleResult(fetcher.data);
      if (fetcher.data.ok) {
        setIdempotencyKey(crypto.randomUUID());
        setUncertain(false);
        reportState(mutationId, "idle");
        onSuccess?.(fetcher.data);
      } else if (fetcher.data.uncertain) {
        setUncertain(true);
        reportState(mutationId, "uncertain");
      } else {
        setIdempotencyKey(crypto.randomUUID());
        reportState(mutationId, "idle");
      }
      return;
    }
    if (!uncertain) reportState(mutationId, "idle");
  }, [fetcher.data, fetcher.state, mutationId, onSuccess, reportState, uncertain]);

  return (
    <fetcher.Form
      method="post"
      className="inventory-mutation-form"
      onSubmit={(event) => {
        if (confirmMessage && !window.confirm(t(confirmMessage))) event.preventDefault();
      }}
    >
      <input type="hidden" name="intent" value={intent} />
      <input type="hidden" name="idempotencyKey" value={idempotencyKey} />
      {children}
      {visibleResult?.ok && fetcher.state === "idle" && (
        <p className="form-success" role="status">{t("Inventory update recorded.")}</p>
      )}
      {visibleResult && !visibleResult.ok && fetcher.state === "idle" && (
        <div className={visibleResult.uncertain ? "inventory-uncertain" : "form-error"} role="alert">
          <strong>
            {visibleResult.uncertain
              ? t("The save outcome is uncertain. Inspect inventory before continuing.")
              : visibleResult.error}
          </strong>
          {visibleResult.uncertain && (
            <>
              <p>{visibleResult.error}</p>
              <button type="button" className="button button-quiet" onClick={() => window.location.reload()}>
                {t("Reload inventory")}
              </button>
            </>
          )}
        </div>
      )}
      <button
        className="button button-primary"
        disabled={blocked || fetcher.state !== "idle" || uncertain}
      >
        {fetcher.state !== "idle" ? t("Saving…") : t(label)}
      </button>
    </fetcher.Form>
  );
}

function Totals({ title, totals }: { title: string; totals: WorkshopInventory["spending"] }) {
  const { culture, t } = useI18n();
  return (
    <section className="inventory-finance-column">
      <h3>{t(title)}</h3>
      {totals.length ? (
        <ul className="inventory-currency-list">
          {totals.map((entry) => (
            <li key={`${title}-${entry.currency}`}>
              <span>{entry.currency}</span>
              <strong>{currencyAmount(entry.total, entry.currency, culture)}</strong>
            </li>
          ))}
        </ul>
      ) : <p>{t("No recorded amounts.")}</p>}
    </section>
  );
}

function InventoryContent({
  inventory,
  components,
  definitions,
}: {
  inventory: WorkshopInventory;
  components: WorkshopPhysicalComponent[];
  definitions: WorkshopComponentDefinition[];
}) {
  const { culture, t } = useI18n();
  const [mutationStates, setMutationStates] = useState<Record<string, MutationState>>({});
  const [dialog, setDialog] = useState<InventoryDialog | null>(null);
  const [selectedProductId, setSelectedProductId] = useState("");
  const [newProductType, setNewProductType] = useState<WorkshopInventory["products"][number]["type"]>("Primer");
  const [newCustomTypeId, setNewCustomTypeId] = useState("");
  const reportState = useCallback((id: string, state: MutationState) => {
    setMutationStates((current) => current[id] === state
      ? current
      : { ...current, [id]: state });
  }, []);
  const mutationBlocked = Object.values(mutationStates).some((state) => state !== "idle");
  const productById = new Map(inventory.products.map((product) => [product.id, product]));
  const selectedProduct = productById.get(selectedProductId);
  const selectedProductBehavior = selectedProduct
    ? supplyBehavior(selectedProduct.type, selectedProduct.customTypeBehavior)
    : null;
  const selectedProductSupportsPackageQuantities =
    selectedProduct?.type === "Primer" || selectedProduct?.type === "Bullet" ||
    selectedProductBehavior === "packagedCountedUnits";
  const selectedProductQuantityLabel = selectedProductBehavior === "individualPackages"
    ? "Packages purchased"
    : selectedProductSupportsPackageQuantities
      ? "Quantity purchased (individual units)"
      : "Quantity purchased";
  const componentById = new Map(components.map((component) => [component.id, component]));
  const definitionById = new Map(definitions.map((definition) => [definition.id, definition]));
  const componentByPurchaseId = new Map(inventory.componentPurchases.map((purchase) => [purchase.componentId, purchase]));
  const missingComponentIds = new Set(inventory.missingComponentPrices);
  const pricedComponentIds = new Set(inventory.componentPurchases.map((purchase) => purchase.componentId));
  const orphanedPurchases = inventory.componentPurchases.filter((purchase) => !componentById.has(purchase.componentId));

  const componentLabel = (component: WorkshopPhysicalComponent) => {
    const definition = definitionById.get(component.definitionId);
    return [definition?.name, component.manufacturer, component.model, component.identificationNote]
      .filter(Boolean)
      .join(" · ") || component.id;
  };
  const closeDialog = () => {
    if (!dialog) return;
    const mutationId = dialog.kind === "component-price"
      ? `component:${dialog.component.id}`
      : dialog.kind === "edit-product"
        ? `product:${dialog.product.id}`
        : dialog.kind === "adjust-stock"
          ? `adjust:${dialog.lot.id}`
          : `status:${dialog.lot.id}`;
    if (mutationStates[mutationId] && mutationStates[mutationId] !== "idle") return;
    setDialog(null);
  };

  return (
    <>
      <section className="panel">
        <h2>{t("Recorded finance")}</h2>
        <div className="inventory-finance-grid">
          <Totals title="Purchase spending" totals={inventory.spending} />
          <Totals title="Partial consumption costs" totals={inventory.partialConsumptionCosts} />
        </div>
        <p className="status-note">{t("These totals are grouped by currency and are not a complete unit-cost calculation.")}</p>
      </section>

      <section className="panel">
        <div className="section-heading">
          <h2>{t("Supply products")}</h2>
          <span>{t("{count} products", { count: formatNumber(inventory.products.length, culture) })}</span>
        </div>
        <div className="inventory-forms-grid">
          <div>
            <h3>{t("Add a product")}</h3>
            <InventoryMutationForm
              intent="create-product"
              mutationId="create-product"
              label="Save product"
              blocked={mutationBlocked}
              reportState={reportState}
            >
              <label>
                {t("Type")}
                <select
                  name="type"
                  required
                  value={newProductType === "Custom" ? `custom:${newCustomTypeId}` : newProductType}
                  onChange={(event) => {
                    const value = event.target.value;
                    const customTypeId = value.startsWith("custom:") ? value.slice("custom:".length) : "";
                    if (customTypeId) {
                      setNewProductType("Custom");
                      setNewCustomTypeId(customTypeId);
                      return;
                    }
                    const builtInType = builtInProductTypes.find((type) => type === value);
                    if (builtInType) {
                      setNewProductType(builtInType);
                      setNewCustomTypeId("");
                    }
                  }}
                >
                  <option value="Primer">{t("Primer")}</option>
                  <option value="Bullet">{t("Bullet")}</option>
                  <option value="Powder">{t("Powder")}</option>
                  <option value="Case">{t("Case")}</option>
                  <option value="CommercialAmmunition">{t("Commercial ammunition")}</option>
                  {(inventory.customSupplyTypes ?? []).map((type) => (
                    <option key={type.id} value={`custom:${type.id}`}>{type.name}</option>
                  ))}
                </select>
              </label>
              {newProductType === "Custom" && (
                <input type="hidden" name="customTypeId" value={newCustomTypeId} />
              )}
              <label>{t("Brand")}<input name="brand" maxLength={120} /></label>
              <label>{t("Product name or number")}<input name="name" required maxLength={160} /></label>
              {inventory.supportsProductWeight && newProductType === "Bullet" && (
                <label>
                  {t("Bullet weight")}
                  <small>{t("Use the same unit as the recipe.")}</small>
                  <input name="bulletWeight" type="number" min="0.000001" step="any" required />
                </label>
              )}
            </InventoryMutationForm>
            {inventory.canCreateCustomSupplyTypes && (
              <details className="inventory-custom-type-form">
                <summary>{t("Add a custom product type")}</summary>
                <InventoryMutationForm
                  intent="create-product-type"
                  mutationId="create-product-type"
                  label="Save product type"
                  blocked={mutationBlocked}
                  reportState={reportState}
                  onSuccess={(result) => {
                    if (result.createdCustomTypeId) {
                      setNewProductType("Custom");
                      setNewCustomTypeId(result.createdCustomTypeId);
                    }
                  }}
                >
                  <label>{t("Product type name")}<input name="customTypeName" required maxLength={80} /></label>
                  <label>
                    {t("Inventory behavior")}
                    <select name="customTypeBehavior" required defaultValue="countedUnits">
                      <option value="countedUnits">{t("Counted units — total quantity and physical count")}</option>
                      <option value="packagedCountedUnits">{t("Packaged units — package size per purchase and physical count")}</option>
                      <option value="individualPackages">{t("Individual packages — each package can be marked empty")}</option>
                      <option value="countedStockWithStatus">{t("Counted stock — physical count and package status")}</option>
                    </select>
                  </label>
                  <small>{t("Behavior is permanent. Package size is recorded separately for each purchase.")}</small>
                </InventoryMutationForm>
              </details>
            )}
          </div>
          <div>
            <h3>{t("Record a purchase")}</h3>
            {inventory.products.some((product) => !product.archived) ? (
              <InventoryMutationForm
                intent="record-purchase"
                mutationId="record-purchase"
                label="Save purchase"
                blocked={mutationBlocked}
                reportState={reportState}
              >
                <label>
                  {t("Product")}
                  <select
                    name="productId"
                    required
                    value={selectedProductId}
                    onChange={(event) => setSelectedProductId(event.target.value)}
                  >
                    <option value="">{t("Select product")}</option>
                    {inventory.products.filter((product) => !product.archived).map((product) => (
                      <option key={product.id} value={product.id}>
                        {supplyTypeLabel(product.type, product.customTypeName, t)} · {[product.brand, product.name].filter(Boolean).join(" ")}
                      </option>
                    ))}
                  </select>
                </label>
                <div className="form-grid">
                  <label>{t("Purchase date")}<input type="date" name="purchaseDate" required defaultValue={localDateInputValue()} /></label>
                  {selectedProductSupportsPackageQuantities && inventory.supportsPackageQuantities ? (
                    <>
                      <label>{t("Package count")}<input type="number" name="packageCount" min="1" max="10000" step="1" required /></label>
                      <label>{t("Units per package")}<input type="number" name="unitsPerPackage" min="1" max="900719925474" step="1" required /></label>
                    </>
                  ) : (
                    <label>
                      {t(selectedProductQuantityLabel)}
                      <input type="number" name="quantity" min="1" max="10000" step="1" required />
                    </label>
                  )}
                  <label>{t("Total price")}<input type="number" name="totalPrice" min="0" step="0.01" required /></label>
                  <label>{t("Currency (ISO code)")}<input name="currency" maxLength={3} minLength={3} pattern="[A-Za-z]{3}" required defaultValue="EUR" /></label>
                </div>
              </InventoryMutationForm>
            ) : <p>{t("Create a product before recording a purchase.")}</p>}
          </div>
        </div>
        {inventory.products.length ? (
          <div className="table-wrap mt-3">
            <table>
              <thead><tr><th>{t("Type")}</th><th>{t("Brand")}</th><th>{t("Product")}</th><th>{t("Bullet weight")}</th><th>{t("Status")}</th><th>{t("Actions")}</th></tr></thead>
              <tbody>{inventory.products.map((product) => (
                <tr key={product.id}>
                  <td>{supplyTypeLabel(product.type, product.customTypeName, t)}</td>
                  <td>{product.brand || "—"}</td><td>{product.name}</td>
                  <td>{product.type === "Bullet"
                    ? product.bulletWeight ?? t("Unknown")
                    : "—"}</td>
                  <td>{t(product.archived ? "Archived" : "Active")}</td>
                  <td>
                    <div className="inventory-product-actions">
                      {inventory.supportsProductManagement && (
                        <>
                          <button className="button button-quiet" type="button" onClick={() => setDialog({ kind: "edit-product", product })}>
                            {t("Edit")}
                          </button>
                          <InventoryMutationForm
                            intent="archive-product"
                            mutationId={`archive-product:${product.id}`}
                            label={product.archived ? "Restore product" : "Archive product"}
                            blocked={mutationBlocked}
                            reportState={reportState}
                          >
                            <input type="hidden" name="productId" value={product.id} />
                            <input type="hidden" name="expectedRevision" value={product.revision} />
                            <input type="hidden" name="archived" value={String(!product.archived)} />
                          </InventoryMutationForm>
                          <InventoryMutationForm
                            intent="delete-product"
                            mutationId={`delete-product:${product.id}`}
                            label="Delete"
                            confirmMessage="Permanently delete this product? Products with purchase or recipe history cannot be deleted."
                            blocked={mutationBlocked}
                            reportState={reportState}
                          >
                            <input type="hidden" name="productId" value={product.id} />
                            <input type="hidden" name="expectedRevision" value={product.revision} />
                          </InventoryMutationForm>
                        </>
                      )}
                    </div>
                  </td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        ) : <EmptyState title={t("No supply products")} />}
        {inventory.products.length > 0 && !inventory.supportsProductManagement && (
          <p className="status-note">{t("Product editing and deletion require an updated Workshop server.")}</p>
        )}
        {dialog?.kind === "edit-product" && (
          <Dialog
            open
            title={t("Edit supply product")}
            closeLabel={t("Close")}
            onClose={closeDialog}
          >
            <InventoryMutationForm
              intent="update-product"
              mutationId={`product:${dialog.product.id}`}
              label="Save product"
              blocked={mutationBlocked}
              reportState={reportState}
              onSuccess={() => setDialog(null)}
            >
              <input type="hidden" name="productId" value={dialog.product.id} />
              <input type="hidden" name="expectedRevision" value={dialog.product.revision} />
              <p>{t("Type")}: {supplyTypeLabel(dialog.product.type, dialog.product.customTypeName, t)}</p>
              <label>{t("Brand")}<input name="brand" maxLength={120} defaultValue={dialog.product.brand ?? ""} /></label>
              <label>{t("Product name or number")}<input name="name" required maxLength={160} defaultValue={dialog.product.name} /></label>
              {inventory.supportsProductWeight && dialog.product.type === "Bullet" && (
                <label>
                  {t("Bullet weight")}
                  <small>{t("Use the same unit as the recipe.")}</small>
                  <input
                    name="bulletWeight"
                    type="number"
                    min="0.000001"
                    step="any"
                    required
                    defaultValue={dialog.product.bulletWeight ?? ""}
                  />
                </label>
              )}
            </InventoryMutationForm>
          </Dialog>
        )}
        {dialog?.kind === "adjust-stock" && (
          <Dialog
            open
            title={t("Correct physical count")}
            closeLabel={t("Close")}
            onClose={closeDialog}
          >
            <InventoryMutationForm
              intent="adjust-stock"
              mutationId={`adjust:${dialog.lot.id}`}
              label="Correct physical count"
              blocked={mutationBlocked}
              reportState={reportState}
              onSuccess={() => setDialog(null)}
            >
              <input type="hidden" name="lotId" value={dialog.lot.id} />
              <input type="hidden" name="expectedRevision" value={dialog.lot.revision} />
              <label>
                {t("Physical count")}
                <input
                  name="physicalCount"
                  type="number"
                  min="0"
                  step="1"
                  required
                  defaultValue={supplyBehavior(
                    dialog.productType,
                    productById.get(dialog.lot.productId)?.customTypeBehavior,
                  ) === "countedStockWithStatus" && dialog.lot.itemCount != null
                    ? dialog.lot.itemCount
                    : dialog.lot.availableQuantity}
                />
              </label>
              <label>{t("Reason")}<input name="reason" required maxLength={500} /></label>
            </InventoryMutationForm>
          </Dialog>
        )}
        {dialog?.kind === "lot-status" && (
          <Dialog
            open
            title={t(dialog.lot.isEmpty ? "Reopen package" : "Mark package empty")}
            closeLabel={t("Close")}
            onClose={closeDialog}
          >
            <InventoryMutationForm
              intent="set-lot-status"
              mutationId={`status:${dialog.lot.id}`}
              label={dialog.lot.isEmpty ? "Reopen package" : "Mark package empty"}
              blocked={mutationBlocked}
              reportState={reportState}
              onSuccess={() => setDialog(null)}
            >
              <input type="hidden" name="lotId" value={dialog.lot.id} />
              <input type="hidden" name="expectedRevision" value={dialog.lot.revision} />
              <input type="hidden" name="isEmpty" value={String(!dialog.lot.isEmpty)} />
            </InventoryMutationForm>
          </Dialog>
        )}
      </section>

      <section className="panel">
        <h2>{t("Purchase lots and stock")}</h2>
        {inventory.lots.length ? (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>{t("Product")}</th><th>{t("Purchase date")}</th><th>{t("Purchased")}</th>
                  <th>{t("Available")}</th><th>{t("Purchase cost")}</th><th>{t("Stock controls")}</th>
                </tr>
              </thead>
              <tbody>{inventory.lots.map((lot) => {
                const product = productById.get(lot.productId);
                const behavior = product
                  ? supplyBehavior(product.type, product.customTypeBehavior)
                  : null;
                const canCount = behavior === "countedUnits"
                  || behavior === "packagedCountedUnits"
                  || behavior === "countedStockWithStatus";
                const countedUnits = product?.type !== "Case" && canCount;
                const packageStatus = behavior === "individualPackages"
                  || behavior === "countedStockWithStatus";
                const countedStockStatus = behavior === "countedStockWithStatus";
                return (
                  <tr key={lot.id}>
                    <td>{product
                      ? `${supplyTypeLabel(product.type, product.customTypeName, t)} · ${[product.brand, product.name].filter(Boolean).join(" ")}`
                      : lot.productId}</td>
                    <td>{formatDate(lot.purchaseDate, culture)}</td>
                    <td>
                      {lot.packageCount != null && lot.unitsPerPackage != null
                        ? t("{packages} packages × {units} units ({total} total units)", {
                          packages: formatNumber(lot.packageCount, culture),
                          units: formatNumber(lot.unitsPerPackage, culture),
                          total: formatNumber(lot.purchasedQuantity, culture),
                        })
                        : `${formatNumber(lot.purchasedQuantity, culture)}${countedUnits ? ` ${t("units")}` : ""}`}
                    </td>
                    <td>
                      {formatNumber(countedStockStatus && lot.itemCount != null
                        ? lot.itemCount
                        : lot.availableQuantity, culture)}
                      {countedUnits ? ` ${t("units")}` : ""}
                    </td>
                    <td>{currencyAmount(lot.totalPrice, lot.currency, culture)}</td>
                    <td className="inventory-lot-controls">
                      {canCount && product && (
                        <button
                          className="button button-quiet"
                          type="button"
                          disabled={mutationBlocked}
                          onClick={() => setDialog({ kind: "adjust-stock", lot, productType: product.type })}
                        >
                          {t("Correct physical count")}
                        </button>
                      )}
                      {packageStatus && (
                        <button
                          className="button button-quiet"
                          type="button"
                          disabled={mutationBlocked}
                          onClick={() => setDialog({ kind: "lot-status", lot })}
                        >
                          {t(lot.isEmpty ? "Reopen package" : "Mark package empty")}
                        </button>
                      )}
                    </td>
                  </tr>
                );
              })}</tbody>
            </table>
          </div>
        ) : <EmptyState title={t("No purchases recorded")} message={t("Record a purchase to create the first stock lot.")} />}
      </section>

      <section className="panel">
        <div className="section-heading">
          <h2>{t("Physical component prices")}</h2>
          {inventory.missingComponentPrices.length > 0 && (
            <span className="status-note">{t("{count} missing prices", { count: inventory.missingComponentPrices.length })}</span>
          )}
        </div>
        <p>{t("Enter a component's purchase price once. Later corrections update that record and retain its history.")}</p>
        {components.length ? (
          <div className="inventory-component-list">
            {components.map((component) => {
              const purchase = componentByPurchaseId.get(component.id);
              return (
                <section key={component.id} className="inventory-component-row">
                  <div>
                    <h3>{componentLabel(component)}</h3>
                    <p>{purchase
                      ? t("Recorded price: {amount} on {date}", {
                        amount: currencyAmount(purchase.totalPrice, purchase.currency, culture),
                        date: formatDate(purchase.purchaseDate, culture),
                      })
                      : missingComponentIds.has(component.id)
                        ? t("Historical purchase price is unknown; no amount is included.")
                        : t("No purchase price recorded.")}</p>
                    {purchase && purchase.history.length > 1 && (
                      <details>
                        <summary>{t("Price correction history")} ({purchase.history.length})</summary>
                        <ul>
                          {purchase.history.map((revision) => (
                            <li key={revision.revision}>
                              v{revision.revision}: {currencyAmount(revision.totalPrice, revision.currency, culture)}
                              {" · "}{formatDate(revision.purchaseDate, culture)}
                              {revision.reason ? ` · ${revision.reason}` : ""}
                            </li>
                          ))}
                        </ul>
                      </details>
                    )}
                  </div>
                  <div className="inventory-component-actions">
                    <button
                      className="button button-quiet"
                      type="button"
                      onClick={() => setDialog({ kind: "component-price", component })}
                    >
                      {t(purchase ? "Correct component price" : "Record component price")}
                    </button>
                  </div>
                </section>
              );
            })}
          </div>
        ) : <EmptyState title={t("No physical components")} message={<Link to="/firearms?tab=inventory">{t("Create a physical component")}</Link>} />}
        {dialog?.kind === "component-price" && (() => {
          const component = dialog.component;
          const purchase = componentByPurchaseId.get(component.id);
          const intent = purchase ? "correct-component-purchase" : "component-purchase";
          return (
            <Dialog
              open
              title={t(purchase ? "Correct component price" : "Record component price")}
              description={t("Save the price and date for this physical component.")}
              closeLabel={t("Close")}
              onClose={closeDialog}
            >
              <InventoryMutationForm
                intent={intent}
                mutationId={`component:${component.id}`}
                label={purchase ? "Correct component price" : "Record component price"}
                blocked={mutationBlocked}
                reportState={reportState}
                onSuccess={() => setDialog(null)}
              >
                <input type="hidden" name="componentId" value={component.id} />
                {purchase && <input type="hidden" name="expectedRevision" value={purchase.revision} />}
                <div className="form-grid">
                  <label>{t("Purchase date")}<input name="purchaseDate" type="date" required defaultValue={purchase?.purchaseDate.slice(0, 10) ?? localDateInputValue()} /></label>
                  <label>{t("Total price")}<input name="totalPrice" type="number" min="0" step="0.01" required defaultValue={purchase?.totalPrice ?? ""} /></label>
                  <label>{t("Currency (ISO code)")}<input name="currency" maxLength={3} minLength={3} pattern="[A-Za-z]{3}" required defaultValue={purchase?.currency ?? "EUR"} /></label>
                  {purchase && <label>{t("Reason (optional)")}<input name="reason" maxLength={500} /></label>}
                </div>
              </InventoryMutationForm>
            </Dialog>
          );
        })()}
        {orphanedPurchases.length > 0 && (
          <section className="inventory-orphaned-prices">
            <h3>{t("Purchase history for unavailable components")}</h3>
            <ul>{orphanedPurchases.map((purchase) => (
              <li key={purchase.id}>
                {purchase.componentId}: {currencyAmount(purchase.totalPrice, purchase.currency, culture)}
                {" · "}{formatDate(purchase.purchaseDate, culture)}
              </li>
            ))}</ul>
          </section>
        )}
        {inventory.missingComponentPrices.some((id) => !componentById.has(id) && !pricedComponentIds.has(id)) && (
          <p className="status-note">{t("Some missing-price component records are no longer available for editing.")}</p>
        )}
      </section>
    </>
  );
}

export default function Inventory() {
  const { t } = useI18n();
  const data = useLoaderData() as InventoryLoaderData;
  const fetchers = useFetchers();
  const pendingScrollRestore = useRef<{ idempotencyKey: string; scrollY: number } | null>(null);

  useLayoutEffect(() => {
    const pending = pendingScrollRestore.current;
    if (!pending) return;
    const matchingFetcher = fetchers.find((fetcher) => {
      const result = fetcher.data as InventoryActionResult | undefined;
      return result?.idempotencyKey === pending.idempotencyKey;
    });
    if (!matchingFetcher || matchingFetcher.state !== "idle") return;

    pendingScrollRestore.current = null;
    window.requestAnimationFrame(() => window.scrollTo(0, pending.scrollY));
  }, [fetchers]);

  return (
    <div
      onSubmitCapture={(event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        const idempotencyKey = new FormData(form).get("idempotencyKey");
        if (typeof idempotencyKey !== "string" || !idempotencyKey) return;
        pendingScrollRestore.current = { idempotencyKey, scrollY: window.scrollY };
      }}
    >
      <PageTitle title={t("Inventory and finance")} subtitle={t("Online purchase records, stock lots and component costs.")} />
      {!data.online && (
        <section className="panel" role="status">
          <h2>{t("Inventory is online-only")}</h2>
          <p>{t("Reconnect to load or change inventory. No offline inventory operation was saved.")}</p>
        </section>
      )}
      <DeferredRoute
        data={data.data}
        fallback={<section className="panel" aria-busy="true">{t("Loading inventory…")}</section>}
        errorElement={<LoadingError />}
      >
        {(resolved: InventoryRouteData) => resolved
          ? <InventoryDataContent resolved={resolved} />
          : null}
      </DeferredRoute>
    </div>
  );
}

function InventoryDataContent({ resolved }: { resolved: Exclude<InventoryRouteData, null> }) {
  return <InventoryContent inventory={resolved[0]} components={resolved[1]} definitions={resolved[2]} />;
}
