/** Run against the static catalog or a saved /api/recipes response (--catalog=path). */
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { build, levels, offlineContext } from './gen-unified-recipe-levels.mjs';
import { canonical, catalogId, inRecipeScope, labels, originals, recipeIconId, targetGuid } from './lib/recipe-scope.mjs';

const read = path => readFileSync(path, 'utf8').replace(/^\uFEFF/, '');
const root = new URL('../../', import.meta.url);
const load = path => JSON.parse(read(new URL(path, root)));
const arg = process.argv[2];
assert(!arg || arg.startsWith('--catalog='), 'Usage: node check-unified-recipes.mjs [--catalog=path]');
const offline = offlineContext();
const recipes = arg ? JSON.parse(read(arg.slice(10))).recipes : offline.recipes;
const ctx = { ...offline, recipes };
const byGuid = new Map(recipes.map(r => [r.guid, r]));
const byId = new Map(originals.map(r => [r.id, r]));
const unified = recipes.filter(r => inRecipeScope(r, 'unified'));
const stable = new Set(Object.values(canonical));
const signature = r => [r.type, ...r.ingredients.map(id => canonical[id]).sort()].join('|');
const expected = originals.filter(r => !r.mergedInto);
const extensions = load('layout-editor/scripts/data/recipe-inventory.json').unifiedExtensions;
assert.equal(originals.length, 410);
assert.equal(byId.size, originals.length);
assert.equal(new Set(originals.map(r => r.guid)).size, originals.length);
assert.equal(Object.keys(canonical).length, 136);
assert.deepEqual(new Set(originals.flatMap(r => r.ingredients)), new Set(Object.keys(canonical)));
assert.equal(stable.size, 62);
assert.deepEqual(new Set(Object.keys(labels)), stable);
for (const id of stable) assert.equal(canonical[id], id);
// A dish casts one vote per ingredient, even when it uses multiple portions.
const votes = new Map();
for (const row of originals) {
  for (const id of new Set(row.ingredients)) votes.set(id, (votes.get(id) ?? 0) + 1);
}
assert.equal(canonical.RiceSO, 'SushiRiceSO');
assert.equal(canonical.dlc08_chicken, 'BurritoChickenSO');
// The native tortilla accepts fried beef chunks, not the more common burger patty.
assert.equal(canonical.MeatSO, 'BurritoMeatSO');
assert.equal(labels.BurritoMeatSO, '牛肉（切块）');
for (const [id, chosen] of Object.entries(canonical)) {
  if (chosen === 'SushiRiceSO' || chosen === 'BurritoChickenSO' || chosen === 'BurritoMeatSO') continue;
  assert(votes.get(chosen) >= votes.get(id), `${id} is used by more common recipes than ${chosen}`);
}
assert.equal(expected.length, 348);
assert.equal(new Set(expected.map(signature)).size, expected.length, 'Duplicate dish after substitution');
assert.equal(recipes.filter(r => inRecipeScope(r, 'native')).length, 136);
assert.equal(unified.length, expected.length + extensions.length);
assert.equal(unified.filter(r => r.type === 'milktea').length, 7);
for (const row of extensions) {
  const dish = byGuid.get(row.guid);
  assert(dish && inRecipeScope(dish, 'unified'), row.id);
  assert.equal(dish.id, row.id);
  assert.equal(dish.type, row.type, row.id);
}
assert.deepEqual(new Set(unified.flatMap(r => r.ingredients.map(catalogId))), stable);
for (const r of unified) {
  const leaves = new Set(r.ingredients.map(catalogId));
  for (const group of r.cookingGroups) {
    for (const id of group.ingredients) assert(leaves.has(catalogId(id)), `${r.id} shows ${id} instead of a recipe ingredient`);
  }
}
if (arg) {
  const published = new Map(offline.recipes.filter(r => inRecipeScope(r, 'unified')).map(r => [r.guid, r]));
  assert.equal(published.size, unified.length);
  // Live and static catalogs omit different optional fields. Compare the actual
  // cooking sequence, including repeated ingredients and the required tools.
  const steps = r => r.cookingGroups.map(g => [g.step, g.ingredients.map(catalogId), g.utensils ?? []]);
  for (const r of unified) {
    const stored = published.get(r.guid);
    assert(stored, `Missing from the published unified list: ${r.id}`);
    assert.deepEqual(steps(stored), steps(r), `Published cooking steps differ from Unity: ${r.id}`);
  }
}
const available = new Set(ctx.ingredients.map(i => catalogId(i.id)));
for (const id of stable) assert(available.has(id), `Missing public ingredient ${id}`);
for (const original of originals) {
  const dst = byGuid.get(targetGuid(original));
  assert(dst && inRecipeScope(dst, 'unified'), `Missing or wrong ingredients: ${original.id}`);
  assert.equal(dst.type, original.type, original.id);
  assert.match(dst.assetPath, /^Assets\/common/);
  const kept = original.mergedInto ? byId.get(original.mergedInto) : original;
  assert(!kept.mergedInto && signature(original) === signature(kept), `Bad merge ${original.id}`);
  if (original.source === 'web') {
    assert.equal(kept.source, 'web', original.id);
    assert(!original.unifiedGuid, `Web recipes must keep the GUID: ${original.id}`);
    const web = byGuid.get(original.guid);
    assert.deepEqual(web.ingredients.map(catalogId).sort(), original.ingredients.map(id => canonical[id]).sort(), original.id);
  }
  if (original.source !== 'archive') {
    const prev = byGuid.get(original.guid);
    assert(prev && prev.id === original.id, `Original missing: ${original.id}`);
    assert.equal(inRecipeScope(prev, 'native'), original.source === 'native');
    assert.equal(inRecipeScope(prev, 'unified'), original.guid === dst.guid);
  }
  if (original.unifiedGuid) assert.equal(dst.id, `Web_Unified_${original.id}`);
}
const w6 = recipes.filter(r => r.group === 'commonw6');
const names = new Set(load('Assets/commonW6/custom_recipes/names.json').names.map(n => n.id));
assert.equal(w6.filter(r => r.intermediate).length, 23);
assert.equal(w6.filter(r => !r.intermediate).length, 76 + extensions.length);
assert.deepEqual(new Set(w6.filter(r => !r.intermediate).map(r => r.guid)),
  new Set([...originals.map(r => r.unifiedGuid).filter(Boolean), ...extensions.map(r => r.guid)]));
