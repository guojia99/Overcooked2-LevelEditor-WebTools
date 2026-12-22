// Exercise the real list/compact renderers against the published catalog, without Unity.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { build } from '../web/node_modules/esbuild/lib/main.js';

const read = file => JSON.parse(readFileSync(new URL(`../web/public/${file}`, import.meta.url)));
const catalog = Object.values(read('recipes.json').groupFiles).flatMap(file => read(file).recipes);
const dish = id => catalog.find(r => r.id === id);
const { outputFiles } = await build({
  stdin: { contents: `export * from './recipeCard'; export * from './recipePickerFilters';`,
    resolveDir: fileURLToPath(new URL('../web/src/', import.meta.url)) },
  bundle: true, platform: 'node', format: 'cjs', write: false,
});
globalThis.localStorage = { getItem: () => null };
globalThis.window = { addEventListener() {}, location: { search: '', hostname: 'localhost' } };
globalThis.document = { addEventListener() {} };
const mod = { exports: {} };
new Function('module', 'exports', outputFiles[0].text)(mod, mod.exports);
const { computeCardGroups, rlCardHtml, rlCompactCardHtml, recipeCookSteps, collectCookStepsFromRecipes,
  collectUtensilsFromRecipes } = mod.exports;
const swapped = [...catalog];
const indices = catalog.flatMap((r, i) => r.id === 'FriedMeat' ? [i] : []);
assert.equal(indices.length, 2);
const [a, b] = indices;
[swapped[a], swapped[b]] = [swapped[b], swapped[a]];
const groups = (r, allRecipes = catalog) => computeCardGroups(r, { allRecipes });
const changed = catalog.filter(r => JSON.stringify(groups(r)) !== JSON.stringify(groups(r, swapped)));
assert.deepEqual(changed.map(r => r.id), [], `${changed.length} cards depend on FriedMeat catalog order`);

const burger = filling => dish(`LettuceTomatoCucumberPineappleCheese${filling}Burger`);
const meat = burger('Meat');
const beef = ['MeatSO', 'MeatSO'];
const chicken = ['BurritoChickenSO', 'BurritoChickenSO'];
for (const allRecipes of [catalog, swapped]) {
  for (const [r, patties] of [[meat, beef], [burger('Chicken'), chicken], [burger('ChickenMeat'), [...chicken, ...beef]]]) {
    const pans = groups(r, allRecipes).filter(g => g.step === 'FryingPan');
    assert.deepEqual(pans.map(g => g.ingredients), patties.map(id => [id]), r.id);
    assert.equal(rlCardHtml(r, { allRecipes }).match(/catalog\/FryPan.png/g)?.length, patties.length);
  }
  const mixed = dish('MixedUltimateBurger');
  const steps = groups(mixed, allRecipes).map(g => [g.step, ...(g.extraSteps ?? []).map(e => e.step)]);
  assert.equal(steps.filter(s => s.join() === 'MixingBowl,DeepFatFryer').length, 4);
  assert.equal(steps.filter(s => s.join() === 'MixingBowl,FryingPan').length, 1);
  assert.equal(steps.filter(s => s.join() === 'FryingPan').length, 9);
  assert.deepEqual(recipeCookSteps(mixed, allRecipes), ['MixingBowl', 'DeepFatFryer', 'FryingPan']);
  assert.deepEqual(recipeCookSteps(dish('Cake_Honey_SO'), allRecipes), ['MixingBowl', 'OvenTray']);
  assert(collectUtensilsFromRecipes([dish('Web_FriedRice_Egg')], allRecipes).includes('Pot'));
  assert.match(rlCardHtml(dish('Web_FriedRice_Egg'), { allRecipes }), /rl-chip-badge.*catalog\/Pot.png/);
  assert.doesNotMatch(rlCardHtml(dish('Salad_Plain_SO'), { allRecipes }), /rl-step-icon/);
  // A stale stored group must not replace the composition in compact cards or filter choices.
  const stale = { ...meat, cookingGroups: [{ step: '', ingredients: ['FriedMeat'], utensils: [] }] };
  assert.deepEqual(recipeCookSteps(stale, allRecipes), ['FryingPan']);
  assert.match(rlCompactCardHtml(stale, { allRecipes }), />煎锅</);
  assert.deepEqual(collectCookStepsFromRecipes([stale], allRecipes), ['FryingPan']);
  assert(collectUtensilsFromRecipes([stale], allRecipes).includes('FryPan'));
}

const mixedPan = groups({ isCustom: true, mixing: true, cookingStep: 'FryingPan', ingredients: ['FlourSO'] });
assert.deepEqual(mixedPan.map(g => [g.step, ...g.extraSteps.map(e => e.step)]), [['MixingBowl', 'FryingPan']]);

const local = { id: 'FriedMeat', assetPath: 'Assets/LevelSets/test/custom_recipes/FriedMeat.asset',
  cookingStep: 'OvenTray', ingredients: ['PotatoSO'], nameZh: '本关烤土豆' };
for (const allRecipes of [[local, ...catalog], [...catalog, local]]) {
  assert.deepEqual(groups(meat, allRecipes), groups(meat));
  const custom = { id: 'Test', group: 'levelset', isCustom: true, compositionIds: ['FriedMeat'] };
  assert.deepEqual(groups(custom, allRecipes).map(g => [g.step, g.ingredients]), [['OvenTray', ['PotatoSO']]]);
  assert.deepEqual(groups({ ...custom, compositionIds: [meat.id] }, allRecipes), groups(meat));
  const label = { id: 'Test', ingredients: ['friedmeat'] };
  assert.match(rlCardHtml(label, { allRecipes }), /data-name="煎肉排"/);
  assert.match(rlCardHtml({ ...label, group: 'levelset' }, { allRecipes }), /data-name="本关烤土豆"/);
}
console.log(`PASS: ${catalog.length} cards stable across FriedMeat order, independent pans, mixed steps, badges, raw salad, compact tags and local scope`);
