import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../node_modules/typescript/lib/typescript.js";

const code = ts.transpileModule(fs.readFileSync(new URL("../src/hordeModeLogic.ts", import.meta.url), "utf8"), {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText;
const context = { exports: {} };
vm.runInNewContext(code, context);
const { HORDE_SUPER_DEFAULTS: settings, hordeWaveSignature, previewHordeWave, sameModeReadback,
  sceneSuperDoors, sceneHordeDoors, compileHordeDoorQueues, copyHordeWave, nineWaveHordePreset, autoHordePreset,
  hordeWaveDishCount, hordeOpeningIssues, validateHordeSuper, inspectHordeSmartProfile } = context.exports;
const plain = value => JSON.parse(JSON.stringify(value));
const enemies = new Map(["horde_biscuit_a", "horde_candy_b", "horde_puddin_c", "unbread_a", "unbread_b", "unbread_c"]
  .map(id => [id, { id }]));
const wave = (override = {}) => ({ id: "wave", intervalSeconds: 5, recipeGuids: ["r", "r"],
  enemyGuids: ["unbread_a", "unbread_b", "unbread_c", "unbread_c", "horde_biscuit_a", "horde_puddin_c"],
  spawnTimes: [10, 0, 8, 0, 2, 3], ...override });
const rule = (doorPath, override = {}) => ({ doorPath, firstWave: 2, everyNWaves: 3, count: 2, intervalSeconds: 5, ...override });
const player = { targetRepairCostMax: 100, superDoorRules: [rule("Doors/Z"), rule("Doors/A")], waves: [wave()] };
const config = () => ({ gameMode: "Horde", hordeSuper: { ...settings }, hordeConfigs: [plain(player)] });

test("periodic hits use actual 1-based waves; overrides apply per door outside the cycle", () => {
  for (let w = 1; w <= 8; w++) {
    const result = previewHordeWave(wave(), w, player, settings, enemies);
    assert.equal(result.superCount, [2, 5, 8].includes(w) ? 4 : 0);
    assert.equal(result.ordinaryCount + result.superCount, 6);
  }
  const override = previewHordeWave(wave({ superEnemyCount: 1 }), 1, player, settings, enemies);
  assert.equal(override.superCount, 2);
  assert(override.doors.every(door => !door.periodicHit && door.count === 1));
  assert.equal(previewHordeWave(wave({ superEnemyCount: -1 }), 2, player, settings, enemies).superCount, 0);
});

test("door order is ordinal and first K list entries are replaced; same-door earliest times queue", () => {
  const original = wave();
  const before = plain(original);
  const result = previewHordeWave(original, 2, player, settings, enemies);
  assert.deepEqual(plain(result.doors.map(door => [door.doorPath, door.eventIndices, door.earliestTimes])), [
    ["Doors/A", [0, 1], [10, 15]], ["Doors/Z", [2, 3], [8, 13]],
  ]);
  assert.equal(result.ordinaryDeliveries, 3);
  assert.equal(result.superDeliveries, 20);
  assert.equal(result.totalDeliveries, 23);
  assert.deepEqual(original, before);
});

test("ordinary delivery counts use native 1/1/2 mapping for both enemy families", () => {
  const result = previewHordeWave(wave({ enemyGuids: [...enemies.keys()] }), 1, player, null, enemies);
  assert.equal(result.totalDeliveries, 8);
  assert.equal(previewHordeWave(wave({ enemyGuids: ["unknown"] }), 1, player, null, enemies).totalDeliveries, null);
});

test("legacy null/missing stays opt-out and all optional inheritance forms are equivalent", () => {
  for (const absent of [undefined, null]) {
    assert.equal(previewHordeWave(wave(), 2, player, absent, enemies).superCount, 0);
    assert(sameModeReadback(absent, null, "hordeSuper"));
    assert(sameModeReadback(absent, [], "superDoorRules"));
    assert(sameModeReadback(absent, 0, "superEnemyCount"));
  }
  assert.equal(hordeWaveSignature(wave()), hordeWaveSignature(wave({ superEnemyCount: null })));
  assert.notEqual(hordeWaveSignature(wave()), hordeWaveSignature(wave({ superEnemyCount: -1 })));
  assert.notEqual(hordeWaveSignature(wave()), hordeWaveSignature(wave({ superEnemyCount: 2 })));
  assert(!sameModeReadback(settings, null, "hordeSuper"));
});

test("shortages reject summed multi-door replacements, including hidden player waves", () => {
  const c = config();
  c.hordeConfigs.push({ ...plain(player), waves: [wave({ superEnemyCount: 4 })] });
  assert.throws(() => validateHordeSuper(c, null), /2P 第 1 波.*8.*6.*2/);
  const preview = previewHordeWave(c.hordeConfigs[1].waves[0], 1, player, settings, enemies);
  assert.equal(preview.shortage, 2);
  c.hordeSuper = null;
  assert.doesNotThrow(() => validateHordeSuper(c, null));
});

test("scene selector recognizes real prefab identity and marker names without ordinary doors", () => {
  const items = [
    // ExportStub restores this path from HordeSuperDoor| even when the object was renamed.
    { prefabAssetPath: "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab", hierarchyPath: "Doors/Renamed", displayName: "Renamed" },
    { prefabAssetPath: "", hierarchyPath: "Doors/Service_Window_Super (2)", displayName: "" },
    { prefabAssetPath: "Service_Window.prefab", hierarchyPath: "Doors/Normal", displayName: "普通门" },
    { prefabAssetPath: "Service_Window_Superficial.prefab", hierarchyPath: "Doors/False", displayName: "" },
  ];
  assert.deepEqual(plain(sceneSuperDoors(items)), ["Doors/Renamed", "Doors/Service_Window_Super (2)"]);
  const c = config();
  assert.throws(() => validateHordeSuper(c, ["Doors/A"]), /未找到超级门 Doors\/Z/);
  assert.doesNotThrow(() => validateHordeSuper(c, ["Doors/A", "Doors/Z"]));
});

test("float32 scale minimum survives save/reload and matches backend float bounds", () => {
  for (const scale of [0.01, Math.fround(0.01), Number(Math.fround(0.01).toPrecision(7)), 100]) {
    const c = config(); c.hordeSuper.scale = scale;
    assert.doesNotThrow(() => validateHordeSuper(c, null), `scale=${scale}`);
  }
  const c = config(); c.hordeSuper.scale = 0.00999;
  assert.throws(() => validateHordeSuper(c, null), /超级参数/);
});

test("all native float fields tolerate float32 JSON while integer fields remain exact", () => {
  for (const key of ["targetRepairSpeed", "targetRepairThreshold", "scale", "targetDamage", "kitchenDamage"]) {
    for (const value of [0.01, 0.11111115, 2.123456789, 99.999999, 1e-40]) {
      assert(sameModeReadback(Math.fround(value), value, key), `${key} float32 ${value}`);
      assert(sameModeReadback(Number(Math.fround(value).toPrecision(7)), value, key), `${key} json7 ${value}`);
      assert(!sameModeReadback(value + 0.001, value, key));
      assert(!sameModeReadback(undefined, value, key));
    }
  }
  for (const key of ["targetHealth", "repairCost", "recipeCount", "firstWave", "everyNWaves", "count", "intervalSeconds", "superEnemyCount"]) {
    assert(!sameModeReadback(5.000001, 5, key), key);
  }
});

test("invalid paths, duplicate bindings, nonfinite settings and numeric bounds are rejected", () => {
  for (const path of ["", "/Doors/A", "Doors//A", "Doors/../A", "Doors/A ", "Doors\\A", "Doors/\nA"]) {
    const c = config(); c.hordeConfigs[0].superDoorRules[0].doorPath = path;
    assert.throws(() => validateHordeSuper(c, null), /路径/);
  }
  const duplicate = config(); duplicate.hordeConfigs[0].superDoorRules[0].doorPath = "Doors/A";
  assert.throws(() => validateHordeSuper(duplicate, null), /唯/);
  for (const [key, value] of [["targetHealth", 0], ["repairCost", -1], ["recipeCount", 257], ["scale", NaN],
    ["scale", Infinity], ["scale", 0], ["targetDamage", -1], ["kitchenDamage", Infinity]]) {
    const c = config(); c.hordeSuper[key] = value;
    assert.throws(() => validateHordeSuper(c, null), /超级参数/);
  }
  for (const [key, value] of [["firstWave", 0], ["everyNWaves", 129], ["count", 0], ["intervalSeconds", 0.5]]) {
    const c = config(); c.hordeConfigs[0].superDoorRules[0][key] = value;
    assert.throws(() => validateHordeSuper(c, null), /首波\/周期/);
  }
  for (const value of [-2, 257, 1.5, NaN, Infinity]) {
    const c = config(); c.hordeConfigs[0].waves[0].superEnemyCount = value;
    assert.throws(() => validateHordeSuper(c, null), /超级数量/);
    assert(previewHordeWave(c.hordeConfigs[0].waves[0], 1, player, settings, enemies).superCount <= 512);
  }
});

test("readback accepts float32 and sorted rules while detecting lost or altered fields", () => {
  const expected = config();
  expected.hordeSuper.scale = 2.123456789;
  const actual = plain(expected);
  actual.hordeSuper.scale = Number(Math.fround(expected.hordeSuper.scale).toPrecision(7));
  actual.hordeConfigs[0].superDoorRules.reverse();
  actual.hordeConfigs[0].waves[0].superEnemyCount = 0;
  assert(sameModeReadback(actual, expected));
  for (const mutate of [c => { delete c.hordeSuper; }, c => { c.hordeSuper.recipeCount++; },
    c => { c.hordeConfigs[0].superDoorRules[0].intervalSeconds++; },
    c => { c.hordeConfigs[0].waves[0].superEnemyCount = -1; }, c => { c.hordeConfigs[0].waves[0].spawnTimes[0] += 0.00001; }]) {
    const changed = plain(actual); mutate(changed); assert(!sameModeReadback(changed, expected));
  }
});

const queueDoors = ["Doors/D", "Doors/A", "Doors/C", "Doors/B"].map(doorPath => ({ doorPath, isSuper: false }))
  .concat([{ doorPath: "Doors/Super", isSuper: true }]);
const queueEnemies = { breadGuid: "bread", appleGuid: "apple" };
const queue = (doorPath, overrides = {}) => ({ doorPath, normalCount: 2, level2Count: 1, superCount: 0,
  startTimeSeconds: 3, intervalSeconds: 7, ...overrides });

test("scene queue picker includes ordinary and renamed super doors, excludes Campaign serving stations", () => {
  assert.deepEqual(plain(sceneHordeDoors([
    { prefabAssetPath: "Assets/common04/game_environment/horde/prefabs/Service_Window.prefab", hierarchyPath: "Doors/A", displayName: "Renamed ordinary" },
    { prefabAssetPath: "Assets/commonW6/prefabs/horde/Service_Window_Super.prefab", hierarchyPath: "Doors/Super", displayName: "Renamed super" },
    { prefabAssetPath: "ServingStation.prefab", hierarchyPath: "Doors/Campaign", displayName: "Campaign" },
  ])), [{ doorPath: "Doors/A", isSuper: false }, { doorPath: "Doors/Super", isSuper: true }]);
});

test("queues compile ordinal per-door arrays and three tiers without changing authored objects", () => {
  const w = wave({ superEnemyCount: 0, doorQueues: [queue("Doors/Super", { superCount: 2 }), queue("Doors/A")] });
  const before = plain(w);
  const c = compileHordeDoorQueues(w, queueEnemies, queueDoors);
  assert.deepEqual(plain(c.doorQueues.map(q => q.doorPath)), ["Doors/A", "Doors/Super"]);
  assert.deepEqual(plain(c.enemyGuids), ["bread", "bread", "apple", "bread", "bread", "apple", "apple", "apple"]);
  assert.deepEqual(plain(c.spawnTimes), [3, 10, 17, 3, 10, 17, 24, 31]);
  assert.equal(c.normalCount, 4); assert.equal(c.level2Count, 2); assert.equal(c.superCount, 2);
  assert.equal(c.totalDeliveries, 18);
  assert.deepEqual(w, before);
});

test("nine-wave preset matches all exact enemy/dish totals, timing, menu and independent rows", () => {
  const menus = ["recipe", "recipe", "second"];
  const waves = nineWaveHordePreset(queueDoors.slice(0, 4).map(d => d.doorPath), "Doors/Super", menus, queueEnemies, queueDoors, [11]);
  const compiled = waves.map(w => compileHordeDoorQueues(w, queueEnemies, queueDoors));
  assert.deepEqual(plain(compiled.map(c => c.totalCount)), [17, 22, 29, 31, 35, 43, 54, 67, 65]);
  assert.deepEqual(plain(compiled.map(c => c.totalDeliveries)), [19, 29, 41, 38, 47, 64, 78, 100, 141]);
  const custom = compileHordeDoorQueues(waves[8], queueEnemies, queueDoors, 7);
  assert.equal(custom.totalDeliveries, 151);
  assert.deepEqual(plain(custom.enemyGuids), plain(compiled[8].enemyGuids));
  assert.deepEqual(plain(custom.spawnTimes), plain(compiled[8].spawnTimes));
  assert.deepEqual(plain(custom.doorQueues), plain(compiled[8].doorQueues));
  assert.deepEqual(plain(waves.map(w => w.intervalSeconds)), [11, 5, 5, 5, 5, 5, 5, 5, 5]);
  assert(waves.every(w => w.superEnemyCount === 0));
  waves.forEach((w, index) => assert.deepEqual(plain(w.enemyGuids), plain(compiled[index].enemyGuids)));
  assert(waves.every(w => JSON.stringify(w.recipeGuids) === JSON.stringify(menus)));
  assert.equal(new Set(waves.map(w => w.recipeGuids)).size, 9);
  assert.equal(new Set(waves.flatMap(w => w.doorQueues)).size, 45);
  assert.deepEqual(plain(waves.map(w => w.doorQueues.find(q => q.doorPath === "Doors/A").intervalSeconds)), [10, 9, 8, 8, 7, 8, 8, 6, 5]);
  assert.deepEqual(plain(waves.map(w => w.doorQueues.find(q => q.doorPath === "Doors/Super").intervalSeconds)), [10, 9, 8, 8, 7, 7, 6, 8, 10]);
  assert(waves.every(w => w.doorQueues.every(q => q.startTimeSeconds === 0)));
  assert.throws(() => nineWaveHordePreset(["Doors/A", "Doors/A", "Doors/B", "Doors/C"], "Doors/Super", menus, queueEnemies, queueDoors), /4 个不同/);
  assert.throws(() => nineWaveHordePreset(queueDoors.slice(0, 4).map(d => d.doorPath), "Doors/Super", menus, queueEnemies, null), /4 个不同/);
});

test("automatic 3/6/9-wave adaptation scales kitchen-wide budgets, tier mix and recovery by player count", () => {
  const menus = ["recipe", "recipe", "second"];
  const snapshot = plain(queueDoors);
  for (const waveCount of [3, 6, 9]) {
    const players = [1, 2, 3, 4].map(p => autoHordePreset(waveCount, p, menus, queueEnemies, queueDoors));
    for (let p = 0; p < 4; p++) {
      const waves = players[p];
      assert.equal(waves.length, waveCount);
      const dishes = waves.map(w => hordeWaveDishCount(w, 1, player, settings, enemies));
      for (let w = 0; w < waveCount; w++) {
        const compiled = compileHordeDoorQueues(waves[w], queueEnemies, queueDoors);
        assert.equal(compiled.totalDeliveries, dishes[w]);
        assert(waves[w].doorQueues.every(q => q.normalCount >= 1), `first apple is one-dish at ${p + 1}P wave ${w + 1}`);
        assert(waves[w].doorQueues.filter(q => q.superCount).every(q => q.doorPath === "Doors/Super"));
        assert(waves[w].doorQueues.length <= p + (w < Math.floor(waveCount / 2) ? 1 : 2));
        assert(waves[w].spawnTimes.filter(time => time === 0).length === 1, "only one door opens immediately");
        assert(waves[w].enemyGuids.length <= 256);
        assert.deepEqual(plain(waves[w].recipeGuids), menus);
        if (w) assert(dishes[w] >= dishes[w - 1], "later stage workload never decreases");
        if (p) {
          assert(dishes[w] > hordeWaveDishCount(players[p - 1][w], 1, player, settings, enemies));
          assert(waves[w].intervalSeconds < players[p - 1][w].intervalSeconds || p === 3);
          assert(Math.min(...waves[w].doorQueues.map(q => q.intervalSeconds))
            <= Math.min(...players[p - 1][w].doorQueues.map(q => q.intervalSeconds)));
        }
      }
      assert.equal(new Set(waves.map(w => w.recipeGuids)).size, waveCount);
      assert.equal(new Set(waves.flatMap(w => w.doorQueues)).size, waves.reduce((n, w) => n + w.doorQueues.length, 0));
    }
    const finalDishesPerPlayer = players.map((waves, p) => hordeWaveDishCount(waves.at(-1), waveCount, player, settings, enemies) / (p + 1));
    assert(finalDishesPerPlayer[0] < finalDishesPerPlayer[1]);
    assert(finalDishesPerPlayer[1] < finalDishesPerPlayer[2]);
    assert(finalDishesPerPlayer[2] <= finalDishesPerPlayer[3]);
    assert.deepEqual(plain(players[0][0].enemyGuids), Array(3).fill("bread"));
    assert.equal(players[0][0].intervalSeconds, 35);
    assert.equal(players[0].at(-1).intervalSeconds, 25);
    assert.equal(players[1].at(-1).intervalSeconds, 18);
    assert.equal(players[2].at(-1).intervalSeconds, 12);
    assert.equal(players[3].at(-1).intervalSeconds, 12);
  }
  assert.deepEqual(plain(queueDoors), snapshot);
  assert.deepEqual(menus, ["recipe", "recipe", "second"]);
});

test("short automatic presets retain warmup, middle and final stages; native menu order stays intact", () => {
  const nine = autoHordePreset(9, 4, ["menu"], queueEnemies, queueDoors);
  for (const [length, stages] of [[3, [0, 4, 8]], [6, [0, 2, 3, 5, 6, 8]]]) {
    const shorter = autoHordePreset(length, 4, ["menu"], queueEnemies, queueDoors);
    shorter.forEach((w, i) => {
      assert.equal(w.enemyGuids.length, nine[stages[i]].enemyGuids.length);
      assert.equal(w.intervalSeconds, nine[stages[i]].intervalSeconds);
      assert.equal(hordeWaveDishCount(w, i + 1, player, settings, enemies),
        hordeWaveDishCount(nine[stages[i]], stages[i] + 1, player, settings, enemies));
    });
  }
});

test("automatic presets handle one normal door, one super door and many doors without multiplying load", () => {
  for (const doors of [[{ doorPath: "Only/Normal", isSuper: false }], [{ doorPath: "Only/Super", isSuper: true }],
    Array.from({ length: 256 }, (_, d) => ({ doorPath: `Doors/${String(d).padStart(3, "0")}`, isSuper: d % 3 === 0 }))]) {
    for (const p of [1, 2, 3, 4]) {
      const waves = autoHordePreset(9, p, ["menu"], queueEnemies, doors);
      assert.equal(waves.at(-1).enemyGuids.length, [9, 19, 35, 49][p - 1]);
      waves.forEach(w => {
        const compiled = compileHordeDoorQueues(w, queueEnemies, doors);
        assert(compiled.totalCount <= 256);
        assert(w.doorQueues.every(q => q.normalCount >= 1));
        assert(w.doorQueues.every(q => q.intervalSeconds >= [22, 14, 8, 8][p - 1]));
        assert.equal(w.spawnTimes.filter(t => t === 0).length, 1);
        assert.equal(hordeWaveDishCount(w, 1, player, settings, enemies), compiled.totalDeliveries);
      });
      assert.deepEqual(plain(autoHordePreset(9, p, ["menu"], queueEnemies, [...doors].reverse())), plain(waves));
    }
  }
  for (const doors of [null, [], [{ doorPath: "bad//path", isSuper: false }], [queueDoors[0], queueDoors[0]],
    Array.from({ length: 257 }, (_, d) => ({ doorPath: `Doors/${d}`, isSuper: false }))]) {
    assert.throws(() => autoHordePreset(9, 1, ["menu"], queueEnemies, doors), /窗口/);
  }
  for (const [waves, players] of [[1, 1], [3, 0], [6, 5], [NaN, 4]]) {
    assert.throws(() => autoHordePreset(waves, players, ["menu"], queueEnemies, queueDoors), /自动适配仅支持/);
  }
  assert.throws(() => autoHordePreset(3, 1, ["menu"], {}, queueDoors), /GUID/);
});

test("dish counts distinguish a shared random menu from the number of deliveries and respect super overrides", () => {
  const queued = wave({ recipeGuids: ["same-menu"], doorQueues: [queue("Doors/A"), queue("Doors/Super", { superCount: 2 })] });
  assert.equal(hordeWaveDishCount(queued, 1, player, settings, enemies), 18);
  assert.equal(hordeWaveDishCount(queued, 1, player, { ...settings, recipeCount: 7 }, enemies), 22);
  assert.equal(hordeWaveDishCount(queued, 1, player, null, enemies), 18);
  queued.doorQueues[0].level2Count = NaN;
  assert.equal(hordeWaveDishCount(queued, 1, player, settings, enemies), null);
  assert.equal(hordeWaveDishCount(wave(), 1, player, null, enemies), 9);
  assert.equal(hordeWaveDishCount(wave(), 2, player, settings, enemies), 23);
  assert.equal(hordeWaveDishCount(wave({ enemyGuids: ["unknown"] }), 1, player, null, enemies), null);
});

test("queue opening safety uses ordinal first-event prefix minima and preserves original authoring indices", () => {
  const queued = wave({ doorQueues: [
    queue("Doors/A", { normalCount: 0, startTimeSeconds: 5 }),
    queue("Doors/B", { normalCount: 0, level2Count: 0, startTimeSeconds: 0 }),
    queue("Doors/C", { normalCount: 0, startTimeSeconds: 2 }),
    queue("Doors/D", { normalCount: 1, startTimeSeconds: 2 }),
    queue("Doors/Super", { normalCount: 0, startTimeSeconds: 2 }),
  ] });
  const snapshot = plain(queued);
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies)), [0, 2]);
  assert.deepEqual(queued, snapshot);
  queued.doorQueues[0].normalCount = 1;
  queued.doorQueues[2].normalCount = 1;
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies)), []);
  queued.doorQueues = [queue("Doors/Super", { normalCount: 0, level2Count: 0, superCount: 1, startTimeSeconds: 0 })];
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies)), []);
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies, player, { ...settings, recipeCount: 2 })), [0]);
  queued.doorQueues = [queue("Doors/Z", { normalCount: 1, level2Count: 0, startTimeSeconds: 0 }),
    queue("Doors/A", { normalCount: 0, level2Count: 1, startTimeSeconds: 2 })];
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies)), [1], "late intro/first tick can make ordinal A open before Z");
  queued.doorQueues[1].startTimeSeconds = 0;
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies)), [1], "the ordinal earlier door wins equal timestamps");
  queued.doorQueues.reverse();
  queued.doorQueues[0].normalCount = 1;
  queued.doorQueues[1].normalCount = 0;
  queued.doorQueues[1].level2Count = 1;
  assert.deepEqual(plain(hordeOpeningIssues(queued, enemies)), [], "equal-time later ordinal door cannot be first");
});

