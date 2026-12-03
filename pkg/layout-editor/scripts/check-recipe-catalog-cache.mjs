// Run the real API module with a deterministic clock and deferred HTTP responses.
import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../web/node_modules/typescript/lib/typescript.js";

const source = fs.readFileSync(new URL("../web/src/api.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  fileName: "api.ts",
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  reportDiagnostics: true,
});
assert.deepEqual(compiled.diagnostics, []);
const plain = value => JSON.parse(JSON.stringify(value));
const settle = () => new Promise(resolve => setImmediate(resolve));
const response = (data, status = 200) => new Response(JSON.stringify(data), {
  status, headers: { "Content-Type": "application/json" },
});
const recipes = id => [{ id, ingredients: ["original"], cookingGroups: [{ ingredients: ["nested"] }] }];

function host(browser = false) {
  let now = 1_000;
  const calls = [];
  const context = {
    exports: {}, URLSearchParams, structuredClone,
    require(name) {
      if (name === "./hordeModeLogic") {
        return { inspectHordeSmartProfile: value => ({ kind: value ? "valid" : "empty" }) };
      }
      throw new Error(`Unexpected API import: ${name}`);
    },
    console: { debug() {} },
    Date: class extends Date { static now() { return now; } },
    fetch(url, options) {
      let resolve, reject;
      const promise = new Promise((a, b) => { resolve = a; reject = b; });
      calls.push({ url, options, resolve, reject });
      return promise;
    },
  };
  const windowEvents = new Map(), documentEvents = new Map();
  if (browser) {
    context.window = { addEventListener: (name, handler) => windowEvents.set(name, handler) };
    context.document = {
      visibilityState: "visible",
      addEventListener: (name, handler) => documentEvents.set(name, handler),
    };
  }
  vm.runInNewContext(compiled.outputText, context, { filename: "api.js" });
  return {
    api: context.exports, calls, context, windowEvents, documentEvents,
    advance: ms => { now += ms; },
    async load(set, id = set) {
      const before = calls.length;
      const promise = context.exports.fetchRecipeCatalog(set);
      assert.equal(calls.length, before + 1, `expected fresh catalog for ${set}`);
      calls.at(-1).resolve(response({ recipes: recipes(id) }));
      return await promise;
    },
  };
}

test("same-key concurrent reads deduplicate and every caller gets a deep clone", async () => {
  const h = host(); // No window or document must be needed to import the module.
  const first = h.api.fetchRecipeCatalog("set / A");
  const second = h.api.fetchRecipeCatalog("set / A");
  assert.equal(h.calls.length, 1);
  assert.equal(new URL(h.calls[0].url, "http://test").searchParams.get("levelSet"), "set / A");
  h.calls[0].resolve(response({ recipes: recipes("original") }));
  const [a, b] = await Promise.all([first, second]);
  assert.notEqual(a, b);
  assert.notEqual(a[0], b[0]);
  a[0].ingredients[0] = "changed";
  a[0].cookingGroups[0].ingredients.push("changed");
  a.push({ id: "added" });
  assert.deepEqual(plain(b), recipes("original"));
  const cached = await h.api.fetchRecipeCatalog("set / A");
  assert.deepEqual(plain(cached), recipes("original"));
  cached[0].id = "changed again";
  assert.deepEqual(plain(await h.api.fetchRecipeCatalog("set / A")), recipes("original"));
  assert.equal(h.calls.length, 1);
});

test("TTL starts after successful body parsing, expires at 30s and deduplicates reload", async () => {
  const h = host();
  const pending = h.api.fetchRecipeCatalog("A");
  let finishBody;
  const body = new Promise(resolve => { finishBody = resolve; });
  h.calls[0].resolve({ ok: true, headers: new Headers(), text: () => body });
  await settle();
  h.advance(60_000);
  const concurrent = h.api.fetchRecipeCatalog("A");
  assert.equal(h.calls.length, 1, "pending body remains shared beyond TTL");
  finishBody(JSON.stringify({ recipes: recipes("first") }));
  await Promise.all([pending, concurrent]);
  h.advance(29_999);
  assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "first");
  h.advance(1);
  const reload = h.api.fetchRecipeCatalog("A");
  const shared = h.api.fetchRecipeCatalog("A");
  assert.equal(h.calls.length, 2);
  h.calls[1].resolve(response({ recipes: recipes("reloaded") }));
  assert.equal((await reload)[0].id, "reloaded");
  assert.equal((await shared)[0].id, "reloaded");
});

test("level sets including empty key stay isolated, with bounded FIFO retention", async () => {
  const h = host();
  const a = h.api.fetchRecipeCatalog("A"), b = h.api.fetchRecipeCatalog("B");
  h.calls[1].resolve(response({ recipes: recipes("B") }));
  h.calls[0].resolve(response({ recipes: recipes("A") }));
  assert.equal((await a)[0].id, "A");
  assert.equal((await b)[0].id, "B");
  await h.load("");
  for (const key of ["C", "D", "E", "F"]) await h.load(key);
  const before = h.calls.length;
  assert.equal((await h.api.fetchRecipeCatalog("B"))[0].id, "B");
  assert.equal(h.calls.length, before);
  await h.load("A", "A reloaded");
});

