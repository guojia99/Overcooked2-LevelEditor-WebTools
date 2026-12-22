import { syncMachineButtons } from "./machineButtons";
import {
  S,
  SaveScope
} from "./state";
import { dom } from "./dom";
import { uuid, prefabIdFromPath, escHtml, newEditorKey } from "./coords";
import { setStatus, setStatusTagged } from "./status";
import { itemLayerOfIt, levelSetFromScenePath, rebuildIngredientLookup } from "./catalog";
import { fetchIngredients } from "../api";
import { getActiveCatalog, mergeCustomContentIntoCatalog } from "./customContentCatalog";
import { buildPalette } from "./palette";
import { isPlayerItem } from "./renderItems";
import { isTeleportalItem, teleportalEntrancesOf } from "./teleportalLinks";
import {
  enrichItem,
  enrichFloor,
  checkPlayerCollisions,
  checkWorkstationCollisions,
  findWorkstationCollisionPairs,
  refreshUtensilStacks
} from "./items";
import { showWorkstationOverlapAlert, clearWorkstationOverlapAlert } from "./workstationOverlapAlert";
import { clampChefHeadLightRange, normalizeLights, syncDayLightForChefHeadlights } from "./lightsUtil";
import { stubKindOf, normalizeMachineLinkTriggers, normalizeWebBackpackCapacity } from "./stubControls";
import { cleanOrphanedAnimControls, stopAnimPreview } from "./animControl";
import { cleanOrphanedButtonLinks, cleanOrphanedCoaxialLinks } from "./buttonLinks";
import { cleanOrphanedRandomTriggers } from "./randomTriggerControls";
import { cleanOrphanedButtonEvents } from "./buttonEvents";
import { cleanOrphanedStubRefs } from "./stubRefs";
import { itemLabel } from "./labels";
import {
  mergeRaftItemsIntoFloors,
  mergeThemedItemsIntoFloors,
  repairFloorMaterialsFromCatalog,
  recoverFloorsFromWalkableIfNeeded,
  finalizeFloor
} from "./floors";
import { refreshSceneItemList } from "./panels";
import { clearAllHiddenSceneGroups, pruneHiddenSceneGroups } from "./layerGroupVisibility";
import { buildFloorPalette } from "./floorPalette";
import { buildDocument } from "./serialize";
import { clearSelection, clearFloorSelection } from "./selection";
import { resetOverlapMarqueePending } from "./input";
import { pushHistory } from "./historyOps";
import {
  hideDetail,
  hideContextMenu
} from "./ui/overlay";
import {
  clearDirty,
  markDirty
} from "./historyOps";
import {
  draw,
  computeLevelBounds
} from "./render";
import { updatePanelTabButtons } from "./panels";
import { partLevelActive, partIdOf, renderPartBar, validatePartLevelForSave } from "./partLevel";
import {
  openModal,
  closeModal,
  closeAllModals
} from "../modals";
import {
  cancelBtnHtml,
  modalBtnHtml,
  primaryBtnHtml,
} from "../ui/views/button";
import {
  showBusy,
  hideBusy
} from "../busy";
import {
  saveLayout,
  fetchLayout,
  fetchGrid,
  fetchFloorMaterials,
  fetchWriteBackHistoryDoc,
  setKillPlaneBounds,
  fetchHealth,
  fetchSets,
  fetchLevels,
  imageFloorUrl
} from "../api";
import { layoutPath } from "../route";
import type {
  LayoutDocument,
  LayoutItem,
  FloorObject,
  LevelSetInfo,
  LevelSummary
} from "../types";
import { airSlopeEndY } from "./items";
import { setLayer } from "./layerSwitch";
import { scheduleUnityPreviewAutoRefresh } from "./ui/unityPreview";

export function selectSceneInDropdowns(assetPath: string): void {
  if (!assetPath) return;
  const scene = S.sceneListCache.find((s) => s.assetPath === assetPath);
  if (!scene) return;
  const setSelect = document.getElementById("set-select") as HTMLSelectElement | null;
  if (setSelect) {
    setSelect.value = scene.levelSet;
    const filtered = S.sceneListCache.filter((s) => s.levelSet === scene.levelSet);
    dom.sceneSelect.innerHTML = '<option value="">— 选择关卡 —</option>';
    for (const s of filtered) {
      const opt = document.createElement("option");
      opt.value = s.assetPath;
      opt.textContent = s.sceneName;
      dom.sceneSelect.appendChild(opt);
    }
  }
  dom.sceneSelect.value = assetPath;
}

export function countDuplicateInstanceIds(list: LayoutItem[]): number {
  const seen = new Set<string>();
  let dup = 0;
  for (const it of list) {
    const id = it.instanceId;
    if (!id || id.startsWith("new:")) continue;
    if (seen.has(id)) dup++;
    else seen.add(id);
  }
  return dup;
}

export async function loadScene(assetPath: string) {
  showBusy("加载场景…");
  try {
    clearWorkstationOverlapAlert();
    const prevPath = S.scenePath;
    if (prevPath && prevPath !== assetPath) {
      clearAllHiddenSceneGroups();
    }
    S.scenePath = assetPath;
    S.currentLevelSet = levelSetFromScenePath(assetPath);
    if (S.currentLevelSet) {
      const catalog = getActiveCatalog();
      if (catalog) {
        await mergeCustomContentIntoCatalog(catalog, S.currentLevelSet);
        const search = (document.getElementById("palette-search") as HTMLInputElement | null)?.value ?? "";
        buildPalette(catalog, search);
      }
      void fetchIngredients(S.currentLevelSet)
        .then((list) => {
          S.ingredientsCache = list;
          rebuildIngredientLookup();
          draw();
        })
        .catch(() => {});
    }
    // 严格路由：/layout/{set}/{sceneName}（场景文件名去 .unity）；set 解析失败时退回裸 /layout
    const sceneName = (assetPath.replace(/\\/g, "/").split("/").pop() ?? "").replace(/\.unity$/i, "");
    window.history.replaceState(
      null,
      "",
      S.currentLevelSet && sceneName ? layoutPath(S.currentLevelSet, sceneName) : "/layout"
    );
    const doc = await fetchLayout(assetPath);
    const { dupIds, dedupedStacks, recoveredFloors } = await applyLayoutDocument(doc);
    maybePromptAirSlopeCeiling();
    const floorNote = S.floors.length > 0 ? `、${S.floors.length} 块地板` : "";
    const walkableRecoverNote =
      recoveredFloors > 0 ? `（已从 ${recoveredFloors} 个可行走区恢复编辑用地板块）` : "";
    if (dupIds > 0) {
      setStatus(
        `已加载 ${S.items.length} 个物体（有 ${dupIds} 个重复 ID，请重新编译 Unity 后点「重新加载」）`,
        false
      );
    } else if (dedupedStacks > 0) {
      setStatus(
        `已加载 ${S.items.length} 个物体${floorNote}（自动清除了 ${dedupedStacks} 个完全重叠的重复物品；请写回一次，Unity 侧的同位残留会被一并清理）`,
        false
      );
    } else {
      setStatus(`已加载 ${S.items.length} 个物体${floorNote}${walkableRecoverNote}`);
    }
    // 🎮 Unity 实时画面：场景加载完成（首次进关 / 切场景 / 重新加载 / 写回后的
    // 重载均走这里）后自动抓一帧游戏相机画面。延后一拍抓：Unity 侧 GET layout 刚
    // OpenSceneIfNeeded，主线程可能仍在跑 OnSceneOpened/伪资产刷新，立刻抓容易
    // 排队超时（见 unityPreview.ts 文件头「超时与重试」）。
    scheduleUnityPreviewAutoRefresh();
  } catch (e) {
    setStatus((e as Error).message, false);
  } finally {
    hideBusy();
  }
}

