import type { WorkshopRecipe } from "@morwalpizvideo/models";

export function shootingErrorMessage(
  error: string,
  recipes: WorkshopRecipe[],
  translate: (key: string, values?: Record<string, string | number>) => string,
): string {
  const insufficientMatch = /^Insufficient ammunition for recipe '(.+)'\.$/.exec(error);
  if (insufficientMatch) {
    const value = insufficientMatch[1];
    const recipe = recipes.find((item) => item.id === value);
    if (recipe) return translate("Insufficient ammunition for recipe '{name}'.", { name: recipe.name });
    if (/^(?:[a-f\d]{24}|recipe[-_][\w-]+)$/i.test(value)) {
      return translate("Insufficient ammunition for the selected recipe.");
    }
    return translate("Insufficient ammunition for recipe '{name}'.", { name: value });
  }
  if (error === "Insufficient ammunition for the selected recipe.") {
    return translate("Insufficient ammunition for the selected recipe.");
  }
  return error;
}
