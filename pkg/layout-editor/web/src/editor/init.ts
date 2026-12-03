import {
  S,
  LayerKey,
  LayerVisibility,
  ViewMode,
  FloorSlabMode,
  DECOR_SOURCE_LIBS,
  type DecorSourceLib
} from "./state";
import { dom, ROUTE } from "./dom";
import { setStatus, setStatusTagged } from "./status";
import { loadQuestionMarks } from "./iconCaches";
import {
  loadCatalog,
  fetchHealth,
  fetchHealthInfo,
  fetchIngredients,
  fetchRecipeCatalog,
  fetchCounterAppearances,
  fetchCounter3dManifest,
  ensureCounterIconVersion,
  fetchSwitchMaterials,
  fetchLevelSets,
  fetchLevelRecipes,
  fetchLevelDetail
} from "../api";
import {
  warnIfBridgeOutdated,
  saveToUnity,
  loadScene,
  confirmLeaveIfDirty,
  openSyncLayoutDialog,
  restoreWriteBackSnapshot,
  startBridgeWatch,
  selectSceneInDropdowns
} from "./sceneIO";
import { ingredientGuidById, rebuildIngredientLookup } from "./catalog";
import { allDispenserPrefabIds, dispenserIngredientIds, utensilIntermediateRecipes } from "./recipeKnowledge";
import { buildPalette, decorSourceFilterButtonText, initPaletteGroupActions } from "./palette";
import { loadDecorPreviewManifest, preloadDecorPreviews } from "./decorPreviewCache";
import { setActiveCatalog, mergeCustomContentIntoCatalog } from "./customContentCatalog";
import { buildFloorPalette, refreshFloorHeightPanel, refreshAfterHeightFilterChange } from "./floorPalette";
import { recoverFloorsFromWalkableIfNeeded } from "./floors";
import { refreshSceneItemList } from "./panels";
import { refreshScopedSaveButton } from "./serialize";
import { scopedSaveMeta } from "./serialize";
import { partLevelActive, applyPartLevelEnable, openManageModal, renderPartBar } from "./partLevel";
import { closeModal } from "../modals";
import { markDirty } from "./historyOps";
import { syncDayLightForChefHeadlights } from "./lightsUtil";
import { openRecipesDialog } from "./ui/recipesDialogs";
import { requestTestLayout } from "./testLayout";
import { openUtensilManager } from "./ui/utensilManager";
import { openCounterSkinManager, ensureCounter3dLoaded } from "./ui/counterSkinManager";
import { openWebAssetsExportModal } from "./ui/webAssetsExportModal";
import { openCameraLightModal } from "./cameraLight";
import { initUnityPreview, applyUnityPreviewVisibility, refreshUnityPreview } from "./ui/unityPreview";
import { buildLightPalette } from "./lightPalette";
import {
  applyPanelCollapse,
  updatePanelTabButtons,
  renderRightPanel,
  initPanelResizer,
  initPaletteResizer,
  initLayerVisBulkButtons,
} from "./panels";
import {
  clearSelection,
  clearFloorSelection
} from "./selection";
import {
  hideDetail,
  hideContextMenu
} from "./ui/overlay";
import { initContextMenuDrag } from "./ui/contextMenuChrome";
import { initFloatingPanelDrag, pinCenteredBar } from "./ui/floatingPanelDrag";
import { draw } from "./render";
import { setupCanvas, resetOverlapMarqueePending } from "./input";
import { clearWorkstationOverlapAlert } from "./workstationOverlapAlert";
import { initCrossTabClipboardListener } from "./crossTabClipboard";
import { wireGridAlign, syncGridAlignUI } from "./gridAlign";
import {
  goManage,
  openConfigTabsModal,
  consumeLayoutAutoAction,
  openToolsHistoryModal
} from "../levels";
import {
  showBusy,
  hideBusy
} from "../busy";
import { wireNav } from "../nav";
import { navigateTo } from "../route";
import { prefabIdFromPath } from "./coords";
import type { Catalog, LevelDetail } from "../types";

function layoutThemeSignals(): import("../levels").ThemeSignals {
  const themes = new Set<string>();
  const itemIds = new Set<string>();
  for (const it of S.items) {
    const cat = S.catalogByGuid.get(it.prefabGuid);
    if (cat?.theme) themes.add(cat.theme);
    const id = cat?.id ?? prefabIdFromPath(it.prefabAssetPath);
    if (id) itemIds.add(id);
  }
  const raft = S.floors.some((f) => f.surfaceKind === "raft");
  const dt = S.deathInfo?.deathType;
  const deathTheme = dt === "water" ? "water" : dt === "goo" ? "goo" : "";
  return { themes, raft, deathTheme, itemIds };
}

/** Catalog cache so `setLayer` can rebuild the palette without re-fetching. */
let layoutCatalog: Catalog = {
  generatedAt: "",
  gridCellSize: 1,
  itemCount: 0,
  items: [],
  byCategory: {},
};

