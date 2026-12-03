// Exercise production animation and rendering functions without scene writes or browser state.
import fs from "node:fs";
import vm from "node:vm";
import assert from "node:assert/strict";
import test from "node:test";
import ts from "../node_modules/typescript/lib/typescript.js";
import * as THREE from "../node_modules/three/build/three.module.js";

const read = relative => fs.readFileSync(new URL(`../src/editor/${relative}`, import.meta.url), "utf8");
const transpile = source => ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText;
function functions(file, names) {
  const source = ts.createSourceFile(file, read(file), ts.ScriptTarget.Latest, true);
  return source.statements.filter(node => ts.isFunctionDeclaration(node)
    && (!names || names.includes(node.name?.text))).map(node => node.getText(source)).join("\n");
}
const identity = { exports: {} };
vm.runInNewContext(transpile(read("hordeStub.ts")), identity);
const nativeHordeStubKind = identity.exports.nativeHordeStubKind;
const S = { items: [] };
const scope = {
  exports: {}, CELL: 1.2, HALF_CELL: 0.6, S, nativeHordeStubKind,
  catalogItemForGuidOrPath: () => undefined, SW_CORNER_PIVOT_PREFAB_IDS: new Set(),
};
vm.createContext(scope);
vm.runInContext(transpile(functions("coords.ts", [
  "hordeGateVisualOffsetWorld", "editorItemUnityWorldXZ", "itemPrefabId",
  "isSwCornerPivotPrefabId", "prefabIdFromPath",
])), scope);
scope.editorItemUnityWorldXZ = scope.exports.editorItemUnityWorldXZ;
vm.runInContext(transpile(functions("animControl.ts") + "\nexports.previewPositions = previewPositions;")
  + "\nvar routeTimelineCache = new WeakMap(); var TIMELINE_STEP = 0.1;", scope);
const { previewItemVisualCenterXZ: visualCenter, previewPositions } = scope.exports;

const near = (actual, expected) => assert(Math.abs(actual - expected) < 1e-8, `${actual} != ${expected}`);
const xz = (actual, x, z) => { near(actual.x, x); near(actual.z, z); };
const gate = overrides => ({
  instanceId: "gate", prefabAssetPath: "Assets/common04/game_environment/horde/prefabs/gate.prefab",
  prefabGuid: "9082ea11251999449830958b76c907cd", _wx: 10.6, _wz: 20,
  localPosition: { x: 10, y: 0, z: 20 }, localRotationY: 0, ...overrides,
});
const group = overrides => ({
  id: "g", advanceMode: "hold", waypoints: [], itemInstanceIds: ["gate"],
  floorInstanceIds: [], objectInstanceIds: [], memberOffsets: [],
  events: [{ id: "rotate", type: "rotate", startTime: 0, rotateSeconds: 1, rotateDegrees: 90 }],
  ...overrides,
});

test("hold preview starts at the authored gate center and rotates about its Unity root", () => {
  const item = gate(); S.items = [item];
  const animation = group();
  for (const [time, cx, cz] of [[0, 10.6, 20], [1, 10, 19.4]]) {
    const pose = previewPositions(animation, time).get("gate");
    xz(pose, 10, 20);
    xz(visualCenter(item, pose), cx, cz);
  }
});

test("scaling and initial yaw move the gate center around the unchanged root", () => {
  xz(visualCenter(gate(), { x: 10, z: 20, scale: 2 }), 11.2, 20);
  xz(visualCenter(gate({ localRotationY: 90 }), { x: 10, z: 20, rotY: 90, scale: 2 }), 8.8, 20);
  xz(visualCenter(gate(), { x: 10, z: 20, scale: 0 }), 10, 20);
});

test("new move groups infer the same root offset as the baker without altering the DTO", () => {
  const item = gate(); S.items = [item];
  const animation = group({
    advanceMode: undefined,
    events: [{ id: "move", type: "move", startTime: 0, intervalSeconds: 2, waypointIds: ["a", "b"] }],
    waypoints: [{ id: "a", x: 10.6, z: 20 }, { id: "b", x: 12.6, z: 20 }],
  });
  const before = JSON.stringify(animation);
  for (const [time, rootX] of [[0, 10], [1, 11], [2, 12]]) {
    const pose = previewPositions(animation, time).get("gate");
    xz(pose, rootX, 20);
    xz(visualCenter(item, pose), rootX + 0.6, 20);
  }
  assert.equal(JSON.stringify(animation), before);
  animation.memberOffsets = [{ instanceId: "gate", x: -0.6, z: 0 }];
  xz(previewPositions(animation, 1).get("gate"), 11, 20);
});

test("existing root offsets and waypoint followers remain root coordinates", () => {
  const item = gate(); S.items = [item];
  const animation = group({
    events: [{ id: "wait", type: "wait", startTime: 0, duration: 2 }],
    waypoints: [{ id: "a", x: 2, z: 3 }, { id: "b", x: 12, z: 14 }],
    memberOffsets: [{ instanceId: "gate", x: -2, z: 1, followWaypointId: "b" }],
  });
  const pose = previewPositions(animation, 0).get("gate");
  xz(pose, 10, 15);
  xz(visualCenter(item, pose), 10.6, 15);
});

