// Run with: node --test layout-editor/web/tests/horde-gate-coords.test.mjs
// Execute production functions; only browser/UI services and catalog data are fixtures.
import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "../node_modules/typescript/lib/typescript.js";
import { Euler, Vector3 } from "../node_modules/three/build/three.module.js";

const GATE_PATH = "Assets/common04/game_environment/horde/prefabs/gate.prefab";
const GATE_GUID = "9082ea11251999449830958b76c907cd";
const SERVICE_PATH = "Assets/common04/game_environment/horde/prefabs/Service_Window.prefab";
const SERVICE_GUID = "23525467a89357149ac283bdbeb11d1e";
const STORAGE_KEY = "layout-editor:cross-clipboard";
const clone = value => JSON.parse(JSON.stringify(value));
const read = file => fs.readFileSync(new URL(`../src/${file}`, import.meta.url), "utf8");
const EPS = 1e-9;

function near(actual, expected, message) {
  assert(Number.isFinite(actual), `${message}: expected a finite number, got ${actual}`);
  assert(Math.abs(actual - expected) < EPS, `${message}: expected ${expected}, got ${actual}`);
}

function xz(actual, expected, message) {
  near(actual.x, expected.x, `${message} X`);
  near(actual.z, expected.z, `${message} Z`);
}

// Unity Quaternion.Euler applies Z, then X, then Y. THREE's YXZ matrix
// provides an independent oracle for the projection of the native +0.6m X pivot.
function expectedOffset(item) {
  const radians = degrees => degrees * Math.PI / 180;
  const vector = new Vector3(0.6 * (item.localScale?.x ?? 1), 0, 0).applyEuler(new Euler(
    radians(item.localRotationX ?? 0), radians(item.localRotationY ?? 0), radians(item.localRotationZ ?? 0), "YXZ",
  ));
  return { x: vector.x, z: vector.z };
}

function functions(file, selected) {
  const source = ts.createSourceFile(file, read(file), ts.ScriptTarget.Latest, true);
  const declarations = source.statements.filter(node => ts.isFunctionDeclaration(node)
    && (!selected || selected.includes(node.name?.text)));
  if (selected) for (const name of selected) {
    assert(declarations.some(node => node.name?.text === name), `Missing production function ${file}:${name}`);
  }
  return declarations.map(node => node.getText(source)).join("\n");
}

