// Read-only focused UI checks. Run: node layout-editor/scripts/check-level-mode-ui.mjs
import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../web/node_modules/typescript/lib/typescript.js";

const sources = new Map();
function source(file) {
  if (!sources.has(file)) {
    const text = fs.readFileSync(new URL(`../web/src/${file}`, import.meta.url), "utf8");
    sources.set(file, ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true));
  }
  return sources.get(file);
}

function declarations(file, names) {
  const tree = source(file);
  return names.map(name => {
    const node = tree.statements.find(node =>
      (ts.isFunctionDeclaration(node) && node.name?.text === name) ||
      (ts.isVariableStatement(node) && node.declarationList.declarations.some(d => d.name.getText(tree) === name)));
    assert(node, `${file}: missing declaration ${name}`);
    return node.getText(tree);
  }).join("\n");
}

function execute(text, globals = {}) {
  const context = { exports: {}, ...globals };
  const result = ts.transpileModule(text, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
    reportDiagnostics: true,
  });
  assert.equal(result.diagnostics?.filter(d => d.category === ts.DiagnosticCategory.Error).length, 0);
  vm.runInNewContext(result.outputText, context, { timeout: 2000 });
  return context;
}

// Extract the actual registration statement rather than duplicating its callback.
function configRegistration() {
  const tree = source("editor/init.ts");
  const found = [];
  function visit(node) {
    if (ts.isExpressionStatement(node) && ts.isCallExpression(node.expression)) {
      const call = node.expression;
      let target = ts.isPropertyAccessExpression(call.expression) && call.expression.expression;
      if (target && ts.isNonNullExpression(target)) target = target.expression;
      if (ts.isPropertyAccessExpression(call.expression) && call.expression.name.text === "addEventListener" &&
          target && ts.isCallExpression(target) && ts.isPropertyAccessExpression(target.expression) &&
          target.expression.name.text === "getElementById" && target.arguments[0]?.text === "btn-level-config") found.push(node);
    }
    ts.forEachChild(node, visit);
  }
  visit(tree);
  assert.equal(found.length, 1, "editor/init.ts: unique config button registration");
  return found[0].getText(tree);
}

const decode = text => text.replace(/&quot;/g, '"').replace(/&gt;/g, ">").replace(/&lt;/g, "<").replace(/&amp;/g, "&");

// Only the HTML, selectors and events exercised below are modeled. Unknown selector
// syntax fails loudly, and innerHTML replacement detaches the old descendants.
class Element {
  constructor(tagName = "div") {
    this.tagName = tagName.toLowerCase();
    this.attributes = new Map();
    this.children = [];
    this.parentElement = null;
    this.style = {};
    this.listeners = new Map();
    this.value = "";
    this.checked = false;
    this.disabled = false;
    this.hidden = false;
    this.textContent = "";
    this.classes = new Set();
    this.classList = {
      add: (...names) => names.forEach(name => this.classes.add(name)),
      contains: name => this.classes.has(name),
      toggle: (name, force = !this.classes.has(name)) => {
        if (force) this.classes.add(name); else this.classes.delete(name);
        return force;
      },
    };
  }
  get dataset() {
    return Object.fromEntries([...this.attributes].filter(([key]) => key.startsWith("data-"))
      .map(([key, value]) => [key.slice(5).replace(/-([a-z])/g, (_, c) => c.toUpperCase()), value]));
  }
  get type() { return this.attributes.get("type") ?? "text"; }
  get defaultValue() { return this.attributes.get("value") ?? ""; }
  get defaultChecked() { return this.attributes.has("checked"); }
  get defaultSelected() { return this.attributes.has("selected"); }
  get open() { return this.attributes.has("open"); }
  hasAttribute(key) { return this.attributes.has(key); }
  set open(value) { if (value) this.attributes.set("open", ""); else this.attributes.delete("open"); }
  get options() { return this.querySelectorAll("option"); }
  get valueAsNumber() { return this.value === "" ? NaN : Number(this.value); }
  get isConnected() { return this.tagName === "document" || Boolean(this.parentElement?.isConnected); }
  setAttribute(key, value) {
    this.attributes.set(key, value);
    if (key === "class") this.classes = new Set(value.split(/\s+/));
    if (key === "value") this.value = value;
    if (key === "checked") this.checked = true;
    if (key === "disabled") this.disabled = true;
    if (key === "style") for (const entry of value.split(";")) {
      const [name, val] = entry.split(":");
      if (name?.trim()) this.style[name.trim()] = val?.trim();
    }
  }
  getAttribute(key) { return this.attributes.get(key) ?? null; }
  appendChild(child) { this.children.push(child); child.parentElement = this; return child; }
  contains(child) { return child === this || this.children.some(node => node.contains(child)); }
  set innerHTML(html) {
    this.children.forEach(child => child.parentElement = null);
    this.children = [];
    this.insertAdjacentHTML("beforeend", html);
  }
  insertAdjacentHTML(position, html) {
    assert.equal(position, "beforeend");
    const stack = [this];
    const voidTags = new Set(["input", "img", "br", "hr", "meta", "link", "source", "wbr"]);
    for (const token of html.matchAll(/<!--[\s\S]*?-->|<\/?[a-zA-Z][^>]*>|[^<]+/g)) {
      const text = token[0];
      if (text.startsWith("<!--")) continue;
      if (text.startsWith("</")) {
        const name = text.slice(2, -1).trim().toLowerCase();
        assert.equal(stack.pop().tagName, name, `unbalanced mock HTML: ${text}`);
      } else if (text.startsWith("<")) {
        const [, name, attrs] = /^<([\w-]+)([\s\S]*?)\/?\s*>$/.exec(text);
        const node = name.toLowerCase() === "input" ? new Input() : name.toLowerCase() === "select" ? new Select() : new Element(name);
        for (const attr of attrs.matchAll(/([^\s=]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s]+)))?/g)) {
          node.setAttribute(attr[1], decode(attr[2] ?? attr[3] ?? attr[4] ?? ""));
        }
        stack.at(-1).appendChild(node);
        if (!voidTags.has(node.tagName) && !text.endsWith("/>")) stack.push(node);
      } else stack.at(-1).textContent += decode(text);
    }
    assert.equal(stack.length, 1, "unclosed mock HTML");
    for (const select of this.querySelectorAll("select")) {
      const options = select.querySelectorAll("option");
      select.value = (options.find(option => option.attributes.has("selected")) ?? options[0])?.value ?? "";
    }
  }
  matches(selector) {
    return selector.split(",").some(part => {
      let rest = part.trim();
      let matches = true;
      rest = rest.replace(/^[a-z][\w-]*/i, tag => { matches &&= this.tagName === tag.toLowerCase(); return ""; });
      rest = rest.replace(/\[([\w-]+)(?:="([^"]*)")?\]/g, (_, key, value) => {
        matches &&= this.attributes.has(key) && (value === undefined || this.attributes.get(key) === value);
        return "";
      });
      rest = rest.replace(/([.#])([\w-]+)/g, (_, prefix, value) => {
        matches &&= prefix === "." ? this.classes.has(value) : this.attributes.get("id") === value;
        return "";
      });
      rest = rest.replace(/:checked/g, () => { matches &&= this.checked; return ""; });
      assert.equal(rest, "", `unsupported mock selector: ${selector}`);
      return matches;
    });
  }
  closest(selector) { return this.matches(selector) ? this : this.parentElement?.closest(selector) ?? null; }
  querySelectorAll(selector) {
    return this.children.flatMap(child => [...(child.matches(selector) ? [child] : []), ...child.querySelectorAll(selector)]);
  }
  querySelector(selector) { return this.querySelectorAll(selector)[0] ?? null; }
  getElementById(id) { return this.querySelector(`#${id}`); }
  createElement(tag) { return new Element(tag); }
  addEventListener(type, callback) {
    if (!this.listeners.has(type)) this.listeners.set(type, []);
    this.listeners.get(type).push(callback);
  }
  async dispatch(type, target = this) {
    const event = { target, preventDefault() {} };
    for (let node = this; node; node = node.parentElement) {
      for (const callback of node.listeners.get(type) ?? []) await callback(event);
    }
    // Some production listeners deliberately discard async IIFEs via `void`.
    await new Promise(resolve => setImmediate(resolve));
  }
  async click() { if (!this.disabled) await this.dispatch("click"); }
  reportValidity() { return true; }
}
class Input extends Element { constructor() { super("input"); } }
class Select extends Element { constructor() { super("select"); } }

