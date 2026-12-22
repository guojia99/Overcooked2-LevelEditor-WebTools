import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { recipeUtensilUsage } from './lib/recipe-utensils.mjs';

const read = file => JSON.parse(readFileSync(new URL(`../web/public/${file}`, import.meta.url)));
const recipes = Object.values(read('recipes.json').groupFiles).flatMap(file => read(file).recipes);
const guid = id => recipes.find(r => r.id === id).guid;
const counts = rows => Object.fromEntries(rows.map(r => [r.id, r.count]));

test('breakfast, burger, fried rice and meal deal use distinct cookware, once per dish', () => {
  const selected = ['Breakfast_Bacon_Egg', 'BreakfastUltimateBurger', 'Web_FriedRice_Egg',
    'DLC08_MD_burger_fries', 'BreakfastUltimateBurger'].map(guid);
  const usage = recipeUtensilUsage({ recipes, selected });
  assert.equal(usage.total, 4);
  assert.deepEqual(counts(usage.tableware), { CleanPlateStack: 3, dlc08_cleantraystack: 1 });
  assert.deepEqual(counts(usage.cookware), { GriddlePan: 2, FryPan: 3, Pot: 2, FrierBasket: 2, MixerBowl: 1 });
  assert.deepEqual(usage.cookware.find(r => r.id === 'GriddlePan').recipes.map(r => r.id),
    ['Breakfast_Bacon_Egg', 'BreakfastUltimateBurger']);
  assert.equal(counts(usage.stations).Cooker, 3);
  assert.equal(counts(usage.stations).Oven, undefined);
  assert.deepEqual(usage.warnings, []);
});

test('serving containers distinguish trays, fruit plates, glass, mugs and tea cups', () => {
  const selected = ['DLC04_FruitPlatter_orangepeach', 'DLC08_MD_burger_fries', 'Salad_Tomato_SO',
    'Smoothie_Strawberry', 'DLC03_Cocoa_hotchocolatecream', 'Web_MilkTea_Tea'].map(guid);
  assert.deepEqual(counts(recipeUtensilUsage({ recipes, selected }).tableware), {
    dlc08_cleantraystack: 1, CleanPlateStack: 2, CleanGlassStack: 1, cleanmugstack: 1, web_teacup_stack_clean: 1,
  });
});

test('mixed drinks need a blender cup, not a batter bowl or an oven', () => {
  const selected = ['Web_IceCream_Pineapple', 'Web_Smoothie_Mix_Sunrise', 'Web_MilkSlush_Pineapple'].map(guid);
  const usage = recipeUtensilUsage({ recipes, selected });
  assert.deepEqual(counts(usage.cookware), { BlenderCup: 3 });
  assert.deepEqual(counts(usage.stations), { Blender: 3 });
  const olderCatalog = [
    { id: 'pancake', guid: 'p', ingredients: ['batter'], cookingStep: 'FryingPan' },
    { id: 'batter', guid: 'b', intermediate: true, mixing: true },
  ];
  const batter = recipeUtensilUsage({ recipes: olderCatalog, selected: ['p'] });
  assert.deepEqual(counts(batter.cookware), { FryPan: 1, MixerBowl: 1 });
  assert.deepEqual(counts(batter.stations), { Cooker: 1, Mixer: 1 });
});

test('group markers, ingredient steps, nested recipes, aliases and cycles count only the selected dish', () => {
  const entries = [
    { id: 'main', guid: 'a', platingStep: 'Glass', compositionIds: ['sub', 'sub'], cookingGroups: [
      { step: 'MixingBowl', extraSteps: [{ step: 'FryingPan' }], ingredientSteps: [{ ingredient: 'rice', steps: ['Pot'] }] },
      { step: '', utensils: ['FryPan'], ingredientSteps: { meat: ['GriddlePan'] } },
    ] },
    { id: 'sub', guid: 'b', cookingStep: 'Steamer', compositionIds: ['main'] },
    { id: 'main', guid: 'copy', platingStep: 'Plate' },
  ];
  const usage = recipeUtensilUsage({ recipes: entries, selected: ['A', 'a', 'copy'] });
  assert.equal(usage.total, 1);
  assert.deepEqual(counts(usage.tableware), { CleanGlassStack: 1 });
  assert.deepEqual(counts(usage.cookware), { MixerBowl: 1, FryPan: 1, Pot: 1, GriddlePan: 1, Steamer: 1 });
  assert.deepEqual(recipeUtensilUsage({ recipes: entries, selected: [] }),
    { total: 0, tableware: [], cookware: [], stations: [], warnings: [] });
});

test('draft, scripted orders and native-only menus stay separate and never change the authored list', () => {
  const level = { gameMode: 'Campaign', recipeGuids: ['old', 'missing'], recipeIds: ['Salad_Tomato_SO'],
    nativeRecipeGuids: [guid('Breakfast_Bacon_Egg'), guid('Breakfast_Bacon_Egg')] };
  const before = structuredClone(level);
  const selected = [guid('Cake_Plain_SO')];
  const saved = recipeUtensilUsage({ recipes, level, wholeLevel: true });
  assert.equal(saved.total, 2);
  assert.deepEqual(saved.warnings, ['找不到菜谱：missing']);
  assert.equal(recipeUtensilUsage({ recipes, selected, level }).total, 1);
  const draft = recipeUtensilUsage({ recipes, level, selected, wholeLevel: true });
  assert.equal(draft.total, 2);
  assert.equal(counts(draft.cookware).FryPan, 1);
  for (const gameMode of ['Dynamic', 'Horde']) {
    const usage = recipeUtensilUsage({ recipes, level: { ...level, gameMode }, selected, wholeLevel: true });
    assert.equal(usage.total, 1);
    assert.deepEqual(counts(usage.cookware), { GriddlePan: 1 });
  }
  assert.deepEqual(level, before);
});