function maybePromptAirSlopeCeiling(): void {
  const slopes = S.items.filter((it) => it.airSlope);
  if (slopes.length === 0) return;
  const key = `airSlopeCeilingPrompt:${S.scenePath}`;
  if (localStorage.getItem(key)) return;
  localStorage.setItem(key, "1");
  const maxEndY = Math.max(...slopes.map((it) => airSlopeEndY(it)));
  const recommended = Math.min(10, Math.max(2, Math.ceil(maxEndY) + 1));
  if (!window.confirm(
    `检测到本关卡首次使用空气斜坡。\n\n` +
    `当前斜坡最高高度约 ${maxEndY.toFixed(1)}m，建议将 KitchenLoaderManager 的 Ceiling Height 设置为 ${recommended}。\n\n` +
    `点击“确定”自动设置，点击“取消”可稍后在“关卡配置”中手动修改。`
  )) return;
  S.ceilingHeight = recommended;
  S.hasCeilingHeight = true;
  markDirty();
  setStatus(`已自动设置 Ceiling Height=${recommended}，请写回 Unity 保存`, false);
}

export interface ApplyDocOptions {
  /** 恢复/覆盖模式：不清 undo 栈、不 clearDirty，改为 markDirty（落盘交给用户手动写回）。 */
  markDirtyAfter?: boolean;
}

/** 把一份完整布局文档灌入编辑器状态并重绘（loadScene 与「恢复写回快照」共用管线；
 *  不负责取数，也不改 S.scenePath）。返回加载诊断计数供调用方组织状态栏文案。 */
