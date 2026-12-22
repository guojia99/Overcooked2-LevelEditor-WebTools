export const INGREDIENT_ALIASES: Record<string, string>;
export const NODE_INGREDIENT_SOURCES: Record<string, string>;
export const CREAM_SPRAY_IDS: string[];
export const CREAM_INGREDIENT_IDS: string[];
export const SODA_MACHINE_IDS: string[];
export const SODA_MACHINE_INGREDIENT_IDS: string[];
export const DRINK_MACHINE_IDS: string[];
export const DRINK_MACHINE_INGREDIENT_IDS: string[];
export const CONDIMENT_MACHINE_IDS: string[];
export const CONDIMENT_MACHINE_INGREDIENT_IDS: string[];
export function dispenserIngredientIds(prefabId: string): string[] | null;
export function condimentMachineForIngredient(id: string): string | null;
export interface AuditLevel {
  recipeGuids: string[];
  recipeIds?: string[];
  gameMode?: string;
  nativeRecipeGuids?: string[];
}
export interface AuditEntry { guid: string; id: string; nameZh?: string; ingredients?: string[] }
export interface AuditItem {
  prefabId?: string;
  prefabAssetPath?: string;
  dispenser?: { spawnerItemPrefabGuid?: string; randomItemGuids?: string[]; airWeight?: number };
  webBackpack?: { initialFillGuids?: string[] };
  foodSpawner?: { attachmentPrefabGuids?: string[] };
  soArray?: { pseudoPrefabGuids?: string[] };
}
export interface AuditRow { id: string; name: string; sources: string[] }
export function auditIngredients(input: {
  level: AuditLevel; selected?: Iterable<string>; recipes: AuditEntry[]; ingredients: AuditEntry[]; items: AuditItem[];
}): { missing: AuditRow[]; unrelated: AuditRow[]; warnings: string[]; supplied: AuditRow[] };
