import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { resolve, join } from 'node:path';

// Evidence goes to stdout. Asset writes use HTTP only; filesystem access is read-only.
// Creation requires a fresh, external read-only check of ALL loaded scene headers.
const base = process.env.OC2_BRIDGE_URL || 'http://10.211.55.3:8765';
const [action = 'probe', setName = '', cleanEvidence = ''] = process.argv.slice(2);
const superGuid = 'f61688d8194ca56e88ab50cf69868bce';
const superPath = 'Assets/commonW6/prefabs/horde/Service_Window_Super.prefab';
const defaults = { targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14 };
const hash = value => createHash('sha256').update(JSON.stringify(value)).digest('hex');
function diskSnapshot() {
  assert(/^qa_hordesuper_20261120_[a-z0-9_]+$/.test(setName));
  const root = resolve('Assets/LevelSets', setName);
  const files = {};
  function visit(dir) {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const path = join(dir, entry.name);
      if (entry.isDirectory()) visit(path);
      else if (entry.isFile()) files[path.slice(root.length + 1)] = createHash('sha256').update(readFileSync(path)).digest('hex');
      else throw new Error('Unexpected non-regular QA asset: ' + path);
    }
  }
  visit(root);
  return files;
}
function summary(data) {
  if (data?.items && data.sceneAssetPath) return {
    sceneAssetPath: data.sceneAssetPath, keys: Object.keys(data), items: data.items.length,
    floors: data.floors?.length,
    doors: data.items.filter(x => /service_window/i.test(x.prefabAssetPath || '')).map(x => ({
      instanceId: x.instanceId, hierarchyPath: x.hierarchyPath, prefabGuid: x.prefabGuid,
      prefabAssetPath: x.prefabAssetPath, footprint: x.footprint, localScale: x.localScale,
    })),
    carriers: data.items.filter(x => /Horde Super/.test(x.hierarchyPath)).map(x => ({ hierarchyPath: x.hierarchyPath, ...x.specificTag })),
  };
  if (data?.tools) {
    const tool = data.tools.find(x => x.name === 'oc2_save_level_mode_config');
    return { toolNames: data.tools.map(x => x.name), modeSchemaSha256: hash(tool?.inputSchema),
      hordeSuper: tool?.inputSchema?.properties?.config?.properties?.hordeSuper,
      rulesPresent: !!tool?.inputSchema?.properties?.config?.properties?.hordeConfigs?.items?.properties?.superDoorRules,
      overridePresent: !!tool?.inputSchema?.properties?.config?.properties?.hordeConfigs?.items?.properties?.waves?.items?.properties?.superEnemyCount };
  }
  return data;
}
async function http(method, path, body, allowError = false) {
  const started = new Date().toISOString();
  const response = await fetch(base + path, {
    method, headers: body ? { 'Content-Type': 'application/json' } : {},
    body: body ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(180000),
  });
  const text = await response.text();
  let data;
  try { data = JSON.parse(text); } catch { data = { raw: text }; }
  console.log(JSON.stringify({ started, method, path, status: response.status,
    requestSha256: body ? hash(body) : null, responseSha256: hash(data), response: summary(data) }));
  if (!allowError) assert(response.ok && !data.error && data.ok !== false, `${method} ${path}: ${text.slice(0, 1000)}`);
  return { status: response.status, data };
}
const get = async path => (await http('GET', path)).data;
const post = async (path, body) => (await http('POST', path, body)).data;
async function schema() {
  const tools = await get('/api/mcp/tools');
  const config = tools.tools.find(x => x.name === 'oc2_save_level_mode_config')?.inputSchema?.properties?.config;
  assert(config?.properties?.hordeSuper?.properties?.scale, 'OLD BRIDGE: hordeSuper schema absent');
  assert(config.properties.hordeConfigs.items.properties.superDoorRules, 'OLD BRIDGE: rules absent');
  assert(config.properties.hordeConfigs.items.properties.waves.items.properties.superEnemyCount, 'OLD BRIDGE: override absent');
}
function requireClean() {
  assert(/^qa_hordesuper_20261120_[a-z0-9_]+$/.test(setName), 'Dedicated QA set required');
  assert(cleanEvidence === 'all-loaded-scenes-clean', 'Fresh external dirty check required; never auto-save user work');
}
async function level() {
  assert(/^qa_hordesuper_20261120_[a-z0-9_]+$/.test(setName));
  const levels = await get(`/api/sets/${setName}/levels`);
  assert.equal(levels.levels.length, 1);
  const found = levels.levels[0];
  assert(found.assetPath.startsWith(`Assets/LevelSets/${setName}/`));
  assert.equal(found.gameMode, 'Horde');
  return found;
}
async function mode(found) { return get('/api/level/mode-config?assetPath=' + encodeURIComponent(found.assetPath)); }
async function layout(found) { return get('/api/scene/layout?assetPath=' + encodeURIComponent(found.sceneAssetPath)); }
function writable(config) { const value = structuredClone(config); delete value.enemies; return value; }
function checkDoor(doc) {
  const matches = doc.items.filter(x => x.prefabGuid === superGuid);
  assert.equal(matches.length, 1);
  const door = matches[0];
  assert.equal(door.prefabAssetPath, superPath);
  assert.deepEqual(door.footprint, { cellsX: 4, cellsZ: 2 });
  assert.deepEqual(door.localScale, { x: 1, y: 1, z: 1 });
  return door;
}
await schema();
if (['save-mode', 'reject-excess', 'reject-override', 'reload', 'audit-disk', 'play-4p-rule', 'restore-4p-rule'].includes(action)) {
  assert(/^qa_hordesuper_20261120_[a-z0-9_]+$/.test(setName));
  const active = await get('/api/scene/layout');
  assert.equal(active.sceneAssetPath, `Assets/LevelSets/${setName}/scenes/horde_super_qa.unity`,
    'Target QA scene must already be active; do not discard a different scene on rerun');
}
if (action === 'probe') {
  const doc = await get('/api/scene/layout');
  await get('/api/env/status');
  await get('/api/health');
  await get('/api/sets');
  if (doc.sceneAssetPath === 'Assets/LevelSets/web_tester2/scenes/webtest_horde1.unity') {
    const levels = await get('/api/sets/web_tester2/levels');
    const found = levels.levels.find(x => x.sceneAssetPath === doc.sceneAssetPath);
    assert(found);
    const config = await mode(found);
    assert.equal(config.gameMode, 'Horde');
    console.log(JSON.stringify({ check: 'readonly-mode-schema', hordeSuper: config.hordeSuper,
      players: config.hordeConfigs.length, apple: config.enemies.find(x => x.id === 'unbread_c') }));
  }
} else if (action === 'create-set') {
  requireClean();
  const sets = await get('/api/sets');
  assert(!sets.sets.some(x => x.setName === setName), 'QA set already exists; no retry');
  await post('/api/set/create', { setName, levelSetName: 'Horde Super QA 2026-11-20', levelSetNameZH: 'Horde Super QA 2026-11-20' });
  const readback = await get('/api/sets');
  assert.equal(readback.sets.filter(x => x.setName === setName).length, 1);
  await get('/api/scene/layout');
} else if (action === 'create-level') {
  requireClean();
  assert.equal((await get(`/api/sets/${setName}/levels`)).levels.length, 0);
  await post('/api/level/create', { setName, levelId: 'horde_super_qa', levelName: 'Horde Super QA', gameMode: 'Horde' });
  const found = await level();
  const config = await mode(found);
  assert.deepEqual(config.hordeSuper, defaults);
  assert.equal(config.kitchenHealth, 200);
  const apple = config.enemies.find(x => x.id === 'unbread_c');
  assert(apple);
  assert(config.hordeConfigs.every(p => p.waves.every(w => w.enemyGuids.every(g => g === apple.guid))));
} else if (action === 'place-door') {
  requireClean();
  const found = await level();
  const doc = await layout(found);
  assert(!doc.items.some(x => x.prefabGuid === superGuid));
  const ordinary = doc.items.find(x => /service_window\.prefab$/i.test(x.prefabAssetPath || ''));
  assert(ordinary, 'No ordinary Horde door to clone; do not manufacture layout structure');
  const door = structuredClone(ordinary);
  door.prefabGuid = superGuid;
  door.prefabAssetPath = superPath;
  door.instanceId = 'new:hordesuper:20261120_' + setName.split('_').at(-1);
  door.displayName = 'QA_Service_Window_Super';
  door.hierarchyPath = door.parentPath + '/' + door.displayName;
  door.footprint = { cellsX: 4, cellsZ: 2 };
  assert(!doc.items.some(x => x.hierarchyPath === door.hierarchyPath));
  door.localPosition.x += 7.2;
  door.worldPosition.x += 7.2;
  doc.items.push(door);
  console.log(JSON.stringify({ check: 'clone-fields', original: ordinary, added: door, documentKeys: Object.keys(doc) }));
  await post('/api/scene/layout?snap=0.01', doc);
  checkDoor(await layout(found));
} else if (action === 'save-mode') {
  const found = await level();
  const door = checkDoor(await layout(found));
  const config = writable(await mode(found));
  const apple = (await mode(found)).enemies.find(x => x.id === 'unbread_c');
  config.hordeSuper = defaults;
  for (const player of config.hordeConfigs) for (const wave of player.waves) {
    wave.enemyGuids = [apple.guid, apple.guid, apple.guid];
    wave.spawnTimes = [0, 0, 0];
    wave.superEnemyCount = 0;
  }
  config.hordeConfigs[0].superDoorRules = [{ doorPath: door.hierarchyPath, firstWave: 1, everyNWaves: 2, count: 2, intervalSeconds: 0 }];
  await post('/api/level/mode-config', config);
  assert.deepEqual(writable(await mode(found)), config);
  await post('/api/scene/layout?snap=0.01', await layout(found));
  checkDoor(await layout(found));
} else if (action === 'reject-excess' || action === 'reject-override') {
  const found = await level();
  const before = await mode(found);
  const beforeDoc = await layout(found);
  const beforeDisk = diskSnapshot();
  const invalid = writable(before);
  if (action === 'reject-override') invalid.hordeConfigs[0].waves[0].superEnemyCount = 4;
  else invalid.hordeConfigs[0].superDoorRules[0].count = 4;
  const rejected = await http('POST', '/api/level/mode-config', invalid, true);
  assert(rejected.status >= 400, 'Excess replacement unexpectedly accepted');
  assert.match(rejected.data.error || '', /事件|替换|不足|exceed|replacement/i);
  assert.deepEqual(await mode(found), before);
  assert.deepEqual(await layout(found), beforeDoc);
  assert.deepEqual(diskSnapshot(), beforeDisk);
  console.log(JSON.stringify({ check: 'excess-rejected-without-change', modeSha256: hash(before), layoutSha256: hash(beforeDoc),
    qaDiskFiles: Object.keys(beforeDisk).length, qaDiskSnapshotSha256: hash(beforeDisk), diskBytesUnchanged: true }));
} else if (action === 'reload') {
  const found = await level();
  const before = await mode(found);
  const door = checkDoor(await layout(found));
  await post('/api/reload', {});
  assert.deepEqual(await mode(found), before);
  assert.equal(checkDoor(await layout(found)).hierarchyPath, door.hierarchyPath);
  console.log(JSON.stringify({ check: 'api-pseudo-reload-readback', diskReopen: false, playExecuted: false }));
} else if (action === 'play-4p-rule' || action === 'restore-4p-rule') {
  const found = await level();
  const config = writable(await mode(found));
  assert.equal(config.hordeConfigs[0].superDoorRules.length, 1);
  config.hordeConfigs[3].superDoorRules = action === 'play-4p-rule'
    ? structuredClone(config.hordeConfigs[0].superDoorRules) : [];
  await post('/api/level/mode-config', config);
  assert.deepEqual(writable(await mode(found)), config);
  await post('/api/scene/layout?snap=0.01', await layout(found));
  console.log(JSON.stringify({ check: action, temporaryQAOnly: true }));
} else if (action === 'audit-disk') {
  const found = await level();
  const current = writable(await mode(found));
  const doc = await layout(found);
  const door = checkDoor(doc);
  const text = readFileSync(found.sceneAssetPath, 'utf8');
  const prefab = readFileSync(superPath, 'utf8');
  const sidecar = JSON.parse(readFileSync(found.dataDir + '/mode_config~/mode_config.json', 'utf8'));
  assert.deepEqual(writable(sidecar), current);
  const tags = [...text.matchAll(/^  prefabTag: HordeSuper\|(.+)$/gm)];
  assert.equal(tags.length, 1);
  const payload = JSON.parse(decodeURIComponent(tags[0][1].trim()));
  assert.deepEqual(writable(payload), current);
  assert.match(text, new RegExp('m_ParentPrefab: \\{fileID: 100100000, guid: ' + superGuid));
  assert.match(prefab, /prefabTag: HordeSuperDoor\|/);
  const blocks = [...text.matchAll(/^--- !u!\d+ &(\d+)(?: stripped)?\r?\n([\s\S]*?)(?=^--- !u!|$(?![\s\S]))/gm)];
  const objects = new Map(blocks.map(m => [m[1], m[2]]));
  const configObject = blocks.find(m => /^GameObject:/m.test(m[2]) && /^  m_Name: Config\r?$/m.test(m[2]));
  assert(configObject);
  const transform = blocks.find(m => /^Transform:/m.test(m[2]) && m[2].includes('m_GameObject: {fileID: ' + configObject[1] + '}'));
  assert(transform);
  const parentTransform = objects.get(transform[2].match(/m_Father: \{fileID: (\d+)\}/)[1]);
  const parentObject = objects.get(parentTransform.match(/m_GameObject: \{fileID: (\d+)\}/)[1]);
  assert.match(parentObject, /^  m_Name: Horde Super\r?$/m);
  const designTransform = objects.get(parentTransform.match(/m_Father: \{fileID: (\d+)\}/)[1]);
  const designObject = objects.get(designTransform.match(/m_GameObject: \{fileID: (\d+)\}/)[1]);
  assert.match(designObject, /^  m_Name: Design\r?$/m);
  const files = diskSnapshot();
  console.log(JSON.stringify({ check: 'disk-carriers', carrierPath: 'Design/Horde Super/Config',
    configTagCount: tags.length, tagPayloadEqualsModeGet: true, sidecarEqualsModeGet: true,
    doorPath: door.hierarchyPath, inheritedDoorTag: 'HordeSuperDoor|',
    prefabGuid: superGuid, prefabSha256: createHash('sha256').update(prefab).digest('hex'),
    sceneSha256: createHash('sha256').update(text).digest('hex'), qaDiskFiles: Object.keys(files).length,
    qaDiskSnapshotSha256: hash(files), playExecuted: false }));
} else throw new Error('Unknown action: ' + action);
console.log(JSON.stringify({ completed: action, at: new Date().toISOString(), playExecuted: false }));
