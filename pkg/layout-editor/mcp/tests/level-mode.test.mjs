import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createServer } from "node:http";
import { createRequire } from "node:module";
import { test } from "node:test";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";
import { BridgeClient, BridgeError } from "../dist/bridge-client.js";
import { handleModeTool, ModeToolError, modeToolDefinitions } from "../dist/level-mode.js";

const path = "Assets/LevelSets/test/data/one/LevelInfo_one.asset";
const recipe = "a".repeat(32);
const enemy = "b".repeat(32);
const config = (gameMode = "Dynamic") => ({
  assetPath: path, gameMode, targetHealth: 100, targetRepairSpeed: 0.1,
  targetRepairThreshold: 25, kitchenHealth: 1000, minOrderCount: 1, maxOrderCount: 3,
  phases: gameMode === "Dynamic" ? [1, 2].map((n) => ({ id: `phase_${n}`, durationSeconds: 60, recipeGuids: [recipe] })) : null,
  hordeConfigs: gameMode === "Horde" ? [1, 2, 3, 4].map((n) => ({ targetRepairCostMax: n * 100, waves: [{ id: "wave_1", intervalSeconds: 5, recipeGuids: [recipe], enemyGuids: [enemy, enemy], spawnTimes: [0, 0] }] })) : null,
  enemies: [{ guid: enemy, id: "unbread_a", nameZh: "面包", nameEn: "Unbread", assetPath: "Assets/common04/game_environment/horde/enemies/unbread_a.asset" }],
});

function fakeBridge(getValue, postValue = { ok: true }) {
  const calls = [];
  return {
    calls,
    async get(url) { calls.push(["GET", url]); return typeof getValue === "function" ? getValue(url) : structuredClone(getValue); },
    async post(url, body) { calls.push(["POST", url, body]); return typeof postValue === "function" ? postValue(url, body) : postValue; },
  };
}

function superConfig() {
  const value = config("Horde");
  value.hordeSuper = { targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14 };
  for (const [p, player] of value.hordeConfigs.entries()) {
    player.superDoorRules = ["Z", "A"].map((door) => ({ doorPath: `Doors/${door}`, firstWave: 2, everyNWaves: 2, count: 1, intervalSeconds: p }));
    player.waves = [0, 0, -1, 1].map((count, w) => ({ ...structuredClone(player.waves[0]), id: `p${p}_w${w}`, enemyGuids: [enemy, "c".repeat(32)], spawnTimes: [10, 0], superEnemyCount: count }));
  }
  return value;
}

const apple = "665f525a4078ed6419ad063d67556adc";
const bread = "c9d50a79716f8c84f990d6c36c8ca5cf";
const queueEnemies = { breadGuid: bread, appleGuid: apple };
function queueConfig() {
  const value = superConfig();
  for (const [p, player] of value.hordeConfigs.entries()) {
    player.waves = [{ id: `queue_${p}`, intervalSeconds: 5, recipeGuids: [recipe], enemyGuids: [enemy], spawnTimes: [999], superEnemyCount: 0, doorQueues: [
      { doorPath: "Doors/Z", normalCount: 1, level2Count: 1, superCount: 1, intervalSeconds: 3, startTimeSeconds: p + 10 },
      { doorPath: "Doors/A", normalCount: 1, level2Count: 0, superCount: 0, intervalSeconds: 2, startTimeSeconds: p + 100 },
    ] }];
  }
  return value;
}

function compiledQueueConfig(value) {
  const copy = structuredClone(value);
  for (const player of copy.hordeConfigs) for (const wave of player.waves) {
    wave.doorQueues.sort((a, b) => a.doorPath < b.doorPath ? -1 : a.doorPath > b.doorPath ? 1 : 0);
    wave.enemyGuids = [];
    wave.spawnTimes = [];
    for (const row of wave.doorQueues) for (let i = 0; i < row.normalCount + row.level2Count + row.superCount; i++) {
      wave.enemyGuids.push(i < row.normalCount ? bread : apple);
      wave.spawnTimes.push(row.startTimeSeconds + i * row.intervalSeconds);
    }
  }
  return copy;
}

test("door queues compile stale, empty or omitted native arrays on a clone before validation for all players", async () => {
  for (const arrays of ["stale", "empty", "missing"]) {
    const value = queueConfig();
    for (const player of value.hordeConfigs) {
      // Inactive periodic rules would need far more than the four compiled events.
      player.superDoorRules.forEach((rule) => { rule.firstWave = 1; rule.count = 256; });
      if (arrays === "empty") Object.assign(player.waves[0], { enemyGuids: [], spawnTimes: [] });
      if (arrays === "missing") { delete player.waves[0].enemyGuids; delete player.waves[0].spawnTimes; }
    }
    const before = structuredClone(value);
    const actual = compiledQueueConfig(value);
    actual.hordeConfigs.forEach((player) => player.waves[0].doorQueues.reverse());
    const bridge = fakeBridge(actual);
    const data = await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge);
    assert.equal(data.verified, true);
    assert.deepEqual(value, before);
    const body = bridge.calls[0][2];
    for (const [p, player] of body.hordeConfigs.entries()) {
      assert.deepEqual(player.waves[0].enemyGuids, [bread, bread, apple, apple]);
      assert.deepEqual(player.waves[0].spawnTimes, [p + 100, p + 10, p + 13, p + 16]);
      assert.deepEqual(player.waves[0].doorQueues.map((row) => row.doorPath), ["Doors/A", "Doors/Z"]);
      assert.equal(player.waves[0].id, `queue_${p}`);
    }
    assert.deepEqual(bridge.calls.map((call) => call[0]), ["POST", "GET"]);
  }
});

