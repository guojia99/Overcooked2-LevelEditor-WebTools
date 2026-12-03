import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import vm from 'node:vm';
import ts from '../../web/node_modules/typescript/lib/typescript.js';

// This bounded QA client never enters Play or executes code inside Unity.
// POSTs are never retried. All requests and evidence are printed to stdout.
const base = process.env.OC2_BRIDGE_URL || 'http://10.211.55.3:8765';
const action = process.argv[2] || 'prepare';
const set = 'qa_hordesuper_20261120_1056';
const scene = `Assets/LevelSets/${set}/scenes/horde_super_qa.unity`;
const info = `Assets/LevelSets/${set}/data/horde_super_qa/LevelInfo_horde_super_qa.asset`;
const normalGuid = '23525467a89357149ac283bdbeb11d1e';
const superGuid = 'f61688d8194ca56e88ab50cf69868bce';
const addedPath = 'Design/Counters/QA_Service_Window_Fourth';
const totals = [17, 22, 29, 31, 35, 43, 54, 67, 65];
const dishes = [19, 29, 41, 38, 47, 64, 78, 100, 145];
const hash = value => createHash('sha256').update(JSON.stringify(value)).digest('hex');
const plain = value => JSON.parse(JSON.stringify(value));
const source = readFileSync(new URL('../../web/src/hordeModeLogic.ts', import.meta.url), 'utf8');
const context = { exports: {} };
vm.runInNewContext(ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText, context);
const { nineWaveHordePreset, sceneHordeDoors, compileHordeDoorQueues, HORDE_SUPER_DEFAULTS } = context.exports;
console.log(JSON.stringify({ at: new Date().toISOString(), action, frontendSourceSha256: createHash('sha256').update(source).digest('hex'), playExecuted: false }));

