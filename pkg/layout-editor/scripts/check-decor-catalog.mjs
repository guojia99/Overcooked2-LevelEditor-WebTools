// Offline, read-only regression: node layout-editor/scripts/check-decor-catalog.mjs
import assert from "node:assert/strict";
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import vm from "node:vm";

const scripts = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(scripts, "../..");
const chinese = /[\u3400-\u9fff]/u;
const ladderGuid = "1fe82e104ba55edb8e17b70d3edca6b9";
const snapshots = new Map();
const readText = file => {
  const text = readFileSync(file, "utf8");
  snapshots.set(file, text);
  return text;
};
const readJson = file => JSON.parse(readText(file).replace(/^\uFEFF/, ""));
const round3 = value => Math.round(value * 1000) / 1000;
const near = (actual, expected, label) => {
  assert(Number.isFinite(actual) && Math.abs(actual - expected) < 1e-6,
    `${label}: expected ${expected}, got ${actual}`);
};

// Fixed expectations for the 72 repaired entries (two moss IDs each have two GUIDs).
const repaired = `appleidle|苹果怪（待机）
breadidle|面包怪（待机）
chilliidle|辣椒怪（待机）
close water edge_abb2a10f|近侧水面边缘
Combined Floor Black Tile_68d9c5b4|黑色地砖组合
Combined Floor Blue Tile_53f0af90|蓝色地砖组合
Combined Floor White Tile_7152053a|白色地砖组合
countertop_03_standard_medieval_corner|中世纪标准台面 03（转角）
dlc09_workstation_01_sink_circus|DLC09 马戏团水槽台 01
dlc09_workstation_mixer_04|DLC09 搅拌台 04
dlc09_workstation_mixer_camping|DLC09 露营搅拌台
dlc09_workstation_mixer_circus|DLC09 马戏团搅拌台
far water edge_99bbe28d|远侧水面边缘
fence_pillar_01_3872901c|围栏立柱 01
floor_carpet_purple_h3_01_c4982f3b|紫色地毯 H3 01
floor_carpet_purple_h3_02_0feb732d|紫色地毯 H3 02
m_city_grass_01_64c37d34|城市草地 01
m_city_wall_right_angle_top_570c28e6|城市墙体右转角顶部
m_city_wall_window_02_inside1_6415b02a|城市墙窗 02（内侧1）
m_dlc07_water_01_c1c8bdb8|DLC07 水面 01
m_dlc07_water_02_9b992f91|DLC07 水面 02
m_dlc07_wood_ladde_large_01|DLC07 大型木梯 01
m_dlc09_icefloor_1_5|DLC09 冰面地板 1-5
m_dlc09_snowfloor_1_5|DLC09 雪地地板 1-5
m_dlc2_floorpiece_2_2|DLC02 地板块 2-2
m_dlc3_icefloor_1_4|DLC03 冰面地板 1-4
m_dlc3_icefloor_ripples_1_4|DLC03 冰面涟漪 1-4
m_dlc3_level_02_icefloor|DLC03 第02关冰面地板
m_dlc3_level_02_icefloor_03|DLC03 第02关冰面地板 03
m_dlc3_level_02_snowfloor|DLC03 第02关雪地地板
m_dlc3_level_02_snowfloor_02|DLC03 第02关雪地地板 02
m_dlc3_level_05_icefloor_01|DLC03 第05关冰面地板 01
m_dlc3_level_05_snowfloor_01|DLC03 第05关雪地地板 01
m_dlc4_lvl7_crazyfloor_01|DLC04 第7关异形地板 01
m_dlc4_lvl7_squarefloor_01|DLC04 第7关方形地板 01
m_dlc4_mossfloor_02|DLC04 苔藓地面 02|2
m_dlc4_mossfloor_03|DLC04 苔藓地面 03|2
m_dlc5_forestfloor_01|DLC05 森林地面 01
m_sp_wall_straight_panel_01_ae1a9b76|太空直墙面板 01
mi_cliff_corner_out_01_outside_NewName_02_e6486da4|矿洞·悬崖外转角 01 外侧（变体02）
mi_cliff_corner_out_01_outside_NewName_03_3fc21f6a|矿洞·悬崖外转角 01 外侧（变体03）
mi_cliff_edge_01_outside renamed1_d34935a8|矿洞·悬崖边缘 01 外侧（重命名1）
mi_cliff_edge_01_outside_NewName_04_68d32493|矿洞·悬崖边缘 01 外侧（变体04）
mi_cliff_edge_01_outside_NewName_05_c49da36c|矿洞·悬崖边缘 01 外侧（变体05）
mi_cliff_edge_01_outsiderenamed2_142d3421|矿洞·悬崖边缘 01 外侧（重命名2）
mi_cliff_edge_02_outside_81_39cf2756|矿洞·悬崖边缘 02 外侧 81
mi_cliff_edge_02_outside_NewName_01_4caeaef1|矿洞·悬崖边缘 02 外侧（变体01）
mi_cliff_edge_02_outside_renamed_68c51025|矿洞·悬崖边缘 02 外侧（重命名）
mi_stone_wall_02_13x8_c2d6dffe|矿洞·石墙 02（13×8）
p_dlc07_battlements_stone_block_01_c 1|DLC07 城垛石块 01 C 1
p_dlc07_battlements_stone_block_01_d 1|DLC07 城垛石块 01 D 1
p_dlc07_battlements_stone_block_02_b 1|DLC07 城垛石块 02 B 1
p_dlc07_battlements_stone_block_02_c 1|DLC07 城垛石块 02 C 1
p_dlc07_battlements_stone_block_03_b 1|DLC07 城垛石块 03 B 1
p_dlc07_battlements_stone_block_04_b 1|DLC07 城垛石块 04 B 1
p_dlc07_battlements_stone_block_05_c 1|DLC07 城垛石块 05 C 1
p_dlc07_battlements_stone_block_06_b 1|DLC07 城垛石块 06 B 1
p_dlc07_battlements_stone_block_06_d 1|DLC07 城垛石块 06 D 1
p_dlc07_battlements_stone_block_07_b 1|DLC07 城垛石块 07 B 1
p_dlc07_battlements_stone_block_07_c 1|DLC07 城垛石块 07 C 1
p_dlc07_battlements_stone_block_07_d 1|DLC07 城垛石块 07 D 1
p_dlc07_battlements_stone_half_block_01_b 1|DLC07 城垛半石块 01 B 1
p_dlc07_battlements_stone_half_block_01_d 1|DLC07 城垛半石块 01 D 1
p_dlc07_battlements_stone_half_block_02_b 1|DLC07 城垛半石块 02 B 1
p_dlc07_battlements_stone_half_block_02_c 1|DLC07 城垛半石块 02 C 1
street_bench_1d763d55|街边长椅
unbread_c|未眠面包 C
wall1m|墙体（1米）
water edge_d46ada10|水面边缘
Water_Bottom_614504b7|水底`.split("\n").map(line => {
  const [id, zh, count = "1"] = line.split("|");
  return { id, zh, count: Number(count) };
});
assert.equal(repaired.reduce((sum, row) => sum + row.count, 0), 72);

