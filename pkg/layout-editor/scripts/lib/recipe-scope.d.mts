export type RecipeScope = 'all' | 'unified' | 'native' | 'local';
export interface OriginalRecipe {
  id: string; guid: string; name: string; type: string; source: 'web' | 'native' | 'archive';
  ingredients: string[]; mergedInto?: string; unifiedGuid?: string;
}
export const originals: OriginalRecipe[];
export const canonical: Record<string, string>;
export const labels: Record<string, string>;
export function ingredientName(id: string, scope: RecipeScope, fallback?: string): string;
export function ingredientNameForRecipe(
  id: string,
  recipe: { guid?: string; group?: string; assetPath?: string; intermediate?: boolean; ingredients?: string[] },
  scope: RecipeScope,
  fallback?: string,
): string;
export function targetGuid(row: OriginalRecipe): string;
export function recipeIconId(id: string): string;
export function catalogId(id: string): string;
export function inRecipeScope(recipe: {
  guid?: string; group?: string; assetPath?: string; intermediate?: boolean; ingredients?: string[];
}, scope: RecipeScope): boolean;