for (const r of w6) {
  if (!r.intermediate) assert(existsSync(new URL(`layout-editor/web/public/icons/recipes/${recipeIconId(r.id)}.png`, root)), r.id);
  assert((r.intermediate || names.has(r.id)) && r.assetPath.startsWith('Assets/commonW6/custom_recipes/'), r.id);
  assert.equal(read(new URL(r.assetPath + '.meta', root)).match(/^guid: (\w+)/m)?.[1], r.guid, r.id);
  assert.equal(Boolean(r.mixing), /^  type: 3$/m.test(read(new URL(r.assetPath, root))), r.id);
  assert(r.ingredients.every(id => stable.has(catalogId(id))), r.id);
}
const sample = unified.find(r => r.ingredients.includes('SushiRiceSO'));
for (const change of [{ group: 'levelset' }, { assetPath: 'Assets/LevelSets/private/dish.asset' },
    { intermediate: true }, { ingredients: [...sample.ingredients, 'SushiRiceSO'] },
    { ingredients: sample.ingredients.map(id => id === 'SushiRiceSO' ? 'RiceSO' : id) }]) {
  assert(!inRecipeScope({ ...sample, ...change }, 'unified'), JSON.stringify(change));
}
const menu = new Map(unified.map(r => [r.id.replace(/^Web_Unified_/, ''), r]));
const single = levels.filter(l => l.dishIds.length === 1);
assert.equal(single.length, 30);
assert.equal(levels.length, 33);
assert.deepEqual(new Set(single.map(l => l.type)), new Set(unified.map(r => r.type)));
// Exercise the very same layout builder as the live Unity writer, with the
// checked-in placement catalog. This must also work without the editor running.
for (const l of levels) {
  const dishes = l.dishIds.map(id => menu.get(id));
  assert(dishes.every(Boolean), l.id);
  const sceneAssetPath = `Assets/LevelSets/test_unified_recipes/scenes/${l.id}.unity`;
  const layout = build(l, ctx, { sceneAssetPath, items: [] });
  assert.deepEqual(layout.menu, dishes.map(d => d.guid), l.id);
  const provided = new Set(layout.crates);
  if (l.tools.includes('tea')) provided.add('HotWaterSO');
  if (l.tools.includes('drink')) provided.add('rootbeer');
  assert.deepEqual(provided, new Set(dishes.flatMap(d => d.ingredients.map(catalogId))), l.id);
  const ofKind = kind => layout.doc.items.filter(i => i.stubKind === kind);
  assert.equal(ofKind('Player').length, 4, l.id);
  assert.equal(ofKind('ServingStation').length, 1, l.id);
  const returns = layout.doc.items.filter(i => ['PlateReturn', 'GlassReturn'].includes(i.stubKind));
  assert.equal(returns.length, 1, l.id);
  const useGlass = ['smoothie', 'float', 'ice_cream', 'milk_slush'].includes(l.type);
  assert.equal(returns[0].stubKind, useGlass ? 'GlassReturn' : 'PlateReturn', l.id);
  assert.equal(returns[0].plateReturn.returnClean, true, l.id);
  assert.equal(ofKind('ServingStation')[0].servingStation.plateReturnInstanceId, returns[0].instanceId, l.id);
  assert.equal(layout.doc.floors[0].widthCells, 10, l.id);
  assert.equal(layout.doc.floors[0].depthCells, 7, l.id);
  if (dishes.length === 1) assert.equal(dishes[0].type, l.type);
  else assert(dishes.some((d, i) => d.ingredients.some(id => dishes.slice(i + 1).some(r => r.ingredients.includes(id)))), l.id);
}
console.log(`PASS: ${originals.length} original records, ${unified.length} unified dishes, ${stable.size} ingredients, ${single.length} categories, ${levels.length} test menus and layouts`);
