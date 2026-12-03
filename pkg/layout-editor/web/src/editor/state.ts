import { HistoryStack } from "../history";
import type {
  ButtonEventLink,
  ButtonLink,
  CameraInfo,
  CatalogItem,
  CoaxialLink,
  CounterAppearanceCatalog,
  Counter3dManifest,
  DeathInfo,
  FloorMaterial,
  FloorObject,
  GridInfo,
  IngredientEntry,
  LayoutItem,
  LayoutVector3,
  LevelSetScene,
  LightInfo,
  AnimGroup,
  RandomTriggerLink,
  RecipeEntry,
  SwitchLink,
  SwitchMaterialOption,
  WalkableRect
} from "../types";

/** 门自身保存的旋转参数（写回后由按住式动画组承载）。 */
export interface DoorMotion {
  direction: "cw" | "ccw";
  angleDegrees: number;
  durationSeconds: number;
}

export type EditorItem = LayoutItem & {
  _editorKey: string;
  _wx: number;
  _wz: number;
  _parentWx: number;
  _parentWz: number;
  /** 门参数：默认顺时针 90° / 0.5s；联动后由动画组同步。 */
  doorMotion?: DoorMotion;
};

export type EditorFloor = FloorObject & {
  _key: string;
  _wx: number;
  _wz: number;
  _wCells: number;
  _dCells: number;
};

/** 联合组合（palette「联合组合」分类）：一次放置多个物品并自动完成联动配置。 */
export interface ComboPart {
  /** 目录物品 id（catalogItemById 查找）。 */
  id: string;
  /** 相对主物品的偏移（格，1 格 = CELL 米）。 */
  dx: number;
  dz: number;
}

export interface ComboDef {
  id: string;
  nameZh: string;
  /** 自动配置说明（卡片副标题）。 */
  hint: string;
  /** 第一个为主物品（落在拖放点）。 */
  parts: ComboPart[];
  /** 全部放置成功后的自动联动配置（按 parts 顺序接收 EditorItem）。 */
  link: (items: EditorItem[]) => void;
}

export type LayerKey = "items" | "decor" | "floor" | "background" | "anim" | "lights";

/** Layers that use right-panel scene list group visibility (eye toggles). */
export type SceneListLayer = "decor" | "floor" | "background" | "items";

export function makeHiddenSceneGroups(): Record<SceneListLayer, Set<string>> {
  return {
    decor: new Set<string>(),
    floor: new Set<string>(),
    background: new Set<string>(),
    items: new Set<string>(),
  };
}

/** 视图模式：2D 俯视画布 / 3D 立体视口（共享同一份 state）。 */
export type ViewMode = "2d" | "3d";

/** 3D 地板板厚档位。real = 0.4（Unity Col_Floor 真实厚度，见 SceneLayoutApplier.CreateColFloor）。 */
export type FloorSlabMode = "real" | "auto" | "thin";

/** 装饰调色板可筛的素材库。空选 = 全部。 */
export const DECOR_SOURCE_LIBS = [
  "common01",
  "common02",
  "common03",
  "common04",
  "commonW1",
  "commonW2",
  "commonW3",
  "commonW4",
  "commonW5",
  "commonW6",
] as const;

export type DecorSourceLib = (typeof DECOR_SOURCE_LIBS)[number];

function initialDecorSourceFilter(): DecorSourceLib[] {
  try {
    const raw = JSON.parse(localStorage.getItem("decorSourceFilter") || "[]");
    if (!Array.isArray(raw)) return [];
    const allow = new Set<string>(DECOR_SOURCE_LIBS);
    return raw.filter((x): x is DecorSourceLib => typeof x === "string" && allow.has(x));
  } catch {
    return [];
  }
}

/** 左侧装饰预览尺寸：无 / 小 / 中 / 大。 */
export type DecorPreviewSize = "none" | "small" | "medium" | "large";

function initialDecorPreviewSize(): DecorPreviewSize {
  const saved = localStorage.getItem("decorPreviewSize");
  if (saved === "none" || saved === "small" || saved === "medium" || saved === "large") return saved;
  // 兼容旧布尔开关：0=无，1=小（旧版默认过大）。
  return localStorage.getItem("showDecorPreview") === "0" ? "none" : "small";
}

/** Content categories that can be shown / hidden on the canvas per layer. */
export type VisibilityCategory = "items" | "decor" | "floors" | "background";