for (const name of ["names-dictionary.json", "commonw6-names.json"]) {
  const dictionary = readJson(path.join(scripts, "data", name));
  assert(Array.isArray(dictionary.names) && dictionary.names.length, `${name}: missing names`);
  const ids = new Set();
  for (const entry of dictionary.names) {
    assert(typeof entry.id === "string" && entry.id.trim(), `${name}: invalid ID`);
    // Asset IDs are case-sensitive (the existing Water/water pair is intentional).
    const key = entry.id;
    assert(!ids.has(key), `${name}: duplicate ID ${entry.id}`);
    ids.add(key);
  }
  console.log(`PASS ${name}: ${ids.size} unique IDs`);
}

const catalogs = ["public", "dist"].map(mirror => {
  const dir = path.join(repo, "layout-editor/web", mirror);
  const index = readJson(path.join(dir, "catalog.json"));
  assert.equal(index.itemCount, 3708, `${mirror}: catalog itemCount`);
  assert(!Object.hasOwn(index, "items"), `${mirror}: expected chunked catalog`);
  assert(Array.isArray(index.itemChunks) && index.itemChunks.length, `${mirror}: missing chunks`);
  assert.equal(new Set(index.itemChunks).size, index.itemChunks.length, `${mirror}: repeated chunks`);
  const chunks = index.itemChunks.map((name, i) => {
    assert.equal(name, `catalog/items.${i}.json`, `${mirror}: chunk path/order`);
    const chunk = readJson(path.join(dir, name));
    assert.equal(chunk.index, i, `${mirror}/${name}: index`);
    assert.equal(chunk.schemaVersion, index.schemaVersion, `${mirror}/${name}: schemaVersion`);
    assert(Array.isArray(chunk.items), `${mirror}/${name}: missing items`);
    assert.equal(chunk.itemCount, chunk.items.length, `${mirror}/${name}: itemCount`);
    assert.equal(chunk.items.length, Math.min(200, 3708 - 200 * i), `${mirror}/${name}: chunk size`);
    return chunk;
  });
  assert.deepEqual(readdirSync(path.join(dir, "catalog")).filter(n => /^items\.\d+\.json$/.test(n)).sort(),
    index.itemChunks.map(n => path.basename(n)).sort(), `${mirror}: unindexed chunks`);
  const items = chunks.flatMap(chunk => chunk.items);
  assert.equal(items.length, index.itemCount, `${mirror}: total items`);
  const guids = new Set();
  const assets = new Set();
  const synthetic = { AirWall: "0d0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a", AirSlope: "ad9efda5019002d0edbfb92d10e6a306" };
  for (const item of items) {
    assert(!guids.has(item.guid), `${mirror}: duplicate GUID ${item.guid}`);
    guids.add(item.guid);
    if (Object.hasOwn(synthetic, item.id)) {
      assert.equal(item.guid, synthetic[item.id], `${mirror}: synthetic GUID`);
      assert.equal(item.assetPath, "", `${mirror}: synthetic assetPath`);
    } else {
      assert.match(item.guid, /^[0-9a-f]{32}$/, `${mirror}: invalid GUID ${item.id}`);
      assert(typeof item.assetPath === "string" && item.assetPath.startsWith("Assets/")
        && !item.assetPath.includes("\\") && !item.assetPath.split("/").includes(".."),
      `${mirror}: invalid assetPath ${item.id}`);
      assert(!assets.has(item.assetPath), `${mirror}: duplicate assetPath ${item.assetPath}`);
      assets.add(item.assetPath);
      assert.equal(path.posix.basename(item.assetPath, ".prefab"), item.id, `${mirror}: ID/assetPath`);
    }
    assert(chinese.test(item.nameZh || ""), `${mirror}: missing Chinese ${item.id}`);
  }
  for (const { id, zh, count } of repaired) {
    const matches = items.filter(item => item.id === id);
    assert.equal(matches.length, count, `${mirror}: repaired entry count ${id}`);
    for (const item of matches) assert.equal(item.nameZh, zh, `${mirror}: repaired name ${id}`);
  }
  console.log(`PASS ${mirror}: ${chunks.length} chunks, ${items.length} Chinese names, 72 repaired entries`);
  return { index, chunks, items };
});
assert.deepEqual(catalogs[0].index, catalogs[1].index, "public/dist catalog index differs");
assert.deepEqual(catalogs[0].chunks, catalogs[1].chunks, "public/dist chunks differ (including GUID/assetPath/nameZh)");
console.log("PASS public/dist: identical catalog structure and contents");

