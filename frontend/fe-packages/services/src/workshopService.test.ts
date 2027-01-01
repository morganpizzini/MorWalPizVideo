import { afterEach, describe, expect, it, vi } from "vitest";
import {
  correctWorkshopShooting,
  getWorkshopBatches,
  getWorkshopInventory,
  getWorkshopProductionRecords,
  createAndInstallWorkshopComponent,
  installWorkshopComponent,
  removeWorkshopComponent,
  createWorkshopComponentDefinition,
  recordWorkshopMaintenance,
  recordWorkshopProduction,
  updateWorkshopProduction,
  recordWorkshopShooting,
  getWorkshopHistory,
  getWorkshopFirearmDetail,
  getWorkshopRecipe,
  getWorkshopRecipes,
  createWorkshopInventoryProduct,
  createWorkshopCustomSupplyType,
  updateWorkshopInventoryProduct,
  createWorkshopRecipe,
  updateWorkshopRecipe,
} from "./workshopService";
import { accountApiService } from "./apiTransport";
import { AccountApiResponseError } from "./index";
import { ApiResponseError as LegacyApiResponseError } from "./apiService";

afterEach(() => {
  vi.unstubAllGlobals();
  accountApiService.resetCsrfToken();
});

describe("Workshop account transport", () => {
  it("normalizes numeric and string recipe statuses at every response boundary", async () => {
    const active = {
      id: "recipe-active",
      accountId: "account-1",
      name: "Practice",
      caliber: "9x19",
      status: 0,
      version: 1,
      updatedAt: "2026-11-15T00:00:00Z",
    };
    const archived = { ...active, id: "recipe-archived", status: 1 };
    const archivedString = { ...active, id: "recipe-archived-string", status: "Archived" };
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: "recipe-status-csrf" })
          : String(input).endsWith("/recipes") && (!init?.method || init.method === "GET")
            ? Response.json([active, archived, archivedString])
            : String(input).endsWith("/recipe-detail")
              ? Response.json(archivedString)
              : Response.json(active),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await expect(getWorkshopRecipes()).resolves.toMatchObject([
      { id: "recipe-active", status: "Active" },
      { id: "recipe-archived", status: "Archived" },
      { id: "recipe-archived-string", status: "Archived" },
    ]);
    await expect(getWorkshopRecipe("recipe-detail")).resolves.toMatchObject({ status: "Archived" });
    await expect(createWorkshopRecipe({ name: "Practice", caliber: "9x19" }))
      .resolves.toMatchObject({ status: "Active" });
    await expect(updateWorkshopRecipe("recipe-active", {
      name: "Practice",
      caliber: "9x19",
      version: 1,
      idempotencyKey: "recipe-update",
    })).resolves.toMatchObject({ status: "Active" });
  });

  it("rejects unknown recipe status values instead of treating them as archived", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(Response.json([{
      id: "recipe-invalid",
      accountId: "account-1",
      name: "Practice",
      caliber: "9x19",
      status: 2,
      version: 1,
      updatedAt: "2026-11-15T00:00:00Z",
    }])));

    await expect(getWorkshopRecipes()).rejects.toThrow("Unsupported Workshop recipe status: 2");
  });

  it("uses the canonical batches route and account credentials without channel or bearer headers", async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      Response.json([
        {
          id: "batch-1",
          accountId: "account-1",
          recipeId: "recipe-1",
          recipeSnapshot: { name: "Practice", caliber: "9mm", version: 1 },
          productionSessionId: "production-1",
          productionDate: "2026-11-13T00:00:00Z",
          producedQuantity: 100,
          onHandQuantity: 100,
          revision: 0,
        },
      ]),
    );
    vi.stubGlobal("fetch", fetchMock);

    await getWorkshopBatches();

    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(String(fetchMock.mock.calls[0][0])).toBe(
      "/api/v1/workshop/ammunition/batches",
    );
    const options = fetchMock.mock.calls[0][1];
    expect(options?.credentials).toBe("include");
    const headers = new Headers(options?.headers);
    expect(headers.get("Authorization")).toBeNull();
    expect(headers.get("X-Channel-Id")).toBeNull();
  });

  it("posts production using server DTO field names and acquires CSRF through account mode", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: "workshop-csrf" })
          : Response.json({
              id: "operation-1",
              operationType: "ProductionRecorded",
              effectiveAt: "2026-11-13T00:00:00Z",
              recordedAt: "2026-11-13T00:00:01Z",
              contributionDigest: "digest",
            }),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await recordWorkshopProduction({
      recipeId: "recipe-1",
      recipeVersion: 1,
      productionDate: "2026-11-13T00:00:00Z",
      quantityProduced: 250,
      bulletProductId: "bullet-product",
      primerUntracked: false,
      bulletUntracked: false,
      primerLotAllocations: [{ lotId: "primer-lot", quantity: 250 }],
      bulletLotAllocations: [{ lotId: "bullet-lot", quantity: 250 }],
      notes: "range session",
      idempotencyKey: "production-key",
    });

    expect(String(fetchMock.mock.calls[1][0])).toBe(
      "/api/v1/workshop/ammunition/production",
    );
    const request = fetchMock.mock.calls[1][1];
    expect(new Headers(request?.headers).get("X-CSRF-TOKEN")).toBe("workshop-csrf");
    expect(JSON.parse(String(request?.body))).toMatchObject({
      recipeId: "recipe-1",
      productionDate: "2026-11-13T00:00:00Z",
      quantityProduced: 250,
      bulletProductId: "bullet-product",
      primerLotAllocations: [{ lotId: "primer-lot", quantity: 250 }],
      idempotencyKey: "production-key",
    });
  });

  it("uses account transport for online inventory reads and production-record prefill", async () => {
    const fetchMock = vi.fn().mockImplementation(() =>
      Promise.resolve(Response.json({
        products: [],
        lots: [],
        componentPurchases: [],
        spending: [],
        partialConsumptionCosts: [],
        missingComponentPrices: [],
      })),
    );
    vi.stubGlobal("fetch", fetchMock);

    await getWorkshopInventory();
    await getWorkshopProductionRecords();

    expect(fetchMock).toHaveBeenNthCalledWith(
      1,
      "/api/v1/workshop/inventory?representation=2",
      expect.objectContaining({ credentials: "include" }),
    );
    expect(String(fetchMock.mock.calls[1][0])).toBe(
      "/api/v1/workshop/ammunition/production",
    );
  });

  it("normalizes the server's lower-case supply types and defaults missing capabilities", async () => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json({
      products: [
        { id: "primer", type: "primer", name: "Primer", archived: false },
        { id: "bullet", type: "bullet", name: "Bullet", archived: false },
        { id: "powder", type: "powder", name: "Powder", archived: false },
        { id: "case", type: "case", name: "Case", archived: false },
        { id: "ammo", type: "commercialAmmunition", name: "Ammo", archived: false },
      ],
      lots: [],
      componentPurchases: [],
      spending: [],
      partialConsumptionCosts: [],
      missingComponentPrices: [],
    }));
    vi.stubGlobal("fetch", fetchMock);

    const inventory = await getWorkshopInventory();

    expect(inventory.products.map((product) => product.type)).toEqual([
      "Primer", "Bullet", "Powder", "Case", "CommercialAmmunition",
    ]);
    expect(inventory.products.every((product) => product.revision === 0)).toBe(true);
    expect(inventory.supportsPackageQuantities).toBe(false);
    expect(inventory.supportsProductManagement).toBe(false);
    expect(inventory.supportsUntrackedProductionSupplies).toBe(false);
    expect(inventory.supportsProductWeight).toBe(false);
    expect(inventory.supportsCustomSupplyTypes).toBe(false);
    expect(inventory.canCreateCustomSupplyTypes).toBe(false);
    expect(inventory.customSupplyTypes).toEqual([]);
    expect(String(fetchMock.mock.calls[0]?.[0])).toBe("/api/v1/workshop/inventory?representation=2");
  });

  it("normalizes custom types and preserves their behavior without translating user names", async () => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json({
      products: [{
        id: "custom-product",
        type: "custom",
        name: "A4",
        customTypeId: "custom-type",
        customTypeName: "Targets",
        customTypeBehavior: "countedUnits",
        archived: false,
      }],
      customSupplyTypes: [{ id: "custom-type", name: "Targets", behavior: "countedUnits" }],
      lots: [],
      componentPurchases: [],
      spending: [],
      partialConsumptionCosts: [],
      missingComponentPrices: [],
      supportsCustomSupplyTypes: true,
      canCreateCustomSupplyTypes: true,
    }));
    vi.stubGlobal("fetch", fetchMock);

    const inventory = await getWorkshopInventory();

    expect(inventory.products[0]).toMatchObject({
      type: "Custom",
      customTypeId: "custom-type",
      customTypeName: "Targets",
      customTypeBehavior: "countedUnits",
    });
    expect(inventory.customSupplyTypes).toEqual([
      { id: "custom-type", name: "Targets", behavior: "countedUnits" },
    ]);
    expect(inventory.canCreateCustomSupplyTypes).toBe(true);
  });

  it("submits custom type creation using the negotiated inventory representation", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) => Promise.resolve(
      String(input).endsWith("/csrf")
        ? Response.json({ token: "custom-type-csrf" })
        : Response.json({ id: "type-1", name: "Targets", behavior: "countedUnits" }),
    ));
    vi.stubGlobal("fetch", fetchMock);

    await createWorkshopCustomSupplyType({
      name: "Targets",
      behavior: "countedUnits",
      idempotencyKey: "custom-type-key",
    });

    expect(String(fetchMock.mock.calls[1]?.[0])).toBe(
      "/api/v1/workshop/inventory/product-types?representation=2",
    );
  });

  it("preserves explicit product weights and the product-weight capability", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(Response.json({
      products: [
        { id: "bullet-1", type: "bullet", name: "180gr", bulletWeight: 180, archived: false },
      ],
      lots: [],
      componentPurchases: [],
      spending: [],
      partialConsumptionCosts: [],
      missingComponentPrices: [],
      supportsProductWeight: true,
    })));

    const inventory = await getWorkshopInventory();

    expect(inventory.supportsProductWeight).toBe(true);
    expect(inventory.products[0]?.bulletWeight).toBe(180);
  });

  it("sends explicit product weights while leaving omitted legacy updates omitted", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) => Promise.resolve(
      String(input).endsWith("/csrf")
        ? Response.json({ token: "product-weight-csrf" })
        : Response.json({
            id: "bullet-1",
            type: "Bullet",
            name: "180gr",
            bulletWeight: 180,
            archived: false,
            revision: 1,
          }),
    ));
    vi.stubGlobal("fetch", fetchMock);

    await createWorkshopInventoryProduct({
      type: "Bullet",
      brand: "Santolini",
      name: "180gr",
      bulletWeight: 180,
      idempotencyKey: "create-weight",
    });
    await updateWorkshopInventoryProduct("bullet-1", {
      name: "180 grain",
      expectedRevision: 1,
      idempotencyKey: "legacy-update",
    });

    expect(JSON.parse(String(fetchMock.mock.calls[1]?.[1]?.body))).toMatchObject({
      type: "Bullet",
      name: "180gr",
      bulletWeight: 180,
    });
    const omittedUpdate = JSON.parse(String(fetchMock.mock.calls[2]?.[1]?.body)) as Record<string, unknown>;
    expect(omittedUpdate).not.toHaveProperty("bulletWeight");
  });

  it("exports the account transport error separately and keeps the legacy class identity", async () => {
    expect(AccountApiResponseError).not.toBe(LegacyApiResponseError);
    const fetchMock = vi.fn((input: RequestInfo | URL) => Promise.resolve(
      String(input).endsWith("/csrf")
        ? Response.json({ token: "production-error-csrf" })
        : Response.json(
            { title: "Bad request", detail: "Add a bullet weight to the selected product." },
            { status: 400 },
          ),
    ));
    vi.stubGlobal("fetch", fetchMock);

    let caughtError: unknown;
    try {
      await recordWorkshopProduction({
        recipeId: "recipe-1",
        recipeVersion: 1,
        productionDate: "2026-12-01",
        quantityProduced: 10,
        bulletProductId: "bullet-1",
        primerUntracked: false,
        bulletUntracked: false,
        primerLotAllocations: [],
        bulletLotAllocations: [],
        idempotencyKey: "production-error-key",
      });
    } catch (error) {
      caughtError = error;
    }
    expect(caughtError).toBeInstanceOf(AccountApiResponseError);
    expect(caughtError).not.toBeInstanceOf(LegacyApiResponseError);
    expect(caughtError).toMatchObject({
      status: 400,
      message: "Add a bullet weight to the selected product.",
    });
  });

  it("rejects unknown supply type strings instead of silently casting them", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(Response.json({
      products: [{ id: "unknown", type: "Misc", name: "Unknown", archived: false }],
      lots: [],
      componentPurchases: [],
      spending: [],
      partialConsumptionCosts: [],
      missingComponentPrices: [],
    })));

    await expect(getWorkshopInventory()).rejects.toThrow("Unsupported Workshop supply product type: Misc");
  });

  it("updates a production record with its expected revision and selected lot allocations", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: "production-edit-csrf" })
          : Response.json({ id: "operation-edit" }),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await updateWorkshopProduction("session/1", {
      recipeId: "recipe-1",
      recipeVersion: 2,
      productionDate: "2026-11-14T00:00:00Z",
      quantityProduced: 75,
      bulletProductId: "bullet-product",
      primerUntracked: false,
      bulletUntracked: false,
      primerLotAllocations: [{ lotId: "primer-lot", quantity: 75 }],
      bulletLotAllocations: [{ lotId: "bullet-lot", quantity: 75 }],
      notes: "corrected",
      idempotencyKey: "production-edit-key",
      expectedRevision: 3,
    });

    expect(String(fetchMock.mock.calls[1][0])).toBe(
      "/api/v1/workshop/ammunition/production/session%2F1",
    );
    expect(new Headers(fetchMock.mock.calls[1][1]?.headers).get("X-CSRF-TOKEN"))
      .toBe("production-edit-csrf");
    expect(JSON.parse(String(fetchMock.mock.calls[1][1]?.body))).toMatchObject({
      expectedRevision: 3,
      quantityProduced: 75,
      primerLotAllocations: [{ lotId: "primer-lot", quantity: 75 }],
    });
  });

  it("preserves explicit untracked ammunition and installation usage segments", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: "shooting-csrf" })
          : Response.json({ id: "operation-2" }),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await recordWorkshopShooting({
      firearmId: "firearm-1",
      date: "2026-11-13T00:00:00Z",
      totalRounds: 150,
      notes: "mixed consumption",
      untrackedAmmunition: 50,
      ammunitionRecords: [
        { recipeId: "recipe-1", quantity: 100 },
      ],
      usageSegments: [
        { componentId: "component-1", installationId: "installation-1", quantity: 150 },
      ],
      idempotencyKey: "shooting-key",
    });

    const body = JSON.parse(String(fetchMock.mock.calls[1][1]?.body));
    expect(String(fetchMock.mock.calls[1][0])).toBe(
      "/api/v1/workshop/sessions/shooting",
    );
    expect(body).toMatchObject({
      untrackedAmmunition: 50,
      ammunitionRecords: [
        { recipeId: "recipe-1", quantity: 100 },
      ],
      usageSegments: [
        { componentId: "component-1", installationId: "installation-1", quantity: 150 },
      ],
    });
  });

  it("records maintenance through the account-protected command route", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      Promise.resolve(
        String(input).endsWith("/csrf")
          ? Response.json({ token: "maintenance-csrf" })
          : Response.json({ id: "maintenance-1" }),
      ),
    );
    vi.stubGlobal("fetch", fetchMock);

    await recordWorkshopMaintenance({
      componentId: "component-1",
      eventType: "Inspection",
      date: "2026-11-13T00:00:00Z",
      roundCountAtEvent: 125,
      description: "Inspect component",
      idempotencyKey: "maintenance-key",
    });

    expect(String(fetchMock.mock.calls[1][0])).toBe(
      "/api/v1/workshop/maintenance",
    );
    expect(JSON.parse(String(fetchMock.mock.calls[1][1]?.body))).toMatchObject({
      componentId: "component-1",
      eventType: "Inspection",
      idempotencyKey: "maintenance-key",
    });
  });

  it("encodes bounded history filters as query parameters", async () => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json([]));
    vi.stubGlobal("fetch", fetchMock);

    await getWorkshopHistory({ page: 2, pageSize: 50, type: "ShootingRecorded" });

    expect(String(fetchMock.mock.calls[0][0])).toBe(
      "/api/v1/workshop/history?page=2&pageSize=50&type=ShootingRecorded",
    );
  });

  it.each([
    [0, "Current"],
    [1, "Pending"],
    [2, "Inconsistent"],
    [9, "Unknown"],
  ] as const)("normalizes the firearm projection state %s", async (wireState, expectedState) => {
    const fetchMock = vi.fn().mockResolvedValue(Response.json({ projectionState: wireState }));
    vi.stubGlobal("fetch", fetchMock);

    const detail = await getWorkshopFirearmDetail("firearm-1", { installationPage: 2 });

    expect(detail.projectionState).toBe(expectedState);
    expect(String(fetchMock.mock.calls[0][0])).toContain("installationPage=2");
  });

    it("posts a shooting correction to the append-only correction route", async () => {
      const fetchMock = vi.fn((input: RequestInfo | URL) =>
        Promise.resolve(
          String(input).endsWith("/csrf")
            ? Response.json({ token: "correction-csrf" })
            : Response.json({ id: "operation-5" }),
        ),
      );
      vi.stubGlobal("fetch", fetchMock);

      await correctWorkshopShooting({
        originalOperationId: "shooting-1",
        replacementShooting: {
          firearmId: "firearm-1",
          date: "2026-11-13T00:00:00Z",
          totalRounds: 50,
          untrackedAmmunition: 50,
          ammunitionRecords: [],
          usageSegments: [],
          idempotencyKey: "replacement-key",
        },
        idempotencyKey: "correction-key",
      });

      expect(String(fetchMock.mock.calls[1][0])).toBe(
        "/api/v1/workshop/sessions/shooting/correct",
      );
      expect(JSON.parse(String(fetchMock.mock.calls[1][1]?.body))).toMatchObject({
        originalOperationId: "shooting-1",
        replacementShooting: { totalRounds: 50 },
        idempotencyKey: "correction-key",
      });
    });

    it("uses the compatibility and installation command routes with account CSRF", async () => {
        const fetchMock = vi.fn((input: RequestInfo | URL) =>
          Promise.resolve(
            String(input).endsWith("/csrf")
              ? Response.json({ token: "component-csrf" })
              : Response.json({ component: { id: "component-1" }, installation: { id: "installation-1" } }),
          ),
        );
        vi.stubGlobal("fetch", fetchMock);

        await createWorkshopComponentDefinition({
          name: "Trigger",
          trackingMode: "Counter",
          compatibilityTags: ["9mm", "pistol"],
        });
        await createAndInstallWorkshopComponent({
          definitionId: "definition-1",
          firearmId: "firearm-1",
          installedAt: "2026-11-14T00:00:00Z",
          idempotencyKey: "create-install-key",
        });
        await installWorkshopComponent({
          componentId: "component-1",
          firearmId: "firearm-1",
          installedAt: "2026-11-14T00:00:00Z",
          idempotencyKey: "install-key",
        });
        await removeWorkshopComponent("installation/1", {
          removedAt: "2026-11-14T01:00:00Z",
          revision: 1,
          idempotencyKey: "remove-key",
        });

        expect(JSON.parse(String(fetchMock.mock.calls[1][1]?.body))).toMatchObject({
          compatibilityTags: ["9mm", "pistol"],
        });
        expect(String(fetchMock.mock.calls[2][0])).toBe(
          "/api/v1/workshop/components/install",
        );
        expect(String(fetchMock.mock.calls[3][0])).toBe(
          "/api/v1/workshop/components/installations",
        );
        expect(String(fetchMock.mock.calls[4][0])).toBe(
          "/api/v1/workshop/components/installations/installation%2F1/remove",
        );
        expect(new Headers(fetchMock.mock.calls[4][1]?.headers).get("X-CSRF-TOKEN")).toBe(
          "component-csrf",
        );
    });
  });
