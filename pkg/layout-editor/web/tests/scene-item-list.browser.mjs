// Frontend-only browser regression; no Unity requests or scene writes.
import assert from "node:assert/strict";
import { readdir } from "node:fs/promises";
import { homedir } from "node:os";
import path from "node:path";
import { pathToFileURL, fileURLToPath } from "node:url";
import { createServer } from "vite";

const root = fileURLToPath(new URL("../", import.meta.url));
let playwright = process.env.PLAYWRIGHT_MODULE;
if (!playwright) {
  const cache = path.join(homedir(), ".npm/_npx");
  for (const entry of await readdir(cache)) {
    try {
      playwright = path.join(cache, entry, "node_modules/playwright/index.mjs");
      await import(pathToFileURL(playwright).href);
      break;
    } catch { playwright = undefined; }
  }
}
const { chromium } = await import(playwright ? pathToFileURL(playwright).href : "playwright");
const html = `<!doctype html><html><head><meta charset="utf-8">
<link rel="icon" href="data:,"></head><body><div id="app"></div>
<script type="module">
import '/src/styles/tokens.css';
import '/src/style.css';
import { S } from '/src/editor/state.ts';
import { buildLayoutDom } from '/src/editor/dom.ts';
import { refreshSceneItemList, initLayerVisBulkButtons, renderRightPanel, updatePanelTabButtons } from '/src/editor/panels.ts';
buildLayoutDom();
S.currentLayer = 'decor';
S.activeRightTab = 'items';
const item = (key, name, id, category, tier) => {
  const assetPath = 'Assets/test/' + id + '.prefab';
  const guid = id;
  S.catalogByGuid.set(guid, { guid, id, assetPath, nameZh: name, category, layoutTier: tier });
  return { _editorKey: key, instanceId: key, prefabGuid: guid, prefabAssetPath: assetPath,
    displayName: name, localPosition: { x: 0, y: 0, z: 0 }, _wx: 0, _wz: 0 };
};
S.items = Array.from({ length: 8 }, (_, i) => item('bridge-' + i, '吊桥02', 'Bridge02', 'decor'));
S.items.push(item('tree', '树木', 'Tree', 'decor'));
S.items.push(item('core-1', '桌台', 'Counter', 'work', 'core'), item('core-2', '桌台', 'Counter', 'work', 'core'));
S.corePaletteGroupMeta.set('work', '工作台');
S.floors = [{ _key: 'floor-1', displayName: '测试地板', materialName: 'Stone', surfaceKind: 'floor' }];
initLayerVisBulkButtons();
refreshSceneItemList();
window.diag = { S, refreshSceneItemList, renderRightPanel, updatePanelTabButtons };
</script></body></html>`;
const server = await createServer({ root, configFile: false,
  server: { host: "127.0.0.1", port: 0 },
  plugins: [{ name: "scene-list-fixture", configureServer(server) {
    server.middlewares.use(async (req, res, next) => {
      if (!req.url?.startsWith("/layout/fixture/list")) return next();
      res.setHeader("Content-Type", "text/html");
      res.end(await server.transformIndexHtml(req.url, html));
    });
  } }],
});
let browser;
try {
  await server.listen();
  browser = await chromium.launch({ channel: "chrome", headless: true });
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  const errors = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await page.route("**/api/**", (route) => route.abort());
  await page.goto(`http://127.0.0.1:${server.httpServer.address().port}/layout/fixture/list`);
  await page.waitForFunction(() => window.diag);
  const bridge = page.locator("#scene-items-body details.layer-group").filter({ has: page.locator(".layer-group-title", { hasText: "吊桥02" }) });
  assert.equal(await bridge.count(), 1);
  assert.equal(await bridge.locator(".scene-item-row").count(), 8);
  assert.equal(await bridge.getAttribute("open"), null);
  await bridge.locator("summary").click();
  assert.equal(await bridge.locator(".scene-item-row:visible").count(), 8);
  await page.evaluate(() => window.diag.refreshSceneItemList());
  assert.equal(await bridge.locator(".scene-item-row:visible").count(), 8);
  await page.locator("#scene-groups-collapse-all").click();
  assert.equal(await page.locator("#scene-items-body details[open]").count(), 0);
  await page.evaluate(() => window.diag.refreshSceneItemList());
  assert.equal(await page.locator("#scene-items-body details[open]").count(), 0);
  await bridge.locator("summary").click();
  assert.equal(await page.locator("#scene-items-body details[open]").count(), 1);
  const search = page.locator("#scene-items-search");
  await search.fill("  吊桥02  ");
  assert.equal(await page.locator("#scene-items-body .scene-item-row").count(), 8);
  assert.equal(await page.locator("#scene-items-count").textContent(), "（8 / 9）");
  await search.fill("bRiDgE02");
  assert.equal(await page.locator("#scene-items-body .scene-item-row").count(), 8);
  await page.locator("#scene-groups-collapse-all").click();
  await search.fill("");
  assert.equal(await page.locator("#scene-items-body details[open]").count(), 0);
  await search.fill("<missing>");
  assert.match(await page.locator("#scene-items-body").textContent(), /没有匹配/);
  await search.fill("");
  assert.equal(await page.locator("#scene-items-body .scene-item-row").count(), 9);
  await page.locator("#scene-groups-expand-all").click();
  assert.equal(await page.locator("#scene-items-body details:not([open])").count(), 0);
  await page.evaluate(() => { window.diag.S.currentLayer = 'items'; window.diag.refreshSceneItemList(); });
  const counters = page.locator(".scene-name-group");
  assert.equal(await counters.count(), 1);
  assert.match(await counters.locator("summary").textContent(), /桌台（2）/);
  assert.equal(await counters.getAttribute("open"), null);
  await counters.locator("summary").focus();
  await page.keyboard.press("Enter");
  assert.equal(await counters.locator(".scene-item-row:visible").count(), 2);
  await page.evaluate(() => window.diag.refreshSceneItemList());
  assert.equal(await counters.locator(".scene-item-row:visible").count(), 2);
  await page.evaluate(() => { window.diag.S.currentLayer = 'floor'; window.diag.refreshSceneItemList(); });
  await search.fill("stone");
  assert.equal(await page.locator("#scene-items-body [data-floor-key]").count(), 1);
  await page.evaluate(() => { window.diag.S.activeRightTab = 'triggers'; window.diag.updatePanelTabButtons(); });
  assert.equal(await page.locator("#scene-list-tools").isVisible(), false);
  await page.evaluate(() => { window.diag.S.activeRightTab = 'items'; window.diag.updatePanelTabButtons(); });
  assert.equal(await page.locator("#scene-list-tools").isVisible(), true);
  await page.setViewportSize({ width: 390, height: 844 });
  const fits = await page.locator("#scene-list-tools").evaluate((el) => el.scrollWidth <= el.clientWidth);
  assert.equal(fits, true);
  if (process.env.SCENE_LIST_SCREENSHOT) {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.evaluate(() => { window.diag.S.currentLayer = 'decor'; window.diag.refreshSceneItemList(); });
    await search.fill("");
    await page.locator("#scene-groups-collapse-all").click();
    await page.locator("#items-panel").screenshot({ path: process.env.SCENE_LIST_SCREENSHOT });
  }
  assert.deepEqual(errors, []);
  console.log("PASS scene item list: same-name grouping, folding persistence, bulk controls, name/ID search, keyboard, floors, tabs, narrow panel");
} finally {
  await browser?.close();
  await server.close();
}
