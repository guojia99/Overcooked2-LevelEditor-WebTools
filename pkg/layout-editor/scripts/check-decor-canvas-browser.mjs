// GET-only browser diagnostics; no build, persisted browser state, or scene writes.
import assert from "node:assert/strict";
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createServer } from "../web/node_modules/vite/dist/node/index.js";

const root = fileURLToPath(new URL("../web/", import.meta.url));
const bridge = process.env.OC2_EDITOR_BRIDGE_URL || "http://10.211.55.3:8765";
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || "playwright");
const targetGuid = "1fe82e104ba55edb8e17b70d3edca6b9";
const sceneAssetPath = "Assets/LevelSets/web_tester2/scenes/webtest_horde1.unity";
const tempDir = "/var/folders/p8/b3ryxj6s1bd4wgsspxzhfnw40000gn/T/opencode";
const report = { bridge, requests: [], live: null, checks: [], browserErrors: [], blockedRequests: [], screenshots: [] };
const catalog = [];
for (const name of await readdir(path.join(root, "public/catalog"))) {
  if (!/^items\.\d+\.json$/.test(name)) continue;
  const shard = JSON.parse(await readFile(path.join(root, "public/catalog", name), "utf8"));
  catalog.push(...shard.items);
}
const targetCat = catalog.find(item => item.guid === targetGuid);
assert(targetCat, "Ladder catalog entry is required");
const fixture = {
  instanceId: "fixture:ladder", prefabGuid: targetGuid, prefabAssetPath: targetCat.assetPath,
  parentPath: "Art", hierarchyPath: "Art/ladder", localPosition: { x: -4, y: -3.32, z: -11.5 },
  localScale: { x: 1.49129, y: 1.49129, z: 1.49129 },
  localRotationX: 15.61446, localRotationY: 358.15015, localRotationZ: 0,
  footprint: { cellsX: 1, cellsZ: 1 },
};

async function getJson(route, timeout = 10000) {
  const response = await fetch(new URL(route, bridge), { method: "GET", signal: AbortSignal.timeout(timeout) });
  if (!response.ok) throw new Error(`${route}: HTTP ${response.status}`);
  return response.json();
}

async function readLive() {
  try {
    const doc = await getJson(`/api/scene/layout?assetPath=${encodeURIComponent(sceneAssetPath)}`, 60000);
    assert.equal(doc.sceneAssetPath, sceneAssetPath, "GET returned the wrong scene");
    report.requests.push({ method: "GET", sceneAssetPath, ok: true });
    report.live = { sceneAssetPath, items: doc.items?.length, floors: doc.floors?.length,
      targets: doc.items?.filter(item => item.prefabGuid === targetGuid) };
    return doc;
  } catch (error) {
    report.requests.push({ method: "GET", sceneAssetPath, ok: false, error: error.message,
      cause: error.cause?.message });
    return null;
  }
}

