// Exercises the actual Web fill code against either the shipped fallback or a read-only catalog dump.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { runInNewContext } from 'node:vm';
import { offlineContext } from './gen-unified-recipe-levels.mjs';
import { inRecipeScope } from './lib/recipe-scope.mjs';

const root = new URL('../../', import.meta.url);
const web = new URL('layout-editor/web/', root);
const read = p => readFileSync(p, 'utf8');
const ts = createRequire(new URL('package.json', web))('typescript');
const offline = offlineContext();
const catalog = process.argv[2] ? JSON.parse(read(process.argv[2])).recipes : offline.recipes;
const unified = catalog.filter(r => inRecipeScope(r, 'unified'));
const byId = new Map(catalog.map(r => [r.id, r]));
const S = { ingredientsCache: offline.ingredients, items: [], catalogByGuid: new Map() };
function load(file, stubs = {}) {
  const url = new URL('src/' + file + '.ts', web);
  const local = createRequire(url);
  const context = { exports: {}, structuredClone, require: name =>
    name.includes('/scripts/lib/') ? local(name) : stubs[name] ?? {} };
  runInNewContext(ts.transpileModule(read(url), { compilerOptions: {
    module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022,
  }}).outputText, context, { filename: url.pathname });
  return context.exports;
}
const rk = load('editor/recipeKnowledge', {
  './state': { S }, '../recipeGroups': load('recipeGroups'), '../ingredientLabels': load('ingredientLabels'),
});
S.intermediatesCache = rk.utensilIntermediateRecipes(catalog);
const fill = (...ids) => rk.computeUtensilIngredientFill(ids.map(id => {
  assert(byId.has(id), id); return byId.get(id);
}), catalog);
const eq = (a, b, msg) => assert.deepEqual([...a].sort(), [...b].sort(), msg);
assert.equal(unified.length, 351);
const snapshot = JSON.stringify(catalog);
eq(rk.missingIntermediateRecipes(unified).map(r => r.id), [], 'unexpected missing batter warnings');
for (const dish of unified) {
  const f = fill(dish.id);
  const bowl = f.get('MixerBowl');
  if (bowl) assert.equal(bowl.intermediates.length, 0, dish.id);
  for (const g of dish.cookingGroups ?? []) {
    if (!['Mixer', 'MixingBowl'].includes(g.step)) continue;
    for (const id of g.ingredients) assert(bowl?.ings.includes(id), dish.id + ' omits ' + id);
    assert(bowl.capacity >= g.ingredients.length, dish.id + ' mixer capacity');
  }
  for (const [vessel, entry] of f) {
    if (['FryPan', 'FrierBasket', 'Steamer'].includes(vessel))
      assert(!entry.ings.includes('FlourSO'), dish.id + ' sends flour to ' + vessel);
    for (const id of entry.intermediates) assert(byId.get(id)?.guid || rk.steamerDoughGuid(id), id);
  }
}
for (const [id, extra] of [['Cake_HoneyCarrot_SO', 'CarrotSO'], ['Cake_HoneyChocolate_SO', 'ChocolateSO']]) {
  const bowl = fill(id).get('MixerBowl');
  eq(bowl.ings, ['FlourSO', 'EggSO', 'HoneycombSO', extra], id);
  assert.equal(bowl.capacity, 4);
  assert.equal(rk.findBatterIntermediateForRecipe(byId.get(id)), undefined);
}
assert.equal(rk.findBatterIntermediateForRecipe(byId.get('Cake_Chocolate_SO')).id, 'DLC08_mixedfloureggchocolate');
const repeated = {id:'repeat', ingredients:['EggSO','FlourSO','EggSO','ChocolateSO']};
assert.equal(rk.findBatterIntermediateForRecipe(repeated), undefined);
const mixedSteam = fill('Steamed_Carrot_SO','Steamed_Meat_SO','Web_Steamed_Prawns','Web_Steamed_Fish');
eq(mixedSteam.get('MixerBowl').ings, ['FlourSO','CarrotSO','MeatSO','PrawnSO']);
assert.equal(mixedSteam.get('MixerBowl').capacity, 2);
const steam = mixedSteam.get('Steamer');
assert.equal(steam.clear, false);
eq(steam.ings, ['SushiFishSO']);
eq(steam.intermediates, ['MixedFlourCarrot','MixedFlourMeat','Web_Steamed_PrawnPrep']);
const support = new URL('Assets/commonW6/recipe_support/', root);
for (const name of ['MixedFlourCarrot','MixedFlourMeat','MixedFlourPrawns']) {
  const wrapper = read(new URL(name + '.asset', support));
  assert.match(wrapper, /guid: 753d9e70603f6a140b05f30f176ec2dd/);
  assert(wrapper.includes('bundleName: bundle18') && wrapper.includes('mixedingredients/' + name + '.asset'));
  assert(read(new URL(name + '.asset.meta', support)).includes('guid: ' + rk.steamerDoughGuid(name)));
}
const manager = load('editor/ui/utensilManager', {
  '../state': {S}, '../recipeKnowledge': rk, '../coords': {prefabIdFromPath: p => p},
  '../stubControls': {stubKindOf: it => it.stubKind}, '../partLevel': {itemInCurrentPart: () => true},
  '../../utensilRecipeFilters': {emptyUtensilRecipeFilters: () => ({})},
});
S.items = ['MixerBowl','Steamer'].map(prefabAssetPath => ({prefabAssetPath,stubKind:'CookingUtensil'}));
const ingredients = new Map(offline.ingredients.map(i => [i.id,i.guid]));
const recipeGuids = new Map(catalog.map(r => [r.id,r.guid]));
assert.equal(manager.applyUtensilIngredientFill(mixedSteam, ingredients, recipeGuids), 2);
eq(S.items[1].cookingUtensil.allowedIngredientGuids, [ingredients.get('SushiFishSO'),
  recipeGuids.get('Web_Steamed_PrawnPrep'),rk.steamerDoughGuid('MixedFlourCarrot'),rk.steamerDoughGuid('MixedFlourMeat')]);