test("native opening safety follows every strict prefix minimum, including the unconditional first event", () => {
  const native = wave({ enemyGuids: ["unbread_c", "horde_puddin_c", "unbread_c", "unbread_c", "unbread_a", "unbread_c"],
    spawnTimes: [20, 20, 10, 15, 4, 0] });
  const snapshot = plain(native);
  assert.deepEqual(plain(hordeOpeningIssues(native, enemies)), [0, 2, 5]);
  assert.deepEqual(native, snapshot);
  native.spawnTimes = [0, 0, 0, 0, 0, 0];
  assert.deepEqual(plain(hordeOpeningIssues(native, enemies)), [0]);
  native.enemyGuids[0] = "unbread_b";
  assert.deepEqual(plain(hordeOpeningIssues(native, enemies)), []);
  native.enemyGuids = ["unknown"];
  native.spawnTimes = [0];
  assert.deepEqual(plain(hordeOpeningIssues(native, enemies)), []);
  native.enemyGuids = [];
  native.spawnTimes = [];
  assert.deepEqual(plain(hordeOpeningIssues(native, enemies)), []);
});

test("every automatic preset has safe opening queues for all lengths, player counts and door types", () => {
  for (const length of [3, 6, 9]) for (const p of [1, 2, 3, 4]) {
    for (const doors of [queueDoors, [{ doorPath: "Only/Super", isSuper: true }], [{ doorPath: "Only/Normal", isSuper: false }]]) {
      autoHordePreset(length, p, ["menu"], queueEnemies, doors).forEach(w => assert.deepEqual(plain(hordeOpeningIssues(w, enemies)), []));
    }
  }
});

