import {
  snapFootprintCenter,
  snapFootprintCenterAligned,
  snapCenterPivot,
  snapValue
} from "../snap";
export { snapValue };
import {
  S,
  CELL,
  HALF_CELL,
  MAGNET_THRESHOLD,
  PX_PER_UNIT,
  FOOTPRINT_BY_ID,
  CENTER_PIVOT_PREFAB_IDS,
  SW_CORNER_PIVOT_PREFAB_IDS,
  LARGE_POT_PREFAB_IDS,
  EditorItem
} from "./state";
import { dom } from "./dom";
import type {
  CatalogItem,
  LayoutItem
} from "../types";
import { catalogItemForGuidOrPath, itemLayerOf } from "./catalog";
import { nativeHordeStubKind } from "./hordeStub";

type ItemTransform = Pick<LayoutItem,
  "prefabAssetPath" | "prefabGuid" | "localRotationX" | "localRotationY" | "localRotationZ" | "localScale">;

/** 原生 Horde 铁门的 2×1 碰撞中心在根的本地 +0.6m X；缩放后按 Unity Z-X-Y 欧拉顺序投影。 */
export function hordeGateVisualOffsetWorld(item: ItemTransform): { x: number; z: number } {
  const radians = Math.PI / 180;
  const rx = (item.localRotationX ?? 0) * radians;
  const ry = (item.localRotationY ?? 0) * radians;
  const rz = (item.localRotationZ ?? 0) * radians;
  const dx = HALF_CELL * (item.localScale?.x ?? 1);
  const x = dx * Math.cos(rz);
  const z = dx * Math.sin(rz) * Math.sin(rx);
  return {
    x: x * Math.cos(ry) + z * Math.sin(ry),
    z: -x * Math.sin(ry) + z * Math.cos(ry),
  };
}

export function isSwCornerPivotPrefabId(prefabId: string): boolean {
  return SW_CORNER_PIVOT_PREFAB_IDS.has(prefabId);
}

export function isLargePotPrefabId(prefabId: string): boolean {
  return LARGE_POT_PREFAB_IDS.has(prefabId);
}

/** 大锅模型中心相对 transform 的世界偏移（stacking.ts：局部 (-0.6,+0.6)）；仅画布对齐用。 */
export function largePotVisualOffsetWorld(rotY: number): { x: number; z: number } {
  const rot = normalizeRot(rotY);
  if (rot === 90 || rot === 270) return { x: 0, z: 0 };
  if (rot === 180) return { x: HALF_CELL, z: -HALF_CELL };
  return { x: -HALF_CELL, z: HALF_CELL };
}

/** 占地中心 → Unity transform（写回/存盘坐标，与游戏一致，不做额外换算）。 */
export function largePotUnityFromVisualCenter(
  footX: number,
  footZ: number,
  rotY: number
): { x: number; z: number } {
  const o = largePotVisualOffsetWorld(rotY);
  return { x: footX - o.x, z: footZ - o.z };
}

/** Stub transform → 占地/视觉中心（仅画布绘制与点选；写回坐标仍为 stub）。
 *  2×2 轴对齐占地：stub 在西南格心，中心恒为 stub + (HALF_CELL, HALF_CELL)，与 rotY 无关。 */
export function stubToVisualOffset(_rotY: number): { x: number; z: number } {
  return { x: HALF_CELL, z: HALF_CELL };
}

/** rot 0/180：Unity stub 与玩法视觉中心差 ±CELL（X）；90/270 与导出数据一致无需换算。 */
export function hotpotEditorStubFromUnity(
  unityStubX: number,
  unityStubZ: number,
  rotY: number
): { x: number; z: number } {
  const rot = normalizeRot(rotY);
  if (rot === 0) return { x: unityStubX - CELL, z: unityStubZ };
  if (rot === 180) return { x: unityStubX + CELL, z: unityStubZ };
  return { x: unityStubX, z: unityStubZ };
}

export function hotpotUnityStubFromEditor(
  editorStubX: number,
  editorStubZ: number,
  rotY: number
): { x: number; z: number } {
  const rot = normalizeRot(rotY);
  if (rot === 0) return { x: editorStubX + CELL, z: editorStubZ };
  if (rot === 180) return { x: editorStubX - CELL, z: editorStubZ };
  return { x: editorStubX, z: editorStubZ };
}