const LAYER_LABEL: Record<LayerKey, string> = {
  items: "核心层",
  decor: "装饰层",
  floor: "地板层",
  background: "背景层",
  anim: "动画层",
  lights: "灯光层",
};

/** Reflect S.layerVisibility of the current layer into the popover checkboxes.
 *  Background content (water/sky) is only operable on 🌊 背景层；地板层不叠显水面。 */
export function syncVisibilityPopover(): void {
  const vis = S.layerVisibility[S.currentLayer];
  const bgLocked = S.currentLayer !== "background";
  if (bgLocked) vis.background = false;
  document.querySelectorAll<HTMLInputElement>("#vis-popover input[data-vcat]").forEach((cb) => {
    const cat = cb.dataset.vcat as keyof LayerVisibility;
    if (cat === "background" && bgLocked) {
      cb.disabled = true;
      cb.checked = false;
    } else {
      cb.disabled = false;
      cb.checked = vis[cat];
    }
  });
  const title = document.querySelector(".vis-title");
  if (title) title.textContent = `${LAYER_LABEL[S.currentLayer]} · 显示内容：`;
  const note = document.querySelector(".vis-note");
  if (note) {
    note.textContent = bgLocked
      ? "背景 / 水面（含木筏水流）仅在 🌊 背景层显示与操作；关闭的类别不显示、也不可点选"
      : "关闭的类别将不显示、也不可点选（仅影响当前层）";
  }
}

/** 全部装饰 guid（去重）：用于后台预热左侧卡片大图到浏览器缓存。 */
function decorPreviewGuids(): string[] {
  const seen = new Set<string>();
  for (const it of S.catalogByGuid.values()) {
    if (it.layoutTier === "decor" && it.guid) seen.add(it.guid);
  }
  return [...seen];
}

let decorPreloadTimer = 0;
function scheduleDecorPreviewPreload(delayMs = 1200): void {
  if (S.decorPreviewSize === "none") return;
  if (decorPreloadTimer) window.clearTimeout(decorPreloadTimer);
  decorPreloadTimer = window.setTimeout(() => {
    decorPreloadTimer = 0;
    if (S.decorPreviewSize === "none") return;
    preloadDecorPreviews(decorPreviewGuids());
  }, delayMs);
}

/** 将 S 中的视图/行为开关同步到「显示配置」弹出层（打开面板时调用）。 */
function syncViewConfigPopover(): void {
  const set = (id: string, checked: boolean) => {
    const el = document.getElementById(id) as HTMLInputElement | null;
    if (el) el.checked = checked;
  };
  set("snap-grid", S.snapEnabled);
  set("show-grid", S.showGrid);
  set("counter-skin-paint", S.counterSkinPaint);
  set("show-camera-fov", S.showCameraFov);
  set("show-scene-lights", S.showSceneLights);
  set("show-unity-preview", S.showUnityPreview);
  set("show-coords", S.showCoords);
  set("allow-ws-overlap", S.allowWorkstationOverlap);
  set("chk-auto-intermediates", S.autoIntermediates);
}

function wireViewConfigPopover(): void {
  const btn = document.getElementById("btn-view-config");
  const pop = document.getElementById("view-config-popover");
  const visPop = document.getElementById("vis-popover");
  btn?.addEventListener("click", (e) => {
    e.stopPropagation();
    visPop?.classList.add("hidden");
    const opening = pop?.classList.contains("hidden");
    pop?.classList.toggle("hidden");
    if (opening) syncViewConfigPopover();
    btn.classList.toggle("active", opening === true);
  });
  document.addEventListener("mousedown", (e) => {
    if (
      pop &&
      !pop.classList.contains("hidden") &&
      !pop.contains(e.target as Node) &&
      e.target !== btn
    ) {
      pop.classList.add("hidden");
      btn?.classList.remove("active");
    }
  });
}

function wireVisibilityPopover(): void {
  const btn = document.getElementById("btn-visibility");
  const pop = document.getElementById("vis-popover");
  const configPop = document.getElementById("view-config-popover");
  const configBtn = document.getElementById("btn-view-config");
  btn?.addEventListener("click", (e) => {
    e.stopPropagation();
    configPop?.classList.add("hidden");
    configBtn?.classList.remove("active");
    pop?.classList.toggle("hidden");
    syncVisibilityPopover();
  });
  document.addEventListener("mousedown", (e) => {
    if (pop && !pop.classList.contains("hidden") && !pop.contains(e.target as Node) && e.target !== btn) {
      pop.classList.add("hidden");
    }
  });
  pop?.querySelectorAll<HTMLInputElement>("input[data-vcat]").forEach((cb) => {
    cb.addEventListener("change", () => {
      if (cb.disabled) return;
      const cat = cb.dataset.vcat as keyof LayerVisibility;
      S.layerVisibility[S.currentLayer][cat] = cb.checked;
      draw();
    });
  });
}

/** 高度过滤悬浮面板（画布左下角）：唤醒按钮在地板/核心/装饰层可用，
 *  面板按 S.floorHeightPanelOpen 展开/收起；过滤激活时按钮高亮提示。 */