// Load the actual production functions and main dispatch, without importing/running a build.
// The VM only receives read capabilities; any attempted filesystem write throws.
const buildFile = path.join(scripts, "build-catalog.mjs");
const source = readText(buildFile);
assert.match(source, /\nmain\(\);\s*$/, "Expected terminal build-catalog main() call");
const logs = [];
const production = vm.createContext({
  fs: Object.freeze({ readFileSync: (file, encoding) => {
    assert.equal(encoding, "utf8", "Production VM must read text only");
    return readText(file);
  }, existsSync }),
  path, fileURLToPath,
  process: Object.freeze({ argv: Object.freeze(["node", buildFile, "--names-only", "--dry-run"]) }),
  console: Object.freeze({ log: (...args) => logs.push(args.join(" ")),
    warn: (...args) => { throw new Error(args.join(" ")); } }),
});
const executable = source.replace(/^import .+;\r?\n/gm, "")
  .replaceAll("import.meta.url", JSON.stringify(new URL("./build-catalog.mjs", import.meta.url).href))
  .replace(/\nmain\(\);\s*$/, "\nglobalThis.api = { lookupName, loadDictionary, parseManualTable, main };\n");
vm.runInContext(executable, production, { filename: buildFile, timeout: 10000 });
const { lookupName, loadDictionary, parseManualTable } = production.api;
const dictionary = loadDictionary();
const manualPath = path.join(repo, "使用手册.md");
const manual = parseManualTable(existsSync(manualPath) ? readText(manualPath) : "");
for (const { id, zh } of repaired) {
  assert.equal(lookupName(dictionary, manual, id).nameZh, zh, `Production lookupName: ${id}`);
}
const aliases = repaired.filter(row => /^p_dlc07_battlements_/.test(row.id) && /\s/.test(row.id));
assert.equal(aliases.length, 16);
for (const { id, zh } of aliases) {
  const alias = id.replace(/\s+/g, "_");
  assert(!dictionary.has(id), `Alias fixture unexpectedly has an exact dictionary key: ${id}`);
  assert.equal(dictionary.get(alias)?.zh, zh, `Missing dictionary alias: ${alias}`);
  assert.equal(lookupName(dictionary, new Map(), id).nameZh, zh, `Production whitespace alias: ${id}`);
  assert.equal(lookupName(dictionary, new Map(), id.replace(/ /g, "\t  ")).nameZh, zh,
    `Production repeated whitespace alias: ${id}`);
  const exact = new Map(dictionary);
  exact.set(id, { zh: "精确名称优先" });
  assert.equal(lookupName(exact, manual, id).nameZh, "精确名称优先", `Exact key must beat alias: ${id}`);
}
const w6Rows = readJson(path.join(scripts, "data/commonw6-names.json")).names;
for (const { id, zh } of w6Rows) {
  for (const suffix of ["_a1b2c3d4", "_a1b2c3d4_1234abcd"]) {
    const hashed = id + suffix;
    assert.equal(lookupName(new Map(), new Map(), hashed).nameZh, zh, `Production commonW6 hash: ${hashed}`);
    assert.match(lookupName(new Map([[id, { zh: "主表优先" }]]), new Map(), hashed).nameZh,
      /^主表优先(?: ·\d+)?$/, `Main dictionary must beat commonW6: ${hashed}`);
    assert.equal(lookupName(new Map([[hashed, { zh: "完整名称优先" }], [id, { zh: "基础名称" }]]),
      new Map(), hashed).nameZh, "完整名称优先", `Exact hashed key must win: ${hashed}`);
  }
}
console.log(`PASS production lookupName: 72 repairs, 16 whitespace aliases, exact priority, ${w6Rows.length} commonW6 bases with 1/2 hashes`);
vm.runInContext("api.main()", production, { timeout: 10000 });
assert.deepEqual(logs, [
  "Names only (public): 0 untranslated names repaired",
  "Names only (dist): 0 untranslated names repaired",
  "Names only: 0 files would change; no files written",
], "Production --names-only --dry-run must report zero changes");
for (const line of logs) console.log(`PASS ${line}`);