export async function applyLayoutDocument(
  doc: LayoutDocument,
  opts?: ApplyDocOptions
): Promise<{ dupIds: number; dedupedStacks: number; recoveredFloors: number }> {
  const dupIds = countDuplicateInstanceIds(doc.items);
  // 分 P：先于 enrich 赋值——enrichItem 依赖 S.partLevel 判断 P 层物件取
  // localPosition（slot-local 设计坐标）而非含停放偏移的 worldPosition。
  S.partLevel = doc.partLevel?.enabled
    ? {
        ...doc.partLevel,
        parts: doc.partLevel.parts ?? [],
        transitions: doc.partLevel.transitions ?? [],
      }
    : null;
  S.currentPart = S.partLevel?.parts[0]?.id ?? "base";
  S.partReferences.clear();
  // 过滤通用碰撞块（Col_Wall / Col_Floor 等场景辅助对象）：只有空气墙
  //（airWall=true）与空气斜坡（airSlope=true，v9）才作为核心层物品进入编辑器。
  S.items = doc.items
    .filter((raw) => !(raw.stubKind === "Collision" && raw.airWall !== true && raw.airSlope !== true))
    .map((raw, index) => enrichItem(raw, `i${index}`));
  // 动画组必须先于 merge 赋值：merge*IntoFloors 里的「组成员跳过吸收」逻辑
  // 读取 S.animControls，若此时尚为空/旧值，移动岛的主题地砖会被吸收成地板
  // 矩形、写回时以新 id 挂到 Art 下重发射——永久脱离动画组（testice MidIsland
  // 岛分裂实证）。
  S.animControls = (doc.animControls ?? doc.moveControls)?.groups ?? [];
  S.floors = (doc.floors ?? []).map((raw, index) => enrichFloor(raw, `f${index}`));
  mergeRaftItemsIntoFloors();
  mergeThemedItemsIntoFloors();
  for (const f of S.floors) finalizeFloor(f);
  // 场景导出端自动去重：同 prefab 且 XYZ 完全同位（<0.01）的物品在画布上
  // 100% 重叠、视觉不可见（88 个重叠炮看起来就是 1 个）——历史克隆残留。
  // 这里保留首条、其余直接丢弃；下次写回由 Unity 侧 RemoveUnmatchedSceneItems
  // 清理场景残留，同时 Applier 的防堆叠守卫兜底。闭环：重新加载 → 自动去重 →
  // 写回 → 场景干净。注意：必须比较 Y——同 XZ 不同高度（多层关卡/墙面立柱）
  // 是合法摆设，不能误删；也必须在 S.items 赋值之后执行（旧版在赋值前对
  // 上一场景的残留数据去重，等于从未生效）。
  let dedupedStacks = 0;
  {
    const seenPos = new Map<string, { wx: number; wy: number; wz: number }>();
    S.items = S.items.filter((it) => {
      // 装饰层允许同 prefab 同位叠放（树叶等布景），不参与加载去重。
      if (itemLayerOfIt(it) === "decor") return true;
      // 分 P：不同 P 的物件设计坐标天然相同（P1/P2 同位桌台是常态），
      // 去重键必须带 partId，否则 P2 会被当 P1 的重复静默清掉。
      const key = (partLevelActive() ? `${partIdOf(it)}|` : "") + (it.prefabGuid ?? it.prefabAssetPath ?? "?");
      if (it._wx == null || it._wz == null) return true;
      const wy = it.worldPosition?.y ?? it.localPosition?.y ?? 0;
      const prev = seenPos.get(key);
      if (
        prev &&
        Math.abs(prev.wx - it._wx) < 0.01 &&
        Math.abs(prev.wz - it._wz) < 0.01 &&
        Math.abs(prev.wy - wy) < 0.01
      ) {
        dedupedStacks++;
        return false;
      }
      if (!prev) seenPos.set(key, { wx: it._wx, wy, wz: it._wz });
      return true;
    });
  }
  S.walkable = doc.walkable ?? [];
  S.deathInfo = doc.deathInfo ?? null;
  S.cameraInfo = doc.cameraInfo ?? null;
  // 相机出发点原始快照：重置按钮回退用（深拷贝，避免与 cameraInfo.position 共享引用）。
  S.cameraPosOrigin = doc.cameraInfo?.position
    ? { x: doc.cameraInfo.position.x, y: doc.cameraInfo.position.y, z: doc.cameraInfo.position.z }
    : null;
  S.lights = normalizeLights(doc.lights ?? []);
  S.selectedLightPath = null;
  S.hasCeilingHeight = doc.hasCeilingHeight === true;
  S.ceilingHeight = S.hasCeilingHeight ? Math.max(0, Math.min(10, doc.ceilingHeight ?? 2)) : 2;
  S.chefHeadLightsEnabled = doc.chefHeadLightsEnabled === true;
  S.chefHeadLightRange = clampChefHeadLightRange(doc.chefHeadLightRange);
  if (S.chefHeadLightsEnabled) syncDayLightForChefHeadlights(true);
  else syncDayLightForChefHeadlights(false);
  S.switchLinks = doc.switchLinks ?? [];
  // 旧式自定义触发名（switch_*）对机器目标已失效（真机不响应），归一化为原生触发名
  normalizeMachineLinkTriggers();
  S.buttonLinks = doc.buttonLinks?.links ?? [];
  S.buttonEvents = doc.buttonEvents?.links ?? [];
  S.coaxialLinks = (doc.coaxialLinks?.links ?? []).map((l) => ({
    ...l,
    windowSeconds: Math.max(0.35, Math.min(5, l.windowSeconds || 1)),
    sourceIds: l.sourceIds ?? [],
    targetIds: l.targetIds ?? [],
    triggers: l.triggers ?? [],
  }));
  S.randomTriggers = (doc.randomTriggers?.links ?? []).map((l) => ({
    ...l,
    sourceIds: l.sourceIds ?? [],
    inputTrigger: l.inputTrigger ?? "",
    cooldownSeconds: Math.max(0, l.cooldownSeconds ?? 0),
    separator: l.separator || ":",
    entries: l.entries ?? [],
  }));
  cleanOrphanedAnimControls();
  cleanOrphanedButtonLinks();
  cleanOrphanedButtonEvents();
  cleanOrphanedCoaxialLinks();
  cleanOrphanedRandomTriggers();
  // 自动去重/导出变更会移除物品：同步清理开关联动与上菜台/传送门/终端/加热炉
  // 的悬空绑定引用（否则写回时被 Unity 侧静默丢弃 → 绑定失效要重新绑）。
  cleanOrphanedStubRefs();
  refreshUtensilStacks();
  S.gridInfo = await fetchGrid();
  S.floorMaterials = await fetchFloorMaterials(S.currentLevelSet).catch(() => []);
  repairFloorMaterialsFromCatalog();
  const recoveredFloors = recoverFloorsFromWalkableIfNeeded();
  if (recoveredFloors > 0) {
    repairFloorMaterialsFromCatalog();
    S.sceneItemListSig = "";
    refreshSceneItemList();
  }
  if (S.currentLayer === "floor") {
    buildFloorPalette((document.getElementById("palette-search") as HTMLInputElement)?.value ?? "", "floor");
  } else if (S.currentLayer === "background") {
    buildFloorPalette((document.getElementById("palette-search") as HTMLInputElement)?.value ?? "", "background");
  } else if (S.currentLayer === "anim") {
    dom.paletteCats.innerHTML = "";
  }
  // 分 P：partLevel 已在函数开头载入；这里刷新工具条（含背景层 Tab 禁用态）。
  // currentLayer 落在背景层而当前非基础层时回退（背景仅基础层可编辑）。
  if (partLevelActive() && S.currentPart !== "base" && S.currentLayer === "background") {
    setLayer("floor");
  }
  renderPartBar();
  clearSelection();
  S.marqueeing = false;
  resetOverlapMarqueePending();
  clearFloorSelection();
  hideDetail();
  if (opts?.markDirtyAfter) {
    // 恢复模式：保留 undo 栈（恢复前状态已 pushHistory），标脏等待用户手动写回。
    markDirty();
  } else {
    S.history.clear();
    if (recoveredFloors > 0) markDirty();
    else clearDirty();
  }
  S.activeAnimGroupId = null;
  S.activeAnimEventIdx = null;
  S.selectedWaypointId = null;
  S.animMode = "none";
  S.activeAnimTab = "members";
  S.animPickTargetGroupId = null;
  S.collapsedGroupIds = new Set<string>();
  stopAnimPreview();
  S.expandedMemberId = null;
  if (S.currentLayer === "anim") S.activeRightTab = "anim";
  updatePanelTabButtons();
  pruneHiddenSceneGroups();
  draw();
  return { dupIds, dedupedStacks, recoveredFloors };
}

/** 与后端 LayoutEditorWriteBackHistory.LevelDirFor 同口径：set/levelId 推导。 */
function writeBackSetOfPath(sceneAssetPath: string): string {
  const parts = (sceneAssetPath ?? "").replace(/\\/g, "/").split("/");
  return parts.length > 2 && parts[1] === "LevelSets" ? parts[2] : "_misc";
}

function writeBackLevelIdOfPath(sceneAssetPath: string): string {
  const fileName = ((sceneAssetPath ?? "").split("/").pop() ?? "").replace(/\.unity$/, "");
  return fileName.startsWith("s_") && fileName.length > 2 ? fileName.slice(2) : fileName || "_unknown";
}

/** 把一条写回历史的完整快照恢复到画布（仅前端状态 + markDirty；落盘交给用户
 *  手动点击「💾 写回 Unity」）。全量重建：所有物品/地板换新 id，写回时先删后建、
 *  彻底覆盖，不受快照 u: 实例 id 与当前场景 id 漂移的影响；动画组成员/开关联动/
 *  按钮事件的 instanceId 引用同步经 idMap 重映射（否则会被 cleanOrphaned* 清洗掉）。 */
