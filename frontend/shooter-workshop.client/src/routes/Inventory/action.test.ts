import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  AccountApiResponseError,
  correctWorkshopComponentPurchase,
  createWorkshopCustomSupplyType,
  createWorkshopInventoryProduct,
  recordWorkshopInventoryPurchase,
  updateWorkshopInventoryProduct,
} from "@morwalpizvideo/services";
import { action } from "./action";

vi.mock("@morwalpizvideo/services", () => ({
  AccountApiResponseError: class AccountApiResponseError extends Error {
    status?: number;
    constructor(response: { status?: number; message?: string }) {
      super(response.message ?? "API rejected the request.");
      this.status = response.status;
    }
  },
  adjustWorkshopInventoryLot: vi.fn(),
  correctWorkshopComponentPurchase: vi.fn(),
  createWorkshopCustomSupplyType: vi.fn(),
  createWorkshopInventoryProduct: vi.fn(),
  deleteWorkshopInventoryProduct: vi.fn(),
  recordWorkshopComponentPurchase: vi.fn(),
  recordWorkshopInventoryPurchase: vi.fn(),
  setWorkshopInventoryProductArchived: vi.fn(),
  setWorkshopInventoryLotStatus: vi.fn(),
  updateWorkshopInventoryProduct: vi.fn(),
}));

const request = (values: Record<string, string>) =>
  new Request("https://workshop.local/inventory", {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams(values).toString(),
  });

beforeEach(() => {
  vi.clearAllMocks();
  vi.stubGlobal("navigator", { onLine: true });
});

