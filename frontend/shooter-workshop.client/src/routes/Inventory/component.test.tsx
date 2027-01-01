import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { transferableAbortController } from "node:util";
import { URLSearchParams as NodeURLSearchParams } from "node:url";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { WorkshopInventory } from "@morwalpizvideo/models";
import { I18nProvider } from "../../i18n";
import type { InventoryLoaderData } from "./loader";
import Inventory from "./component";

class NodeCompatibleAbortController {
  private readonly controller = transferableAbortController();

  get signal() {
    return this.controller.signal;
  }

  abort(reason?: unknown) {
    this.controller.abort(reason);
  }
}

const routers: ReturnType<typeof createMemoryRouter>[] = [];

afterEach(() => {
  cleanup();
  routers.splice(0).forEach((router) => router.dispose());
  vi.unstubAllGlobals();
});

beforeEach(() => {
  vi.stubGlobal("AbortController", NodeCompatibleAbortController);
  vi.stubGlobal("URLSearchParams", NodeURLSearchParams);
  window.localStorage.setItem("shooter-workshop.culture", "en-GB");
});

describe("Inventory custom product types", () => {
  it("selects a newly created type and keeps its package behavior on purchases", async () => {
    const inventory: WorkshopInventory = {
      products: [],
      customSupplyTypes: [],
      lots: [],
      componentPurchases: [],
      spending: [],
      partialConsumptionCosts: [],
      missingComponentPrices: [],
      supportsPackageQuantities: true,
      canCreateCustomSupplyTypes: true,
    };
    const loaderData = (): InventoryLoaderData => ({
      online: true,
      data: Promise.resolve([inventory, [], []]),
    });
    const router = createMemoryRouter([{
      path: "/inventory",
      element: <Inventory />,
      loader: loaderData,
      action: async ({ request }) => {
        const form = await request.formData();
        const intent = String(form.get("intent"));
        const idempotencyKey = String(form.get("idempotencyKey"));
        if (intent === "create-product-type") {
          const customType = {
            id: "primers-type",
            name: "Primers",
            behavior: "packagedCountedUnits" as const,
          };
          inventory.customSupplyTypes = [customType];
          inventory.products = [{
            id: "product-1",
            type: "Custom",
            customTypeId: customType.id,
            customTypeName: customType.name,
            customTypeBehavior: customType.behavior,
            name: "Brand A primers",
            archived: false,
            revision: 0,
          }];
          return { ok: true, intent, idempotencyKey, createdCustomTypeId: customType.id };
        }
        return { ok: true, intent, idempotencyKey };
      },
    }], { initialEntries: ["/inventory"] });
    routers.push(router);

    render(<I18nProvider><RouterProvider router={router} /></I18nProvider>);

    fireEvent.click(await screen.findByText("Add a custom product type"));
    fireEvent.change(screen.getByLabelText("Product type name"), { target: { value: "Primers" } });
    fireEvent.change(screen.getByLabelText("Inventory behavior"), {
      target: { value: "packagedCountedUnits" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Save product type" }));

    await waitFor(() => {
      expect((screen.getByLabelText("Type") as HTMLSelectElement).value).toBe("custom:primers-type");
    });
    fireEvent.change(screen.getByLabelText("Product"), { target: { value: "product-1" } });
    expect(screen.getByText("Package count")).toBeTruthy();
    expect(screen.getByText("Units per package")).toBeTruthy();
  });
});