export async function restoreWriteBackSnapshot(
  record: string,
  side: "before" | "after",
  label?: string
): Promise<void> {
  if (!S.scenePath || !record) {
    setStatus("缺少当前场景或记录参数，无法恢复", false);
    return;
  }
  const sideText = side === "before" ? "这次操作之前" : "这次操作完成时";
  showBusy(`正在把画布恢复到${sideText}…`);
  try {
    const doc = await fetchWriteBackHistoryDoc(
      writeBackSetOfPath(S.scenePath),
      writeBackLevelIdOfPath(S.scenePath),
      record,
      side
    );
    const idMap = new Map<string, string>();
    doc.items = (doc.items ?? []).map((raw) => {
      const clone = JSON.parse(JSON.stringify(raw)) as LayoutItem;
      const nextId = `new:restore:${uuid()}`;
      if (clone.instanceId) idMap.set(clone.instanceId, nextId);
      clone.instanceId = nextId;
      clone.hierarchyPath = nextId;
      return clone;
    });
    doc.floors = (doc.floors ?? []).map((raw) => {
      const clone = JSON.parse(JSON.stringify(raw)) as FloorObject;
      const nextId = `new:floor:${uuid()}`;
      if (clone.instanceId) idMap.set(clone.instanceId, nextId);
      clone.instanceId = nextId;
      clone.hierarchyPath = nextId;
      return clone;
    });
    const mapId = (id?: string): string => (id != null && idMap.has(id) ? idMap.get(id)! : id ?? "");
    for (const it of doc.items) {
      if (it.teleportal) it.teleportal.exitPortalInstanceId = mapId(it.teleportal.exitPortalInstanceId);
      if (it.servingStation) {
        const ss = it.servingStation;
        if (ss.plateReturnInstanceId) ss.plateReturnInstanceId = mapId(ss.plateReturnInstanceId);
        if (ss.plateReturnInstanceIds) {
          ss.plateReturnInstanceIds = ss.plateReturnInstanceIds.map(mapId);
          ss.plateReturnInstanceId = ss.plateReturnInstanceIds[0] ?? "";
        }
      }
    }
    for (const g of doc.animControls?.groups ?? []) {
      g.itemInstanceIds = (g.itemInstanceIds ?? []).map(mapId);
      g.floorInstanceIds = (g.floorInstanceIds ?? []).map(mapId);
      // objectInstanceIds = 普通场景对象（不在 items/floors 内），idMap 覆盖不到，保持原值。
      for (const mo of g.memberOffsets ?? []) mo.instanceId = mapId(mo.instanceId);
      for (const ms of g.memberStatic ?? []) ms.instanceId = mapId(ms.instanceId);
      for (const mg of g.memberGroups ?? []) mg.memberInstanceIds = (mg.memberInstanceIds ?? []).map(mapId);
    }
    for (const l of doc.switchLinks ?? []) {
      l.switchId = mapId(l.switchId);
      l.targetId = mapId(l.targetId);
    }
    for (const l of doc.buttonLinks?.links ?? []) l.sourceId = mapId(l.sourceId);
    for (const l of doc.buttonEvents?.links ?? []) {
      l.sourceId = mapId(l.sourceId);
      for (const grp of l.groups ?? []) for (const ev of grp.events ?? []) ev.targetId = mapId(ev.targetId);
    }
    for (const l of doc.coaxialLinks?.links ?? []) {
      l.sourceIds = (l.sourceIds ?? []).map(mapId);
      l.targetIds = (l.targetIds ?? []).map(mapId);
    }
    for (const rt of doc.randomTriggers?.links ?? []) {
      rt.sourceIds = (rt.sourceIds ?? []).map(mapId);
      for (const e of rt.entries ?? []) {
        if (e.targetRef && !e.targetRef.startsWith("rt:")) e.targetRef = mapId(e.targetRef);
      }
    }
    pushHistory(); // 恢复前的画布状态入 undo 栈（Ctrl+Z 可撤回一次）
    await applyLayoutDocument(doc, { markDirtyAfter: true });
    setStatus(
      `已把画布恢复到${sideText}的状态${label ? `（${label} 的记录）` : ""}：${S.items.length} 物品 / ${S.floors.length} 地板，` +
        `目前是未保存修改（可 Ctrl+Z 撤回）——确认后点「💾 写回 Unity」才会写入场景`
    );
  } catch (e) {
    setStatus((e as Error).message, false);
  } finally {
    hideBusy();
  }
}

/** 写回成功状态追加 Unity 侧透传的告警（绑定丢弃等）：状态栏保持"成功"色调，
 *  但明细可见——此前只进 Unity 日志，用户直到游戏里才发现绑定失效。 */
function applySaveStatus(base: string, warnings: string[]): string {
  if (!warnings.length) return base;
  const short = warnings
    .map((w) => w.replace(/^\[LayoutEditor\]\s*/, ""))
    .slice(0, 2);
  return `${base}；⚠ ${warnings.length} 条绑定告警：${short.join("；")}${warnings.length > short.length ? " 等" : ""}`;
}