for (const failure of ["network", "http", "html", "json"]) {
  test(`${failure} failure shares static fallback only until completion, then retries dynamic`, async () => {
    const h = host();
    const first = h.api.fetchRecipeCatalog("A"), second = h.api.fetchRecipeCatalog("A");
    const call = h.calls[0];
    if (failure === "network") call.reject(new Error("offline"));
    if (failure === "http") call.resolve(response({ error: "offline" }, 503));
    if (failure === "html") call.resolve(new Response("<html>offline</html>"));
    if (failure === "json") call.resolve(new Response("invalid json"));
    await settle();
    assert.equal(h.calls.at(-1).url, "/recipes.json");
    h.calls.at(-1).resolve(response({ groupFiles: { group: "recipes/group.json" } }));
    await settle();
    h.calls.at(-1).resolve(response({ recipes: [
      ...recipes("static"),
      { id: "copy", assetPath: "Assets/LevelSets/A/custom_recipes/copy.asset" },
      { id: "old", assetPath: "Assets/old/custom_web/old.asset" },
      { id: "ingredient-copy", assetPath: "Assets/old/custom_ingredients/copy.asset" },
    ] }));
    const [a, b] = await Promise.all([first, second]);
    assert.deepEqual(plain(a), recipes("static"));
    a[0].ingredients.push("changed");
    assert.deepEqual(plain(b), recipes("static"));
    assert.equal(h.calls.length, 3);
    await h.load("A", "recovered");
    assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "recovered");
  });
}

test("failed static fallback returns uncached empty data; dynamic empty success is cached", async () => {
  const h = host();
  const pending = h.api.fetchRecipeCatalog("A");
  h.calls[0].reject(new Error("offline"));
  await settle();
  h.calls[1].reject(new Error("static offline"));
  assert.deepEqual(plain(await pending), []);
  const retry = h.api.fetchRecipeCatalog("A");
  h.calls[2].resolve(response({ recipes: [] }));
  assert.deepEqual(plain(await retry), []);
  assert.deepEqual(plain(await h.api.fetchRecipeCatalog("A")), []);
  assert.equal(h.calls.length, 3);
});

test("recipe runtime corrections preserve source-specific ingredients in dynamic and static results", async () => {
  const input = [
    { id: "Web_MixedFlourEgg", group: "commonw5", nameEn: "Web_MixedFlourEgg" },
    { id: "Web_MixedFlourEgg", group: "other", nameEn: "unchanged" },
    { id: "Sushi", type: "sushi", cookingStep: "Steamer" },
    { id: "Other", type: "other", cookingStep: "Steamer" },
    { id: "Pizza", type: "pizza", ingredients: ["DLC05_Dough", "Cheese"] },
    { id: "Pizza_Olives", type: "pizza", ingredients: ["DLC05_Dough"] },
  ];
  const expected = structuredClone(input);
  expected[0].nameEn = "Plain Pancake Batter";
  expected[2].cookingStep = "Pot";
  for (const fallback of [false, true]) {
    const h = host();
    const pending = h.api.fetchRecipeCatalog("A");
    if (fallback) {
      h.calls[0].reject(new Error("offline"));
      await settle();
      h.calls[1].resolve(response({ groupFiles: { group: "recipes/group.json" } }));
      await settle();
    }
    h.calls.at(-1).resolve(response({ recipes: input }));
    assert.deepEqual(plain(await pending), expected);
  }
});

const mutations = [
  ["saveLevelRecipes", ["info", []]],
  ["computeBurgerOptionals", ["info", []]],
  ["computePizzaOptionals", ["info", []]],
  ["createCustomRecipe", [{}]],
  ["updateCustomRecipe", [{}]],
  ["deleteCustomRecipe", ["recipe"]],
  ["uploadCustomRecipeIcon", ["A", "recipe", "icon.png", "bytes"]],
  ["uploadCustomRecipeModel", ["A", "recipe", "model.obj", "bytes"]],
  ["uploadCustomRecipeModelFiles", ["A", "recipe", []]],
  ["uploadCustomRecipeTemplateModel", ["A", "recipe", "template", []]],
  ["createBurger", [{}]],
  ["updateBurgerDefinition", [{}]],
  ["replaceBun", [{ setName: "A" }]],
  ["optimizeCustomRecipeAssets", [{ setName: "A" }]],
  ["addCustomRecipeCategory", ["A", "id", "zh", "en"]],
  ["renameCustomRecipeCategory", ["A", "old", "new", "zh", "en"]],
  ["deleteCustomRecipeCategory", ["A", "id"]],
  ["createCustomContent", [{}]],
  ["updateCustomContent", [{}]],
  ["deleteCustomContent", ["A", "ingredient", "id"]],
  ["saveLayout", [{}, 1]],
];

