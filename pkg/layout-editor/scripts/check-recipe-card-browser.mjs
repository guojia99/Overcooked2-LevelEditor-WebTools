// Offline DOM regression. Set PLAYWRIGHT_MODULE and RECIPE_UI_BROWSER_PATH for a local Playwright/Chrome install.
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
const recipe = id => recipes.find(r => r.id === id);
const burgers = ['Meat', 'Chicken', 'ChickenMeat'].map(f => `LettuceTomatoCucumberPineappleCheese${f}Burger`);
const ids = [...burgers, 'MixedUltimateBurger', 'Web_FriedRice_Egg', 'Salad_Plain_SO'];
const level = {
  levelInfoAssetPath: 'Assets/LevelSets/test/data/one/LevelInfo.asset', levelName: '菜谱显示测试', gameMode: 'Campaign',
  recipeGuids: ids.map(id => recipe(id).guid), nativeRecipeGuids: [],
};
// The list gets the opposite order from the level. Only the two FriedMeat entries change places.
const swapped = [...recipes];
const [a, b] = recipes.flatMap((r, i) => r.id === 'FriedMeat' ? [i] : []);
[swapped[a], swapped[b]] = [swapped[b], swapped[a]];
const local = { ...recipe(burgers[0]), id: 'LocalBurger', guid: '00000000000000000000000000000001',
  group: 'levelset', assetPath: 'Assets/LevelSets/test/custom_recipes/LocalBurger.asset' };
level.recipeGuids.push(local.guid);
const summary = r => ({ ...r, recipeName: r.id, category: 'burger', hasIcon: !!r.icon,
  type: r.mixing ? 'Mixed' : r.cookingStep ? 'Cooked' : 'Composite', cookingStepId: r.cookingStep,
  platingStepId: r.platingStep, compositionIds: r.compositionIds ?? r.ingredients });
