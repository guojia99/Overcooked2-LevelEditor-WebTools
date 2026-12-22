/** Small common-recipe test scenes. Only writes the dedicated, marked test set via Unity. */
import assert from 'node:assert/strict';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { apiClient } from './gen-tester-web-diy-levels.mjs';
import { completePlayers, verifyReadback } from './gen-tester-web-v011-levels.mjs';
import { validateLayout } from './lib/tester-web-v011-layouts.mjs';
import { inRecipeScope, catalogId } from './lib/recipe-scope.mjs';
import { renderPreview } from './lib/unified-recipe-preview.mjs';

const SET = 'test_unified_recipes', MARK = '[unified-v1] ', PREFIX = 'Unified__';
const SET_INFO = { setName: SET, levelSetName: 'Unified Recipes', levelSetNameZH: '统一菜谱测试', author: '' };
export const levels = [
  ['salad', '沙拉', 'Web_Salad_Corn'],
  ['sushi', '寿司', 'Web_Sushi_Prawn', 'pot'],
  ['burger', '汉堡', 'MeatBurger', 'pan'],
  ['burrito', '卷饼', 'Burrito_Chicken_SO', 'pot pan'],
  ['pancake', '煎饼', 'Cake_StrawberryPancake', 'mixer pan'],
  ['cake', '蛋糕', 'Cake_Honey_SO', 'mixer oven'],
  ['fry', '油炸', 'onionrings', 'fryer'],
  ['soup', '汤粥', 'Web_Soup_RiceEggTomato', 'pot'],
  ['pasta', '意面', 'Pasta_TomatoOnly_SO', 'pot pan'],
  ['pizza', '披萨', 'Pizza_Plain_SO', 'oven'],
  ['steamed', '蒸菜', 'Web_Steamed_Fish', 'steamer'],
  ['kebab', '烤串', 'Kebob_ChickenTomato', 'grill bellows'],
  ['smoothie', '果昔', 'Smoothie_Strawberry', 'blender'],
  ['breakfast', '早餐', 'Breakfast_Bacon_Egg', 'griddle bellows'],
  ['smores', '棉花糖', 'Smores_Strawberry', 'fork bellows'],
  ['pudding', '布丁', 'Web_Pudding_Plain', 'mixer oven'],
  ['hotchocolate', '热巧克力', 'DLC03_Cocoa_hotchocolate', 'pot'],
  ['fruitplatter', '水果拼盘', 'DLC04_FruitPlatter_orangepeach'],
  ['hotpot', '火锅', 'DLC04_Hotpot_mixed', 'hotpot'],
  ['pie', '馅饼', 'DLC07_FruitPie_apple', 'mixer oven'],
  ['roast', '烤肉', 'DLC07_Roast_chickenpotatocarrotroast', 'tray oven'],
  ['donut', '甜甜圈', 'DLC08_Donut_plain', 'mixer fryer'],
  ['hotdog', '热狗', 'DLC08_Hotdog_Onions', 'pot pan'],
  ['mealdeal', '套餐', 'DLC08_MD_burger_onionrings', 'pan fryer'],
  ['float', '冰淇淋汽水', 'DLC11_Float_rootbeerfloat_chocolate', 'blender drink'],
  ['moonpie', '月饼', 'DLC13_Moonpie_strawberry', 'mixer oven'],
  ['fried_rice', '炒饭', 'Web_FriedRice_Egg', 'pot pan'],
  ['ice_cream', '冰淇淋', 'Web_IceCream_Strawberry', 'blender'],
  ['milk_slush', '牛奶冰沙', 'Web_MilkSlush_Strawberry', 'blender'],
  ['milktea', '奶茶', 'Web_MilkTea_MilkTea', 'tea'],
  ['mix_seafood', '混合 · 寿司米鱼虾', 'Web_Soup_FishPrawnPorridge Web_Sushi_Prawn Web_Sushi_SashimiCombo', 'pot pot'],
  ['mix_meat', '混合 · 鸡块牛肉', 'Web_Burrito_Meat_Chicken MeatBurger ChickenBurger', 'pot pan pan'],
  ['mix_berry', '混合 · 草莓', 'Cake_StrawberryPancake DLC13_Moonpie_strawberry Web_Pudding_Strawberry', 'mixer pan oven'],
].map(([type, label, menu, tools], index) => {
  const num = String(index + 1).padStart(2, '0');
  return { id: `u${num}_${type}`, type, title: `${num} ${label}`, dishIds: menu.split(' '), tools: tools?.split(' ') ?? [] };
});

