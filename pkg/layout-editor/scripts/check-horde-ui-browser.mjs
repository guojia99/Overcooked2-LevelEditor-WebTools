// Optional real-browser check. PLAYWRIGHT_MODULE can point to an installed playwright-core module.
import assert from "node:assert/strict";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createServer } from "../web/node_modules/vite/dist/node/index.js";

const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || "playwright");
const root = fileURLToPath(new URL("../web/", import.meta.url));
const artifacts = process.env.HORDE_UI_SCREENSHOT_DIR || os.tmpdir();
const recipes = ["番茄沙拉", "生菜沙拉", "黄瓜沙拉", "芝士汉堡", "牛肉汉堡", "番茄意面"]
  .map((nameZh, i) => ({ guid: `recipe-${i}`, id: `Recipe_${i}`, nameZh }));
let config = {
  assetPath: "Assets/LevelSets/fixture/data/level/LevelInfo.asset", gameMode: "Horde",
  targetHealth: 100, kitchenHealth: 1000, targetRepairSpeed: 2, targetRepairThreshold: 10,
  minOrderCount: 1, maxOrderCount: 3, phases: [],
  hordeConfigs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 100, waves: Array.from({ length: 8 }, (_, i) => ({
    id: `wave_${i + 1}`, intervalSeconds: i < 5 ? 5 : 10,
    recipeGuids: i < 5 ? ["recipe-0", "recipe-1", "recipe-0"] : ["recipe-3", "recipe-4"],
    enemyGuids: ["enemy-0", "enemy-0", "enemy-1"], spawnTimes: [0, 0, 10],
  })) })),
  enemies: [{ guid: "enemy-0", id: "biscuit", nameZh: "饼干敌人" }, { guid: "enemy-1", id: "candy", nameZh: "糖果敌人" }],
};
let writes = 0;
const html = `<!doctype html><html data-theme="black-gold"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><link rel="stylesheet" href="/src/styles/tokens.css"><link rel="stylesheet" href="/src/style.css"><style>body{height:auto;overflow:auto;background:var(--ui-bg-page);padding:24px}.fixture{max-width:1000px;margin:auto;background:var(--ui-bg-modal);padding:24px;border-radius:12px}@media(max-width:600px){body{padding:8px}.fixture{padding:12px}}</style></head><body><main class="fixture"><div class="modal-body"><div id="host"></div></div></main><script type="module">import {mountLevelModeEditor} from '/src/levelModeEditor.ts'; const detail = {gameMode:'Horde',minOrderCount:1,maxOrderCount:3,configs:Array.from({length:4},()=>({targetRepairCostMax:100}))}; await mountLevelModeEditor(document.querySelector('#host'),'fixture',${JSON.stringify(config.assetPath)},detail,async()=>{},{standaloneHorde:true}); window.ready=true;</script></body></html>`;
const server = await createServer({ root, configFile: false, cacheDir: path.join(os.tmpdir(), "oc2-horde-ui-vite-cache"), server: { host: "127.0.0.1", port: 0 }, plugins: [{ name: "horde-fixture", configureServer(server) {
  server.middlewares.use(async (req, res, next) => {
    const urlPath = req.url.split("?")[0];
    if (urlPath === "/fixture.html") { res.setHeader("content-type", "text/html"); res.end(html); return; }
    if (urlPath === "/api/recipes") { res.setHeader("content-type", "application/json"); res.end(JSON.stringify({ recipes })); return; }
    if (urlPath !== "/api/level/mode-config") { next(); return; }
    res.setHeader("content-type", "application/json");
    if (req.method === "POST") {
      let body = ""; for await (const chunk of req) body += chunk;
      config = JSON.parse(body); writes++; res.end('{"ok":true}');
    } else res.end(JSON.stringify(config));
  });
} }] });
let browser;
try {
  await server.listen();
  const address = server.httpServer.address();
  browser = await chromium.launch({ ...(process.env.HORDE_UI_BROWSER_PATH ? { executablePath: process.env.HORDE_UI_BROWSER_PATH } : {}), headless: true });
  const page = await browser.newPage({ viewport: { width: 1280, height: 1100 }, deviceScaleFactor: 1 });
  const errors = [];
  page.on("pageerror", error => errors.push(error.message));
  page.on("dialog", dialog => dialog.accept());
  await page.goto(`http://127.0.0.1:${address.port}/fixture.html`);
  await page.waitForFunction(() => window.ready);
  const waveSection = async (group, section) => {
    await page.locator('[data-horde-tab="waves"]').click();
    await page.locator(`[data-action="wave-tab"][data-group="${group}"]`).click();
    await page.locator(`.mode-wave-card[data-group="${group}"] [data-action="wave-section"][data-wave-section="${section}"]`).click();
    assert.equal(await page.locator('.mode-wave-card:visible').count(), 1);
  };
  assert.equal(await page.locator(".mode-wave-card").count(), 2);
  assert.match(await page.locator(".mode-wave-title").first().innerText(), /第 1–5 波/);
  await waveSection(0, "menu");
  assert.equal(await page.locator("[data-menu-count]").first().innerText(), "3");
  assert.equal(await page.locator(".mode-selected-recipes").first().isVisible(), true);
  await page.screenshot({ path: path.join(artifacts, "horde-desktop.png"), fullPage: true });
  await waveSection(0, "manage");
  await page.locator('[data-split-wave="0"]').fill("3");
  await page.locator('[data-action="group-split"][data-group="0"]').click();
  assert.equal(await page.locator(".mode-wave-card").count(), 4);
  await waveSection(1, "setup");
  await page.locator('[data-number="wave-2"]').fill("17");
  await page.locator('[data-action="player"][data-player="1"]').click();
  await page.locator('[data-action="player"][data-player="0"]').click();
  assert.equal(await page.locator('[data-number="wave-2"]').inputValue(), "17");
  await page.locator('[data-action="save"]').click();
  await page.waitForFunction(() => document.querySelector("[data-mode-status]").textContent.includes("回读确认"));
  assert.equal(writes, 1);
  assert.deepEqual(config.hordeConfigs[0].waves.map(wave => wave.intervalSeconds), [5, 5, 17, 5, 5, 10, 10, 10]);
  assert.deepEqual(config.hordeConfigs[0].waves[2].recipeGuids, ["recipe-0", "recipe-1", "recipe-0"]);
  assert.equal(config.hordeConfigs[1].waves[2].intervalSeconds, 5);
  // Hidden invalid controls must produce a status rather than a browser focus failure.
  await waveSection(0, "setup");
  await page.locator('[data-number="wave-0"]').fill("-1");
  await waveSection(1, "menu");
  await page.locator('[data-action="save"]').click();
  assert.match(await page.locator("[data-mode-status]").innerText(), /第 1 波.*间隔/);
  assert.equal(writes, 1);
  await waveSection(0, "setup");
  await page.locator('[data-number="wave-0"]').fill("5");
  await waveSection(0, "menu");
  for (const theme of ["black-gold", "pink", "sky-blue", "white"]) {
    await page.evaluate(theme => document.documentElement.dataset.theme = theme, theme);
    for (const width of [1280, 700, 390]) {
      await page.setViewportSize({ width, height: 1000 });
      for (const pane of ["settings", "rules", "presets", "setup", "menu", "preview", "manage"]) {
        if (["settings", "rules", "presets"].includes(pane)) {
          await page.locator(`[data-horde-tab="${pane}"]`).click();
          const summary = pane === "rules" ? ".mode-player-copy > summary" : pane === "presets" ? ".mode-nine-preset > summary" : null;
          if (summary && !await page.locator(summary).evaluate(node => node.parentElement.open)) await page.locator(summary).click();
        } else await waveSection(0, pane);
        const overflow = await page.evaluate(() => ({ width: innerWidth, scroll: document.documentElement.scrollWidth,
          controls: [...document.querySelectorAll(".level-mode-editor input,.level-mode-editor select,.level-mode-editor button")]
            .filter(node => node.getClientRects().length && (node.getBoundingClientRect().right > innerWidth + 1 || node.getBoundingClientRect().left < -1))
            .map(node => node.outerHTML.slice(0, 180)),
        }));
        assert(overflow.scroll <= overflow.width + 1, JSON.stringify({ theme, pane, ...overflow }));
        assert.deepEqual(overflow.controls, [], JSON.stringify({ theme, pane, ...overflow }));
      }
    }
  }
  await waveSection(0, "menu");
  await page.screenshot({ path: path.join(artifacts, "horde-mobile.png"), fullPage: true });
  assert.deepEqual(errors, []);
  console.log(JSON.stringify({ result: "passed", screenshots: ["horde-desktop.png", "horde-mobile.png"], themes: 4, widths: [1280, 700, 390], writes }));
} finally {
  await browser?.close();
  await server.close();
}
