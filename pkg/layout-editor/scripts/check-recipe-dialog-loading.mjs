// Execute the production dialog closure with deferred APIs and a small render host.
import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../web/node_modules/typescript/lib/typescript.js";

const root = new URL("../web/src/editor/ui/", import.meta.url);
const plain = value => JSON.parse(JSON.stringify(value));
const deferred = () => {
  let resolve, reject;
  const promise = new Promise((a, b) => { resolve = a; reject = b; });
  return { promise, resolve, reject };
};
const settle = () => new Promise(resolve => setImmediate(resolve));

function execute(source, bindings) {
  const context = { exports: {}, console, ...bindings };
  context.require = () => bindings;
  vm.runInNewContext(ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  }).outputText, context);
  return context.exports;
}

async function dialog(opts = {}, overrides = {}) {
  const source = fs.readFileSync(new URL("recipesDialogs.ts", root), "utf8");
  const tree = ts.createSourceFile("recipesDialogs.ts", source, ts.ScriptTarget.Latest, true);
  const inner = tree.statements.find(n => ts.isFunctionDeclaration(n) && n.name?.text === "openRecipesDialogInner");
  const render = inner.body.statements.find(n => ts.isVariableStatement(n) && n.declarationList.declarations[0].name.getText(tree) === "render");
  // Keep production initialization, loaders, save handlers and tab dispatch. Replace
  // only DOM painting; actual tab HTML and footer remain callable for assertions.
  assert.match(render.getText(tree), /loadTabData\(\)/);
  const instrumented = source.slice(0, render.getStart(tree))
    + `const render = () => { loadTabData(); rendered.push(activeTab); };`
    + source.slice(render.end, inner.body.end - 1)
    + `return {
      render, switchTab(tab) { activeTab = tab; render(); },
      state: () => ({ optionalItems, optionalDirty, orderSeq, orderSeqLoaded, orderSeqDirty, matchlistKeys: [...matchlistKeys] }),
      editOptional(items) { optionalItems = items; optionalDirty = true; },
      editOrder() { ensureOrderSeq().enabled = true; orderSeqDirty = true; },
      optionalTabHtml, matchlistSuggestHtml, orderSeqTabHtml, renderFooter,
      doSaveOptional, doSaveOrderSeq, doSaveMatchlist, wireMatchlist, autoRegisterPastaToppings, guidsForSave,
      select(guid) { selected.add(guid); },
    }; }`;
  const requests = { presets: [], matchlist: [], orderseq: [] };
  const writes = [], rendered = [], statuses = [];
  const checkboxes = [];
  let content;
  const footer = { innerHTML: "" };
  const recipes = [
    { id: "Web_Fish_Pasta", guid: "pasta", nameZh: "Pasta", compositionIds: ["Web_Seafood_Pasta_FishNode"] },
    { id: "Web_Seafood_Pasta_FishNode", guid: "fish", intermediate: true },
  ];
  const request = key => (...args) => {
    const d = deferred(); requests[key].push({ ...d, args }); return d.promise;
  };
  const bindings = {
    S: { scenePath: "scene", currentLevelSet: "set", items: [], ingredientsCache: [] },
    fetchHealthInfo: async () => ({ recipeApi: true }),
    fetchRecipeCatalog: async () => recipes,
    fetchLevelRecipes: async () => ({ levelInfoAssetPath: "info", recipeGuids: ["pasta"], optionalItems: [{ guid: "saved", id: "saved" }] }),
    fetchOptionalPresets: request("presets"),
    fetchMatchlistSuggestion: request("matchlist"),
    fetchLevelOrderSequence: request("orderseq"),
    saveOptionalItems: async (...args) => writes.push(plain(args)),
    saveLevelOrderSequence: async (...args) => writes.push(plain(args)),
    saveMatchlists: async (...args) => writes.push(plain(args)),
    emptyRecipePickerFilters: () => ({}),
    utensilIntermediateRecipes: r => r,
    visibleRecipes: r => r,
    inRecipeScope: () => true,
    ingredientEntryById: () => null,
    customRecipeIconUrl: () => null,
    escHtml: value => String(value),
    foodGroupLabel: value => value,
    BUN_CORE_ID: "bun", BUN_DLC8_ID: "bun8",
    cancelBtnHtml: () => "close",
    modalBtnHtml: (label, cls, attrs) => `${label} ${JSON.stringify(attrs)}`,
    openModal: () => { content = {}; },
    document: {
      getElementById: id => id === "rw-content" ? content : id === "rw-footer" ? footer : null,
      querySelector: () => null,
      querySelectorAll: selector => selector === "[data-mlkey]" ? checkboxes : [],
    },
    setStatus: (...args) => statuses.push(args),
    rendered,
    ...overrides,
  };
  const api = execute(instrumented + "\nexports.open = openRecipesDialogInner;", bindings);
  const instance = await api.open(opts);
  return { ...instance, requests, writes, rendered, statuses, footer, checkboxes, replaceContent: () => { content = {}; } };
}