test("door queue validation rejects conflicts, bad rows, duplicate paths, total and last-time overflow without writes", async () => {
  const changes = [
    (v) => { v.hordeSuper = null; },
    (v) => { delete v.hordeSuper; },
    (v) => { v.hordeConfigs[3].waves[0].superEnemyCount = -1; },
    (v) => { v.hordeConfigs[3].waves[0].superEnemyCount = 1; },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues[1].doorPath = "Doors/Z"; },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues[1].doorPath = "Doors/../Z"; },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues.forEach((row) => { row.normalCount = row.level2Count = row.superCount = 0; }); },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues[0].normalCount = 254; },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues[0].intervalSeconds = 86400; },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues[0].unknown = 1; },
    (v) => { delete v.hordeConfigs[3].waves[0].doorQueues[0].normalCount; },
    (v) => { v.hordeConfigs[3].waves[0].doorQueues = Array(257).fill(v.hordeConfigs[3].waves[0].doorQueues[0]); },
  ];
  for (const field of ["normalCount", "level2Count", "superCount", "startTimeSeconds", "intervalSeconds"]) {
    for (const invalid of [-1, 0.5, "1", null, Infinity, field.includes("Count") ? 257 : 86401]) changes.push((v) => { v.hordeConfigs[3].waves[0].doorQueues[0][field] = invalid; });
  }
  for (const invalid of [false, "queues", {}, [null], [false]]) changes.push((v) => { v.hordeConfigs[3].waves[0].doorQueues = invalid; });
  for (const change of changes) {
    const value = queueConfig();
    change(value);
    const before = structuredClone(value);
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), (e) => e.code === "INVALID_ARGUMENT");
    assert.equal(bridge.calls.length, 0);
    assert.deepEqual(value, before);
  }
});

test("door queue readback checks raw compiled arrays and every row field, never repairs corrupt readback", async () => {
  const value = queueConfig();
  const correct = compiledQueueConfig(value);
  assert.deepEqual(await handleModeTool("oc2_get_level_mode_config", { assetPath: path }, fakeBridge(correct)), correct);
  const legacy = structuredClone(correct);
  legacy.hordeConfigs[3].waves[0].enemyGuids.fill(apple);
  assert.deepEqual(await handleModeTool("oc2_get_level_mode_config", { assetPath: path }, fakeBridge(legacy)), legacy);
  const changes = [
    (v) => { v.hordeConfigs[3].waves[0].enemyGuids[0] = enemy; },
    (v) => { v.hordeConfigs[3].waves[0].enemyGuids[0] = apple; },
    (v) => { v.hordeConfigs[3].waves[0].enemyGuids.fill(apple); },
    (v) => { v.hordeConfigs[3].waves[0].spawnTimes[0]++; },
    (v) => { delete v.hordeConfigs[3].waves[0].doorQueues; },
    ...["doorPath", "normalCount", "level2Count", "superCount", "intervalSeconds", "startTimeSeconds"].map((key) => (v) => {
      const row = v.hordeConfigs[3].waves[0].doorQueues[0];
      row[key] = key === "doorPath" ? "Doors/Other" : row[key] + 1;
    }),
  ];
  for (const change of changes) {
    const actual = structuredClone(correct);
    change(actual);
    const bridge = fakeBridge(actual);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), (e) => e.code === "READBACK_FAILED" && e.writeOutcome === "acknowledged");
    assert.deepEqual(bridge.calls.map((call) => call[0]), ["POST", "GET"]);
  }
});

test("doorQueues null, empty and omitted are legacy-equivalent; queue bounds include 256 events and second 86400", async () => {
  for (const queues of [undefined, null, []]) {
    const value = config("Horde");
    if (queues !== undefined) value.hordeConfigs.forEach((player) => { player.waves[0].doorQueues = queues; });
    const actual = structuredClone(value);
    actual.hordeConfigs.forEach((player) => { player.waves[0].doorQueues = null; });
    const bridge = fakeBridge(actual);
    assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge)).verified, true);
    assert.deepEqual(bridge.calls[0][2].hordeConfigs[0].waves[0].enemyGuids, [enemy, enemy]);
  }
  const value = queueConfig();
  value.hordeConfigs.forEach((player) => { player.waves[0].doorQueues = [{ doorPath: "Root/Door", normalCount: 256, level2Count: 0, superCount: 0, startTimeSeconds: 86400, intervalSeconds: 0 }]; });
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge(compiledQueueConfig(value)))).verified, true);
});

test("actual frontend nine-wave preset matches MCP compilation and documented four-normal plus one-super totals", async () => {
  const ts = await import("typescript");
  const source = readFileSync(new URL("../../web/src/hordeModeLogic.ts", import.meta.url), "utf8");
  const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } });
  const { nineWaveHordePreset } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);
  const ordinary = ["Doors/A", "Doors/B", "Doors/C", "Doors/D"];
  const doors = [...ordinary.map((doorPath) => ({ doorPath, isSuper: false })), { doorPath: "Doors/Z", isSuper: true }];
  const waves = nineWaveHordePreset(ordinary, "Doors/Z", [recipe], queueEnemies, doors);
  assert.deepEqual(waves.map((wave) => wave.enemyGuids.length), [17, 22, 29, 31, 35, 43, 54, 67, 65]);
  assert.deepEqual(waves.map((wave) => wave.doorQueues.reduce((sum, row) => sum + row.normalCount + 2 * row.level2Count + 5 * row.superCount, 0)), [19, 29, 41, 38, 47, 64, 78, 100, 141]);
  assert.deepEqual(waves.map((wave) => wave.doorQueues[0].intervalSeconds), [10, 9, 8, 8, 7, 8, 8, 6, 5]);
  assert.deepEqual(waves.map((wave) => wave.doorQueues[4].intervalSeconds), [10, 9, 8, 8, 7, 7, 6, 8, 10]);
  assert.throws(() => nineWaveHordePreset(ordinary.slice(1), "Doors/Z", [recipe], queueEnemies, doors), /4.*1/);
  const value = queueConfig();
  value.hordeConfigs.forEach((player) => { player.waves = structuredClone(waves); });
  const before = structuredClone(value);
  const bridge = fakeBridge(value);
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge)).verified, true);
  assert.deepEqual(value, before);
  assert.deepEqual(bridge.calls[0][2].hordeConfigs[0].waves, waves);
});

