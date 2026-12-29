import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { WorkshopFirearm, WorkshopRecipe } from "@morwalpizvideo/models";
import { Dialog } from "@morwalpiz/layout";
import { createMemoryRouter, RouterProvider } from "react-router";
import { I18nProvider } from "../../i18n";
import type { ShootingSessionsPanelData } from "./loader";
import { ShootingSessionsContent } from "./component";

vi.mock("../../auth/AuthProvider", () => ({
  useWorkshopAuth: () => ({ session: { account: { id: "account-1" } } }),
}));

const firearms: WorkshopFirearm[] = [
  {
    id: "drake",
    accountId: "account-1",
    manufacturer: "Example",
    model: "Drake",
    caliber: ".40 S&W",
    totalRounds: 0,
    revision: 1,
    archived: false,
  },
  {
    id: "nine",
    accountId: "account-1",
    manufacturer: "Example",
    model: "Nine",
    caliber: "9x19",
    totalRounds: 0,
    revision: 1,
    archived: false,
  },
  {
    id: "archived",
    accountId: "account-1",
    manufacturer: "Example",
    model: "Archived",
    caliber: ".40 S&W",
    totalRounds: 0,
    revision: 1,
    archived: true,
  },
];

const recipes: WorkshopRecipe[] = [
  {
    id: "recipe-40",
    accountId: "account-1",
    name: "Forty practice",
    caliber: " .40   S&W ",
    status: "Active",
    version: 1,
    updatedAt: "2026-01-01T00:00:00Z",
  },
  {
    id: "recipe-9",
    accountId: "account-1",
    name: "Nine practice",
    caliber: "9x19",
    status: "Active",
    version: 1,
    updatedAt: "2026-01-01T00:00:00Z",
  },
  {
    id: "archived-recipe-40",
    accountId: "account-1",
    name: "Archived forty",
    caliber: ".40 S&W",
    status: "Archived",
    version: 1,
    updatedAt: "2026-01-01T00:00:00Z",
  },
];

const shootingData: ShootingSessionsPanelData = {
  firearms,
  recipes,
  sessions: [],
};

const routers: ReturnType<typeof createMemoryRouter>[] = [];

function renderShootingSessions() {
  const router = createMemoryRouter(
    [{
      id: "shooting",
      path: "/firearms",
      Component: () => <ShootingSessionsContent data={shootingData} />,
    }],
    { initialEntries: ["/firearms"] },
  );
  routers.push(router);
  return render(<I18nProvider><RouterProvider router={router} /></I18nProvider>);
}

afterEach(() => {
  cleanup();
  routers.splice(0).forEach((router) => router.dispose());
});

function ShootingDialogHarness() {
  const [notes, setNotes] = useState("");

  return (
    <Dialog open title="Record shooting" closeLabel="Close" onClose={() => undefined}>
      <label>
        Notes
        <input value={notes} onChange={(event) => setNotes(event.target.value)} />
      </label>
    </Dialog>
  );
}

describe("Shooting sessions dialog", () => {
  it("keeps the active input focused while controlled fields update", async () => {
    render(<ShootingDialogHarness />);
    await screen.findByRole("dialog", { name: "Record shooting" });

    const notes = screen.getByRole("textbox", { name: "Notes" });
    notes.focus();
    fireEvent.change(notes, { target: { value: "Range notes" } });

    await waitFor(() => expect(document.activeElement).toBe(notes));
    expect(notes).toHaveProperty("value", "Range notes");
  });

  it("filters the recipe list to the selected firearm's normalized caliber", async () => {
    renderShootingSessions();
    await screen.findByText("No shooting sessions recorded.");
    fireEvent.click(await screen.findByRole("button", { name: "+ Record shooting" }));
    expect(document.querySelector(".shooting-sessions-form")?.getAttribute("action")).toBe("/sessions/shooting");
    fireEvent.change(screen.getByLabelText("Firearm"), { target: { value: "drake" } });
    fireEvent.click(screen.getByRole("button", { name: "+ Ammunition record" }));

    const recipe = screen.getByLabelText("Recipe") as HTMLSelectElement;
    const options = Array.from(recipe.options).map((option) => option.textContent);
    expect(options).toContain("Forty practice ·  .40   S&W ");
    expect(options).not.toContain("Nine practice · 9x19");
    expect(options).not.toContain("Archived forty · .40 S&W");
  });

  it("clears an ineligible recipe on firearm change without losing its quantity", async () => {
    renderShootingSessions();
    await screen.findByText("No shooting sessions recorded.");
    fireEvent.click(await screen.findByRole("button", { name: "+ Record shooting" }));
    const firearm = screen.getByLabelText("Firearm");
    fireEvent.change(firearm, { target: { value: "drake" } });
    fireEvent.click(screen.getByRole("button", { name: "+ Ammunition record" }));
    const recipe = screen.getByLabelText("Recipe") as HTMLSelectElement;
    fireEvent.change(recipe, { target: { value: "recipe-40" } });
    fireEvent.change(screen.getByLabelText("Quantity"), { target: { value: "50" } });

    fireEvent.change(firearm, { target: { value: "nine" } });

    expect(recipe.value).toBe("");
    expect(Array.from(recipe.options).map((option) => option.textContent))
      .toContain("Nine practice · 9x19");
    expect(Array.from(recipe.options).some((option) => option.value === "recipe-40")).toBe(false);
    expect((screen.getByLabelText("Quantity") as HTMLInputElement).value).toBe("50");
    expect(screen.getByText("Choose a matching recipe for each ammunition row or remove incomplete rows before saving.")).toBeTruthy();
    expect((screen.getByRole("button", { name: "Record session" }) as HTMLButtonElement).disabled).toBe(true);

    fireEvent.change(recipe, { target: { value: "recipe-9" } });
    expect((screen.getByRole("button", { name: "Record session" }) as HTMLButtonElement).disabled).toBe(false);
  });
});