export function syncFloorHeightUI(layer = S.currentLayer): void {
  const toggle = document.getElementById("fhf-toggle");
  const panel = document.getElementById("floor-height-filter");
  const applies = layer === "floor" || layer === "items" || layer === "decor";
  if (toggle) {
    toggle.classList.toggle("hidden", !applies);
    toggle.classList.toggle("active", S.floorHeight.min != null);
  }
  if (panel) panel.classList.toggle("hidden", !(applies && S.floorHeightPanelOpen));
  if (applies) refreshFloorHeightPanel();
}

/** 视图模式切换：2D 俯视画布 ↔ 3D 立体视口。
 *
 *  平滑切换的要点：两个视口共享同一份 S，所以选择集 / 图层 / 高度过滤 / 历史
 *  全部天然保留；只需把视野（2D 的 pan/scale ↔ 3D 的注视点+视距）互相承接。
 *  three.js 走动态 import，2D 用户永远不会下载那 600KB。 */
export async function setViewMode(mode: ViewMode): Promise<void> {
  if (mode === S.viewMode) return;
  S.viewMode = mode;
  localStorage.setItem("viewMode", mode);
  document.querySelectorAll(".view-tab").forEach((b) =>
    b.classList.toggle("active", (b as HTMLElement).dataset.view === mode)
  );
  document.body.classList.toggle("view-3d", mode === "3d");
  dom.canvas.classList.toggle("hidden", mode === "3d");
  dom.canvas3d.classList.toggle("hidden", mode !== "3d");
  // 切换会中断进行中的拖拽/框选，先归零避免状态残留。
  S.marqueeing = false;
  S.dragItemKey = null;
  S.dragFloorKey = null;
  S.panning = false;
  hideContextMenu();
  hideDetail();

  if (mode === "3d") {
    const mod = await import("./scene3d");
    mod.mountScene3D();
  } else {
    const mod = await import("./scene3d");
    mod.unmountScene3D();
  }
  draw();
}

/** Programmatic layer switch (used by the layer tabs and the anim-layer wizards). */
export function setLayer(layer: LayerKey): void {
  // 分 P：背景层仅基础层可编辑（背景全程常驻，不随 P 替换）。
  if (layer === "background" && partLevelActive() && S.currentPart !== "base") {
    setStatus("背景层仅基础层可编辑——请先在「🔀 分 P」切换到基础层", false);
    return;
  }
  if (layer === S.currentLayer) return;
  clearWorkstationOverlapAlert();
  S.currentLayer = layer;
  document.querySelectorAll(".layer-tab").forEach((b) =>
    b.classList.toggle("active", (b as HTMLElement).dataset.layer === layer)
  );
  refreshScopedSaveButton();
  applyPanelCollapse();
  clearSelection();
  clearFloorSelection();
  S.marqueeing = false;
  resetOverlapMarqueePending();
  hideDetail();
  hideContextMenu();
  S.pendingNewFloor = false;
  S.pendingNewFloorCat = null;
  S.pendingNewAirFloor = false;
  dom.canvas.style.cursor = "";
  S.selectedWaypointId = null;
  S.expandedMemberId = null;
  // Leaving the move layer cancels any member/waypoint pick mode.
  if (layer !== "anim") {
    S.animMode = "none";
  }
  if (layer === "lights") {
    S.pendingNewLightType = null;
    if (!S.selectedLightPath && S.lights.length > 0) {
      S.selectedLightPath = S.lights[0].hierarchyPath;
    }
  }
  if (layer === "anim") S.activeRightTab = "anim";
  updatePanelTabButtons();
  syncVisibilityPopover();
  syncGridAlignUI(layer);
  const searchEl = document.getElementById("palette-search") as HTMLInputElement;
  const sizeEl = document.getElementById("decor-size-filter") as HTMLSelectElement;
  if (sizeEl) sizeEl.classList.toggle("hidden", layer !== "decor");
  const groupModeEl = document.getElementById("palette-group-mode") as HTMLSelectElement;
  if (groupModeEl) {
    groupModeEl.classList.toggle("hidden", layer !== "decor");
    if (layer === "decor") groupModeEl.value = S.paletteGroupMode;
  }
  const previewSizeEl = document.getElementById("decor-preview-size") as HTMLSelectElement;
  if (previewSizeEl) {
    previewSizeEl.classList.toggle("hidden", layer !== "decor");
    previewSizeEl.value = S.decorPreviewSize;
  }
  const sourceFilterEl = document.getElementById("decor-source-filter");
  if (sourceFilterEl) {
    sourceFilterEl.classList.toggle("hidden", layer !== "decor");
    if (layer !== "decor") document.getElementById("decor-source-pop")?.classList.add("hidden");
  }
  const filterRowEl = document.getElementById("palette-filter-row");
  if (filterRowEl) filterRowEl.classList.toggle("hidden", layer !== "decor");
  const groupActionsEl = document.getElementById("palette-group-actions");
  if (groupActionsEl) groupActionsEl.classList.toggle("hidden", layer === "anim" || layer === "lights");
  syncFloorHeightUI(layer);
  if (layer === "floor") {
    const recovered = recoverFloorsFromWalkableIfNeeded();
    if (recovered > 0) {
      S.sceneItemListSig = "";
      refreshSceneItemList();
      setStatus(
        `已从 ${recovered} 个可行走区恢复 ${recovered} 块编辑用地板块（原 floors[] 为空，可 Ctrl+Z 撤回；写回 Unity 可持久化）`
      );
    }
    searchEl.placeholder = "搜索木筏 / 地板…";
    buildFloorPalette(searchEl.value, "floor");
  } else if (layer === "background") {
    searchEl.placeholder = "搜索背景 / 水面 / 环境…";
    buildFloorPalette(searchEl.value, "background");
  } else if (layer === "anim") {
    searchEl.placeholder = "动画层：管理可移动物品组";
    dom.paletteCats.innerHTML = "";
  } else if (layer === "lights") {
    searchEl.placeholder = "灯光层";
    buildLightPalette();
  } else if (layer === "decor") {
    searchEl.placeholder = "搜索装饰…";
    buildPalette(layoutCatalog, searchEl.value);
  } else {
    searchEl.placeholder = "搜索核心物品…";
    buildPalette(layoutCatalog, searchEl.value);
  }
  draw();
}