test("automatic 9/6/3-wave drafts save all four player difficulties and a shared random menu in one write", async () => {
  const ts = await import("typescript");
  const source = readFileSync(new URL("../../web/src/hordeModeLogic.ts", import.meta.url), "utf8");
  const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } });
  const { autoHordePreset } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`);
  const menu = [recipe, recipe, "d".repeat(32)];
  const doors = ["A", "B", "C", "D", "Z"].map((id) => ({ doorPath: `Doors/${id}`, isSuper: id === "Z" }));
  for (const waveCount of [9, 6, 3]) {
    const value = queueConfig();
    value.hordeConfigs.forEach((player, p) => { player.waves = autoHordePreset(waveCount, p + 1, menu, queueEnemies, doors); });
    const before = structuredClone(value);
    const bridge = fakeBridge(compiledQueueConfig(value));
    const result = await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge);
    assert.equal(result.verified, true);
    assert.deepEqual(value, before, "MCP never mutates the prepared four-player draft");
    assert.deepEqual(bridge.calls.map((call) => call[0]), ["POST", "GET"]);
    const submitted = bridge.calls[0][2];
    assert.equal(submitted.hordeConfigs.length, 4);
    assert.equal(submitted.enemies, undefined);
    for (const [p, player] of submitted.hordeConfigs.entries()) {
      assert.equal(player.targetRepairCostMax, before.hordeConfigs[p].targetRepairCostMax);
      assert.equal(player.waves.length, waveCount);
      assert.deepEqual(player.waves, before.hordeConfigs[p].waves);
      for (const [w, wave] of player.waves.entries()) {
        assert.deepEqual(wave.recipeGuids, menu, "every door receives the wave-wide common random menu, including duplicate weights");
        assert(wave.doorQueues.every((row) => row.normalCount >= 1), "every used door starts with a single-dish enemy");
        if (p) assert(wave.enemyGuids.length > submitted.hordeConfigs[p - 1].waves[w].enemyGuids.length);
      }
    }
    const corrupt = structuredClone(compiledQueueConfig(value));
    corrupt.hordeConfigs[3].waves.at(-1).recipeGuids.pop();
    const mismatchBridge = fakeBridge(corrupt);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, mismatchBridge),
      (e) => e.code === "READBACK_FAILED" && e.writeOutcome === "acknowledged");
    assert.deepEqual(mismatchBridge.calls.map((call) => call[0]), ["POST", "GET"], "never retry a confirmed write with a bad hidden-player menu");
  }
});

test("save rejects a possible two-dish opener while GET preserves legacy plans and later two-dish enemies", async () => {
  const submit = (value) => handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge(compiledQueueConfig(value)));
  for (const count of [2, 5]) {
    const value = queueConfig();
    value.hordeSuper.recipeCount = count;
    const wave = value.hordeConfigs[0].waves[0];
    wave.doorQueues[0] = { ...wave.doorQueues[0], normalCount: 0, level2Count: 0, superCount: 1, startTimeSeconds: 0 };
    if (count === 2) await assert.rejects(submit(value), /1P 第 1 波.*首只怪/);
    else assert.equal((await submit(value)).verified, true, "the rule forbids two dishes, not every super opener");
  }
  for (const [aTime, zTime, doublePath, allowed] of [
    [2, 0, "Doors/A", false], // At the delayed first tick A can precede earlier-time Z.
    [2, 0, "Doors/Z", false], // Z is a strict prefix-time minimum.
    [0, 2, "Doors/Z", true],
    [0, 0, "Doors/Z", true], // An equal-time later door cannot beat ordinal A.
    [0, 0, "Doors/A", false],
  ]) {
    const queued = queueConfig();
    const rows = queued.hordeConfigs[0].waves[0].doorQueues;
    for (const row of rows) Object.assign(row, { normalCount: 1, level2Count: 0, superCount: 0,
      startTimeSeconds: row.doorPath === "Doors/A" ? aTime : zTime });
    Object.assign(rows.find((row) => row.doorPath === doublePath), { normalCount: 0, level2Count: 2 });
    const legacy = compiledQueueConfig(queued);
    assert.deepEqual(await handleModeTool("oc2_get_level_mode_config", { assetPath: path }, fakeBridge(legacy)), legacy);
    const bridge = fakeBridge(legacy);
    if (allowed) assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: queued, confirm: true }, bridge)).verified, true);
    else {
      await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: queued, confirm: true }, bridge), /首只怪/);
      assert.equal(bridge.calls.length, 0, "all ordinal prefix-time candidates are rejected before writing");
    }
  }
  const superOpening = queueConfig();
  superOpening.hordeSuper.recipeCount = 2;
  for (const row of superOpening.hordeConfigs[0].waves[0].doorQueues) Object.assign(row, { normalCount: row.doorPath === "Doors/A" ? 0 : 1,
    level2Count: 0, superCount: row.doorPath === "Doors/A" ? 1 : 0, startTimeSeconds: row.doorPath === "Doors/A" ? 2 : 0 });
  await assert.rejects(submit(superOpening), /首只怪/, "UI delay can make an ordinal-first two-dish super precede the earlier planned single");
  const queued = queueConfig();
  const rows = queued.hordeConfigs[0].waves[0].doorQueues;
  rows[0].normalCount = 1;
  rows[0].intervalSeconds = 0;
  assert.equal((await submit(queued)).verified, true, "the same-door predecessor keeps a later double-dish tier from opening even at zero interval");

  for (const [guids, times, allowed] of [
    [[apple, enemy], [10, 0], false],
    [[enemy, apple], [10, 0], false],
    [[enemy, apple], [0, 0], true],
    [[enemy, apple], [0, 10], true],
    [["46AD22C225801E14C8CA372C9671EF19", enemy], [10, 0], false],
  ]) {
    const value = config("Horde");
    Object.assign(value.hordeConfigs[0].waves[0], { enemyGuids: guids, spawnTimes: times });
    const bridge = fakeBridge(value);
    if (allowed) assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge)).verified, true);
    else {
      await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), /首只怪/);
      assert.equal(bridge.calls.length, 0);
    }
  }
  const replaced = superConfig();
  replaced.hordeConfigs[0].superDoorRules = [{ doorPath: "Doors/A", firstWave: 1, everyNWaves: 1, count: 2, intervalSeconds: 3 }];
  replaced.hordeConfigs[0].waves = [{ id: "opening", intervalSeconds: 12, recipeGuids: [recipe], enemyGuids: [enemy, apple], spawnTimes: [10, 0], superEnemyCount: 0 }];
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: replaced, confirm: true }, fakeBridge(replaced))).verified, true, "the second replacement has a same-door predecessor and cannot open");
  replaced.hordeSuper.recipeCount = 2;
  await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: replaced, confirm: true }, fakeBridge(replaced)), /首只怪/);
});

test("real stdio accepts queue-only plans, POSTs compiled arrays and reports readback corruption without retry", async (t) => {
  let stored;
  let corrupt = false;
  const requests = [];
  const server = createServer(async (req, res) => {
    let text = "";
    for await (const chunk of req) text += chunk;
    requests.push([req.method, req.url]);
    res.setHeader("Content-Type", "application/json");
    if (req.method === "POST") { stored = JSON.parse(text); res.end('{"ok":true}'); }
    else {
      const actual = structuredClone(stored);
      if (corrupt) actual.hordeConfigs[3].waves[0].spawnTimes[0]++;
      res.end(JSON.stringify(actual));
    }
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  const transport = new StdioClientTransport({ command: process.execPath, args: [new URL("../dist/server.js", import.meta.url).pathname], env: { ...process.env, OC2_EDITOR_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` }, stderr: "pipe" });
  const client = new Client({ name: "queue-mode-test", version: "1" });
  t.after(() => client.close());
  await client.connect(transport);
  const value = queueConfig();
  value.hordeConfigs.forEach((player) => {
    player.waves[0].doorQueues[1].normalCount = 0;
    player.waves[0].doorQueues[1].startTimeSeconds = 0;
    player.waves[0].doorQueues[1].intervalSeconds = 86400;
    player.superDoorRules = [{ doorPath: "Old/../Unused", firstWave: 0, everyNWaves: 0, count: -1, intervalSeconds: -1 }];
  });
  value.hordeConfigs.forEach((player) => { delete player.waves[0].enemyGuids; delete player.waves[0].spawnTimes; });
  const success = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: value, confirm: true } });
  assert.equal(success.structuredContent.data.verified, true);
  assert.deepEqual(stored.hordeConfigs[3].waves[0].spawnTimes, [13, 16, 19]);
  assert.equal(stored.hordeConfigs[3].waves[0].doorQueues.length, 2);
  assert.equal(stored.hordeConfigs[3].waves[0].doorQueues[0].normalCount, 0);
  assert.deepEqual(stored.hordeConfigs[3].superDoorRules, value.hordeConfigs[3].superDoorRules);
  const reactivated = structuredClone(value);
  reactivated.hordeConfigs[3].waves.push(config("Horde").hordeConfigs[0].waves[0]);
  const activeRejected = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: reactivated, confirm: true } });
  assert.equal(activeRejected.structuredContent.error.code, "INVALID_ARGUMENT");
  const empty = structuredClone(value);
  empty.hordeConfigs[3].waves[0].doorQueues.forEach((row) => { row.normalCount = row.level2Count = row.superCount = 0; });
  const rejected = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: empty, confirm: true } });
  assert.equal(rejected.structuredContent.error.code, "INVALID_ARGUMENT");
  assert.deepEqual(requests.map((request) => request[0]), ["POST", "GET"]);
  corrupt = true;
  const failure = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: value, confirm: true } });
  assert.equal(failure.structuredContent.error.code, "READBACK_FAILED");
  assert.equal(failure.structuredContent.error.retryable, false);
  assert.deepEqual(requests.map((request) => request[0]), ["POST", "GET", "POST", "GET"]);
});