const domGlobals = { Element, HTMLInputElement: Input, HTMLSelectElement: Select };
const plain = value => JSON.parse(JSON.stringify(value));
const noop = () => {};
const button = (label, _variant, attrs = {}) => `<button type="button" ${Object.entries(attrs).map(([key, value]) => `${key}="${value}"`).join(" ")}>${label}</button>`;
const detailFixture = (gameMode = "Campaign") => ({
  levelName: "UI fixture", levelNameZH: "UI fixture", gameMode,
  levelInfoAssetPath: "Assets/LevelSets/test/data/level/LevelInfo.asset",
  sceneAssetPath: "Assets/LevelSets/test/scenes/s_test.unity",
  minOrderCount: 2, maxOrderCount: 5, dependencies: [],
  configs: Array.from({ length: 4 }, () => ({ exists: true, roundTime: 240, targetRepairCostMax: 100 })),
});

function modalHarness({ gameMode = "Campaign", sceneConfig, initialTab, realMode = false, modeApi = {}, saveApi = {} } = {}) {
  const document = new Element("document");
  const events = [];
  const mounts = [];
  const writes = [];
  let confirms = 0;
  let closeGuard = () => true;
  let savedDetail = detailFixture(gameMode);
  let fetchedConfig = {
    gameMode: "Dynamic", assetPath: detailFixture().levelInfoAssetPath,
    minOrderCount: 2, maxOrderCount: 5, targetHealth: 100,
    targetRepairSpeed: 1, targetRepairThreshold: 1, kitchenHealth: 100,
    phases: [1, 2].map(i => ({ id: `phase_${i}`, durationSeconds: 240, recipeGuids: ["recipe"] })),
    hordeConfigs: [], enemies: [],
  };
  const mode = execute(declarations("levelModeEditor.ts", ["esc", "mountLevelModeEditor"]), {
    ...domGlobals, mBtnHtml: button,
    confirm: () => { confirms++; return true; },
    changeLevelMode: async (...args) => { events.push(["switch", ...args]); },
    fetchLevelModeConfig: async () => plain(fetchedConfig),
    fetchRecipeCatalog: async () => [{ guid: "recipe", id: "recipe" }],
    updateLevelModeConfig: async config => { fetchedConfig = plain(config); writes.push(["mode", plain(config)]); },
    ...modeApi,
  }).exports.mountLevelModeEditor;
  const globals = {
    ...domGlobals, document,
    mBtnHtml: button,
    mCancelBtnHtml: () => button("Cancel", "default", { "data-cancel": "" }),
    mPrimaryBtnHtml: label => button(label, "primary", { "data-ok": "" }),
    openModal: (_title, html, footer, options) => {
      closeGuard = options?.beforeClose ?? (() => true);
      document.innerHTML = `<div class="modal-panel"><div class="modal-body">${html}</div><div class="modal-footer">${footer}</div></div>`;
    },
    closeModal: () => { if (closeGuard()) events.push("close"); },
    mountLevelModeEditor: (...args) => {
      if (realMode && args[3].gameMode === "Horde") args[5] = { ...args[5], standaloneHorde: true };
      const pending = realMode ? mode(...args) : Promise.resolve();
      mounts.push({ args, pending });
      return pending;
    },
    mountNativeScriptedRecipes: async () => {},
    ceilingEnvPaneHtml: () => '<input id="cfg-env-fixture" value="2"><input type="checkbox" id="cfg-env-check">',
    partLevelTabPaneHtml: () => '<input id="cfg-part-fixture" value="3">',
    screenshotPaneHtml: () => '<input id="cfg-shot-fixture" value="original">',
    wireScreenshotPane: noop,
    themeSignalsForScene: async () => ({}),
    wireAudioEditor: async inner => {
      inner.innerHTML = '<select id="cfg-audio-fixture"><option value="original">Original</option><option value="edited">Edited</option></select>';
      return { save: async close => events.push(["audio-save", close]) };
    },
    showBusy: noop, hideBusy: noop,
    setStatus: message => events.push(["status", message]),
    api: {
      updateLevelInfo: async value => { writes.push(["info", plain(value)]); Object.assign(savedDetail, value); },
      updateLevelConfig: async value => {
        writes.push(["config", plain(value)]);
        savedDetail.configs = [value.config_1p, value.config_2p, value.config_3p, value.config_4p].map(plain);
      },
      fetchLevelDetail: async () => plain(savedDetail),
      ...saveApi,
    },
  };
  const context = execute([
    declarations("levels.ts", ["STAR_FIELDS", "RHYTHM_FIELDS", "PLAYER_TABS", "PLAYER_ROW_LABELS"]),
    declarations("autoScore.ts", ["RATIO_MIN", "RATIO_MAX", "RATIO_STEP", "round5"]),
    declarations("levels.ts", ["openConfigTabsModal"]),
  ].join("\n"), globals);
  const detail = detailFixture(gameMode);
  return {
    document, events, mounts, writes, detail,
    get confirms() { return confirms; },
    tryClose: () => globals.closeModal(),
    async open() {
      await context.exports.openConfigTabsModal(detail, "test", () => events.push("saved"), sceneConfig, initialTab);
      await Promise.all(mounts.map(mount => mount.pending));
      await new Promise(resolve => setImmediate(resolve));
    },
    mode,
  };
}

