// Candidate-editor integration only. The HTTP preview uses canned data, not a second balance algorithm.
// Production generation and scheduling are exercised by the C# smart/runtime harnesses.
import assert from 'node:assert/strict';
import { createServer } from '../node_modules/vite/dist/node/index.js';
import { mkdir } from 'node:fs/promises';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const root = fileURLToPath(new URL('../', import.meta.url));
const superSettings = { targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14 };
const template = { intervalSeconds: 20, recipeGuids: ['recipe', 'recipe'], enemyGuids: ['bread', 'bread', 'bread'],
  spawnTimes: [5, 25, 8], superEnemyCount: 0, spawnAfterIntro: true, doorQueues: [
    { doorPath: 'Design/A', normalCount: 2, level2Count: 0, superCount: 0, startTimeSeconds: 5, intervalSeconds: 20 },
    { doorPath: 'Design/Super', normalCount: 1, level2Count: 0, superCount: 0, startTimeSeconds: 8, intervalSeconds: 20 },
  ] };
const initial = { assetPath: 'Assets/LevelSets/fixture/data/smart/LevelInfo.asset', gameMode: 'Horde',
  targetHealth: 100, targetRepairSpeed: 2, targetRepairThreshold: 10, kitchenHealth: 200, minOrderCount: 1, maxOrderCount: 3,
  phases: [], enemies: [{ id: 'unbread_a', guid: 'bread' }, { id: 'unbread_c', guid: 'apple' }], hordeConfigs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100,
    waves: [1, 2].map(i => ({ ...structuredClone(template), id: `wave_${i}`, spawnAfterIntro: false })) })) };