const root = `Assets/LevelSets/${SET}`;
const scene = id => `${root}/scenes/${id}.unity`;
const info = id => `${root}/data/${id}/LevelInfo_${id}.asset`;
const cell = 1.2;
const tables = {
  plate: ['CleanPlateStack', 'PlateReturn', 'Sink'],
  glass: ['CleanGlassStack', 'GlassReturn', 'SinkGlass'],
  mug: ['cleanmugstack', 'workstation_mug_return', 'workstation_sink_mug_01_wood'],
  tray: ['dlc08_cleantraystack', 'dlc08_workstation_tray_return', 'dlc08_workstation_01_tray_sink_circus'],
  tea: ['web_teacup_stack_clean', 'web_teacup_return', 'web_sink_teacup'],
};
const service = { float: 'glass', smoothie: 'glass', ice_cream: 'glass', milk_slush: 'glass',
  milktea: 'tea', hotchocolate: 'mug', mealdeal: 'tray', fruitplatter: 'plate' };
const equipment = {
  pot: ['Cooker', 'Pot', 'Pot'], pan: ['Cooker', 'FryPan', 'FryingPan'], steamer: ['Cooker', 'Steamer', 'Steamer'],
  fryer: ['FryingStation', 'FrierBasket', 'DeepFatFryer'], mixer: ['Mixer', 'MixerBowl', 'MixingBowl'],
  blender: ['Blender', 'BlenderCup', 'Blender'], oven: ['Oven'], tray: ['Counter', 'utensil_roasting_tray', 'RoastingTray'],
  griddle: ['Campfire', 'GriddlePan', 'GriddlePan'], fork: ['Campfire', 'ToastingFork', 'ToastingFork'],
  grill: ['Barbeque', 'Skewer', 'KebabSkewer'], bellows: ['Counter', 'Bellows'],
  hotpot: ['web_cooking_region_floorburner', 'web_utensil_large_pot_01', 'HotPot'],
};
function exact(entries, id) {
  const found = new Map(entries.filter(e => e.id === id).map(e => [e.guid, e]));
  assert(found.size === 1 && [...found.keys()][0], `Missing/ambiguous ${id}`);
  return [...found.values()][0];
}
const position = (x, z, y = 0) => ({ x: x * cell, z: z * cell, y });
const xyz = (x, y, z) => ({ x, y, z });
export function build(level, ctx, current) {
  const { id, type, dishIds, tools } = level;
  assert(current.sceneAssetPath === scene(id) && !current.partLevel?.enabled, `Unexpected scene ${id}`);
  const unified = ctx.recipes.filter(r => inRecipeScope(r, 'unified'));
  const dishes = dishIds.map(key => {
    const list = unified.filter(r => r.id.replace(/^Web_Unified_/, '') === key);
    assert(list.length === 1 && (dishIds.length > 1 || list[0].type === type), `Expected unified ${type}/${key}`);
    return list[0];
  });
  const menu = dishes.map(r => r.guid);
  const doc = completePlayers(current, ctx);
  doc.items = doc.items.filter(i => i.prefabGuid === exact(ctx.stock, 'Player').guid);
  doc.items.sort((a,b) => a.player.playerID - b.player.playerID).forEach((p,i) => {
    p.stubKind = 'Player';
    p.localPosition = p.worldPosition = position(i % 2 ? 6 : 3, i < 2 ? -2 : -4);
  });
  Object.assign(doc, { floors: [], walkable: [], switchLinks: [], animControls: { groups: [] },
    buttonLinks: { links: [] }, buttonEvents: { links: [] }, coaxialLinks: { links: [] }, randomTriggers: { links: [] } });
  delete doc.moveControls;
  const mat = ctx.materials.find(m => m.id === 'DLC_OnionHouse_Floor' && m.guid && !m.assetPath.includes('/LevelSets/'));
  assert(mat, 'No public floor material');
  const floorId = `new:floor:${id}:floor`;
  doc.floors.push({ instanceId: floorId, hierarchyPath: floorId, parentPath: 'Art/Ground', displayName: PREFIX + 'floor',
    surfaceKind: 'solid', meshType: 'plane', meshFileId: 10209, materialGuid: mat.guid, materialAssetPath: mat.assetPath,
    materialName: mat.id, localPosition: position(4.5, -3, -0.05), worldPosition: position(4.5, -3, -0.05),
    localRotationY: 0, localScale: xyz(cell, 1, 7 * cell / 10), widthUnits: 10 * cell, depthUnits: 7 * cell,
    widthCells: 10, depthCells: 7, materialTilingW: 1, materialTilingD: 1 });
  const ing = key => exact(ctx.ingredients, catalogId(key)).guid;
  const at = (key, role, x, z, extra = {}, stack = false) => {
    const c = exact(ctx.stock, key), instanceId = `new:${c.guid}:${id}:${role}`;
    const pos = position(x, z, stack ? (key === 'utensil_roasting_tray' ? 0.6 : c.stack?.y ?? 0.5) : 0);
    doc.items.push({ instanceId, hierarchyPath: instanceId, prefabGuid: c.guid, prefabAssetPath: c.assetPath,
      parentPath: c.defaultParent, displayName: PREFIX + role, localPosition: pos, worldPosition: pos,
      localRotationX: 0, localRotationY: 0, localRotationZ: 0, localScale: xyz(1,1,1), footprint: c.footprint,
      walkable: false, ...extra });
    return instanceId;
  };
  const [stack, ret, sink] = tables[service[type] ?? 'plate'];
  const returnId = at(ret, 'return', 6, 0, { stubKind: ret === 'GlassReturn' ? 'GlassReturn' : 'PlateReturn', plateReturn: { returnClean: true } });
  at('ServingStation', 'serve', 4.5, 0, { stubKind: 'ServingStation', servingStation: {
    plateReturnInstanceIds: [returnId], plateReturnInstanceId: returnId } });
  at(sink, 'sink', 7.5, 0);
  at('Counter', 'plates_host', 3, 0);
  at(stack, 'plates', 3, 0, { stubKind: 'CleanPlateStack', cleanPlateStack: { plateCount: 8 } }, true);
  at('ChoppingCounter', 'chop_1', 0, -1);
  at('ChoppingCounter', 'chop_2', 0, -2);
  at('Bin', 'bin', 0, -5);
  const ingredients = [...new Set(dishes.flatMap(r => r.ingredients.map(catalogId)))];
  const crates = ingredients.filter(key => !['HotWaterSO', 'rootbeer'].includes(key));
  assert(crates.length <= 8);
  crates.forEach((key, i) => at('Dispenser', 'crate_' + key, 1 + i, -6, {
    stubKind: 'Dispenser', dispenser: { spawnerItemPrefabGuid: ing(key) } }));
  const groups = dishes.flatMap(r => r.cookingGroups);
  for (const [i, tool] of tools.entries()) {
    const x = tool === 'hotpot' ? 8.5 : 9, z = tool === 'hotpot' ? -2.5 : -1-i;
    if (tool === 'tea' || tool === 'drink') {
      const tea = tool === 'tea';
      const switchId = at(tea ? 'Switch' : 'p_dlc08_button_drinks', 'button', x, z-1, { stubKind: 'Switch', switchStub: { startEnabled: true } });
      const targetId = tea ? at('web_kettle_hotwater', 'kettle', x, z, { stubKind: 'Kettle', kettle: { heatSeconds: 5, switchInstanceId: switchId } })
        : at('dlc11_drink_dispenser', 'drinks', x, z, { stubKind: 'Dispenser', dispenser: { spawnerItemPrefabGuid: ing('rootbeer') }, soArray: { pseudoPrefabGuids: [ing('rootbeer')] } });
      doc.switchLinks.push({ switchId, targetId, trigger: tea ? 'Switch' : 'Next' });
      continue;
    }
    const [host, utensil, step] = equipment[tool];
    at(host, `host_${i}`, x, z);
    if (!utensil) continue;
    const data = {};
    if (step) {
      const inputs = groups.filter(g => g.step === step || (step === 'MixingBowl' && g.step === 'Mixer')).map(g => g.ingredients);
      const allowed = new Set(inputs.flat().map(ing));
      if (type === 'fried_rice') {
        if (tool === 'pot') allowed.add(ing('SushiRiceSO'));
        if (tool === 'pan') {
          allowed.delete(ing('SushiRiceSO'));
          allowed.add(exact(ctx.recipes, 'Web_FriedRice_RicePrep').guid);
        }
      }
      if (tool === 'pan') for (const dish of dishes.filter(r => r.type === 'pancake')) allowed.add(exact(ctx.recipes, dish.compositionIds[0]).guid);
      if (tool === 'fryer' && type === 'donut') allowed.add(exact(ctx.recipes, dishes[0].compositionIds[0]).guid);
      assert(allowed.size, `Missing input ${id}/${tool}`);
      data.stubKind = 'CookingUtensil';
      data.cookingUtensil = { capacity: Math.max(1, ...inputs.map(group => group.length)), allowedIngredientGuids: [...allowed] };
    }
    at(utensil, `tool_${i}`, x, z, data, true);
  }
  for (let x = 0; x <= 9; x++) for (let z = 0; z >= -6; z--) {
    if (x !== 0 && x !== 9 && z !== 0 && z !== -6) continue;
    if (!doc.items.some(item => Math.abs(item.worldPosition.x / cell - x) < item.footprint.cellsX/2 &&
        Math.abs(item.worldPosition.z / cell - z) < item.footprint.cellsZ/2)) at('Counter', `wall_${x}_${-z}`, x, z);
  }
  validateLayout(doc, PREFIX);
  return { doc, menu, crates };
}

