import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { test } from "node:test";
import { handleModeTool, modeToolDefinitions } from "../dist/level-mode.js";

const assetPath = "Assets/LevelSets/test/data/one/LevelInfo.asset";
const recipe = "a".repeat(32), bread = "c9d50a79716f8c84f990d6c36c8ca5cf";
const settings = () => ({ version: 1, waveCount: 3, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5,
  players: [70, 80, 90, 100].map(difficulty => ({ difficulty, waves: [] })) });
const config = () => ({ assetPath, gameMode: "Horde", minOrderCount: 1, maxOrderCount: 3,
  targetHealth: 100, kitchenHealth: 200, targetRepairSpeed: 2, targetRepairThreshold: 10, phases: null,
  hordeSuper: { targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14 },
  hordeSmartConfig: settings(), hordeConfigs: [0,1,2,3].map(p => ({ targetRepairCostMax: p * 10, waves: [{
    id: "wave_1", intervalSeconds: 5, recipeGuids: [recipe, recipe], enemyGuids: [bread], spawnTimes: [5],
    superEnemyCount: 0, spawnAfterIntro: true, doorQueues: [{ doorPath: "Doors/A", normalCount: 1,
      level2Count: 0, superCount: 0, startTimeSeconds: 5, intervalSeconds: 10 }],
  }] })) });
const response = value => ({ generatorVersion: 1, config: structuredClone(value), stats: [], warnings: [], sourceHash: "f".repeat(64) });
function bridge(post) {
  const calls = [];
  return { calls, async get(url) { calls.push(["GET",url]); return structuredClone(post); },
    async post(url, body) { calls.push(["POST",url,structuredClone(body)]); return typeof post === "function" ? post(body) : post; } };
}
const request = () => ({ config: config(), settings: settings(), scope: "all", recipeGuids: [recipe, recipe] });

test("smart preview is a single read-only computation without confirmation or save/readback", async () => {
  for (const scope of ["all", "player", "wave", "inspect"]) {
    const input = { ...request(), scope, playerIndex: 2, waveId: "wave_1", expectedSourceHash: "f".repeat(64) };
    const before = structuredClone(input), client = bridge(body => response(body.config));
    const result = await handleModeTool("oc2_preview_horde_smart_config", input, client);
    assert.deepEqual(input, before);
    assert.deepEqual(client.calls, [["POST", "/api/level/horde-smart-preview", before]]);
    assert.deepEqual(result.config, before.config);
    assert.equal(result.sourceHash, before.expectedSourceHash);
  }
});

test("preview preserves unrelated empty, unsorted and stale authoring arrays for backend scope isolation", async () => {
  const input = { ...request(), scope: "wave", playerIndex: 0, waveId: "wave_1" };
  const unrelated = input.config.hordeConfigs[3].waves[0];
  unrelated.doorQueues.unshift({ ...unrelated.doorQueues[0], doorPath: "Doors/Z" });
  unrelated.enemyGuids = []; unrelated.spawnTimes = [];
  input.config.hordeConfigs[2].waves[0].doorQueues = [];
  input.config.hordeConfigs[2].waves[0].spawnAfterIntro = false;
  const before = structuredClone(input), client = bridge(body => response(body.config));
  await handleModeTool("oc2_preview_horde_smart_config", input, client);
  assert.deepEqual(client.calls[0][2], before, "validation may compile its own clone but never the request");
  assert.deepEqual(input, before);
});

test("invalid smart settings and scope are rejected before any request", async () => {
  const changes = [v => { v.settings.players.pop(); }, v => { v.settings.players[0].difficulty = 101; },
    v => { v.settings.players[0].waves = null; }, v => { v.settings.staggerMinSeconds = 6; },
    v => { v.settings.staggerMaxSeconds = 1; }, v => { v.settings.version = 2; },
    v => { v.settings.players[0].waves = [{ waveId:"x", difficultyOffset:-26 }]; },
    v => { v.settings.players[0].waves = [{ waveId:"x", overrideTiming:"true" }]; },
    v => { v.settings.players[0].waves = [{ waveId:"x", sourceHash:"A".repeat(64) }]; },
    v => { v.settings.players[0].waves = [{ waveId:"x", firstSpawnDelaySeconds:-1 }]; },
    v => { v.settings.players[0].waves = [{ waveId:"x", overrideTiming:true, firstSpawnDelaySeconds:0, staggerMinSeconds:0, staggerMaxSeconds:5 }]; },
    v => { v.scope="wave"; }, v => { v.scope="player"; v.playerIndex="2"; },
    v => { v.scope="unexpected"; }, v => { v.confirm=true; },
    v => { v.recipeGuids=["bad"]; }, v => { v.expectedSourceHash="bad"; },
    v => { v.config.hordeConfigs[3].waves[0].spawnAfterIntro="true"; }];
  for (const change of changes) {
    const input = request(); change(input);
    const before = structuredClone(input), client = bridge(null);
    await assert.rejects(handleModeTool("oc2_preview_horde_smart_config",input,client), e => e.code === "INVALID_ARGUMENT");
    assert.equal(client.calls.length, 0); assert.deepEqual(input,before);
  }
});