test("super Horde GET is read-only; save clones all players, sorts rules and preserves original events", async () => {
  const value = superConfig();
  const before = structuredClone(value);
  const actual = structuredClone(value);
  for (const player of actual.hordeConfigs) player.superDoorRules.reverse();
  const bridge = fakeBridge(actual, (_url, body) => {
    assert.notEqual(body.hordeSuper, value.hordeSuper);
    assert.notEqual(body.hordeConfigs[0].waves[0].enemyGuids, value.hordeConfigs[0].waves[0].enemyGuids);
    return { ok: true };
  });
  assert.deepEqual(await handleModeTool("oc2_get_level_mode_config", { assetPath: path }, bridge), actual);
  const data = await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge);
  assert.equal(data.verified, true);
  assert.deepEqual(bridge.calls.map((call) => call[0]), ["GET", "POST", "GET"]);
  const body = bridge.calls[1][2];
  assert.deepEqual(value, before);
  assert.equal(body.hordeConfigs.length, 4);
  for (const [p, player] of body.hordeConfigs.entries()) {
    assert.deepEqual(player.superDoorRules.map((rule) => rule.doorPath), ["Doors/A", "Doors/Z"]);
    assert.deepEqual(player.waves, before.hordeConfigs[p].waves.map((wave) => ({ ...wave, doorQueues: [] })));
    assert.equal(player.superDoorRules[0].intervalSeconds, p);
  }
});

test("legacy missing/null settings stay disabled across GET, clone, save and materialized readback", async () => {
  for (const settings of [undefined, null]) {
    const value = config("Horde");
    if (settings === null) value.hordeSuper = null;
    const before = structuredClone(value);
    const actual = structuredClone(value);
    actual.hordeSuper = null;
    for (const player of actual.hordeConfigs) {
      player.superDoorRules = null;
      player.waves[0].superEnemyCount = 0;
    }
    const bridge = fakeBridge(actual);
    assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge)).verified, true);
    assert.equal(bridge.calls[0][2].hordeSuper, null);
    assert.equal(bridge.calls[0][2].kitchenHealth, before.kitchenHealth);
    assert.deepEqual(bridge.calls[0][2].hordeConfigs[0].waves[0].enemyGuids, before.hordeConfigs[0].waves[0].enemyGuids);
    assert.deepEqual(value, before);
    const read = fakeBridge(value);
    assert.deepEqual(await handleModeTool("oc2_get_level_mode_config", { assetPath: path }, read), before);
    assert.deepEqual(value, before);
  }
  const unexpected = config("Horde");
  unexpected.hordeSuper = superConfig().hordeSuper;
  await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: config("Horde"), confirm: true }, fakeBridge(unexpected)), (e) => e.code === "READBACK_FAILED");
});

