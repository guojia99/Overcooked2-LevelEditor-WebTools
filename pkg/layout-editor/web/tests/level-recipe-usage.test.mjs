import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../node_modules/typescript/lib/typescript.js";

const code = ts.transpileModule(fs.readFileSync(new URL("../src/levelRecipeUsage.ts", import.meta.url), "utf8"), {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText;
const infoPath = "Assets/LevelSets/fixture/data/level/LevelInfo.asset";
const scenePath = "Assets/LevelSets/fixture/scenes/s_level.unity";
const raw = (guids = ["dormant-raw"], recipeIds = ["dormant-id"]) => ({ levelInfoAssetPath: infoPath,
  levelName: "fixture", recipeGuids: guids, recipeIds });
const mode = (gameMode = "Horde") => ({ assetPath: infoPath, gameMode,
  hordeConfigs: Array.from({ length: 4 }, () => ({ waves: [{ recipeGuids: [] }] })), phases: [] });
const detail = () => ({ levelInfoAssetPath: infoPath, gameMode: "Campaign",
  configs: Array.from({ length: 4 }, () => ({ exists: true, scriptedRecipes: [] })) });
const plain = value => JSON.parse(JSON.stringify(value));
function freeze(value) {
  if (value && typeof value === "object") { Object.values(value).forEach(freeze); Object.freeze(value); }
  return value;
}
function harness({ recipes = raw(), config = mode(), level = detail() } = {}) {
  const calls = [];
  const state = { recipes, config, level };
  const before = plain(state);
  freeze(state);
  const api = Object.fromEntries([["fetchLevelRecipes", "recipes"], ["fetchLevelModeConfig", "config"], ["fetchLevelDetail", "level"]]
    .map(([name, key]) => [name, async assetPath => {
      calls.push({ name, assetPath, method: "GET" });
      if (state[key] instanceof Error) throw state[key];
      return state[key];
    }]));
  const context = { exports: {}, Error, require: name => {
    assert.equal(name, "./api", "reader only imports its existing read-only API dependency");
    return new Proxy(api, { get(target, key) {
      if (key === "__esModule") return false;
      assert(Object.hasOwn(target, key), `reader must not invoke a mutation API: ${String(key)}`);
      return target[key];
    } });
  }, fetch: () => { throw new Error("reader must use existing read-only API helpers, never direct writes"); } };
  vm.runInNewContext(code, context);
  return { calls, async read(assetPath = scenePath) {
    try { return await context.exports.fetchLevelRecipeUsage(assetPath); }
    finally { assert.deepEqual(plain(state), before, "all returned source DTOs stay byte-equivalent"); }
  } };
}

test("Horde reads every player and final wave, deduplicates, and ignores dormant nonempty raw menus and IDs", async () => {
  const config = mode();
  config.hordeConfigs[2].waves[0].recipeGuids = ["three-player-only"];
  config.hordeConfigs[3].waves = [{ recipeGuids: ["four-player-only", "three-player-only"] }, { recipeGuids: ["last-wave", "last-wave"] }];
  const h = harness({ config });
  const usage = await h.read();
  assert.deepEqual(plain(usage), { levelInfoAssetPath: infoPath, gameMode: "Horde",
    recipeGuids: ["three-player-only", "four-player-only", "last-wave"] });
  assert.deepEqual(h.calls, [{ name: "fetchLevelRecipes", assetPath: scenePath, method: "GET" },
    { name: "fetchLevelModeConfig", assetPath: infoPath, method: "GET" }]);
  usage.recipeGuids.push("local-change");
  assert.deepEqual(plain((await h.read()).recipeGuids), ["three-player-only", "four-player-only", "last-wave"]);
});

test("Horde can aggregate more than 256 unique recipes across menus and need not use the 1P opening menu", async () => {
  const config = mode();
  config.hordeConfigs[3].waves = Array.from({ length: 3 }, (_, w) => ({
    recipeGuids: Array.from({ length: 200 }, (_, i) => `recipe-${w * 200 + i}`),
  }));
  const usage = await harness({ recipes: raw([]), config }).read(infoPath);
  assert.equal(usage.recipeGuids.length, 600);
  assert.equal(usage.recipeGuids.at(-1), "recipe-599");
  assert.equal(usage.recipeIds, undefined);
});

test("Dynamic unions every phase while ignoring raw Campaign leftovers and Horde-only content", async () => {
  const config = mode("Dynamic");
  config.phases = [{ recipeGuids: ["phase-a", "shared"] }, { recipeGuids: [] }, { recipeGuids: ["shared", "last-phase"] }];
  config.hordeConfigs[3].waves[0].recipeGuids = ["dormant-horde"];
  const h = harness({ config });
  assert.deepEqual(plain(await h.read()), { levelInfoAssetPath: infoPath, gameMode: "Dynamic", recipeGuids: ["phase-a", "shared", "last-phase"] });
  assert.equal(h.calls.some(call => call.name === "fetchLevelDetail"), false);
});

test("Campaign matches backend dependency union: raw menu plus every present player's native sequence", async () => {
  const level = detail();
  level.configs = [{ exists: true, scriptedRecipes: ["scripted-1p", "shared", "scripted-1p"] },
    { exists: true, scriptedRecipes: [] }, { exists: true, scriptedRecipes: null },
    { exists: true, scriptedRecipes: ["scripted-4p", "raw"] }];
  const h = harness({ recipes: raw(["raw", "shared", "raw"], ["legacy-id", "legacy-id", "shared-id"]), config: mode("Campaign"), level });
  assert.deepEqual(plain(await h.read()), { levelInfoAssetPath: infoPath, gameMode: "Campaign",
    recipeGuids: ["raw", "shared", "scripted-1p", "scripted-4p"], recipeIds: ["legacy-id", "shared-id"] });
  assert.deepEqual(h.calls.map(call => [call.name, call.assetPath, call.method]), [["fetchLevelRecipes", scenePath, "GET"],
    ["fetchLevelModeConfig", infoPath, "GET"], ["fetchLevelDetail", infoPath, "GET"]]);
});

test("Campaign retains raw fallback for missing configs and skips sequences on nonexistent player assets", async () => {
  const level = detail();
  level.configs = [null, { exists: false, scriptedRecipes: ["not-an-existing-config"] }, undefined, { exists: true }];
  const h = harness({ recipes: raw(["fallback"], undefined), config: mode("Campaign"), level });
  const usage = await h.read();
  assert.deepEqual(plain(usage.recipeGuids), ["fallback"]);
  const noIds = harness({ recipes: { levelInfoAssetPath: infoPath, recipeGuids: [] }, config: mode("Campaign"),
    level: { ...detail(), configs: [{ exists: true, scriptedRecipes: ["script-only"] }] } });
  assert.deepEqual(plain(await noIds.read()), { levelInfoAssetPath: infoPath, gameMode: "Campaign", recipeGuids: ["script-only"] });
});

test("empty configured menus remain empty, without activating dormant raw recipes", async () => {
  for (const gameMode of ["Horde", "Dynamic"]) {
    assert.deepEqual(plain(await harness({ config: mode(gameMode) }).read()), {
      levelInfoAssetPath: infoPath, gameMode, recipeGuids: [],
    });
  }
});

test("invalid paths, asset mismatches and unknown modes fail clearly instead of becoming an empty menu", async () => {
  for (const assetPath of ["", "   ", null, undefined, 4]) {
    const h = harness();
    await assert.rejects(() => h.read(assetPath === undefined ? null : assetPath), /读取模式菜谱失败：缺少目标/);
    assert.deepEqual(h.calls, []);
  }
  for (const recipes of [null, {}, { ...raw(), levelInfoAssetPath: "" }]) {
    const h = harness({ recipes });
    await assert.rejects(() => h.read(), /读取模式菜谱失败：/);
    assert.equal(h.calls.length, 1);
  }
  await assert.rejects(() => harness({ recipes: { ...raw(), levelInfoAssetPath: "Assets/Other.asset" } }).read(infoPath), /菜谱响应的关卡资产/);
  await assert.rejects(() => harness({ config: { ...mode(), assetPath: "Assets/Other.asset" } }).read(), /模式配置的资产路径/);
  for (const config of [null, {}, { ...mode(), gameMode: "Unknown" }]) {
    await assert.rejects(() => harness({ config }).read(), /读取模式菜谱失败：/);
  }
});

test("malformed active menus/configs and Campaign details throw instead of silently falling back to raw", async () => {
  for (const mutate of [config => config.hordeConfigs.pop(), config => config.hordeConfigs[3] = null,
    config => config.hordeConfigs[3].waves = null, config => config.hordeConfigs[3].waves.push(null),
    config => config.hordeConfigs[3].waves[0].recipeGuids = undefined,
    config => config.hordeConfigs[3].waves[0].recipeGuids = [""],
    config => config.hordeConfigs[3].waves[0].recipeGuids = [4]]) {
    const config = mode(); mutate(config);
    await assert.rejects(() => harness({ config }).read(), /读取模式菜谱失败：/);
  }
  for (const phases of [null, [{ recipeGuids: null }], [{ recipeGuids: [" "] }], [null]]) {
    await assert.rejects(() => harness({ config: { ...mode("Dynamic"), phases } }).read(), /读取模式菜谱失败：/);
  }
  for (const level of [null, { ...detail(), levelInfoAssetPath: "Assets/Other.asset" },
    { ...detail(), gameMode: "Horde" }, { ...detail(), configs: null },
    { ...detail(), configs: [{ exists: true, scriptedRecipes: [""] }] }]) {
    await assert.rejects(() => harness({ config: mode("Campaign"), level }).read(), /读取模式菜谱失败：/);
  }
});

test("HTTP failures at every read stage propagate with context and never trigger fallback reads or mutations", async () => {
  for (const [key, expectedReads] of [["recipes", 1], ["config", 2], ["level", 3]]) {
    const args = { config: mode("Campaign"), [key]: new Error(`${key} offline`) };
    const h = harness(args);
    await assert.rejects(() => h.read(), new RegExp(`读取模式菜谱失败：${key} offline`));
    assert.equal(h.calls.length, expectedReads);
    assert(h.calls.every(call => call.method === "GET"));
  }
});