function required(document, selector) {
  const element = document.querySelector(selector);
  assert(element, `missing DOM element ${selector}`);
  return element;
}
async function tab(h, name) {
  await required(h.document, `.cfg-ltab-btn[data-ltab="${name}"]`).click();
  assert.equal(required(h.document, ".cfg-ltab-btn.active").dataset.ltab, name);
  for (const pane of h.document.querySelectorAll("[data-lpane]")) {
    assert.equal(pane.style.display, pane.dataset.lpane === name ? "" : "none");
  }
}

const hordeWave = (id, overrides = {}) => ({
  id, intervalSeconds: 5, recipeGuids: ["recipe", "other", "recipe"],
  enemyGuids: ["enemy", "enemy", "other-enemy"], spawnTimes: [0, 0, 7],
  ...plain(overrides),
});
const hordeWaves = () => [1, 2, 3, 4].map(i => hordeWave(`wave_${i}`, i === 4 ? { intervalSeconds: 20 } : {}));

// Only the transport is stubbed: grouping, collection, validation and all action
// handlers come from the production mount, driven through its rendered controls.
async function hordeHarness(waves = hordeWaves()) {
  const document = new Element("document");
  document.innerHTML = '<div class="modal-body"><div id="horde-host"></div></div>';
  const host = required(document, "#horde-host");
  const detail = detailFixture("Horde");
  const initial = {
    gameMode: "Horde", assetPath: detail.levelInfoAssetPath,
    minOrderCount: 2, maxOrderCount: 5, targetHealth: 100, kitchenHealth: 100,
    targetRepairSpeed: 1, targetRepairThreshold: 1, phases: [],
    hordeConfigs: Array.from({ length: 4 }, (_, p) => ({
      targetRepairCostMax: 100 + p, waves: plain(waves),
    })),
    enemies: [{ guid: "enemy", id: "enemy" }, { guid: "other-enemy", id: "other-enemy" }],
  };
  let stored = plain(initial);
  const writes = [];
  const submissions = [];
  const confirms = [];
  const switches = [];
  let reads = 0;
  const h = {
    document, host, detail, initial, writes, submissions, confirms, switches,
    rejectWrite: false, readback: value => value, confirmResult: true,
    get reads() { return reads; },
    get status() { return required(host, "[data-mode-status]"); },
    rows: () => host.querySelectorAll("[data-wave-row]"),
    row: g => required(host, `[data-wave-row][data-group="${g}"]`),
    async input(selector, value, scope = host) {
      if (selector.startsWith("[data-recipe]")) {
        await required(scope, '[data-action="menu-edit"]').click();
        const guid = selector.match(/value="([^"]+)"/)[1];
        const guids = h.menu.recipeGuids.filter(item => item !== guid);
        if (value) guids.push(guid);
        h.menu.onConfirm(guids);
        return;
      }
      const input = required(scope, selector);
      if (input.type === "checkbox") input.checked = value; else input.value = String(value);
      await input.dispatch(input instanceof Select ? "change" : "input");
    },
    async action(command, g) {
      await required(g === undefined ? host : h.row(g), `[data-action="${command}"]`).click();
    },
    async player(p) { await required(host, `[data-action="player"][data-player="${p}"]`).click(); },
    async save() {
      const count = writes.length;
      await h.action("save");
      assert.equal(writes.length, count + 1, h.status.textContent);
      return writes.at(-1);
    },
  };
  const mount = execute(declarations("levelModeEditor.ts", ["esc", "mountLevelModeEditor"]), {
    ...domGlobals, mBtnHtml: button,
    openRecipesDialog: async ({ menu }) => { h.menu = menu; },
    confirm: message => { confirms.push(message); return h.confirmResult; },
    changeLevelMode: async (...args) => switches.push(args),
    fetchLevelModeConfig: async () => {
      reads++;
      return reads === 1 ? plain(initial) : h.readback(plain(stored));
    },
    fetchRecipeCatalog: async () => ["recipe", "other", "third"].map(guid => ({ guid, id: guid })),
    updateLevelModeConfig: async config => {
      submissions.push(config);
      writes.push(plain(config));
      if (h.rejectWrite) throw new Error("fixture write rejected");
      stored = plain(config);
    },
  }).exports.mountLevelModeEditor;
  await mount(host, "test", detail.levelInfoAssetPath, detail, noop, { standaloneHorde: true });
  return h;
}

function assertGroups(h, starts, ends) {
  assert.deepEqual(h.rows().map(row => Number(row.dataset.waveRow)), starts);
  assert.deepEqual(h.rows().map(row => Number(row.dataset.group)), starts.map((_, g) => g));
  assert.deepEqual(h.rows().map(row => required(row, "[data-range-end]").value), ends.map(String));
}

function assertIndependentWaves(config) {
  const players = config.hordeConfigs;
  assert.equal(new Set(players).size, 4, "player configs must be independent");
  assert.equal(new Set(players.map(p => p.waves)).size, 4, "wave lists must be independent");
  const waves = players.flatMap(p => p.waves);
  assert.equal(new Set(waves).size, waves.length, "wave objects must be independent");
  for (const key of ["recipeGuids", "enemyGuids", "spawnTimes"]) {
    assert.equal(new Set(waves.map(wave => wave[key])).size, waves.length, `${key} arrays must be independent`);
  }
  for (const player of players) {
    assert.equal(new Set(player.waves.map(wave => wave.id)).size, player.waves.length, "IDs must be unique within each player");
  }
}

test("Horde groups only consecutive strictly equal waves, ignoring IDs", async t => {
  const differences = {
    interval: { intervalSeconds: 6 },
    "recipe order": { recipeGuids: ["recipe", "recipe", "other"] },
    "recipe duplicates": { recipeGuids: ["recipe", "other"] },
    "enemy order": { enemyGuids: ["enemy", "other-enemy", "enemy"] },
    "enemy duplicates": { enemyGuids: ["enemy", "other-enemy"], spawnTimes: [0, 7] },
    "spawn order": { spawnTimes: [0, 7, 0] },
    "spawn value": { spawnTimes: [0, 0, 8] },
    "spawn length": { spawnTimes: [0, 0] },
  };
  for (const [name, change] of Object.entries(differences)) await t.test(name, async () => {
    const h = await hordeHarness([
      hordeWave("first"), hordeWave("different-id"), hordeWave("changed", change), hordeWave("nonconsecutive"),
    ]);
    assertGroups(h, [0, 2, 3], [2, 3, 4]);
    assert.equal(required(h.row(0), "[data-wave-summary]").textContent, "5 秒间隔 · 3 道菜谱 · 3 条事件");
    assert.equal(h.row(0).hasAttribute("hidden"), false);
    assert.equal(h.row(1).hasAttribute("hidden"), true);
    assert.equal(h.writes.length, 0);
  });
});