test("opening safety uses actual periodic super replacement, wave number, per-door dependencies and super dish count", () => {
  const first = wave({ enemyGuids: Array(6).fill("unbread_c"), spawnTimes: [20, 0, 10, 1, 5, 2] });
  const second = copyHordeWave(first, "second");
  const p = { ...plain(player), waves: [first, second] };
  assert.deepEqual(plain(hordeOpeningIssues(first, enemies, p, settings)), [0, 1], "first wave does not hit periodic super rules");
  assert.deepEqual(plain(hordeOpeningIssues(second, enemies, p, settings)), [4, 5],
    "indices 1 and 3 cannot open because they depend on the first super of their own door");
  assert.deepEqual(plain(hordeOpeningIssues(second, enemies, p, { ...settings, recipeCount: 2 })), [0, 2, 4, 5]);
  assert.deepEqual(plain(hordeOpeningIssues(second, enemies, p, null)), [0, 1], "disabled settings use original enemies");
  second.superEnemyCount = -1;
  assert.deepEqual(plain(hordeOpeningIssues(second, enemies, p, settings)), [0, 1]);
  second.superEnemyCount = 1;
  assert.deepEqual(plain(hordeOpeningIssues(second, enemies, p, settings)), [], "overrides replace the two opening candidates");
  assert.deepEqual(plain(hordeOpeningIssues(second, enemies, p, { ...settings, recipeCount: 2 })), [0, 1]);
});