// One pan of chopped beef feeds the native tortilla and the custom burger bun.
const beefDishes = unified.filter(r => r.ingredients.includes('BurritoMeatSO'));
assert.equal(beefDishes.length, 52);
assert(!unified.some(r => r.ingredients.includes('MeatSO')));
const beefMenu = ['MeatBurger','DoubleMeatBurger','Web_Unified_Burrito_Meat_SO',
  'Web_Unified_DLC08_MD_burger_drink01','Pasta_MeatSteak'];
for (const id of beefMenu) eq(fill(id).get('FryPan').ings, ['BurritoMeatSO'], id);
const mixedBeef = fill(...beefMenu, 'Web_Burrito_Meat_Chicken');
eq(mixedBeef.get('FryPan').ings, ['BurritoMeatSO','BurritoChickenSO']);
eq(mixedBeef.get('FryPan').intermediates, []);
// Apply the result to a previously saved pan, not just a new ingredient list.
S.items = [{prefabAssetPath:'FryPan',stubKind:'CookingUtensil',
  cookingUtensil:{allowedIngredientGuids:[ingredients.get('MeatSO')]}}];
assert.equal(manager.applyUtensilIngredientFill(mixedBeef, ingredients, recipeGuids), 1);
eq(S.items[0].cookingUtensil.allowedIngredientGuids,
  [ingredients.get('BurritoMeatSO'), ingredients.get('BurritoChickenSO')]);