describe("Inventory action", () => {
  it("creates an account supply product with a stable action key", async () => {
    await expect(action({
      request: request({
        intent: "create-product",
        idempotencyKey: "inventory-key",
        type: "Bullet",
        brand: "Brand",
        name: "Practice bullet",
      }),
    } as never)).resolves.toEqual({
      ok: true,
      intent: "create-product",
      idempotencyKey: "inventory-key",
    });

    expect(createWorkshopInventoryProduct).toHaveBeenCalledWith({
      type: "Bullet",
      brand: "Brand",
      name: "Practice bullet",
      idempotencyKey: "inventory-key",
    });
  });

  it("creates a custom product type and returns its ID for the product form", async () => {
    vi.mocked(createWorkshopCustomSupplyType).mockResolvedValue({
      id: "custom-type-1",
      name: "Targets",
      behavior: "countedUnits",
    });

    await expect(action({
      request: request({
        intent: "create-product-type",
        idempotencyKey: "custom-type-key",
        customTypeName: "Targets",
        customTypeBehavior: "countedUnits",
      }),
    } as never)).resolves.toEqual({
      ok: true,
      intent: "create-product-type",
      idempotencyKey: "custom-type-key",
      createdCustomTypeId: "custom-type-1",
    });
    expect(createWorkshopCustomSupplyType).toHaveBeenCalledWith({
      name: "Targets",
      behavior: "countedUnits",
      idempotencyKey: "custom-type-key",
    });
  });

  it("creates custom inventory products with a selected type ID", async () => {
    await action({
      request: request({
        intent: "create-product",
        idempotencyKey: "custom-product-key",
        type: "custom:custom-type-1",
        brand: "Brand A",
        name: "Target model",
      }),
    } as never);
    expect(createWorkshopInventoryProduct).toHaveBeenCalledWith({
      type: "Custom",
      customTypeId: "custom-type-1",
      brand: "Brand A",
      name: "Target model",
      idempotencyKey: "custom-product-key",
    });
  });

  it("requires explicit weights in new bullet forms and preserves omitted legacy updates", async () => {
    const createResult = await action({
      request: request({
        intent: "create-product",
        idempotencyKey: "bullet-create",
        type: "Bullet",
        name: "180gr",
        bulletWeight: "180",
      }),
    } as never);
    expect(createResult).toMatchObject({ ok: true });
    expect(createWorkshopInventoryProduct).toHaveBeenCalledWith({
      type: "Bullet",
      brand: null,
      name: "180gr",
      bulletWeight: 180,
      idempotencyKey: "bullet-create",
    });

    const missingWeightResult = await action({
      request: request({
        intent: "create-product",
        idempotencyKey: "bullet-missing-weight",
        type: "Bullet",
        name: "Unweighed bullet",
        bulletWeight: "",
      }),
    } as never);
    expect(missingWeightResult).toMatchObject({
      ok: false,
      uncertain: false,
      error: "Enter a valid bullet weight greater than zero.",
    });

    await action({
      request: request({
        intent: "update-product",
        idempotencyKey: "legacy-update",
        productId: "bullet-1",
        expectedRevision: "2",
        name: "180 grain",
        brand: "",
      }),
    } as never);
    expect(updateWorkshopInventoryProduct).toHaveBeenLastCalledWith("bullet-1", {
      name: "180 grain",
      brand: null,
      expectedRevision: 2,
      idempotencyKey: "legacy-update",
    });

    const blankUpdateResult = await action({
      request: request({
        intent: "update-product",
        idempotencyKey: "clear-weight",
        productId: "bullet-1",
        expectedRevision: "3",
        name: "180 grain",
        bulletWeight: "",
      }),
    } as never);
    expect(blankUpdateResult).toMatchObject({
      ok: false,
      uncertain: false,
      error: "Enter a valid bullet weight greater than zero.",
    });
    expect(updateWorkshopInventoryProduct).toHaveBeenCalledTimes(1);
  });

  it("does not submit inventory changes while offline", async () => {
    vi.stubGlobal("navigator", { onLine: false });

    await expect(action({
      request: request({
        intent: "record-purchase",
        idempotencyKey: "offline-key",
        productId: "product-1",
        purchaseDate: "2026-11-25",
        quantity: "10",
        totalPrice: "12.50",
        currency: "EUR",
      }),
    } as never)).resolves.toMatchObject({
      ok: false,
      uncertain: false,
      error: "Inventory changes are only available while online.",
    });
    expect(recordWorkshopInventoryPurchase).not.toHaveBeenCalled();
  });

  it("records package count and units separately for primer and bullet stock", async () => {
    await expect(action({
      request: request({
        intent: "record-purchase",
        idempotencyKey: "package-purchase-key",
        productId: "primer-1",
        purchaseDate: "2026-11-25",
        packageCount: "4",
        unitsPerPackage: "1500",
        totalPrice: "12.50",
        currency: "EUR",
      }),
    } as never)).resolves.toMatchObject({ ok: true });

    expect(recordWorkshopInventoryPurchase).toHaveBeenCalledWith({
      productId: "primer-1",
      purchaseDate: "2026-11-25",
      packageCount: 4,
      unitsPerPackage: 1500,
      totalPrice: 12.5,
      currency: "EUR",
      idempotencyKey: "package-purchase-key",
    });
  });

  it("accepts an optional component price correction reason", async () => {
    await expect(action({
      request: request({
        intent: "correct-component-purchase",
        idempotencyKey: "component-correction-key",
        componentId: "component-1",
        expectedRevision: "1",
        purchaseDate: "2026-11-25",
        totalPrice: "12.50",
        currency: "EUR",
      }),
    } as never)).resolves.toMatchObject({ ok: true });

    expect(correctWorkshopComponentPurchase).toHaveBeenCalledWith("component-1", {
      purchaseDate: "2026-11-25",
      totalPrice: 12.5,
      currency: "EUR",
      idempotencyKey: "component-correction-key",
      expectedRevision: 1,
    });
  });

  it("keeps a network-loss purchase outcome explicitly uncertain", async () => {
    vi.mocked(recordWorkshopInventoryPurchase).mockRejectedValue(new Error("Connection lost."));

    await expect(action({
      request: request({
        intent: "record-purchase",
        idempotencyKey: "purchase-key",
        productId: "product-1",
        purchaseDate: "2026-11-25",
        quantity: "10",
        totalPrice: "12.50",
        currency: "EUR",
      }),
    } as never)).resolves.toEqual({
      ok: false,
      intent: "record-purchase",
      idempotencyKey: "purchase-key",
      error: "Connection lost.",
      uncertain: true,
    });
  });

  it("treats known HTTP 400 responses as determinate while preserving the detail", async () => {
    vi.mocked(recordWorkshopInventoryPurchase).mockRejectedValue(
      new AccountApiResponseError({ status: 400, message: "Add a bullet weight first." }),
    );

    await expect(action({
      request: request({
        intent: "record-purchase",
        idempotencyKey: "bad-purchase",
        productId: "product-1",
        purchaseDate: "2026-11-25",
        quantity: "10",
        totalPrice: "12.50",
        currency: "EUR",
      }),
    } as never)).resolves.toMatchObject({
      ok: false,
      uncertain: false,
      error: "Add a bullet weight first.",
    });
  });
});