async function http(method, path, body) {
  const started = new Date().toISOString();
  let response;
  try {
    response = await fetch(base + path, { method,
      headers: body ? { 'Content-Type': 'application/json' } : {},
      body: body ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(120000) });
  } catch (error) {
    console.log(JSON.stringify({ started, method, path, transportError: String(error), writeOutcome: method === 'POST' ? 'unknown' : 'not_started', retry: false }));
    throw error;
  }
  const data = await response.json();
  console.log(JSON.stringify({ started, method, path, status: response.status,
    requestSha256: body ? hash(body) : null, responseSha256: hash(data),
    data: data.items ? { sceneAssetPath: data.sceneAssetPath, items: data.items.length,
      doors: data.items.filter(x => [normalGuid, superGuid].includes(x.prefabGuid)).map(x => ({
        instanceId: x.instanceId, hierarchyPath: x.hierarchyPath, prefabGuid: x.prefabGuid,
        worldPosition: x.worldPosition, servingStation: x.servingStation, footprint: x.footprint })) }
      : data.tools ? { doorQueues: queueSchema(data), toolCount: data.tools.length }
      : data.hordeConfigs ? { assetPath: data.assetPath, gameMode: data.gameMode, hordeSuper: data.hordeSuper,
        players: data.hordeConfigs.map(p => ({ targetRepairCostMax: p.targetRepairCostMax, superDoorRules: p.superDoorRules,
          waves: p.waves.map(w => ({ id: w.id, intervalSeconds: w.intervalSeconds, recipeGuids: w.recipeGuids,
            superEnemyCount: w.superEnemyCount, doorQueues: w.doorQueues, enemyCount: w.enemyGuids.length,
            enemyGuidsSha256: hash(w.enemyGuids), spawnTimes: w.spawnTimes })) })) } : data }));
  assert(response.ok && !data.error && data.ok !== false, JSON.stringify(data));
  return data;
}
const get = path => http('GET', path);
const post = (path, body) => http('POST', path, body);
function queueSchema(tools) {
  return tools.tools.find(x => x.name === 'oc2_save_level_mode_config')?.inputSchema?.properties?.config?.properties
    ?.hordeConfigs?.items?.properties?.waves?.items?.properties?.doorQueues;
}
function requireSchema(tools) {
  const q = queueSchema(tools);
  assert(q?.items?.properties, 'OLD BRIDGE: doorQueues absent; do not save');
  for (const key of ['doorPath', 'normalCount', 'level2Count', 'superCount', 'intervalSeconds', 'startTimeSeconds']) {
    assert(q.items.properties[key] && q.items.required.includes(key), 'Missing required queue field ' + key);
  }
}
const writable = value => { const copy = plain(value); delete copy.enemies; return copy; };
function bindings(doc) {
  const doors = plain(sceneHordeDoors(doc.items));
  const ordinary = doors.filter(x => !x.isSuper).map(x => x.doorPath);
  const supers = doors.filter(x => x.isSuper).map(x => x.doorPath);
  assert.equal(ordinary.length, 4);
  assert.equal(supers.length, 1);
  return { doors, ordinary, superPath: supers[0] };
}
function generate(doc, config) {
  const b = bindings(doc);
  const apple = config.enemies.find(x => x.id === 'unbread_c');
  assert(apple);
  const menus = config.hordeConfigs[0].waves[0].recipeGuids;
  assert(menus.length);
  const waves = plain(nineWaveHordePreset(b.ordinary, b.superPath, menus, apple.guid, b.doors));
  validateWaves(waves, b, apple.guid, menus);
  return { b, waves, apple, menus };
}
function validateWaves(waves, b, apple, menus) {
  assert.equal(waves.length, 9);
  assert.equal(waves.flatMap(w => w.doorQueues).length, 45);
  const compiled = waves.map(w => plain(compileHordeDoorQueues(w, apple, b.doors)));
  assert.deepEqual(compiled.map(x => x.totalCount), totals);
  assert.deepEqual(compiled.map(x => x.totalDeliveries), dishes);
  for (let i = 0; i < 9; i++) {
    const wave = waves[i];
    assert.equal(wave.superEnemyCount, 0);
    assert.deepEqual(wave.recipeGuids, menus);
    assert.deepEqual(wave.enemyGuids, compiled[i].enemyGuids);
    assert.deepEqual(wave.spawnTimes, compiled[i].spawnTimes);
    assert.deepEqual(wave.doorQueues, compiled[i].doorQueues);
    assert(wave.doorQueues.every(q => q.startTimeSeconds === 0));
  }
}
function validateConfig(doc, config) {
  const { b, waves, apple, menus } = generate(doc, config);
  assert.deepEqual(config.hordeSuper, plain(HORDE_SUPER_DEFAULTS));
  assert.equal(config.hordeConfigs.length, 4);
  for (const player of config.hordeConfigs) {
    validateWaves(player.waves, b, apple.guid, menus);
    assert.deepEqual(player.waves, waves);
    assert.deepEqual(player.superDoorRules, []);
    assert.deepEqual(player, config.hordeConfigs[0]);
  }
  console.log(JSON.stringify({ check: 'nine-wave-all-players', queuesPerPlayer: 45, totalQueueRows: 180,
    ordinaryPaths: b.ordinary, superPath: b.superPath, enemies: totals, deliveries: dishes,
    totalEnemies: totals.reduce((a, n) => a + n, 0), allPlayersEqual: true, configSha256: hash(writable(config)) }));
}
const tools = await get('/api/mcp/tools');
const doc = await get('/api/scene/layout');
assert.equal(doc.sceneAssetPath, scene, 'Foreign active scene; stop without switching');
const config = await get('/api/level/mode-config?assetPath=' + encodeURIComponent(info));
assert.equal(config.assetPath, info);
assert.equal(config.gameMode, 'Horde');
if (action === 'prepare') {
  const ordinary = doc.items.filter(x => x.prefabGuid === normalGuid);
  assert.equal(ordinary.length, 3);
  assert.equal(hash(doc), 'c8e541a4ed7260482501fb9204f457fe5f1fc6c65085a1eec8d3815ef0f41446', 'Layout drift; inspect before editing');
  assert.equal(hash(config), '3decd2162d69bafb193cef92b02490c1c9d78f7f8a9eaf9f4da2521cd74d7281', 'Config drift; inspect before editing');
  const preview = plain(doc);
  const clone = plain(ordinary[0]); clone.hierarchyPath = addedPath;
  preview.items.push(clone);
  generate(preview, config);
  console.log(JSON.stringify({ check: 'readonly-preparation', baselineUnchanged: true, schemaReady: !!queueSchema(tools), runtimePlayAuthorized: false }));
} else if (action === 'add-door') {
  requireSchema(tools);
  assert.equal(process.argv[3], 'all-loaded-scenes-clean');
  assert.equal(hash(doc), 'c8e541a4ed7260482501fb9204f457fe5f1fc6c65085a1eec8d3815ef0f41446', 'Layout drift; stop');
  const ordinary = doc.items.filter(x => x.prefabGuid === normalGuid);
  assert.equal(ordinary.length, 3);
  const clone = plain(ordinary.find(x => x.hierarchyPath === 'Design/Counters/Service_Window'));
  clone.instanceId = 'new:horde-nine-wave:20261120_fourth';
  clone.displayName = 'QA_Service_Window_Fourth'; clone.hierarchyPath = addedPath;
  clone.localPosition.x = -4.8; clone.worldPosition.x = -4.8;
  doc.items.push(clone);
  await post('/api/scene/layout?snap=0.01', doc);
  const saved = await get('/api/scene/layout');
  bindings(saved);
  const added = saved.items.find(x => x.hierarchyPath === addedPath);
  assert(added && added.prefabGuid === normalGuid);
  assert.deepEqual(added.servingStation, clone.servingStation);
  assert.deepEqual(added.localScale, clone.localScale);
  console.log(JSON.stringify({ check: 'fourth-door-persisted', recycleAndUiPreserved: true }));
} else if (action === 'save') {
  requireSchema(tools);
  const { waves } = generate(doc, config);
  const target = writable(config);
  const repair = config.hordeConfigs[0].targetRepairCostMax;
  target.hordeSuper = plain(HORDE_SUPER_DEFAULTS);
  target.hordeConfigs = Array.from({ length: 4 }, () => ({ targetRepairCostMax: repair, superDoorRules: [], waves: plain(waves) }));
  // Exercise the actual server compiler: omit generated native arrays in the POST.
  const request = plain(target);
  for (const p of request.hordeConfigs) for (const w of p.waves) { delete w.enemyGuids; delete w.spawnTimes; }
  await post('/api/level/mode-config', request);
  const saved = await get('/api/level/mode-config?assetPath=' + encodeURIComponent(info));
  validateConfig(doc, saved);
  assert.deepEqual(writable(saved), target);
  await post('/api/scene/layout?snap=0.01', await get('/api/scene/layout'));
  await post('/api/reload', {});
  const reloadedDoc = await get('/api/scene/layout');
  const reloaded = await get('/api/level/mode-config?assetPath=' + encodeURIComponent(info));
  validateConfig(reloadedDoc, reloaded);
  assert.deepEqual(reloaded, saved);
  console.log(JSON.stringify({ check: 'saved-and-api-reloaded', diskReopen: false, playExecuted: false }));
} else if (action === 'verify') {
  requireSchema(tools);
  validateConfig(doc, config);
} else throw new Error('Unknown action: ' + action);