test("queue validation rejects wrong doors, duplicate paths, count/time bounds and wave overrides", () => {
  for (const queues of [[], [queue("Doors/A"), queue("Doors/A")], [queue("Doors/Missing")],
    [queue("Doors/A", { superCount: 1 })], [queue("Doors/Super", { normalCount: 257 })],
    [queue("Doors/A", { normalCount: -1 })], [queue("Doors/A", { level2Count: 0.5 })],
    [queue("Doors/A", { startTimeSeconds: NaN })], [queue("Doors/A", { intervalSeconds: Infinity })],
    [queue("Doors/A", { normalCount: 256, level2Count: 1 })],
    [queue("Doors/A", { startTimeSeconds: 86400 })], [queue("Doors/A", { normalCount: 0, level2Count: 0 })]]) {
    assert.throws(() => compileHordeDoorQueues(wave({ doorQueues: queues }), queueEnemies, queueDoors));
  }
  assert.throws(() => compileHordeDoorQueues(wave({ doorQueues: [queue("Doors/A")], superEnemyCount: -1 }), queueEnemies, queueDoors), /必须为 0/);
  assert.throws(() => compileHordeDoorQueues(wave({ doorQueues: [queue("Doors/A")] }), {}, queueDoors), /GUID/);
  assert.throws(() => compileHordeDoorQueues(wave({ doorQueues: [queue("Doors/Super", { superCount: 1 })] }), queueEnemies, null), /真实超级门/);
  const w = wave({ doorQueues: [queue("Doors/A", { normalCount: 255, level2Count: 1, startTimeSeconds: 0, intervalSeconds: 0 })] });
  assert.equal(compileHordeDoorQueues(w, queueEnemies, queueDoors).totalCount, 256);
});

