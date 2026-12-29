import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { WorkshopFirearm } from "@morwalpizvideo/models";
import { createMemoryRouter, RouterProvider } from "react-router";
import { I18nProvider } from "../../i18n";
import { FirearmsContent } from "./component";
import type { EquipmentLoaderResources } from "./loader";

vi.mock("../../auth/AuthProvider", () => ({
  useWorkshopAuth: () => ({ offline: false, session: { account: { id: "account-1" } } }),
}));

const firearms: WorkshopFirearm[] = [{
  id: "drake",
  accountId: "account-1",
  manufacturer: "Example",
  model: "Drake",
  caliber: ".40 S&W",
  totalRounds: 500,
  revision: 1,
  archived: false,
}];

const resources: EquipmentLoaderResources = {
  firearms: Promise.resolve(firearms),
  definitions: Promise.resolve([]),
  inventory: Promise.resolve([]),
  installations: Promise.resolve([]),
  inventoryPanel: Promise.resolve([[], [], [], []]),
  maintenancePanel: Promise.resolve({
    firearms,
    definitions: [],
    inventory: [],
  }),
  shootingPanel: Promise.resolve({
    firearms,
    recipes: [],
    sessions: [],
  }),
};

const routers: ReturnType<typeof createMemoryRouter>[] = [];

function renderEquipment(initialEntry = "/firearms") {
  const router = createMemoryRouter(
    [{
      path: "/firearms",
      Component: () => <FirearmsContent resources={resources} />,
      action: () => ({ ok: true }),
    }],
    { initialEntries: [initialEntry] },
  );
  routers.push(router);
  return render(<I18nProvider><RouterProvider router={router} /></I18nProvider>);
}

afterEach(() => {
  cleanup();
  routers.splice(0).forEach((router) => router.dispose());
});

describe("Equipment firearms section", () => {
  it("shows shooting history after the firearms list", async () => {
    renderEquipment();

    const firearm = await screen.findByRole("link", { name: /Example Drake/ });
    const historyHeading = await screen.findByRole("heading", { name: "Recent shooting sessions" });
    expect(firearm.compareDocumentPosition(historyHeading) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.getByText("No shooting sessions recorded.")).toBeTruthy();
  });

  it("keeps maintenance in Equipment and submits through the existing workshop action", async () => {
    renderEquipment("/firearms?tab=maintenance");

    fireEvent.click(await screen.findByRole("button", { name: "+ Record maintenance" }));

    expect(document.querySelector('form input[name="intent"][value="maintenance"]')?.closest("form")
      ?.getAttribute("action")).toBe("/sessions/shooting");
  });
});