const meatDumpling = fill('Web_Unified_Steamed_Meat_SO');
eq(meatDumpling.get('MixerBowl').ings, ['FlourSO','BurritoMeatSO']);
eq(meatDumpling.get('Steamer').intermediates, ['Web_UnifiedPrep_MixedFlourMeat']);
eq(meatDumpling.get('Steamer').ings, []);
// The original meat dumpling uses a different dough and remains selectable.
assert(!unified.some(r => ['DLC08_MD_burger_drink01','Steamed_Meat_SO'].includes(r.id)));
const cookedBeef = id => byId.get(id).compositionIds.filter(child => {
  const prep = byId.get(child);
  return prep?.cookingStep === 'FryingPan' && prep.ingredients.includes('BurritoMeatSO');
});
const [burgerLayer] = cookedBeef('MeatBurger');
assert(burgerLayer);
eq(cookedBeef('DoubleMeatBurger'), [burgerLayer, burgerLayer]);
for (const id of [...beefMenu, 'Web_Burrito_Meat_Chicken']) {
  const [part] = cookedBeef(id);
  assert(part, id + ': missing cooked chunks');
  const prep = byId.get(part);
  eq(prep.ingredients, ['BurritoMeatSO']);
  assert(read(new URL(prep.assetPath, root)).includes('guid: ' + ingredients.get('BurritoMeatSO')));
}
const bunTemplate = read(new URL('Assets/commonW2/custom_recipes/burger/assembly/OptionalBurger.asset', root));
assert.equal(bunTemplate.split(byId.get(burgerLayer).guid).length - 1, 2, 'bun must allow double beef');
for (const kind of ['Onion','Mushroom','Egg']) {
  const id = 'Meat' + kind + 'Burger';
  const pans = fill(id);
  eq(pans.get('MixerBowl').ings, byId.get('MixedMeat' + kind).ingredients);
  eq(pans.get('FryPan').intermediates, ['MixedMeat' + kind]);
  eq(pans.get('FryPan').ings, []);
  const extra = rk.computeIntermediatesForUtensils([byId.get(id)]).get('FryPan') ?? [];
  assert(!extra.includes('BurritoMeatSO') && !extra.includes('MeatSO'), id + ' supplemental fill adds raw meat');
}
for (const id of ['MixedUltimateBurger','BreakfastUltimateBurger']) {
  const pans = fill(id);
  eq(pans.get('FrierBasket').intermediates, ['MixedFish','MixedShrimp','MixedPotato','MixedCorn']);
  eq(pans.get('FrierBasket').ings, []);
  assert(pans.get('FryPan').intermediates.includes('MixedOnion'));
  assert(pans.get('FryPan').ings.includes('BurritoMeatSO'));
  assert(!pans.get('FryPan').ings.includes('MeatSO'));
}
// The native compositepasta lookup only knows PastaTomato. Verify the actual bundle47
// models for all four states, not just that the pan accepts dlc11_tomato.
const tomatoDish = 'Web_Unified_Pasta_TomatoOnly_SO';
const tomatoPrep = 'Web_UnifiedPrep_PanFriedTomatoes';
const tomatoRawGuid = ingredients.get('dlc11_tomato');
const tomatoCookedGuid = recipeGuids.get(tomatoPrep);
function originalModel(folder, name) {
  const wrapper = new URL('Assets/common03/food/Recipes_Patch/model_so/story/food_model_' + name + '.asset', root);
  const yaml = read(wrapper);
  assert(yaml.includes('bundleName: bundle47') && yaml.includes('Assets/prefabs/' + folder + '/' + name + '.prefab'), name);
  return read(new URL(wrapper.href + '.meta')).match(/guid: (\w+)/)[1];
}
for (const [id, folder, model] of [[tomatoPrep, 'plated', 'plated_tomato_02'], [tomatoDish, 'meals', 'recipe_tomato_pasta_01']]) {
  const asset = read(new URL(byId.get(id).assetPath, root));
  assert.equal(asset.match(/modelSO: .*guid: (\w+)/)[1], originalModel(folder, model), id);
}
const rawModel = originalModel('plated', 'plated_tomato_01');
const cookedModel = originalModel('ingredients', 'prep_tomato_02');
const pastaPan = {prefabAssetPath:'FryPan', stubKind:'CookingUtensil', cookingUtensil:{
  allowedIngredientGuids:[tomatoRawGuid, ingredients.get('BurritoMeatSO')], modelGuids:['', 'manual-beef']}};