let stored = structuredClone(initial), sourceRevision = 1, failPreview = false, capable = true;
const previews = [], writes = [];
function cannedPreview(request) {
  const config = structuredClone(request.config), settings = structuredClone(request.settings);
  config.hordeSuper ??= structuredClone(superSettings);
  const selected = request.scope === 'inspect' ? [] : request.scope === 'all' ? [0, 1, 2, 3] : [request.playerIndex];
  for (const p of selected) {
    const old = config.hordeConfigs[p].waves;
    const indices = request.scope === 'wave' ? [old.findIndex(w => w.id === request.waveId)]
      : Array.from({ length: settings.waveCount }, (_, i) => i);
    if (request.scope === 'all' || request.scope === 'player') config.hordeConfigs[p].waves = old.slice(0, settings.waveCount);
    for (const i of indices) {
      const id = old[i]?.id ?? `wave_${i + 1}`;
      config.hordeConfigs[p].waves[i] = { ...structuredClone(template), id, recipeGuids: [...(old[i]?.recipeGuids ?? request.recipeGuids)] };
      let row = settings.players[p].waves.find(row => row.waveId === id);
      if (!row) settings.players[p].waves.push(row = { waveId: id, difficultyOffset: 0, overrideTiming: false,
        firstSpawnDelaySeconds: 0, staggerMinSeconds: 0, staggerMaxSeconds: 0 });
      row.authoringHash = `fixture-${p}-${i}`; row.sourceHash = `fixture-source-${sourceRevision}`;
    }
  }
  config.hordeSmartConfig = settings;
  return { config, generatorVersion: 1, sourceHash: `fixture-source-${sourceRevision}`, warnings: [],
    stats: config.hordeConfigs.flatMap((player, p) => player.waves.map((wave, i) => {
      const active = (wave.doorQueues ?? []).filter(queue => queue.normalCount + queue.level2Count + queue.superCount > 0);
      const normalCount = active.reduce((sum, queue) => sum + queue.normalCount, 0);
      const level2Count = active.reduce((sum, queue) => sum + queue.level2Count, 0);
      const superCount = active.reduce((sum, queue) => sum + queue.superCount, 0);
      const totalCount = normalCount + level2Count + superCount;
      const firstSpawnSeconds = active.length ? Math.min(...active.map(queue => queue.startTimeSeconds)) : 0;
      const lastSpawnSeconds = active.length ? Math.max(...active.map(queue => queue.startTimeSeconds
        + (queue.normalCount + queue.level2Count + queue.superCount - 1) * queue.intervalSeconds)) : 0;
      return { playerIndex: p, waveId: wave.id,
      waveNumber: i + 1, difficulty: Math.max(...player.waves.slice(0, i + 1).map((prior, j) => Math.min(100,
        settings.players[p].difficulty + (settings.players[p].waves.find(record => record.waveId === prior.id)?.difficultyOffset ?? 0) + j * 5))), normalCount, level2Count, superCount,
      totalCount, totalDeliveries: normalCount + 2 * level2Count + 5 * superCount, doorCount: active.length,
      firstSpawnSeconds, lastSpawnSeconds, intervalSeconds: wave.intervalSeconds,
      minSpawnIntervalSeconds: active.length ? Math.min(...active.map(queue => queue.intervalSeconds)) : 0,
      estimatedSeconds: Math.ceil(Math.max(lastSpawnSeconds, firstSpawnSeconds + totalCount * 5)) + wave.intervalSeconds,
      authoringHash: `fixture-${p}-${i}`,
      sourceHash: `fixture-source-${sourceRevision}`, manualAdjusted: false,
      sourceChanged: Boolean(settings.players[p].waves.find(row => row.waveId === wave.id)?.sourceHash
        && settings.players[p].waves.find(row => row.waveId === wave.id).sourceHash !== `fixture-source-${sourceRevision}`) };
    })) };
}
const html = `<!doctype html><html data-theme="black-gold"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><link rel="icon" href="data:,"><link rel="stylesheet" href="/src/styles/tokens.css"><link rel="stylesheet" href="/src/style.css"><link rel="stylesheet" href="/src/styles/levelModeEditor.css"></head><body><div id="parent-host"></div><script type="module">
import { openHordeSmartConfigDialog } from '/src/hordeSmartConfig.ts';
import { openModal, closeModal } from '/src/modals.ts';
import { updateLevelModeConfig, fetchLevelModeConfig } from '/src/api.ts';
window.config = ${JSON.stringify(initial)}; window.applies = 0; window.failApply = false;
const parent = openModal('父编辑器', '<input id="parent-input" value="原草稿"><button id="smart">智能配置</button><button id="save">保存</button><span id="parent-state">clean</span>', '<button id="close">关闭</button>');
const host = parent.querySelector('[data-modal-backdrop]');
window.openSmart = () => openHordeSmartConfigDialog(window.config, ['recipe', 'recipe'], config => { if (window.failApply) throw new Error('fixture apply failure'); window.config = config; window.applies++; host.querySelector('#parent-state').textContent = 'dirty'; });
host.querySelector('#smart').onclick = window.openSmart;
host.querySelector('#save').onclick = async () => { await updateLevelModeConfig(window.config); window.config = await fetchLevelModeConfig(window.config.assetPath); host.querySelector('#parent-state').textContent = 'saved'; };
host.querySelector('#close').onclick = closeModal;
window.ready = true;
</script></body></html>`;
const server = await createServer({ root, configFile: false, cacheDir: path.join(os.tmpdir(), 'oc2-horde-smart-vite-cache'),
  server: { host: '127.0.0.1', port: 0 }, plugins: [{ name: 'smart-fixture', configureServer(server) {
    server.middlewares.use(async (req, res, next) => {
      const url = new URL(req.url, 'http://fixture');
      if (url.pathname === '/fixture.html') { res.setHeader('content-type', 'text/html'); return res.end(await server.transformIndexHtml(req.url, html)); }
      if (!url.pathname.startsWith('/api/')) return next();
      res.setHeader('content-type', 'application/json');
      if (url.pathname === '/api/health') return res.end(JSON.stringify({ ok: true, hordeSmartConfigVersion: capable ? 1 : 0 }));
      if (url.pathname === '/api/level/horde-smart-preview') {
        let data = ''; for await (const chunk of req) data += chunk;
        const request = JSON.parse(data); previews.push(structuredClone(request));
        if (failPreview) { res.statusCode = 400; return res.end('{"error":"fixture preview failure"}'); }
        return res.end(JSON.stringify(cannedPreview(request)));
      }
      if (url.pathname === '/api/level/mode-config') {
        if (req.method === 'POST') { let data = ''; for await (const chunk of req) data += chunk; stored = JSON.parse(data); writes.push(structuredClone(stored)); return res.end('{"ok":true}'); }
        return res.end(JSON.stringify(stored));
      }
      res.statusCode = 404; res.end('{"error":"unexpected request"}');
    });
  } }] });