const library = recipes.filter(r => r.assetPath?.includes('/commonW2/')).map(summary);
const dialog = `
import { S } from '/src/editor/state.ts';
import { rebuildIngredientLookup } from '/src/editor/catalog.ts';
import { openRecipesDialog } from '/src/editor/ui/recipesDialogs.ts';
S.scenePath = 'Assets/LevelSets/test/scenes/one.unity'; S.currentLevelSet = 'test';
S.ingredientsCache = (await (await fetch('/api/catalog/ingredients')).json()).ingredients;
rebuildIngredientLookup();
await openRecipesDialog({openTab: 'selected'});`;
const custom = `
import { renderCustomRecipesView } from '/src/customRecipes.ts';
localStorage.setItem('crDeveloperMode', '1');
await renderCustomRecipesView(document.getElementById('app'));`;
const fixture = script => `<!doctype html><meta charset="utf-8"><div id="app"></div><script type="module">${script}</script>`;
const api = {
  '/api/catalog/ingredients': read('ingredients.json'), '/api/level-recipes': level, '/api/health': { recipeApi: true },
  '/api/web-assets/food-icons/manifest.json': {}, '/api/level/optional-presets': { items: [] },
  '/api/level/order-sequence': { exists: true, json: JSON.stringify({ enabled: true, endBehavior: 'loop',
    groups: [{ mode: 0, batchSize: 0, recipeGuids: level.recipeGuids }] }) },
  '/api/custom-recipes/config': { uidPrefix: 'test', categories: [{ id: 'burger', zh: '汉堡', en: 'Burger' }] },
  '/api/custom-recipes/model-templates': { templates: [] },
  '/api/custom-recipes/references': { cookingSteps: [{ id: 'FryingPan', nameZh: '煎锅' }],
    platingSteps: [{ id: 'Plate', nameZh: '盘子' }], platingContainers: [], icons: [], reusableModels: [], ingredients: [] },
};
const errors = [];
const server = await createServer({ root, configFile: false, cacheDir: join(tmpdir(), 'oc2-recipe-card-vite-cache'),
  server: { host: '127.0.0.1', port: 0, fs: { allow: [join(root, '..')] } },
  plugins: [{ name: 'card-fixture', configureServer(server) {
    server.middlewares.use((req, res, next) => {
      const { pathname: path, searchParams } = new URL(req.url, 'http://localhost');
      if (path === '/dialog.html' || path.startsWith('/custom-recipes/')) {
        res.setHeader('Content-Type', 'text/html'); res.end(fixture(path === '/dialog.html' ? dialog : custom)); return;
      }
      if (!path.startsWith('/api/')) return next();
      if (req.method === 'GET' && path === '/api/custom-recipes/icon') {
        req.url = '/icons/_placeholder.png'; return next();
      }
      let data = api[path];
      if (path === '/api/recipes') data = { recipes: searchParams.get('levelSet') ? [...recipes, local] : swapped };
      if (path === '/api/custom-recipes') data = { recipes: searchParams.get('libraryId') ? library : [summary(local)] };
      if (req.method !== 'GET' || !data) errors.push(`${req.method} ${path}`);
      res.setHeader('Content-Type', 'application/json'); res.end(JSON.stringify(data ?? {}));
    });
  } }],
});
let browser;
try {
  await server.listen();
  browser = await chromium.launch({ headless: true, executablePath: process.env.RECIPE_UI_BROWSER_PATH });
  const page = await browser.newPage({ baseURL: `http://127.0.0.1:${server.httpServer.address().port}` });
  page.setDefaultTimeout(7000);
  page.on('pageerror', e => { errors.push(e.message); console.error(e.stack); });
  const card = (scope, id) => page.locator(`${scope} article.rl-card[data-id="${id}"]`).first();
  const groups = async (scope, id) => card(scope, id).locator('.rl-groups').evaluate(el => {
    const icons = (root, selector) => [...root.querySelectorAll(selector)].map(img => img.getAttribute('src'));
    return [...el.querySelectorAll('.rl-group')].map(group => ({
      chips: [...group.querySelectorAll('.rl-chip')].map(c => ({ name: c.dataset.name,
        icon: c.querySelector(':scope > img').getAttribute('src'), badges: icons(c, '.rl-chip-badge .rl-step-icon') })),
      steps: icons(group, '.rl-step .rl-step-icon'),
    }));
  });
  await page.goto('/recipes.html');
  await page.locator('article.rl-card').first().waitFor({ state: 'attached' });
  await page.locator('#rl-scope').selectOption('all');
  await page.locator('#rl-web-reps').uncheck();
  const expected = {};
  for (const id of ids) expected[id] = await groups('body', id);
  const steps = id => expected[id].flatMap(g => g.steps);
  assert.deepEqual(burgers.map(id => steps(id).filter(s => s.endsWith('/FryPan.png')).length), [2, 2, 4]);
  assert.deepEqual(steps('Salad_Plain_SO'), []);
  assert(steps('MixedUltimateBurger').some(s => s.endsWith('/MixerBowl.png')));
  assert(steps('MixedUltimateBurger').some(s => s.endsWith('/FrierBasket.png')));
  assert(expected.MixedUltimateBurger.some(g => g.chips.some(c => c.icon === '/icons/ingredients/DLC11_Corn.png')));
  assert(expected.Web_FriedRice_Egg.some(g => g.chips.some(c => c.badges.includes('/icons/catalog/Pot.png'))));
  const compare = async (scope, checkIds = ids) => {
    for (const id of checkIds) assert.deepEqual(await groups(scope, id), expected[id], `${scope} ${id}`);
  };
  await page.goto('/dialog.html');
  await compare('#rw-list');
  const localGroups = await groups('#rw-list', local.id);
  // A level copy keeps local ingredient names, while sharing the original cooking process.
  const withoutNames = list => list.map(({ chips, steps }) => ({
    chips: chips.map(({ icon, badges }) => ({ icon, badges })), steps,
  }));
  assert.deepEqual(withoutNames(localGroups), withoutNames(expected[burgers[0]]));
  const meatName = api['/api/catalog/ingredients'].ingredients.find(i => i.id === 'MeatSO').nameZh;
  assert.equal(localGroups.find(g => g.chips[0]?.icon.endsWith('/MeatSO.png')).chips[0].name, meatName);
  await page.locator('[data-tab="select"]').click();
  await page.locator('#rw-scope').selectOption('all');
  await compare('#rw-list');
  assert.deepEqual(await groups('#rw-list', local.id), localGroups);
  await page.locator('#rw-compact').check();
  for (const id of burgers) assert.match(await card('#rw-list', id).locator('.rl-compact-tags').innerText(), /煎锅/);
  const compactTags = id => card('#rw-list', id).locator('.rl-compact-tag').allTextContents();
  assert.deepEqual((await compactTags('MixedUltimateBurger')).slice(-3), ['搅拌碗', '炸篮', '煎锅']);
  assert.deepEqual((await compactTags('Web_FriedRice_Egg')).slice(-2), ['煎锅', '煮锅']);
  await page.locator('[data-tab="orderseq"]').click();
  await compare('.os-card');
  assert.deepEqual(await groups('.os-card', local.id), localGroups);
  const shared = '/custom-recipes/library/commonW2';
  await page.goto(shared);
  await compare('.cr-card-inner', ids.slice(0, 4));
  for (const id of [burgers[0], 'MixedUltimateBurger']) {
    await page.goto(`${shared}/recipe/${id}`);
    await compare('#cr-preview', [id]);
  }
  await page.goto('/custom-recipes/test');
  assert.deepEqual(await groups('.cr-card-inner', local.id), localGroups);
  await page.goto(`/custom-recipes/test/recipe/${local.id}`);
  assert.deepEqual(await groups('#cr-preview', local.id), localGroups);
  assert.deepEqual(errors, []);
  console.log('PASS: list, selected, picker, compact, order sequence, shared and level recipe lists/previews agree without writes');
} finally {
  await browser?.close();
  await server.close();
}