test("Horde no-op save preserves every wave, original ID, duplicate recipe and duplicate event", async () => {
  const h = await hordeHarness();
  assertGroups(h, [0, 3], [3, 4]);
  for (const p of [1, 2, 3, 0]) await h.player(p);
  const saved = await h.save();
  assert.deepEqual(saved, h.initial);
  assertIndependentWaves(h.submissions.at(-1));
  assert.equal(h.reads, 2);
  assert.equal(h.status.getAttribute("role"), "status");
  assert.match(h.status.textContent, /已保存并回读确认/);
});

test("Horde editing a range updates all its waves and leaves other groups and players independent", async () => {
  const h = await hordeHarness();
  await h.input('[data-number="wave-0"]', 12);
  await h.input('[data-recipe][value="third"]', true, h.row(0));
  await h.input('[data-enemy]', "other-enemy", required(h.row(0), '[data-event="1"]'));
  await h.input('[data-number="spawn-0-1"]', 9);
  await h.input('[data-number="repairCost"]', 123);
  await h.action("event-add", 0);
  assert.equal(h.row(0).querySelectorAll("[data-event]").length, 4);
  await h.player(1);
  assert.equal(required(h.host, '[data-number="wave-0"]').value, "5");
  await h.player(0);
  const saved = await h.save();
  const expected = hordeWave("unused", {
    intervalSeconds: 12, recipeGuids: ["recipe", "other", "recipe", "third"],
    enemyGuids: ["enemy", "other-enemy", "other-enemy", "enemy"], spawnTimes: [0, 9, 7, 7],
  });
  for (const [i, wave] of saved.hordeConfigs[0].waves.slice(0, 3).entries()) {
    assert.deepEqual(wave, { ...expected, id: `wave_${i + 1}` });
  }
  assert.equal(saved.hordeConfigs[0].targetRepairCostMax, 123);
  assert.deepEqual(saved.hordeConfigs[0].waves[3], h.initial.hordeConfigs[0].waves[3]);
  assert.deepEqual(saved.hordeConfigs.slice(1), h.initial.hordeConfigs.slice(1));
  assertIndependentWaves(h.submissions.at(-1));
});

test("Horde splits an absolute middle wave into before/single/after and retains edits across player switches", async () => {
  const waves = [hordeWave("lead", { intervalSeconds: 20 }), ...[1, 2, 3, 4, 5].map(i => hordeWave(`repeat_${i}`))];
  const h = await hordeHarness(waves);
  assertGroups(h, [0, 1], [1, 6]);
  await h.input('[data-split-wave="1"]', 4);
  await h.action("group-split", 1);
  assertGroups(h, [0, 1, 3, 4], [1, 3, 4, 6]);
  assert.deepEqual(h.rows().map(row => row.hasAttribute("hidden")), [true, true, false, true]);
  assert.equal(required(h.row(2), '[data-action="group-split"]').disabled, true);
  await h.input('[data-number="wave-3"]', 33);
  await h.input('[data-recipe][value="other"]', false, h.row(2));
  await h.input('[data-number="spawn-3-0"]', 11);
  await required(h.row(2), '[data-action="event-remove"][data-index="1"]').click();
  for (const p of [1, 3, 2, 0]) await h.player(p);
  assertGroups(h, [0, 1, 3, 4], [1, 3, 4, 6]);
  assert.equal(required(h.row(2), '[data-number="wave-3"]').value, "33");
  const saved = await h.save();
  const expected = plain(waves);
  expected[3] = hordeWave("repeat_3", {
    intervalSeconds: 33, recipeGuids: ["recipe", "recipe"],
    enemyGuids: ["enemy", "other-enemy"], spawnTimes: [11, 7],
  });
  assert.deepEqual(saved.hordeConfigs[0].waves, expected);
  assert.deepEqual(saved.hordeConfigs.slice(1), h.initial.hordeConfigs.slice(1));
  assertIndependentWaves(h.submissions.at(-1));
});

test("Horde resize, copy, move and remove preserve IDs and ordered full waves", async () => {
  const h = await hordeHarness();
  const ids = async expected => {
    const saved = await h.save();
    assert.deepEqual(saved.hordeConfigs[0].waves.map(wave => wave.id), expected);
    assert.deepEqual(saved.hordeConfigs.slice(1), h.initial.hordeConfigs.slice(1));
    assertIndependentWaves(h.submissions.at(-1));
    return saved.hordeConfigs[0].waves;
  };
  h.confirmResult = false;
  await h.input('[data-range-end="0"]', 5);
  await h.action("group-resize", 0);
  assertGroups(h, [0, 3], [5, 4]); // Cancel leaves the typed proposal, not an applied range.
  await ids(["wave_1", "wave_2", "wave_3", "wave_4"]);
  h.confirmResult = true;
  await h.action("group-resize", 0);
  assertGroups(h, [0, 5], [5, 6]);
  let waves = await ids(["wave_1", "wave_2", "wave_3", "wave_5", "wave_6", "wave_4"]);
  assert.deepEqual(waves.slice(3, 5), [hordeWave("wave_5"), hordeWave("wave_6")]);
  await h.input('[data-range-end="0"]', 2);
  await h.action("group-resize", 0);
  assertGroups(h, [0, 2], [2, 3]);
  await ids(["wave_1", "wave_2", "wave_4"]);
  await h.action("group-copy", 0);
  assertGroups(h, [0, 2, 4], [2, 4, 5]);
  await ids(["wave_1", "wave_2", "wave_3", "wave_5", "wave_4"]);
  await h.input('[data-number="wave-2"]', 17);
  await h.input('[data-number="spawn-2-0"]', 6);
  await h.action("group-down", 1);
  assertGroups(h, [0, 2, 3], [2, 3, 5]);
  waves = await ids(["wave_1", "wave_2", "wave_4", "wave_3", "wave_5"]);
  assert.deepEqual(waves.slice(0, 2), h.initial.hordeConfigs[0].waves.slice(0, 2));
  assert.deepEqual(waves.slice(3).map(wave => wave.intervalSeconds), [17, 17]);
  assert.deepEqual(waves.slice(3).map(wave => wave.spawnTimes), [[6, 0, 7], [6, 0, 7]]);
  await h.action("group-up", 2);
  await ids(["wave_1", "wave_2", "wave_3", "wave_5", "wave_4"]);
  h.confirmResult = false;
  await h.action("group-remove", 1);
  await ids(["wave_1", "wave_2", "wave_3", "wave_5", "wave_4"]);
  h.confirmResult = true;
  await h.action("group-remove", 1);
  assertGroups(h, [0, 2], [2, 3]);
  await ids(["wave_1", "wave_2", "wave_4"]);
  await h.action("group-remove", 1);
  assertGroups(h, [0], [2]);
  assert.equal(required(h.row(0), '[data-action="group-up"]').disabled, true);
  assert.equal(required(h.row(0), '[data-action="group-down"]').disabled, true);
  assert.equal(required(h.row(0), '[data-action="group-remove"]').disabled, true);
  await h.action("group-remove", 0);
  await ids(["wave_1", "wave_2"]);
  assert.equal(h.confirms.length, 6, "resize/remove require confirmation, copy and move do not");
});