export interface LayerVisibility {
  items: boolean;
  decor: boolean;
  floors: boolean;
  background: boolean;
}

export function isFloorLikeLayer(layer: LayerKey): boolean {
  return layer === "floor" || layer === "background";
}

export function makeLayerVisibility(): Record<LayerKey, LayerVisibility> {
  const all = { items: true, decor: true, floors: true, background: true } as LayerVisibility;
  const noBg = { items: true, decor: true, floors: true, background: false } as LayerVisibility;
  return {
    items: noBg,
    decor: noBg,
    floor: all,
    background: all,
    anim: noBg,
    lights: noBg,
  };
}

export interface EditorSnapshot {
  items: EditorItem[];
  floors: EditorFloor[];
  /** 分 P 配置（undo/redo 一并恢复；物件 partId 随 items 走）。 */
  partLevel: import("../types").PartLevelConfig | null;
  /** Move-control groups (undo/redo must restore them too). */
  animControls: AnimGroup[];
  /** 开关联动（按钮 → 断头台/饮料机/酱料机；undo/redo 一并恢复）。 */
  switchLinks: SwitchLink[];
  /** 按钮/压力开关 ↔ 动画组联动（undo/redo 一并恢复）。 */
  buttonLinks: ButtonLink[];
  /** 按钮 ↔ 事件组联动（undo/redo 一并恢复）。 */
  buttonEvents: ButtonEventLink[];
  /** 同轴按钮组（undo/redo 一并恢复）。 */
  coaxialLinks: CoaxialLink[];
  /** 随机触发器节点（undo/redo 一并恢复）。 */
  randomTriggers: RandomTriggerLink[];
  /** 相机（背景色/FOV，undo/redo 一并恢复）。 */
  cameraInfo: CameraInfo | null;
  /** Art/Lights 非 prefab 灯光（undo/redo 一并恢复）。 */
  lights: LightInfo[];
  /** Scene KitchenLoaderManager ceiling height. */
  ceilingHeight: number;
  /** Whether the scene currently has OptionalFloat.m_hasValue enabled. */
  hasCeilingHeight: boolean;
  chefHeadLightsEnabled: boolean;
  chefHeadLightRange: number;
}

/** Move layer interaction mode. "members" = pick/box-select members (items + floors);
 *  "waypoints" = click empty canvas to place waypoints. */
export type AnimMode = "none" | "members" | "waypoints";

/** Route preview playback state (pure front-end simulation). */
export interface AnimPreview {
  playing: boolean;
  /** Elapsed simulation seconds since the preview started. */
  t: number;
  /** group id being previewed. */
  groupId: string;
}

export interface PickCandidate {
  title: string;
  sub: string;
  /** 是否已在当前选区中（弹窗内显示 ✓ 标记） */
  selected?: boolean;
  onPick: () => void;
}

export interface PickTipHeaderAction {
  label: string;
  sub?: string;
  onClick: () => void;
}

export interface FloorHit {
  floor: EditorFloor;
  mode: "move" | "resize";
  edge: string;
  anchorX: number;
  anchorZ: number;
}

/** Layer-scoped write-back: "" = full, "items" / "decor" / "floors". */
export type SaveScope = "" | "items" | "decor" | "floors";

export const CELL = 1.2;
export const HALF_CELL = CELL / 2;

/** 空气墙 BoxCollider 水平边长（米），与 Unity GridCellSize / 工作台 1 格一致。 */
export const AIR_WALL_BASE_XZ = CELL;
/** 空气墙 BoxCollider 竖向基准高度（米）；Unity 导出识别魔法数，实际高度 = 此值 × localScale.y。 */
export const AIR_WALL_BASE_Y = 1.132;
/** 磁吸半径：距半格网格 0.1 内才吸附到网格，其余位置按所选精度自由摆放。 */
export const MAGNET_THRESHOLD = 0.1;
export const PX_PER_UNIT = 48;