export async function saveToUnity(only: SaveScope = ""): Promise<boolean> {
  showBusy("写回 Unity…");
  try {
    // 分 P 校验（决策 §6.5）：结构错误阻断；转场/时间轴由桥在写回时自动烘焙
    //（slot 根 + 停放 + 触发链，见 PartTransitionBakery），用户无需手动衔接。
    const partCheck = validatePartLevelForSave();
    if (partCheck.errors.length > 0) {
      setStatus(`写回取消：分 P 配置错误 — ${partCheck.errors.join("；")}`, false);
      return false;
    }

    const collisions = checkPlayerCollisions();
    if (collisions.length > 0) {
      setStatus(`写回取消：玩家与物品存在碰撞 — ${collisions.join("；")}`, false);
      return false;
    }

    const wsPairs = findWorkstationCollisionPairs();
    if (!S.allowWorkstationOverlap && wsPairs.length > 0) {
      const wsCollisions = checkWorkstationCollisions();
      if (S.currentLayer !== "items") setLayer("items");
      showWorkstationOverlapAlert(wsPairs);
      setStatus(
        `写回取消：工作台之间存在重叠（已在画布高亮） — ${wsCollisions.join("；")}`,
        false
      );
      return false;
    }
    clearWorkstationOverlapAlert();

    // 写回前堆叠检测：同 guid 且 XYZ 完全同位（<0.01）的多条物品 = 重复数据
    //（画布上完全重叠、视觉不可见；历史导出/放置 bug 的残留）。直接写回会随
    //「写回→导出→再写回」循环成倍克隆（test12 大炮堆叠事故）。阻断并列出明细。
    // 注意：必须比较 Y——同 XZ 不同高度（多层关卡、墙面立柱等）是合法摆设，
    // 仅比 XZ 会把正常物品误判成堆叠（莲花烛误拦截事故）。
    {
      const seen = new Map<string, { label: string; wx: number; wy: number; wz: number }>();
      const stacks: string[] = [];
      for (const it of S.items) {
        // 装饰层允许同 prefab 同位叠放（装饰布景），写回时不做完全重叠阻断。
        if (itemLayerOfIt(it) === "decor") continue;
        // 分 P：不同 P 同位摆放是常态（P1/P2 同位桌台），堆叠键带 partId。
        const key = (partLevelActive() ? `${partIdOf(it)}|` : "") + (it.prefabGuid ?? it.prefabAssetPath ?? "?");
        const wx = it._wx;
        const wz = it._wz;
        if (wx == null || wz == null) continue;
        const wy = it.worldPosition?.y ?? it.localPosition?.y ?? 0;
        const prev = seen.get(key);
        if (
          prev &&
          Math.abs(prev.wx - wx) < 0.01 &&
          Math.abs(prev.wz - wz) < 0.01 &&
          Math.abs(prev.wy - wy) < 0.01
        ) {
          stacks.push(`${prev.label} 与 ${itemLabel(it)} 完全重叠`);
        } else if (!prev) {
          seen.set(key, { label: itemLabel(it), wx, wy, wz });
        }
      }
      if (stacks.length > 0) {
        setStatus(`写回取消：检测到 ${stacks.length} 处完全重叠的重复物品（请在画布选中删除多余一份）— ${stacks.slice(0, 4).join("；")}${stacks.length > 4 ? " 等" : ""}`, false);
        return false;
      }
    }

    // 摇杆组校验：成员与动画组互斥（双烘焙互相抢人，后端会强制移除动画组
    // 侧——这里前置阻断让用户明确处理）；分 P 布局不支持摇杆组。
    {
      const errs: string[] = [];
      const pilotGroups = S.animControls.filter((g) => g.groupKind === "pilot");
      const pilotMember = new Set<string>();
      for (const pg of pilotGroups) {
        if (pg.partId && pg.partId !== "base") {
          errs.push(`摇杆组「${pg.displayName}」不支持分 P（partId=${pg.partId}）`);
        }
        if (!pg.terminalInstanceId) {
          errs.push(`摇杆组「${pg.displayName}」未绑定摇杆（在 ⚙ 设置里绑定，否则玩家无法驾驶；摇杆在调色板「核心 · 摇杆」分组）`);
        }
        for (const id of [...pg.itemInstanceIds, ...pg.floorInstanceIds, ...pg.objectInstanceIds]) {
          pilotMember.add(id);
        }
      }
      for (const g of S.animControls) {
        if (g.groupKind === "pilot" || g.groupKind === "fx") continue;
        const dup = [...g.itemInstanceIds, ...g.floorInstanceIds, ...g.objectInstanceIds].filter(
          (id) => pilotMember.has(id)
        );
        if (dup.length > 0) {
          errs.push(`动画组「${g.displayName}」有 ${dup.length} 个成员同时属于摇杆组（一个成员只能属于一个组）`);
        }
      }
      if (errs.length > 0) {
        setStatus(`写回取消：摇杆组配置错误 — ${errs.join("；")}`, false);
        return false;
      }
    }

    // 随机触发器校验（后端 400 同款前置阻断）：候选 ≥2、信号名非空、权重 ≥0、
    // 参数模式字段完整、目标引用有效（物品在场景 / rt 节点在文档且非自身）。
    {
      const errs: string[] = [];
      const linkIds = new Set(S.randomTriggers.map((l) => l.id));
      for (const rt of S.randomTriggers) {
        let valid = 0;
        for (const [i, e] of (rt.entries ?? []).entries()) {
          const label = `随机触发器 #${i + 1}`;
          if (!e.trigger?.trim()) {
            errs.push(`${label}：信号名为空`);
            continue;
          }
          if (!(e.weight >= 0)) {
            errs.push(`${label}：权重不能为负`);
            continue;
          }
          const ref = e.targetRef ?? "";
          if (ref.startsWith("rt:")) {
            const targetId = ref.slice(3);
            if (targetId === rt.id) errs.push(`${label}：目标不能指向自身节点`);
            else if (!linkIds.has(targetId)) errs.push(`${label}：目标随机触发器节点不存在（已删？）`);
          } else if (ref.startsWith("u:")) {
            if (!S.items.some((it) => it.instanceId === ref)) errs.push(`${label}：目标物品不在场景中`);
          } else if (ref && !ref.startsWith("new:")) {
            errs.push(`${label}：目标引用格式非法（应为空 / u: / new: / rt: 前缀）`);
          }
          const p = e.param;
          if (p && p.mode !== 0) {
            if (p.mode === 1 && !p.fixedValue?.trim()) errs.push(`${label}：固定参数值为空`);
            if (p.mode === 2 && !(p.candidates ?? []).some((c) => c?.trim())) {
              errs.push(`${label}：候选列表为空（至少 1 个非空候选）`);
            }
            if (p.mode === 3) {
              const len = p.stringLength ?? 4;
              if (len < 1 || len > 64) errs.push(`${label}：随机字符串长度须在 1~64`);
              if (p.charset && p.charset.length < 2) errs.push(`${label}：字符集至少 2 个字符`);
            }
            if (p.mode === 4) {
              const d = p.digits ?? 1;
              if (d < 1 || d > 9) errs.push(`${label}：随机数值位数须在 1~9`);
            }
            if (p.mode === 5) {
              if (p.minValue === p.maxValue) errs.push(`${label}：数值区间最小值与最大值相等`);
              const dec = p.decimals ?? 0;
              if (dec < 0 || dec > 6) errs.push(`${label}：小数位须在 0~6`);
            }
          }
          valid++;
        }
        if (valid < 2) errs.push(`随机触发器「${rt.id}」：有效候选不足 2 个（当前 ${valid}）`);
      }
      if (errs.length > 0) {
        setStatus(`写回取消：随机触发器配置错误 — ${errs.slice(0, 6).join("；")}${errs.length > 6 ? " 等" : ""}`, false);
        return false;
      }
    }

    if (!only || only === "items") syncMachineButtons();
    if (only) {
      const warnings = await saveLayout(buildDocument(only), S.freeSnapStep, false, only);
      const scopeNote =
        only === "items"
          ? "仅核心物品，未修改地板/背景/装饰"
          : only === "decor"
            ? "仅装饰，未修改物品/地板/背景"
            : "仅地板/背景，未修改物品/装饰";
      setStatus(applySaveStatus(`写回成功（${scopeNote}）：场景已自动落盘并重新加载`, warnings));
      S.history.clear();
      clearDirty();
      await loadScene(S.scenePath);
      return true;
    }

    // 写回强校验：普通食材箱（含背包，不含饮料/酱料机）必须配 1 种食材；
    // 随机食材箱：真实食材 ≥1 且候选（含空气）≥2（空气不算真实食材）。
    // 违规阻断写回并列出明细（后端同款兜底）。
    const wbViolations: string[] = [];
    const validCaps = new Set([1, 2, 4, 6, 9, 12, 16, 20, 25, 30]);
    for (const it of S.items) {
      if (stubKindOf(it) !== "WebBackpack" || !it.webBackpack) continue;
      const cap = normalizeWebBackpackCapacity(it.webBackpack.capacity);
      it.webBackpack.capacity = cap;
      if (!validCaps.has(cap)) wbViolations.push(`${itemLabel(it)}（容量无效）`);
      // 3.8.10 起取出恒 FIFO：旧场景里的 pickMode 一律归一（随机模式已移除）
      it.webBackpack.pickMode = "fifo";
      const fill = it.webBackpack.initialFillGuids?.length ?? 0;
      if (fill > cap) wbViolations.push(`${itemLabel(it)}（初始填充 ${fill} 超过容量 ${cap}）`);
    }
    if (wbViolations.length > 0) {
      setStatus(`写回被阻断，请先修复 ${wbViolations.length} 处：${wbViolations.join("、")}`, true);
      return false;
    }

    const violations: string[] = [];
    for (const it of S.items) {
      if (stubKindOf(it) !== "Dispenser" || !it.dispenser) continue;
      const pid = prefabIdFromPath(it.prefabAssetPath ?? "");
      if (
        pid === "dlc08_drink_machine" || pid === "dlc11_drink_dispenser" ||
        pid === "dlc08_condiment_dispenser" || pid === "dlc11_condiment_dispenser"
      )
        continue;
      const rndCount = it.dispenser.randomItemGuids?.length ?? 0;
      const airOn = (it.dispenser.airWeight ?? 0) >= 1;
      const isRandom = pid === "RandomDispenser" || rndCount > 0 || airOn;
      if (isRandom) {
        if (rndCount < 1)
          violations.push(`${itemLabel(it)}（随机食材箱至少 1 种真实食材，空气不算）`);
        else if (rndCount + (airOn ? 1 : 0) < 2)
          violations.push(`${itemLabel(it)}（随机食材箱候选（含空气）至少 2 种）`);
      } else if (!it.dispenser.spawnerItemPrefabGuid) {
        violations.push(`${itemLabel(it)}（普通食材箱未设置食材）`);
      }
    }
    if (violations.length > 0) {
      setStatus(`写回被阻断，请先修复 ${violations.length} 处：${violations.join("、")}`, true);
      return false;
    }

    // 老鼠偷食材强校验（后端同款兜底）：interval≥2s；三个偷取开关至少开一个
    // （全关 = 老鼠出洞永远空手而归，配置无意义）。
    const ratIssues: string[] = [];
    for (const it of S.items) {
      if (stubKindOf(it) !== "RatHeist" || !it.ratHeist) continue;
      const r = it.ratHeist;
      if (isFinite(r.interval ?? 20) && (r.interval ?? 20) < 2)
        ratIssues.push(`${itemLabel(it)}（出洞间隔至少 2 秒）`);
      if (!(r.stealRaw ?? true) && !r.stealPlated && !r.stealUtensil)
        ratIssues.push(`${itemLabel(it)}（原材料/盘子/锅具开关至少开一个）`);
    }
    if (ratIssues.length > 0) {
      setStatus(`写回被阻断，请先修复 ${ratIssues.length} 处：${ratIssues.join("、")}`, true);
      return false;
    }

    // 传送门方向强校验（后端同款兜底）：出口必须有效；「仅作为出口」的门必须被
    // 某扇入口门指向。空出口的传送门会在写回链里被降级成装饰件（宿主对空
    // exitPortal 会 NRE），所以一律拦在前面。
    const portalIssues: string[] = [];
    const portalItems = S.items.filter((it) => stubKindOf(it) === "Teleportal" || isTeleportalItem(it));
    const portalIds = new Set(portalItems.map((it) => it.instanceId));
    for (const it of portalItems) {
      const tp = it.teleportal;
      const exitId = tp?.exitPortalInstanceId;
      if (!exitId) {
        portalIssues.push(`${itemLabel(it)}（未设置出口）`);
        continue;
      }
      if (exitId === it.instanceId) {
        portalIssues.push(`${itemLabel(it)}（出口不能指向自己）`);
        continue;
      }
      if (!portalIds.has(exitId)) {
        portalIssues.push(`${itemLabel(it)}（出口指向的对象不是传送门）`);
        continue;
      }
      if (tp?.exitOnly && teleportalEntrancesOf(it).length === 0)
        portalIssues.push(`${itemLabel(it)}（标记为「仅作为出口」但没有入口门指向它）`);
    }
    if (portalIssues.length > 0) {
      setStatus(`写回被阻断，请先修复 ${portalIssues.length} 处传送门配置：${portalIssues.join("、")}`, true);
      return false;
    }

    const warnings = await saveLayout(buildDocument(""), S.freeSnapStep, S.autoWalkable, "");
    const bounds = computeLevelBounds();
    if (bounds && S.autoKillPlane) {
      try {
        await setKillPlaneBounds(S.scenePath, bounds.cx, bounds.cz, bounds.sx, bounds.sz);
      } catch (kpErr) {
        markDirty();
        setStatus(`部分写回失败：布局已写回，但坠落区配置失败（${(kpErr as Error).message}）；修改仍标记为未保存，请修复后重试`, false);
        return false;
      }
    }
    const walkNote = S.autoWalkable ? "，可行走碰撞体已按地板重新生成（地板间空隙=坠落坑）" : "";
    const killNote = bounds && S.autoKillPlane ? "，坠落区已覆盖整关" : "";
    setStatus(applySaveStatus(`写回成功${walkNote}${killNote}；场景已自动落盘并重新加载`, warnings));
    S.history.clear();
    clearDirty();
    await loadScene(S.scenePath);
    return true;
  } catch (e) {
    setStatus((e as Error).message, false);
    return false;
  } finally {
    hideBusy();
  }
}