test("Horde adding a multi-wave group and copying players keeps group boundaries and independent drafts", async () => {
  const h = await hordeHarness();
  await h.input("[data-new-end]", 7);
  await h.action("wave-add");
  assertGroups(h, [0, 3, 4], [3, 4, 7]);
  await h.input('[data-recipe][value="third"]', true, h.row(2));
  await h.action("event-add", 2);
  await h.input('[data-number="spawn-4-0"]', 8);
  await h.input('[data-number="repairCost"]', 321);
  await h.action("player-copy");
  assert.match(h.status.textContent, /先选择/);
  assert.equal(h.confirms.length, 0);
  await h.input('[data-copy-player="1"]', true);
  await h.input('[data-copy-player="3"]', true);
  h.confirmResult = false;
  await h.action("player-copy");
  await h.player(1);
  assertGroups(h, [0, 3], [3, 4]);
  await h.player(0);
  await h.input('[data-copy-player="1"]', true);
  await h.input('[data-copy-player="3"]', true);
  h.confirmResult = true;
  await h.action("player-copy");
  const copied = await h.save();
  assert.deepEqual(copied.hordeConfigs[0], copied.hordeConfigs[1]);
  assert.deepEqual(copied.hordeConfigs[0], copied.hordeConfigs[3]);
  assert.deepEqual(copied.hordeConfigs[2], h.initial.hordeConfigs[2]);
  assert.deepEqual(copied.hordeConfigs[0].waves.slice(4), [5, 6, 7].map(i => hordeWave(`wave_${i}`, {
    recipeGuids: ["third"], enemyGuids: ["enemy"], spawnTimes: [8],
  })));
  assertIndependentWaves(h.submissions.at(-1));
  await h.player(1);
  assertGroups(h, [0, 3, 4], [3, 4, 7]);
  await h.input('[data-split-wave="2"]', 6);
  await h.action("group-split", 2);
  await h.input('[data-number="wave-5"]', 44);
  await h.input('[data-recipe][value="recipe"]', true, h.row(3));
  await h.input('[data-number="spawn-5-0"]', 19);
  await h.player(3);
  assertGroups(h, [0, 3, 4], [3, 4, 7]);
  assert.equal(required(h.row(2), '[data-number="wave-4"]').value, "5");
  await h.player(1);
  assertGroups(h, [0, 3, 4, 5, 6], [3, 4, 5, 6, 7]);
  const saved = await h.save();
  assert.deepEqual(saved.hordeConfigs[0], copied.hordeConfigs[0]);
  assert.deepEqual(saved.hordeConfigs[3], copied.hordeConfigs[3]);
  assert.deepEqual(saved.hordeConfigs[2], h.initial.hordeConfigs[2]);
  const expected = plain(copied.hordeConfigs[1]);
  expected.waves[5].intervalSeconds = 44;
  expected.waves[5].recipeGuids = ["third", "recipe"];
  expected.waves[5].spawnTimes = [19];
  assert.deepEqual(saved.hordeConfigs[1], expected);
  assertIndependentWaves(h.submissions.at(-1));
});

test("Horde rejects invalid range, split and new-group endpoints without changing waves", async () => {
  const h = await hordeHarness();
  for (const [selector, command, g, values] of [
    ['[data-range-end="1"]', "group-resize", 1, ["", "0", "3", "4.5", "129", "NaN", "Infinity", "abc", "-1"]],
    ['[data-split-wave="0"]', "group-split", 0, ["", "0", "4", "2.5", "129", "NaN", "Infinity", "abc", "-1"]],
    ["[data-new-end]", "wave-add", undefined, ["", "0", "4", "5.5", "129", "NaN", "Infinity", "abc", "-1"]],
  ]) {
    for (const value of values) {
      await h.input(selector, value);
      await h.action(command, g);
      assert.equal(h.status.getAttribute("role"), "alert", `${command}: ${JSON.stringify(value)}`);
      assert.deepEqual(h.rows().map(row => row.dataset.waveRow), ["0", "3"]);
      assert.equal(h.confirms.length, 0, "invalid input must fail before confirmation");
      assert.deepEqual(await h.save(), h.initial, `${command}: ${JSON.stringify(value)} must not mutate waves`);
    }
  }
  await h.input('[data-range-end="0"]', 3);
  await h.action("group-resize", 0);
  assert.match(h.status.textContent, /范围没有变化/);
  assert.equal(h.confirms.length, 0);
});

test("Horde enforces the 128-wave limit for resize, copy and add", async () => {
  const h = await hordeHarness(Array.from({ length: 127 }, (_, i) => hordeWave(`original_${i}`, i === 126 ? { intervalSeconds: 20 } : {})));
  assertGroups(h, [0, 126], [126, 127]);
  assert.equal(required(h.row(0), '[data-action="group-copy"]').disabled, true);
  await h.input('[data-range-end="0"]', 128);
  await h.action("group-resize", 0);
  assert.equal(h.status.getAttribute("role"), "alert");
  assert.equal(h.confirms.length, 0);
  await h.input('[data-range-end="0"]', 127);
  await h.action("group-resize", 0);
  assertGroups(h, [0, 127], [127, 128]);
  const full = await h.save();
  assert.equal(full.hordeConfigs[0].waves.length, 128);
  assert.deepEqual(full.hordeConfigs[0].waves.slice(0, 126), h.initial.hordeConfigs[0].waves.slice(0, 126));
  assert.deepEqual(full.hordeConfigs[0].waves[126], hordeWave("wave_1"));
  assert.deepEqual(full.hordeConfigs[0].waves[127], h.initial.hordeConfigs[0].waves[126]);
  assert.equal(required(h.host, '[data-action="wave-add"]').disabled, true);
  assert.equal(required(h.row(1), '[data-action="group-copy"]').disabled, true);
  await h.action("wave-add");
  await h.action("group-copy", 1);
  assert.deepEqual(await h.save(), full);
  await h.input('[data-range-end="1"]', 129);
  await h.action("group-resize", 1);
  assert.equal(h.status.getAttribute("role"), "alert");
  assert.equal(h.confirms.length, 1);
  await h.action("group-remove", 1);
  await h.input("[data-new-end]", 128);
  await h.action("wave-add");
  assertGroups(h, [0, 127], [127, 128]);
  await h.input('[data-recipe][value="recipe"]', true, h.row(1));
  await h.action("event-add", 1);
  const added = await h.save();
  assert.equal(added.hordeConfigs[0].waves.length, 128);
  assert.deepEqual(added.hordeConfigs[0].waves[127], hordeWave("wave_2", {
    recipeGuids: ["recipe"], enemyGuids: ["enemy"], spawnTimes: [0],
  }));
  assertIndependentWaves(h.submissions.at(-1));
  const copy = await hordeHarness(Array.from({ length: 127 }, (_, i) => hordeWave(`copy_${i}`, i === 126 ? { intervalSeconds: 20 } : {})));
  await copy.action("group-copy", 1);
  assertGroups(copy, [0, 126, 127], [126, 127, 128]);
  const copied = await copy.save();
  assert.deepEqual(copied.hordeConfigs[0].waves[127], hordeWave("wave_1", { intervalSeconds: 20 }));
  assertIndependentWaves(copy.submissions.at(-1));
});

