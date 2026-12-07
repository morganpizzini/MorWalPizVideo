import { getWorkshopRecipeJournalEntries, ApiResponseError } from "@morwalpizvideo/services";
import type { WorkshopRecipeJournalEntry } from "@morwalpizvideo/models";
import type { LoaderFunctionArgs } from "react-router";

export type RecipeJournalResourceData =
  | { recipeId: string; entries: WorkshopRecipeJournalEntry[] }
  | { recipeId: string; error: string };

export async function recipeJournalResourceLoader({
  params,
}: LoaderFunctionArgs): Promise<RecipeJournalResourceData> {
  const recipeId = params.recipeId;
  if (!recipeId) throw new Response("Recipe was not found.", { status: 404 });

  try {
    return {
      recipeId,
      entries: await getWorkshopRecipeJournalEntries(recipeId),
    };
  } catch (error) {
    if (error instanceof ApiResponseError && error.status === 401) throw error;
    return {
      recipeId,
      error: error instanceof Error ? error.message : "Recipe journal could not be loaded.",
    };
  }
}