/** 同步布局弹窗的关卡列表缓存（会话级：切回已看过的关卡集不重复请求）。 */
const syncDialogLevelsCache = new Map<string, LevelSummary[]>();

export async function openSyncLayoutDialog(): Promise<void> {
  if (!S.scenePath) {
    setStatus("请先选择场景", false);
    return;
  }
  showBusy("读取关卡集列表…");
  let sets: LevelSetInfo[] = [];
  try {
    sets = await fetchSets();
  } catch (e) {
    setStatus((e as Error).message, false);
    return;
  } finally {
    hideBusy();
  }
  if (!sets.length) {
    setStatus("没有其他可同步的场景", false);
    return;
  }
  const currentSet = levelSetFromScenePath(S.scenePath);
  const defaultSet = sets.some((s) => s.setName === currentSet) ? currentSet : sets[0].setName;
  const setOpts = sets
    .map((s) => {
      const label = s.levelSetNameZH || s.levelSetName || s.setName;
      return `<option value="${escHtml(s.setName)}"${s.setName === defaultSet ? " selected" : ""}>${escHtml(label)} [${escHtml(s.setName)}]</option>`;
    })
    .join("");
  openModal(
    "同步其他关卡的布局",
    `<label class="m-field">来源关卡集<select id="sync-set">${setOpts}</select></label>
     <div class="modal-scroll sync-level-scroll"><div class="sync-level-grid" id="sync-level-grid"><p class="muted">加载关卡中…</p></div></div>
     <p class="modal-hint" style="color:#f28b82">将把所选关卡的<b>道具、地板与背景</b>复制到当前图，<b>覆盖当前图的全部内容</b>。仅修改前端数据（写回 Unity 后才落盘），可用 Ctrl+Z 撤回一次。</p>`,
    `${cancelBtnHtml()}${modalBtnHtml("覆盖并同步", "modal-btn danger", { "data-ok": "" })}`,
    { panelClass: "wide sync-layout", closeOnBackdrop: false }
  );
  const okBtn = document.querySelector<HTMLButtonElement>("[data-ok]");
  let selectedPath = "";
  const updateOk = (): void => {
    if (okBtn) okBtn.disabled = !selectedPath;
  };
  updateOk();
  document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
  okBtn?.addEventListener("click", () => {
    if (!selectedPath) return;
    // 确认执行：关全部（含可能压栈的「工具与历史」父弹窗），别挡住画布看同步结果。
    closeAllModals();
    void syncLayoutFromScene(selectedPath);
  });
  const grid = document.getElementById("sync-level-grid")!;
  const renderGrid = (levels: LevelSummary[]): void => {
    selectedPath = "";
    updateOk();
    if (!levels.length) {
      grid.innerHTML = '<p class="muted">该关卡集暂无关卡</p>';
      return;
    }
    grid.innerHTML = levels
      .map((lv, idx) => {
        const id = lv.dataDir.split("/").pop() || `level${idx}`;
        const title = lv.levelNameZH || lv.levelName || id;
        const enName = lv.levelNameZH && lv.levelName ? lv.levelName : "";
        const shot = lv.screenshotPath ? imageFloorUrl(lv.screenshotPath) : "";
        const isCurrent = lv.sceneAssetPath === S.scenePath;
        const unusable = isCurrent || !lv.hasScene;
        const badge = isCurrent
          ? '<span class="m-badge">当前关卡</span>'
          : lv.hasScene
            ? '<span class="m-badge ok">场景</span>'
            : '<span class="m-badge warn">缺场景</span>';
        return `
        <div class="m-card sync-level-item${unusable ? " disabled" : ""}" data-path="${escHtml(lv.sceneAssetPath)}"${unusable ? ' aria-disabled="true"' : ""}>
          <div class="m-level-shot${shot ? "" : " empty"}">
            ${shot ? `<img src="${escHtml(shot)}" alt="截图" loading="lazy">` : '<span class="muted">无截图</span>'}
          </div>
          <div class="sync-level-body">
            <h3 title="${escHtml(title)}">${escHtml(title)}${enName ? ` <span class="muted">(${escHtml(enName)})</span>` : ""}</h3>
            <div class="m-meta">
              ${badge}
              <span class="muted">第 ${idx + 1} 关 · ${escHtml(lv.sceneName)} · ${escHtml(id)}</span>
            </div>
          </div>
        </div>`;
      })
      .join("");
    grid.querySelectorAll<HTMLElement>(".sync-level-item").forEach((card) => {
      if (card.classList.contains("disabled")) return;
      card.addEventListener("click", () => {
        grid.querySelectorAll(".sync-level-item.selected").forEach((c) => c.classList.remove("selected"));
        card.classList.add("selected");
        selectedPath = card.dataset.path ?? "";
        updateOk();
      });
    });
  };
  const loadLevels = async (setName: string): Promise<void> => {
    const cached = syncDialogLevelsCache.get(setName);
    if (cached) {
      renderGrid(cached);
      return;
    }
    grid.innerHTML = '<p class="muted">加载关卡中…</p>';
    try {
      const levels = await fetchLevels(setName);
      syncDialogLevelsCache.set(setName, levels);
      // 弹窗可能已关闭（grid 随之离树）：晚到的响应直接丢弃。
      if (!grid.isConnected) return;
      renderGrid(levels);
    } catch (e) {
      if (!grid.isConnected) return;
      selectedPath = "";
      updateOk();
      grid.innerHTML = `<p class="muted" style="color:#f28b82">读取失败：${escHtml((e as Error).message)}</p>`;
    }
  };
  document.getElementById("sync-set")?.addEventListener("change", (ev) => {
    void loadLevels((ev.target as HTMLSelectElement).value);
  });
  await loadLevels(defaultSet);
}