test("super settings/rules/overrides reject invalid types, ranges and paths before POST", async () => {
  const require = createRequire(import.meta.url);
  const sdkRequire = createRequire(require.resolve("@modelcontextprotocol/sdk/server/index.js"));
  const Ajv = sdkRequire("ajv/dist/2020.js").default;
  const validate = new Ajv({ strict: false }).compile(modeToolDefinitions.find((t) => t.name === "oc2_save_level_mode_config").inputSchema);
  const cases = [];
  const add = (change) => { const value = superConfig(); change(value); cases.push(value); };
  for (const [field, values] of Object.entries({ targetHealth: [0, 1000001, 1.5, "300", null], repairCost: [-1, 1000001, 0.5], recipeCount: [0, 257, 1.5], scale: [0, 0.009, 100.01, "2"], targetDamage: [-1, 1000001], kitchenDamage: [-1, 1000001] })) {
    for (const invalid of values) add((v) => { v.hordeSuper[field] = invalid; });
    add((v) => { delete v.hordeSuper[field]; });
  }
  for (const invalid of [false, [], 1, "settings"]) add((v) => { v.hordeSuper = invalid; });
  add((v) => { v.hordeSuper.unknown = true; });
  add((v) => { Object.assign(v, config("Dynamic")); });
  for (const invalid of [false, {}, "rules", [null], Array(257).fill({})]) add((v) => { v.hordeConfigs[0].superDoorRules = invalid; });
  for (const invalid of ["", "/Doors/A", "Doors/A/", "Doors//A", "Doors/./A", "Doors/../A", "Doors/ A", "Doors /A", "Doors/A ", "Doors\\A", "Doors/\u0085A", "a".repeat(2049)]) add((v) => { v.hordeConfigs[0].superDoorRules[0].doorPath = invalid; });
  for (const [field, values] of Object.entries({ firstWave: [0, 129, 1.5, "1"], everyNWaves: [0, 129, 1.5], count: [0, 257, 0.5], intervalSeconds: [-1, 86401, 0.5] })) {
    for (const invalid of values) add((v) => { v.hordeConfigs[0].superDoorRules[0][field] = invalid; });
    add((v) => { delete v.hordeConfigs[0].superDoorRules[0][field]; });
  }
  add((v) => { v.hordeConfigs[0].superDoorRules[0].unknown = true; });
  for (const invalid of [-2, 257, 0.5, null, "1", true]) add((v) => { v.hordeConfigs[0].waves[0].superEnemyCount = invalid; });
  for (const value of cases) {
    assert.equal(validate({ config: value, confirm: true }), false, JSON.stringify(value));
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), (e) => e.code === "INVALID_ARGUMENT");
    assert.equal(bridge.calls.length, 0);
  }
  for (const invalid of [NaN, Infinity, -Infinity]) {
    for (const field of ["scale", "targetDamage", "kitchenDamage"]) {
      const value = superConfig();
      value.hordeSuper[field] = invalid;
      const bridge = fakeBridge(null);
      await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), (e) => e.code === "INVALID_ARGUMENT");
      assert.equal(bridge.calls.length, 0);
    }
  }
});

test("super schedule checks all players, one-based cycles, per-door overrides and shortage without appending", async () => {
  const value = superConfig();
  // firstWave=2: wave 1 is off-cycle, wave 2 replaces two events;
  // wave 3 disables, and wave 4 overrides each bound door independently.
  for (const player of value.hordeConfigs) player.waves[2].enemyGuids = [enemy];
  for (const player of value.hordeConfigs) player.waves[2].spawnTimes = [0];
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge(value))).verified, true);
  const offCycle = structuredClone(value);
  offCycle.hordeConfigs[0].waves[0].superEnemyCount = 1;
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: offCycle, confirm: true }, fakeBridge(offCycle))).verified, true);
  for (const override of [0, 2]) {
    const invalid = structuredClone(value);
    invalid.hordeConfigs[3].waves[override === 0 ? 1 : 0].superEnemyCount = override;
    if (override === 0) {
      invalid.hordeConfigs[3].waves[1].enemyGuids.pop();
      invalid.hordeConfigs[3].waves[1].spawnTimes.pop();
    }
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: invalid, confirm: true }, bridge), /不能追加或截断/);
    assert.equal(bridge.calls.length, 0);
    invalid.hordeSuper = null; // Rules remain dormant without the opt-in object.
    assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: invalid, confirm: true }, fakeBridge(invalid))).verified, true);
  }
  const duplicate = superConfig();
  duplicate.hordeConfigs[2].superDoorRules[1].doorPath = duplicate.hordeConfigs[2].superDoorRules[0].doorPath;
  const bridge = fakeBridge(null);
  await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: duplicate, confirm: true }, bridge), /唯一/);
  assert.equal(bridge.calls.length, 0);
});

test("super readback tolerates only float32 precision and optional defaults, detects dropped or changed data", async () => {
  const value = superConfig();
  Object.assign(value.hordeSuper, { scale: 2.123456789, targetDamage: 90.123456789, kitchenDamage: 14.123456789 });
  const rounded = structuredClone(value);
  for (const key of ["scale", "targetDamage", "kitchenDamage"]) rounded.hordeSuper[key] = Number(Math.fround(value.hordeSuper[key]).toPrecision(7));
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge(rounded))).verified, true);
  const changes = [
    (v) => { delete v.hordeSuper; },
    (v) => { v.hordeSuper = null; },
    ...["targetHealth", "repairCost", "recipeCount", "scale", "targetDamage", "kitchenDamage"].map((key) => (v) => { v.hordeSuper[key] += 1; }),
    (v) => { delete v.hordeConfigs[3].superDoorRules; },
    ...["doorPath", "firstWave", "everyNWaves", "count", "intervalSeconds"].map((key) => (v) => {
      const rule = v.hordeConfigs[3].superDoorRules[0];
      rule[key] = key === "doorPath" ? "Doors/Other" : rule[key] + 1;
    }),
    (v) => { delete v.hordeConfigs[3].waves[3].superEnemyCount; },
    (v) => { v.hordeConfigs[3].waves[3].spawnTimes.reverse(); v.hordeConfigs[3].waves[3].spawnTimes[0] = 7; },
  ];
  for (const change of changes) {
    const actual = structuredClone(value);
    change(actual);
    const before = structuredClone(value);
    const bridge = fakeBridge(actual);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), (e) => e.code === "READBACK_FAILED" && e.writeOutcome === "acknowledged");
    assert.deepEqual(bridge.calls.map((call) => call[0]), ["POST", "GET"]);
    assert.deepEqual(value, before);
  }
});