test("Horde failed writes and mismatched readbacks retain split drafts and allow an exact retry", async t => {
  for (const failure of ["write", "readback"]) await t.test(failure, async () => {
    const h = await hordeHarness();
    await h.input('[data-split-wave="0"]', 2);
    await h.action("group-split", 0);
    await h.input('[data-number="wave-1"]', 29);
    await h.input('[data-number="spawn-1-1"]', 13);
    await h.input('[data-recipe][value="third"]', true, h.row(1));
    h.rejectWrite = failure === "write";
    h.readback = value => { value.hordeConfigs[0].waves[1].id = "unexpected-readback-id"; return value; };
    const attempted = await h.save();
    assert.equal(h.status.getAttribute("role"), "alert");
    assert.match(h.status.textContent, failure === "write" ? /fixture write rejected/ : /回读不一致/);
    assert.match(h.status.textContent, /当前编辑已保留/);
    assert.equal(h.reads, failure === "write" ? 1 : 2);
    assert.equal(required(h.host, "[data-mode-fields]").disabled, false);
    await h.input("[data-mode-target]", "Campaign");
    await required(h.host, "[data-mode-switch]").click();
    assert.equal(h.confirms.length, 0, "failed save must leave draft dirty");
    assert.equal(h.switches.length, 0);
    for (const p of [1, 0]) await h.player(p);
    assertGroups(h, [0, 1, 2, 3], [1, 2, 3, 4]);
    assert.equal(required(h.row(1), '[data-number="wave-1"]').value, "29");
    assert.equal(required(h.row(1), '[data-number="spawn-1-1"]').value, "13");
    await required(h.row(1), '[data-action="menu-edit"]').click();
    assert.equal(h.menu.recipeGuids.includes("third"), true);
    h.rejectWrite = false;
    h.readback = value => value;
    assert.deepEqual(await h.save(), attempted);
    assert.equal(h.status.getAttribute("role"), "status");
    assert.match(h.status.textContent, /已保存并回读确认/);
    assertIndependentWaves(h.submissions.at(-1));
    assert.deepEqual(h.writes.at(-1).hordeConfigs.slice(1), h.initial.hordeConfigs.slice(1));
    await required(h.host, "[data-mode-switch]").click();
    assert.equal(h.confirms.length, 1, "successful retry clears dirty state");
    assert.deepEqual(h.switches, [[h.detail.levelInfoAssetPath, "Campaign", false]]);
  });
});

test("actual config modal mounts mode editor and routes tabs/footer saves", async () => {
  let layoutDirty = false;
  const sceneConfig = { partLevel: { canEdit: true }, isLayoutDirty: () => layoutDirty };
  const h = modalHarness({ sceneConfig });
  await h.open();
  assert.equal(h.mounts.length, 1);
  const [host, set, asset, detail, refresh, options] = h.mounts[0].args;
  assert.equal(host, required(h.document, "#cfg-mode-pane"));
  assert.equal(host.parentElement.dataset.lpane, "mode");
  assert.equal(set, "test");
  assert.equal(asset, h.detail.levelInfoAssetPath);
  assert.equal(detail, h.detail);
  assert.equal(typeof refresh, "function");
  assert.equal(options.isLayoutDirty(), false);
  layoutDirty = true;
  assert.equal(options.isLayoutDirty(), true, "mode callback reads current canvas dirty state");
  layoutDirty = false;
  const ok = required(h.document, "[data-ok]");
  assert.equal(required(h.document, ".cfg-ltab-btn.active").dataset.ltab, "score");
  assert.equal(ok.style.display, "");
  for (const name of ["mode", "score", "env", "part", "shot", "audio", "mode"]) {
    await tab(h, name);
    assert.equal(ok.style.display, ["mode", "shot"].includes(name) ? "none" : "");
    if (name === "mode") {
      const before = [h.events.length, h.writes.length];
      await ok.click(); // Programmatic click must also be guarded while hidden.
      assert.deepEqual([h.events.length, h.writes.length], before);
    }
    if (name === "audio") {
      await ok.click();
      assert.deepEqual(h.events.at(-1), ["audio-save", false]);
      assert.equal(h.writes.length, 0);
    }
  }
  await tab(h, "score");
  required(h.document, "#cfg-minOrderCount").value = "3";
  await ok.click();
  assert.deepEqual(h.writes.map(([kind]) => kind), ["config", "info"]);
  assert.equal(h.writes[1][1].minOrderCount, 3);
  assert.deepEqual(Object.keys(h.writes[0][1]), ["assetPath", "config_1p", "config_2p", "config_3p", "config_4p"]);
  assert(h.events.includes("close"));
  assert.equal(h.events.at(-1), "saved");
});

test("Campaign score save preserves scripted drafts while close and mode guards remain active", async () => {
  const h = modalHarness(); await h.open();
  const pane = required(h.document, "#cfg-scripted-pane");
  pane.setAttribute("data-dirty", "1");
  required(h.document, "#cfg-1p-roundTime").value = "307";
  assert.equal(h.mounts[0].args[5].isLayoutDirty(), true);
  await required(h.document, "[data-ok]").click();
  await required(h.document, "[data-cancel]").click();
  h.tryClose();
  assert.deepEqual(h.writes.map(([kind]) => kind), ["config", "info"]);
  assert.equal(h.detail.configs[0].roundTime, 307, "parent detail receives saved configuration while draft stays mounted");
  assert.equal(pane.dataset.dirty, "1"); assert(!h.events.includes("close"));
  assert.match(h.events.at(-1)[1], /未保存草稿/);
  pane.setAttribute("data-dirty", "0");pane.setAttribute("data-saving", "1");
  const writesBefore = h.writes.length;
  await required(h.document, "[data-ok]").click();
  assert.equal(h.writes.length, writesBefore, "concurrent sequence save remains serialized");
  h.tryClose(); assert(!h.events.includes("close"));
  assert.equal(h.mounts[0].args[5].isLayoutDirty(), true);
  pane.setAttribute("data-saving", "0");h.tryClose();assert(h.events.includes("close"));
});

