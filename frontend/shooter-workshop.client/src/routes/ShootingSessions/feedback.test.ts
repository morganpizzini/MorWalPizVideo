import { describe, expect, it } from "vitest";
import type { WorkshopRecipe } from "@morwalpizvideo/models";
import { shootingErrorMessage } from "./feedback";

const recipes: WorkshopRecipe[] = [{
  id: "6af8ae578827eea48273901c",
  accountId: "account-1",
  name: "Allenamento",
  caliber: "9mm",
  bulletWeight: 180,
  status: "Active",
  version: 2,
  updatedAt: "2026-12-01T00:00:00Z",
}];

const translate = (key: string, values?: Record<string, string | number>) =>
  values ? key.replace("{name}", String(values.name)) : key;

describe("shooting failure feedback", () => {
  it("shows a recipe name instead of a recipe identifier and retains unknown fallback", () => {
    expect(shootingErrorMessage(
      "Insufficient ammunition for recipe '6af8ae578827eea48273901c'.",
      recipes,
      translate,
    )).toBe("Insufficient ammunition for recipe 'Allenamento'.");

    expect(shootingErrorMessage(
      "Insufficient ammunition for the selected recipe.",
      [],
      translate,
    )).toBe("Insufficient ammunition for the selected recipe.");
  });

  it("localizes server feedback that already contains the recipe display name", () => {
    expect(shootingErrorMessage(
      "Insufficient ammunition for recipe 'Allenamento'.",
      recipes,
      translate,
    )).toBe("Insufficient ammunition for recipe 'Allenamento'.");
  });
});