test("super schema accepts optional legacy fields, exact boundaries and full settings without applying defaults", async () => {
  const require = createRequire(import.meta.url);
  const sdkRequire = createRequire(require.resolve("@modelcontextprotocol/sdk/server/index.js"));
  const Ajv = sdkRequire("ajv/dist/2020.js").default;
  const validate = new Ajv({ strict: false }).compile(modeToolDefinitions.find((t) => t.name === "oc2_save_level_mode_config").inputSchema);
  for (const settings of [null, { targetHealth: 1, repairCost: 0, recipeCount: 1, scale: 0.01, targetDamage: 0, kitchenDamage: 0 }, { targetHealth: 1000000, repairCost: 1000000, recipeCount: 256, scale: 100, targetDamage: 1000000, kitchenDamage: 1000000 }]) {
    const value = config("Horde");
    value.hordeSuper = settings;
    value.hordeConfigs[0].superDoorRules = null;
    value.hordeConfigs[1].superDoorRules = [{ doorPath: "Doors/超级门", firstWave: 128, everyNWaves: 128, count: 256, intervalSeconds: 86400 }];
    value.hordeConfigs[2].waves[0].superEnemyCount = -1;
    value.hordeConfigs[3].waves[0].superEnemyCount = 256;
    const before = structuredClone(value);
    assert.equal(validate({ config: value, confirm: true }), true, JSON.stringify(validate.errors));
    assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge(value))).verified, true);
    assert.deepEqual(value, before);
  }
  const legacy = config("Horde");
  assert.equal(validate({ config: legacy, confirm: true }), true);
  assert.equal(Object.hasOwn(legacy, "hordeSuper"), false);
  assert.equal(Object.hasOwn(legacy.hordeConfigs[0].waves[0], "superEnemyCount"), false);
});