test("smart metadata and intro timing save once and detect corrupt readback without retry", async () => {
  for (const corrupt of [null, "metadata", "difficulty", "timing", "hash"]) {
    const input = config();
    input.hordeSmartConfig.players[0].waves = [{ waveId:"wave_1", difficultyOffset:0, overrideTiming:false,
      firstSpawnDelaySeconds:0, staggerMinSeconds:0, staggerMaxSeconds:0, authoringHash:"a".repeat(64),sourceHash:"b".repeat(64) }];
    const actual = structuredClone(input);
    if (corrupt === "metadata") delete actual.hordeSmartConfig;
    if (corrupt === "difficulty") actual.hordeSmartConfig.players[3].difficulty--;
    if (corrupt === "timing") actual.hordeConfigs[3].waves[0].spawnAfterIntro=false;
    if (corrupt === "hash") actual.hordeSmartConfig.players[0].waves[0].sourceHash="c".repeat(64);
    const calls = [], client = { async post(url,body) { calls.push(["POST",url]); return {ok:true}; },
      async get(url) { calls.push(["GET",url]); return actual; } };
    const result = handleModeTool("oc2_save_level_mode_config",{config:input,confirm:true},client);
    if (corrupt) await assert.rejects(result,e => e.code === "READBACK_FAILED" && e.writeOutcome === "acknowledged");
    else assert.equal((await result).verified,true);
    assert.deepEqual(calls.map(v=>v[0]),["POST","GET"]);
  }
});

test("preview failures never fall through to a save or retry calculation", async () => {
  const client = bridge(() => { throw new Error("source changed; generate again"); });
  await assert.rejects(handleModeTool("oc2_preview_horde_smart_config",request(),client), /source changed/);
  assert.deepEqual(client.calls.map(v=>v[1]),["/api/level/horde-smart-preview"]);
});

test("preview schema accepts inspect and disabled override zeros, rejects timing opt-in without queues", () => {
  const require = createRequire(import.meta.url);
  const sdkRequire = createRequire(require.resolve("@modelcontextprotocol/sdk/server/index.js"));
  const Ajv = sdkRequire("ajv/dist/2020.js").default;
  const ajv = new Ajv({strict:false});
  const validate = ajv.compile(modeToolDefinitions.find(v=>v.name === "oc2_preview_horde_smart_config").inputSchema);
  const value = request(); value.scope="inspect";
  value.settings.players[0].waves=[{waveId:"wave_1",difficultyOffset:0,overrideTiming:false,
    firstSpawnDelaySeconds:0,staggerMinSeconds:0,staggerMaxSeconds:0,authoringHash:"",sourceHash:""}];
  assert.equal(validate(value),true,JSON.stringify(validate.errors));
  value.settings.players[0].waves[0].overrideTiming=true;
  assert.equal(validate(value),false);
  value.settings.players[0].waves[0].overrideTiming=false;
  value.config.hordeConfigs[0].waves[0].doorQueues=[];
  assert.equal(validate(value),false);
});

test("future authoring versions remain readable without allowing a save with this generator", async () => {
  const value = config(); value.hordeSmartConfig.version=2;
  const reader = bridge(value);
  assert.deepEqual(await handleModeTool("oc2_get_level_mode_config",{assetPath},reader),value);
  const saver = bridge(null);
  await assert.rejects(handleModeTool("oc2_save_level_mode_config",{config:value,confirm:true},saver),e=>e.code === "INVALID_ARGUMENT");
  assert.equal(saver.calls.length,0);
});

test("legacy Unity smart shells save as null on a clone while partial profiles remain errors", async () => {
  const defaults = {version:1,waveCount:9,firstSpawnDelaySeconds:5,staggerMinSeconds:2,staggerMaxSeconds:5};
  for (const shell of [{}, {...defaults,players:[]}, {...defaults,players:null}, defaults]) {
    const value = config(); value.hordeSmartConfig=structuredClone(shell);
    const before=structuredClone(value), actual=structuredClone(value); actual.hordeSmartConfig=null;
    const calls=[], client={async post(url,body){calls.push(["POST",url,structuredClone(body)]);return {ok:true};},async get(url){calls.push(["GET",url]);return actual;}};
    assert.equal((await handleModeTool("oc2_save_level_mode_config",{config:value,confirm:true},client)).verified,true);
    assert.equal(calls[0][2].hordeSmartConfig,null);
    assert.deepEqual(value,before,"legacy recovery never mutates the caller's draft");
    assert.deepEqual(calls.map(v=>v[0]),["POST","GET"]);
  }
  for (const partial of [{version:1},{players:[]},{...defaults,firstSpawnDelaySeconds:6,players:[]}]) {
    const value=config(); value.hordeSmartConfig=partial;
    const before=structuredClone(value), client=bridge(null);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config",{config:value,confirm:true},client),e=>e.code==="INVALID_ARGUMENT");
    assert.equal(client.calls.length,0); assert.deepEqual(value,before);
  }
});

test("smart schema accepts legacy shells only as metadata, never as generation settings", () => {
  const require=createRequire(import.meta.url);
  const sdkRequire=createRequire(require.resolve("@modelcontextprotocol/sdk/server/index.js"));
  const Ajv=sdkRequire("ajv/dist/2020.js").default;
  const ajv=new Ajv({strict:false});
  const save=ajv.compile(modeToolDefinitions.find(v=>v.name==="oc2_save_level_mode_config").inputSchema);
  const preview=ajv.compile(modeToolDefinitions.find(v=>v.name==="oc2_preview_horde_smart_config").inputSchema);
  const defaults={version:1,waveCount:9,firstSpawnDelaySeconds:5,staggerMinSeconds:2,staggerMaxSeconds:5};
  for(const shell of [{},{...defaults,players:[]},{...defaults,players:null},defaults]){
    const value=config();value.hordeSmartConfig=shell;
    assert.equal(save({config:value,confirm:true}),true,JSON.stringify(save.errors));
    assert.equal(preview({config:config(),settings:shell,scope:"all"}),false);
  }
  for(const partial of [{version:1},{players:[]},{...defaults,firstSpawnDelaySeconds:6,players:[]}]){
    const value=config();value.hordeSmartConfig=partial;
    assert.equal(save({config:value,confirm:true}),false);
  }
});