test("orbit fallback starts from the actual Unity gate root", () => {
  const item = gate(); S.items = [item];
  const animation = group({ events: [{
    id: "orbit", type: "orbit", startTime: 0, orbitSeconds: 1, orbitDegrees: 90,
    orbitCenterX: 0, orbitCenterZ: 0,
  }] });
  xz(previewPositions(animation, 0).get("gate"), 10, 20);
  xz(visualCenter(item, previewPositions(animation, 0).get("gate")), 10.6, 20);
  xz(previewPositions(animation, 1).get("gate"), 20, -10);
});

test("same-name decor and stale Horde GUIDs do not get gate preview corrections", () => {
  const item = gate({ prefabAssetPath: "Assets/commonW2/prefabs/art/gate.prefab" });
  xz(visualCenter(item, { x: 7, z: 8, rotY: 90, scale: 2 }), 7, 8);
  S.items = [item];
  xz(previewPositions(group(), 0).get("gate"), 10.6, 20);
});

test("composite preview center matches the baker quaternion multiplication order", () => {
  const item = gate({ localScale: { x: 2, y: 1, z: 3 }, localRotationX: 15, localRotationY: 35, localRotationZ: 20 });
  const pose = { x: 4, z: 6, rotY: 90, tiltX: 25, tiltZ: 45, scale: 1.3 };
  const radians = Math.PI / 180;
  const base = new THREE.Quaternion().setFromEuler(new THREE.Euler(15 * radians, 35 * radians, 20 * radians, "YXZ"));
  const delta = new THREE.Quaternion().setFromEuler(new THREE.Euler(25 * radians, 90 * radians, 45 * radians, "YXZ"));
  const offset = new THREE.Vector3(0.6 * 2 * 1.3, 0, 0).applyQuaternion(base.multiply(delta));
  xz(visualCenter(item, pose), pose.x + offset.x, pose.z + offset.z);
});

test("production 2D preview consumes the corrected center and scales around it", () => {
  const draws = [], translations = [];
  const render = {
    exports: {}, previewItemVisualCenterXZ: visualCenter,
    dom: { ctx: { save() {}, restore() {}, scale() {}, translate: (x, y) => translations.push([x, y]) } },
    worldToCanvas: (x, z) => ({ x, y: -z }), drawItem: item => draws.push(item),
  };
  vm.runInNewContext(transpile(functions("render.ts", ["drawItemPreview"])
    + "\nexports.drawItemPreview = drawItemPreview;"), render);
  const item = gate();
  render.exports.drawItemPreview(item, false, new Map([["gate", { x: 10, z: 20, rotY: 90, scale: 2 }]]));
  assert.equal(draws.length, 2);
  xz({ x: draws[1]._wx, z: draws[1]._wz }, 10, 18.8);
  assert.deepEqual(translations, [[10, -18.8], [-10, 18.8]]);
  assert.equal(draws[1].localRotationY, 90);
  assert.equal(item._wx, 10.6);
});

test("production 3D ghosts consume the center and preserve composed mirrored orientation", () => {
  const item = gate({ localScale: { x: 2, y: 1, z: 3 }, localRotationX: 15, localRotationY: 35, localRotationZ: 20 });
  const pose = { x: 4, z: 6, rotY: 90, tiltX: 25, tiltZ: 45, scale: 1.3 };
  const space = { exports: {} };
  vm.runInNewContext(transpile(read("scene3d/space.ts")), space);
  const render = {
    exports: {}, THREE, S: { items: [item] },
    previewMemberPositions: () => new Map([["gate", pose]]),
    previewItemVisualCenterXZ: visualCenter, nativeHordeStubKind,
    itemBoxOf: () => ({ w: 2.4, d: 1.2, h: 1, baseY: 0, rotXDeg: 15, rotDeg: 35, rotZDeg: 20 }),
    toSceneZ: z => -z, applySceneEuler: space.exports.applySceneEuler, ORDER: { item: 1 },
  };
  vm.runInNewContext(transpile(functions("scene3d/anim3d.ts", ["addPreviewGhosts"])
    + "\nexports.addPreviewGhosts = addPreviewGhosts;"), render);
  const root = new THREE.Group(); render.exports.addPreviewGhosts(root);
  assert.equal(root.children.length, 1);
  const ghost = root.children[0];
  const center = visualCenter(item, pose);
  near(ghost.position.x, center.x); near(ghost.position.z, -center.z);
  const radians = Math.PI / 180;
  const base = new THREE.Quaternion().setFromEuler(new THREE.Euler(15 * radians, 35 * radians, 20 * radians, "YXZ"));
  const delta = new THREE.Quaternion().setFromEuler(new THREE.Euler(25 * radians, 90 * radians, 45 * radians, "YXZ"));
  const expected = new THREE.Vector3(0, 0, 1).applyQuaternion(base.multiply(delta));
  const actual = new THREE.Vector3(0, 0, 1).applyQuaternion(ghost.quaternion);
  near(actual.x, expected.x); near(actual.y, expected.y); near(actual.z, -expected.z);
  ghost.geometry.dispose(); ghost.material.dispose();
});