/** 写回 Unity 用的 stub 世界 XZ（火锅灶台和 Horde 铁门还原真实根坐标）。 */
export function editorItemUnityWorldXZ(
  item: Pick<EditorItem, "_wx" | "_wz"> & ItemTransform
): { x: number; z: number } {
  const pid = itemPrefabId(item);
  if (isSwCornerPivotPrefabId(pid)) {
    return hotpotUnityStubFromEditor(item._wx, item._wz, item.localRotationY ?? 0);
  }
  if (nativeHordeStubKind(item) === "Lockable") {
    const o = hordeGateVisualOffsetWorld(item);
    return { x: item._wx - o.x, z: item._wz - o.z };
  }
  // 大锅：_wx 即 Unity transform，与游戏一致原样写回
  return { x: item._wx, z: item._wz };
}

export function itemPrefabId(item: Pick<LayoutItem, "prefabAssetPath" | "prefabGuid">): string {
  const cat = catalogItemForGuidOrPath(item.prefabGuid, item.prefabAssetPath);
  return prefabIdFromPath(item.prefabAssetPath) || cat?.id || "";
}

/** 画布占地方框中心（火锅灶台等 stub 与视觉中心不一致时用）。 */
export function itemVisualCenterXZ(
  item: Pick<EditorItem, "_wx" | "_wz" | "localRotationY" | "prefabAssetPath" | "prefabGuid">
): { x: number; z: number } {
  const pid = itemPrefabId(item);
  if (isLargePotPrefabId(pid)) {
    const o = largePotVisualOffsetWorld(item.localRotationY ?? 0);
    return { x: item._wx + o.x, z: item._wz + o.z };
  }
  if (!isSwCornerPivotPrefabId(pid)) return { x: item._wx, z: item._wz };
  const o = stubToVisualOffset(item.localRotationY ?? 0);
  return { x: item._wx + o.x, z: item._wz + o.z };
}

/** 占地中心吸附点 → stub 坐标（新放置火锅灶台时用）。 */
export function visualCenterToStubXZ(
  prefabId: string,
  vx: number,
  vz: number,
  rotY: number
): { x: number; z: number } {
  if (!isSwCornerPivotPrefabId(prefabId)) return { x: vx, z: vz };
  const o = stubToVisualOffset(rotY);
  return { x: vx - o.x, z: vz - o.z };
}

export function syncItemLocalFromEditor(item: EditorItem): void {
  const u = editorItemUnityWorldXZ(item);
  item.localPosition.x = snapValue(u.x - item._parentWx, S.freeSnapStep);
  item.localPosition.z = snapValue(u.z - item._parentWz, S.freeSnapStep);
}

/** Decimal places needed to display positions at a given step (0.6 → 1, 0.1 → 1, 0.01 → 2, 0.001 → 3). */
export function stepDecimals(step: number): number {
  return Math.min(3, Math.max(0, Math.ceil(-Math.log10(step))));
}

/** Decimals for coordinate displays: keep at least 2 so grid-snapped positions stay readable. */
export function stepDisplayDecimals(step: number): number {
  return Math.max(2, stepDecimals(step));
}

/** Grid magnet: gameplay items snap to the half-cell (0.6) lattice only when within
 *  MAGNET_THRESHOLD of it; otherwise they move freely at the selected precision.
 *  Decor items always place freely, same as the decoration layer. */
export function snapPlacement(
  cellsX: number,
  cellsZ: number,
  rotY: number,
  prefabGuid: string,
  wx: number,
  wz: number
): { x: number; z: number } {
  const free = { x: snapValue(wx, S.freeSnapStep), z: snapValue(wz, S.freeSnapStep) };
  const cat = S.catalogByGuid.get(prefabGuid);
  // 门不参与格心/半格磁吸：模型根必须由用户自由摆放（默认可落在格子左上角 0,0）。
  // 否则拖入完整格子会被强制吸到 0.5 格心，写回后门根落在半格位置。
  if (cat && (cat.category === "mechanisms/doors" || /^p_dlc5_door_01$/i.test(cat.id))) return free;
  if (!S.snapEnabled || itemLayerOf(cat) === "decor") return free;
  // 中心 pivot 道具（断头台）：长轴强制吸到半格奇偶位（0.6 mod 1.2），不做阈值
  // 门控——否则一半概率落在错位格，且后端已解除 Unity 侧自动纠偏，错位会持久化。
  if (cat && CENTER_PIVOT_PREFAB_IDS.has(cat.id)) {
    return snapCenterPivot(wx, wz, cellsX, cellsZ, rotY, CELL);
  }
  const snapped = snapFootprintCenter(wx, wz, cellsX, cellsZ, rotY, CELL, HALF_CELL);
  const magnetized =
    Math.hypot(snapped.x - wx, snapped.z - wz) <= MAGNET_THRESHOLD ? snapped : free;
  return magnetized;
}