export const FOOTPRINT_BY_ID: Record<string, { cellsX: number; cellsZ: number }> = {
  ServingStation: { cellsX: 2, cellsZ: 1 },
  Service_Window: { cellsX: 2, cellsZ: 1 },
  Service_Window_Super: { cellsX: 4, cellsZ: 2 },
  gate: { cellsX: 2, cellsZ: 1 },
  // 所有水槽 2×1
  Sink: { cellsX: 2, cellsZ: 1 },
  SinkGlass: { cellsX: 2, cellsZ: 1 },
  workstation_sink_mug_01_wood: { cellsX: 2, cellsZ: 1 },
  dlc09_workstation_sink_mug_01_wood: { cellsX: 2, cellsZ: 1 },
  dlc13_workstation_sink_01_wood: { cellsX: 2, cellsZ: 1 },
  workstation_sink_01_summer: { cellsX: 2, cellsZ: 1 },
  dlc08_workstation_01_tray_sink_circus: { cellsX: 2, cellsZ: 1 },
  dlc08_workstation_02_tray_sink_circus: { cellsX: 2, cellsZ: 1 },
  dlc08_workstation_03_tray_sink_circus: { cellsX: 2, cellsZ: 1 },
  GlassReturn: { cellsX: 1, cellsZ: 1 },
  // 正式版 common03 新增：洗杯/洗托盘水槽 2×1；上游空载具 Pushable_Object 2×2
  SinkMug: { cellsX: 2, cellsZ: 1 },
  SinkTray: { cellsX: 2, cellsZ: 1 },
  Pushable_Object: { cellsX: 2, cellsZ: 2 },
  // 压力开关默认 2×2（2.4m×2.4m）
  PressureSwitch: { cellsX: 2, cellsZ: 2 },
  utensil_large_pot_01: { cellsX: 2, cellsZ: 2 },
  cooking_region_floorburner: { cellsX: 2, cellsZ: 2 },
  pushable_object: { cellsX: 2, cellsZ: 2 },
  // Web 火锅专区（commonW1 web/hotpot/，CustomStub 轨道；2026-09-03 与 common03 原版并存双轨）
  web_utensil_large_pot_01: { cellsX: 2, cellsZ: 2 },
  web_utensil_dlc10_large_pot_01: { cellsX: 2, cellsZ: 2 },
  web_utensil_large_pot_01_pushable: { cellsX: 2, cellsZ: 2 },
  web_cooking_region_floorburner: { cellsX: 2, cellsZ: 2 },
  web_dlc10_cooking_region_floorburner: { cellsX: 2, cellsZ: 2 },
  web_dlc10_pushable_object: { cellsX: 2, cellsZ: 2 },
  // 断头台 2×1（切菜台）；大炮 2×2
  workstation_guillotine_01: { cellsX: 2, cellsZ: 1 },
  dlc08_cannon: { cellsX: 2, cellsZ: 2 },
  dlc09_cannon: { cellsX: 2, cellsZ: 2 },
  // 半格小型厨具/工具 + 餐具（盘/杯/马克杯/餐盘）+ 锅具 + 喷火器：0.9 格。
  // 与 scripts/build-catalog.mjs FOOTPRINT_OVERRIDES、Assets/Editor/LayoutEditor/
  // LayoutEditorCatalogLookup.cs 三处镜像，修改须同步。
  utensil_bellows_01: { cellsX: 0.9, cellsZ: 0.9 },
  Bellows: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_water_gun_01: { cellsX: 0.9, cellsZ: 0.9 },
  WaterGun: { cellsX: 0.9, cellsZ: 0.9 },
  FireExtinguisher: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_fire_extinguisher_02: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_utensil_fire_extinguisher: { cellsX: 0.9, cellsZ: 0.9 },
  ToastingFork: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_toasting_fork_01: { cellsX: 0.9, cellsZ: 0.9 },
  Skewer: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_skewer_01: { cellsX: 0.9, cellsZ: 0.9 },
  MixerBowl: { cellsX: 0.9, cellsZ: 0.9 },
  // 搅拌杯（可放置容器）0.9；仅搅拌机机身 Blender 保持 1×1
  BlenderCup: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_blender_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc02_utensil_mixer: { cellsX: 0.9, cellsZ: 0.9 },
  dlc03_utensil_mixer: { cellsX: 0.9, cellsZ: 0.9 },
  dlc05_utensil_mixer: { cellsX: 0.9, cellsZ: 0.9 },
  dlc07_utensil_mixer_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_utensil_mixer_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_utensil_mixer: { cellsX: 0.9, cellsZ: 0.9 },
  dlc13_utensil_mixer_01: { cellsX: 0.9, cellsZ: 0.9 },
  FryPan: { cellsX: 0.9, cellsZ: 0.9 },
  dlc02_utensil_frying_pan: { cellsX: 0.9, cellsZ: 0.9 },
  dlc05_utensil_frying_pan: { cellsX: 0.9, cellsZ: 0.9 },
  dlc07_utensil_frying_pan_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_utensil_frying_pan: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_utensil_frying_pan: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_griddlepan: { cellsX: 0.9, cellsZ: 0.9 },
  GriddlePan: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_big_ol_spoon: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_dlc10_big_ol_spoon: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_coalbucket_01: { cellsX: 0.9, cellsZ: 0.9 },
  p_dlc7_coal_bucket_coal_01: { cellsX: 0.9, cellsZ: 0.9 },
  utensil_ingredient_spray_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_utensil_ingredient_spray: { cellsX: 0.9, cellsZ: 0.9 },
  // 盘子/杯子/马克杯/餐盘（含堆叠/脏净/DLC 变体）：0.9 格
  Plate: { cellsX: 0.9, cellsZ: 0.9 },
  CleanPlateStack: { cellsX: 0.9, cellsZ: 0.9 },
  Glass: { cellsX: 0.9, cellsZ: 0.9 },
  CleanGlassStack: { cellsX: 0.9, cellsZ: 0.9 },
  cleanglassstack: { cellsX: 0.9, cellsZ: 0.9 },
  dlc11_cleanglassstack: { cellsX: 0.9, cellsZ: 0.9 },
  dirtyglassstack: { cellsX: 0.9, cellsZ: 0.9 },
  dlc11_dirtyglass: { cellsX: 0.9, cellsZ: 0.9 },
  dlc11_dirtyglassstack: { cellsX: 0.9, cellsZ: 0.9 },
  equipment_glass_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc11_equipment_glass_01: { cellsX: 0.9, cellsZ: 0.9 },
  cleanmugstack: { cellsX: 0.9, cellsZ: 0.9 },
  dirtymug: { cellsX: 0.9, cellsZ: 0.9 },
  dirtymugstack: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_cleanmugstack: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_dirtymug: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_dirtymugstack: { cellsX: 0.9, cellsZ: 0.9 },
  equipment_mug_01: { cellsX: 0.9, cellsZ: 0.9 },
  web_teacup: { cellsX: 0.9, cellsZ: 0.9 },
  web_teacup_stack_clean: { cellsX: 0.9, cellsZ: 0.9 },
  web_teacup_dirty: { cellsX: 0.9, cellsZ: 0.9 },
  web_teacup_stack_dirty: { cellsX: 0.9, cellsZ: 0.9 },
  web_sink_teacup: { cellsX: 2, cellsZ: 1 },
  dlc09_equipment_mug_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_cleantraystack: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_dirtytray: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_dirtytraystack: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_equipment_tray: { cellsX: 0.9, cellsZ: 0.9 },
  // 烤盘（roasting tray）：0.9 格
  utensil_roasting_tray: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_utensil_roasting_tray: { cellsX: 0.9, cellsZ: 0.9 },
  // 锅具（汤锅/蒸笼/炸篮，含 DLC 变体）：0.9 格
  Pot: { cellsX: 0.9, cellsZ: 0.9 },
  dlc03_utensil_pot: { cellsX: 0.9, cellsZ: 0.9 },
  dlc07_utensil_pot_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_utensil_pot_01: { cellsX: 0.9, cellsZ: 0.9 },
  dlc09_utensil_pot: { cellsX: 0.9, cellsZ: 0.9 },
  Steamer: { cellsX: 0.9, cellsZ: 0.9 },
  FrierBasket: { cellsX: 0.9, cellsZ: 0.9 },
  dlc08_frierbasket: { cellsX: 0.9, cellsZ: 0.9 },
  // 特殊道具：喷火器 0.9 格
  Flamethrower: { cellsX: 0.9, cellsZ: 0.9 },
};