export function offlineContext(recipesOverride) {
  const pub = path => JSON.parse(readFileSync(new URL('../web/public/' + path, import.meta.url), 'utf8').replace(/^\uFEFF/, ''));
  const catalog = pub('catalog.json');
  return {
    recipes: recipesOverride ?? Object.values(pub('recipes.json').groupFiles).flatMap(f => pub(f).recipes),
    ingredients: pub('ingredients.json').ingredients,
    materials: pub('floor-materials.json').materials,
    stock: [...(catalog.items ?? []), ...(catalog.itemChunks ?? []).flatMap(f => pub(f).items)],
  };
}

function previewAll() {
  const ctx = offlineContext();
  const plans = levels.map(level => {
    const layout = build(level, ctx, { sceneAssetPath: scene(level.id), items: [] });
    const dishes = layout.menu.map(guid => {
      const { id, nameZh, ingredients } = ctx.recipes.find(r => r.guid === guid);
      return { id, guid, nameZh, ingredients: ingredients.map(catalogId) };
    });
    return { ...level, ...layout, dishes };
  });
  const out = new URL(`../tmp/${SET}/`, import.meta.url);
  const html = renderPreview(plans, ctx.stock, PREFIX, cell);
  mkdirSync(out, { recursive: true });
  writeFileSync(new URL('plan.json', out), JSON.stringify({ offlinePreview: true, set: SET_INFO, levels: plans }, null, 2) + '\n');
  writeFileSync(new URL('index.html', out), html);
  console.log(`Offline preview of ${plans.length} levels: ${new URL('index.html', out)}`);
}