test("Campaign saves exact integer scores without ordering or multiples-of-five restrictions", async () => {
  const h = modalHarness(); await h.open();
  for (const [index, field] of ["oneStarScore", "twoStarScore", "threeStarScore", "fourStarScore"].entries()) {
    const input = required(h.document, `#cfg-1p-${field}`);
    input.value = String([123, 0, -7, 51][index]);
    await input.dispatch("change");
    assert.equal(input.value, String([123, 0, -7, 51][index]));
  }
  await required(h.document, "[data-ok]").click();
  const config = h.writes[0][1].config_1p;
  assert.deepEqual([config.oneStarScore, config.twoStarScore, config.threeStarScore, config.fourStarScore], [123, 0, -7, 51]);
  assert.equal(Object.hasOwn(config, "scriptedRecipes"), false);
  assert(h.events.includes("close"));
});

test("missing Campaign player uses playable rhythm defaults when only scores are edited", async () => {
  const h = modalHarness();
  h.detail.configs[0] = { exists: false, orderLifeTime: 0, timeBetweenOrders: 0, plateReturnTime: 0, roundTime: 0, survivalTimeMultiplier: 0 };
  await h.open();
  required(h.document, "#cfg-1p-oneStarScore").value = "123";
  await required(h.document, "[data-ok]").click();
  const saved = h.writes[0][1].config_1p;
  assert.deepEqual([saved.orderLifeTime, saved.timeBetweenOrders, saved.plateReturnTime, saved.roundTime, saved.survivalTimeMultiplier], [181, 10, 10, 240, 1]);
  assert.equal(h.detail.configs[0].oneStarScore, 123);
});

test("config rejection never posts info; info failure reports partial state and reads back without closing", async () => {
  for (const failed of ["config", "info"]) {
    const calls = []; let reads = 0;
    const h = modalHarness({ saveApi: {
      updateLevelConfig: async () => { calls.push("config"); if(failed === "config") throw new Error("bad order_seq"); },
      updateLevelInfo: async () => { calls.push("info"); throw new Error("grid unavailable"); },
      fetchLevelDetail: async () => { reads++; return detailFixture(); },
    } });
    await h.open();await required(h.document, "[data-ok]").click();
    assert.deepEqual(calls, failed === "config" ? ["config"] : ["config", "info"]);
    assert.equal(reads, failed === "config" ? 1 : 2);assert(!h.events.includes("close"));
    assert.match(h.events.at(-1)[1], failed === "config" ? /基础配置尚未提交/ : /人数配置已保存/);
    assert.match(h.events.at(-1)[1], /当前读回/);
  }
});

test("initialTab mode activates actual click handler; native callback awaits reload before onSaved", async () => {
  const order = [];
  let finishReload;
  const reload = new Promise(resolve => { finishReload = resolve; });
  const h = modalHarness({ initialTab: "mode", sceneConfig: { onNativeModeChanged: async () => {
    order.push("reload-start"); await reload; order.push("reload-done");
  } } });
  await h.open();
  assert.equal(required(h.document, ".cfg-ltab-btn.active").dataset.ltab, "mode");
  assert.equal(required(h.document, '[data-lpane="mode"]').style.display, "");
  assert.equal(required(h.document, "[data-ok]").style.display, "none");
  const pending = h.mounts[0].args[4]();
  assert.deepEqual(h.events, ["close"]);
  assert.deepEqual(order, ["reload-start"]);
  finishReload();
  await pending;
  assert.deepEqual(order, ["reload-start", "reload-done"]);
  assert.deepEqual(h.events, ["close", "saved"]);
});

test("manage btn-level-mode invokes shared modal directly with initialTab mode", async () => {
  const document = new Element("document");
  document.innerHTML = '<button id="btn-level-mode"></button><button id="btn-level-config"></button>';
  const calls = [];
  const renders = [];
  const app = {};
  const detail = detailFixture();
  const context = execute(`${declarations("levels.ts", ["wireDetailActions"])}\nexports.wireDetailActions = wireDetailActions;`, {
    document, wireSummaryBgPane: noop,
    openConfigTabsModal: (...args) => { calls.push(args); return Promise.resolve(); },
    renderLevelDetail: (...args) => renders.push(args),
    api: { fetchLayout: () => assert.fail("mode shortcut must not fetch layout first") },
  });
  context.exports.wireDetailActions(app, "test", "level.asset", detail);
  await required(document, "#btn-level-mode").click();
  assert.equal(calls.length, 1);
  assert.equal(calls[0][0], detail);
  assert.equal(calls[0][1], "test");
  assert.equal(calls[0][3], undefined);
  assert.equal(calls[0][4], "mode");
  calls[0][2]();
  assert.deepEqual(renders, [[app, "test", "level.asset"]]);
});

test("editor/init registration forwards live S.dirty and reloads current scene", async () => {
  const document = new Element("document");
  document.innerHTML = '<button id="btn-level-config"></button>';
  const S = { dirty: false, scenePath: "scene-a", currentLevelSet: "test" };
  const calls = [];
  const reloads = [];
  const detail = detailFixture();
  execute(configRegistration(), {
    document, S, withLevelDetail: async callback => callback(detail),
    openConfigTabsModal: (...args) => { calls.push(args); return Promise.resolve(); },
    loadScene: async scene => reloads.push(scene),
    partLevelActive: () => false, layoutThemeSignals: noop,
  });
  await required(document, "#btn-level-config").click();
  assert.equal(calls.length, 1);
  assert.equal(calls[0][0], detail);
  assert.equal(calls[0][1], "test");
  const options = calls[0][3];
  assert.equal(options.isLayoutDirty(), false);
  S.dirty = true;
  assert.equal(options.isLayoutDirty(), true);
  S.dirty = false;
  assert.equal(options.isLayoutDirty(), false);
  S.scenePath = "scene-b";
  await options.onNativeModeChanged();
  S.scenePath = null;
  await options.onNativeModeChanged();
  assert.deepEqual(reloads, ["scene-b", ""]);
});

