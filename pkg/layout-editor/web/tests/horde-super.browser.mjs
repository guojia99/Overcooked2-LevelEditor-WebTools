// Source-served browser checks; never builds dist or contacts Unity.
import assert from "node:assert/strict";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createServer } from "../node_modules/vite/dist/node/index.js";

const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || "playwright");
const root = fileURLToPath(new URL("../", import.meta.url));
const scenePath = "Assets/LevelSets/fixture/scenes/s_horde.unity";
const infoPath = "Assets/LevelSets/fixture/data/horde/LevelInfo.asset";
const doors = ["Design/A", "Design/Service_Window_Super (2)"];
const recipes = [{ guid: "recipe", id: "salad", nameZh: "沙拉" }];
const enemies = ["unbread_a", "unbread_b", "unbread_c"].map((id, i) => ({ id, guid: `enemy-${i}`, nameZh: id }));
const initial = () => ({ assetPath: infoPath, gameMode: "Horde", minOrderCount: 1, maxOrderCount: 3,
  targetHealth: 100, kitchenHealth: 200, targetRepairSpeed: 2, targetRepairThreshold: 10, phases: [], enemies,
  hordeConfigs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100, waves: Array.from({ length: 5 }, (_, i) => ({
    id: `wave_${i + 1}`, intervalSeconds: 5, recipeGuids: ["recipe", "recipe"],
    enemyGuids: ["enemy-0", "enemy-1", "enemy-2", "enemy-2"], spawnTimes: [10, 0, 4, 0],
  })) })),
});
let config = initial();
let sceneFails = false;
let mismatch = false;
let rejectWrite = false;
let floatPrecision = 7;
let wrongScene = false;
let ordinaryDoors = [];
let confirmResult = true;
let queueReadbackMismatch = false;
let writes = [];
let layoutReads = [];
const screenshots = [];
let geometryChecks = 0;
const html = `<!doctype html><html data-theme="black-gold"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<link rel="stylesheet" href="/src/styles/tokens.css"><link rel="stylesheet" href="/src/style.css">
<style>body{height:auto;overflow:auto;background:var(--ui-bg-page);padding:24px}.fixture{max-width:1000px;margin:auto;background:var(--ui-bg-modal);padding:24px}@media(max-width:600px){body{padding:8px}.fixture{padding:12px}}</style></head>
<body><main class="fixture"><div class="modal-body"><input id="cfg-minOrderCount" value="1" type="number"><div id="host"></div></div></main><script type="module">
import {mountLevelModeEditor} from '/src/levelModeEditor.ts';
const detail={gameMode:'Horde',sceneAssetPath:${JSON.stringify(scenePath)},minOrderCount:1,maxOrderCount:3,configs:Array.from({length:4},()=>({targetRepairCostMax:100}))};
await mountLevelModeEditor(document.querySelector('#host'),'fixture',${JSON.stringify(infoPath)},detail,async()=>{},{standaloneHorde:true});window.ready=true;
</script></body></html>`;
const server = await createServer({ root, configFile: false, cacheDir: path.join(os.tmpdir(), "oc2-horde-super-vite-cache"),
  server: { host: "127.0.0.1", port: 0 }, plugins: [{ name: "horde-super-fixture", configureServer(server) {
    server.middlewares.use(async (req, res, next) => {
      const url = new URL(req.url, "http://fixture");
      if (url.pathname === "/fixture.html") { res.setHeader("content-type", "text/html"); res.end(html); return; }
      if (!url.pathname.startsWith("/api/")) return next();
      res.setHeader("content-type", "application/json");
      if (url.pathname === "/api/recipes") return res.end(JSON.stringify({ recipes }));
      if (url.pathname === "/api/scene/layout") {
        layoutReads.push(url.searchParams.get("assetPath"));
        if (sceneFails) { res.statusCode = 503; return res.end('{"error":"fixture offline"}'); }
        // Backend ExportStub normalizes tagged/renamed Horde wrappers to this path.
        return res.end(JSON.stringify({ sceneAssetPath: wrongScene ? "Assets/Other.unity" : scenePath, items: doors.map((hierarchyPath, i) => ({
          hierarchyPath, displayName: `Renamed ${i}`, prefabAssetPath: "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab",
          prefabGuid: "f61688d8194ca56e88ab50cf69868bce", stubKind: "ServingStation",
        })).concat(ordinaryDoors.map(hierarchyPath => ({ hierarchyPath, displayName: "Renamed ordinary door",
          prefabAssetPath: "Assets/common04/game_environment/horde/prefabs/Service_Window.prefab", stubKind: "ServingStation" }))) }));
      }
      if (url.pathname === "/api/level/mode-config") {
        if (req.method === "POST") {
          let body = ""; for await (const chunk of req) body += chunk;
          writes.push(JSON.parse(body));
          if (rejectWrite) { res.statusCode = 400; return res.end('{"error":"fixture rejected"}'); }
          config = JSON.parse(body);
          return res.end('{"ok":true}');
        }
        const saved = structuredClone(config);
        // Match optional Unity defaults and ordering during readback.
        saved.hordeSuper ??= null;
        for (const player of saved.hordeConfigs) {
          player.superDoorRules ??= null;
          player.superDoorRules?.sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
          for (const wave of player.waves) wave.superEnemyCount ??= 0;
          for (const wave of player.waves) {
            wave.doorQueues ??= null;
            wave.doorQueues?.sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
          }
        }
        for (const key of ["targetRepairSpeed", "targetRepairThreshold"]) {
          saved[key] = Number(Math.fround(saved[key]).toPrecision(floatPrecision));
        }
        if (saved.hordeSuper) for (const key of ["scale", "targetDamage", "kitchenDamage"]) {
          saved.hordeSuper[key] = Number(Math.fround(saved.hordeSuper[key]).toPrecision(floatPrecision));
        }
        if (mismatch && saved.hordeSuper) saved.hordeSuper.recipeCount++;
        if (queueReadbackMismatch && saved.hordeConfigs[0].waves[0].doorQueues?.length) saved.hordeConfigs[0].waves[0].doorQueues[0].normalCount++;
        return res.end(JSON.stringify(saved));
      }
      res.statusCode = 404; res.end('{"error":"unexpected fixture request"}');
    });
  } }] });