for (const [name, args] of mutations) {
  for (const outcome of ["success", "http", "network", "json"]) {
    test(`${name}: invalidates before and finally after ${outcome}`, async () => {
      const h = host();
      await h.load("A", "before");
      await h.load("B", "other set");
      const mutation = h.api[name](...args);
      // Install rejection handling before resolving or rejecting the mock request.
      const checked = outcome === "success" ? mutation : assert.rejects(mutation);
      const write = h.calls.at(-1);
      assert.equal(write.options.method, "POST");
      await h.load("A", "during");
      await h.load("B", "other during");
      if (outcome === "success") write.resolve(response({ ok: true, warnings: ["warning", 1] }));
      if (outcome === "http") write.resolve(response({ error: "failed" }, 500));
      if (outcome === "network") write.reject(new Error("offline"));
      if (outcome === "json") write.resolve(new Response("invalid json"));
      const result = await checked;
      if (name === "saveLayout" && outcome === "success") assert.deepEqual(plain(result), ["warning"]);
      await h.load("A", "after");
      await h.load("B", "other after");
    });
  }
}

test("pre-write and during-write pending reads cannot replace or expire newer entries", async () => {
  const h = host();
  const before = h.api.fetchRecipeCatalog("A"), beforeRequest = h.calls.at(-1);
  const mutation = h.api.saveLevelRecipes("info", []), write = h.calls.at(-1);
  const during = h.api.fetchRecipeCatalog("A"), duringRequest = h.calls.at(-1);
  write.resolve(response({ ok: true, message: "saved" }));
  assert.equal(await mutation, "saved");
  const fresh = h.api.fetchRecipeCatalog("A"), freshRequest = h.calls.at(-1);
  beforeRequest.resolve(response({ recipes: recipes("before") }));
  assert.equal((await before)[0].id, "before");
  duringRequest.resolve(response({ recipes: recipes("during") }));
  assert.equal((await during)[0].id, "during");
  const shared = h.api.fetchRecipeCatalog("A");
  assert.equal(h.calls.length, 4, "old completion must not remove the new pending entry");
  freshRequest.resolve(response({ recipes: recipes("fresh") }));
  await Promise.all([fresh, shared]);
  assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "fresh");
});

test("late evicted completion cannot replace a re-created entry", async () => {
  const h = host();
  const old = h.api.fetchRecipeCatalog("A"), request = h.calls[0];
  for (const key of ["B", "C", "D", "E", "F", "G"]) await h.load(key);
  await h.load("A", "fresh");
  h.advance(20_000);
  request.resolve(response({ recipes: recipes("old") }));
  await old;
  assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "fresh");
  h.advance(10_000);
  await h.load("A", "expired on original deadline");
});

test("late fallback cannot delete a newer successful entry", async () => {
  const h = host();
  const old = h.api.fetchRecipeCatalog("A");
  h.calls[0].reject(new Error("offline"));
  await settle();
  const staticRequest = h.calls[1];
  const mutation = h.api.deleteCustomRecipe("recipe");
  h.calls.at(-1).resolve(response({ ok: true }));
  await mutation;
  await h.load("A", "fresh");
  staticRequest.reject(new Error("static offline"));
  await old;
  assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "fresh");
  assert.equal(h.calls.length, 4);
});

for (const name of ["replaceBun", "optimizeCustomRecipeAssets"]) {
  test(`${name}: dry runs preserve the catalog cache on success and failure`, async () => {
    const h = host();
    await h.load("A");
    for (const fail of [false, true]) {
      const pending = h.api[name]({ setName: "A", dryRun: true });
      const checked = fail ? assert.rejects(pending) : pending;
      const write = h.calls.at(-1);
      assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "A");
      if (fail) write.reject(new Error("offline"));
      else write.resolve(response({}));
      await checked;
      assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "A");
    }
    assert.equal(h.calls.length, 3);
  });
}

test("focus, pageshow and return to visible clear settled and pending entries", async () => {
  const h = host(true);
  for (const trigger of [
    () => h.windowEvents.get("focus")(),
    () => h.windowEvents.get("pageshow")(),
    () => h.documentEvents.get("visibilitychange")(),
  ]) {
    await h.load("A");
    trigger();
    const pending = h.api.fetchRecipeCatalog("A"), request = h.calls.at(-1);
    trigger();
    await h.load("A", "fresh");
    request.resolve(response({ recipes: recipes("old") }));
    await pending;
    assert.equal((await h.api.fetchRecipeCatalog("A"))[0].id, "fresh");
    trigger();
  }
  await h.load("A");
  h.context.document.visibilityState = "hidden";
  h.documentEvents.get("visibilitychange")();
  const before = h.calls.length;
  await h.api.fetchRecipeCatalog("A");
  assert.equal(h.calls.length, before, "hiding the tab need not discard its data");
});

test("current level selected recipes remain uncached", async () => {
  const h = host();
  for (const guid of ["first", "second"]) {
    const pending = h.api.fetchLevelRecipes("info");
    h.calls.at(-1).resolve(response({ recipeGuids: [guid] }));
    assert.deepEqual(plain(await pending), { recipeGuids: [guid] });
  }
  assert.equal(h.calls.length, 2);
});