S.items = [pastaPan];
function fillPastaPan(...ids) {
  const menu = ids.map(id => byId.get(id));
  manager.applyUtensilIngredientFill(fill(...ids), ingredients, recipeGuids);
  manager.applyPastaPanModels(menu, recipeGuids);
  assert.equal(manager.applyPastaPanModels(menu, recipeGuids), 0, 'repeated pasta model binding');
  const cu = pastaPan.cookingUtensil;
  assert.equal(cu.allowedIngredientGuids.length, new Set(cu.allowedIngredientGuids).size);
  assert.equal(cu.capacity, 1);
  return new Map(cu.allowedIngredientGuids.map((guid, i) => [guid, cu.modelGuids?.[i] || cu.modelSoGuids?.[i]]));
}
const mixedPan = fillPastaPan('MeatBurger', 'Web_Seafood_Pasta', tomatoDish);
assert.equal(mixedPan.get(ingredients.get('BurritoMeatSO')), 'manual-beef');
assert(mixedPan.get(recipeGuids.get('Web_Seafood_Pasta_FishNode')));
assert(mixedPan.get(recipeGuids.get('Web_Seafood_Pasta_PrawnNode')));
assert.equal(mixedPan.get(tomatoRawGuid), rawModel);
assert.equal(mixedPan.get(tomatoCookedGuid), cookedModel);
const tomatoPan = fillPastaPan(tomatoDish);
eq(tomatoPan.keys(), [tomatoRawGuid, tomatoCookedGuid]);
assert.equal(tomatoPan.get(tomatoRawGuid), rawModel);
assert.equal(tomatoPan.get(tomatoCookedGuid), cookedModel);
const nativePan = fillPastaPan('Pasta_TomatoOnly_SO');
eq(nativePan.keys(), [ingredients.get('PastaTomatoSO')]);
assert(!nativePan.get(ingredients.get('PastaTomatoSO')), 'native tomato must use the original lookup');
const assembly = read(new URL('Web_UnifiedHotdogAssembly.asset', support));
const guids = yaml => [...yaml.matchAll(/guid: (\w+)/g)].map(m => m[1]);
const allowed = guids(assembly.split('  optionalSOs:')[1].split('  cookingStepSO:')[0]);
assert.equal(new Set(allowed).size, 7);
const dogs = unified.filter(x => x.id.startsWith('Web_Unified_DLC08_Hotdog_'));
assert.equal(dogs.length, 6);
for (const dog of dogs) {
  const parts = guids(read(new URL(dog.assetPath, root)).split('  compositionSOs:')[1].split('  optionalSOs:')[0]);
  assert(assembly.split('  bunSO:')[1].split('\n')[0].includes(parts[0]), dog.id);
  for (const guid of parts.slice(1)) assert(allowed.includes(guid), dog.id + ' rejects ' + guid);
  eq(fill(dog.id).get('Pot').ings, ['frankfurter']);
  if (dog.id.includes('Onions')) eq(fill(dog.id).get('FryPan').ings, ['dlc11_onion_salad']);
}
// Cooked rice is matched by ingredient + cooking step, not the prep UID.
// The original tortilla rejects BoiledSushiRice even when it appears in an order.
const wrap = read(new URL('Web_UnifiedBurritoAssembly.asset', support));
const slots = guids(wrap.split('  optionalSOs:')[1].split('  cookingStepSO:')[0]);
const models = guids(wrap.split('  ingredientModelSOs:')[1]);
const assetGuid = url => guids(read(new URL(url.href + '.meta')))[0];
const nativeRice = new URL('Web_UnifiedBurritoNativeRice.asset', support);
assert.equal(guids(read(nativeRice))[0], assetGuid(new URL('Assets/Scripts/LevelEditorStub/PseudoPrefabSORecipe.cs', root)));
assert.match(read(nativeRice), /cookedingredients\/BoiledRice\.asset/);
assert.match(wrap, /ingredientContainerCapacity: 3\b/);
assert(wrap.split('  bunSO:')[1].split('\n')[0].includes(ingredients.get('TortillaSO')));
assert.equal(new Set(slots).size, 5);
assert.equal(models.length, slots.length);
for (const [prep, model] of [
  ['Web_UnifiedPrep_BoiledRice', 'rice'], [null, 'rice'], ['Web_UnifiedPrep_FriedBurritoMeat', 'meat'],
  ['Web_UnifiedPrep_FriedChicken', 'chicken'], ['Web_UnifiedPrep_FriedMushrooms', 'mushroom'],
]) {
  const key = prep ? byId.get(prep).guid : assetGuid(nativeRice);
  const modelPath = 'Assets/common03/food/Recipes_Patch/model_so/story/food_model_plated_burrito_' + model + '_01.asset';
  assert.equal(models[slots.indexOf(key)], assetGuid(new URL(modelPath, root)), prep ?? 'native rice');
}
const wraps = unified.filter(r => r.ingredients.includes('TortillaSO'));
assert.equal(wraps.length, 5);
for (const dish of wraps) {
  eq(fill(dish.id).get('Pot').ings, ['SushiRiceSO'], dish.id);
  const rice = byId.get(dish.compositionIds[1]);
  assert.equal(rice.cookingStep, 'Pot', dish.id);
  eq(rice.ingredients, ['SushiRiceSO'], dish.id);
  assert.match(read(new URL(rice.assetPath, root)), /cookingProgress: 1\b/);
}
for (const kind of ['Meat','Mushroom','Chicken']) {
  const original = 'Burrito_' + kind + '_SO';
  eq(fill(original).get('Pot').ings, ['RiceSO'], original);
  eq(fill(original, 'Web_Unified_' + original).get('Pot').ings, ['RiceSO','SushiRiceSO'], original);
}
// Pizza uses the uncooked model lookup as the actual dough acceptance table.
// Appending ingredient IDs without matching model slots used to silently reject them.
const pizzas = unified.filter(r => r.type === 'pizza');
assert.equal(pizzas.length, 5);
const pizzaFields = (yaml, key) => yaml.split('  ' + key + ':\n')[1].split(/\n  \w/)[0]
  .trimEnd().split('\n').map(line => guids(line)[0] ?? null);
