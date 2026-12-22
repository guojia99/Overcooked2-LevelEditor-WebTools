// Original common assets, frozen before Web substitutions. Never alias an old
// ingredient to its replacement when checking the actual catalog entry.
import inventory from '../data/recipe-inventory.json' with { type: 'json' };
export const { originals, canonical, labels } = inventory;
export const catalogId = id => inventory.aliases[id] ?? id;
export function ingredientName(id, scope, fallback) {
  const aliasId = catalogId(id);
  const unifiedId = canonical[id] ?? canonical[aliasId] ?? aliasId;
  return (scope === 'unified' ? labels[unifiedId] : undefined) ?? fallback ?? id;
}
export function ingredientNameForRecipe(id, recipe, scope, fallback) {
  const assetPath = (recipe?.assetPath ?? '').replace(/\\/g, '/');
  const isUnified = assetPath.includes('/commonW6/custom_recipes/') || inRecipeScope(recipe, 'unified');
  const recipeScope = isUnified ? 'unified' : scope;
  return ingredientName(id, recipeScope, fallback);
}
const byId = new Map(originals.map(row => [row.id, row]));
// Unified replacements reuse the original icon. New dishes have their own full-ID PNG.
const extensionIds = new Set((inventory.unifiedExtensions ?? []).map(row => row.id));
export function recipeIconId(id) {
  return extensionIds.has(id) ? id : id.replace(/^Web_Unified_/, '');
}
const native = new Set(originals.filter(r => r.source === 'native').map(r => r.guid));
const selected = new Map();
export function targetGuid(row) {
  const kept = row.mergedInto ? byId.get(row.mergedInto) : row;
  return kept.unifiedGuid ?? kept.guid;
}
const fingerprint = ids => ids.slice().sort().join('|');
for (const row of originals) {
  if (!row.mergedInto) selected.set(targetGuid(row), fingerprint(row.ingredients.map(id => canonical[id])));
}
for (const row of inventory.unifiedExtensions ?? []) {
  selected.set(row.guid, fingerprint(row.ingredients.map(catalogId)));
}
export function inRecipeScope(recipe, scope) {
  if (scope === 'all') return true;
  const local = recipe.group === 'levelset' || /^Assets[\\/]LevelSets[\\/]/i.test(recipe.assetPath ?? '');
  if (scope === 'local') return local;
  if (local || recipe.intermediate || !recipe.guid) return false;
  if (scope === 'native') return native.has(recipe.guid);
  return scope === 'unified' && selected.has(recipe.guid) &&
    selected.get(recipe.guid) === fingerprint((recipe.ingredients ?? []).map(catalogId));
}