test("real stdio saves super mode through existing REST, reads all players and rejects lost settings without retry", async (t) => {
  let stored;
  let corrupt = false;
  const requests = [];
  const server = createServer(async (req, res) => {
    let text = "";
    for await (const chunk of req) text += chunk;
    requests.push([req.method, req.url]);
    res.setHeader("Content-Type", "application/json");
    if (req.method === "POST") {
      stored = JSON.parse(text);
      for (const player of stored.hordeConfigs) player.superDoorRules.reverse();
      res.end('{"ok":true}');
    } else res.end(JSON.stringify({ ...stored, ...(corrupt ? { hordeSuper: null } : {}), enemies: config().enemies }));
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  const transport = new StdioClientTransport({ command: process.execPath, args: [new URL("../dist/server.js", import.meta.url).pathname], env: { ...process.env, OC2_EDITOR_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` }, stderr: "pipe" });
  const client = new Client({ name: "super-mode-test", version: "1" });
  t.after(() => client.close());
  await client.connect(transport);
  const value = superConfig();
  const response = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: value, confirm: true } });
  assert.equal(response.structuredContent.data.verified, true);
  assert.deepEqual(stored.hordeSuper, value.hordeSuper);
  assert.equal(Object.hasOwn(stored, "enemies"), false);
  for (const [p, player] of stored.hordeConfigs.entries()) {
    assert.deepEqual(player.waves, value.hordeConfigs[p].waves.map((wave) => ({ ...wave, doorQueues: [] })));
    assert.equal(player.superDoorRules[0].intervalSeconds, p);
  }
  corrupt = true;
  const failure = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: value, confirm: true } });
  assert.equal(failure.structuredContent.error.code, "READBACK_FAILED");
  assert.equal(failure.structuredContent.error.retryable, false);
  assert.equal(failure.structuredContent.data.writeOutcome, "acknowledged");
  assert.deepEqual(requests, Array.from({ length: 2 }, () => [["POST", "/api/level/mode-config"], ["GET", `/api/level/mode-config?assetPath=${encodeURIComponent(path)}`]]).flat());
});

test("mode read uses encoded LevelInfo path and never writes", async () => {
  const bridge = fakeBridge(config());
  assert.deepEqual(await handleModeTool("oc2_get_level_mode_config", { assetPath: path }, bridge), config());
  assert.deepEqual(bridge.calls, [["GET", `/api/level/mode-config?assetPath=${encodeURIComponent(path)}`]]);
});

for (const mode of ["Dynamic", "Horde"]) {
  test(`${mode} save strips catalog, preserves IDs/duplicates/player order and verifies readback`, async () => {
    const expected = config(mode);
    const before = structuredClone(expected);
    const actual = structuredClone(expected);
    actual.targetRepairSpeed = Math.fround(actual.targetRepairSpeed);
    const bridge = fakeBridge(actual);
    const data = await handleModeTool("oc2_save_level_mode_config", { config: expected, confirm: true }, bridge);
    assert.equal(data.verified, true);
    assert.equal(bridge.calls.length, 2);
    assert.equal(bridge.calls[0][0], "POST");
    assert.equal(bridge.calls[0][1], "/api/level/mode-config");
    assert.equal("enemies" in bridge.calls[0][2], false);
    assert.deepEqual(expected, before);
    if (mode === "Horde") {
      assert.deepEqual(bridge.calls[0][2].hordeConfigs.map((p) => p.targetRepairCostMax), [100, 200, 300, 400]);
      assert.deepEqual(bridge.calls[0][2].hordeConfigs[0].waves[0].enemyGuids, [enemy, enemy]);
    }
  });
}

test("invalid configurations fail before HTTP", async () => {
  const cases = [
    { ...config(), gameMode: "Campaign" },
    { ...config(), partLevel: { enabled: true } },
    { ...config(), minOrderCount: 4 },
    { ...config(), targetRepairSpeed: Infinity },
    { ...config(), targetHealth: 1.5 },
    { ...config(), phases: [config().phases[0]] },
    { ...config(), phases: [config().phases[0], config().phases[0]] },
    { ...config(), phases: [{ ...config().phases[0], durationSeconds: 0 }, config().phases[1]] },
    { ...config(), phases: [{ ...config().phases[0], recipeGuids: ["invalid"] }, config().phases[1]] },
    { ...config("Horde"), hordeConfigs: config("Horde").hordeConfigs.slice(0, 3) },
    { ...config("Horde"), phases: config().phases },
  ];
  const unequal = config("Horde");
  unequal.hordeConfigs[0].waves[0].spawnTimes = [0];
  cases.push(unequal);
  const excessive = config("Horde");
  for (const player of excessive.hordeConfigs) player.waves = Array.from({ length: 128 }, (_, i) => ({ ...player.waves[0], id: `w${i}`, recipeGuids: Array(256).fill(recipe) }));
  cases.push(excessive);
  for (const value of cases) {
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge), (e) => e instanceof ModeToolError && e.code === "INVALID_ARGUMENT");
    assert.equal(bridge.calls.length, 0);
  }
});

test("large valid Horde data preserves UTF-8 IDs and stays within the byte budget", async () => {
  const value = config("Horde");
  for (const player of value.hordeConfigs) player.waves = Array.from({ length: 128 }, (_, i) => ({ ...player.waves[0], id: `${i}${"中".repeat(120)}`, recipeGuids: Array(110).fill(recipe) }));
  // Exercise the total-entry boundary with multibyte IDs.
  for (const player of value.hordeConfigs) player.waves.splice(64);
  for (const player of value.hordeConfigs) for (const wave of player.waves) wave.recipeGuids = Array(125).fill(recipe);
  value.enemies = null;
  const bridge = fakeBridge(value);
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, bridge)).verified, true);
  assert.ok(Buffer.byteLength(JSON.stringify(value), "utf8") > JSON.stringify(value).length);
  assert.ok(Buffer.byteLength(JSON.stringify(bridge.calls[0][2]), "utf8") <= 2097152);
});

test("manifest and mode input schemas validate actual DTOs and reject mixed modes", () => {
  const require = createRequire(import.meta.url);
  const sdkRequire = createRequire(require.resolve("@modelcontextprotocol/sdk/server/index.js"));
  const Ajv = sdkRequire("ajv/dist/2020.js").default;
  const ajv = new Ajv({ strict: false });
  const schema = JSON.parse(readFileSync(new URL("../schemas/level-mode.schema.json", import.meta.url), "utf8"));
  const validate = ajv.compile(schema);
  assert.equal(validate(config()), true, JSON.stringify(validate.errors));
  assert.equal(validate(config("Horde")), true, JSON.stringify(validate.errors));
  assert.equal(validate({ ...config(), phases: null }), false);
  assert.equal(validate({ ...config("Horde"), hordeConfigs: [] }), false);
  assert.equal(validate({ ...config(), hordeConfigs: config("Horde").hordeConfigs }), false);
  const manifest = JSON.parse(readFileSync(new URL("../tool-manifest.json", import.meta.url), "utf8"));
  const manifestSchema = JSON.parse(readFileSync(new URL("../schemas/tool-manifest.schema.json", import.meta.url), "utf8"));
  const validateManifest = ajv.compile(manifestSchema);
  assert.equal(validateManifest(manifest), true, JSON.stringify(validateManifest.errors));
  for (const tool of modeToolDefinitions) ajv.compile(tool.inputSchema);
  const save = ajv.compile(modeToolDefinitions.find((t) => t.name === "oc2_save_level_mode_config").inputSchema);
  assert.equal(save({ config: config("Campaign"), confirm: true }), false);
  const changeTool = modeToolDefinitions.find((t) => t.name === "oc2_change_level_mode");
  assert.equal(changeTool.inputSchema.properties.convertHordeObjects.default, false);
  const change = ajv.compile(changeTool.inputSchema);
  for (const flag of [undefined, false, true]) {
    assert.equal(change({ assetPath: path, gameMode: "Horde", confirm: true, ...(flag === undefined ? {} : { convertHordeObjects: flag }) }), true);
  }
  for (const flag of [null, "true", "false", 0, 1]) {
    assert.equal(change({ assetPath: path, gameMode: "Horde", confirm: true, convertHordeObjects: flag }), false);
  }
  assert.equal(change({ assetPath: path, gameMode: "Horde", convertHordeObjects: true }), false);
});

test("all writes require confirmation and reject unknown game modes", async () => {
  for (const name of modeToolDefinitions.map((t) => t.name).filter((n) => !n.startsWith("oc2_get") && n !== "oc2_preview_horde_smart_config")) {
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool(name, {}, bridge), /confirm=true/);
    assert.equal(bridge.calls.length, 0);
  }
  await assert.rejects(handleModeTool("oc2_change_level_mode", { assetPath: path, gameMode: "partLevel", confirm: true }, fakeBridge(null)), /gameMode/);
});

test("mode change sends only native DTO and reads mode plus detail", async () => {
  const bridge = fakeBridge((url) => url.startsWith("/api/level?") ? { levelInfoAssetPath: path, gameMode: "Horde" } : config("Horde"));
  const data = await handleModeTool("oc2_change_level_mode", { assetPath: path, gameMode: "Horde", confirm: true }, bridge);
  assert.equal(data.verified, true);
  assert.deepEqual(bridge.calls[0], ["POST", "/api/level/mode", { assetPath: path, gameMode: "Horde", convertHordeObjects: false }]);
  assert.deepEqual(bridge.calls.map((c) => c[0]), ["POST", "GET", "GET"]);
});

test("Horde conversion requires an exact boolean and confirm=true before any HTTP", async () => {
  for (const flag of [null, "true", "false", 0, 1, [], {}]) {
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool("oc2_change_level_mode", { assetPath: path, gameMode: "Horde", convertHordeObjects: flag, confirm: true }, bridge), (e) => e.code === "INVALID_ARGUMENT");
    assert.equal(bridge.calls.length, 0);
  }
  for (const confirm of [undefined, false]) {
    const bridge = fakeBridge(null);
    await assert.rejects(handleModeTool("oc2_change_level_mode", { assetPath: path, gameMode: "Campaign", convertHordeObjects: true, confirm }, bridge), /confirm=true/);
    assert.equal(bridge.calls.length, 0);
  }
});

test("stdio mode change sends default/false/true booleans over HTTP in both directions", async (t) => {
  let mode = "Campaign";
  const requests = [];
  const server = createServer(async (req, res) => {
    let text = "";
    for await (const chunk of req) text += chunk;
    res.setHeader("Content-Type", "application/json");
    if (req.method === "POST") {
      const body = JSON.parse(text);
      requests.push({ url: req.url, body });
      mode = body.gameMode;
      res.end('{"ok":true}');
    } else if (req.url.startsWith("/api/level?")) {
      res.end(JSON.stringify({ levelInfoAssetPath: path, gameMode: mode }));
    } else res.end(JSON.stringify(config(mode)));
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  const transport = new StdioClientTransport({ command: process.execPath, args: [new URL("../dist/server.js", import.meta.url).pathname], env: { ...process.env, OC2_EDITOR_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` }, stderr: "pipe" });
  const client = new Client({ name: "mode-conversion-test", version: "1" });
  t.after(() => client.close());
  await client.connect(transport);
  for (const gameMode of ["Horde", "Campaign", "Dynamic"]) {
    for (const flag of [undefined, false, true]) {
      const response = await client.callTool({ name: "oc2_change_level_mode", arguments: { assetPath: path, gameMode, confirm: true, ...(flag === undefined ? {} : { convertHordeObjects: flag }) } });
      assert.equal(response.structuredContent.ok, true);
      assert.equal(response.structuredContent.data.verified, true);
      assert.deepEqual(requests.at(-1), { url: "/api/level/mode", body: { assetPath: path, gameMode, convertHordeObjects: flag === true } });
    }
  }
  assert.equal(requests.length, 9);
});

for (const mode of [undefined, "Dynamic", "Horde"]) {
  test(`create ${mode || "default Campaign"} discovers actual path and verifies detail`, async () => {
    const wantedMode = mode || "Campaign";
    const bridge = fakeBridge((url) => url.includes("/sets/") ? { levels: [{ sceneName: "one", assetPath: path }] } : url.startsWith("/api/level?") ? { gameMode: wantedMode, levelInfoAssetPath: path } : config(wantedMode));
    const data = await handleModeTool("oc2_create_level", { setName: "test", levelId: "one", ...(mode ? { gameMode: mode } : {}), confirm: true }, bridge);
    assert.equal(data.verified, true);
    assert.deepEqual(bridge.calls[0], ["POST", "/api/level/create", { setName: "test", levelId: "one", gameMode: wantedMode }]);
    assert.deepEqual(bridge.calls.map((c) => c[0]), ["POST", "GET", "GET", "GET"]);
  });
}

test("write/readback failures are explicit and never repeat POST", async () => {
  for (const post of [() => { throw new BridgeError("offline"); }, { error: "not saved" }, { ok: false }]) {
    const bridge = fakeBridge(config(), post);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: config(), confirm: true }, bridge), (e) => e.code === "WRITE_UNCONFIRMED" && e.writeOutcome === "unknown");
    assert.equal(bridge.calls.length, 1);
  }
  for (const actual of [null, { ...config(), targetHealth: 99 }, { ...config(), targetRepairSpeed: 0 }, { ...config(), gameMode: "Horde" }, { ...config(), assetPath: "other" }]) {
    const bridge = fakeBridge(actual);
    await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: config(), confirm: true }, bridge), (e) => e.code === "READBACK_FAILED" && e.writeOutcome === "acknowledged");
    assert.equal(bridge.calls.filter((c) => c[0] === "POST").length, 1);
  }
});