let browser;
try {
  await server.listen();
  browser = await chromium.launch({ headless: true, ...(process.env.HORDE_UI_BROWSER_PATH ? { executablePath: process.env.HORDE_UI_BROWSER_PATH } : {}) });
  const page = await browser.newPage({ viewport: { width: 1280, height: 1000 } });
  const errors = []; page.on('pageerror', error => errors.push(error.message));
  let confirmResult = true; const dialogs = []; page.on('dialog', dialog => { dialogs.push(dialog.message()); confirmResult ? dialog.accept() : dialog.dismiss(); });
  await page.goto(`http://127.0.0.1:${server.httpServer.address().port}/fixture.html`);
  await page.waitForFunction(() => window.ready);
  const open = async () => { await page.locator('#smart').click(); await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.match(/设置参数|已恢复保存的参数/)); };
  const status = () => page.locator('[data-smart-status]').innerText();
  const generate = async scope => { await page.locator(`[data-smart-scope="${scope}"]`).click(); await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('候选已生成')); };
  await open();
  assert.equal(await page.locator('[data-smart-number="firstSpawnDelaySeconds"]').inputValue(), '5');
  assert.equal(await page.locator('[data-smart-number="staggerMinSeconds"]').inputValue(), '2');
  assert.equal(await page.locator('[data-smart-number="staggerMaxSeconds"]').inputValue(), '5');
  assert.equal(await page.locator('[data-smart-number="difficulty"]').inputValue(), '70');
  for (const [player, difficulty] of [[1, '80'], [2, '90'], [3, '100']]) {
    await page.locator(`[data-smart-player="${player}"]`).click();
    assert.equal(await page.locator('[data-smart-number="difficulty"]').inputValue(), difficulty);
  }
  await page.locator('[data-smart-player="0"]').click();
  await page.locator('[data-smart-number="difficulty"]').fill('40');
  await page.locator('[data-cancel]').click();
  assert.deepEqual(await page.evaluate(() => window.config), initial);
  assert.equal(await page.locator('#parent-input').inputValue(), '原草稿');
  assert.equal(previews.length, 0); assert.equal(writes.length, 0);
  await open();
  await page.locator('[data-smart-wave-count]').selectOption('3');
  await generate('all');
  assert.equal(await page.locator('[data-smart-wave]').count(), 3);
  assert.equal(await page.locator('[data-metric="dishes"]').count(), 1);
  assert.match(await page.locator('[data-smart-summary-header]').innerText(), /1P · 第 1 波/);
  assert.equal(await page.locator('[data-smart-summary-difficulty]').innerText(), '难度 70');
  await page.locator('[data-smart-wave="1"]').click();
  assert.match(await page.locator('[data-smart-summary-header]').innerText(), /1P · 第 2 波/);
  assert.equal(await page.locator('[data-smart-summary-difficulty]').innerText(), '难度 75');
  await page.locator('[data-smart-wave="0"]').click();
  assert.deepEqual(await page.evaluate(() => window.config), initial, 'preview never mutates parent');
  assert.equal(writes.length, 0);
  const firstSnapshot = await page.locator('.horde-smart-table').innerText();
  await page.locator('[data-smart-number="difficultyOffset"]').fill('8');
  assert.equal(await page.locator('[data-smart-apply]').isDisabled(), true);
  assert.match(await status(), /待确认重新生成/);
  assert.equal(await page.locator('.horde-smart-table').innerText(), firstSnapshot);
  assert.equal(await page.locator('[data-smart-scope="player"]').isEnabled(), true);
  await generate('wave');
  assert.equal(previews.at(-1).scope, 'wave'); assert.equal(previews.at(-1).settings.players[0].waves[0].difficultyOffset, 8);
  await page.locator('[data-smart-player="1"]').click();
  await page.locator('[data-smart-number="difficulty"]').fill('65');
  assert.equal(await page.locator('[data-smart-scope="wave"]').isDisabled(), true);
  failPreview = true;
  await page.locator('[data-smart-scope="player"]').click();
  await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('生成失败'));
  assert.match(await status(), /上次候选均已保留/); assert.equal(await page.locator('[data-smart-apply]').isDisabled(), true);
  failPreview = false; await generate('player');
  assert.equal(previews.at(-1).playerIndex, 1);
  await page.locator('[data-smart-player="0"]').click();
  await page.locator('[data-smart-override-timing]').check();
  assert.equal(await page.locator('[data-smart-number="wave-firstSpawnDelaySeconds"]').inputValue(), '5');
  assert.equal(await page.locator('[data-smart-number="wave-staggerMinSeconds"]').inputValue(), '2');
  assert.equal(await page.locator('[data-smart-number="wave-staggerMaxSeconds"]').inputValue(), '5',
    'enabling a zero-placeholder time override initializes usable inherited settings');
  await page.locator('[data-smart-number="wave-firstSpawnDelaySeconds"]').fill('9');
  await generate('wave');
  const override = previews.at(-1).settings.players[0].waves[0];
  assert.equal(override.overrideTiming, true); assert.equal(override.firstSpawnDelaySeconds, 9);
  // A partial regeneration must not make earlier generated-but-now-stale candidates applicable.
  sourceRevision++;
  await page.locator('[data-smart-scope="wave"]').click();
  await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('其它候选已'));
  assert.equal(await page.locator('[data-smart-apply]').isDisabled(), true);
  assert.equal(await page.locator('[data-smart-scope="all"]').isEnabled(), true);
  assert.equal(await page.locator('[data-smart-scope="wave"]').isDisabled(), true);
  assert.equal(await page.evaluate(() => window.applies), 0);
  await generate('all');
  // Live-source invalidation is also checked immediately before leaving the modal.
  sourceRevision++;
  await page.locator('[data-smart-apply]').click();
  await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('候选已过期'));
  assert.equal(await page.evaluate(() => window.applies), 0);
  await generate('all');
  const applyDialogsBefore = dialogs.length;
  await page.locator('[data-smart-apply]').click();
  await page.locator('.horde-smart-modal').waitFor({ state: 'detached' });
  assert.equal(await page.locator('#parent-state').innerText(), 'dirty');
  assert.equal(await page.evaluate(() => window.applies), 1); assert.equal(writes.length, 0);
  assert.equal(dialogs.length, applyDialogsBefore,
    'clicking direct overwrite applies the reviewed candidate without a second modal confirmation');
  await page.locator('#save').click();
  await page.waitForFunction(() => document.querySelector('#parent-state')?.textContent === 'saved');
  assert.equal(writes.length, 1); assert.equal(stored.hordeSmartConfig.players[1].difficulty, 65);
  await page.evaluate(() => {
    window.config.hordeConfigs[0].waves[0].intervalSeconds = 77;
    window.config.hordeConfigs[1].waves[1].intervalSeconds = 78;
  });
  const beforeScoped = await page.evaluate(() => structuredClone(window.config));
  sourceRevision++; // Historical unchanged waves may already have stale generation provenance.
  await open();
  assert.equal(previews.at(-1).scope, 'inspect', 'reopening inspects without regeneration');
  assert.match(await page.locator('[data-smart-summary]').innerText(), /依据已变化/);
  assert.equal(await page.locator('[data-smart-apply]').isEnabled(), true, 'an inspected saved candidate can be explicitly applied');
  assert.deepEqual(await page.evaluate(() => window.config), beforeScoped);
  assert.equal(await page.locator('[data-smart-wave-count]').inputValue(), '3');
  await page.locator('[data-smart-player="1"]').click();
  assert.equal(await page.locator('[data-smart-number="difficulty"]').inputValue(), '65');
  await page.locator('[data-smart-wave="1"]').click();
  await page.locator('[data-smart-number="difficultyOffset"]').fill('4');
  await generate('wave');
  assert.equal(previews.at(-1).scope, 'wave');
  assert.equal(previews.at(-1).waveId, 'wave_2');
  assert.equal(await page.locator('[data-smart-apply]').isEnabled(), true,
    'pre-existing stale historical waves outside the session generation set do not force an overwrite');
  await page.locator('[data-smart-apply]').click();
  await page.locator('.horde-smart-modal').waitFor({ state: 'detached' });
  await page.locator('#parent-state').waitFor();
  const afterScoped = await page.evaluate(() => window.config);
  assert.equal(afterScoped.hordeConfigs[1].waves[1].intervalSeconds, 20, 'only requested hand-edited wave is regenerated');
  assert.deepEqual(afterScoped.hordeConfigs[0], beforeScoped.hordeConfigs[0], 'other player hand edits remain intact');
  assert.deepEqual(afterScoped.hordeConfigs.slice(2), beforeScoped.hordeConfigs.slice(2));
  assert.deepEqual(afterScoped.hordeConfigs[1].waves[0], beforeScoped.hordeConfigs[1].waves[0]);
  assert.deepEqual(afterScoped.hordeConfigs[1].waves[2], beforeScoped.hordeConfigs[1].waves[2]);
  assert.deepEqual(afterScoped.hordeSmartConfig.players[0], beforeScoped.hordeSmartConfig.players[0]);
  assert.equal(writes.length, 1, 'scoped candidate application still does not save');
  await open();
  await generate('all');
  assert.equal(await page.locator('.horde-smart-metric').count(), 4, 'wave overview is presented as four separate metric cards');
  const accentColors = await page.locator('[data-smart-range="difficulty"], [data-smart-range="difficultyOffset"]')
    .evaluateAll(inputs => inputs.map(input => getComputedStyle(input).accentColor));
  assert.notEqual(accentColors[0], accentColors[1], 'overall difficulty and per-wave tuning use separate colors');
  const firstNormal = page.locator('[data-smart-queue-field="normalCount"][data-smart-queue-index="0"]');
  await firstNormal.fill('257');
  await firstNormal.dispatchEvent('change');
  assert.match(await status(), /范围内的非负整数/);
  assert.equal(await page.locator('[data-smart-queue-field="normalCount"][data-smart-queue-index="0"]').inputValue(), '2',
    'invalid manual table values leave the last candidate intact');
  const setTableValue = async (selector, value) => {
    const input = page.locator(selector); await input.fill(String(value)); await input.dispatchEvent('change');
  };
  await setTableValue('[data-smart-queue-field="normalCount"][data-smart-queue-index="0"]', 3);
  await setTableValue('[data-smart-queue-field="startTimeSeconds"][data-smart-queue-index="0"]', 11);
  await setTableValue('[data-smart-queue-field="intervalSeconds"][data-smart-queue-index="0"]', 7);
  await setTableValue('[data-smart-wave-interval]', 33);
  assert.equal(await page.locator('[data-smart-queue-row="0"] [data-smart-queue-total]').innerText(), '3／3');
  assert.equal(await page.locator('[data-metric="monsters"] strong').innerText(), '4只');
  assert.equal(await page.locator('[data-metric="rest"] strong').innerText(), '33s 休息');
  assert.match(await page.locator('[data-metric="rest"]').innerText(), /手调后重新生成可刷新估时/);
  assert.match(await page.locator('[data-smart-summary-header]').innerText(), /已手动调整/);
  await page.locator('[data-smart-apply]').click();
  await page.locator('#parent-state').waitFor();
  const manuallyApplied = await page.evaluate(() => window.config.hordeConfigs[0].waves[0]);
  assert.equal(manuallyApplied.doorQueues[0].normalCount, 3);
  assert.equal(manuallyApplied.doorQueues[0].startTimeSeconds, 11);
  assert.equal(manuallyApplied.doorQueues[0].intervalSeconds, 7);
  assert.equal(manuallyApplied.intervalSeconds, 33);
  assert.deepEqual(manuallyApplied.enemyGuids, ['bread', 'bread', 'bread', 'bread'], 'ordinary queue edits compile to single-dish bread');
  assert.deepEqual(manuallyApplied.spawnTimes.slice(0, 3), [11, 18, 25]);
  assert.equal(writes.length, 1, 'manual candidate application remains a draft-only operation');
  await open();
  assert.equal(await page.locator('[data-smart-apply]').isEnabled(), true, 'an inspected saved candidate is ready for explicit application');
  assert.equal(await page.locator('[data-metric="monsters"] strong').innerText(), '4只');
  const existingQueueLevel2 = page.locator('[data-smart-queue-field="level2Count"][data-smart-queue-index="0"]');
  await existingQueueLevel2.fill('1'); await existingQueueLevel2.dispatchEvent('change');
  assert.equal(await page.locator('[data-metric="monsters"] strong').innerText(), '5只');
  assert.equal(await page.locator('[data-smart-queue-row="0"] [data-smart-queue-total]').innerText(), '4／5');
  assert.equal(await page.locator('[data-smart-apply]').isEnabled(), true,
    'a direct edit to an inspected existing wave creates an applicable draft candidate');
  await page.locator('[data-smart-apply]').click();
  await page.locator('.horde-smart-modal').waitFor({ state: 'detached' });
  const inspectedEdit = await page.evaluate(() => window.config.hordeConfigs[0].waves[0]);
  assert.equal(inspectedEdit.doorQueues[0].level2Count, 1);
  assert.deepEqual(inspectedEdit.enemyGuids, ['bread', 'bread', 'bread', 'apple', 'bread']);
  assert.equal(writes.length, 1, 'editing an inspected wave does not persist the parent asset');
  await open();
  const beforeFailedApply = await page.evaluate(() => ({ config: structuredClone(window.config), applies: window.applies }));
  await page.evaluate(() => { window.failApply = true; });
  await page.locator('[data-smart-apply]').click();
  await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('fixture apply failure'));
  assert.equal(await page.locator('.horde-smart-modal').isVisible(), true, 'callback errors retain the smart dialog');
  assert.equal(await page.locator('[data-smart-status]').isVisible(), true, 'callback errors are visible within the retained dialog');
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 1000 });
    for (const selector of ['[data-smart-status]', '[data-smart-apply]']) {
      assert.equal(await page.locator(selector).evaluate(node => {
        const bounds = node.getBoundingClientRect();
        return bounds.top >= 0 && bounds.bottom <= innerHeight;
      }), true, `smart application and error feedback share the ${width}px viewport`);
    }
  }
  await page.setViewportSize({ width: 1280, height: 1000 });
  assert.equal(await page.locator('[data-smart-status]').getAttribute('role'), 'alert');
  assert.equal(await page.locator('[data-smart-apply]').isEnabled(), true, 'callback errors leave the candidate available for retry');
  assert.deepEqual(await page.evaluate(() => ({ config: window.config, applies: window.applies })), beforeFailedApply);
  assert.equal(writes.length, 1, 'callback failure leaves saved assets intact');
  await page.evaluate(() => { window.failApply = false; });
  await page.locator('[data-smart-apply]').click();
  await page.locator('.horde-smart-modal').waitFor({ state: 'detached' });
  assert.equal(await page.evaluate(() => window.applies), beforeFailedApply.applies + 1, 'the retained candidate applies on retry');
  assert.deepEqual(await page.evaluate(() => window.config), beforeFailedApply.config);
  await open();
  const screenshots = path.join(os.tmpdir(), 'oc2-horde-smart-browser'); await mkdir(screenshots, { recursive: true });
  for (const theme of ['black-gold', 'pink', 'sky-blue', 'white']) for (const width of [390, 700, 1280]) {
    await page.setViewportSize({ width, height: 1000 });
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1), `${theme}/${width}: no viewport overflow`);
    const table = page.locator('.mode-table-scroll');
    assert.equal(await table.count(), 1);
    const settingsColumns = await page.locator('.horde-smart-settings-grid').evaluate(element => getComputedStyle(element).gridTemplateColumns.split(' ').length);
    assert.equal(settingsColumns, width > 1000 ? 4 : width > 600 ? 2 : 1,
      `${theme}/${width}: unified generation settings remain in one row on desktop`);
    const unreachable = await page.locator('[data-smart-number]').evaluateAll(inputs => inputs.filter(input => {
      const r = input.getBoundingClientRect(); return r.width && (r.left < -1 || r.right > innerWidth + 1);
    }).length);
    assert.equal(unreachable, 0, `${theme}/${width}: inputs stay inside viewport`);
    if (width === 390) await page.screenshot({ path: path.join(screenshots, `${theme}-${width}.png`), fullPage: true });
  }
  await page.evaluate(() => document.documentElement.dataset.theme = 'black-gold');
  for (const width of [390, 1280]) {
    await page.setViewportSize({ width, height: 1000 });
    await page.locator('.horde-smart-summary').scrollIntoViewIfNeeded();
    await page.screenshot({ path: path.join(screenshots, `preview-table-${width}.png`), fullPage: true });
  }
  await page.locator('[data-cancel]').click();
  capable = false;
  await page.locator('#smart').click();
  await page.waitForFunction(() => document.querySelector('[data-smart-status]')?.textContent.includes('不支持'));
  assert.equal(await page.locator('[data-smart-scope="all"]').isDisabled(), true);
  await page.locator('[data-cancel]').click();
  capable = true;
  const unityShell = { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5 };
  for (const profile of [{ ...unityShell, players: [] }, { ...unityShell, players: null }, unityShell, {}]) {
    await page.evaluate(profile => { window.config = { ...window.config, hordeSmartConfig: profile }; }, profile);
    const originalProfileConfig = await page.evaluate(() => JSON.stringify(window.config));
    const previewCount = previews.length;
    await open();
    assert.equal(await page.locator('[data-smart-player]').count(), 4, 'Unity phantom renders the complete default player controls');
    assert.equal(await page.locator('[data-smart-number="difficulty"]').inputValue(), '70');
    assert.equal(await page.locator('[data-smart-number="firstSpawnDelaySeconds"]').inputValue(), '5');
    assert.match(await status(), /旧版空白智能配置/);
    assert.equal(previews.length, previewCount, 'phantom authoring is not inspected as an existing profile');
    await generate('all');
    assert.equal(previews.at(-1).config.hordeSmartConfig, null, 'preview serializes a normalized clone for an older Bridge');
    await page.locator('[data-cancel]').click();
    assert.equal(await page.evaluate(() => JSON.stringify(window.config)), originalProfileConfig,
      'fallback, generation and cancel leave original phantom metadata and all waves untouched');
    const beforeSaveJson = await page.evaluate(() => JSON.stringify(window.config));
    await page.evaluate(async () => {
      const { updateLevelModeConfig } = await import('/src/api.ts');
      await updateLevelModeConfig(window.config);
    });
    assert.equal(writes.at(-1).hordeSmartConfig, null, 'direct save strips only the proven phantom shell from the request clone');
    assert.equal(await page.evaluate(() => JSON.stringify(window.config)), beforeSaveJson, 'API save never mutates its caller');
  }
  for (const profile of [
    { version: 1 },
    { players: [] },
    { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, players: null },
    { ...unityShell, players: [{ difficulty: 37, waves: [] }] },
    { ...unityShell, firstSpawnDelaySeconds: 7, players: [] },
    { ...unityShell, version: 2, players: [] },
    { ...unityShell, players: [{ difficulty: 70, waves: null }, { difficulty: 80, waves: [] }, { difficulty: 90, waves: [] }, { difficulty: 100, waves: [] }] },
  ]) {
    await page.evaluate(profile => { window.config.hordeSmartConfig = profile; }, profile);
    const before = await page.evaluate(() => JSON.stringify(window.config));
    const previewCount = previews.length, writeCount = writes.length;
    await page.locator('#smart').click();
    await page.locator('[data-smart-profile-error]').waitFor();
    assert.match(await page.locator('[data-smart-profile-error]').innerText(), /保留/);
    assert.equal(await page.locator('[data-smart-apply]').isDisabled(), true);
    assert.equal(await page.locator('[data-smart-scope]').count(), 0, 'partial/future profiles cannot silently regenerate defaults');
    await page.locator('[data-cancel]').click();
    const error = await page.evaluate(async () => {
      const { updateLevelModeConfig } = await import('/src/api.ts');
      try { await updateLevelModeConfig(window.config); return null; } catch (error) { return error.message; }
    });
    assert.match(error, /保留/);
    assert.equal(previews.length, previewCount); assert.equal(writes.length, writeCount);
    assert.equal(await page.evaluate(() => JSON.stringify(window.config)), before, 'invalid existing values are preserved for repair');
  }
  assert.deepEqual(errors, []);
  console.log(`PASS smart candidate isolation, scoped pending/regeneration, time overrides, stale-source guard, save/restore, inspected candidate application, callback failure/retry, capability gate, real Unity phantom-profile fallback/save, partial/future preservation, four themes and three widths; screenshots ${screenshots}`);
} finally { await browser?.close(); await server.close(); }