function harness() {
  const gate = { id: "gate", guid: GATE_GUID, assetPath: GATE_PATH, category: "horde", layoutTier: "core",
    footprint: { cellsX: 2, cellsZ: 1 }, defaultParent: "Design/Counters", customStubKind: "Lockable" };
  const service = { ...gate, id: "Service_Window", guid: SERVICE_GUID, assetPath: SERVICE_PATH, customStubKind: "ServingStation" };
  const decor = { ...gate, id: "gate", guid: "decor-gate", assetPath: "Assets/commonW2/prefabs/art/gate.prefab",
    category: "art", layoutTier: "decor", customStubKind: "" };
  const catalog = [gate, service, decor];
  const S = { catalogByGuid: new Map(catalog.map(item => [item.guid, item])), catalogById: new Map(),
    items: [], floors: [], selectedKeys: new Set(), selectedFloorKeys: new Set(),
    clipboard: [], floorItemClipboard: [], floorClipboard: [], currentLayer: "items",
    switchLinks: [], coaxialLinks: [], buttonEvents: [], scenePath: "fixture/scene",
    batchRotateMode: "group", freeSnapStep: 0.01, snapEnabled: false, dirty: false };
  const storage = new Map();
  const storageWrites = [];
  const noop = () => {};
  const context = vm.createContext({ exports: {}, S, CELL: 1.2, HALF_CELL: 0.6, MAGNET_THRESHOLD: 0.1,
    PX_PER_UNIT: 48, FOOTPRINT_BY_ID: { gate: gate.footprint, Service_Window: service.footprint },
    CENTER_PIVOT_PREFAB_IDS: new Set(), SW_CORNER_PIVOT_PREFAB_IDS: new Set(), LARGE_POT_PREFAB_IDS: new Set(),
    catalogItemForGuidOrPath: (guid, path) => catalog.find(item => item.assetPath === path) ?? S.catalogByGuid.get(guid),
    catalogItemById: id => catalog.find(item => item.id === id),
    itemLayerOf: cat => cat?.layoutTier === "decor" ? "decor" : "items",
    itemLayerOfIt: item => catalog.find(cat => cat.assetPath === item.prefabAssetPath)?.layoutTier === "decor" ? "decor" : "items",
    isFloorLikeLayer: layer => layer === "floor" || layer === "background",
    isStandingWaterQuadCat: () => false, isResizableBackgroundItem: () => false,
    isBackgroundPlaneCat: () => false, partLevelActive: () => S.partEnabled === true,
    partIdOf: item => item.partId ?? "base",
    isPlayerItem: () => false, floorHeightFilterActive: () => false, floorHeightAt: () => 0,
    stripMisplacedSpeedControl: noop, stripUnconfiguredSpeedControl: noop,
    trySnapUtensilToHost: noop, stampNewItemPart: noop, warnItemVoid: noop,
    pushHistory: noop, markDirty: noop, setSelection: noop, draw: noop, setStatus: noop,
    selectionKeys: () => [...S.selectedKeys], STUB_KIND_BY_PREFAB_ID: {},
    STORAGE_KEY,
    localStorage: { getItem: key => storage.get(key) ?? null,
      setItem: (key, value) => { storageWrites.push({ key, value }); storage.set(key, value); } },
  });
  const run = (source, file) => vm.runInContext(ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  }).outputText, context, { filename: file });
  run(read("snap.ts"), "snap.ts");
  run(read("editor/hordeStub.ts"), "hordeStub.ts");
  run(functions("editor/coords.ts"), "coords.ts");
  assert.equal(typeof context.exports.hordeGateVisualOffsetWorld, "function", "The native gate must expose its production pivot correction");
  run(functions("editor/items.ts", ["migrateIngredientDecorToWrapper", "migrateDecorCommon03ToCommonW1",
    "enrichItem", "snapItemWorld", "syncLocalFromWorld", "rotateItemByDelta", "moveBlockedAt", "addFromCatalog"]), "items.ts");
  run(functions("editor/serialize.ts", ["serializeItemForDoc"]), "serialize.ts");
  run(functions("editor/selectionTransform.ts", ["batchTransformTargets", "rotateXZAround", "groupCenterXZ",
    "setItemWorldXZ", "rotateItemInGroup", "batchRotateSelected"]), "selectionTransform.ts");
  run(functions("editor/crossTabClipboard.ts", ["collectInstanceIds", "filterSwitchLinks", "filterCoaxialLinks",
    "filterButtonEvents", "itemsForCrossTabExport", "buildCrossTabPayload", "allPayloadItems", "readCrossTabPayload"]), "crossTabClipboard.ts");
  return { ...context.exports, S, gate, service, decor, storage, storageWrites,
    itemsForCrossTabExport: context.itemsForCrossTabExport, buildCrossTabPayload: context.buildCrossTabPayload };
}

function raw(overrides = {}) {
  return { instanceId: "u:gate", hierarchyPath: "Design/Counters/gate", displayName: "gate",
    prefabAssetPath: GATE_PATH, prefabGuid: GATE_GUID, parentPath: "Design/Counters", stubKind: "Lockable",
    footprint: { cellsX: 2, cellsZ: 1 }, localPosition: { x: 1.8, y: 0, z: -2.4 },
    worldPosition: { x: 7.8, y: 0, z: -6 }, localRotationY: 0,
    lockable: { unlockCost: 321 }, ...overrides };
}

test("native gate pivot is a rotated half cell, including arbitrary angles, tilt, and X scale", () => {
  const h = harness();
  for (const [rotation, expected] of [[0, { x: 0.6, z: 0 }], [90, { x: 0, z: -0.6 }],
    [180, { x: -0.6, z: 0 }], [270, { x: 0, z: 0.6 }]]) {
    xz(h.hordeGateVisualOffsetWorld(raw({ localRotationY: rotation })), expected, `${rotation} degrees`);
  }
  for (const item of [raw({ localRotationY: 37 }), raw({ localRotationY: -53 }),
    raw({ localRotationY: 23, localScale: { x: 2.5, y: 7, z: 0.25 } }),
    raw({ localRotationX: 31, localRotationY: 47, localRotationZ: -19, localScale: { x: 1.7, y: 3, z: 4 } })]) {
    xz(h.hordeGateVisualOffsetWorld(item), expectedOffset(item), "Unity Z-X-Y projection");
  }
});