async function run(args) {
  if (args.includes('--offline')) {
    assert(args.length === 1, '--offline creates a full local preview and must be used alone');
    return previewAll();
  }
  const apply = args.includes('--apply'), verify = args.includes('--verify-only');
  const baseUrl = (args.find(a => a.startsWith('--base='))?.slice(7) ?? 'http://127.0.0.1:8765').replace(/\/$/, '');
  const only = args.find(a => a.startsWith('--only='))?.slice(7);
  const from = args.find(a => a.startsWith('--from='))?.slice(7);
  assert(!from || (!only && levels.some(l => l.id === from)), 'Invalid --from');
  assert(args.every(a => ['--apply','--verify-only','--dry-run'].includes(a) || /^--(base|only|from)=.+/.test(a)) &&
    args.filter(a => ['--apply','--verify-only','--dry-run'].includes(a)).length <= 1, 'Invalid arguments');
  const plans = from ? levels.slice(levels.findIndex(l => l.id === from)) : levels.filter(l => !only || l.id === only);
  assert(plans.length, `Unknown level ${only}`);
  const api = apiClient({ baseUrl, apply, timeout: 300000 });
  let set = (await api('/api/sets')).sets.find(s => s.setName === SET);
  if (!set && apply) {
    await api('/api/set/create', SET_INFO);
    set = (await api('/api/sets')).sets.find(s => s.setName === SET);
  }
  if (set || apply || verify) assert(set?.levelSetName === SET_INFO.levelSetName && set.assetPath === `${root}/data/LevelSetInfo.asset`, 'Unknown target set');
  const catalog = await api('/catalog.json');
  const stock = [...(catalog.items ?? [])];
  for (const file of catalog.itemChunks ?? []) {
    assert(!file.includes('..') && !file.includes(':'));
    stock.push(...(await api('/' + file)).items);
  }
  const query = set ? `?levelSet=${SET}` : '';
  const ctx = { stock, recipes: (await api('/api/recipes' + query)).recipes,
    ingredients: (await api('/api/catalog/ingredients' + query)).ingredients,
    materials: (await api('/api/catalog/floor-materials' + query)).materials };
  const list = async () => (await api(`/api/sets/${SET}/levels`)).levels;
  const rows = set ? await list() : [];
  for (const plan of plans) {
    const { id, title } = plan;
    const preview = build(plan, ctx, { sceneAssetPath: scene(id), items: [] });
    if (!apply && !verify) { console.log(id, plan.dishIds, preview.crates); continue; }
    let row = rows.find(r => r.sceneName === id || r.assetPath === info(id));
    if (apply && !row) {
      console.log('Creating', id);
      await api('/api/level/create', { setName: SET, levelId: id, levelName: MARK + id, levelNameZH: title, gameMode: 'Campaign' });
      row = (await list()).find(r => r.sceneName === id);
    }
    assert(row?.levelName === MARK + id && row.sceneName === id && row.assetPath === info(id) &&
      row.sceneAssetPath === scene(id) && row.gameMode === 'Campaign', `Missing/unowned level ${id}`);
    const getScene = () => api('/api/scene/layout?assetPath=' + encodeURIComponent(row.sceneAssetPath));
    let current = await getScene();
    const { doc, menu, crates } = build(plan, ctx, current);
    // Existing populated scenes are always verified, never overwritten. An interrupted
    // run may only finish a marked, empty template, even on explicit --apply.
    if (apply && current.items.every(item => item.stubKind === 'Player') && current.floors?.length === 1 && current.floors[0].displayName === 'Floor') {
      await api('/api/level-recipes', { levelInfoAssetPath: row.assetPath, recipeGuids: menu });
      await api('/api/scene/layout?snap=0.01&syncWalkable=1', doc);
      current = await getScene();
    }
    const actual = await api('/api/level-recipes?assetPath=' + encodeURIComponent(row.sceneAssetPath));
    assert.deepEqual([...actual.recipeGuids].sort(), [...menu].sort(), `${id} menu`);
    const geometry = verifyReadback(doc, current, PREFIX);
    console.log('Verified', id, geometry.items, 'items,', crates.join(', '));
  }
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  await run(process.argv.slice(2));
}