function floorGridOrigin(): { x: number; z: number } {
  if (S.gridInfo?.found) {
    return { x: S.gridInfo.worldPosition.x, z: S.gridInfo.worldPosition.z };
  }
  return { x: 0, z: 0 };
}

/** 木筏：最左/最前拼板格心为锚点，中心 = 锚 + (w-1)/2·格（与写回拼板一致）。 */
function snapRaftCenterAligned(
  wx: number,
  wz: number,
  cellsX: number,
  cellsZ: number,
  originX: number,
  originZ: number,
  step: number
): { x: number; z: number } {
  const halfSpanX = ((cellsX - 1) / 2) * CELL;
  const halfSpanZ = ((cellsZ - 1) / 2) * CELL;
  const minX = wx - halfSpanX;
  const minZ = wz - halfSpanZ;
  const sMinX = originX + snapValue(minX - originX, step);
  const sMinZ = originZ + snapValue(minZ - originZ, step);
  return { x: sMinX + halfSpanX, z: sMinZ + halfSpanZ };
}

/** 地板移动/放置：占地边贴 0.6m 半格点阵（相对场景网格原点），与物品磁吸规则一致。 */
export function snapFloorCenter(
  wx: number,
  wz: number,
  cellsX: number,
  cellsZ: number,
  rotY: number,
  surfaceKind?: string
): { x: number; z: number } {
  const free = { x: snapValue(wx, S.freeSnapStep), z: snapValue(wz, S.freeSnapStep) };
  if (!S.snapEnabled) return free;
  const o = floorGridOrigin();
  const snapped =
    surfaceKind === "raft"
      ? snapRaftCenterAligned(wx, wz, cellsX, cellsZ, o.x, o.z, HALF_CELL)
      : snapFootprintCenterAligned(
          wx,
          wz,
          cellsX,
          cellsZ,
          rotY,
          CELL,
          HALF_CELL,
          o.x,
          o.z
        );
  if (Math.hypot(snapped.x - wx, snapped.z - wz) <= MAGNET_THRESHOLD) return snapped;
  return free;
}

export function normalizeRot(deg: number): number {
  return ((deg % 360) + 360) % 360;
}

export function prefabIdFromPath(assetPath: string | undefined): string {
  if (!assetPath) return "";
  const name = assetPath.split("/").pop() ?? "";
  return name.replace(/\.prefab$/i, "");
}

export function resolveFootprint(item: LayoutItem): { cellsX: number; cellsZ: number } {
  const cat = catalogItemForGuidOrPath(item.prefabGuid, item.prefabAssetPath);
  const catFp = cat?.footprint;
  const id = prefabIdFromPath(item.prefabAssetPath) || cat?.id || "";
  const known = FOOTPRINT_BY_ID[id];

  // 已知多格道具：目录/内置表为准（即使旧桥接回传了过时的 1×1，如火锅大锅占地修复前）。
  if (catFp && (catFp.cellsX > 1 || catFp.cellsZ > 1)) {
    return { cellsX: catFp.cellsX, cellsZ: catFp.cellsZ };
  }
  if (known && (known.cellsX > 1 || known.cellsZ > 1)) {
    return known;
  }
  // 半格小型厨具/工具（<1 格）：目录/内置表为准（旧文档误设为 1×1 的历史污染以目录修正）。
  if (catFp && (catFp.cellsX < 1 || catFp.cellsZ < 1)) {
    return { cellsX: catFp.cellsX, cellsZ: catFp.cellsZ };
  }
  if (known && (known.cellsX < 1 || known.cellsZ < 1)) {
    return { cellsX: known.cellsX, cellsZ: known.cellsZ };
  }
  // 旧数据强制刷新：文档 footprint 任一边 <1 而权威表（目录/内置表）≥1 时以权威值
  // 纠正（v0.6 beta03 误设 0.9 的搅拌机/搅拌杯：权威表已改回 1×1，加载与回写均刷新）。
  if (item.footprint && (item.footprint.cellsX < 1 || item.footprint.cellsZ < 1)) {
    const authFp = catFp && catFp.cellsX > 0 && catFp.cellsZ > 0 ? catFp : known;
    if (authFp && authFp.cellsX >= 1 && authFp.cellsZ >= 1) {
      return { cellsX: authFp.cellsX, cellsZ: authFp.cellsZ };
    }
  }

  const cx = item.footprint?.cellsX ?? 0;
  const cz = item.footprint?.cellsZ ?? 0;
  if (cx > 0 && cz > 0) return { cellsX: cx, cellsZ: cz };
  if (catFp && catFp.cellsX > 0 && catFp.cellsZ > 0) {
    return { cellsX: catFp.cellsX, cellsZ: catFp.cellsZ };
  }
  if (known) return known;
  return { cellsX: 1, cellsZ: 1 };
}

