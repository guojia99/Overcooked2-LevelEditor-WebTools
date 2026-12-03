// Execute the real auto-fill click handler with the real saved-menu reader.
import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../node_modules/typescript/lib/typescript.js";

const source = fs.readFileSync(new URL("../src/editor/ui/utensilManager.ts", import.meta.url), "utf8");
const tree = ts.createSourceFile("utensilManager.ts", source, ts.ScriptTarget.Latest, true);
let click;
function visit(node) {
  if (ts.isCallExpression(node) && node.arguments[0]?.text === "click"
      && node.expression.getText(tree).startsWith('document.getElementById("utm-auto-fill")')) click = node.arguments[1];
  ts.forEachChild(node, visit);
}
visit(tree);
assert(click, "Production auto-fill click handler must be wired");
const usageSource = fs.readFileSync(new URL("../src/levelRecipeUsage.ts", import.meta.url), "utf8");
const plain = value => JSON.parse(JSON.stringify(value));
const info = "Assets/LevelSets/test/data/horde/LevelInfo.asset";
const scene = "Assets/LevelSets/test/scenes/horde.unity";
const catalog = [{ guid: "first", id: "First", ingredients: ["Fish"] }, { guid: "last", id: "Last", ingredients: ["Rice"] }];
const modeFixture = () => ({ assetPath: info, gameMode: "Horde", hordeConfigs: Array.from({ length: 4 }, (_, p) => ({
  waves: [{ recipeGuids: p === 0 ? ["first", "first"] : [] }, { recipeGuids: p === 3 ? ["last"] : [] }],
})) });

function execute(text, bindings) {
  const context = { exports: {}, require: () => bindings, ...bindings };
  vm.runInNewContext(ts.transpileModule(text, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  }).outputText, context);
  return context.exports;
}

function harness(overrides = {}) {
  const mode = modeFixture();
  const raw = { levelInfoAssetPath: info, recipeGuids: [], recipeIds: ["Dormant"] };
  const S = { scenePath: scene, currentLevelSet: "test", ingredientsCache: [{ id: "Fish", guid: "fish" }],
    items: [{ cookingUtensil: { allowedIngredientGuids: ["before"] } }] };
  const requests = [], statuses = [], demands = [];
  let history = 0, fills = 0, draws = 0, hidden = 0;
  const api = {
    fetchLevelRecipes: async path => { requests.push(["raw", path]); return raw; },
    fetchLevelModeConfig: async path => { requests.push(["mode", path]); return mode; },
    fetchLevelDetail: async path => ({ levelInfoAssetPath: path, gameMode: "Campaign", configs: [] }),
    ...overrides.api,
  };
  const reader = execute(usageSource, api).fetchLevelRecipeUsage;
  const bindings = {
    S, fetchRecipeCatalog: async () => catalog, fetchLevelRecipeUsage: reader,
    setStatus: (...args) => statuses.push(args), showBusy() {}, hideBusy() { hidden++; },
    utensilIntermediateRecipes: () => [], utmSharedRecipeFilters: {}, matchesUtensilRecipeFilters: () => true,
    computeUtensilIngredientFill: recipes => {
      demands.push(recipes.map(recipe => recipe.guid));
      return new Map([["FryingPan", { ings: ["Fish"], intermediates: [], capacity: 1 }]]);
    },
    pushHistory() { history++; },
    applyUtensilIngredientFill() { fills++; S.items[0].cookingUtensil.allowedIngredientGuids = ["fish"]; return 1; },
    applyPastaPanModels: () => 0, draw() { draws++; },
    UTENSIL_KIND_BY_ID: {}, UTENSIL_KIND_ZH: {}, captureUtmModalScroll: () => 0,
    showUtensilManagerModal: async () => {},
    ...overrides.bindings,
  };
  const run = execute(`exports.click = ${click.getText(tree)};`, bindings).click;
  return { run, mode, raw, S, requests, statuses, demands,
    counts: () => ({ history, fills, draws, hidden }),
    assertUntouched() {
      assert.deepEqual(S.items[0].cookingUtensil.allowedIngredientGuids, ["before"]);
      assert.deepEqual({ history, fills, draws }, { history: 0, fills: 0, draws: 0 });
    },
  };
}

