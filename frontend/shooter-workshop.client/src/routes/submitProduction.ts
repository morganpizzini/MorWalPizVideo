import {
  AccountApiResponseError,
  getWorkshopBatches,
  getWorkshopInventory,
  getWorkshopProductionRecords,
  recordWorkshopProduction,
  updateWorkshopProduction,
} from "@morwalpizvideo/services";
import type {
  WorkshopProductionLotAllocation,
  WorkshopProductionSession,
} from "@morwalpizvideo/models";
import { isValidOldestLotAllocation } from "./productionAllocations";

export type ProductionIntent = "produce" | "update-production";

export type ProductionActionResult =
  | { ok: true; intent: ProductionIntent }
  | {
      ok: false;
      error: string;
      uncertain: boolean;
      intent: ProductionIntent;
      idempotencyKey: string;
    };

const text = (form: FormData, key: string): string => {
  const value = form.get(key);
  return typeof value === "string" ? value.trim() : "";
};

function optionalBoolean(form: FormData, key: string): boolean | undefined | null {
  const value = form.get(key);
  if (value === null) return undefined;
  if (value === "true") return true;
  if (value === "false") return false;
  return null;
}

function isWorkshopAllocation(value: unknown): value is WorkshopProductionLotAllocation {
  return typeof value === "object"
    && value !== null
    && "lotId" in value
    && typeof value.lotId === "string"
    && "quantity" in value
    && typeof value.quantity === "number"
    && Number.isSafeInteger(value.quantity)
    && value.quantity > 0;
}

function allocations(form: FormData, field: string): WorkshopProductionLotAllocation[] | null {
  try {
    const parsed: unknown = JSON.parse(text(form, field));
    return Array.isArray(parsed) && parsed.every(isWorkshopAllocation) ? parsed : null;
  } catch {
    return null;
  }
}

function failed(
  intent: ProductionIntent,
  idempotencyKey: string,
  error: string,
  uncertain = false,
): ProductionActionResult {
  return { ok: false, error, uncertain, intent, idempotencyKey };
}