export function itemScaleX(item: LayoutItem): number {
  const s = item.localScale?.x;
  return s && s > 0 ? s : 1;
}

export function itemScaleZ(item: LayoutItem): number {
  const s = item.localScale?.z;
  return s && s > 0 ? s : 1;
}

export function itemUniformScale(item: LayoutItem): number {
  return itemScaleX(item);
}

export function setItemUniformScale(item: EditorItem, n: number) {
  const y = item.localScale?.y ?? 1;
  item.localScale = { x: n, y, z: n };
}

export function worldToCanvas(wx: number, wz: number): { x: number; y: number } {
  const cx = dom.canvas.width / 2 + S.panX + wx * PX_PER_UNIT * S.scale;
  const cy = dom.canvas.height / 2 + S.panY - wz * PX_PER_UNIT * S.scale;
  return { x: cx, y: cy };
}

export function canvasToWorld(cx: number, cy: number): { x: number; z: number } {
  const wx = (cx - dom.canvas.width / 2 - S.panX) / (PX_PER_UNIT * S.scale);
  const wz = -(cy - dom.canvas.height / 2 - S.panY) / (PX_PER_UNIT * S.scale);
  return { x: wx, z: wz };
}

/** 与画布坐标显示 (cx,cz) 一致的格网原点偏移。 */
export const COORD_ORIGIN_OFFSET = { x: 3.5, z: -1.5 };

export function pasteGridOrigin(): { x: number; z: number } {
  const base = S.gridInfo?.found
    ? { x: S.gridInfo.worldPosition.x, z: S.gridInfo.worldPosition.z }
    : { x: 0, z: 0 };
  return {
    x: base.x + COORD_ORIGIN_OFFSET.x * CELL,
    z: base.z + COORD_ORIGIN_OFFSET.z * CELL,
  };
}

/** 世界坐标 → 最近粘贴格心（与画布右下角格坐标显示一致）。 */
export function nearestPasteGrid(wx: number, wz: number): { x: number; z: number } {
  const o = pasteGridOrigin();
  const cellX = Math.round((wx - o.x) / CELL);
  const cellZ = Math.round((wz - o.z) / CELL);
  return { x: o.x + cellX * CELL, z: o.z + cellZ * CELL };
}

/** 锚点格 → 目标格，返回整格平移量（保持剪贴板内相对位置）。 */
export function pasteGridDelta(
  anchorWx: number,
  anchorWz: number,
  targetWx: number,
  targetWz: number
): { dx: number; dz: number } {
  const o = pasteGridOrigin();
  const acx = Math.round((anchorWx - o.x) / CELL);
  const acz = Math.round((anchorWz - o.z) / CELL);
  const tcx = Math.round((targetWx - o.x) / CELL);
  const tcz = Math.round((targetWz - o.z) / CELL);
  return { dx: (tcx - acx) * CELL, dz: (tcz - acz) * CELL };
}

/** 粘贴目标世界坐标：优先指针（2D 画布指针 / 3D 地面射线），否则画布中心。
 *  3D 视口没有 canvas 像素坐标，改走 S.hoverWx/hoverWz 世界坐标；
 *  必须按 viewMode 分流，否则切回 2D 后会拿到 3D 遗留的陈旧指针位置。 */
export function pastePointerWorld(mx?: number, my?: number): { x: number; z: number } {
  if (S.viewMode === "3d" && mx == null && my == null) {
    if (Number.isFinite(S.hoverWx) && Number.isFinite(S.hoverWz)) {
      return { x: S.hoverWx, z: S.hoverWz };
    }
    return { x: 0, z: 0 };
  }
  const cx = mx ?? (S.hoverCx >= 0 ? S.hoverCx : dom.canvas.width / 2);
  const cy = my ?? (S.hoverCy >= 0 ? S.hoverCy : dom.canvas.height / 2);
  return canvasToWorld(cx, cy);
}

/** UUID 生成：crypto.randomUUID 仅在安全上下文（HTTPS/localhost）可用，
 *  通过 IP/主机名访问 Unity 内嵌页面时不存在，回退到 RFC4122 v4 手工实现。 */
export function uuid(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  if (typeof crypto !== "undefined" && typeof crypto.getRandomValues === "function") {
    const b = crypto.getRandomValues(new Uint8Array(16));
    b[6] = (b[6] & 0x0f) | 0x40;
    b[8] = (b[8] & 0x3f) | 0x80;
    const h = Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
    return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
  }
  return "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    const v = c === "x" ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

export function newEditorKey(): string {
  return uuid();
}

export function escHtml(s: unknown): string {
  return String(s ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

export type { CatalogItem };