test("queue signature/readback treats absent/null/empty equally, sorts doors and preserves every queue field", () => {
  for (const absent of [undefined, null, []]) {
    assert.equal(hordeWaveSignature(wave({ doorQueues: absent })), hordeWaveSignature(wave()));
    assert(sameModeReadback(absent, [], "doorQueues"));
  }
  const w = wave({ doorQueues: [queue("Doors/Super"), queue("Doors/A")] });
  const reversed = { ...w, doorQueues: [...w.doorQueues].reverse() };
  assert.equal(hordeWaveSignature(w), hordeWaveSignature(reversed));
  assert(sameModeReadback(w, reversed));
  const copy = copyHordeWave(w, "new-id");
  assert.notEqual(copy.doorQueues, w.doorQueues); assert.notEqual(copy.doorQueues[0], w.doorQueues[0]);
  for (const key of ["normalCount", "level2Count", "superCount", "intervalSeconds", "startTimeSeconds"]) {
    const changed = plain(w); changed.doorQueues[0][key]++;
    assert.notEqual(hordeWaveSignature(w), hordeWaveSignature(changed)); assert(!sameModeReadback(w, changed));
  }
  const c = config(); c.hordeConfigs[0].waves = [wave({ doorQueues: [queue("Doors/A")] })];
  c.hordeConfigs[0].superDoorRules = [rule("Doors/A", { firstWave: 1, everyNWaves: 1, count: 256 })];
  assert.doesNotThrow(() => validateHordeSuper(c, ["Doors/A"]), "periodic replacement shortage cannot affect explicit queues");
});