test("real enrich and serialization preserve native roots for 20 JSON round trips and parent offsets", () => {
  const h = harness();
  for (const localRotationY of [0, 90, 180, 270, 37]) {
    const original = raw({ localRotationY, localRotationX: 17, localRotationZ: -11,
      localScale: { x: 2.3, y: 4, z: 0.8 } });
    let documentItem = clone(original);
    for (let i = 0; i < 20; i++) {
      const enriched = h.enrichItem(clone(documentItem), `round-${i}`);
      const offset = expectedOffset(original);
      xz({ x: enriched._wx, z: enriched._wz }, { x: original.worldPosition.x + offset.x,
        z: original.worldPosition.z + offset.z }, "imported visual center");
      near(enriched._parentWx, 6, "parent X remains native");
      near(enriched._parentWz, -3.6, "parent Z remains native");
      documentItem = clone(h.serializeItemForDoc(enriched));
      xz(documentItem.localPosition, original.localPosition, "native local root round trip");
      xz(documentItem.worldPosition, original.worldPosition, "native world root round trip");
      assert.deepEqual(documentItem.localScale, original.localScale);
      assert.equal(documentItem.lockable.unlockCost, 321);
    }
  }
});

test("native identity is path first; same-named decoration and service windows keep their root", () => {
  const h = harness();
  for (const identity of [{ prefabAssetPath: h.decor.assetPath, prefabGuid: GATE_GUID },
    { prefabAssetPath: SERVICE_PATH, prefabGuid: SERVICE_GUID },
    { prefabAssetPath: "Assets/common01/prefabs/counters/ServingStation.prefab", prefabGuid: GATE_GUID }]) {
    const original = raw(identity);
    const enriched = h.enrichItem(clone(original), "other");
    xz({ x: enriched._wx, z: enriched._wz }, original.worldPosition, "unrelated root stays exact");
    xz(h.editorItemUnityWorldXZ(enriched), original.worldPosition, "unrelated writeback stays exact");
  }
  for (const identity of [{ prefabAssetPath: "", prefabGuid: GATE_GUID },
    { prefabAssetPath: GATE_PATH, prefabGuid: "stale-guid" }]) {
    const enriched = h.enrichItem(raw(identity), "native-repair");
    near(enriched._wx, 8.4, "native identity receives half-cell pivot correction");
    assert.equal(enriched.prefabGuid, GATE_GUID);
    assert.equal(enriched.prefabAssetPath, GATE_PATH);
  }
});

test("local-only imports and parked part slots apply the pivot once in design space", () => {
  const h = harness();
  const localOnly = raw();
  delete localOnly.worldPosition;
  const localItem = h.enrichItem(localOnly, "local-only");
  xz(h.itemVisualCenterXZ(localItem), { x: 2.4, z: -2.4 }, "local-only center");
  xz(h.serializeItemForDoc(localItem).localPosition, { x: 1.8, z: -2.4 }, "local-only native root");

  h.S.partEnabled = true;
  const parked = raw({ partId: "p2", worldPosition: { x: 1007.8, y: -30, z: 994 } });
  const partItem = h.enrichItem(parked, "part-slot");
  xz(h.itemVisualCenterXZ(partItem), { x: 2.4, z: -2.4 }, "part center excludes parking transform");
  near(partItem._parentWx, 0, "part parent X");
  near(partItem._parentWz, 0, "part parent Z");
  const serialized = h.serializeItemForDoc(partItem);
  xz(serialized.localPosition, parked.localPosition, "part native design root");
  assert.equal(serialized.partId, "p2");
  assert.equal(serialized.parentPath, "Design/PartSlots/p2/Counters");
});

