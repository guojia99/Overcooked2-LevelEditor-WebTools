// Uses the real Horde modal and original recipe dialog against local API fixtures.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
import { createServer } from "vite";

const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || "playwright");
const root = fileURLToPath(new URL("../", import.meta.url));
const { recipes: core } = JSON.parse(await readFile(new URL("../public/recipes/core.json", import.meta.url), "utf8"));
const recipes = core.filter(r => !r.intermediate).slice(0, 15);
const first = recipes[0];
const added = recipes.find(r => r.type !== "salad") || recipes[1];
const custom = { ...added, id: "Fixture_Custom", guid: "custom-recipe", nameZh: "本关测试菜谱", isCustom: true,
  group: "levelset", assetPath: "Assets/LevelSets/fixture/custom_recipes/custom.asset" };
recipes.push(custom);
const sceneAssetPath = "Assets/LevelSets/fixture/scenes/horde.unity";
const levelInfoAssetPath = "Assets/LevelSets/fixture/data/horde/LevelInfo.asset";
const doors = ['Design/Window A', 'Design/Window B', 'Design/Window C', 'Design/Window D', 'Design/Super'];
const freshConfig = () => ({ assetPath: levelInfoAssetPath, gameMode: "Horde", minOrderCount: 1, maxOrderCount: 3,
  targetHealth: 100, kitchenHealth: 200, targetRepairSpeed: 2, targetRepairThreshold: 10,
  phases: [], enemies: [{ guid: "apple", id: "unbread_c", nameZh: "苹果" }, { guid: "biscuit", id: "unbread_a", nameZh: "饼干" }],
  hordeConfigs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100, waves: [1, 2].map(i => ({
    id: `wave_${i}`, intervalSeconds: 5, recipeGuids: [first.guid, first.guid],
    enemyGuids: ["biscuit", "apple"], spawnTimes: [0, 0],
  })) })),
});
let config = freshConfig();
let writes = [];
let rejectWrite = false;
let corruptReadback = false;
let writeDelay = 0;
let rejectDoors = false;
let allowClose = true;
const unexpected = [];
const html = `<!doctype html><html data-theme="black-gold"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<link rel="icon" href="data:,"><link rel="stylesheet" href="/src/styles/tokens.css"><link rel="stylesheet" href="/src/style.css"></head>
<body><button id="horde">Horde 编辑器</button><button id="normal">原菜谱弹窗</button><div id="app"></div>
<script type="module">
import { openHordeEditorDialog } from '/src/hordeEditor.ts';
import { openRecipesDialog } from '/src/editor/ui/recipesDialogs.ts';
import { mountLevelModeEditor } from '/src/levelModeEditor.ts';
import { closeModal } from '/src/modals.ts';
import { S } from '/src/editor/state.ts';
const detail = ${JSON.stringify({ gameMode: "Horde", sceneAssetPath, levelInfoAssetPath,
  levelName: "Horde fixture", levelNameZH: "敌群测试", minOrderCount: 1, maxOrderCount: 3,
  configs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100 })) })};
S.scenePath = ${JSON.stringify(sceneAssetPath)}; S.currentLevelSet = 'fixture';
document.querySelector('#horde').onclick = () => openHordeEditorDialog(detail, 'fixture');
document.querySelector('#normal').onclick = () => openRecipesDialog();
window.diag = { S, detail, closeModal, mountLevelModeEditor };
</script></body></html>`;
const server = await createServer({ root, configFile: false, server: { host: "127.0.0.1", port: 0 },
  plugins: [{ name: "horde-editor-fixture", configureServer(server) {
    server.middlewares.use(async (req, res, next) => {
      const url = new URL(req.url, "http://fixture");
      if (url.pathname === "/fixture.html") { res.setHeader("content-type", "text/html"); return res.end(await server.transformIndexHtml(req.url, html)); }
      if (!url.pathname.startsWith("/api/")) return next();
      res.setHeader("content-type", "application/json");
      if (url.pathname === "/api/health") return res.end('{"recipeApi":true}');
      if (url.pathname === "/api/recipes") return res.end(JSON.stringify({ recipes }));
      if (url.pathname === "/api/level-recipes" && req.method === "GET") return res.end(JSON.stringify({ levelInfoAssetPath, levelName: "fixture", recipeGuids: [first.guid] }));
      if (url.pathname === "/api/level/optional-presets") return res.end('{"items":[]}');
      if (url.pathname === "/api/level/matchlists/suggest") return res.end('{}');
      if (url.pathname === "/api/level/order-sequence") return res.end('{"enabled":false,"endBehavior":"loop","groups":[]}');
      if (url.pathname === "/api/scene/layout") {
        if (rejectDoors) { res.statusCode = 503; return res.end('{"error":"fixture doors unavailable"}'); }
        return res.end(JSON.stringify({ sceneAssetPath, items: doors.map((hierarchyPath, i) => ({ hierarchyPath,
          prefabAssetPath: i === 4 ? 'Assets/commonW6/prefabs/horde/Service_Window_Super.prefab' : 'Assets/common04/game_environment/horde/prefabs/Service_Window.prefab', stubKind: 'ServingStation' })) }));
      }
      if (url.pathname === "/api/level/mode-config") {
        if (req.method === "POST") {
          let body = ""; for await (const chunk of req) body += chunk;
          writes.push(JSON.parse(body));
          if (rejectWrite) { res.statusCode = 400; return res.end('{"error":"fixture save failed"}'); }
          if (writeDelay) await new Promise(resolve => setTimeout(resolve, writeDelay));
          config = JSON.parse(body);
          return res.end('{"ok":true}');
        }
        return res.end(JSON.stringify(corruptReadback ? { ...config, kitchenHealth: config.kitchenHealth + 1 } : config));
      }
      unexpected.push(`${req.method} ${url.pathname}`);
      res.statusCode = 404; res.end('{"error":"unexpected request"}');
    });
  } }],
});
let browser;
try {
  await server.listen();
  browser = await chromium.launch({ channel: "chrome", headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
  const errors = [];
  await page.route('**/icons/**', route => route.fulfill({ contentType: 'image/png',
    body: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a3ioAAAAASUVORK5CYII=', 'base64') }));
  await page.route('**/api/custom-recipes/icon?**', route => route.fulfill({ contentType: 'image/png',
    body: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a3ioAAAAASUVORK5CYII=', 'base64') }));
  page.on("pageerror", e => errors.push(e.message));
  page.on("dialog", dialog => allowClose ? dialog.accept() : dialog.dismiss());
  await page.goto(`http://127.0.0.1:${server.httpServer.address().port}/fixture.html`);
  await page.waitForFunction(() => window.diag);
  const pickCustomRecipe = async () => {
    await page.locator("#rw-scope").selectOption("local");
    await page.locator("#rw-search").fill(custom.nameZh);
    await page.locator(`.rw-recipe-pick input[value="${custom.guid}"]`).check();
  };
  await page.evaluate(() => {
    window.clickedModeActions = new Set();
    document.addEventListener('click', event => {
      const button = event.target.closest?.('button[data-action]');
      if (button && !button.disabled) window.clickedModeActions.add(button.dataset.action);
    }, true);
  });
  // Baseline from the original dialog; compare actual shared DOM, including cards and filters.
  await page.locator("#normal").click();
  await page.locator("#rw-list .rw-recipe-pick").first().waitFor();
  const normal = await page.evaluate(() => ({
    toolbar: document.querySelector('.rw-toolbar').innerHTML,
    filters: document.querySelector('#rw-filters').innerHTML,
    cards: [...document.querySelectorAll('.rw-recipe-pick')].map(el => el.innerHTML.replace(/checked/g, '')),
  }));
  await page.locator("#rw-footer [data-cancel]").click();
  await page.evaluate(() => { window.diag.S.scenePath = null; window.diag.S.currentLevelSet = ''; });
  await page.locator("#horde").click();
  await page.locator("[data-action='menu-edit']").first().waitFor({ state: 'attached' });
  assert.equal(await page.locator(".horde-editor-modal").count(), 1);
  assert.equal(await page.locator(".mode-wave-card").count(), 1);
  for (const selector of ["[data-number='targetHealth']", "[data-number='minOrderCount']", "[data-super-enable]", ".mode-player-copy", ".mode-nine-preset", "[data-action='door-add']", "[data-wave-kind]", "[data-action='event-batch']"]) {
    assert.equal(await page.locator(selector).count(), 1, selector);
  }
  const section = tab => page.locator(`[data-horde-tab='${tab}']`).click();
  const waveSection = tab => page.locator(`.mode-wave-card:visible [data-wave-section='${tab}']`).click();
  const playerColors = [];
  for (let p = 0; p < 4; p++) {
    const tab = page.locator(`[data-action='player'][data-player='${p}']`);
    await tab.click();
    assert.equal(await tab.innerText(), `${p + 1}人（${p + 1}P）`);
    assert.match(await page.locator('.mode-player-context').innerText(), new RegExp(`正在编辑：${p + 1}人`));
    assert.match(await page.locator('.mode-wave-card:visible .mode-player-badge').innerText(), new RegExp(`${p + 1}P 方案`));
    const colors = await page.evaluate(() => ({
      tab: getComputedStyle(document.querySelector('.mode-player-tabs [aria-selected="true"]')).borderTopColor,
      context: getComputedStyle(document.querySelector('.mode-player-context')).borderLeftColor,
      wave: getComputedStyle(document.querySelector('.mode-wave-card:not([hidden])')).borderTopColor,
    }));
    assert.equal(colors.tab, colors.context);
    assert.equal(colors.tab, colors.wave);
    playerColors.push(colors.tab);
  }
  assert.equal(new Set(playerColors).size, 4);
  await page.locator("[data-action='player'][data-player='0']").click();
  await section('settings');
  assert.equal(await page.locator('.mode-player-tabs').isVisible(), false);
  await page.locator("[data-number='kitchenHealth']").fill("321");
  await section('waves');
  await waveSection('menu');
  await page.locator("[data-action='menu-edit']").click();
  await page.locator("#rw-list .rw-recipe-pick").first().waitFor();
  const horde = await page.evaluate(() => ({
    toolbar: document.querySelector('.rw-toolbar').innerHTML,
    filters: document.querySelector('#rw-filters').innerHTML,
    cards: [...document.querySelectorAll('.rw-recipe-pick')].map(el => el.innerHTML.replace(/checked/g, '')),
  }));
  assert.deepEqual(horde, normal);
  await pickCustomRecipe();
  await page.locator("#rw-footer [data-cancel]").click();
  assert.equal(await page.locator("[data-menu-count]").innerText(), "2");
  assert.equal(await page.locator("[data-number='kitchenHealth']").inputValue(), "321");
  await page.locator("[data-action='menu-edit']").click();
  await pickCustomRecipe();
  await page.locator(".rw-tab[data-tab='selected']").click();
  assert.match(await page.locator("#rw-content").innerText(), /本关测试菜谱/);
  await page.locator("#rw-footer [data-ok]").click();
  assert.equal(await page.locator("[data-menu-count]").innerText(), "3");
  assert.equal(writes.length, 0);
  await page.locator("[data-action='player'][data-player='1']").click();
  assert.equal(await page.locator("[data-menu-count]").innerText(), "2");
  await page.locator("[data-action='player'][data-player='0']").click();
  assert.equal(await page.locator("[data-menu-count]").innerText(), "3");
  await page.locator("[data-action='menu-edit']").click();
  await page.locator("#rw-clear-all").click();
  await page.locator("#rw-footer [data-ok]").click();
  assert.match(await page.locator("#rw-save-status").innerText(), /1–256/);
  await page.locator("#rw-footer [data-cancel]").click();
  allowClose = false;
  await page.locator(".horde-editor-modal .modal-footer [data-cancel]").click();
  assert.equal(await page.locator(".horde-editor-modal").count(), 1);
  allowClose = true;
  await section('settings');
  await page.locator("[data-number='maxOrderCount']").fill("4");
  rejectWrite = true;
  await page.locator("[data-action='save']").click();
  await page.waitForFunction(() => document.querySelector('[data-mode-status]').textContent.includes('保存失败'));
  assert.equal(await page.locator("[data-horde-editor]").getAttribute("data-dirty"), "1");
  rejectWrite = false;
  await page.locator("[data-action='save']").click();
  await page.waitForFunction(() => document.querySelector('[data-mode-status]').textContent.includes('已保存并回读确认'));
  assert.equal(config.kitchenHealth, 321);
  assert.equal(config.maxOrderCount, 4);
  for (const wave of config.hordeConfigs[0].waves) assert.deepEqual(wave.recipeGuids, [first.guid, first.guid, custom.guid]);
  assert.deepEqual(config.hordeConfigs[1].waves[0].recipeGuids, [first.guid, first.guid]);
  // Each wave gets a tab; switching any editor tab flushes the current draft.
  await section('waves');
  await waveSection('setup');
  await page.locator('[data-action="group-split-current"]').click();
  assert.equal(await page.locator('.mode-wave-tabs [role="tab"]').count(), 2);
  assert.equal(await page.locator('.mode-wave-card:visible').count(), 1);
  const eventRows = page.locator('.mode-wave-card:visible .mode-event-table tbody tr[data-event]');
  assert.equal(await eventRows.count(), 2, 'normal Horde editing uses the shared tabular wave presentation');
  await eventRows.nth(1).locator('[data-enemy]').selectOption('biscuit');
  await page.locator('[data-number="spawn-0-1"]').fill('12');
  await page.locator('[data-action="wave-tab"][data-group="1"]').click();
  await page.locator('[data-number="wave-1"]').fill('17');
  await page.locator('[data-action="wave-tab"][data-group="0"]').click();
  assert.equal(await page.locator('[data-number="wave-0"]').inputValue(), '5');
  await page.locator('[data-action="wave-tab"][data-group="0"]').focus();
  await page.keyboard.press('ArrowRight');
  assert.equal(await page.locator('[data-number="wave-1"]').inputValue(), '17');
  assert.equal(await page.locator('[data-action="wave-tab"][data-group="1"]').getAttribute('aria-selected'), 'true');
  await page.locator('[data-action="player"][data-player="1"]').click();
  await page.locator('[data-action="player"][data-player="0"]').click();
  assert.equal(await page.locator('[data-number="wave-1"]').inputValue(), '17');
  await page.locator('[data-wave-kind="1"]').selectOption('queues');
  const rows = page.locator('.mode-wave-card:visible .mode-door-table tbody [data-queue]');
  const doorRow = path => rows.filter({ has: page.locator(`[data-queue-path][value="${path}"]`) });
  assert.equal(await rows.count(), 5);
  await doorRow(doors[0]).locator('[data-number^="queue-normal"]').fill('1');
  await doorRow(doors[1]).locator('[data-number^="queue-normal"]').fill('2');
  assert.equal(await doorRow(doors[1]).locator('[data-queue-enabled]').isChecked(), true);
  await doorRow(doors[4]).locator('[data-number^="queue-normal"]').fill('0');
  await doorRow(doors[4]).locator('[data-number^="queue-super"]').fill('1');
  await doorRow(doors[2]).locator('[data-queue-enabled]').check(); // Explicit zero row is retained.
  await waveSection('preview');
  assert.match(await page.locator('.mode-wave-card:visible [data-wave-preview]').innerText(), /总怪 4/);
  await section('rules');
  await section('waves');
  await waveSection('setup');
  assert.equal(await doorRow(doors[1]).locator('[data-number^="queue-normal"]').inputValue(), '2');
  await page.locator('[data-action="save"]').click();
  await page.waitForFunction(() => document.querySelector('[data-mode-status]').textContent.includes('已保存并回读确认'));
  assert.equal(config.hordeConfigs[0].waves[1].intervalSeconds, 17);
  assert.equal(config.hordeConfigs[0].waves[0].enemyGuids[1], 'biscuit', 'individual event monster choice persists on its wave');
  assert.equal(config.hordeConfigs[0].waves[0].spawnTimes[1], 12, 'individual event time persists on its wave');
  assert.equal(config.hordeConfigs[0].waves[1].doorQueues.length, 4);
  assert.equal(config.hordeConfigs[0].waves[1].doorQueues.find(q => q.doorPath === doors[2]).normalCount, 0);
  assert.equal(config.hordeConfigs[0].waves[0].doorQueues, undefined);
  await waveSection('menu');
  for (const theme of ['black-gold', 'pink', 'sky-blue', 'white']) {
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    for (const width of [1440, 700, 390]) {
      await page.setViewportSize({ width, height: 1000 });
      assert.equal(await page.locator('.horde-editor-modal').evaluate(el => el.scrollWidth <= el.clientWidth + 1), true);
      await waveSection('setup');
      assert.equal(await page.locator('.mode-wave-card:visible .mode-table-scroll').evaluate(el => el.scrollWidth > 0 && el.getBoundingClientRect().right <= innerWidth), true);
      await waveSection('menu');
      await page.locator(".mode-wave-card:visible [data-action='menu-edit']").click();
      assert.equal(await page.locator('.rw-recipes').evaluate(el => el.scrollWidth <= el.clientWidth + 1), true);
      await page.locator('#rw-footer [data-cancel]').click();
    }
  }
  await page.locator(".horde-editor-modal .modal-footer [data-cancel]").click();
  assert.equal(await page.locator("#modal-root [role='dialog']").count(), 0);
  await page.evaluate(async () => {
    const host = document.createElement('div'); host.id = 'mode-launcher';
    document.querySelector('#app').appendChild(host);
    await window.diag.mountLevelModeEditor(host, 'fixture', window.diag.detail.levelInfoAssetPath, window.diag.detail, async () => {});
  });
  assert.equal(await page.locator('#mode-launcher [data-mode-form]').count(), 0);
  await page.locator('[data-open-horde]').click();
  await page.locator(".horde-editor-modal [data-action='menu-edit']").first().waitFor({ state: 'attached' });
  await page.locator(".horde-editor-modal .modal-footer [data-cancel]").click();
  assert.equal(await page.locator('[data-open-horde]').count(), 1);

  await page.setViewportSize({ width: 1440, height: 1000 });
  const status = page.locator('.horde-editor-modal [data-mode-status]');
  const main = page.locator('.horde-editor-modal');
  const currentWave = () => main.locator('.mode-wave-card:visible');
  const action = name => main.locator(`[data-action="${name}"]:visible`);
  const closeEditor = () => main.locator('.modal-footer [data-cancel]').click();
  const openFresh = async (value = freshConfig()) => {
    config = structuredClone(value);
    writes = [];
    await page.locator('#horde').click();
    await main.locator('[data-action="menu-edit"]').first().waitFor({ state: 'attached' });
  };
  const saveDraft = async () => {
    await action('save').click();
    await page.waitForFunction(() => document.querySelector('.horde-editor-modal [data-mode-status]')?.textContent.includes('已保存并回读确认'));
  };
  const assertVisibleError = async pattern => {
    await page.waitForFunction(() => document.querySelector('.horde-editor-modal [data-mode-status]')?.getAttribute('role') === 'alert');
    assert.match(await status.innerText(), pattern);
    assert.equal(await status.isVisible(), true);
    assert.equal(await status.evaluate(node => node.closest('[data-mode-fields]') === null), true);
    assert.equal(await action('save').isEnabled(), true);
  };

  // Save errors remain visible even when the invalid field belongs to another tab.
  await openFresh();
  await section('settings');
  await main.locator('[data-number="targetHealth"]').fill('');
  await action('save').click();
  await assertVisibleError(/保存失败/);
  for (const [width, screenshot] of [[1440, '/tmp/horde-save-error-desktop.png'], [390, '/tmp/horde-save-error-mobile.png']]) {
    await page.setViewportSize({ width, height: 1000 });
    await action('save').scrollIntoViewIfNeeded();
    for (const locator of [status, action('save')]) {
      assert.equal(await locator.evaluate(node => {
        const bounds = node.getBoundingClientRect();
        return bounds.top >= 0 && bounds.bottom <= innerHeight;
      }), true, `save action and validation feedback share the ${width}px viewport`);
    }
    await page.screenshot({ path: screenshot });
  }
  await page.setViewportSize({ width: 1440, height: 1000 });
  assert.equal(writes.length, 0, 'invalid draft is rejected before POST');
  const missingField = await main.locator('[data-number="targetHealth"]').evaluate(input => {
    const marker = document.createElement('span'); marker.id = 'missing-mode-field';
    input.replaceWith(marker);
    return input.outerHTML;
  });
  await action('save').click();
  await assertVisibleError(/保存失败/);
  assert.equal(writes.length, 0, 'draft collection errors are reported before POST');
  await page.locator('#missing-mode-field').evaluate((marker, html) => { marker.outerHTML = html; }, missingField);
  await main.locator('[data-number="targetHealth"]').fill('123');
  rejectWrite = true;
  await action('save').click();
  await assertVisibleError(/fixture save failed/);
  assert.equal(writes.length, 1);
  assert.equal(await main.locator('[data-horde-editor]').getAttribute('data-dirty'), '1');
  rejectWrite = false;
  corruptReadback = true;
  await action('save').click();
  await assertVisibleError(/回读不一致/);
  assert.equal(writes.length, 2, 'readback mismatch does not retry the write automatically');
  assert.equal(await main.locator('[data-number="targetHealth"]').inputValue(), '123');
  corruptReadback = false;
  await saveDraft();
  assert.equal(writes.length, 3);
  assert.equal(config.targetHealth, 123);
  assert.equal(await main.locator('[data-horde-editor]').getAttribute('data-dirty'), '0');
  await main.locator('[data-number="kitchenHealth"]').fill('345');
  writeDelay = 250;
  await action('save').evaluate(button => { button.click(); button.click(); });
  assert.equal(await action('save').isDisabled(), true);
  assert.equal(await action('save').innerText(), '正在保存…');
  assert.equal(await main.locator('[data-mode-form]').getAttribute('aria-busy'), 'true');
  await main.locator('.modal-footer [data-cancel]').click();
  assert.equal(await main.count(), 1, 'close is blocked while the save is pending');
  await page.waitForFunction(() => document.querySelector('.horde-editor-modal [data-mode-status]')?.textContent.includes('已保存并回读确认'));
  assert.equal(writes.length, 4, 'repeated save clicks produce one POST');
  assert.equal(config.kitchenHealth, 345);
  assert.equal(await main.locator('[data-mode-form]').getAttribute('aria-busy'), 'false');
  writeDelay = 0;
  await closeEditor();

  // Refresh failures surface in the same status area, then a successful retry restores bindings.
  await openFresh();
  await section('rules');
  rejectDoors = true;
  await action('door-refresh').click();
  await assertVisibleError(/场景门列表不可用|刷新场景门失败/);
  rejectDoors = false;
  await action('door-refresh').click();
  await page.waitForFunction(() => document.querySelector('.horde-editor-modal [data-mode-status]')?.textContent.includes('4 个普通门'));
  await section('presets');
  rejectDoors = true;
  await action('auto-door-refresh').click();
  await assertVisibleError(/场景门列表不可用|刷新场景门失败/);
  rejectDoors = false;
  await action('auto-door-refresh').click();
  await page.waitForFunction(() => document.querySelector('.horde-editor-modal [data-mode-status]')?.textContent.includes('4 个普通门'));
  await action('smart-config').click();
  await page.locator('.horde-smart-modal [data-cancel]').click();
  assert.equal(await main.count(), 1, 'smart-config cancel restores the parent editor');
  assert.equal(writes.length, 0, 'refresh and smart-config cancel do not write assets');
  await action('shared-menu-open').click();
  assert.equal(await main.locator('[data-horde-pane="menus"]').isVisible(), true);
  await action('shared-menu-edit').click();
  await page.locator('#rw-clear-all').click();
  await page.locator('#rw-footer [data-ok]').click();
  assert.match(await page.locator('#rw-save-status').innerText(), /1–256/);
  await page.locator('#rw-footer [data-cancel]').click();
  assert.equal(await main.locator('[data-shared-menu-count]').innerText(), '2', 'empty menu confirmation retains the current weighted menu');
  await action('shared-menu-edit').click();
  await pickCustomRecipe();
  await page.locator('#rw-footer [data-ok]').click();
  await action('shared-menu-apply').click();
  await saveDraft();
  for (const player of config.hordeConfigs) for (const wave of player.waves) {
    assert.deepEqual(wave.recipeGuids, [first.guid, first.guid, custom.guid], 'uniform menu preserves duplicate weights across all players and waves');
  }
  await closeEditor();

  // Event operations preserve each enemy/time pair through reordering, deletion and batching.
  await openFresh();
  await waveSection('setup');
  await action('event-add').click();
  assert.equal(await currentWave().locator('[data-event]').count(), 3);
  await currentWave().locator('[data-number="spawn-0-2"]').fill('20');
  await currentWave().locator('[data-action="event-up"][data-index="2"]').click();
  assert.equal(await currentWave().locator('[data-number="spawn-0-1"]').inputValue(), '20');
  await currentWave().locator('[data-action="event-down"][data-index="1"]').click();
  assert.equal(await currentWave().locator('[data-number="spawn-0-2"]').inputValue(), '20');
  await currentWave().locator('[data-action="event-remove"][data-index="2"]').click();
  await currentWave().locator('[data-number="batch-count-0"]').fill('2');
  await currentWave().locator('[data-number="batch-start-0"]').fill('30');
  await currentWave().locator('[data-number="batch-interval-0"]').fill('7');
  await action('event-batch').click();
  await saveDraft();
  for (const wave of config.hordeConfigs[0].waves) {
    assert.deepEqual(wave.enemyGuids, ['biscuit', 'apple', 'apple', 'apple']);
    assert.deepEqual(wave.spawnTimes, [0, 0, 30, 37]);
  }
  await currentWave().locator('[data-number="batch-count-0"]').fill('256');
  const eventWrites = writes.length;
  await action('event-batch').click();
  await assertVisibleError(/每波最多 256/);
  assert.equal(await currentWave().locator('[data-event]').count(), 4);
  assert.equal(writes.length, eventWrites);
  await closeEditor();

  // Group controls change the draft, with IDs and event/menu data checked in the saved result.
  await openFresh();
  await waveSection('manage');
  await main.locator('[data-range-end="0"]').fill('3');
  await action('group-resize').click();
  assert.match(await main.locator('.mode-player-context').innerText(), /3 波 · 1 个波次组/);
  await main.locator('[data-split-wave="0"]').fill('2');
  await action('group-split').click();
  assert.equal(await main.locator('.mode-wave-tabs [role="tab"]').count(), 3);
  await action('group-copy').click();
  assert.equal(await main.locator('.mode-wave-tabs [role="tab"]').count(), 4);
  await waveSection('setup');
  const copiedId = await currentWave().getAttribute('data-wave-row');
  await currentWave().locator(`[data-number="wave-${copiedId}"]`).fill('19');
  await waveSection('manage');
  await action('group-up').click();
  await waveSection('setup');
  assert.equal(await currentWave().locator('[data-number^="wave-"]').inputValue(), '19');
  await waveSection('manage');
  await action('group-down').click();
  await waveSection('setup');
  assert.equal(await currentWave().locator('[data-number^="wave-"]').inputValue(), '19');
  await waveSection('manage');
  await action('group-remove').click();
  assert.equal(await main.locator('.mode-wave-tabs [role="tab"]').count(), 3);
  await main.locator('[data-new-end]').fill('5');
  await action('wave-add').click();
  assert.match(await main.locator('.mode-player-context').innerText(), /5 波 · 4 个波次组/);
  await action('group-remove').click();
  await saveDraft();
  assert.equal(config.hordeConfigs[0].waves.length, 3);
  assert.equal(new Set(config.hordeConfigs[0].waves.map(wave => wave.id)).size, 3);
  for (const wave of config.hordeConfigs[0].waves) {
    assert.deepEqual(wave.recipeGuids, [first.guid, first.guid]);
    assert.deepEqual(wave.enemyGuids, ['biscuit', 'apple']);
    assert.deepEqual(wave.spawnTimes, [0, 0]);
  }
  await closeEditor();

  // Rules, player copying and the exact nine-wave preset have independent saved results.
  await openFresh();
  await section('settings');
  await main.locator('[data-super-enable]').check();
  await section('rules');
  await action('door-add').click();
  await main.locator('[data-door-choice="0"]').selectOption(doors[4]);
  await main.locator('[data-number="door-first-0"]').fill('2');
  await main.locator('[data-number="door-every-0"]').fill('3');
  await main.locator('[data-number="door-interval-0"]').fill('6');
  await action('door-add').click();
  await main.locator('[data-action="door-remove"][data-index="1"]').click();
  await main.locator('[data-number="repairCost"]').fill('222');
  await main.locator('.mode-player-copy > summary').click();
  await action('player-copy').click();
  await assertVisibleError(/请先选择/);
  await main.locator('[data-copy-player="1"]').check();
  await action('player-copy').click();
  await saveDraft();
  assert.deepEqual(config.hordeConfigs[1], config.hordeConfigs[0]);
  assert.equal(config.hordeConfigs[0].targetRepairCostMax, 222);
  assert.deepEqual(config.hordeConfigs[0].superDoorRules, [{ doorPath: doors[4], firstWave: 2, everyNWaves: 3, count: 1, intervalSeconds: 6 }]);
  assert.equal(config.hordeConfigs[2].targetRepairCostMax, 100);
  await section('presets');
  await main.locator('.mode-nine-preset > summary').click();
  await action('nine-preset').click();
  await assertVisibleError(/4 个不同/);
  for (let index = 0; index < doors.length; index++) {
    await main.locator(`[data-preset-door="${index}"]`).selectOption(doors[index]);
  }
  await action('nine-preset').click();
  assert.equal(await main.locator('.mode-wave-tabs [role="tab"]').count(), 9);
  await saveDraft();
  assert.equal(config.hordeConfigs[0].waves.length, 9);
  assert.equal(config.hordeConfigs[1].waves.length, 2, 'preset affects only the selected player');
  assert.equal(config.hordeConfigs[0].waves[8].doorQueues.reduce((sum, queue) => sum + queue.superCount, 0), 5);
  assert(config.hordeConfigs[0].waves.every(wave => wave.doorQueues.length === 5));
  await closeEditor();

  // Manual queue rows can be removed after validation errors without losing real door counts.
  await openFresh();
  await currentWave().locator('[data-wave-kind]').selectOption('queues');
  await action('queue-add').click();
  await action('queue-add').click();
  assert.equal(await action('queue-remove').count(), 2);
  await action('save').click();
  await assertVisibleError(/路径/);
  assert.equal(writes.length, 0);
  await action('queue-remove').first().click();
  assert.equal(await action('queue-remove').count(), 1, 'removing an empty manual row preserves another row with the same empty path');
  await action('queue-remove').click();
  assert.equal(await action('queue-remove').count(), 0);
  await saveDraft();
  assert.equal(config.hordeConfigs[0].waves[0].doorQueues.length, 1);
  assert.equal(config.hordeConfigs[0].waves[0].doorQueues[0].doorPath, [...doors].sort()[0]);
  await currentWave().locator('[data-wave-kind]').selectOption('random');
  // A valid single-dish opener disables the fix action. Exercise it with a two-dish opener.
  await currentWave().locator('[data-enemy]').first().selectOption('apple');
  await section('menus');
  await action('opening-fix').click();
  await saveDraft();
  for (const wave of config.hordeConfigs[0].waves) {
    assert.deepEqual(wave.doorQueues, []);
    assert.equal(wave.enemyGuids[0], 'biscuit');
  }
  await closeEditor();

  const clickedActions = await page.evaluate(() => [...window.clickedModeActions].sort());
  const expectedActions = ['auto-door-refresh', 'door-add', 'door-refresh', 'door-remove', 'event-add', 'event-batch', 'event-down', 'event-remove', 'event-up',
    'group-copy', 'group-down', 'group-remove', 'group-resize', 'group-split', 'group-split-current', 'group-up', 'horde-tab', 'menu-edit', 'opening-fix',
    'player', 'player-copy', 'queue-add', 'queue-remove', 'save', 'shared-menu-apply', 'shared-menu-edit', 'shared-menu-open', 'smart-config', 'nine-preset',
    'wave-add', 'wave-section', 'wave-tab'].sort();
  assert.deepEqual(clickedActions, expectedActions, 'all Horde main-editor data-action types are clicked during the regression suite');
  assert.deepEqual(errors, []);
  assert.deepEqual(unexpected, []);
  console.log(`PASS ${clickedActions.length} Horde action types, original recipe DOM parity, draft/cancel/group/player isolation, event/queue/rule/preset persistence, validation and retry, save/readback/double-click guard, 4 themes and 3 widths`);
} finally {
  await browser?.close();
  await server.close();
}