test("opening select performs no tab requests; direct entry loads only its dependencies", async () => {
  const initial = await dialog();
  assert.deepEqual(Object.values(initial.requests).map(r => r.length), [0, 0, 0]);
  for (const [tab, key] of [["optional", "presets"], ["selected", "presets"], ["matchlist", "matchlist"], ["orderseq", "orderseq"]]) {
    const d = await dialog({ openTab: tab });
    for (const name of Object.keys(d.requests)) assert.equal(d.requests[name].length, name === key ? 1 : 0, tab);
  }
});

test("rapid switching and repeated renders share pending and settled requests", async () => {
  const d = await dialog({ openTab: "optional" });
  for (let i = 0; i < 4; i++) {
    for (const tab of ["selected", "optional", "matchlist", "orderseq", "select"]) d.switchTab(tab);
    d.render();
  }
  assert.deepEqual(Object.values(d.requests).map(r => r.length), [1, 1, 1]);
  const renders = d.rendered.length;
  d.requests.presets[0].resolve({ items: [] });
  d.requests.matchlist[0].resolve({ missing: [], required: [], skipped: [] });
  d.requests.orderseq[0].resolve({ enabled: true, endBehavior: "stop", groups: [] });
  await settle();
  assert.equal(d.rendered.length, renders, "inactive completions must not repaint select");
  for (const tab of ["optional", "matchlist", "orderseq"]) d.switchTab(tab);
  assert.deepEqual(Object.values(d.requests).map(r => r.length), [1, 1, 1]);
  assert.equal(d.state().orderSeq.endBehavior, "stop");
});

test("presets enrich the current optional draft and selected completion refreshes once", async () => {
  const d = await dialog({ openTab: "selected" });
  d.editOptional([{ guid: "added", id: "added" }]);
  const before = d.rendered.length;
  d.requests.presets[0].resolve({ items: [{ guid: "added", id: "HotdogPart", kind: "node", group: "dlc08" }] });
  await settle();
  assert.equal(d.rendered.length, before + 1);
  assert.deepEqual(plain(d.state().optionalItems), [{ guid: "added", id: "HotdogPart", kind: "node", group: "dlc08" }]);
  assert.equal(d.state().optionalDirty, true);
  await d.doSaveOptional();
  assert.deepEqual(d.writes, [["info", ["added"]]]);
});

test("preset failure leaves optional edits saveable and shows the existing fallback", async () => {
  const d = await dialog({ openTab: "optional" });
  assert.match(d.optionalTabHtml(), /候选加载中/);
  assert.doesNotMatch(d.optionalTabHtml(), /候选加载失败/);
  d.editOptional([{ guid: "added", id: "added" }]);
  d.requests.presets[0].reject(new Error("offline"));
  await settle();
  assert.match(d.optionalTabHtml(), /候选加载失败或旧桥不支持/);
  assert.equal(d.state().optionalDirty, true);
  await d.doSaveOptional();
  assert.deepEqual(d.writes, [["info", ["added"]]]);
  d.render();
  assert.equal(d.requests.presets.length, 1);
});

test("order loading blocks save; rejection preserves a current draft and allows fallback edits", async () => {
  const d = await dialog({ openTab: "orderseq" });
  assert.match(d.orderSeqTabHtml(), /加载中/);
  d.renderFooter();
  assert.match(d.footer.innerHTML, /disabled/);
  await d.doSaveOrderSeq();
  assert.equal(d.writes.length, 0);
  d.editOrder();
  d.requests.orderseq[0].reject(new Error("offline"));
  await settle();
  assert.equal(d.state().orderSeq.enabled, true);
  assert.equal(d.state().orderSeqDirty, true);
  assert.match(d.orderSeqTabHtml(), /加载失败或旧桥不支持/);
  d.renderFooter();
  assert.doesNotMatch(d.footer.innerHTML, /disabled/);
  d.render();
  assert.equal(d.requests.orderseq.length, 1);
});

test("null order configuration becomes an editable empty sequence only after loading", async () => {
  const d = await dialog({ openTab: "orderseq" });
  assert.equal(d.state().orderSeq, null);
  d.requests.orderseq[0].resolve(null);
  await settle();
  assert.match(d.orderSeqTabHtml(), /尚未配置菜单组/);
  await d.doSaveOrderSeq();
  assert.deepEqual(d.writes, [["info", { enabled: false, endBehavior: "loop", groups: [] }]]);
});

test("late successful order load cannot replace an edited draft", async () => {
  const d = await dialog({ openTab: "orderseq" });
  d.editOrder();
  d.requests.orderseq[0].resolve({ enabled: false, endBehavior: "stop", groups: [] });
  await settle();
  assert.equal(d.state().orderSeq.enabled, true);
  assert.equal(d.state().orderSeq.endBehavior, "loop");
  assert.equal(d.state().orderSeqDirty, true);
});

