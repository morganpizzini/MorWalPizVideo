import { getWorkshopFirearms, getWorkshopRecipes, getWorkshopShootingSessions } from "@morwalpizvideo/services";
import { redirect, type LoaderFunctionArgs } from "react-router";

export interface ShootingSessionsPanelData {
  firearms: Awaited<ReturnType<typeof getWorkshopFirearms>>;
  recipes: Awaited<ReturnType<typeof getWorkshopRecipes>>;
  sessions: Awaited<ReturnType<typeof getWorkshopShootingSessions>>;
}

export function loader({ request }: LoaderFunctionArgs) {
  const target = new URL(request.url);
  const tab = target.searchParams.get("tab");
  target.pathname = "/firearms";
  if (tab === "maintenance") target.searchParams.set("tab", tab);
  else target.searchParams.delete("tab");
  return redirect(`${target.pathname}${target.search}`);
}
