import { describe, expect, it } from "vitest";
import type { WorkshopComponentDefinition } from "@morwalpizvideo/models";
import { sortActiveComponentDefinitions } from "./EquipmentPanels";

const definition = (
  id: string,
  name: string,
  archived = false,
): WorkshopComponentDefinition => ({
  id,
  accountId: "account-1",
  name,
  trackingMode: "Counter",
  compatibilityTags: [],
  archived,
  revision: 1,
});

describe("component definition selector ordering", () => {
  it("sorts active definitions alphabetically without mutating input", () => {
    const items = [
      definition("z", "Zulu"),
      definition("a", "Alpha"),
      definition("archived", "Beta", true),
      definition("b", "Bravo"),
    ];
    const originalOrder = items.map((item) => item.id);

    expect(sortActiveComponentDefinitions(items, "en-GB").map((item) => item.name))
      .toEqual(["Alpha", "Bravo", "Zulu"]);
    expect(items.map((item) => item.id)).toEqual(originalOrder);
  });
});
