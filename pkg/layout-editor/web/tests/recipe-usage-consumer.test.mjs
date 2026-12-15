import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../node_modules/typescript/lib/typescript.js";

const read = file => fs.readFileSync(new URL(file, import.meta.url), "utf8");
const compile = source => ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText;
function load(source, require) {
  const context = { exports: {}, require };
  vm.runInNewContext(compile(source), context);
  return context.exports;
}
const groups = load(read("../src/recipeGroups.ts"));
const labels = load(read("../src/ingredientLabels.ts"));
const source = read("../src/editor/recipeKnowledge.ts");
const plain = value => JSON.parse(JSON.stringify(value));
const dish = (guid, id, ingredients) => ({ guid, id, ingredients, group: "levelset" });

function consumer({ usage, catalog = [], intermediates = [], usageError, catalogError }) {
  const calls = { usage: [], catalog: [], raw: 0 };
  const S = { scenePath: "Assets/LevelSets/fixture/scenes/s_fixture.unity", currentLevelSet: "fixture",
    intermediatesCache: intermediates };
  const exports = load(source, name => {
    if (name === "./state") return { S };
    if (name === "./itemVariants") return { VARIANT_TO_BASE: {} };
    if (name === "../recipeGroups") return groups;
    if (name === "../ingredientLabels") return labels;
    if (name === "../autoScoreKnowledge") return { CHOP_INGREDIENT_PATTERN: /chopped/i, CHOP_WHOLE_IDS: new Set() };
    if (name === "../api") return {
      fetchRecipeCatalog: async set => { calls.catalog.push(set); if (catalogError) throw catalogError; return catalog; },
      fetchLevelRecipes: async () => { calls.raw++; throw new Error("Dormant ordinary recipes must not be fetched by a usage consumer"); },
    };
    if (name === "../levelRecipeUsage") return {
      fetchLevelRecipeUsage: async scene => { calls.usage.push(scene); if (usageError) throw usageError; return usage; },
    };
    throw new Error(`Unexpected recipeKnowledge import: ${name}`);
  });
  return { exports, calls, S };
}

async function both(fixture) {
  const crate = plain(await fixture.exports.levelRequiredCrateIngredientIds());
  const spawner = plain(await fixture.exports.levelRequiredSpawnerIngredientIds());
  assert.deepEqual(fixture.calls.usage, [fixture.S.scenePath, fixture.S.scenePath], "both consumers read the shared mode-aware source");
  assert.deepEqual(fixture.calls.catalog, ["fixture", "fixture"]);
  assert.equal(fixture.calls.raw, 0, "consumers never separately fetch dormant ordinary recipes");
  return { crate, spawner };
}