test("real catalog placement puts the gate center under the pointer and writes the offset root", () => {
  const h = harness();
  const item = h.addFromCatalog(h.gate, 3.6, -1.2, false, true);
  assert(item);
  xz(h.itemVisualCenterXZ(item), { x: 3.6, z: -1.2 }, "new placement center");
  xz(h.serializeItemForDoc(item).worldPosition, { x: 3, z: -1.2 }, "new placement Unity root");
  const reloaded = h.enrichItem(clone(h.serializeItemForDoc(item)), "reloaded");
  xz(h.itemVisualCenterXZ(reloaded), { x: 3.6, z: -1.2 }, "placement reload center");
});

test("real single-item rotation preserves the visual center while the native root orbits it", () => {
  const h = harness();
  const item = h.addFromCatalog(h.gate, 2.4, -1.2, false, true);
  for (let i = 0; i < 4; i++) {
    h.rotateItemByDelta(item, 90);
    const center = h.itemVisualCenterXZ(item);
    xz(center, { x: 2.4, z: -1.2 }, "rotation center");
    const offset = expectedOffset(item);
    xz(h.serializeItemForDoc(item).worldPosition, { x: center.x - offset.x, z: center.z - offset.z }, "rotated native root");
  }
  xz(h.serializeItemForDoc(item).worldPosition, { x: 1.8, z: -1.2 }, "full turn root");
});

test("changing scale after placement retains the visual center across save and reload", () => {
  const h = harness();
  const item = h.addFromCatalog(h.gate, 2.4, -1.2, false, true);
  item.localRotationY = 37;
  item.localScale = { x: 2.7, y: 0.5, z: 4 };
  const center = { x: 2.4, z: -1.2 };
  const offset = expectedOffset(item);
  const saved = h.serializeItemForDoc(item);
  xz(saved.worldPosition, { x: center.x - offset.x, z: center.z - offset.z }, "rescaled native root");
  xz(h.itemVisualCenterXZ(h.enrichItem(clone(saved), "scale-reload")), center, "rescaled reload center");
});

test("drag synchronization snaps the center before applying the native pivot offset", () => {
  const h = harness();
  const item = h.addFromCatalog(h.gate, 3.6, -1.2, false, true);
  h.S.snapEnabled = true;
  item._wx = 2.44;
  item._wz = -1.17;
  h.syncLocalFromWorld(item);
  xz(h.itemVisualCenterXZ(item), { x: 2.4, z: -1.2 }, "magnet snaps visual center");
  xz(item.localPosition, { x: 1.8, z: -1.2 }, "snapped native root");
  const reloaded = h.enrichItem(clone(h.serializeItemForDoc(item)), "drag-reload");
  xz(h.itemVisualCenterXZ(reloaded), { x: 2.4, z: -1.2 }, "drag writeback reload center");
});

test("real group rotation uses visual centers for differently oriented and scaled gates", () => {
  const h = harness();
  const first = h.addFromCatalog(h.gate, 0, 0, false, true);
  const second = h.addFromCatalog(h.gate, 2.4, 0, false, true);
  second.localRotationY = 180;
  second.localScale = { x: 2, y: 1, z: 0.5 };
  h.S.selectedKeys = new Set([first._editorKey, second._editorKey]);
  assert.equal(h.batchRotateSelected(90, { skipHistory: true }), 2);
  for (const [item, center] of [[first, { x: 1.2, z: 1.2 }], [second, { x: 1.2, z: -1.2 }]]) {
    xz(h.itemVisualCenterXZ(item), center, "group rotated center");
    const offset = expectedOffset(item);
    const serialized = h.serializeItemForDoc(item);
    xz(serialized.worldPosition, { x: center.x - offset.x, z: center.z - offset.z }, "group root");
    xz(h.itemVisualCenterXZ(h.enrichItem(clone(serialized), "group-reload")), center, "group reload center");
  }
});