const ladder = catalogs[0].items.find(item => item.guid === ladderGuid);
assert(ladder, "Missing ladder GUID");
assert.equal(ladder.id, "m_dlc07_wood_ladde_large_01");
assert.equal(ladder.nameZh, "DLC07 大型木梯 01");
assert.equal(ladder.height, 7.798);
assert.equal(ladder.baseY, -3.899);
const bounds = readJson(path.join(scripts, "data/measured-bounds.json"));
const measured = bounds.items.filter(item => item.guid === ladderGuid);
assert.equal(measured.length, 1, "Expected one measured-bounds entry for ladder GUID");
assert.equal(measured[0].id, ladder.id);
near(measured[0].sizeY, 7.797716, "Measured ladder height");
near(measured[0].minY, -3.898858, "Measured ladder minY");
assert.equal(round3(measured[0].sizeY), ladder.height);
assert.equal(round3(measured[0].minY), ladder.baseY);
console.log("PASS ladder: Chinese name, GUID-keyed measured bounds, height=7.798/baseY=-3.899");

const decor = path.join(repo, "exports/decor");
if (!existsSync(decor)) {
  console.log("SKIP preview/OBJ checks: exports/decor is absent (offline catalogs and measured bounds checked)");
} else {
  const manifest = readJson(path.join(decor, "manifest.json"));
  const entry = manifest.files?.[ladderGuid];
  assert(entry, "Decor manifest is missing ladder GUID");
  const checkFile = relative => {
    assert(typeof relative === "string" && relative.length && !path.isAbsolute(relative), "Invalid preview file path");
    const file = path.resolve(decor, relative);
    assert(file.startsWith(decor + path.sep), `Preview path escapes exports/decor: ${relative}`);
    assert(statSync(file).isFile() && statSync(file).size > 0, `Missing/empty preview file: ${relative}`);
    return file;
  };
  const files = [entry.front, entry.back, entry.detail?.front, entry.detail?.back, entry.model?.obj, entry.model?.mtl];
  files.forEach(checkFile);
  assert.equal(entry.model.obj, `models/${ladderGuid}/model.obj`);
  const objFile = checkFile(entry.model.obj);
  const obj = readText(objFile);
  let minY = Infinity, maxY = -Infinity, vertices = 0;
  for (const line of obj.split(/\r?\n/)) {
    if (!/^v\s/.test(line)) continue;
    const vertex = line.trim().split(/\s+/).slice(1).map(Number);
    assert(vertex.length === 3 && vertex.every(Number.isFinite), "Invalid ladder OBJ vertex");
    minY = Math.min(minY, vertex[1]);
    maxY = Math.max(maxY, vertex[1]);
    vertices++;
  }
  assert(vertices > 0, "Ladder OBJ contains no vertices");
  near(maxY - minY, 7.797716, "OBJ ladder height");
  near(minY, -3.898858, "OBJ ladder minY");
  near(maxY - minY, measured[0].sizeY, "OBJ/measured height");
  near(minY, measured[0].minY, "OBJ/measured minY");
  assert.equal(round3(maxY - minY), ladder.height, "OBJ/catalog rounded height");
  assert.equal(round3(minY), ladder.baseY, "OBJ/catalog rounded baseY");
  // Also verify the OBJ material and its texture dependencies, without loading a renderer.
  let materials = 0, textures = 0;
  for (const match of obj.matchAll(/^mtllib\s+(.+)\r?$/gm)) {
    const mtlFile = checkFile(path.relative(decor, path.resolve(path.dirname(objFile), match[1].trim())));
    assert.equal(mtlFile, checkFile(entry.model.mtl), "OBJ/manifest material differs");
    materials++;
    for (const texture of readText(mtlFile).matchAll(/^map_Kd\s+(.+)\r?$/gm)) {
      checkFile(path.relative(decor, path.resolve(path.dirname(mtlFile), texture[1].trim())));
      textures++;
    }
  }
  assert(materials > 0 && textures > 0, "Expected ladder OBJ material and texture references");
  console.log(`PASS previews: front/back/detail/model files and ${textures} textures; ${vertices} OBJ vertices, height=${maxY - minY}, minY=${minY}`);
}

for (const [file, before] of snapshots) {
  assert.equal(readFileSync(file, "utf8"), before, `Input changed during read-only check: ${path.relative(repo, file)}`);
}
console.log(`PASS decor catalog regression: ${snapshots.size} inputs unchanged; no writes, builds, or network requests`);
