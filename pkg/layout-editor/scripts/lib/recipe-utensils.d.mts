import type { AuditEntry, AuditLevel } from './ingredient-audit.mjs';

export const STEP_UTENSILS: Record<string, string[]>;
interface CookingStep { step: string; utensils?: string[] }
export interface UtensilRecipe extends AuditEntry {
  type?: string;
  platingStep?: string;
  cookingStep?: string;
  mixing?: boolean;
  intermediate?: boolean;
  compositionIds?: string[];
  cookingGroups?: (CookingStep & {
    extraSteps?: CookingStep[];
    ingredientSteps?: Record<string, string[]> | { ingredient: string; steps: string[] }[];
  })[];
}
export function recipeNeedsMug(r: UtensilRecipe): boolean;
export function recipeNeedsKettle(r: UtensilRecipe): boolean;
export function recipeNeedsTray(r: UtensilRecipe): boolean;
export function recipeNeedsGlass(r: UtensilRecipe): boolean;
export interface UtensilUsageRow {
  id: string;
  name: string;
  count: number;
  recipes: { id: string; name: string }[];
}
export function recipeUtensilUsage(input: {
  recipes: UtensilRecipe[];
  level?: AuditLevel | null;
  selected?: Iterable<string>;
  wholeLevel?: boolean;
}): {
  total: number;
  tableware: UtensilUsageRow[];
  cookware: UtensilUsageRow[];
  stations: UtensilUsageRow[];
  warnings: string[];
};