export async function submitProduction(form: FormData): Promise<ProductionActionResult> {
  const formIntent = text(form, "intent");
  if (formIntent && formIntent !== "produce" && formIntent !== "update-production") {
    return failed("produce", text(form, "idempotencyKey"), "Unsupported production action.");
  }
  const intent = formIntent === "update-production" ? "update-production" : "produce";
  const idempotencyKey = text(form, "idempotencyKey");
  const recipeId = text(form, "recipeId");
  const recipeVersion = Number(text(form, "recipeVersion"));
  const recipeBulletWeightInput = text(form, "recipeBulletWeight");
  const recipeBulletWeight = recipeBulletWeightInput ? Number(recipeBulletWeightInput) : undefined;
  const productionDate = text(form, "productionDate");
  const quantityProduced = Number(text(form, "quantityProduced"));
  const bulletProductId = text(form, "bulletProductId");
  const primerUntrackedInput = optionalBoolean(form, "primerUntracked");
  const bulletUntrackedInput = optionalBoolean(form, "bulletUntracked");
  const primerLotAllocations = allocations(form, "primerLotAllocations");
  const bulletLotAllocations = allocations(form, "bulletLotAllocations");
  const notes = text(form, "notes");
  const sessionId = text(form, "sessionId");
  const expectedRevision = Number(text(form, "expectedRevision"));

  if (
    !idempotencyKey
    || !recipeId
    || !Number.isSafeInteger(recipeVersion)
    || recipeVersion < 1
    || !productionDate
    || !Number.isSafeInteger(quantityProduced)
    || quantityProduced < 1
    || primerUntrackedInput === null
    || bulletUntrackedInput === null
    || !primerLotAllocations
    || !bulletLotAllocations
  ) {
    return failed(intent, idempotencyKey, "Please review the form.");
  }
  if (recipeBulletWeightInput
    && (recipeBulletWeight === undefined || !Number.isFinite(recipeBulletWeight) || recipeBulletWeight <= 0)) {
    return failed(intent, idempotencyKey, "The recipe bullet weight is invalid.");
  }

  if (typeof navigator !== "undefined" && !navigator.onLine) {
    return failed(intent, idempotencyKey, "Inventory production is only available while online.");
  }

  let inventory;
  try {
    inventory = await getWorkshopInventory();
  } catch (error) {
    return failed(
      intent,
      idempotencyKey,
      error instanceof Error ? error.message : "Inventory could not be refreshed.",
    );
  }

  let session: WorkshopProductionSession | undefined;
  if (intent === "update-production") {
    if (!sessionId || !Number.isSafeInteger(expectedRevision) || expectedRevision < 0) {
      return failed(intent, idempotencyKey, "Please review the form.");
    }

    try {
      const [records, batches] = await Promise.all([
        getWorkshopProductionRecords(),
        getWorkshopBatches(),
      ]);
      session = records.find((record) => record.session.id === sessionId)?.session;
      const batch = session
        ? batches.find((item) => item.id === session?.batchId)
        : undefined;
      if (!batch) {
        return failed(intent, idempotencyKey, "The production batch could not be loaded.");
      }
      const consumedQuantity = Math.max(0, batch.producedQuantity - batch.onHandQuantity);
      if (quantityProduced < consumedQuantity) {
        return failed(
          intent,
          idempotencyKey,
          `Production quantity cannot be lower than ${consumedQuantity} units already consumed from this batch.`,
        );
      }
    } catch (error) {
      return failed(
        intent,
        idempotencyKey,
        error instanceof Error ? error.message : "Production records could not be refreshed.",
      );
    }

    if (!session || session.revision !== expectedRevision || session.recipeId !== recipeId) {
      return failed(
        intent,
        idempotencyKey,
        "This production record changed or is no longer available. Reload before editing it.",
      );
    }
  }

  if ((session?.primerUntracked && primerUntrackedInput === undefined)
    || (session?.bulletUntracked && bulletUntrackedInput === undefined)) {
    return failed(intent, idempotencyKey, "Update the client before editing production with untracked supplies.");
  }
  const primerUntracked = primerUntrackedInput ?? session?.primerUntracked ?? false;
  const bulletUntracked = bulletUntrackedInput ?? session?.bulletUntracked ?? false;
  if (!bulletUntracked && !bulletProductId) {
    return failed(intent, idempotencyKey, "Select a bullet product or mark bullets as untracked.");
  }
  if (bulletUntracked && (bulletProductId || bulletLotAllocations.length > 0)) {
    return failed(intent, idempotencyKey, "Untracked bullets cannot include an inventory product or lots.");
  }
  if (primerUntracked && primerLotAllocations.length > 0) {
    return failed(intent, idempotencyKey, "Untracked primers cannot include inventory lots.");
  }

  const recipe = session?.recipeSnapshot;
  const primerProductId = recipe?.primerProductId
    ?? text(form, "primerProductId");
  const powderProductId = recipe?.powderProductId ?? text(form, "powderProductId");
  if (!primerProductId || !powderProductId) {
    return failed(
      intent,
      idempotencyKey,
      "Update this recipe with primer and powder products before recording production.",
    );
  }
  const primerProduct = inventory.products.find(
    (product) => product.id === primerProductId && product.type === "Primer",
  );
  const powderProduct = inventory.products.find(
    (product) => product.id === powderProductId && product.type === "Powder",
  );
  const bulletProduct = bulletUntracked
    ? undefined
    : inventory.products.find(
        (product) => product.id === bulletProductId && product.type === "Bullet",
      );
  if (
    !primerProduct
    || !powderProduct
    || (!bulletUntracked && !bulletProduct)
    || (intent === "produce" && (
      powderProduct.archived
      || (!primerUntracked && primerProduct.archived)
      || (!bulletUntracked && bulletProduct?.archived)
    ))
    || (intent === "update-production"
      && bulletProduct?.archived
      && bulletProductId !== session?.bulletProductId)
  ) {
    return failed(intent, idempotencyKey, "Select active products for this production.");
  }
  if ((primerUntracked || bulletUntracked)
    && inventory.supportsUntrackedProductionSupplies !== true) {
    return failed(intent, idempotencyKey, "Untracked supplies require an updated Workshop server.");
  }
  const retainsHistoricalBullet = intent === "update-production"
    && bulletProductId === session?.bulletProductId;
  const effectiveRecipeBulletWeight = recipe?.bulletWeight ?? recipeBulletWeight;
  if (!bulletUntracked && !retainsHistoricalBullet) {
    if (inventory.supportsProductWeight !== true) {
      return failed(intent, idempotencyKey, "Tracked bullet production requires an updated Workshop server.");
    }
    if (effectiveRecipeBulletWeight === null || effectiveRecipeBulletWeight === undefined) {
      return failed(intent, idempotencyKey, "Add a bullet weight to the recipe before recording tracked production.");
    }
    if (bulletProduct?.bulletWeight === null || bulletProduct?.bulletWeight === undefined) {
      return failed(intent, idempotencyKey, "Add a bullet weight to the selected product before recording tracked production.");
    }
    if (bulletProduct.bulletWeight !== effectiveRecipeBulletWeight) {
      return failed(intent, idempotencyKey, "Select a bullet product whose recorded weight matches the recipe bullet weight.");
    }
  }

  const primerAllocationValid = primerUntracked
    ? primerLotAllocations.length === 0
    : isValidOldestLotAllocation(
        inventory,
        primerProductId,
        quantityProduced,
        primerLotAllocations,
        session,
        "primer",
      );
  const bulletAllocationValid = bulletUntracked
    ? bulletLotAllocations.length === 0
    : isValidOldestLotAllocation(
        inventory,
        bulletProductId,
        quantityProduced,
        bulletLotAllocations,
        session,
        "bullet",
      );
  if (!primerAllocationValid || !bulletAllocationValid) {
    return failed(
      intent,
      idempotencyKey,
      "The selected lots no longer match oldest-first available stock. Reload inventory and select again.",
    );
  }

  const body = {
    recipeId,
    recipeVersion,
    productionDate,
    quantityProduced,
    bulletProductId,
    primerUntracked,
    bulletUntracked,
    primerLotAllocations,
    bulletLotAllocations,
    notes: notes || null,
    idempotencyKey,
  };

  try {
    if (intent === "update-production") {
      await updateWorkshopProduction(sessionId, { ...body, expectedRevision });
    } else {
      await recordWorkshopProduction(body);
    }
    return { ok: true, intent };
  } catch (error) {
    const uncertain = !(error instanceof AccountApiResponseError)
      || (error.status ?? 500) >= 500
      || error.status === 409;
    return failed(
      intent,
      idempotencyKey,
      error instanceof Error ? error.message : "The request could not be completed.",
      uncertain,
    );
  }
}