test("matchlist request failure preserves real checkbox edits for manual save", async () => {
  const d = await dialog({ openTab: "matchlist" });
  let change;
  d.checkboxes.push({
    dataset: { mlkey: "dlc08" }, checked: true,
    addEventListener: (event, handler) => { assert.equal(event, "change"); change = handler; },
    closest: () => null,
  });
  d.wireMatchlist();
  change();
  d.requests.matchlist[0].reject(new Error("offline"));
  await settle();
  assert.deepEqual(plain(d.state().matchlistKeys), ["dlc08"]);
  await d.doSaveMatchlist();
  assert.deepEqual(d.writes, [["info", ["dlc08"]]]);
});

test("matchlist failure falls back and old dialog completion never repaints a replacement", async () => {
  const d = await dialog({ openTab: "matchlist" });
  d.replaceContent();
  const before = d.rendered.length;
  d.requests.matchlist[0].reject(new Error("old bridge"));
  await settle();
  assert.equal(d.rendered.length, before);
  assert.match(d.matchlistSuggestHtml(), /仍可手动勾选/);
  d.render();
  assert.equal(d.requests.matchlist.length, 1);
});

test("pasta save loads presets on demand and preserves existing optionals, with catalog fallback", async () => {
  for (const fail of [false, true]) {
    const d = await dialog();
    const saved = d.autoRegisterPastaToppings(["pasta"]);
    assert.equal(d.requests.presets.length, 1);
    assert.equal(d.writes.length, 0);
    if (fail) d.requests.presets[0].reject(new Error("offline"));
    else d.requests.presets[0].resolve({ items: [], pastaToppingGuids: ["fish", "prawn"] });
    assert.match(await saved, /已自动注册意面料/);
    assert.deepEqual(d.writes[0], ["info", fail ? ["saved", "fish"] : ["saved", "fish", "prawn"]]);
  }
});

test("native menu stays request-free and preserves duplicate, unknown and appended GUIDs", async () => {
  const menu = { title: "Wave", recipes: [{ guid: "a", id: "A" }, { guid: "b", id: "B" }], recipeGuids: ["a", "unknown", "a"], onConfirm() {} };
  const forbidden = () => { throw new Error("menu must not call Campaign API"); };
  const d = await dialog({ menu }, { fetchHealthInfo: forbidden, fetchRecipeCatalog: forbidden, fetchLevelRecipes: forbidden });
  d.switchTab("selected"); d.render(); d.select("b");
  assert.deepEqual(plain(d.guidsForSave()), ["a", "unknown", "a", "b"]);
  assert.deepEqual(Object.values(d.requests).map(r => r.length), [0, 0, 0]);
});

test("utensil manager skips catalog for empty current phase and keeps refresh/cache paths", async () => {
  const source = fs.readFileSync(new URL("utensilManager.ts", root), "utf8");
  let requests = 0, opened = 0, fail = false;
  const statuses = [];
  const S = { currentLevelSet: "set", items: [], intermediatesCache: ["cached"] };
  const bindings = {
    S, emptyUtensilRecipeFilters: () => ({}),
    itemInCurrentPart: it => it.part === 1,
    stubKindOf: it => it.stubKind,
    prefabIdFromPath: p => p,
    partLevelActive: () => true,
    setStatus: message => statuses.push(message),
    fetchRecipeCatalog: async () => { requests++; if (fail) throw new Error("offline"); return ["fresh"]; },
    utensilIntermediateRecipes: r => r,
    itemLabel: () => "pan", escHtml: s => s,
    defaultUtensilCapacity: () => 1,
    utensilTimingInputsHtml: () => "", modalBtnHtml: () => "", primaryBtnHtml: () => "", cancelBtnHtml: () => "",
    collectUtensilCookStepChips: () => [], utensilRecipeFilterBarHtml: () => "",
    openModal: () => { opened++; },
    document: { querySelector: () => null, querySelectorAll: () => [], getElementById: () => null },
  };
  const api = execute(source + "\nexports.show = showUtensilManagerModal;", bindings);
  S.items = [{ part: 2, stubKind: "CookingUtensil" }];
  await api.show();
  assert.equal(requests, 0); assert.equal(opened, 0);
  assert.match(statuses[0], /当前阶段没有锅具/);
  S.items.push({ part: 1, prefabAssetPath: "web_utensil_large_pot_01_pushable", cookingUtensil: {}, _wz: 0, _wx: 0 });
  await api.show();
  assert.equal(requests, 1); assert.equal(opened, 1);
  assert.deepEqual(plain(S.intermediatesCache), ["fresh"]);
  await api.show({ skipCatalogRefresh: true });
  assert.equal(requests, 1); assert.equal(opened, 2);
  fail = true;
  await api.show();
  assert.equal(requests, 2); assert.equal(opened, 3);
  assert.deepEqual(plain(S.intermediatesCache), ["fresh"]);
  assert.match(statuses.at(-1), /刷新中间产物目录失败，使用缓存/);
});