/** 分配器白名单自检（食材目录加载后跑一次）：把「机器可输出食材 id 清单」逐个解析成
 *  guid，一个都解析不到就报警。
 *
 *  2026-09-15 事故：后端 IngredientCatalogId 改取小写 prefabName（DLC08_Drink01→drink01）
 *  后，饮料机/汽水机/酱料机的白名单与目录 id 全部错开，选择弹窗静默变成空列表、
 *  「机器+开关」组合也不写默认输出，拖了很久才发现 —— 这里出声就能当场定位。 */
function auditDispenserWhitelists(): void {
  if (S.ingredientsCache.length === 0) return; // 目录没加载出来，不误报
  for (const pid of allDispenserPrefabIds()) {
    const ids = dispenserIngredientIds(pid) ?? [];
    const missing = ids.filter((id) => !ingredientGuidById(id));
    if (ids.length > 0 && missing.length === ids.length) {
      console.warn(
        `[dispenser] ${pid} 的可输出食材白名单全部失效（${ids.join(", ")}）——` +
          "选择弹窗将退化为全食材可选，请更新 recipeKnowledge 的机器食材清单。"
      );
    }
  }
}

export async function init() {
  const ok = await fetchHealth();
  const healthInfo = await fetchHealthInfo().catch(() => ({ ok: false, recipeApi: false }));
  const bridgeMsg = ok
    ? healthInfo.recipeApi
      ? "已连接 Unity（含菜谱 API）"
      : "已连接 Unity（请重启 Bridge 以使用菜谱）"
    : "未连接 Unity（请先启动 Bridge）";
  if (ok) setStatusTagged(bridgeMsg, true, "bridge");
  else setStatusTagged(bridgeMsg, false, "bridge");

  const catalog = await loadCatalog();
  warnIfBridgeOutdated(healthInfo, catalog.schemaVersion ?? 1);
  layoutCatalog = catalog;
  setActiveCatalog(catalog);
  for (const it of catalog.items) S.catalogByGuid.set(it.guid, it);
  // id → 目录条目（跳过 custom_web/custom_ingredients 拷贝路径），供按 prefab id 回退解析。
  for (const it of catalog.items) {
    if (/\/custom_(web|ingredients)\//.test(it.assetPath)) continue;
    if (!S.catalogById.has(it.id)) S.catalogById.set(it.id, it);
  }
  if (ROUTE.setId) await mergeCustomContentIntoCatalog(catalog, ROUTE.setId);
  // 装饰缩略图清单（缺失时静默回退到直接 guid URL；不阻塞主流程太久）。
  await loadDecorPreviewManifest();
  scheduleDecorPreviewPreload(600);
  S.ingredientsCache = await fetchIngredients().catch(() => []);
  rebuildIngredientLookup();
  auditDispenserWhitelists();
  // 随机食材箱问号图标样式（异步，画布在其就绪后自动重绘）
  loadQuestionMarks();
  S.intermediatesCache = await fetchRecipeCatalog("")
    .then((r) => utensilIntermediateRecipes(r))
    .catch(() => []);
  S.counterAppearances = await fetchCounterAppearances().catch(() => null);
  S.switchMaterialsCache = await fetchSwitchMaterials().catch(() => []);
  // 3D 资产不阻塞启动；桥离线/未导出时静默为 null（画布回退主色、隐藏 3D 预览按钮）
  void fetchCounter3dManifest()
    .then((m) => {
      S.counter3d = m;
      draw();
    })
    .catch(() => {});
  void ensureCounterIconVersion();
  buildPalette(catalog, "");

  const scenes = await fetchLevelSets().catch(() => []);
  S.sceneListCache = scenes;
  const setSelect = document.getElementById("set-select") as HTMLSelectElement;

  const setNames = [...new Set(scenes.map((s) => s.levelSet))].sort();
  setSelect.innerHTML = '<option value="">— 选择关卡集 —</option>';
  for (const name of setNames) {
    const opt = document.createElement("option");
    opt.value = name;
    opt.textContent = name;
    setSelect.appendChild(opt);
  }

  function populateSceneSelect(setName: string): void {
    const filtered = scenes.filter((s) => s.levelSet === setName);
    dom.sceneSelect.innerHTML = '<option value="">— 选择关卡 —</option>';
    for (const s of filtered) {
      const opt = document.createElement("option");
      opt.value = s.assetPath;
      opt.textContent = s.sceneName;
      dom.sceneSelect.appendChild(opt);
    }
  }

  setSelect.addEventListener("change", () => {
    const setName = setSelect.value;
    populateSceneSelect(setName);
    dom.sceneSelect.value = "";
  });

  dom.sceneSelect.addEventListener("change", () => {
    const target = dom.sceneSelect.value;
    if (!target || target === S.scenePath) return;
    confirmLeaveIfDirty(() => void loadScene(target));
  });

  document.getElementById("palette-search")!.addEventListener("input", (e) => {
    const q = (e.target as HTMLInputElement).value;
    if (S.currentLayer === "anim" || S.currentLayer === "lights") return;
    if (S.currentLayer === "floor") buildFloorPalette(q, "floor");
    else if (S.currentLayer === "background") buildFloorPalette(q, "background");
    else buildPalette(catalog, q);
  });

  document.getElementById("decor-size-filter")?.addEventListener("change", (e) => {
    const v = (e.target as HTMLSelectElement).value;
    S.decorSizeFilter = v as typeof S.decorSizeFilter;
    if (S.currentLayer === "decor") {
      buildPalette(catalog, (document.getElementById("palette-search") as HTMLInputElement).value);
    }
  });

  const sourceRoot = document.getElementById("decor-source-filter");
  const sourceBtn = document.getElementById("decor-source-btn");
  const sourcePop = document.getElementById("decor-source-pop");
  const syncSourceFilterUi = () => {
    if (sourceBtn) {
      sourceBtn.textContent = decorSourceFilterButtonText(S.decorSourceFilter);
      sourceBtn.setAttribute("aria-expanded", sourcePop && !sourcePop.classList.contains("hidden") ? "true" : "false");
    }
    sourcePop?.querySelectorAll<HTMLInputElement>('input[type="checkbox"]').forEach((box) => {
      box.checked = (S.decorSourceFilter as readonly string[]).indexOf(box.value) >= 0;
    });
  };
  syncSourceFilterUi();
  const applySourceFilter = (next: string[]) => {
    const allow = new Set<string>(DECOR_SOURCE_LIBS);
    S.decorSourceFilter = next.filter((id): id is DecorSourceLib => allow.has(id));
    try {
      localStorage.setItem("decorSourceFilter", JSON.stringify(S.decorSourceFilter));
    } catch {
      /* ignore */
    }
    syncSourceFilterUi();
    if (S.currentLayer === "decor") {
      buildPalette(catalog, (document.getElementById("palette-search") as HTMLInputElement).value);
    }
  };
  sourceBtn?.addEventListener("click", () => {
    sourcePop?.classList.toggle("hidden");
    syncSourceFilterUi();
  });
  document.getElementById("decor-source-all")?.addEventListener("click", () => applySourceFilter([]));
  sourcePop?.querySelectorAll<HTMLInputElement>('input[type="checkbox"]').forEach((box) => {
    box.addEventListener("change", () => {
      const picked = Array.from(sourcePop.querySelectorAll<HTMLInputElement>('input[type="checkbox"]:checked')).map((el) => el.value);
      applySourceFilter(picked);
    });
  });
  document.addEventListener("click", (e) => {
    if (!sourceRoot || !sourcePop || sourcePop.classList.contains("hidden")) return;
    if (sourceRoot.contains(e.target as Node)) return;
    sourcePop.classList.add("hidden");
    syncSourceFilterUi();
  });

  // 装饰层分组方式：主题（DLC/场景）/ 类型（建筑构件…）/ 用途（铺地…）
  document.getElementById("palette-group-mode")?.addEventListener("change", (e) => {
    const v = (e.target as HTMLSelectElement).value;
    S.paletteGroupMode = v as typeof S.paletteGroupMode;
    if (S.currentLayer === "decor") {
      buildPalette(catalog, (document.getElementById("palette-search") as HTMLInputElement).value);
    }
  });

  // ── 地板高度过滤：层厚 / 自由区间双滑块（同一条轨道双滑头）/ 全部 / 唤醒按钮 ──
  document.getElementById("fhf-toggle")?.addEventListener("click", () => {
    S.floorHeightPanelOpen = !S.floorHeightPanelOpen;
    syncFloorHeightUI();
  });
  document.getElementById("fhf-thickness")?.addEventListener("change", (e) => {
    const v = parseFloat((e.target as HTMLInputElement).value);
    if (!Number.isFinite(v) || v < 0.05 || v > 2) return;
    S.floorHeight.thickness = Math.round(v * 100) / 100;
    refreshAfterHeightFilterChange();
  });
  const bindHeightSlider = (id: "fhf-min" | "fhf-max") => {
    document.getElementById(id)?.addEventListener("input", () => {
      const minEl = document.getElementById("fhf-min") as HTMLInputElement;
      const maxEl = document.getElementById("fhf-max") as HTMLInputElement;
      if (!minEl || !maxEl) return;
      let lo = parseFloat(minEl.value);
      let hi = parseFloat(maxEl.value);
      if (!Number.isFinite(lo) || !Number.isFinite(hi)) return;
      if (lo > hi) {
        // 交叉拖动时把另一头吸过来，保持 min <= max。
        if (id === "fhf-min") { hi = lo; maxEl.value = String(lo); }
        else { lo = hi; minEl.value = String(hi); }
      }
      S.floorHeight.min = lo;
      S.floorHeight.max = hi;
      refreshAfterHeightFilterChange();
      syncFloorHeightUI();
    });
  };
  bindHeightSlider("fhf-min");
  bindHeightSlider("fhf-max");
  document.getElementById("fhf-reset")?.addEventListener("click", () => {
    S.floorHeight.min = null;
    S.floorHeight.max = null;
    refreshAfterHeightFilterChange();
    syncFloorHeightUI();
  });

  document.getElementById("btn-reload")!.addEventListener("click", () => {
    if (S.scenePath) confirmLeaveIfDirty(() => void loadScene(S.scenePath));
  });

  document.getElementById("btn-save")!.addEventListener("click", () => void saveToUnity(""));
  document.getElementById("btn-save-items")!.addEventListener("click", () => void saveToUnity(scopedSaveMeta().scope));
  refreshScopedSaveButton();

  document.getElementById("btn-collapse-palette")!.addEventListener("click", () => {
    S.paletteCollapsed = !S.paletteCollapsed;
    localStorage.setItem("paletteCollapsed", S.paletteCollapsed ? "1" : "0");
    applyPanelCollapse();
    draw();
  });
  document.getElementById("btn-collapse-items")!.addEventListener("click", () => {
    S.itemsPanelCollapsed = !S.itemsPanelCollapsed;
    localStorage.setItem("itemsPanelCollapsed", S.itemsPanelCollapsed ? "1" : "0");
    applyPanelCollapse();
    draw();
  });
  applyPanelCollapse();

  document.getElementById("btn-recipes")!.addEventListener("click", () => void openRecipesDialog());
  document.getElementById("btn-utensils")!.addEventListener("click", () => openUtensilManager());
  document.getElementById("btn-counters")!.addEventListener("click", () => openCounterSkinManager());
  document.getElementById("btn-web-assets-export")!.addEventListener("click", () => openWebAssetsExportModal());
  document.getElementById("btn-camera-light")!.addEventListener("click", () => openCameraLightModal());
  document.getElementById("chk-auto-intermediates")!.addEventListener("change", (e) => {
    S.autoIntermediates = (e.target as HTMLInputElement).checked;
  });

  const withLevelDetail = async (fn: (detail: LevelDetail) => void | Promise<void>) => {
    if (!S.scenePath) {
      setStatus("请先选择场景", false);
      return;
    }
    try {
      showBusy("加载关卡信息…");
      const level = await fetchLevelRecipes(S.scenePath);
      if (!level.levelInfoAssetPath) {
        setStatus("未找到该场景对应的 LevelInfoSO", false);
        return;
      }
      const detail = await fetchLevelDetail(level.levelInfoAssetPath);
      await fn(detail);
    } catch (e) {
      setStatus((e as Error).message, false);
    } finally {
      hideBusy();
    }
  };
  document.getElementById("btn-horde-editor")?.addEventListener("click", () =>
    void withLevelDetail(async (detail) => {
      const { openHordeEditorDialog } = await import("../hordeEditor");
      await openHordeEditorDialog(detail, S.currentLevelSet);
    })
  );
  document.getElementById("btn-level-config")!.addEventListener("click", () =>
    void withLevelDetail((detail) =>
      openConfigTabsModal(detail, S.currentLevelSet, () => {}, {
        isLayoutDirty: () => S.dirty,
        onNativeModeChanged: () => loadScene(S.scenePath ?? ""),
        ceilingHeight: S.ceilingHeight,
        hasCeilingHeight: S.hasCeilingHeight,
        chefHeadLightsEnabled: S.chefHeadLightsEnabled,
        chefHeadLightRange: S.chefHeadLightRange,
        onCeilingHeightChange: (value) => {
          S.ceilingHeight = value;
          S.hasCeilingHeight = true;
          markDirty();
        },
        onChefHeadLightsChange: (enabled) => {
          S.chefHeadLightsEnabled = enabled;
          syncDayLightForChefHeadlights(enabled);
          markDirty();
        },
        onChefHeadLightRangeChange: (range) => {
          S.chefHeadLightRange = range;
          markDirty();
        },
        partLevel: {
          canEdit: true,
          active: partLevelActive(),
          partCount: S.partLevel?.parts.length ?? 0,
          getThemeSignals: layoutThemeSignals,
          onApplyEnable: (count, assign) => {
            closeModal();
            applyPartLevelEnable(count, assign);
          },
          onManage: () => {
            closeModal();
            openManageModal();
          },
        },
      })
    )
  );
  // 🧰 工具与历史：编辑器内直接执行（修复后自动重载场景；测试布局/同步布局关弹窗后原地触发；
  // 历史快照恢复到画布 = 仅前端标脏，由用户手动点击「💾 写回 Unity」落盘）。
  document.getElementById("btn-tools-history")!.addEventListener("click", () =>
    void withLevelDetail((detail) =>
      openToolsHistoryModal(detail, {
        workloadSetName: S.currentLevelSet,
        onTestLayout: () => requestTestLayout(),
        onSyncLayout: () => void openSyncLayoutDialog(),
        onRepaired: (n) => {
          setStatus(`已移除 ${n} 个损坏的预制件实例，正在重新加载场景…`, false);
          void loadScene(S.scenePath ?? "");
        },
        onRestore: (record, side, label) => void restoreWriteBackSnapshot(record, side, label)
      })
    )
  );

  document.getElementById("btn-part-level")!.addEventListener("click", () => openManageModal());
  renderPartBar();

  wireNav((target) => {
    if (target === "manage") confirmLeaveIfDirty(() => goManage());
    else if (target === "recipes") confirmLeaveIfDirty(() => navigateTo("recipes"));
    else confirmLeaveIfDirty(() => navigateTo(target));
  });

  window.addEventListener("beforeunload", (e) => {
    if (!S.dirty) return;
    e.preventDefault();
    e.returnValue = "";
  });

  const decorPreviewSelect = document.getElementById("decor-preview-size") as HTMLSelectElement | null;
  if (decorPreviewSelect) {
    decorPreviewSelect.value = S.decorPreviewSize;
    decorPreviewSelect.addEventListener("change", () => {
      const v = decorPreviewSelect.value;
      if (v === "none" || v === "small" || v === "medium" || v === "large") {
        S.decorPreviewSize = v;
        localStorage.setItem("decorPreviewSize", v);
      }
      if (S.currentLayer === "decor") {
        const searchEl = document.getElementById("palette-search") as HTMLInputElement | null;
        buildPalette(layoutCatalog, searchEl?.value ?? "");
      }
      if (S.decorPreviewSize !== "none") scheduleDecorPreviewPreload(0);
    });
  }

  document.getElementById("snap-grid")!.addEventListener("change", (e) => {
    S.snapEnabled = (e.target as HTMLInputElement).checked;
  });

  document.getElementById("snap-free-step")!.addEventListener("change", (e) => {
    S.freeSnapStep = parseFloat((e.target as HTMLSelectElement).value) || 0.1;
  });

  document.getElementById("show-grid")!.addEventListener("change", (e) => {
    S.showGrid = (e.target as HTMLInputElement).checked;
    draw();
  });

  const counterSkinPaintToggle = document.getElementById("counter-skin-paint") as HTMLInputElement | null;
  if (counterSkinPaintToggle) {
    S.counterSkinPaint = localStorage.getItem("oc2-counter-skin-paint") === "1";
    counterSkinPaintToggle.checked = S.counterSkinPaint;
    counterSkinPaintToggle.addEventListener("change", () => {
      S.counterSkinPaint = counterSkinPaintToggle.checked;
      localStorage.setItem("oc2-counter-skin-paint", S.counterSkinPaint ? "1" : "0");
      draw();
      // 开启时若 3D 资产（俯视图/3D 预览）未加载：自动重试一次；仍失败弹窗指引去 Unity 导出
      if (S.counterSkinPaint && !S.counter3d) void ensureCounter3dLoaded(true);
    });
  }

  document.getElementById("show-camera-fov")!.addEventListener("change", (e) => {
    S.showCameraFov = (e.target as HTMLInputElement).checked;
    localStorage.setItem("showCameraFov", S.showCameraFov ? "1" : "0");
    draw();
  });

  document.getElementById("show-scene-lights")!.addEventListener("change", (e) => {
    S.showSceneLights = (e.target as HTMLInputElement).checked;
    localStorage.setItem("showSceneLights", S.showSceneLights ? "1" : "0");
    draw();
  });

  document.getElementById("show-unity-preview")!.addEventListener("change", (e) => {
    S.showUnityPreview = (e.target as HTMLInputElement).checked;
    localStorage.setItem("unityPreview", S.showUnityPreview ? "1" : "0");
    applyUnityPreviewVisibility();
    // 开启即抓一张（关闭 = 面板整体隐藏，不抓取）；进行中的抓取会被合并。
    if (S.showUnityPreview) void refreshUnityPreview();
  });

  document.getElementById("show-coords")!.addEventListener("change", (e) => {
    S.showCoords = (e.target as HTMLInputElement).checked;
    if (!S.showCoords) {
      S.hoverCx = -1;
      S.hoverCy = -1;
    }
    draw();
  });

  document.getElementById("allow-ws-overlap")!.addEventListener("change", (e) => {
    S.allowWorkstationOverlap = (e.target as HTMLInputElement).checked;
  });

  document.querySelectorAll<HTMLButtonElement>(".layer-tab").forEach((btn) => {
    btn.addEventListener("click", () => {
      const layer = btn.dataset.layer as LayerKey;
      setLayer(layer);
    });
  });

  document.querySelectorAll<HTMLButtonElement>(".view-tab").forEach((btn) => {
    btn.addEventListener("click", () => {
      void setViewMode((btn.dataset.view as ViewMode) ?? "2d");
    });
  });

  const yDragBtn = document.getElementById("btn-y-drag");
  if (yDragBtn) {
    yDragBtn.addEventListener("click", () => {
      S.yAxisDrag = !S.yAxisDrag;
      yDragBtn.classList.toggle("active", S.yAxisDrag);
      draw();
    });
  }

  const rotGizmoBtn = document.getElementById("btn-rot-gizmo");
  if (rotGizmoBtn) {
    rotGizmoBtn.addEventListener("click", () => {
      S.rotGizmo = !S.rotGizmo;
      rotGizmoBtn.classList.toggle("active", S.rotGizmo);
      draw();
    });
  }

  const slabSel = document.getElementById("floor-slab-mode") as HTMLSelectElement | null;
  if (slabSel) {
    slabSel.value = S.floorSlabMode;
    slabSel.addEventListener("change", () => {
      S.floorSlabMode = slabSel.value as FloorSlabMode;
      localStorage.setItem("floorSlabMode", S.floorSlabMode);
      draw();
    });
  }

  const fitBtn = document.getElementById("btn-fit-3d");
  if (fitBtn) {
    fitBtn.addEventListener("click", () => {
      if (S.viewMode !== "3d") return;
      void import("./scene3d").then((m) => m.fitScene3D());
    });
  }

  document.querySelectorAll<HTMLButtonElement>(".panel-tab").forEach((btn) => {
    btn.addEventListener("click", () => {
      const tab = btn.dataset.tab as "items" | "anim" | "triggers";
      if (tab === S.activeRightTab) return;
      S.activeRightTab = tab;
      updatePanelTabButtons();
      S.activeAnimGroupId = null;
    S.activeAnimEventIdx = null;
      S.selectedWaypointId = null;
      renderRightPanel();
      draw();
    });
  });

  initPanelResizer();
  initPaletteResizer();
  initLayerVisBulkButtons();
  initPaletteGroupActions();
  wireVisibilityPopover();
  wireViewConfigPopover();
  initUnityPreview();
  wireGridAlign();
  setupCanvas();
  initContextMenuDrag();
  initFloatingPanelDrag(dom.detailEl, { draggingClass: "item-detail-dragging" });
  initFloatingPanelDrag(dom.pickTipEl, { draggingClass: "pick-tip-dragging" });
  initFloatingPanelDrag(dom.animPickBar, {
    draggingClass: "anim-pick-bar-dragging",
    onDragStart: () => pinCenteredBar(dom.animPickBar),
  });
  initCrossTabClipboardListener();
  syncFloorHeightUI();
  requestAnimationFrame(draw);

  if (scenes.length > 0) {
    // 严格路由 /layout/{set}/{sceneName}：命中则直接定位；未命中回退默认场景（loadScene 会改写 URL 为实际场景）
    const routeScene =
      ROUTE.setId && ROUTE.sceneName
        ? scenes.find((s) => s.levelSet === ROUTE.setId && s.sceneName === ROUTE.sceneName) ?? null
        : null;
    const guojia = scenes.find((s) => s.assetPath.includes("guojia"));
    const pick = routeScene ?? guojia ?? scenes[0];
    selectSceneInDropdowns(pick.assetPath);
    await loadScene(pick.assetPath);
    // 关卡管理「🧰 工具与历史」跳转携带的一次性自动动作（sessionStorage）。
    const auto = consumeLayoutAutoAction();
    if (auto === "test-layout") requestTestLayout();
    else if (auto === "sync-layout") void openSyncLayoutDialog();
  }

  // 恢复上次的视图模式（localStorage）。放在场景加载之后，3D 首帧就有内容，
  // 避免挂载一个空场景再重建。
  if (S.viewMode === "3d") {
    S.viewMode = "2d"; // setViewMode 是状态机，先归位再切过去
    await setViewMode("3d");
  }

  startBridgeWatch();
}