test("readback accepts Unity float JSON precision but rejects a changed repair setting", async () => {
  const value = { ...config(), targetRepairSpeed: 0.123456789 };
  assert.equal((await handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge({ ...value, targetRepairSpeed: 0.1234568 }))).verified, true);
  await assert.rejects(handleModeTool("oc2_save_level_mode_config", { config: value, confirm: true }, fakeBridge({ ...value, targetRepairSpeed: 0.12345 })), (e) => e.code === "READBACK_FAILED");
});

test("BridgeClient REST encoding and bounded timeout", async (t) => {
  const requests = [];
  const server = createServer(async (req, res) => {
    let body = "";
    for await (const chunk of req) body += chunk;
    requests.push({ url: req.url, method: req.method, body });
    if (req.url === "/timeout") return;
    res.setHeader("Content-Type", "application/json");
    res.end(JSON.stringify({ ok: true }));
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  const bridge = new BridgeClient(`http://127.0.0.1:${server.address().port}`);
  assert.deepEqual(await bridge.post("/api/level/mode", { assetPath: path, gameMode: "Horde" }, 1000), { ok: true });
  assert.deepEqual(JSON.parse(requests[0].body), { assetPath: path, gameMode: "Horde" });
  await assert.rejects(bridge.get("/timeout", 25), /无法连接/);
});

test("stdio initialize/list/call expose tools, manifest and write error semantics", async (t) => {
  const transport = new StdioClientTransport({ command: process.execPath, args: [new URL("../dist/server.js", import.meta.url).pathname], stderr: "pipe" });
  const client = new Client({ name: "mode-contract-test", version: "1" });
  t.after(() => client.close());
  await client.connect(transport);
  const { tools } = await client.listTools();
  const manifest = JSON.parse(readFileSync(new URL("../tool-manifest.json", import.meta.url), "utf8"));
  for (const definition of modeToolDefinitions) {
    const tool = tools.find((candidate) => candidate.name === definition.name);
    assert.ok(tool);
    assert.deepEqual(tool.inputSchema, definition.inputSchema);
    const entry = manifest.tools.find((candidate) => candidate.name === definition.name);
    assert.notEqual(entry.stdioOnly, true);
    assert.equal(entry.safeToRetry, definition.name.startsWith("oc2_get") || definition.name === "oc2_preview_horde_smart_config");
  }
  assert.ok(tools.some((tool) => tool.name === "oc2_get_scene_layout"));
  assert.ok(tools.some((tool) => tool.name === "oc2_start_export"));
  const response = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: config(), confirm: false } });
  assert.equal(response.isError, true);
  assert.equal(response.structuredContent.operation.sideEffect, "write_asset");
  assert.equal(response.structuredContent.error.retryable, false);
  assert.equal(response.structuredContent.data.writeOutcome, "not_started");
});

test("stdio write calls real REST mock and returns verified readback or non-retryable failure", async (t) => {
  let stored = config();
  let failRead = false;
  const calls = [];
  const server = createServer(async (req, res) => {
    let text = "";
    for await (const chunk of req) text += chunk;
    calls.push([req.method, req.url]);
    res.setHeader("Content-Type", "application/json");
    if (req.method === "POST") { stored = JSON.parse(text); res.end('{"ok":true}'); }
    else if (failRead) { res.statusCode = 500; res.end('{"error":"read failed"}'); }
    else res.end(JSON.stringify({ ...stored, enemies: config().enemies }));
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => { server.closeAllConnections(); server.close(); });
  const transport = new StdioClientTransport({ command: process.execPath, args: [new URL("../dist/server.js", import.meta.url).pathname], env: { ...process.env, OC2_EDITOR_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` }, stderr: "pipe" });
  const client = new Client({ name: "mode-rest-test", version: "1" });
  t.after(() => client.close());
  await client.connect(transport);
  const success = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: config(), confirm: true } });
  assert.equal(success.structuredContent.ok, true);
  assert.equal(success.structuredContent.data.verified, true);
  assert.equal(success.structuredContent.resource.assetPath, path);
  failRead = true;
  const failure = await client.callTool({ name: "oc2_save_level_mode_config", arguments: { config: config(), confirm: true } });
  assert.equal(failure.isError, true);
  assert.equal(failure.structuredContent.error.code, "READBACK_FAILED");
  assert.equal(failure.structuredContent.error.retryable, false);
  assert.equal(failure.structuredContent.data.writeOutcome, "acknowledged");
  assert.equal(calls.filter((call) => call[0] === "POST").length, 2);
});