test("saved recipe consumers import the usage reader and no ordinary recipe reader", () => {
  assert.match(source, /import\s+\{\s*fetchLevelRecipeUsage\s*\}\s+from\s+["']\.\.\/levelRecipeUsage["']/);
  assert.doesNotMatch(source, /\bfetchLevelRecipes\b/);
});

test("Horde crate and spawner fill consume the all-player wave union without dormant dishes", async () => {
  const fixture = consumer({
    usage: { levelInfoAssetPath: "fixture.asset", gameMode: "Horde", recipeGuids: ["wave-1p", "wave-4p", "wave-1p", "unknown"] },
    catalog: [dish("wave-1p", "HordeFirst", ["TomatoSO"]), dish("wave-4p", "HordeLast", ["CarrotSO"]),
      dish("dormant", "DormantCampaignDish", ["OnionSO"])],
  });
  assert.deepEqual(await both(fixture), { crate: ["TomatoSO", "CarrotSO"], spawner: ["TomatoSO", "CarrotSO"] });
});

test("Dynamic consumers use the phase union instead of ordinary menu IDs", async () => {
  const fixture = consumer({
    usage: { levelInfoAssetPath: "fixture.asset", gameMode: "Dynamic", recipeGuids: ["phase-2"] },
    catalog: [dish("phase-2", "ActivePhase", ["CarrotSO"]), dish("dormant", "DormantCampaignDish", ["OnionSO"])],
  });
  assert.deepEqual(await both(fixture), { crate: ["CarrotSO"], spawner: ["CarrotSO"] });
});

test("Campaign historical recipe-ID fallback remains alongside native scripted dishes", async () => {
  const fixture = consumer({
    usage: { levelInfoAssetPath: "fixture.asset", gameMode: "Campaign", recipeGuids: ["legacy-copy-guid", "scripted", "scripted"], recipeIds: ["CopiedDish"] },
    catalog: [dish("current-guid", "CopiedDish", ["TomatoSO"]), dish("scripted", "ScriptedDish", ["CarrotSO"])],
  });
  assert.deepEqual(await both(fixture), { crate: ["CarrotSO", "TomatoSO"], spawner: ["CarrotSO", "TomatoSO"] });
});

test("unknown catalog GUIDs remain skipped rather than selecting unrelated recipes", async () => {
  const fixture = consumer({
    usage: { levelInfoAssetPath: "fixture.asset", gameMode: "Horde", recipeGuids: ["unknown"] },
    catalog: [dish("unrelated", "UnselectedDish", ["OnionSO"])],
  });
  assert.deepEqual(await both(fixture), { crate: [], spawner: [] });
});

test("mode read failure preserves the safe empty result without ordinary-menu fallback", async () => {
  const fixture = consumer({ usageError: new Error("模式菜谱读取失败"), catalog: [dish("unrelated", "UnselectedDish", ["OnionSO"])] });
  assert.deepEqual(await both(fixture), { crate: [], spawner: [] });
});

test("catalog read failure preserves unknown-recipe behavior", async () => {
  const fixture = consumer({ usage: { gameMode: "Horde", recipeGuids: ["active"] }, catalogError: new Error("catalog unavailable") });
  assert.deepEqual(await both(fixture), { crate: [], spawner: [] });
});

test("mode-aware selection retains intermediate expansion and machine-output exclusions", async () => {
  const fixture = consumer({
    usage: { levelInfoAssetPath: "fixture.asset", gameMode: "Horde", recipeGuids: ["active"] },
    catalog: [dish("active", "ActiveDish", ["FixtureIntermediate", "DLC08_Ketchup"])],
    intermediates: [dish("intermediate", "FixtureIntermediate", ["TomatoSO", "DLC08_Ketchup"])],
  });
  assert.deepEqual(await both(fixture), { crate: ["TomatoSO"], spawner: ["TomatoSO"] });
});

test("shared sushi fish can be steamed while legacy sushi only boils the rice", () => {
  const { exports: api } = consumer({});
  const fish = { type: "steamed", id: "Web_Steamed_Fish", ingredients: ["SushiFishSO"],
    cookingGroups: [{ step: "Steamer", ingredients: ["SushiFishSO"] }] };
  const sushi = { type: "sushi", id: "Sushi_Fish", ingredients: ["SushiRiceSO", "SushiFishSO"],
    cookingGroups: [{ step: "Steamer", ingredients: ["SushiRiceSO", "SushiFishSO"] }] };
  assert.equal(api.computeUtensilIngredientFill([sushi]).has("Steamer"), false);
  const fill = api.computeUtensilIngredientFill([sushi, fish]);
  assert.deepEqual(plain(fill.get("Pot").ings), ["SushiRiceSO"]);
  assert.deepEqual(plain(fill.get("Steamer").ings), ["SushiFishSO"]);
});

test("unified strawberry pancake and mooncake use one strawberry with their own batter", () => {
  const { S, exports: api } = consumer({});
  const { recipes } = JSON.parse(read("../public/recipes/commonw6.json"));
  S.intermediatesCache = api.utensilIntermediateRecipes(recipes);
  const pancake = recipes.find(r => r.id === "Web_Unified_Cake_StrawberryPancake");
  const mooncake = recipes.find(r => r.id === "Web_Unified_DLC13_Moonpie_strawberry");
  for (const dish of [pancake, mooncake]) {
    assert.equal(api.findBatterIntermediateForRecipe(dish)?.id, dish.compositionIds[0]);
  }
  const fill = api.computeUtensilIngredientFill([pancake, mooncake]);
  assert.deepEqual(plain(fill.get("MixerBowl").ings).sort(), ["EggSO", "FlourSO", "SmoothieStrawberry"]);
  assert.deepEqual(plain(fill.get("FryPan").intermediates), pancake.compositionIds);
});
