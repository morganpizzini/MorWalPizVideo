import {
  getWorkshopBatches,
  getWorkshopProductionRecords,
  getWorkshopRecipes,
} from "@morwalpizvideo/services";
import { loadOnlineInventory } from "../onlineInventory";
import type { OnlineInventoryAvailability } from "../onlineInventory";
import type { ShouldRevalidateFunctionArgs } from "react-router";

export interface AmmunitionLoaderResources {
  recipes: ReturnType<typeof getWorkshopRecipes>;
  batches: ReturnType<typeof getWorkshopBatches>;
  inventory: Promise<OnlineInventoryAvailability>;
  productionRecords: ReturnType<typeof getWorkshopProductionRecords>;
  productionPanel: Promise<[
    Awaited<ReturnType<typeof getWorkshopRecipes>>,
    Awaited<ReturnType<typeof getWorkshopBatches>>,
    Awaited<ReturnType<typeof getWorkshopProductionRecords>>,
  ]>;
}

export function loader() {
  const recipes = getWorkshopRecipes();
  const batches = getWorkshopBatches();
  const inventory = loadOnlineInventory();
  const productionRecords = getWorkshopProductionRecords();
  return {
    recipes,
    batches,
    inventory,
    productionRecords,
    productionPanel: Promise.all([recipes, batches, productionRecords]),
  } satisfies AmmunitionLoaderResources;
}

export function ammunitionShouldRevalidate({
  currentUrl,
  nextUrl,
  defaultShouldRevalidate,
  formData,
}: ShouldRevalidateFunctionArgs): boolean {
  if (formData?.get("intent") === "journal-create") return false;

  if (
    defaultShouldRevalidate &&
    currentUrl.pathname === nextUrl.pathname &&
    currentUrl.search !== nextUrl.search
  ) {
    const currentSearch = new URLSearchParams(currentUrl.search);
    const nextSearch = new URLSearchParams(nextUrl.search);
    currentSearch.delete("tab");
    currentSearch.delete("recipeId");
    nextSearch.delete("tab");
    nextSearch.delete("recipeId");
    if (currentSearch.toString() === nextSearch.toString()) return false;
  }

  return defaultShouldRevalidate;
}
