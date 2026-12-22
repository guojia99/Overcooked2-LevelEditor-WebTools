/** One campaign fixture in tester_web. Dry run by default; --apply only creates a new level. */
import assert from 'node:assert/strict';
import { mkdirSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { apiClient } from './gen-tester-web-diy-levels.mjs';
import { argumentsOf, completePlayers, loadContext, verifyReadback } from './gen-tester-web-v011-levels.mjs';
import { validateLayout } from './lib/tester-web-v011-layouts.mjs';
import { auditIngredients } from './lib/ingredient-audit.mjs';

const setName = 'tester_web', levelId = 'test_kitchen_regression', prefix = 'QA__';
const root = `Assets/LevelSets/${setName}`;
const scene = `${root}/scenes/${levelId}.unity`, info = `${root}/data/${levelId}/LevelInfo_${levelId}.asset`;
const levelName = 'Kitchen Regression', levelNameZH = '回归厨房 · 食材、传送带、按钮与烤盘';
const recipeIds = [
  'Salad_Plain_SO', 'DLC08_Hotdog_Ketchup_Mustard',
  'DLC07_Roast_beefpotatocarrotbroccoliroast', 'Web_Unified_DLC07_Roast_chickenpotatocarrotroast',
  'DLC08_MD_burger_drink01', 'Web_Unified_DLC08_MD_burger_fries_drink02', 'Web_Unified_DLC08_MD_c_burger_drink03',
  'DLC11_Float_orangesodafloat_vanilla', 'DLC11_Float_rootbeerfloat_vanilla',
];
const html = `<h2>${levelNameZH}</h2>
<p>1．菜谱管理 → 填充 → 一键检查食材。初始应只缺香草（DLC11）、只多番茄。左下角番茄箱改为香草（DLC11），再查应全部通过。可撤销恢复反例。随机箱供冰块和牛奶，普通背包供热狗面包，Web 背包供汉堡面包和鸡肉；机器内置食材不应报缺。</p>
<p>2．上方正中：分别把左边的锅、右边的灭火器放到传送带入口，等各自重生，再重复一次。用散装食材作消耗对照；有生菜沙拉订单时，将切好的生菜装盘走同一条带，应正常交单。</p>
<p>3．中间从左到右三组一对一：芥末黄 / 番茄酱红；橙味汽水黄 / 沙士红；饮料 1 绿 / 2 红 / 3 黄。进游戏逐档取用，对照按钮颜色，静态预览不反映运行时颜色。右上普通按钮同时控制两台机器，断开汽水机连线应变酱料专用按钮，接回恢复普通按钮。也可从默认组合拖入三组核对，再撤销。</p>
<p>4．左上两张烤盘分别从预填和空白创建。写回重开均应有烤牛肉、DLC7 土豆、胡萝卜、西兰花、卷饼鸡肉、普通土豆六种可用食材，每盘容量四。取消烤鸡菜谱并保存后应只剩前四种；加回保存应恢复六种。可分别装牛肉四件、鸡肉三件送入烤箱。</p>`;

function exact(rows, id) {
  const byGuid = new Map(rows.filter(r => r.id === id).map(r => [r.guid, r]));
  assert(byGuid.size === 1 && [...byGuid.keys()][0], `Missing/ambiguous: ${id}`);
  return [...byGuid.values()][0];
}
const pos = (x, z, y = 0) => ({ x: x * 1.2, y, z: z * 1.2 });
const food = (ctx, id) => exact(ctx.ingredients, id).guid;
const roast = ['beef_roast', 'dlc07_potato', 'CarrotSO', 'broccoli', 'BurritoChickenSO', 'PotatoSO'];

export function build(ctx, current = { sceneAssetPath: scene, items: [] }) {
  assert.equal(current.sceneAssetPath, scene);
  const stock = id => exact(ctx.stock, id), ing = id => food(ctx, id);
  const menu = recipeIds.map(id => exact(ctx.recipes, id).guid);
  const doc = completePlayers(current, ctx);
  assert(doc.items.every(i => i.prefabGuid === stock('Player').guid), 'Refusing to replace a populated level');
  doc.items.sort((a, b) => a.player.playerID - b.player.playerID).forEach((p, i) => {
    p.stubKind = 'Player';
    p.localPosition = p.worldPosition = pos(i % 2 ? 9 : 0, i < 2 ? -1.5 : -5.5);
  });
  Object.assign(doc, { floors: [], walkable: [], switchLinks: [], animControls: { groups: [] }, buttonLinks: { links: [] },
    buttonEvents: { links: [] }, coaxialLinks: { links: [] }, randomTriggers: { links: [] } });
  delete doc.moveControls;
  doc.cameraInfo = { ...doc.cameraInfo, fieldOfView: 34, backgroundColor: '#162B37' };
  const mat = exact(ctx.materials.filter(m => !m.assetPath.includes('/LevelSets/')), 'FloorTiles_Kitchen_1x1');
  const floor = `new:floor:${levelId}:floor`;
  doc.floors.push({ instanceId: floor, hierarchyPath: floor, displayName: prefix + 'floor', parentPath: 'Art/Ground',
    surfaceKind: 'solid', meshType: 'plane', meshFileId: 10209, materialGuid: mat.guid, materialAssetPath: mat.assetPath,
    materialName: mat.id, localPosition: pos(4.5, -3, -0.05), worldPosition: pos(4.5, -3, -0.05), localRotationY: 0,
    localScale: { x: 1.68, y: 1, z: 1.08 }, widthUnits: 16.8, depthUnits: 10.8, widthCells: 14, depthCells: 9,
    materialTilingW: 14, materialTilingD: 9 });
  const at = (id, role, x, z, data = {}, stacked = false) => {
    const c = stock(id), instanceId = `new:${c.guid}:${levelId}:${role}`;
    const p = pos(x, z, stacked ? (id === 'utensil_roasting_tray' ? 0.6 : c.stack?.y ?? 0.5) : 0);
    doc.items.push({ instanceId, hierarchyPath: instanceId, displayName: prefix + role, prefabGuid: c.guid,
      prefabAssetPath: c.assetPath, parentPath: c.defaultParent, footprint: c.footprint, walkable: false,
      localPosition: p, worldPosition: p, localRotationX: 0, localRotationY: 0, localRotationZ: 0,
      localScale: { x: 1, y: 1, z: 1 }, ...data });
    return instanceId;
  };
  const on = (host, id, role, x, z, data) => {
    // The editor also recognises roasting trays by name, so keep that token off the counters.
    at(host, id === 'utensil_roasting_tray' ? `tray_counter_${x}` : role + '_host', x, z);
    at(id, role, x, z, data, true);
  };
  const utensil = (capacity, ids) => ({ stubKind: 'CookingUtensil', cookingUtensil: { capacity, allowedIngredientGuids: ids.map(ing) } });
  const fixed = id => ({ stubKind: 'Dispenser', dispenser: { spawnerItemPrefabGuid: ing(id) } });

  // North: a normal feed belt, a serving belt and a two-cell pass on the same axis.
  const returns = [ ['PlateReturn', 'CleanPlateStack', -2, 0, -2, -1], ['GlassReturn', 'CleanGlassStack', 11, 0, 7, 1],
    ['dlc08_workstation_tray_return', 'dlc08_cleantraystack', 11, -1, 11, -2] ].map(([ret, stack, x, z, sx, sz]) => {
    on('Counter', stack, stack, sx, sz, { stubKind: 'CleanPlateStack', cleanPlateStack: { plateCount: 8 } });
    return at(ret, ret, x, z, { stubKind: ret === 'GlassReturn' ? ret : 'PlateReturn', plateReturn: { returnClean: true } });
  });
  at('ServingStation', 'serve', 4.5, 1, { stubKind: 'ServingStation', servingStation: {
    plateReturnInstanceIds: returns, plateReturnInstanceId: returns[0] } });
  for (const serve of [false, true]) at(serve ? 'web_conveyor_station_serve' : 'ConveyorStation',
    serve ? 'conveyor_serve' : 'conveyor', 4.5, serve ? 0 : -1,
    { localRotationY: 90, stubKind: 'Conveyor', conveyor: { conveySpeed: 0.5, serve, buttonControlled: false } });
  on('Cooker', 'Pot', 'pot', 3.5, 0, utensil(1, ['frankfurter']));
  on('Counter', 'FireExtinguisher', 'extinguisher', 5.5, 0);
  at('Dispenser', 'lettuce', -2, -2, fixed('LettuceSO'));
  at('ChoppingCounter', 'chop_salad', -2, -3);

  // Each dedicated button has its own target. The right pair never shares those targets.
  const machine = (id, role, x, z, outputs) => at(id, role, x, z, {
    ...fixed(outputs[0]), soArray: { pseudoPrefabGuids: outputs.map(ing) } });
  const button = (id, role, x, z, ...targets) => {
    const switchId = at(id, role, x, z, { stubKind: 'Switch', switchStub: { startEnabled: true } });
    for (const targetId of targets) doc.switchLinks.push({ switchId, targetId, trigger: 'Next' });
  };
  const sauce = (role, x, z) => machine('dlc08_condiment_dispenser', role, x, z, ['mustard', 'ketchup']);
  const soda = (role, x, z) => machine('dlc11_drink_dispenser', role, x, z, ['orangesoda', 'rootbeer']);
  // Dispensers snap to whole cells on editor refresh; buttons do not.
  button('p_dlc08_button_condiments', 'sauce_button', 2, -4, sauce('sauce', 1, -4));
  button('p_dlc08_button_drinks', 'soda_button', 5, -4, soda('soda', 4, -4));
  button('p_dlc08_button_drinks', 'drink_button', 8, -4,
    machine('dlc08_drink_machine', 'drink', 7, -4, ['drink01', 'drink02', 'drink03']));
  button('Switch', 'shared_button', 9, 1, sauce('shared_sauce', 8, 1), soda('shared_soda', 10, 1));
  at('Bin', 'bin', -2, -6);
  on('FryingStation', 'FrierBasket', 'fries', 11, -3, utensil(1, ['PotatoSO']));
  on('Cooker', 'FryPan', 'pan', 11, -4, utensil(1, ['MeatSO', 'BurritoChickenSO']));
  on('Blender', 'BlenderCup', 'blender', -2, -5, utensil(3, ['dlc11_vanilla', 'icecube', 'dlc11_milk']));
  at('ChoppingCounter', 'chop_east', 11, -6);

  // Two creation paths: an explicit utensil and a bare prefab filled by the Unity writeback.
  at('ChoppingCounter', 'chop_roast', -2, -4);
  on('Counter', 'utensil_roasting_tray', 'utensil_roasting_tray_explicit', -1, 1, utensil(4, roast));
  at('Oven', 'oven_left', 0, 1, { localRotationY: 180 });
  at('Oven', 'oven_right', 1, 1, { localRotationY: 180 });
  on('Counter', 'utensil_roasting_tray', 'utensil_roasting_tray_auto', 2, 1);
  at('Counter', 'prep', 11, -5);

  // Non-crate sources intentionally have no equivalent fixed crate. One swap fixes both audit findings.
  at('Dispenser', 'replace_tomato_with_vanilla', -1, -7, fixed('TomatoSO'));
  at('RandomDispenser', 'random_ice_milk', 0, -7, { stubKind: 'Dispenser', dispenser: {
    randomItemGuids: ['icecube', 'dlc11_milk'].map(ing), randomWeights: [1, 1], airWeight: 0 } });
  at('Backpack', 'backpack_bun', 1, -7, fixed('hotdogbun'));
  at('web_backpack_storage_01', 'backpack_burger_chicken', 2, -7, { stubKind: 'WebBackpack', webBackpack: {
    capacity: 4, pickMode: 'fifo', initialFillGuids: ['DLC08_ChoppedBun', 'BurritoChickenSO', 'DLC08_ChoppedBun', 'BurritoChickenSO'].map(ing) } });
  ['frankfurter', 'MeatSO', 'PotatoSO', 'CarrotSO', 'broccoli', 'dlc07_potato', 'beef_roast'].forEach((id, i) =>
    at('Dispenser', 'crate_' + id, 3 + i, -7, fixed(id)));
  at('ChoppingCounter', 'chop_south', 10, -7);
  for (const x of [-2, 11]) for (const z of [1, -7]) at('Counter', `wall_${x}_${z}`, x, z);
  for (const x of [3, 6]) at('Counter', `wall_${x}_1`, x, 1);
  validateLayout(doc, prefix);
  return { doc, menu };
}

function checkSupply(ctx, level, items) {
  const audit = rows => auditIngredients({ level, items: rows, recipes: ctx.recipes, ingredients: ctx.ingredients });
  const result = audit(items);
  assert.deepEqual(result.warnings, []);
  assert.deepEqual(result.missing.map(r => r.id), ['dlc11_vanilla']);
  assert.deepEqual(result.unrelated.map(r => r.id), ['TomatoSO']);
  // Keep the failing example in the actual map. The corrected layout exists only in memory.
  const corrected = structuredClone(items);
  corrected.find(i => i.displayName === prefix + 'replace_tomato_with_vanilla').dispenser.spawnerItemPrefabGuid = food(ctx, 'dlc11_vanilla');
  assert.deepEqual(audit(corrected), { missing: [], unrelated: [], warnings: [] });
}

export function verify(ctx, plan, actual, level) {
  assert.deepEqual([...level.recipeGuids].sort(), [...plan.menu].sort());
  checkSupply(ctx, level, actual.items);
  const desired = structuredClone(plan.doc);
  // The stock belt exports prefab-derived flags; its prefab, alignment and speed must still match.
  for (const i of desired.items.filter(i => i.stubKind === 'Conveyor')) {
    if (!i.conveyor.serve) delete i.conveyor.serve;
    delete i.conveyor.buttonControlled;
  }
  const ordered = d => {
    const names = new Map(d.items.map(i => [i.instanceId, i.displayName]));
    return { ...d, switchLinks: [...d.switchLinks].sort((a, b) => names.get(a.targetId).localeCompare(names.get(b.targetId))) };
  };
  const geometry = verifyReadback(ordered(desired), ordered(actual), prefix);
  const trays = actual.items.filter(i => i.prefabGuid === exact(ctx.stock, 'utensil_roasting_tray').guid);
  assert.equal(trays.length, 2);
  for (const tray of trays) {
    assert.equal(tray.cookingUtensil.capacity, 4);
    assert.deepEqual([...tray.cookingUtensil.allowedIngredientGuids].sort(), roast.map(id => food(ctx, id)).sort());
  }
  assert(!actual.items.some(i => i.prefabGuid === exact(ctx.stock, 'Counter').guid && i.stubKind === 'CookingUtensil'));
  const bag = d => d.items.find(i => i.stubKind === 'WebBackpack').webBackpack;
  assert.deepEqual(bag(actual), bag(desired));
  return geometry;
}

const getScene = api => api('/api/scene/layout?assetPath=' + encodeURIComponent(scene));
const detail = (api, path) => api(`/api/level${path}?assetPath=${encodeURIComponent(info)}`);
const group = '回归测试';

export async function publishPreview(api) {
  const row = await detail(api, '');
  assert(row.sceneAssetPath === scene && row.levelName === levelName && row.levelNameZH === levelNameZH);
  assert.equal((await getScene(api)).sceneAssetPath, scene);
  const shot = await api('/api/level/screenshot-capture', { assetPath: info, width: 1600, height: 900, quality: 92 });
  const base64 = shot.base64.replace(/^data:image\/jpeg;base64,/, '');
  const jpeg = Buffer.from(base64, 'base64');
  assert(jpeg[0] === 0xff && jpeg[1] === 0xd8);
  const out = new URL('../reports/bug-regression-test-map/', import.meta.url);
  mkdirSync(out, { recursive: true });
  writeFileSync(new URL(levelId + '.jpg', out), jpeg);
  await api('/api/level/readme-save', { assetPath: info, html });
  await api('/api/level/group-save', { setName, items: [{ levelId, assetPath: info, group }] });
  await api('/api/level/screenshot-upload', { assetPath: info, fileName: levelId + '.jpg', base64 });
}

async function run(opts) {
  if (opts.help) return console.log('node gen-kitchen-regression.mjs [--dry-run|--apply|--verify-only] [--base-url URL]');
  assert(!opts.level, 'Only test_kitchen_regression is supported');
  const api = apiClient(opts), ctx = await loadContext(api);
  const preview = build(ctx);
  checkSupply(ctx, { gameMode: 'Campaign', recipeGuids: preview.menu, nativeRecipeGuids: [] }, preview.doc.items);
  if (!opts.apply && !opts.verifyOnly) return console.log(scene, preview.doc.items.length, 'objects,', preview.menu.length, 'recipes');
  if (opts.apply) {
    assert(!ctx.levels.some(r => r.sceneName === levelId || r.assetPath === info || r.sceneAssetPath === scene), 'Level exists; use --verify-only');
    await api('/api/level/create', { setName, levelId, levelName, levelNameZH, gameMode: 'Campaign' });
  }
  const row = await detail(api, '');
  assert(row.levelInfoAssetPath === info && row.sceneAssetPath === scene && row.levelName === levelName && row.gameMode === 'Campaign');
  const current = await getScene(api);
  assert.equal(current.sceneAssetPath, scene);
  const plan = build(ctx, opts.apply ? current : { sceneAssetPath: scene, items: current.items.filter(i => i.stubKind === 'Player') });
  if (opts.apply) {
    assert(current.floors.length === 1 && current.floors[0].displayName === 'Floor', 'Not a fresh template');
    await api('/api/level-recipes', { levelInfoAssetPath: info, recipeGuids: plan.menu });
    const result = await api('/api/scene/layout?snap=0.01&syncWalkable=1', plan.doc);
    assert.deepEqual(result.warnings ?? [], []);
  }
  const actual = await getScene(api);
  const level = await api('/api/level-recipes?readOnly=true&assetPath=' + encodeURIComponent(scene));
  const geometry = verify(ctx, plan, actual, level);
  assert.deepEqual((await detail(api, '/bundles')).missing, []);
  if (opts.apply) await publishPreview(api);
  assert.equal((await detail(api, '/group')).group, group);
  assert((await detail(api, '/readme')).html.includes('一键检查食材'));
  assert((await detail(api, '')).hasScreenshot);
  console.log('Unity readback:', scene, geometry);
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) await run(argumentsOf(process.argv.slice(2)));