export async function syncLayoutFromScene(otherPath: string): Promise<void> {
  showBusy("读取来源场景布局…");
  try {
    const doc = await fetchLayout(otherPath);
    pushHistory();
    const keepPlayers = S.items.filter(isPlayerItem);
    const idMap = new Map<string, string>();
    S.items = doc.items
      .filter((raw) => prefabIdFromPath(raw.prefabAssetPath) !== "Player")
      .filter((raw) => !(raw.stubKind === "Collision" && raw.airWall !== true))
      .map((raw) => {
        const it = enrichItem(JSON.parse(JSON.stringify(raw)) as LayoutItem, newEditorKey());
        const nextId = `new:sync:${uuid()}`;
        if (raw.instanceId) idMap.set(raw.instanceId, nextId);
        it.instanceId = nextId;
        it.hierarchyPath = nextId;
        return it;
      });
    S.items.push(...keepPlayers);
    for (const it of S.items) {
      const exitId = it.teleportal?.exitPortalInstanceId;
      if (exitId && idMap.has(exitId) && it.teleportal) {
        it.teleportal.exitPortalInstanceId = idMap.get(exitId)!;
      }
      const prId = it.servingStation?.plateReturnInstanceId;
      if (prId && idMap.has(prId) && it.servingStation) {
        it.servingStation.plateReturnInstanceId = idMap.get(prId)!;
      }
      // Remap one-to-many return bindings.
      if (it.servingStation?.plateReturnInstanceIds) {
        it.servingStation.plateReturnInstanceIds = it.servingStation.plateReturnInstanceIds.map(
          (id) => (idMap.has(id) ? idMap.get(id)! : id)
        );
        it.servingStation.plateReturnInstanceId = it.servingStation.plateReturnInstanceIds[0] ?? "";
      }
    }
    S.floors = (doc.floors ?? []).map((raw) => {
      const f = enrichFloor(JSON.parse(JSON.stringify(raw)) as FloorObject, newEditorKey());
      f.instanceId = `new:floor:${uuid()}`;
      f.hierarchyPath = f.instanceId;
      return f;
    });
    mergeRaftItemsIntoFloors();
    mergeThemedItemsIntoFloors();
    clearSelection();
    clearFloorSelection();
    hideDetail();
    hideContextMenu();
    markDirty();
    draw();
    setStatus(
      `已同步 ${S.items.length} 个道具、${S.floors.length} 块地板（覆盖当前图，写回 Unity 后生效，可 Ctrl+Z 撤回）`
    );
  } catch (e) {
    setStatus((e as Error).message, false);
  } finally {
    hideBusy();
  }
}