const pizzaRef = (yaml, key) => guids(yaml.split('  ' + key + ': ')[1].split('\n')[0])[0];
const pizzaBase = new URL('Assets/common01/food/CustomRecipes/Pizza/', root);
const oliveModel = assetGuid(new URL('Assets/common03/food/Recipes_Patch/model_so/dlc05/food_model_DLC05_Plated_Olive.asset', root));
for (const state of ['Uncooked', 'Cooked']) {
  const pizza = read(new URL('Web_UnifiedPizza' + state + '.asset', support));
  const stock = read(new URL('Pizza_Optional_' + state + '_SO.asset', pizzaBase));
  const keys = pizzaFields(pizza, 'optionalSOs');
  const stockKeys = pizzaFields(stock, 'optionalSOs');
  const extraKeys = ['dlc11_tomato','BurritoChickenSO','Olive'].map(id => ingredients.get(id));
  eq(keys, [...stockKeys, ...extraKeys], state + ' pizza ingredient set');
  assert.equal(pizzaRef(pizza, 'doughSO'), ingredients.get('DLC05_Dough'));
  assert.equal(pizza.match(/^  cooked: (\d)/m)[1], state === 'Cooked' ? '1' : '0');
  const capacity = Number(pizza.match(/^  ingredientContainerCapacity: (\d+)/m)[1]);
  for (const phase of ['raw', 'cooked']) {
    const visual = yaml => {
      const field = phase + 'PizzaIngredientPrefab';
      const objects = pizzaFields(yaml, field + 's');
      return pizzaFields(yaml, field + 'SOs').map((so, i) => objects[i] || so);
    };
    const native = visual(stock);
    const actual = visual(pizza);
    const expected = [...native, native[stockKeys.indexOf(ingredients.get('TomatoSO'))],
      native[stockKeys.indexOf(ingredients.get('ChickenSO'))], oliveModel];
    const byIngredient = new Map([...stockKeys, ...extraKeys].map((key, i) => [key, expected[i]]));
    assert.deepEqual(actual, keys.map(key => byIngredient.get(key)), phase + ' ' + state);
    for (const dish of pizzas) {
      const asset = read(new URL(dish.assetPath, root));
      assert.equal(pizzaRef(asset, 'modelSO'), pizzaRef(pizza, 'modelSO'), dish.id + ' plating override');
      const [dough, ...toppings] = pizzaFields(asset, 'compositionSOs');
      assert.equal(dough, pizzaRef(pizza, 'doughSO'));
      assert.ok(toppings.length <= capacity && toppings.every(key => actual[keys.indexOf(key)]), dish.id + ' ' + phase);
    }
  }
}
assert.equal(JSON.stringify(catalog), snapshot, 'fill must not mutate menu or ingredients');
// A valid SO can still render an empty plate if the native composite only knows the old ingredients.
const plateModels = {
  "Web_Unified_Cake_StrawberryPancake": "StrawberryPancake.prefab",
  "Web_Unified_Kebob_ChickenTomato": "ChickenTomatoKebab.prefab",
  "Web_Unified_Kebob_ChickenMeatTomato": "ChickenMeatTomatoKebab.prefab",
  "Web_Unified_Kebob_MushroomPineappleTomato": "MushroomPineappleTomatoKebab.prefab",
  "Web_Unified_Kebob_MeatMushroomPineapple": "MeatPineappleMushroomKebab.prefab",
  "Web_Unified_DLC03_Cocoa_hotchocolatemallow": "recipe_hotchoc_mallows_01.prefab",
  "Web_Unified_DLC03_Cocoa_hotchocolatecream": "recipe_hotchoc_cream_01.prefab",
  "Web_Unified_DLC03_Cocoa_hotchocolatemallowcream": "recipe_hotchoc_cream_mallows_01.prefab",
  "Web_Unified_DLC03_Cake_christmaspuddingwithorange": "recipe_ChristmasPudding_01.prefab",
  "Web_Unified_Fry_Chicken_SO": "recipe_chicken_nuggets_01.prefab",
  "Web_Unified_Sushi_Cucumber_SO": "m_recipe_sushi_03.prefab",
  "Web_Unified_Sushi_All_SO": "m_recipe_sushi_04.prefab",
  "Web_Unified_Sushi_PlainPrawn_SO": "prawn_sliced_diced_01.prefab",
  "Web_UnifiedPrep_FriedChickenNuggets": "recipe_chicken_nuggets_01.prefab",
  "Web_Unified_Fry_All_SO": "m_recipe_chicken_chips_01.fbx"
};
for (const [id, prefab] of Object.entries(plateModels)) {
  const recipe = read(new URL(byId.get(id).assetPath, root));
  const family = id.includes('Kebob') || id.includes('Pancake') ? 'dlc02' : id.includes('DLC03') ? 'dlc03' : 'story';
  const wrapper = new URL(id === 'Web_Unified_Fry_All_SO'
    ? 'Assets/commonW6/custom_recipes/_refs/Unified_m_recipe_chicken_chips_01.asset'
    : 'Assets/common03/food/Recipes_Patch/model_so/' + family + '/food_model_' + prefab.replace('.prefab', '.asset'), root);
  assert.equal(pizzaRef(recipe, 'modelSO'), read(new URL(wrapper.href + '.meta')).match(/guid: (\w+)/)[1], id);
  assert(read(wrapper).trimEnd().endsWith('/' + prefab), id);
}
const strawberry = 'Web_Unified_Cake_StrawberryPancake';
const batter = 'Web_UnifiedPrep_MixedFlourEggStrawberry';
const pancakePan = fillPastaPan(strawberry, tomatoDish);
assert.equal(pancakePan.get(recipeGuids.get(batter)), read(new URL('Assets/common03/food/Recipes_Patch/model_so/dlc02/food_model_prep_strawberry_pancake_01.asset.meta', root)).match(/guid: (\w+)/)[1]);
assert.equal(pancakePan.get(recipeGuids.get(strawberry)), pizzaRef(read(new URL(byId.get(strawberry).assetPath, root)), 'modelSO'));
assert.equal(pancakePan.get(tomatoCookedGuid), cookedModel);
const plainTomatoPan = fillPastaPan(tomatoDish);
assert(!plainTomatoPan.has(recipeGuids.get(strawberry)) && !plainTomatoPan.has(recipeGuids.get(batter)));
// LevelConfigSetup assigns the customised bun by wrapper identity, not by the bundle path.
for (const dish of unified.filter(r => r.assetPath?.startsWith('Assets/commonW2/custom_recipes/burger/') && !r.intermediate)) {
  const recipe = read(new URL(dish.assetPath, root));
  assert.equal(pizzaRef(recipe, 'modelSO'), pizzaRef(bunTemplate, 'modelSO'), dish.id + ' burger layers');
}
const smoresTable = read(new URL('Assets/commonW6/recipe_support/Web_UnifiedSmoresAssembly.asset', root));
const smores = unified.filter(r => r.id.startsWith('Web_Unified_Smores_'));
assert.equal(smores.length, 4);
const smoreParts = pizzaFields(smoresTable, 'optionalSOs');
const smoreModels = pizzaFields(smoresTable, 'ingredientModelSOs');
assert.equal(new Set(smoreModels.filter(Boolean)).size, 4);
for (const dish of smores) {
  const asset = read(new URL(dish.assetPath, root));
  assert.equal(pizzaRef(asset, 'modelSO'), pizzaRef(smoresTable, 'modelSO'), dish.id);
  const [base, ...layers] = pizzaFields(asset, 'compositionSOs');
  assert.equal(base, pizzaRef(smoresTable, 'bunSO'));
  for (const guid of layers) assert(smoreModels[smoreParts.indexOf(guid)], dish.id + ' missing filling');
}