/** 中心 pivot 道具（pivot 在多格footprint正中，工作位在根 ±半格）：根必须落在
 *  半格奇偶位（0.6 mod 1.2）长轴上，两个工作位才对齐格子中心。断头台 2×1 的
 *  counter 在 ±0.53，被宿主 EditorGridSnap 拉回整格即错位（左格拿不到）——
 *  后端 LayoutEditorGridSnapGuard 已解除其 X/Z 约束，前端磁吸同步固定奇偶位。 */
export const CENTER_PIVOT_PREFAB_IDS = new Set(["workstation_guillotine_01"]);

/** 西南角 pivot 的 2×2 道具：_wx 存 Unity stub；画布按 stubToVisualOffset 绘制占地框。 */
export const SW_CORNER_PIVOT_PREFAB_IDS = new Set([
  "cooking_region_floorburner",
  "web_cooking_region_floorburner",
  "web_dlc10_cooking_region_floorburner",
]);

/** 2×2 火锅大锅：模型中心在 transform 局部 (-0.6,+0.6)；编辑器 _wx 存占地中心。 */
export const LARGE_POT_PREFAB_IDS = new Set([
  "utensil_large_pot_01",
  "web_utensil_large_pot_01",
  "web_utensil_large_pot_01_pushable",
  "web_utensil_dlc10_large_pot_01",
]);