test("smart timing stays explicit across wave signatures, deep copies and legacy readback", () => {
  const legacy = wave({ doorQueues: [queue("Doors/A")] });
  const smart = { ...legacy, spawnAfterIntro: true };
  assert.notEqual(hordeWaveSignature(legacy), hordeWaveSignature(smart));
  assert.equal(hordeWaveSignature(legacy), hordeWaveSignature({ ...legacy, spawnAfterIntro: false }));
  const copy = copyHordeWave(smart, "smart_copy");
  assert.equal(copy.spawnAfterIntro, true);
  copy.doorQueues[0].startTimeSeconds++;
  assert.notEqual(copy.doorQueues[0].startTimeSeconds, smart.doorQueues[0].startTimeSeconds);
  assert(sameModeReadback(undefined, false, "spawnAfterIntro"));
  assert(!sameModeReadback(false, true, "spawnAfterIntro"));
  assert(sameModeReadback(undefined, null, "hordeSmartConfig"));
});

test("smart authoring settings participate in complete readback and cannot be silently dropped", () => {
  const profile = { version: 1, waveCount: 3, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5,
    players: [70, 80, 90, 100].map(difficulty => ({ difficulty, waves: [] })) };
  const c = { ...config(), hordeSmartConfig: profile };
  assert(sameModeReadback(plain(c), c));
  assert(!sameModeReadback({ ...plain(c), hordeSmartConfig: null }, c));
  const altered = plain(c); altered.hordeSmartConfig.players[1].difficulty++;
  assert(!sameModeReadback(altered, c));
});