// The native tray distinguishes the two-item main from the two side/drink slots.
// Check the real menu compositions against the assets admitted by those slots.
const dealAssets = {
  "DLC08_ChoppedBun": "Assets/common03/food/Ingredients/dlc08/DLC08_ChoppedBun.asset",
  "Web_UnifiedPrep_FriedMeat": "Assets/commonW6/custom_recipes/mealdeal/Web_UnifiedPrep_FriedMeat.asset",
  "Web_UnifiedPrep_DLC08_FriedChips": "Assets/commonW6/custom_recipes/mealdeal/Web_UnifiedPrep_DLC08_FriedChips.asset",
  "DLC08_Drink02": "Assets/common03/food/Ingredients/dlc08/DLC08_Drink02.asset",
  "Web_UnifiedPrep_FriedCheese_Sticks": "Assets/commonW6/custom_recipes/mealdeal/Web_UnifiedPrep_FriedCheese_Sticks.asset",
  "DLC08_Drink01": "Assets/common03/food/Ingredients/dlc08/DLC08_Drink01.asset",
  "Web_Unified_onionrings": "Assets/commonW6/custom_recipes/fry/Web_Unified_onionrings.asset",
  "DLC08_Drink03": "Assets/common03/food/Ingredients/dlc08/DLC08_Drink03.asset",
  "Web_UnifiedPrep_FriedChickenBurger": "Assets/commonW6/custom_recipes/mealdeal/Web_UnifiedPrep_FriedChickenBurger.asset"
};
const dealPart = new Map(Object.entries(dealAssets).map(([id,path]) => [assetGuid(new URL(path,root)),id]));
const deals = unified.filter(r => r.id.startsWith('Web_Unified_DLC08_MD_'));
assert.equal(deals.length,16);
for (const dish of deals) {
  const parts = pizzaFields(read(new URL(dish.assetPath,root)), 'compositionSOs').map(g => dealPart.get(g));
  assert(parts.every(Boolean), dish.id + ' unknown tray part');
  assert.equal(parts[0], 'DLC08_ChoppedBun', dish.id);
  assert.equal(parts[1], dish.id.includes('_MD_c_burger_') ? 'Web_UnifiedPrep_FriedChickenBurger' : 'Web_UnifiedPrep_FriedMeat', dish.id);
  const sideIds = {fries:'Web_UnifiedPrep_DLC08_FriedChips', cheesesticks:'Web_UnifiedPrep_FriedCheese_Sticks', onionrings:'Web_Unified_onionrings',
    drink01:'DLC08_Drink01',drink02:'DLC08_Drink02',drink03:'DLC08_Drink03'};
  assert.deepEqual(parts.slice(2).sort(),dish.id.split('_burger_')[1].split('_').map(k=>sideIds[k]).sort(),dish.id);
}
const sushiFolder = new URL('Assets/commonW5/custom_recipes/sushi/',root);
const sushiOptional = read(new URL('Web_Sushi_OptionalCombo.asset',sushiFolder));
const sushiAllowed = pizzaFields(sushiOptional,'optionalSOs');
assert.equal(sushiAllowed.length,5);
for (const id of ['Web_Sushi_SashimiCombo','Web_Sushi_GrandSlam','Web_Sushi_Prawn','Web_Sushi_Prawn_Cucumber']) {
  const parts = pizzaFields(read(new URL(id+'.asset',sushiFolder)),'compositionSOs');
  for (const part of parts) assert(sushiAllowed.includes(part),id+' cannot reach sushi lookup: '+part);
  if (id === 'Web_Sushi_SashimiCombo') assert.deepEqual([...parts].sort(),sushiAllowed.slice(3).sort(),id);
}

console.log('PASS: ' + unified.length + ' dishes, 52 beef dishes, shared burger/burrito pan, tomato pasta models, mixed steamer GUIDs, batters, nested burger fillings and ' + dogs.length + ' hotdog assemblies, ' + wraps.length + ' burritos, ' + pizzas.length + ' pizzas, strawberry pancake, burger layers, smores, sushi and 16 meal deals');