test("nested mode editor blocks switching for sibling tab inputs, checkboxes and live canvas dirty", async () => {
  const S = { dirty: false };
  const h = modalHarness({ realMode: true, initialTab: "mode", sceneConfig: {
    isLayoutDirty: () => S.dirty, partLevel: { canEdit: true },
  } });
  await h.open();
  const host = required(h.document, "#cfg-mode-pane");
  assert.notEqual(host.parentElement, host.closest(".modal-body"), "fixture must expose parentElement-only regression");
  const target = required(host, "[data-mode-target]");
  const switchButton = required(host, "[data-mode-switch]");
  assert.equal(switchButton.disabled, true);
  target.value = "Dynamic";
  await target.dispatch("change");
  assert.equal(switchButton.disabled, false);
  for (const selector of ["#cfg-minOrderCount", "#cfg-1p-oneStarScore", "#cfg-env-fixture", "#cfg-part-fixture", "#cfg-env-check"]) {
    const input = required(h.document, selector);
    const original = input.type === "checkbox" ? input.checked : input.value;
    if (input.type === "checkbox") input.checked = !original; else input.value = `${original}1`;
    await switchButton.click();
    assert.equal(h.confirms, 0, `dirty ${selector} must block before confirmation`);
    assert.equal(h.events.length, 0, `dirty ${selector} must not reach API/reload`);
    assert.equal(required(host, "[data-switch-status]").getAttribute("role"), "alert");
    if (input.type === "checkbox") input.checked = original; else input.value = original;
  }
  S.dirty = true;
  await switchButton.click();
  assert.equal(h.confirms, 0);
  assert.equal(h.events.length, 0);
  S.dirty = false;
  required(host, "[data-mode-convert]").checked = true;
  await switchButton.click();
  assert.equal(h.confirms, 1);
  assert.deepEqual(h.events, [["switch", h.detail.levelInfoAssetPath, "Dynamic", true], "close", "saved"]);
  assert.equal(switchButton.disabled, false);
  assert.equal(required(h.document, "#cfg-minOrderCount").disabled, false);
});

test("actual Dynamic mode save handles native null Horde data, round-trips and resets dirty baseline", async () => {
  let stored = {
    gameMode: "Dynamic", assetPath: detailFixture().levelInfoAssetPath,
    minOrderCount: 2, maxOrderCount: 5, targetHealth: 100, kitchenHealth: 100,
    targetRepairSpeed: 1, targetRepairThreshold: 1,
    phases: [1, 2].map(i => ({ id: `phase_${i}`, durationSeconds: 240, recipeGuids: ["recipe"] })),
    hordeConfigs: null, enemies: [],
  };
  const writes = [];
  const h = modalHarness({ realMode: true, gameMode: "Dynamic", initialTab: "mode", modeApi: {
    fetchLevelModeConfig: async () => plain(stored),
    updateLevelModeConfig: async config => { stored = plain(config); writes.push(["mode", plain(config)]); },
  } });
  await h.open();
  const host = required(h.document, "#cfg-mode-pane");
  const min = required(h.document, "#cfg-minOrderCount");
  const max = required(h.document, "#cfg-maxOrderCount");
  const duration = required(host, '[data-number="phase-0"]');
  duration.value = "300";
  await duration.dispatch("input");
  const target = required(host, "[data-mode-target]");
  target.value = "Campaign";
  await target.dispatch("change");
  await required(host, "[data-mode-switch]").click();
  assert.equal(h.confirms, 0, "mode's own unsaved input must block independently of sibling inputs");
  min.value = "3";
  max.value = "6";
  await required(host, '[data-action="save"]').click();
  assert.equal(writes.length, 1, required(host, "[data-mode-status]").textContent);
  assert.equal(writes[0][0], "mode");
  assert.equal(writes[0][1].minOrderCount, 3);
  assert.equal(writes[0][1].maxOrderCount, 6);
  assert.equal(writes[0][1].phases[0].durationSeconds, 300);
  assert.equal(writes[0][1].hordeConfigs, null);
  assert.equal(h.detail.minOrderCount, 3);
  assert.equal(h.detail.maxOrderCount, 6);
  assert.equal(required(host, "[data-mode-status]").getAttribute("role"), "status");
  assert.equal(required(h.document, "[data-ok]").style.display, "none");
  assert.equal(h.events.length, 0, "mode config save keeps modal open without native-mode reload callback");
  await required(host, "[data-mode-switch]").click();
  assert.equal(h.confirms, 1, "successful dedicated save clears mode dirty and saved order-count baseline");
  assert.deepEqual(h.events, [["switch", h.detail.levelInfoAssetPath, "Campaign", false], "close", "saved"]);
});

test("mode switch also blocks unsaved controls mounted asynchronously in the audio tab", async () => {
  const h = modalHarness({ realMode: true });
  await h.open();
  await tab(h, "audio");
  required(h.document, "#cfg-audio-fixture").value = "edited";
  await tab(h, "mode");
  const host = required(h.document, "#cfg-mode-pane");
  const target = required(host, "[data-mode-target]");
  target.value = "Dynamic";
  await target.dispatch("change");
  await required(host, "[data-mode-switch]").click();
  assert.equal(h.confirms, 0, "unsaved audio select must block before confirmation, even when mounted after the mode editor");
  assert.equal(h.events.length, 0, "must not switch/reload and discard unsaved audio edits");
});

test("mode save tolerates float32 readback only for repair floats", async () => {
  for (const gameMode of ["Dynamic", "Horde"]) {
  for (const mismatch of [null, "json7", "float", "count", "phase", "missing", "nonfinite"]) {
    let stored;
    let reads = 0;
    const h = modalHarness({ realMode: true, gameMode, initialTab: "mode", modeApi: {
      fetchLevelModeConfig: async () => {
        if (!reads++) return {
          gameMode, assetPath: detailFixture().levelInfoAssetPath,
          minOrderCount: 2, maxOrderCount: 5, targetHealth: 100, kitchenHealth: 100,
          targetRepairSpeed: 0.11111115, targetRepairThreshold: 999999.9,
          phases: gameMode === "Dynamic" ? [1, 2].map(i => ({ id: `phase_${i}`, durationSeconds: 240, recipeGuids: ["recipe"] })) : [],
          hordeConfigs: gameMode === "Horde" ? Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100, waves: [{
            id: "wave_1", intervalSeconds: 5, recipeGuids: ["recipe"], enemyGuids: ["enemy", "enemy"], spawnTimes: [0, 0],
          }] })) : [], enemies: [{ guid: "enemy", id: "enemy" }],
        };
        const saved = plain(stored);
        saved.targetRepairSpeed = Math.fround(saved.targetRepairSpeed);
        saved.targetRepairThreshold = Math.fround(saved.targetRepairThreshold);
        if (mismatch === "json7") saved.targetRepairSpeed = Number(saved.targetRepairSpeed.toPrecision(7));
        if (mismatch === "float") saved.targetRepairSpeed += 0.001;
        if (mismatch === "count") saved.targetHealth++;
        if (mismatch === "phase") {
          if (gameMode === "Dynamic") saved.phases[0].durationSeconds += 0.000001;
          else saved.hordeConfigs[0].waves[0].spawnTimes[0] += 0.000001;
        }
        if (mismatch === "missing") delete saved.targetRepairSpeed;
        if (mismatch === "nonfinite") saved.targetRepairSpeed = NaN;
        return saved;
      },
      updateLevelModeConfig: async config => { stored = plain(config); },
    } });
    await h.open();
    const host = required(h.document, "#cfg-mode-pane");
    await required(host, '[data-action="save"]').click();
    assert(stored, "actual save handler submitted config");
    assert.equal(required(host, "[data-mode-status]").getAttribute("role"), mismatch && mismatch !== "json7" ? "alert" : "status", `${gameMode}: ${mismatch}`);
  }
  }
});