/** 全部编辑器可变状态（单例）。模块间共享，禁止顶层访问 DOM 的状态也在此。 */
export const S = {
  freeSnapStep: 0.1,
  catalogByGuid: new Map<string, CatalogItem>(),
  catalogById: new Map<string, CatalogItem>(),
  counterAppearances: null as CounterAppearanceCatalog | null,
  /** 桌台皮肤 3D 资产（俯视图 + OBJ；Unity 菜单导出，桥在线时经 /api/counter-skins/3d/；null = 回退主色）。 */
  counter3d: null as Counter3dManifest | null,
  /** 「🎨 桌台皮肤」开关：画布桌台按皮肤主色着色（localStorage oc2-counter-skin-paint 持久化）。 */
  counterSkinPaint: false,
  switchMaterialsCache: [] as SwitchMaterialOption[],
  items: [] as EditorItem[],
  floors: [] as EditorFloor[],
  /** 分 P 配置（null = 普通单阶段关卡；enabled 后不可逆）。
   *  真源 = 桥侧 part_level~/part_level.json，随 GET/POST 往返。 */
  partLevel: null as import("../types").PartLevelConfig | null,
  /** 分 P：当前编辑的阶段 id（"base" | "p1"…"pN"）。普关恒 "base"（不过滤）。 */
  currentPart: "base",
  /** 分 P：参考叠显层（可多选；"base" / pid）。空 = 关闭。仅 2D 半透明参考，
   *  不可点选、不写入文档（纯视图状态）。 */
  partReferences: new Set<string>(),
  walkable: [] as WalkableRect[],
  deathInfo: null as DeathInfo | null,
  /** 游戏相机（背景色/FOV；写回时随全量保存携带）。 */
  cameraInfo: null as CameraInfo | null,
  /** 相机出发点原始位置（场景导出快照；「重置位置」回退用，会话内不变）。 */
  cameraPosOrigin: null as LayoutVector3 | null,
  /** Art/Lights 非 prefab 灯光。 */
  lights: [] as LightInfo[],
  /** 灯光层：当前选中的 hierarchyPath。 */
  selectedLightPath: null as string | null,
  /** 灯光层：正在拖拽移动（XZ 或 Shift+Y）。 */
  draggingLightPath: null as string | null,
  /** 灯光层：下一次画布点击放置的类型（null = 仅选择/拖拽）。 */
  pendingNewLightType: null as number | null,
  lightDragLastY: 0,
  ceilingHeight: 2,
  hasCeilingHeight: false,
  chefHeadLightsEnabled: false,
  chefHeadLightRange: 10,
  /** 画布上显示相机视野范围（FOV 视锥与地面交线）。 */
  showCameraFov: localStorage.getItem("showCameraFov") !== "0",
  showSceneLights: localStorage.getItem("showSceneLights") !== "0",
  /** 「🎮 Unity 实时画面」：右下角悬浮 Unity 游戏相机预览（localStorage 持久化，默认开）。 */
  showUnityPreview: localStorage.getItem("unityPreview") !== "0",
  /** Unity 实时画面面板是否收起（收起后仅剩小药丸按钮；localStorage 持久化）。 */
  unityPreviewCollapsed: localStorage.getItem("unityPreviewCollapsed") === "1",
  /** 「🖼 装饰预览」尺寸：none / small / medium / large（localStorage 持久化，默认小）。 */
  decorPreviewSize: initialDecorPreviewSize(),
  autoKillPlane: false,
  autoWalkable: true,
  allowWorkstationOverlap: false,
  /** 写回阻断的工作台重叠告警：涉事 _editorKey，直到用户其他操作后清除。 */
  workstationOverlapAlertKeys: null as Set<string> | null,
  floorMaterials: [] as FloorMaterial[],
  /** 实心地板材质选择器：上次选中的主题分类 tab。 */
  floorMaterialTabKey: "" as string,
  selectedKey: null as string | null,
  selectedKeys: new Set<string>(),
  selectedFloorKey: null as string | null,
  selectedFloorKeys: new Set<string>(),
  currentLayer: "items" as LayerKey,
  /** 视图模式：2D 俯视画布 / 3D 立体视口。两者共享本 state，切换不重载场景。 */
  viewMode: (localStorage.getItem("viewMode") === "3d" ? "3d" : "2d") as ViewMode,
  /** 3D 专用：开启后拖动沿 Y 轴（竖直）而非 XZ 平面。XZ 在该模式下锁死，避免误拖。 */
  yAxisDrag: false,
  /** 3D 专用：选中单个物件时显示旋转环（X/Y/Z 三色，拖拽旋转，Shift 吸附 15°）。 */
  rotGizmo: true,
  /** 3D 地板板厚档位：real = 0.4（与 Unity Col_Floor 一致）/ auto = 自适应 / thin = 0.05。 */
  floorSlabMode: (["real", "auto", "thin"].includes(localStorage.getItem("floorSlabMode") || "")
    ? localStorage.getItem("floorSlabMode")
    : "real") as FloorSlabMode,
  /** 指针世界坐标（两个视口共同写入；粘贴落点等视口无关逻辑读它）。 */
  hoverWx: Number.NaN,
  hoverWz: Number.NaN,
  /** 装饰层尺寸筛选：all / small / medium / large / xl（按 footprint 判定）。 */
  decorSizeFilter: "all" as "all" | "small" | "medium" | "large" | "xl",
  /** 装饰层素材库多选。空数组 = 不过滤。 */
  decorSourceFilter: initialDecorSourceFilter(),
  /** 装饰层调色板分组方式：主题（DLC/场景）/ 类型（建筑构件…）/ 用途（铺地…）。 */
  paletteGroupMode: "theme" as "theme" | "type" | "usage",
  /** 地板高度过滤：层厚（每层高度带宽，可调）+ 当前显示区间 [min,max]。
   *  min/max 均为 null 表示「全部高度」不过滤。点层列表 = 设为该层区间；
   *  拖自由滑块 = 自定义区间。 */
  floorHeight: {
    thickness: 0.2,
    min: null as number | null,
    max: null as number | null,
  },
  /** 高度过滤面板（画布左下角悬浮）是否展开；收起时通过 📐 小按钮唤醒。 */
  floorHeightPanelOpen: false,
  /** Per-layer canvas visibility of each content category. */
  layerVisibility: makeLayerVisibility(),
  /** Per-layer hidden scene-list groups (view-only; cleared on scene switch). */
  hiddenSceneGroups: makeHiddenSceneGroups(),
  scenePath: "",
  snapEnabled: true,
  showGrid: true,
  showCoords: true,
  hoverCx: -1,
  hoverCy: -1,
  gridInfo: null as GridInfo | null,
  animControls: [] as AnimGroup[],
  switchLinks: [] as SwitchLink[],
  buttonLinks: [] as ButtonLink[],
  buttonEvents: [] as ButtonEventLink[],
  coaxialLinks: [] as CoaxialLink[],
  randomTriggers: [] as RandomTriggerLink[],
  activeAnimGroupId: null as string | null,
  activeAnimEventIdx: null as number | null,
  selectedWaypointId: null as string | null,
  /** Active tab inside the move group editor. */
  activeAnimTab: "timeline" as "timeline" | "members" | "waypoints" | "settings",
  /** Ids of member groups currently collapsed (default: expanded). */
  collapsedGroupIds: new Set<string>(),
  /** Member group targeted by the next "框选添加" pick (null = ungrouped). */
  animPickTargetGroupId: null as string | null,
  /** Explicit interaction mode on the move layer (see AnimMode). */
  animMode: "none" as AnimMode,
  /** Route preview (front-end simulation only). */
  animPreview: null as AnimPreview | null,
  /** Event indices whose time-curve editor is expanded (collapsed by default). */
  openCurves: new Set<number>(),
  /** Event indices whose waypoint-pool strip is expanded (collapsed by default). */
  openWaypointPool: new Set<number>(),
  /** Canvas-placed waypoints are appended to the active event's route right away. */
  animRouteAutoAdd: true,
  expandedMemberId: null as string | null,
  activeRightTab: "items" as "items" | "anim" | "triggers",
  draggingWaypointId: null as string | null,
  /** 拖拽中的 orbit 圆心（激活组的 orbit 事件下标）。 */
  draggingOrbitCenter: null as number | null,
  /** 拖拽中的贝塞尔控制点（所属路点 id）。 */
  draggingCtrlPoint: null as string | null,
  scale: 1,
  panX: 0,
  panY: 0,
  dragCatalog: null as CatalogItem | null,
  /** 调色板双击武装：拖到画布时按 count 网格放置。 */
  palettePick: null as { guid: string; count: number } | null,
  /** 当前 palette 拖放批次数（dragstart 写入，dragend 重置）。 */
  dragCatalogBatch: 1,
  dragCombo: null as ComboDef | null,
  dragItemKey: null as string | null,
  dragOffsetX: 0,
  dragOffsetZ: 0,
  dragGroupKeys: [] as string[],
  // Background/water item resize (corner drag): edge + anchored opposite corner.
  dragItemResizeKey: null as string | null,
  dragItemResizeEdge: "",
  dragItemResizeAnchorX: 0,
  dragItemResizeAnchorZ: 0,
  dragLastWx: 0,
  dragLastWz: 0,
  marqueeing: false,
  marqueeAdd: false,
  marqueeStartX: 0,
  marqueeStartY: 0,
  marqueeCurX: 0,
  marqueeCurY: 0,
  spaceHeld: false,
  panning: false,
  lastMx: 0,
  lastMy: 0,
  dragFloorKey: null as string | null,
  dragFloorGroupKeys: [] as string[],
  dragFloorMode: "move" as "move" | "resize",
  dragFloorEdge: "",
  dragFloorAnchorX: 0,
  dragFloorAnchorZ: 0,
  /** 拖角缩放地板前记录的格数，用于判断是否同步贴图平铺。 */
  dragFloorResizePrevW: 0,
  dragFloorResizePrevD: 0,
  ingredientsCache: [] as IngredientEntry[],
  intermediatesCache: [] as RecipeEntry[],
  autoIntermediates: true,
  currentLevelSet: "",
  sceneListCache: [] as LevelSetScene[],
  history: new HistoryStack<EditorSnapshot>(20),
  dirty: false,
  dragSnapshot: null as EditorSnapshot | null,
  clipboard: [] as EditorItem[],
  pasteRound: 0,
  floorClipboard: [] as EditorFloor[],
  /** 地板层复制携带的地板层物品（压力开关等 surface 物品，随地板一起复制/粘贴）。 */
  floorItemClipboard: [] as EditorItem[],
  floorPasteRound: 0,
  /** 跨标签页剪贴板元信息（localStorage 同步；同页 S.clipboard 不受影响）。 */
  crossTabClipboardMeta: null as {
    available: boolean;
    sourceLayer?: LayerKey;
    copiedAt?: number;
  } | null,
  sceneItemListSig: "",
  paletteCollapsed: localStorage.getItem("paletteCollapsed") === "1",
  itemsPanelCollapsed: localStorage.getItem("itemsPanelCollapsed") === "1",
  corePaletteGroupMeta: new Map<string, string>(),
  pendingNewFloor: false,
  pendingNewFloorCat: null as CatalogItem | null,
  pendingNewAirFloor: false,
  /** 进场动画目标选点中（focus 聚焦点 / tourA·tourB 巡回点；cameraLight 弹窗发起，
   *  画布点击一次性消耗，Esc 取消）。空串 = 非选点态。 */
  pendingCameraTargetPick: "" as "" | "focus" | "tourA" | "tourB",
  bridgeWasUp: false,
  bridgeStopAlerted: false,
  bridgeFailCount: 0,
  teleportalLabels: new Map<string, string>(),
  paramLabels: new Map<string, string>(),
  paramColors: new Map<string, string>(),
  /** 多选批量旋转：group=绕选中集中心；individual=各项原地旋转。默认整体。 */
  batchRotateMode: "group" as "group" | "individual",
};