let browser;
try {
  await server.listen();
  const address = server.httpServer.address();
  browser = await chromium.launch({ headless: true, ...(process.env.HORDE_UI_BROWSER_PATH ? { executablePath: process.env.HORDE_UI_BROWSER_PATH } : {}) });
  const browserPage = await browser.newPage({ viewport: { width: 1280, height: 1000 } });
  const activate = async target => {
    if (await target.evaluate(node => node.matches('[data-action="player"]')) && !await target.isVisible()) {
      await browserPage.locator('[data-horde-tab="waves"]').click();
    }
    const location = await target.evaluate(node => ({
      tab: node.closest('[data-horde-pane]')?.dataset.hordePane,
      group: node.closest('[data-wave-row]')?.dataset.group,
      section: node.closest('[data-wave-pane]')?.dataset.wavePane,
    }));
    const select = async selector => {
      const tab = browserPage.locator(selector);
      if (await tab.getAttribute('aria-selected') !== 'true') await tab.click();
    };
    if (location.tab) await select(`[data-horde-tab="${location.tab}"]`);
    if (location.group !== undefined) await select(`[data-action="wave-tab"][data-group="${location.group}"]`);
    if (location.section) await select(`.mode-wave-card[data-group="${location.group}"] [data-action="wave-section"][data-wave-section="${location.section}"]`);
    if (location.group !== undefined) assert.equal(await browserPage.locator('.mode-wave-card:visible').count(), 1);
    const summaries = await target.evaluate(node => {
      const result = [];
      for (let parent = node.parentElement; parent; parent = parent.parentElement) {
        if (parent.matches('details:not([open])') && node !== parent.querySelector(':scope > summary')) {
          result.unshift(parent.classList.contains('mode-player-copy') ? '.mode-player-copy > summary' : '.mode-nine-preset > summary');
        }
      }
      return result;
    });
    for (const summary of summaries) await browserPage.locator(summary).click();
  };
  const interactive = locator => new Proxy(locator, { get(target, key) {
    if (['click', 'fill', 'check', 'uncheck', 'selectOption', 'innerText', 'textContent', 'screenshot'].includes(key)) {
      return async (...args) => { await activate(target); return target[key](...args); };
    }
    if (['locator', 'first', 'last', 'nth', 'filter'].includes(key)) return (...args) => interactive(target[key](...args));
    return typeof target[key] === 'function' ? target[key].bind(target) : target[key];
  } });
  const page = new Proxy(browserPage, { get(target, key) {
    if (key === 'locator') return (...args) => interactive(target.locator(...args));
    return typeof target[key] === 'function' ? target[key].bind(target) : target[key];
  } });
  const errors = [];
  page.on("pageerror", error => errors.push(error.message));
  page.on("dialog", dialog => confirmResult ? dialog.accept() : dialog.dismiss());
  const mount = async () => {
    await page.goto(`http://127.0.0.1:${address.port}/fixture.html`);
    await page.waitForFunction(() => window.ready);
  };
  const action = command => page.locator(`[data-action="${command}"]`);
  const number = key => page.locator(`[data-number="${key}"]`);
  const status = page.locator("[data-mode-status]");
  const player = p => page.locator(`[data-action="player"][data-player="${p}"]`).click();
  const capture = async (name, target) => {
    if (!process.env.HORDE_UI_SCREENSHOT_DIR) return;
    await activate(target);
    await target.evaluate(node => window.scrollTo(0, window.scrollY + node.getBoundingClientRect().top - 16));
    const file = path.join(process.env.HORDE_UI_SCREENSHOT_DIR, name);
    await page.screenshot({ path: file });
    screenshots.push(file);
  };
  const save = async (error = false) => {
    const before = writes.length;
    await action("save").click();
    await page.waitForFunction(() => !document.querySelector("[data-mode-fields]").disabled);
    assert.match(await status.innerText(), error ? /保存失败/ : /已保存并回读确认/);
    return writes.length - before;
  };
  await mount();
  assert.equal(await page.locator(".mode-wave-card").count(), 1);
  assert.equal(await page.locator("[data-super-enable]").isChecked(), false);
  assert.deepEqual(layoutReads, [scenePath]);
  await save();
  assert.equal(writes.at(-1).hordeSuper, null);
  await page.locator("[data-super-enable]").check();
  assert.equal(await number("super-targetHealth").inputValue(), "300");
  assert.equal(await number("super-repairCost").inputValue(), "450");
  await number("super-recipeCount").fill("6");
  await number("super-scale").fill("2.123456789");
  await number("super-targetDamage").fill("91.23456789");
  await number("super-kitchenDamage").fill("14.123456789");
  await number("targetRepairSpeed").fill("0.11111115");
  await number("targetRepairThreshold").fill("999999.9");
  await capture("horde-super-review-desktop-settings.png", page.locator("[data-super-enable]").locator("xpath=ancestor::section[1]"));
  await action("door-add").click();
  const choice = page.locator('[data-door-choice="0"]');
  assert.deepEqual(await choice.locator("option").evaluateAll(nodes => nodes.map(node => node.value)), ["", ...doors]);
  assert.equal(await page.locator("[data-door-path]").inputValue(), doors[0]);
  await choice.selectOption(doors[1]);
  await number("door-first-0").fill("2");
  await number("door-every-0").fill("3");
  await number("door-count-0").fill("2");
  await number("door-interval-0").fill("5");
  assert.match(await page.locator('[data-preview-wave="1"]').innerText(), /普通 4 \/ 超级 0.*普通 6/);
  assert.match(await page.locator('[data-preview-wave="2"]').innerText(), /普通 2 \/ 超级 2.*普通 4 \+ 超级 12 = 16/);
  assert.match(await page.locator('[data-preview-wave="2"]').innerText(), /周期命中.*10s、15s/);
  assert.match(await page.locator('[data-preview-wave="5"]').innerText(), /周期命中/);
  await action("door-add").click(); // Adds A after Z: readback must accept backend ordinal sort.
  await number("door-first-1").fill("2");
  await number("door-every-1").fill("3");
  await number("door-count-1").fill("3");
  assert.match(await page.locator('[data-preview-wave="2"]').innerText(), /多门共需替换 5.*缺 1/);
  await capture("horde-super-review-desktop-rules.png", page.locator("[data-door-rule]").first());
  await capture("horde-super-review-desktop-shortage.png", page.locator('[data-preview-wave="2"]'));
  await page.setViewportSize({ width: 390, height: 1000 });
  await capture("horde-super-review-mobile-rules.png", page.locator("[data-door-rule]").first());
  await capture("horde-super-review-mobile-shortage.png", page.locator('[data-preview-wave="2"]'));
  if (process.env.HORDE_UI_SCREENSHOT_DIR) {
    const file = path.join(process.env.HORDE_UI_SCREENSHOT_DIR, "horde-super-review-mobile-rule-card.png");
    await page.locator("[data-door-rule]").first().screenshot({ path: file });
    screenshots.push(file);
  }
  await page.setViewportSize({ width: 1280, height: 1000 });
  assert.equal(await save(true), 0);
  await number("door-count-1").fill("1");
  await save();
  assert.equal(writes.at(-1).hordeConfigs[0].superDoorRules[0].doorPath, doors[1]);
  await page.locator('[data-super-mode="0"]').selectOption("disabled");
  assert.match(await page.locator('[data-preview-wave="2"]').innerText(), /本波禁用[\s\S]*普通 4 \/ 超级 0/);
  await page.locator('[data-super-mode="0"]').selectOption("override");
  await number("super-count-0").fill("1");
  assert.match(await page.locator('[data-preview-wave="1"]').innerText(), /超级 2/);
  assert.match(await page.locator('[data-preview-wave="1"]').innerText(), /周期未命中；触发 1/);
  await capture("horde-super-review-desktop-override.png", page.locator('[data-super-mode="0"]'));
  await number("batch-count-0").fill("3");
  await number("batch-start-0").fill("20");
  await number("batch-interval-0").fill("4");
  await action("event-batch").click();
  assert.equal(await page.locator("[data-event]").count(), 7);
  await action("event-add").click();
  await save();
  for (const wave of writes.at(-1).hordeConfigs[0].waves) {
    assert.deepEqual(wave.enemyGuids.slice(4), ["enemy-2", "enemy-2", "enemy-2", "enemy-2"]);
    assert.deepEqual(wave.spawnTimes.slice(4), [20, 24, 28, 28]);
    assert.equal(wave.superEnemyCount, 1);
    assert.deepEqual(wave.recipeGuids, ["recipe", "recipe"]);
  }
  // Splitting and resizing preserve all fields and IDs through actual DOM operations.
  await page.locator('[data-split-wave="0"]').fill("3");
  await action("group-split").click();
  assert.equal(await page.locator(".mode-wave-card").count(), 3);
  await page.locator('[data-super-mode="2"]').selectOption("disabled");
  await page.locator('[data-range-end="1"]').fill("4");
  await page.locator('[data-action="group-resize"][data-group="1"]').click();
  await page.locator('[data-action="group-copy"][data-group="1"]').click();
  await page.locator('[data-action="group-up"][data-index="2"]').click();
  await page.locator('[data-action="group-remove"][data-group="2"]').click();
  await player(1); await player(0);
  assert.equal(await page.locator('[data-super-mode="2"]').inputValue(), "disabled");
  await save();
  assert.deepEqual(writes.at(-1).hordeConfigs[0].waves.map(w => w.superEnemyCount), [1, 1, -1, -1, 1, 1]);
  assert.equal(new Set(writes.at(-1).hordeConfigs[0].waves.map(w => w.id)).size, 6);
  assert(writes.at(-1).hordeConfigs[0].waves.every(w => w.enemyGuids.length === 8));
  await page.locator(".mode-player-copy summary").click();
  await page.locator('[data-copy-player="1"]').check();
  await page.locator('[data-copy-player="3"]').check();
  await action("player-copy").click();
  await player(1);
  await number("door-count-0").fill("3");
  await player(0);
  assert.equal(await number("door-count-0").inputValue(), "2"); // Original Z rule.
  await save();
  assert.deepEqual(writes.at(-1).hordeConfigs[0], writes.at(-1).hordeConfigs[3]);
  assert.equal(writes.at(-1).hordeConfigs[1].superDoorRules[0].count, 3);
  assert.equal(writes.at(-1).hordeConfigs[2].superDoorRules, null);
  // Disable/re-enable keeps local parameter draft and all per-player fields.
  await page.locator("[data-super-enable]").uncheck();
  await player(3); await player(0);
  await save();
  assert.equal(writes.at(-1).hordeSuper, null);
  assert.equal(writes.at(-1).hordeConfigs[0].superDoorRules.length, 2);
  await page.locator("[data-super-enable]").check();
  assert.equal(await number("super-recipeCount").inputValue(), "6");
  // Float32 and sorted readback succeed, content loss fails and stays dirty/retryable.
  mismatch = true;
  await save(true);
  assert.equal(await page.locator("#host").getAttribute("data-dirty"), "1");
  mismatch = false; rejectWrite = true;
  await save(true);
  rejectWrite = false;
  await save();
  // Failed scene GET allows explicit manual paths, still validates path shape/duplicates.
  sceneFails = true;
  await action("door-refresh").click();
  await page.waitForFunction(() => document.body.textContent.includes("场景门列表不可用"));
  await page.locator("[data-door-path]").first().fill("Design/ManualSuper");
  await save();
  await page.locator("[data-door-path]").first().fill("Design//Bad");
  assert.equal(await save(true), 0);
  await page.locator("[data-door-path]").first().fill("Design/ManualSuper");
  // Batch errors are atomic and cannot exceed limits.
  await activate(page.locator('[data-wave-row="0"] [data-action="event-batch"]'));
  const countBefore = await page.locator('[data-wave-row="0"] [data-event]').count();
  await number("batch-count-0").fill("256");
  await page.locator('[data-action="event-batch"][data-wave="0"]').click();
  assert.match(await status.innerText(), /每波最多 256/);
  assert.equal(await page.locator('[data-wave-row="0"] [data-event]').count(), countBefore);
  // Existing visual tokens at desktop/mobile widths, including very long manual paths.
  await page.locator("[data-door-path]").first().fill(`Design/${"LongDoor".repeat(45)}`);
  for (const theme of ["black-gold", "pink", "sky-blue", "white"]) {
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    for (const width of [1280, 700, 390]) {
      await page.setViewportSize({ width, height: 1000 });
      for (const selector of ['[data-door-path]', '[data-super-enable]',
        '[data-wave-row="0"] [data-wave-pane="setup"]', '[data-wave-row="0"] [data-wave-pane="menu"]',
        '[data-wave-row="0"] [data-wave-pane="preview"]', '[data-wave-row="0"] [data-split-wave]', '[data-preset-door="0"]']) {
        await activate(page.locator(selector).first());
        const overflow = await page.evaluate(() => ({ width: innerWidth, scroll: document.documentElement.scrollWidth,
          controls: [...document.querySelectorAll(".level-mode-editor input,.level-mode-editor select,.level-mode-editor button")]
            .filter(node => !node.closest('.mode-table-scroll') && node.getClientRects().length && (node.getBoundingClientRect().right > innerWidth + 1 || node.getBoundingClientRect().left < -1))
            .map(node => node.outerHTML.slice(0, 140)) }));
        assert(overflow.scroll <= width + 1, JSON.stringify({ theme, selector, ...overflow }));
        assert.deepEqual(overflow.controls, [], JSON.stringify({ theme, selector, ...overflow }));
        const geometry = await page.evaluate(() => {
          const issues = [];
          const controls = [...document.querySelectorAll(".level-mode-editor input,.level-mode-editor select,.level-mode-editor button")]
            .filter(node => !node.closest('.mode-table-scroll') && node.checkVisibility() && node.getBoundingClientRect().width);
          // Event and queue tables deliberately scroll horizontally. Check each
          // control after scrolling it into view within its clipping container.
          for (const node of document.querySelectorAll('.mode-table-scroll input,.mode-table-scroll select,.mode-table-scroll button')) {
            if (!node.checkVisibility()) continue;
            node.scrollIntoView({ block: 'nearest', inline: 'nearest' });
            const r = node.getBoundingClientRect(), c = node.closest('.mode-table-scroll').getBoundingClientRect();
            if (r.left < Math.max(c.left, 0) - 1 || r.right > Math.min(c.right, innerWidth) + 1) {
              issues.push({ type: 'unreachable-table-control', control: node.outerHTML.slice(0, 100) });
            }
          }
          for (const node of controls) {
            const card = node.closest(".mode-section,.mode-wave-card");
            if (!card) continue;
            const r = node.getBoundingClientRect(), c = card.getBoundingClientRect();
            if (r.left < c.left - 1 || r.right > c.right + 1 || r.top < c.top - 1 || r.bottom > c.bottom + 1) {
              issues.push({ type: "outside-card", control: node.outerHTML.slice(0, 100) });
            }
          }
          for (let i = 0; i < controls.length; i++) for (let j = i + 1; j < controls.length; j++) {
            const a = controls[i].getBoundingClientRect(), b = controls[j].getBoundingClientRect();
            if (Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 1) {
              issues.push({ type: "overlap", controls: [controls[i].outerHTML.slice(0, 100), controls[j].outerHTML.slice(0, 100)] });
            }
          }
          return issues;
        });
        assert.deepEqual(geometry, [], JSON.stringify({ theme, width, selector, geometry }));
        geometryChecks++;
      }
    }
  }
  // Float32 lower-bound scale must remain saveable after remount, not just compare successfully.
  sceneFails = false;
  config = initial(); config.hordeSuper = { targetHealth: 300, repairCost: 450, recipeCount: 5,
    scale: 0.01, targetDamage: 90.123456789, kitchenDamage: 14.123456789 };
  config.targetRepairSpeed = 0.11111115; config.targetRepairThreshold = 999999.9;
  floatPrecision = 17;
  await mount();
  assert.equal(await number("super-scale").inputValue(), String(Math.fround(0.01)));
  await save();
  await mount();
  await save();
  floatPrecision = 7;
  // A mismatched scene response must never populate a different level's door options.
  wrongScene = true;
  await action("door-refresh").click();
  await page.waitForFunction(() => document.body.textContent.includes("返回的场景路径与目标不一致"));
  await action("door-add").click();
  assert.deepEqual(await page.locator('[data-door-choice="0"] option').evaluateAll(nodes => nodes.map(node => node.value)), [""]);
  wrongScene = false;
  // Remount demonstrates grouping distinguishes overrides and data stays off for legacy maps.
  sceneFails = false;
  config = initial(); config.hordeConfigs[0].waves[2].superEnemyCount = -1;
  await mount();
  assert.equal(await page.locator(".mode-wave-card").count(), 3);
  assert.equal(await page.locator("[data-super-enable]").isChecked(), false);
  await save();
  assert.equal(writes.at(-1).hordeConfigs[0].waves[2].superEnemyCount, -1);
  assert.equal(writes.at(-1).hordeSuper, null);
  // A missing default apple never silently falls back to the first enemy.
  config = initial(); config.enemies = enemies.slice(0, 2);
  await mount();
  assert.equal(await action("event-add").isDisabled(), true);
  assert.equal(await action("event-batch").isDisabled(), true);
  // Exact nine-wave queue design, using four ordinary scene doors and one super door.
  assert.equal(await action("nine-preset").isDisabled(), true, "not enough ordinary scene doors");
  ordinaryDoors = ["Design/Ordinary D", "Design/Ordinary A", "Design/Ordinary C", "Design/Ordinary B"];
  config = initial();
  await mount();
  await page.locator(".mode-nine-preset > summary").click();
  await action("nine-preset").click();
  assert.match(await status.innerText(), /4 个不同/);
  for (let i = 0; i < 4; i++) await page.locator(`[data-preset-door="${i}"]`).selectOption(ordinaryDoors[i]);
  await page.locator('[data-preset-door="4"]').selectOption(doors[0]);
  await page.locator('[data-preset-door="1"]').selectOption(ordinaryDoors[0]);
  await action("nine-preset").click();
  assert.match(await status.innerText(), /4 个不同/);
  await page.locator('[data-preset-door="1"]').selectOption(ordinaryDoors[1]);
  await capture("horde-nine-preset-bindings.png", page.locator(".mode-nine-preset"));
  const beforePreset = writes.length;
  confirmResult = false;
  await action("nine-preset").click();
  assert.equal(await page.locator(".mode-wave-card").count(), 1, "cancel preserves original five-wave group");
  confirmResult = true;
  await action("nine-preset").click();
  assert.equal(writes.length, beforePreset, "preset changes draft only, never autosaves");
  assert.equal(await page.locator(".mode-wave-card").count(), 9);
  assert.equal(await page.locator("[data-event]").count(), 0, "queue mode must not render redundant event rows");
  assert.equal(await page.locator('[data-queue-panel="0"] [data-queue]').count(), doors.length + ordinaryDoors.length);
  assert.equal(await page.locator('[data-queue-panel="0"] [data-queue-enabled]:checked').count(), 5);
  assert.equal(await page.locator('[data-queue-panel="0"] [data-queue-path]:not([readonly])').count(), 0);
  const expectedEnemies = [17, 22, 29, 31, 35, 43, 54, 67, 65];
  const expectedDishes = [19, 29, 41, 38, 47, 64, 78, 100, 141];
  for (let i = 0; i < 9; i++) {
    assert.match(await page.locator(`[data-preview-wave="${i + 1}"]`).textContent(), new RegExp(`总怪 ${expectedEnemies[i]}；总菜 ${expectedDishes[i]}`));
  }
  await capture("horde-nine-queues-desktop.png", page.locator('[data-queue-panel="0"]'));
  await capture("horde-nine-final-preview.png", page.locator('[data-preview-wave="9"]'));
  await page.setViewportSize({ width: 390, height: 1000 });
  await capture("horde-nine-queues-mobile.png", page.locator('[data-queue-panel="0"]'));
  await page.setViewportSize({ width: 1280, height: 1000 });
  await save();
  const presetConfig = structuredClone(writes.at(-1));
  await page.locator("[data-super-enable]").check();
  await number("super-recipeCount").fill("7");
  assert.match(await page.locator('[data-preview-wave="9"]').textContent(), /总怪 65；总菜 151（4 \+ 112 \+ 35）/);
  assert.equal(await page.locator('[data-queue-panel="0"] [data-queue-recipe-count]').textContent(), "7");
  assert.match(await page.locator('[data-queue-panel="0"] [data-queue-reference]').textContent(), /当前超级苹果需送菜 7 次.*偏离.*1\/2\/5/);
  await save();
  assert.deepEqual(writes.at(-1).hordeConfigs, presetConfig.hordeConfigs, "recipe count changes preview, not canonical queue arrays");
  await number("super-recipeCount").fill("5");
  assert.match(await page.locator('[data-preview-wave="9"]').textContent(), /总怪 65；总菜 141/);
  await activate(page.locator('[data-queue-panel="0"] [data-queue-reference]'));
  assert.equal(await page.locator('[data-queue-panel="0"] [data-queue-reference]').isVisible(), false);
  await page.locator("[data-super-enable]").uncheck();
  const queuePlayer = presetConfig.hordeConfigs[0];
  assert.equal(queuePlayer.waves.length, 9);
  for (let w = 0; w < 9; w++) {
    const wave = queuePlayer.waves[w];
    assert.equal(wave.enemyGuids.length, expectedEnemies[w]);
    assert.deepEqual(wave.enemyGuids, wave.doorQueues.flatMap(q => [
      ...Array(q.normalCount).fill("enemy-0"), ...Array(q.level2Count + q.superCount).fill("enemy-2"),
    ]));
    assert.deepEqual(wave.recipeGuids, ["recipe", "recipe"]);
    assert.equal(wave.superEnemyCount, 0);
    assert.deepEqual(wave.doorQueues.map(q => q.doorPath), [...wave.doorQueues.map(q => q.doorPath)].sort());
    assert.equal(wave.doorQueues.reduce((sum, q) => sum + q.normalCount + q.level2Count * 2 + q.superCount * 5, 0), expectedDishes[w]);
    const times = wave.doorQueues.flatMap(q => Array.from({ length: q.normalCount + q.level2Count + q.superCount }, (_, i) => q.startTimeSeconds + i * q.intervalSeconds));
    assert.deepEqual(wave.spawnTimes, times);
  }
  assert.deepEqual(presetConfig.hordeConfigs.slice(1), initial().hordeConfigs.slice(1).map(p => ({ ...p, superDoorRules: null,
    waves: p.waves.map(w => ({ ...w, superEnemyCount: 0, doorQueues: null })) })));
  assert.equal(await save(true), 0);
  assert.match(await status.innerText(), /逐门队列需要启用/);
  await page.locator("[data-super-enable]").check();
  queueReadbackMismatch = true; await save(true); queueReadbackMismatch = false; await save();
  // Turning queues off retains the compiled bread and apple events.
  await page.locator('[data-wave-kind="0"]').selectOption("random");
  assert.match(await status.innerText(), /沿用编译.*苹果需送 2 道菜/);
  assert.equal(await page.locator('[data-wave-row="0"] [data-event]').count(), 17);
  await save();
  assert.deepEqual(writes.at(-1).hordeConfigs[0].waves[0].enemyGuids, queuePlayer.waves[0].enemyGuids);
  assert.deepEqual(writes.at(-1).hordeConfigs[0].waves[0].spawnTimes, queuePlayer.waves[0].spawnTimes);
  assert.deepEqual(writes.at(-1).hordeConfigs[0].waves[0].doorQueues, []);
  await page.locator('[data-wave-kind="0"]').selectOption("queues");
  await save();
  assert.deepEqual(writes.at(-1).hordeConfigs[0].waves[0], queuePlayer.waves[0]);
  // Validate tier restrictions, overflow and duplicate door paths without posting.
  const ordinaryIndex = queuePlayer.waves[0].doorQueues.findIndex(q => q.doorPath === ordinaryDoors[0]);
  await number(`queue-super-0-${ordinaryIndex}`).fill("1");
  assert.equal(await save(true), 0); assert.match(await status.innerText(), /真实超级门/);
  await number(`queue-super-0-${ordinaryIndex}`).fill("0");
  await number(`queue-normal-0-${ordinaryIndex}`).fill("256");
  assert.equal(await save(true), 0); assert.match(await status.innerText(), /不能超过 256/);
  await number(`queue-normal-0-${ordinaryIndex}`).fill("3");
  // Grouping, resize/copy, player copy and save all deep-copy queue rows.
  config = structuredClone(presetConfig);
  config.hordeConfigs[0].waves = [0, 1, 2].map(i => ({ ...structuredClone(queuePlayer.waves[0]), id: `queue_repeat_${i}` }));
  await mount();
  assert.equal(await page.locator(".mode-wave-card").count(), 1);
  await number("queue-normal-0-0").fill("4");
  await page.locator('[data-range-end="0"]').fill("4");
  await action("group-resize").click();
  await action("group-copy").click();
  assert.equal(await page.locator(".mode-wave-card").count(), 2);
  await page.locator('[data-split-wave="0"]').fill("2");
  await page.locator('[data-action="group-split"][data-group="0"]').click();
  await number("queue-normal-1-0").fill("6");
  await player(1); await player(0);
  await save();
  const grouped = structuredClone(writes.at(-1));
  assert.deepEqual(grouped.hordeConfigs[0].waves.map(w => w.doorQueues[0].normalCount), [4, 6, 4, 4, 4, 4, 4, 4]);
  await page.locator(".mode-player-copy > summary").click();
  await page.locator('[data-copy-player="1"]').check();
  await action("player-copy").click();
  await player(1);
  await number("queue-normal-0-0").fill("8");
  await player(0);
  assert.equal(await number("queue-normal-0-0").inputValue(), "4");
  await save();
  assert.equal(writes.at(-1).hordeConfigs[1].waves[0].doorQueues[0].normalCount, 8);
  assert.equal(writes.at(-1).hordeConfigs[0].waves[0].doorQueues[0].normalCount, 4);
  // Empty queue editing is a draft state, not an accidental switch to random mode.
  while (await page.locator('[data-queue-panel="1"] [data-queue-enabled]:checked').count()) {
    await page.locator('[data-queue-panel="1"] [data-queue-enabled]:checked').first().uncheck();
  }
  assert.equal(await save(true), 0);
  assert.match(await status.innerText(), /第 2 波.*1–256 行/);
  await player(2); await player(0);
  assert.equal(await page.locator('[data-wave-kind="1"]').inputValue(), "queues");
  await page.locator('[data-action="queue-add"][data-wave="1"]').click();
  assert.equal(await page.locator('[data-queue-panel="1"] [data-queue-enabled]:checked').count(), 1);
  assert.equal(await page.locator('[data-queue-panel="1"] [data-queue]').count(), 1 + doors.length + ordinaryDoors.length);
  // Manual rows start with an empty editable path; binding it needs no numeric edit.
  await page.locator('[data-queue-panel="1"] [data-queue-path]:not([readonly])').fill(ordinaryDoors[0]);
  // A newly initialized queue compiles before any numeric field is edited.
  await save();
  assert.equal(writes.at(-1).hordeConfigs[0].waves[1].enemyGuids.length, 1);
  assert.equal(writes.at(-1).hordeConfigs[0].waves[1].superEnemyCount, 0);
  // Queue mode state must not leak into a new wave reusing a deleted ID.
  await page.locator('[data-action="group-remove"][data-group="1"]').click();
  await page.locator('[data-new-end]').fill("8");
  await action("wave-add").click();
  assert.equal(await page.locator('[data-wave-kind="7"]').inputValue(), "random");
  // Queue controls preserve the established responsive layout.
  await activate(page.locator('[data-queue-panel="0"]'));
  for (const width of [1280, 700, 390]) {
    await page.setViewportSize({ width, height: 1000 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1), true);
    const controls = page.locator('[data-queue-panel="0"] input,[data-queue-panel="0"] select,[data-queue-panel="0"] button');
    assert(await controls.count() > 0);
    // The table scrolls horizontally on narrow screens; every control must be reachable.
    for (let i = 0; i < await controls.count(); i++) {
      const control = controls.nth(i);
      await control.scrollIntoViewIfNeeded();
      assert.equal(await control.evaluate(node => {
        const r = node.getBoundingClientRect(), scroller = node.closest('.mode-table-scroll')?.getBoundingClientRect();
        return node.checkVisibility() && r.left >= -1 && r.right <= innerWidth + 1 &&
          (!scroller || (r.left >= scroller.left - 1 && r.right <= scroller.right + 1));
      }), true, `unreachable queue control at width ${width}: ${await control.getAttribute('data-number')}`);
    }
  }
  assert.deepEqual(errors, []);
  console.log(JSON.stringify({ result: "passed", writes: writes.length, sceneReads: layoutReads.length,
    themes: 4, widths: [1280, 700, 390], geometryChecks, screenshots,
    checks: "legacy/periodic/override/shortage/nine-wave-exact-totals/queue-canonical-arrays/queue-toggle/queue-groups/queue-player-copy/tier-validation/readback/retry" }));
} finally {
  await browser?.close();
  await server.close();
}