let bridgeWatchSuspended = false;

/** 暂停桥接健康探测。导出关卡集（Build AssetBundles）会阻塞 Unity 主线程泵数分钟，
 *  期间 /api/health 得不到响应，探测会误报“后台服务已停止”；长任务前挂起、结束后恢复。 */
export function suspendBridgeWatch(): void {
  bridgeWatchSuspended = true;
}

export function resumeBridgeWatch(): void {
  bridgeWatchSuspended = false;
  S.bridgeWasUp = true;
  S.bridgeFailCount = 0;
  S.bridgeStopAlerted = false;
}

export function startBridgeWatch() {
  S.bridgeWasUp = true;
  S.bridgeStopAlerted = false;
  S.bridgeFailCount = 0;
  window.setInterval(async () => {
    if (bridgeWatchSuspended) return;
    const up = await fetchHealth();
    if (up) {
      if (S.bridgeStopAlerted) {
        setStatusTagged("已重新连接 Unity", true, "bridge");
      }
      S.bridgeFailCount = 0;
      S.bridgeStopAlerted = false;
    } else if (S.bridgeWasUp) {
      S.bridgeFailCount++;
      if (S.bridgeFailCount >= 3 && !S.bridgeStopAlerted) {
        S.bridgeStopAlerted = true;
        showBridgeStoppedModal();
        setStatusTagged("未连接 Unity（后台服务已停止）", false, "bridge");
      }
    }
    S.bridgeWasUp = up;
  }, 3000);
}

export function showBridgeStoppedModal() {
  // 桥断开属于全局接管：清掉弹窗栈（含一切父子弹窗）后独占屏幕。
  closeAllModals();
  openModal(
    "后台服务已停止",
    `<p>Layout Editor 的后台 Bridge 服务已断开。</p>
     <p>最常见的原因是 <b>Unity 进入了 Play 模式</b>（Play 时编辑器服务会暂停），也可能是服务被手动停止。</p>
     <p>请退出 Play 模式后，在 Unity <b>Tools → Layout Editor → Start Server</b> 重新启动，然后刷新本页。</p>`,
    `${primaryBtnHtml("知道了")}`
  );
  document.querySelector("[data-ok]")?.addEventListener("click", closeModal);
}

export function confirmLeaveIfDirty(action: () => void): void {
  if (!S.dirty) {
    action();
    return;
  }
  openModal(
    "有未保存的修改",
    `<p>当前关卡的布局修改尚未写回 Unity，离开后修改将丢失。</p>`,
    `${cancelBtnHtml()}${modalBtnHtml("直接离开", "modal-btn danger", { "data-leave": "" })}
     ${modalBtnHtml("写回并离开", "modal-btn primary", { "data-save": "" })}`
  );
  document.querySelector("[data-cancel]")?.addEventListener("click", () => {
    closeModal();
    selectSceneInDropdowns(S.scenePath);
  });
  document.querySelector("[data-leave]")?.addEventListener("click", () => {
    closeModal();
    action();
  });
  document.querySelector("[data-save]")?.addEventListener("click", () => {
    closeModal();
    void saveToUnity().then((ok) => {
      if (ok) action();
      else selectSceneInDropdowns(S.scenePath);
    });
  });
}

export function warnIfBridgeOutdated(health: import("../api").HealthInfo, catalogSchemaVersion: number) {
  if (!health.ok) return;
  const reasons: string[] = [];
  if ((health.schemaVersion ?? 1) < catalogSchemaVersion)
    reasons.push(`桥接版本 v${health.schemaVersion ?? 1} < 资源目录 v${catalogSchemaVersion}`);
  if (health.knowledgeLoaded === false) reasons.push("缺少 recipe-knowledge.json");
  if (health.dictionaryLoaded === false) reasons.push("缺少 names-dictionary.json");
  if (reasons.length === 0) return;
  setStatus(
    `桥接端资源数据过旧（${reasons.join("；")}），请升级 Unity 工程中的 layout-editor 文件并重启 Bridge`,
    false
  );
}