test("animation-relative scheduling cannot be claimed by native random events", () => {
  const c = config(); c.hordeConfigs[0].waves[0].spawnAfterIntro = true;
  assert.throws(() => validateHordeSuper(c, null), /动画后计时仅支持逐门队列/);
  c.hordeConfigs[0].waves[0].doorQueues = [queue("Doors/A")];
  assert.doesNotThrow(() => validateHordeSuper(c, null));
});


test("Unity default-only smart shells are absent while partial/future authoring stays visible", () => {
  const shell = { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5 };
  for (const value of [{}, shell, { ...shell, players: null }, { ...shell, players: [] }]) {
    const before = JSON.stringify(value);
    assert.equal(inspectHordeSmartProfile(value).kind, "empty");
    assert(sameModeReadback(value, null, "hordeSmartConfig"));
    assert(sameModeReadback(undefined, value, "hordeSmartConfig"));
    assert.equal(JSON.stringify(value), before, "shape inspection never mutates original metadata");
  }
  for (const value of [{ version: 1 }, { players: [] },
    { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, players: null },
    { ...shell, waveCount: 6, players: [] }, { ...shell, firstSpawnDelaySeconds: 7, players: null },
    { ...shell, players: [{ difficulty: 37, waves: [] }] }, { ...shell, players: [], custom: true }]) {
    assert.equal(inspectHordeSmartProfile(value).kind, "invalid");
    assert(!sameModeReadback(value, null, "hordeSmartConfig"), "must not mask loss of partly authored parameters");
  }
  assert.equal(inspectHordeSmartProfile({ ...shell, version: 2, players: [] }).kind, "future");
  assert(!sameModeReadback({ ...shell, version: 2 }, null, "hordeSmartConfig"));
  const full = { ...shell, players: [70, 80, 90, 100].map(difficulty => ({ difficulty, waves: [] })) };
  assert.equal(inspectHordeSmartProfile(full).kind, "valid");
  assert(!sameModeReadback({ ...shell, players: [] }, full, "hordeSmartConfig"));
});