test("cross-tab version 1 exports native roots without changing source items or raw coordinates", () => {
  const h = harness();
  const gate = h.enrichItem(raw({ localRotationY: 37, localScale: { x: 2.3, y: 1, z: 4 } }), "copy-gate");
  const service = h.enrichItem(raw({ prefabAssetPath: SERVICE_PATH, prefabGuid: SERVICE_GUID }), "copy-service");
  const decor = h.enrichItem(raw({ prefabAssetPath: h.decor.assetPath, prefabGuid: GATE_GUID }), "copy-decor");
  const items = [gate, service, decor];
  const before = clone(items);
  h.S.currentLayer = "anim"; // No item-layer filtering, to check unrelated same-name objects too.
  h.S.clipboard = items;
  const exported = clone(h.itemsForCrossTabExport());
  assert.deepEqual(clone(items), before, "writer leaves live editor and same-tab clipboard untouched");
  xz({ x: exported[0]._wx, z: exported[0]._wz }, gate.worldPosition, "v1 native root for old tabs");
  for (let i = 0; i < items.length; i++) {
    assert.deepEqual(exported[i].localPosition, before[i].localPosition, "localPosition is not rewritten");
    assert.deepEqual(exported[i].worldPosition, before[i].worldPosition, "worldPosition is not rewritten");
  }
  assert.deepEqual(exported.slice(1), before.slice(1), "service and non-Horde decoration stay byte-equivalent");

  h.S.currentLayer = "floor";
  h.S.floorItemClipboard = items;
  assert.deepEqual(clone(h.itemsForCrossTabExport()), exported, "floorItems use the same v1 root representation");
  assert.deepEqual(clone(items), before);
});

test("cross-tab v1 reads convert items and floorItems once and never rewrite persistent storage", () => {
  const h = harness();
  const nativeRoot = raw({ localRotationX: 17, localRotationY: 37, localRotationZ: -11,
    localScale: { x: 2.3, y: 1, z: 4 }, _wx: 7.8, _wz: -6, _parentWx: 6, _parentWz: -3.6 });
  const ordinary = { ...clone(nativeRoot), prefabAssetPath: h.decor.assetPath };
  const payload = { version: 1, copiedAt: 123, sourceLayer: "items", kind: "items",
    items: [nativeRoot, ordinary], floorItems: [clone(nativeRoot)], floors: [{ _wx: 10, _wz: 20 }] };
  const persistent = JSON.stringify(payload);
  h.storage.set(STORAGE_KEY, persistent);
  const offset = expectedOffset(nativeRoot);
  for (let i = 0; i < 20; i++) {
    const imported = h.readCrossTabPayload();
    for (const item of [imported.items[0], imported.floorItems[0]]) {
      xz({ x: item._wx, z: item._wz }, { x: 7.8 + offset.x, z: -6 + offset.z }, "fresh parsed center");
      assert.deepEqual(clone(item.localPosition), nativeRoot.localPosition);
      assert.deepEqual(clone(item.worldPosition), nativeRoot.worldPosition);
    }
    assert.deepEqual(clone(imported.items[1]), ordinary, "non-Horde gate remains untouched");
    assert.deepEqual(clone(imported.floors), payload.floors, "floor coordinates remain untouched");
    imported.items[0]._wx = 999; // A consumer cannot corrupt future reads.
    assert.equal(h.storage.get(STORAGE_KEY), persistent);
    assert.equal(h.storageWrites.length, 0, "reader never calls localStorage.setItem");
  }
});

test("new-tab to old-tab to new-tab v1 clipboard cycles preserve roots and centers", () => {
  const h = harness();
  const original = h.enrichItem(raw({ localRotationY: 127, localScale: { x: 1.7, y: 1, z: 3 } }), "cycle-gate");
  const originalCenter = { x: original._wx, z: original._wz };
  for (const layer of ["items", "floor"]) {
    let items = [clone(original)];
    h.S.currentLayer = layer;
    for (let i = 0; i < 20; i++) {
      if (layer === "floor") h.S.floorItemClipboard = items;
      else h.S.clipboard = items;
      const published = clone(h.buildCrossTabPayload());
      assert.equal(published.version, 1);
      const key = layer === "floor" ? "floorItems" : "items";
      xz({ x: published[key][0]._wx, z: published[key][0]._wz }, original.worldPosition, "old tab sees native root");
      // An old tab parses and republishes v1 unchanged; no marker or version upgrade is needed.
      h.storage.set(STORAGE_KEY, JSON.stringify(clone(published)));
      items = clone(h.readCrossTabPayload()[key]);
      xz({ x: items[0]._wx, z: items[0]._wz }, originalCenter, "new tab restores visual center");
      xz(h.serializeItemForDoc(items[0]).worldPosition, original.worldPosition, "scene writeback root remains stable");
    }
  }
});
