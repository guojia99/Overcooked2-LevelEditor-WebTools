// Offline UI smoke test. Point PLAYWRIGHT_MODULE to an installed playwright-core if needed.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createServer } from '../web/node_modules/vite/dist/node/index.js';

const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const root = fileURLToPath(new URL('../web/', import.meta.url));
const read = file => JSON.parse(readFileSync(join(root, 'public', file)));
const recipes = Object.values(read('recipes.json').groupFiles).flatMap(file => read(file).recipes);
const guid = id => recipes.find(r => r.id === id).guid;
const level = {
  levelInfoAssetPath: 'Assets/LevelSets/test/data/one/LevelInfo.asset', levelName: '用具统计测试', gameMode: 'Campaign',
  recipeGuids: ['Breakfast_Bacon_Egg', 'BreakfastUltimateBurger', 'Web_FriedRice_Egg', 'DLC08_MD_burger_fries'].map(guid),
  nativeRecipeGuids: [guid('Smoothie_Strawberry')],
};
const fixture = `<!doctype html><html data-theme="black-gold"><head><meta charset="utf-8">
<link rel="stylesheet" href="/src/styles/tokens.css"><link rel="stylesheet" href="/src/style.css"><link rel="stylesheet" href="/src/recipeList.css"></head>
<body><script type="module">
import { S } from '/src/editor/state.ts';
import { openRecipesDialog } from '/src/editor/ui/recipesDialogs.ts';
S.scenePath='Assets/LevelSets/test/scenes/one.unity'; S.currentLevelSet='test';
await openRecipesDialog({openTab: 'selected'});
</script></body></html>`;
const api = { '/api/level-recipes': level, '/api/recipes': { recipes }, '/api/health': { recipeApi: true }, '/api/level/optional-presets': { items: [] } };
const errors = [];
const server = await createServer({ root, configFile: false, cacheDir: join(tmpdir(), 'oc2-recipe-usage-vite-cache'),
  server: { host: '127.0.0.1', port: 0, fs: { allow: [join(root, '..')] } },
  plugins: [{ name: 'usage-fixture', configureServer(server) {
    server.middlewares.use((req, res, next) => {
      const path = req.url.split('?')[0];
      if (path === '/fixture.html') { res.setHeader('Content-Type', 'text/html'); res.end(fixture); return; }
      if (!path.startsWith('/api/')) return next();
      if (req.method === 'GET' && path === '/api/custom-recipes/icon') {
        req.url = '/icons/_placeholder.png';
        return next();
      }
      if (req.method !== 'GET' || !api[path]) errors.push(`${req.method} ${path}`);
      res.setHeader('Content-Type', 'application/json'); res.end(JSON.stringify(api[path] ?? {}));
    });
  } }],
});
let browser;
try {
  await server.listen();
  browser = await chromium.launch({ headless: true, executablePath: process.env.RECIPE_UI_BROWSER_PATH });
  const page = await browser.newPage({ viewport: { width: 1300, height: 850 } });
  page.setDefaultTimeout(7000);
  page.on('pageerror', e => { errors.push(e.message); console.error(e.stack); });
  const usage = page.locator('#rw-usage');
  const chip = id => usage.locator(`[data-usage="${id}"]`);
  const dishes = usage.locator('.rw-usage-dishes');
  await page.goto(`http://127.0.0.1:${server.httpServer.address().port}/fixture.html`);
  await chip('GriddlePan').click();
  assert.match(await dishes.innerText(), /煎盘 · 2 道.*培根煎蛋早餐.*搅拌早餐巨无霸堡/);
  if (process.env.RECIPE_UI_SCREENSHOT) await page.screenshot({ path: process.env.RECIPE_UI_SCREENSHOT });
  await usage.locator('select').selectOption('level');
  assert.match(await usage.innerText(), /共 5 道/);
  assert.match(await chip('CleanGlassStack').innerText(), /1 道/);
  await usage.locator('select').selectOption('selected');
  await page.locator('.rw-recipe-pick:has([data-recipe-id="Breakfast_Bacon_Egg"])').first().click();
  assert.match(await dishes.innerText(), /煎盘 · 1 道.*搅拌早餐巨无霸堡/);
  await page.locator('[data-tab="select"]').click();
  await page.locator('#rw-scope').selectOption('all');
  await page.locator('#rw-search').fill('培根煎蛋早餐');
  assert.match(await chip('GriddlePan').innerText(), /1 道/);
  // 原生和统一菜谱各有一道同名早餐，两者 ID 不同。另有搜索范围外的早餐堡。
  const group = page.locator('.rw-group[data-type="breakfast"]').first();
  assert.equal(await group.locator('input[data-recipe-id]').count(), 2);
  await usage.locator('summary').click();
  await group.locator('.rw-group-select-all').click();
  await usage.locator('summary').click();
  await chip('GriddlePan').getByText('3 道').waitFor();
  await page.locator('#rw-clear-all').click();
  await usage.getByText(/共 0 道/).waitFor();
  assert.equal(await chip('GriddlePan').count(), 0);
  assert.deepEqual(errors, []);
  console.log('PASS: selected counts, drill-down, native orders, live deselection, search, bulk selection and clear without writes');
} finally {
  await browser?.close();
  await server.close();
}
