// Focused real-modal regression for whole-party adaptation, shared menus and first-spawn safety.
// Uses local HTTP fixtures; never contacts Unity, saves project assets or rebuilds dist.
import assert from "node:assert/strict";
import vm from "node:vm";
import ts from "../node_modules/typescript/lib/typescript.js";
import { readFile, mkdir } from "node:fs/promises";
import path from "node:path";
import os from "node:os";
import { fileURLToPath } from "node:url";
import { createServer } from "../node_modules/vite/dist/node/index.js";

const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || "playwright");
const root = fileURLToPath(new URL("../", import.meta.url));
// Reuse the retained legacy production preset as predictable HTTP fixture data.
// This suite tests editor/menu integration; the C# smart harness tests the new balance rules.
const fixtureContext = { exports: {} };
vm.runInNewContext(ts.transpileModule(await readFile(new URL("../src/hordeModeLogic.ts", import.meta.url), "utf8"), {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText, fixtureContext);

const sceneAssetPath = "Assets/LevelSets/fixture/scenes/s_adaptation.unity";
const levelInfoAssetPath = "Assets/LevelSets/fixture/data/adaptation/LevelInfo.asset";
const { recipes: core } = JSON.parse(await readFile(new URL("../public/recipes/core.json", import.meta.url), "utf8"));
const recipes = core.filter(recipe => !recipe.intermediate).slice(0, 15);
const first = recipes[0];
const custom = { ...recipes.find(recipe => recipe.type !== "salad"), id: "Adaptation_Custom", guid: "adaptation-custom",
  nameZh: "统一菜单测试菜", isCustom: true, group: "levelset", assetPath: "Assets/LevelSets/fixture/custom_recipes/adaptation.asset" };
recipes.push(custom);
const doors = ["Design/A", "Design/B", "Design/C", "Design/D", "Design/Super"];
const enemies = [{ guid: "single", id: "unbread_a", nameZh: "单菜饼干" }, { guid: "apple", id: "unbread_c", nameZh: "双菜苹果" }];
const superSettings = { targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14 };
const initial = () => ({ assetPath: levelInfoAssetPath, gameMode: "Horde", minOrderCount: 1, maxOrderCount: 3,
  targetHealth: 100, kitchenHealth: 200, targetRepairSpeed: 2, targetRepairThreshold: 10, phases: [], enemies: structuredClone(enemies),
  hordeConfigs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100, waves: [1, 2].map(i => ({
    id: `wave_${i}`, intervalSeconds: 5, recipeGuids: [first.guid, first.guid],
    enemyGuids: ["single", "apple"], spawnTimes: [0, 4],
  })) })),
});
let config = initial();
const writes = [];
const unexpected = [];
let confirmResult = true;
let modeGets = 0;
const html = `<!doctype html><html data-theme="black-gold"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<link rel="icon" href="data:,"><link rel="stylesheet" href="/src/styles/tokens.css"><link rel="stylesheet" href="/src/style.css"></head>
<body><button id="horde">Horde adaptation fixture</button><div id="app"></div><script type="module">
import { openHordeEditorDialog } from '/src/hordeEditor.ts';
const detail = ${JSON.stringify({ gameMode: "Horde", sceneAssetPath, levelInfoAssetPath,
    levelName: "Adaptation fixture", levelNameZH: "敌群自动适配测试", minOrderCount: 1, maxOrderCount: 3,
    configs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100 })) })};
document.querySelector('#horde').onclick = () => openHordeEditorDialog(detail, 'fixture');
window.ready = true;
</script></body></html>`;
const server = await createServer({ root, configFile: false,
  cacheDir: path.join(os.tmpdir(), "oc2-horde-adaptation-vite-cache"), server: { host: "127.0.0.1", port: 0 },
  plugins: [{ name: "horde-adaptation-fixture", configureServer(server) {
    server.middlewares.use(async (req, res, next) => {
      const url = new URL(req.url, "http://fixture");
      if (url.pathname === "/fixture.html") {
        res.setHeader("content-type", "text/html"); return res.end(await server.transformIndexHtml(req.url, html));
      }
      if (!url.pathname.startsWith("/api/")) return next();
      res.setHeader("content-type", "application/json");
      if (url.pathname === "/api/health") return res.end('{"ok":true,"recipeApi":true,"hordeSmartConfigVersion":1}');
      if (url.pathname === "/api/recipes") return res.end(JSON.stringify({ recipes }));
      if (url.pathname === "/api/scene/layout") return res.end(JSON.stringify({ sceneAssetPath, items: doors.map((hierarchyPath, d) => ({
        hierarchyPath, prefabAssetPath: d === 4 ? "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab"
          : "Assets/common04/game_environment/horde/prefabs/Service_Window.prefab", stubKind: "ServingStation",
      })) }));
      if (url.pathname === "/api/level/horde-smart-preview") {
        let body = ""; for await (const chunk of req) body += chunk;
        const request = JSON.parse(body), candidate = structuredClone(request.config), settings = structuredClone(request.settings);
        const sceneDoors = doors.map((doorPath, i) => ({ doorPath, isSuper: i === 4 }));
        candidate.hordeSuper ??= structuredClone(superSettings);
        if (request.scope !== "inspect") candidate.hordeConfigs.forEach((player, p) => {
          player.waves = JSON.parse(JSON.stringify(fixtureContext.exports.autoHordePreset(settings.waveCount, p + 1,
            request.recipeGuids, { breadGuid: "single", appleGuid: "apple" }, sceneDoors)));
          player.waves.forEach(wave => { wave.spawnAfterIntro = true; });
          settings.players[p].waves = player.waves.map(wave => ({ waveId: wave.id, difficultyOffset: 0, overrideTiming: false,
            firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5, authoringHash: "fixture", sourceHash: "fixture" }));
        });
        candidate.hordeSmartConfig = settings;
        return res.end(JSON.stringify({ config: candidate, generatorVersion: 1, sourceHash: "fixture", warnings: [],
          stats: candidate.hordeConfigs.flatMap((player, p) => player.waves.map((wave, w) => ({ playerIndex: p, waveId: wave.id,
            waveNumber: w + 1, difficulty: Math.min(100, settings.players[p].difficulty + w * 5), normalCount: wave.doorQueues.reduce((n, q) => n + q.normalCount, 0),
            level2Count: wave.doorQueues.reduce((n, q) => n + q.level2Count, 0), superCount: wave.doorQueues.reduce((n, q) => n + q.superCount, 0),
            totalCount: wave.enemyGuids.length, totalDeliveries: wave.doorQueues.reduce((n, q) => n + q.normalCount + 2*q.level2Count + 5*q.superCount, 0),
            doorCount: wave.doorQueues.length, firstSpawnSeconds: Math.min(...wave.spawnTimes), lastSpawnSeconds: Math.max(...wave.spawnTimes),
            intervalSeconds: wave.intervalSeconds, minSpawnIntervalSeconds: Math.min(...wave.doorQueues.map(q => q.intervalSeconds)),
            estimatedSeconds: 100, authoringHash: "fixture", sourceHash: "fixture", manualAdjusted: false, sourceChanged: false }))) }));
      }
      if (url.pathname === "/api/level/mode-config") {
        if (req.method === "POST") {
          let body = ""; for await (const chunk of req) body += chunk;
          const submitted = JSON.parse(body);
          if (!submitted.hordeSuper && submitted.hordeConfigs.some(player => player.waves.some(wave => wave.doorQueues?.length))) {
            res.statusCode = 400; return res.end('{"error":"逐门队列必须启用 hordeSuper。"}');
          }
          config = submitted; writes.push(structuredClone(config)); return res.end('{"ok":true}');
        }
        modeGets++;
        return res.end(JSON.stringify(config));
      }
      unexpected.push(`${req.method} ${url.pathname}`);
      res.statusCode = 404; return res.end('{"error":"unexpected fixture request"}');
    });
  } }],
});
let browser;
try {
  await server.listen();
  browser = await chromium.launch({ headless: true, ...(process.env.HORDE_UI_BROWSER_PATH ? { executablePath: process.env.HORDE_UI_BROWSER_PATH } : {}) });
  const page = await browser.newPage({ viewport: { width: 1280, height: 1000 } });
  const errors = [];
  page.on("pageerror", error => errors.push(error.message));
  page.on("dialog", dialog => confirmResult ? dialog.accept() : dialog.dismiss());
  await page.route("**/icons/**", route => route.fulfill({ contentType: "image/png",
    body: Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a3ioAAAAASUVORK5CYII=", "base64") }));
  await page.route("**/api/custom-recipes/icon?**", route => route.fulfill({ contentType: "image/png",
    body: Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a3ioAAAAASUVORK5CYII=", "base64") }));
  const section = tab => page.locator(`[data-horde-tab="${tab}"]`).click();
  const player = p => page.locator(`[data-action="player"][data-player="${p}"]`).click();
  const waveSection = tab => page.locator(`.mode-wave-card:visible [data-wave-section="${tab}"]`).click();
  const summary = () => page.locator(".mode-wave-card:visible [data-wave-summary]").innerText();
  const status = () => page.locator("[data-mode-status]").innerText();
  const open = async () => {
    await page.goto(`http://127.0.0.1:${server.httpServer.address().port}/fixture.html`);
    await page.waitForFunction(() => window.ready);
    await page.locator("#horde").click();
    await page.locator("[data-action='shared-menu-edit']").waitFor({ state: "attached" });
  };
  const save = async () => {
    const before = writes.length, gets = modeGets;
    await page.locator('[data-action="save"]').click();
    await page.waitForFunction(() => document.querySelector("[data-mode-status]").textContent.includes("已保存并回读确认"));
    assert.equal(writes.length, before + 1, "one explicit save submits the entire draft exactly once");
    assert(modeGets > gets, "save performs a mode-config readback");
    assert.equal(await page.locator("[data-horde-editor]").getAttribute("data-dirty"), "0");
    return structuredClone(writes.at(-1));
  };
  const pickCustom = async confirm => {
    await page.locator('[data-action="shared-menu-edit"]').click();
    await page.locator("#rw-list .rw-recipe-pick").first().waitFor();
    await page.locator("#rw-search").fill(custom.nameZh);
    await page.locator(`.rw-recipe-pick input[value="${custom.guid}"]`).check();
    await page.locator(`#rw-footer [${confirm ? "data-ok" : "data-cancel"}]`).click();
  };
  await open();
  await section("menus");
  await pickCustom(false);
  assert.equal(await page.locator("[data-shared-menu-count]").innerText(), "2");
  assert.equal(writes.length, 0);
  await pickCustom(true);
  assert.equal(await page.locator("[data-shared-menu-count]").innerText(), "3");
  assert.equal(writes.length, 0, "confirming a menu only updates the draft");
  const shared = [first.guid, first.guid, custom.guid];
  let saved = await save();
  saved.hordeConfigs.forEach(p => p.waves.forEach(w => assert.deepEqual(w.recipeGuids, shared)));

  for (const count of [9, 6, 3]) {
    await section("presets");
    const beforeWrites = writes.length;
    if (count === 6) {
      const parentDirty = await page.locator('[data-horde-editor]').getAttribute('data-dirty');
      await page.locator('[data-action="smart-config"]').click();
      await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.match(/设置参数|已恢复保存的参数/));
      await page.locator('[data-smart-number="difficulty"]').fill('44');
      await page.locator('[data-cancel]').click();
      assert.equal(await page.locator('[data-horde-editor]').getAttribute('data-dirty'), parentDirty,
        'candidate inputs never bubble into the detached parent form collector');
      await section("waves");
      for (let p = 0; p < 4; p++) {
        await player(p);
        assert.match(await page.locator(".mode-player-context").innerText(), /9 波/);
      }
      assert.equal(writes.length, beforeWrites);
      await section("presets");
    }
    await page.locator('[data-action="smart-config"]').click();
    await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.match(/设置参数|已恢复保存的参数/));
    await page.locator('[data-smart-wave-count]').selectOption(String(count));
    await page.locator('[data-smart-scope="all"]').click();
    await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('候选已生成'));
    await page.locator('[data-smart-apply]').click();
    await page.locator('[data-mode-status]').waitFor();
    assert.match(await status(), /智能候选已应用到编辑草稿/);
    for (let p = 0; p < 4; p++) {
      await player(p);
      assert.match(await page.locator(".mode-player-context").innerText(), new RegExp(`${count} 波`));
      assert.equal(await page.locator(".mode-wave-tabs [role='tab']").count(), count);
      assert.match(await summary(), /本波需\s*\d+\s*道菜/);
    }
    assert.equal(writes.length, beforeWrites, "automatic presets never write assets before Save");
    saved = await save();
    assert.deepEqual(saved.hordeSuper, superSettings, "automatic queue presets enable required default runtime settings");
    const dishes = [];
    saved.hordeConfigs.forEach((p, i) => {
      assert.equal(p.waves.length, count);
      assert(p.waves[0].enemyGuids.every(guid => guid === "single"), "every first-wave enemy uses the one-dish bread prefab");
      p.waves.forEach(w => {
        assert.deepEqual(w.recipeGuids, shared);
        assert.equal(w.superEnemyCount, 0);
        assert(w.doorQueues.every(q => q.normalCount >= 1));
        assert.equal(w.spawnTimes.filter(t => t === 0).length, 1);
      });
      const final = p.waves.at(-1);
      assert.equal(final.enemyGuids.length, [9, 19, 35, 49][i]);
      dishes.push(final.doorQueues.reduce((n, q) => n + q.normalCount + 2 * q.level2Count + 5 * q.superCount, 0));
    });
    assert.deepEqual(dishes, [15, 33, 61, 84]);
  }

  // A restored candidate is ready to apply even when this session did not generate it.
  await section("presets");
  await page.locator('[data-action="smart-config"]').click();
  await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('已恢复保存的参数和现有波次'));
  const restoredApply = page.locator('[data-smart-apply]');
  assert.equal(await restoredApply.isDisabled(), false, "restored saved waves can be applied to the editor draft");
  assert.match(await restoredApply.getAttribute("title"), /覆盖到编辑草稿/);
  const beforeRestoredApplyWrites = writes.length;
  await restoredApply.click();
  await page.waitForFunction(() => document.querySelector('[data-mode-status]')?.textContent.includes('智能候选已应用到编辑草稿'));
  assert.equal(writes.length, beforeRestoredApplyWrites, "applying restored waves only updates the draft");

  // Editing one person's queue and one wave menu must not mutate other waves or players.
  await player(0);
  await page.locator('[data-action="wave-tab"][data-group="0"]').click();
  await waveSection("setup");
  const beforeSummary = await summary();
  assert.match(beforeSummary, /3 道菜谱/);
  const normal = page.locator(".mode-wave-card:visible [data-queue-enabled]:checked").first()
    .locator("xpath=ancestor::tr").locator('[data-number^="queue-normal-"]');
  const normalBefore = Number(await normal.inputValue());
  await normal.fill(String(normalBefore + 1));
  assert.match(await summary(), /本波需\s*4\s*道菜/);
  await waveSection("menu");
  await page.locator('.mode-wave-card:visible [data-action="menu-edit"]').click();
  await page.locator("#rw-clear-all").click();
  await page.locator("#rw-search").fill(custom.nameZh);
  await page.locator(`.rw-recipe-pick input[value="${custom.guid}"]`).check();
  await page.locator("#rw-footer [data-ok]").click();
  assert.match(await summary(), /1 道菜谱/);
  const priorPlayers = structuredClone(saved.hordeConfigs.slice(1));
  saved = await save();
  assert.equal(saved.hordeConfigs[0].waves[0].doorQueues[0].normalCount, normalBefore + 1);
  assert.deepEqual(saved.hordeConfigs[0].waves[0].recipeGuids, [custom.guid]);
  assert.deepEqual(saved.hordeConfigs[0].waves[1].recipeGuids, shared);
  assert.deepEqual(saved.hordeConfigs.slice(1), priorPlayers);
  await section("menus");
  confirmResult = false;
  await page.locator('[data-action="shared-menu-apply"]').click();
  confirmResult = true;
  assert.match(await page.locator(".mode-shared-menu").innerText(), /11 \/ 12 波/);
  await page.locator('[data-action="shared-menu-apply"]').click();
  saved = await save();
  saved.hordeConfigs.forEach(p => p.waves.forEach(w => assert.deepEqual(w.recipeGuids, shared)));

  // Total dishes respond to super settings independently of the menu's three recipe choices.
  await section("settings");
  await page.locator("[data-super-enable]").check();
  await page.locator('[data-number="super-recipeCount"]').fill("7");
  await section("waves");
  await page.locator('[data-action="wave-tab"][data-group="2"]').click();
  assert.match(await summary(), /本波需\s*17\s*道菜/);
  assert.match(await summary(), /3 道菜谱/);
  await page.locator('[data-action="wave-tab"][data-group="0"]').click();
  assert.match(await summary(), /本波需\s*4\s*道菜/);
  saved = await save();
  assert.equal(saved.hordeSuper.recipeCount, 7);

  const screenshotDir = path.join(os.tmpdir(), "oc2-horde-adaptation-browser");
  await mkdir(screenshotDir, { recursive: true });
  for (const theme of ["black-gold", "pink", "sky-blue", "white"]) {
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    for (const width of [390, 700, 1280]) {
      await page.setViewportSize({ width, height: 1000 });
      for (const tab of ["menus", "presets"]) {
        await section(tab);
        const geometry = await page.locator(".horde-editor-modal").evaluate(modal => ({
          modalFits: modal.scrollWidth <= modal.clientWidth + 1,
          bodyFits: modal.querySelector(".modal-body").scrollWidth <= modal.querySelector(".modal-body").clientWidth + 1,
          controlsFit: [...modal.querySelectorAll('[data-horde-pane]:not([hidden]) button')].filter(el => el.getBoundingClientRect().width > 0)
            .every(el => el.getBoundingClientRect().left >= 0 && el.getBoundingClientRect().right <= innerWidth + 1),
        }));
        assert.deepEqual(geometry, { modalFits: true, bodyFits: true, controlsFit: true }, `${theme} ${width}px ${tab}`);
        if (theme === "black-gold" && width === 390 || theme === "white" && width === 1280) {
          await page.screenshot({ path: path.join(screenshotDir, `${theme}-${width}-${tab}.png`) });
        }
      }
    }
  }

  // Native lists may be unsorted: every strict prefix minimum can be the first spawn.
  config = initial();
  config.hordeConfigs.forEach(p => p.waves = [{ id: "native", intervalSeconds: 5, recipeGuids: [first.guid],
    enemyGuids: ["apple", "apple", "single", "apple"], spawnTimes: [20, 5, 3, 0] }]);
  await open();
  assert.match(await summary(), /本波需\s*7\s*道菜/);
  await section("menus");
  await page.locator('[data-action="opening-fix"]').click();
  assert.match(await status(), /已修正 4 波/);
  saved = await save();
  saved.hordeConfigs.forEach(p => {
    assert.deepEqual(p.waves[0].enemyGuids, ["single", "single", "single", "single"]);
    assert.deepEqual(p.waves[0].spawnTimes, [20, 5, 3, 0]);
  });

  config = initial();
  config.hordeSuper = { ...superSettings };
  const queuedWave = () => ({ id: "queued", intervalSeconds: 5, recipeGuids: [first.guid], superEnemyCount: 0,
    enemyGuids: Array(4).fill("apple"), spawnTimes: [0, 6, 0, 5], doorQueues: [
      { doorPath: doors[0], normalCount: 0, level2Count: 2, superCount: 0, startTimeSeconds: 0, intervalSeconds: 6 },
      { doorPath: doors[1], normalCount: 0, level2Count: 1, superCount: 0, startTimeSeconds: 0, intervalSeconds: 6 },
      { doorPath: doors[2], normalCount: 0, level2Count: 1, superCount: 0, startTimeSeconds: 5, intervalSeconds: 6 },
    ] });
  config.hordeConfigs.forEach(p => p.waves = [queuedWave()]);
  await open();
  assert.match(await summary(), /本波需\s*8\s*道菜/);
  await section("menus");
  await page.locator('[data-action="opening-fix"]').click();
  saved = await save();
  saved.hordeConfigs.forEach(p => {
    const wave = p.waves[0];
    assert.deepEqual(wave.doorQueues.map(q => [q.normalCount, q.level2Count]), [[1, 1], [0, 1], [0, 1]],
      "equal-time later ordinal doors cannot overtake the first queue");
    assert.deepEqual(wave.spawnTimes, [0, 6, 0, 5]);
    assert.equal(wave.enemyGuids.length, 4);
  });

  // A delayed first scan can choose an ordinal-earlier queue even when another starts sooner.
  config = initial(); config.hordeSuper = { ...superSettings };
  config.hordeConfigs.forEach(p => p.waves = [{ id: "delayed-ordinal", intervalSeconds: 5, recipeGuids: [first.guid], superEnemyCount: 0,
    enemyGuids: ["apple", "apple"], spawnTimes: [2, 0], doorQueues: [
      { doorPath: doors[0], normalCount: 0, level2Count: 1, superCount: 0, startTimeSeconds: 2, intervalSeconds: 6 },
      { doorPath: doors[1], normalCount: 1, level2Count: 0, superCount: 0, startTimeSeconds: 0, intervalSeconds: 6 },
    ] }]);
  await open();
  await section("menus");
  await page.locator('[data-action="opening-fix"]').click();
  assert.match(await status(), /已修正 4 波/);
  saved = await save();
  saved.hordeConfigs.forEach(p => {
    assert.deepEqual(p.waves[0].doorQueues.map(q => [q.normalCount, q.level2Count]), [[1, 0], [1, 0]]);
    assert.deepEqual(p.waves[0].spawnTimes, [2, 0]);
  });

  // Adjacent identical source waves can have different opening safety because only one hits a periodic rule.
  // Repair must split that editing group before any collect/shareGroup can overwrite the repaired second wave.
  config = initial(); config.hordeSuper = { ...superSettings };
  config.hordeConfigs.forEach(p => {
    p.superDoorRules = [{ doorPath: doors[4], firstWave: 1, everyNWaves: 2, count: 1, intervalSeconds: 6 }];
    p.waves.forEach(w => { w.enemyGuids = ["apple", "apple"]; w.spawnTimes = [0, 3]; });
  });
  await open();
  assert.equal(await page.locator('.mode-wave-tabs [role="tab"]').count(), 1);
  await section("menus");
  await page.locator('[data-action="opening-fix"]').click();
  assert.match(await status(), /已修正 4 波/);
  await section("waves");
  assert.equal(await page.locator('.mode-wave-tabs [role="tab"]').count(), 2);
  await page.locator('[data-action="wave-tab"][data-group="1"]').click();
  assert.match(await summary(), /本波需\s*3\s*道菜/);
  saved = await save();
  saved.hordeConfigs.forEach(p => {
    assert.deepEqual(p.waves[0].enemyGuids, ["apple", "apple"]);
    assert.deepEqual(p.waves[1].enemyGuids, ["single", "apple"]);
    assert.deepEqual(p.waves.map(w => w.spawnTimes), [[0, 3], [0, 3]]);
  });

  // A missing single-dish catalog entry fails atomically and keeps unrelated unsaved edits.
  config = initial(); config.hordeSuper = { ...superSettings }; config.enemies = [enemies[1]];
  config.hordeConfigs[0].waves = [queuedWave()];
  config.hordeConfigs[1].waves = [{ id: "native", intervalSeconds: 5, recipeGuids: [first.guid], enemyGuids: ["apple"], spawnTimes: [0] }];
  config.hordeConfigs[2].waves = [queuedWave()]; config.hordeConfigs[3].waves = [queuedWave()];
  await open();
  await page.locator('[data-number="wave-0"]').fill("17");
  await section("menus");
  const beforeMissingWrites = writes.length;
  await page.locator('[data-action="opening-fix"]').click();
  assert.match(await status(), /目录中的面包敌人 unbread_a/);
  assert.equal(writes.length, beforeMissingWrites);
  await section("waves");
  assert.equal(await page.locator('[data-number="wave-0"]').inputValue(), "17");
  assert.match(await summary(), /本波需\s*8\s*道菜/);
  assert.equal(await page.locator('.mode-wave-card:visible [data-number^="queue-normal-"]').first().inputValue(), "0");
  assert.equal(await page.locator("[data-horde-editor]").getAttribute("data-dirty"), "1");
  // Real Unity GET can materialize the default-only inline class for an absent sidecar field.
  for (const players of [[], null]) {
    config = initial();
    config.hordeSmartConfig = { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5,
      staggerMinSeconds: 2, staggerMaxSeconds: 5, players };
    await open();
    await section("presets");
    await page.locator('[data-action="smart-config"]').click();
    await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('旧版空白智能配置'));
    assert.equal(await page.locator('[data-smart-player]').count(), 4);
    await page.locator('[data-cancel]').click();
    const normalized = await save();
    assert.equal(normalized.hordeSmartConfig, null, 'ordinary mode save succeeds through normalized empty-profile request');
  }
  assert.deepEqual(errors, []);
  assert.deepEqual(unexpected, []);
  console.log(`PASS shared menu cancel/apply/save, whole-party 9/6/3 adaptation and cancellation, required runtime enablement, independent edits, live dish totals, native/queue/late-ordinal opening fixes, repaired periodic-group isolation, atomic missing-catalog failure, 4 themes × 3 widths; screenshots ${screenshotDir}`);
} finally {
  await browser?.close();
  await server.close();
}