test("Horde auto-fill reads every saved player/wave even when ordinary menu is empty", async () => {
  const h = harness();
  const before = plain(h.mode);
  await h.run();
  assert.deepEqual(h.requests, [["raw", scene], ["mode", info]]);
  assert.deepEqual(plain(h.demands), [["first", "last"]]);
  assert.deepEqual(plain(h.mode), before, "menu weights and player configuration stay unchanged");
  assert.deepEqual(h.raw.recipeGuids, []);
  assert.deepEqual(h.counts(), { history: 1, fills: 1, draws: 1, hidden: 1 });
  assert.match(h.statuses.at(-1)[0], /敌群全部 1P–4P 波次.*2 道菜谱.*写回后生效/);
});

test("dormant ordinary recipes never contaminate Horde demand", async () => {
  const h = harness(); h.raw.recipeGuids = ["missing-dormant"];
  await h.run();
  assert.deepEqual(plain(h.demands), [["first", "last"]]);
  assert.equal(h.counts().fills, 1);
});

test("Dynamic auto-fill includes the last phase and uses its own menu source", async () => {
  const h = harness(); h.mode.gameMode = "Dynamic";
  h.mode.phases = [{ recipeGuids: ["first"] }, { recipeGuids: ["last", "first"] }];
  await h.run();
  assert.deepEqual(plain(h.demands), [["first", "last"]]);
  assert.match(h.statuses.at(-1)[0], /动态模式全部阶段/);
});

test("an empty Horde graph directs the user to saved Horde menus", async () => {
  const h = harness();
  h.mode.hordeConfigs.forEach(player => player.waves.forEach(wave => wave.recipeGuids = []));
  await h.run();
  assert.match(h.statuses.at(-1)[0], /Horde 编辑器.*统一菜谱.*保存/);
  h.assertUntouched(); assert.equal(h.counts().hidden, 1);
});

test("mode read failure does not fall back to dormant recipes or overwrite utensils", async () => {
  const h = harness({ api: { fetchLevelModeConfig: async () => { throw new Error("fixture offline"); } } });
  h.raw.recipeGuids = ["first"];
  await h.run();
  assert.match(h.statuses.at(-1)[0], /读取关卡菜谱失败.*读取模式菜谱失败.*offline/);
  h.assertUntouched(); assert.equal(h.counts().hidden, 1);
});

test("a catalog gap is reported without applying a partial ingredient whitelist", async () => {
  const h = harness(); h.mode.hordeConfigs[3].waves[1].recipeGuids.push("not-in-catalog");
  await h.run();
  assert.match(h.statuses.at(-1)[0], /1 道菜谱未在目录中找到.*未修改锅具/);
  h.assertUntouched(); assert.deepEqual(h.demands, []);
});

test("recipe filters operate on the effective native menu", async () => {
  const h = harness({ bindings: { matchesUtensilRecipeFilters: recipe => recipe.guid === "last" } });
  await h.run();
  assert.deepEqual(plain(h.demands), [["last"]]);
  assert.equal(h.counts().fills, 1);
});

test("scene changes during a menu request cannot mutate the newly selected scene", async () => {
  let release;
  const waiting = new Promise(resolve => { release = resolve; });
  const mode = modeFixture();
  const h = harness({ api: { fetchLevelModeConfig: async () => { await waiting; return mode; } } });
  const pending = h.run();
  h.S.scenePath = "another-scene";
  release(); await pending;
  assert.match(h.statuses.at(-1)[0], /关卡已切换/);
  h.assertUntouched(); assert.equal(h.counts().hidden, 1);
});