const html = `<!doctype html><html><head><meta charset="utf-8"><style>
body{margin:0;background:#14171c;color:white;font:16px sans-serif}canvas{width:640px;height:560px}
</style><link rel="icon" href="data:,"></head><body><div id="app"><canvas id="canvas" width="640" height="560"></canvas><canvas id="canvas3d" width="640" height="560"></canvas></div>
<script type="module">
import * as THREE from 'three';
import { S } from '/src/editor/state.ts';
import { dom } from '/src/editor/dom.ts';
import { draw } from '/src/editor/render.ts';
import { hitTestAll } from '/src/editor/renderItems.ts';
import { enrichItem, enrichFloor } from '/src/editor/items.ts';
import { itemBoxOf, itemGeomSignature } from '/src/editor/scene3d/meshItems.ts';
import { itemWorldYExtents } from '/src/editor/itemBounds.ts';
import { syncScene, itemVisible3D } from '/src/editor/scene3d/sceneBuild.ts';
import { floorSlabOf } from '/src/editor/scene3d/meshFloors.ts';
import { OrbitCam } from '/src/editor/scene3d/camera3d.ts';
import { pickItems, pickAll } from '/src/editor/scene3d/picking.ts';
dom.app=document.querySelector('#app'); dom.canvas=document.querySelector('#canvas');
dom.ctx=dom.canvas.getContext('2d',{willReadFrequently:true}); dom.canvas3d=document.querySelector('#canvas3d');
const renderer=new THREE.WebGLRenderer({canvas:dom.canvas3d,antialias:false,preserveDrawingBuffer:true});
renderer.setSize(640,560,false); renderer.outputColorSpace=THREE.SRGBColorSpace;
const scene=new THREE.Scene(); scene.add(new THREE.HemisphereLight(0xffffff,0x2a2f36,2));
const ctx={renderer,scene,canvas:dom.canvas3d,cam:new OrbitCam(640/560),items:new Map(),floors:new Map(),
 overlayRoot:new THREE.Group(),animRoot:new THREE.Group(),handleRoot:new THREE.Group(),invalidate(){}};
scene.add(ctx.overlayRoot,ctx.animRoot,ctx.handleRoot);
window.diag={THREE,S,dom,draw,hitTestAll,enrichItem,enrichFloor,itemBoxOf,itemGeomSignature,itemWorldYExtents,
 syncScene,itemVisible3D,floorSlabOf,pickItems,pickAll,ctx};
window.ready=true;
</script></body></html>`;
const server = await createServer({ root, configFile: false,
  cacheDir: path.join(tempDir, "oc2-decor-canvas-vite-cache"),
  server: { host: "127.0.0.1", port: 0 },
  plugins: [{ name: "decor-browser-fixture", configureServer(server) {
    server.middlewares.use(async (req, res, next) => {
      if (req.url?.split("?")[0] !== "/decor-fixture.html") return next();
      res.setHeader("Content-Type", "text/html"); res.end(await server.transformIndexHtml(req.url, html));
    });
  } }],
});
let browser;
try {
  // Read the known scene directly; AssetDatabase health is not a prerequisite.
  const livePromise = readLive();
  await server.listen();
  const port = server.httpServer.address().port;
  browser = await chromium.launch({ channel: "chrome", headless: true });
  const context = await browser.newContext({ viewport: { width: 1320, height: 620 }, deviceScaleFactor: 1 });
  const page = await context.newPage();
  page.on("pageerror", error => { report.browserErrors.push(error.stack || error.message); console.error(error.stack || error.message); });
  page.on("console", message => { if (message.type() === "error") console.error(message.text()); });
  await page.route("**/*", async route => {
    const request = route.request();
    if (request.method() !== "GET" || !request.url().startsWith(`http://127.0.0.1:${port}/`)) {
      report.blockedRequests.push({ method: request.method(), url: request.url() });
      return route.abort();
    }
    if (new URL(request.url()).pathname.startsWith("/api/")) return route.fulfill({ status: 404, body: "fixture: no bridge proxy" });
    return route.continue();
  });
  await page.goto(`http://127.0.0.1:${port}/decor-fixture.html`);
  await page.waitForFunction(() => window.ready, null, { timeout: 60000 });
  const setup = await page.evaluate(({ catalog, fixture, targetGuid }) => {
    const { S, enrichItem } = window.diag;
    for (const cat of catalog) { S.catalogByGuid.set(cat.guid, cat); S.catalogById.set(cat.id, cat); }
    Object.assign(S, { currentLayer: "decor", showGrid: false, showCoords: false, showCameraFov: false,
      showSceneLights: false, scale: 1, panX: 4 * 48, panY: -11.5 * 48 });
    const item = enrichItem(structuredClone(fixture), "ladder"); S.items = [item];
    window.diag.target = item; window.diag.targetGuid = targetGuid;
    return { catalog: S.catalogByGuid.get(targetGuid), item };
  }, { catalog, fixture, targetGuid });
  report.original = setup;

  async function sample(name, height, baseY) {
    const result = await page.evaluate(({ height, baseY }) => {
      const d = window.diag; const { S, ctx, THREE, target: item } = d;
      const cat = S.catalogByGuid.get(d.targetGuid);
      if (height === null) { delete cat.height; delete cat.baseY; delete cat.footprint.sizeY; }
      else if (height !== undefined) { cat.height = height; cat.baseY = baseY; }
      const saved = JSON.stringify(item);
      const difference = (a, b) => { let n = 0; for (let i = 0; i < a.length; i += 4)
        if (a[i] !== b[i] || a[i+1] !== b[i+1] || a[i+2] !== b[i+2] || a[i+3] !== b[i+3]) n++; return n; };
      S.viewMode = "2d"; d.draw();
      const pixels2d = () => d.dom.ctx.getImageData(0, 0, 640, 560).data;
      const before = pixels2d(); S.items = []; d.draw(); const empty = pixels2d(); S.items = [item]; d.draw();
      const box = d.itemBoxOf(item); const extents = d.itemWorldYExtents(item);
      const signature = d.itemGeomSignature(item, false, false, false);
      const oldScale = item.localScale.y; item.localScale.y *= 2;
      const doubled = d.itemBoxOf(item); const doubledExtents = d.itemWorldYExtents(item);
      const doubledSignature = d.itemGeomSignature(item, false, false, false); item.localScale.y = oldScale;
      S.viewMode = "3d"; d.syncScene(ctx);
      ctx.cam.target.set(item._wx, 0, -item._wz); ctx.cam.distance = 15; ctx.cam.apply();
      const pixels3d = () => { ctx.renderer.render(ctx.scene, ctx.cam.camera); const gl = ctx.renderer.getContext();
        const data = new Uint8Array(640*560*4); gl.readPixels(0,0,640,560,gl.RGBA,gl.UNSIGNED_BYTE,data); return data; };
      const node = ctx.items.get(item._editorKey); const mesh = node.group.children.find(c => c.isMesh);
      const withMesh = pixels3d(); mesh.visible = false; const withoutMesh = pixels3d(); mesh.visible = true;
      const worldBounds = new THREE.Box3().setFromObject(mesh);
      item.localScale.y *= 2; d.syncScene(ctx);
      const updatedNode = ctx.items.get(item._editorKey);
      const updatedHeight = updatedNode.group.children.find(c => c.isMesh).geometry.parameters.height;
      const geometryRebuilt = updatedNode.group !== node.group;
      item.localScale.y = oldScale; d.syncScene(ctx);
      pixels3d();
      return { box, extents, doubled, doubledExtents, signature, doubledSignature,
        geometryRebuilt, updatedHeight,
        visible3D: d.itemVisible3D(item), pixels2D: difference(before, empty), meshPixels3D: difference(withMesh, withoutMesh),
        hit2D: d.hitTestAll(item._wx, item._wz).map(it => it._editorKey),
        worldMeshY: { min: worldBounds.min.y, max: worldBounds.max.y },
        transformUnchanged: saved === JSON.stringify(item) };
    }, { height, baseY });
    report[name] = result;
    const screenshot = path.join(process.env.DECOR_SCREENSHOT_DIR || tempDir, `decor-canvas-${name}.png`);
    await page.screenshot({ path: screenshot }); report.screenshots.push(screenshot);
    return result;
  }
  const original = await sample("originalCatalog");
  const fallback = await sample("fallback", null, null);
  const measured = await sample("measuredFixture", 4, -0.5);
  const check = (name, ok, detail) => report.checks.push({ name, ok, ...(detail ? { detail } : {}) });
  const near = (a, b) => Math.abs(a - b) < 1e-6;
  check("current catalog entry paints 2D and actual WebGL canvas", original.pixels2D > 100 && original.meshPixels3D > 10);
  check("missing thumbnail still paints 2D rectangle", fallback.pixels2D > 100 && fallback.hit2D.includes("ladder"));
  check("fallback box renders in actual WebGL canvas", fallback.visible3D && fallback.meshPixels3D > 10);
  check("measured fixture renders in actual WebGL canvas", measured.meshPixels3D > 10);
  check("normal height includes scale.y", near(measured.box.h, 4 * fixture.localScale.y), measured.box.h);
  check("normal baseY includes scale.y", near(measured.box.baseY, -3.32 - 0.5 * fixture.localScale.y), measured.box.baseY);
  check("fallback height includes scale.y", near(fallback.box.h, 0.3 * fixture.localScale.y), fallback.box.h);
  check("scale.y changes geometry signature", measured.signature !== measured.doubledSignature);
  check("scale.y rebuilds actual scene mesh", measured.geometryRebuilt && near(measured.updatedHeight, 8 * fixture.localScale.y));
  check("Y bounds scale height and offset", near(measured.extents.minY, -3.32 - 0.5 * fixture.localScale.y) &&
    near(measured.extents.maxY, -3.32 + 3.5 * fixture.localScale.y) &&
    near(measured.doubledExtents.maxY, -3.32 + 7 * fixture.localScale.y));
  check("decor fallback Y bounds match rendered box", near(fallback.extents.maxY, fallback.box.baseY + fallback.box.h));
  check("user transforms unchanged", fallback.transformUnchanged && measured.transformUnchanged);
  report.special = await page.evaluate(() => {
    const d = window.diag; const { S } = d; const out = {};
    for (const [name, catProps, itemProps] of [
      ["surface", { surfaceTier: "floor", height: 0.1, baseY: -0.2 }, {}],
      ["plane", { surfaceTier: "background", height: 0.1, baseY: -0.2 }, {}],
      ["standingWater", { id: "Water_01", surfaceTier: "background", height: 1.2, footprint: { cellsX: 1, cellsZ: 1, sizeY: 1.2 } }, { localRotationX: 90 }],
      ["collision", { height: 2, baseY: -0.2 }, { stubKind: "Collision" }],
      ["airwall", {}, { airWall: true, stubKind: "Collision" }],
      ["airslope", {}, { airSlope: true, stubKind: "Collision" }],
    ]) {
      const guid = "fixture:" + name;
      S.catalogByGuid.set(guid, { id: name, guid, category: "art", footprint: { cellsX: 1, cellsZ: 1 }, ...catProps });
      const it = { ...structuredClone(d.target), prefabGuid: guid, prefabAssetPath: name + ".prefab", ...itemProps };
      it.localScale.y = 1; const a = d.itemBoxOf(it); const ya = d.itemWorldYExtents(it);
      it.localScale.y = 3; const b = d.itemBoxOf(it); const yb = d.itemWorldYExtents(it);
      out[name] = { a, b, ya, yb };
    }
    const floor = { _wx: -4, _wz: -11.5, _wCells: 4, _dCells: 4, localPosition: { x: -4, y: -0.05, z: -11.5 }, surfaceKind: "solid" };
    out.floor = d.floorSlabOf(floor);
    return out;
  });
  for (const name of ["surface", "plane", "collision", "airslope"]) {
    const { a, b, ya, yb } = report.special[name];
    check(`${name} height/baseY unchanged by scale.y`, near(a.h, b.h) && near(a.baseY, b.baseY));
    check(`${name} validation bounds unchanged by scale.y`, JSON.stringify(ya) === JSON.stringify(yb));
  }
  check("airwall retains dedicated scale.y height", report.special.airwall.b.h > report.special.airwall.a.h);
  check("standing water retains local Y depth axis", near(report.special.standingWater.b.d, report.special.standingWater.a.d * 3) &&
    report.special.standingWater.a.h === report.special.standingWater.b.h);
  check("real ground slab retained", near(report.special.floor.topY, 0) && near(report.special.floor.thickness, 0.4));
  report.edgeCases = await page.evaluate(() => {
    const d = window.diag; const results = [];
    for (const [name, height, baseY, scaleY, expectedHeight, expectedOffset] of [
      ["height cap after scaling", 6, -1, 3, 12, 0],
      ["minimum height after scaling", 0.01, 0, 0.2, 0.08, 0],
      ["positive pivot scales", 1, 2, 2, 2, 4],
      ["large pivot stays guarded", 1, 5, 2, 2, 0],
      ...[undefined, 0, -1, NaN, Infinity].map(y => ["invalid/missing scale " + y, 2, -0.5, y, 2, -0.5]),
    ]) {
      const guid = "fixture:edge";
      d.S.catalogByGuid.set(guid, { id: "edge", guid, height, baseY, category: "art", footprint: { cellsX: 1, cellsZ: 1 } });
      const item = { ...structuredClone(d.target), prefabGuid: guid, prefabAssetPath: "edge.prefab" };
      item.localScale.y = scaleY;
      const box = d.itemBoxOf(item); const extents = d.itemWorldYExtents(item);
      results.push({ name, ok: Math.abs(box.h - expectedHeight) < 1e-6 &&
        Math.abs(box.baseY - item.localPosition.y - expectedOffset) < 1e-6 &&
        Math.abs(extents.maxY - box.baseY - box.h) < 1e-6 });
    }
    return results;
  });
  for (const edge of report.edgeCases) check(edge.name, edge.ok);

  let live = await livePromise;
  if (!live && process.env.DECOR_SKIP_LIVE_RETRY !== "1") live = await readLive();
  check("real scene GET succeeds with matching sceneAssetPath", !!live);
  if (live) {
    report.live.browser = await page.evaluate(({ live, catalog }) => {
      const d = window.diag; const { S } = d;
      const transform = it => JSON.stringify({ localPosition: it.localPosition, worldPosition: it.worldPosition,
        localScale: it.localScale, localRotationX: it.localRotationX, localRotationY: it.localRotationY,
        localRotationZ: it.localRotationZ });
      const originalTransforms = new Map(live.items.map(it => [it.instanceId, transform(it)]));
      for (const cat of catalog) { S.catalogByGuid.set(cat.guid, cat); S.catalogById.set(cat.id, cat); }
      S.partLevel = live.partLevel?.enabled ? live.partLevel : null;
      S.currentPart = S.partLevel?.parts[0]?.id ?? "base";
      S.items = live.items.filter(it => it.stubKind !== "Collision" || it.airWall || it.airSlope).map((it, i) => d.enrichItem(it, `live:${i}`));
      S.floors = (live.floors || []).map((it, i) => d.enrichFloor(it, `floor:${i}`));
      S.animControls = (live.animControls ?? live.moveControls)?.groups ?? [];
      const { ctx, THREE } = d;
      const difference = (a, b) => { let n = 0; for (let i = 0; i < a.length; i += 4)
        if (a[i] !== b[i] || a[i+1] !== b[i+1] || a[i+2] !== b[i+2]) n++; return n; };
      return S.items.filter(it => it.prefabGuid === d.targetGuid).map(it => {
        const savedTransform = originalTransforms.get(it.instanceId);
        S.panX = -it._wx * 48; S.panY = it._wz * 48; S.viewMode = "2d"; d.draw();
        const a = d.dom.ctx.getImageData(0, 0, 640, 560).data;
        const items = S.items; S.items = items.filter(other => other !== it); d.draw();
        const b = d.dom.ctx.getImageData(0, 0, 640, 560).data; S.items = items; d.draw();
        S.viewMode = "3d"; d.syncScene(ctx);
        ctx.cam.target.set(it._wx, 0, -it._wz); ctx.cam.distance = 15; ctx.cam.apply();
        const pixels = () => { ctx.renderer.render(ctx.scene, ctx.cam.camera); const gl = ctx.renderer.getContext();
          const data = new Uint8Array(640*560*4); gl.readPixels(0,0,640,560,gl.RGBA,gl.UNSIGNED_BYTE,data); return data; };
        const node = ctx.items.get(it._editorKey); const mesh = node?.group.children.find(child => child.isMesh);
        let meshPixels3D = 0; let worldMeshY = null; let pickPixel = null;
        let nearestAtCenter = []; let sampledVisiblePixels = 0; let blockedPixel = null;
        if (mesh) {
          const withMesh = pixels(); mesh.visible = false; const withoutMesh = pixels(); mesh.visible = true;
          meshPixels3D = difference(withMesh, withoutMesh);
          const bounds = new THREE.Box3().setFromObject(mesh); worldMeshY = { min: bounds.min.y, max: bounds.max.y };
          const rect = ctx.canvas.getBoundingClientRect();
          const center = bounds.getCenter(new THREE.Vector3()).project(ctx.cam.camera);
          nearestAtCenter = d.pickAll(ctx, rect.left + (center.x + 1) * rect.width / 2,
            rect.top + (1 - center.y) * rect.height / 2).slice(0, 5).map(hit => ({
              kind: hit.pick.kind, key: hit.pick.key,
              path: S.items.find(item => item._editorKey === hit.pick.key)?.hierarchyPath,
            }));
          // Sample pixels whose actual box contribution changed, then use the production picker.
          for (let y = 0; y < 560 && !pickPixel; y += 2) for (let x = 0; x < 640 && !pickPixel; x += 2) {
            const i = (y * 640 + x) * 4;
            if (withMesh[i] === withoutMesh[i] && withMesh[i+1] === withoutMesh[i+1] && withMesh[i+2] === withoutMesh[i+2]) continue;
            const clientX = rect.left + (x + 0.5) * rect.width / 640;
            const clientY = rect.top + (560 - y - 0.5) * rect.height / 560;
            const hits = d.pickItems(ctx, clientX, clientY);
            sampledVisiblePixels++;
            if (!blockedPixel && hits[0]?._editorKey !== it._editorKey) {
              blockedPixel = { x, y: 559 - y, hits: hits.slice(0, 4).map(hit => hit.hierarchyPath) };
            }
            if (hits[0]?._editorKey === it._editorKey) pickPixel = { x, y: 559 - y, firstHit: hits[0].hierarchyPath };
          }
        }
        pixels();
        return { item: it, box: d.itemBoxOf(it), visible3D: d.itemVisible3D(it), nodeExists: !!node,
          pixels2D: difference(a, b), meshPixels3D, worldMeshY,
          pickPixel, nearestAtCenter, sampledVisiblePixels, blockedPixel,
          transformUnchanged: savedTransform === transform(it),
          hit2D: d.hitTestAll(it._wx, it._wz).map(hit => hit._editorKey) };
      });
    }, { live, catalog });
    check("four real ladder nodes exist", report.live.browser.length === 4 && report.live.browser.every(it => it.nodeExists));
    check("all live ladder transforms unchanged", report.live.browser.every(it => it.transformUnchanged));
    const target = report.live.browser.find(({ item }) => /\(3\)/.test(item.hierarchyPath || "")) ??
      report.live.browser.find(({ item }) => near(item.localPosition.x, -4) && near(item.localPosition.z, -11.5));
    check("target (3) has 2D pixels and is pickable", !!target && target.pixels2D > 0 && target.hit2D.includes(target.item._editorKey));
    check("target (3) has 3D box pixels and is first pick", !!target && target.meshPixels3D > 0 && !!target.pickPixel);
    if (target) await page.evaluate(key => {
      const d = window.diag; const it = d.S.items.find(it => it._editorKey === key);
      d.S.panX = -it._wx * 48; d.S.panY = it._wz * 48;
      d.S.viewMode = "2d"; d.draw(); d.S.viewMode = "3d"; d.syncScene(d.ctx);
      d.ctx.cam.target.set(it._wx, 0, -it._wz); d.ctx.cam.distance = 15; d.ctx.cam.apply();
      d.ctx.renderer.render(d.ctx.scene, d.ctx.cam.camera);
    }, target.item._editorKey);
    const screenshot = path.join(process.env.DECOR_SCREENSHOT_DIR || tempDir, "decor-canvas-live.png");
    await page.screenshot({ path: screenshot }); report.screenshots.push(screenshot);
  }
  check("no browser page errors", report.browserErrors.length === 0, report.browserErrors);
  check("no outgoing mutation requests", report.blockedRequests.length === 0, report.blockedRequests);
  report.result = report.checks.every(check => check.ok) ? "passed" : "failed";
  report.scope = live ? "fixture-and-live-layout" : "fixture-only; direct live layout GET failed";
  report.passedChecks = report.checks.filter(check => check.ok).length;
  const summary = { result: report.result, passedChecks: report.passedChecks, totalChecks: report.checks.length,
    scope: report.scope, catalog: { height: targetCat.height, baseY: targetCat.baseY },
    live: report.live && { sceneAssetPath: report.live.sceneAssetPath, items: report.live.items, floors: report.live.floors,
      ladders: report.live.browser?.map(({ item, box, pixels2D, meshPixels3D, pickPixel, transformUnchanged, sampledVisiblePixels, blockedPixel }) => ({
        path: item.hierarchyPath, pixels2D, meshPixels3D, firstPick: !!pickPixel, transformUnchanged,
        ...(/\(3\)/.test(item.hierarchyPath || "") ? { position: item.localPosition, scale: item.localScale,
          rotation: [item.localRotationX, item.localRotationY, item.localRotationZ], boxHeight: box.h, boxBaseY: box.baseY, pickPixel } : {}),
        ...(!pickPixel ? { sampledVisiblePixels, blockedPixel } : {}),
      })) },
    failures: report.checks.filter(check => !check.ok), requests: report.requests, screenshots: report.screenshots };
  console.log(JSON.stringify(process.env.DECOR_VERBOSE === "1" ? report : summary, null, 2));
  if (report.result !== "passed") process.exitCode = 1;
} catch (error) {
  console.error(JSON.stringify({ ...report, failure: error.message }, null, 2));
  process.exitCode = 1;
} finally {
  await browser?.close();
  await server.close();
}
