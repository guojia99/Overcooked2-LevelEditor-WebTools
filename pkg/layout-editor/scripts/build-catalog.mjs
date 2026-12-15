// Run with node layout-editor/scripts/build-catalog.mjs.
// Use --horde-only [--dry-run] to patch existing catalogs without rebuilding other data.
// Use --names-only [--dry-run] to fill untranslated catalog names without rescanning assets.
/**
 * Scans common01/common02 assets and 使用手册.md for Chinese names.
 * Outputs (layout-editor/web/public/, synced to web/dist/):
 *   catalog.json         prefab layout palette
 *   ingredients.json     food ingredients (incl. dlc02/dlc05)
 *   recipes.json         recipes (original / custom / dlc, composition resolved)
 *   cooking-steps.json   cooking & plating steps
 *   audio-catalog.json   music / audio directories / death effects
 *   floor-materials.json swappable floor materials per level set
 * Recipe compositions come from data/recipe-knowledge.json (shared with the
 * Unity editor C# bridge) plus statically parsed CustomRecipeSO references.
 */
import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, "../..");

const PREFAB_ROOTS = [
  path.join(repoRoot, "Assets/common01/prefabs"),
  path.join(repoRoot, "Assets/common02/prefabs"),
];

const MANUAL_PATH = path.join(repoRoot, "使用手册.md");
const KNOWLEDGE_PATH = path.join(__dirname, "data", "recipe-knowledge.json");
const AUDIO_KNOWLEDGE_PATH = path.join(__dirname, "data", "audio-knowledge.json");
const DICTIONARY_PATH = path.join(__dirname, "data", "names-dictionary.json");
const COMMONW6_NAMES_PATH = path.join(__dirname, "data", "commonw6-names.json");
const OUT_DIR = path.join(repoRoot, "layout-editor/web/public");
const DIST_DIR = path.join(repoRoot, "layout-editor/web/dist");
const DRY_RUN = process.argv.includes("--dry-run");
const HORDE_PREFABS = {
  Service_Window: { nameZh: "Horde 服务窗口", kind: "ServingStation", category: "horde" },
  Service_Window_Super: { nameZh: "超级服务窗门", nameEn: "Super Service Window Door", kind: "ServingStation", category: "horde", root: "Assets/commonW6/prefabs/horde" },
  gate: { nameZh: "Horde 铁门", kind: "Lockable", category: "horde" },
};
const HORDE_PREFAB_ROOT = "Assets/common04/game_environment/horde/prefabs";

/** Bumped when output schema / shared data files change; the Unity bridge reports
 *  its own version via /api/health so the web UI can warn about outdated bridges.
 *  v6（2026-09-15）：传送门方向（teleportal.exitOnly）——旧桥接会把该字段静默丢弃，
 *  必须靠版本告警把「单向配置写回后消失」拦在前面。
 * v7（2026-09-19）：老鼠偷食材（ratHeist stub DTO）——旧桥不认识 stubKind=RatHeist /
 * item.ratHeist，写回会静默丢参数，靠版本告警拦旧桥。
 * v8（2026-10-08）：燃烧弹射器波次（item.burner.waves）——旧桥不认识 waves 字段，
 * 写回会静默丢落点/时序，靠版本告警拦旧桥。 */
const SCHEMA_VERSION = 12;

/**
 * CustomStub 依赖道具（needsStub=true）：游戏侧需要关卡集携带 Stub_<set> runtime
 * 程序集（CustomStub）才能完整运行。web 依此给道具打标签；Unity 导出侧另有场景级
 * tag/组件扫描兜底（实例级配置如 SwitchReenable|/TimedSwitch| 不在此表）。
 * 与 Assets/Editor/LayoutEditor/LayoutEditorSetExporter.cs 的 CUSTOM_STUB 扫描约定同步。
 */
const NEEDS_STUB_PREFAB_IDS = new Set([
  "RandomDispenser", // RandomCrate| 随机食材箱
  "Service_Window_Super", // HordeSuperDoor|；真实 child 的 2x 缩放由 runtime 实现，根保持 1。
  "web_backpack_storage_01", // WebBackpack| 储物背包
  "RatHeist", // RatHeist| 老鼠偷食材（藏身工作台下定时偷台面物品）
  // 火锅家族 · Web 版（commonW1 web/hotpot/，2026-09-03 起与 common03 原版并存双轨）：
  // HotPot 运行时（抬格层/wok_flame 常燃/煮熟提示音/汤面兜底）+ 可选 TimedSwitch|
  "web_utensil_large_pot_01",
  "web_utensil_dlc10_large_pot_01",
  "web_cooking_region_floorburner",
  "web_dlc10_cooking_region_floorburner",
  // 可移动火锅：PushablePot| 装配 + 坠落重生（Harmony KillPlane 前缀）
  "web_utensil_large_pot_01_pushable",
  "web_dlc10_pushable_object",
  // common03 原版火锅（utensil_large_pot_01 / cooking_region_floorburner）走原生轨道，不挂
  // dlc09 大炮/按钮（commonW1 旧结构）：炮内瞄准/按钮门控待 CustomStub 回补（TODO，
  // 见 Docs/2026-09-03-common3-upgrade.md 遗留事项 4）；dlc08 大炮走上游原生不需要
  "dlc09_cannon",
  "p_dlc09_button_cannon",
  // 上游 common04 自定义模板：SetupCustom* 真机由 CustomStub 运行时等价执行。
  "custom_counter",
  "custom_counter_chopping",
  "custom_counter_sink",
  "custom_utensil_plate",
  "custom_utensil_tray",
  "custom_utensil_clean_plate_stack",
  "custom_utensil_dirty_plate",
  "custom_utensil_dirty_plate_stack",
  "custom_utensil_clean_tray_stack",
  "custom_utensil_dirty_tray",
  "custom_utensil_dirty_tray_stack",
  "custom_counter_ingredient_splitter",
  // commonW5 可上菜传送带站：ConveyorServe| 运行时（服务端把物品送上上菜台）
  "web_conveyor_station_serve",
]);

/** 道具是否需要 CustomStub runtime（needsStub 标签）。 */
function needsStubFor(id, assetPath) {
  if (NEEDS_STUB_PREFAB_IDS.has(id)) return true;
  // dlc08 世界地图装饰家族：CustomStub WorldMapDressing|（强制展开 + 关碰撞，
  // 否则关卡场景整件消失）。与 BakeWorldMapDressing 的 "/map/" 规则对应。
  if (id.startsWith("p_dlc08_map_")) return true;
  return false;
}


/** Unity script guids (Assets/Scripts/LevelEditorStub/*.cs.meta). */
const SCRIPT_GUID = {
  PseudoPrefabSO: "0cff7c13895ab9e47a5e02d4619cc3b9",
  PseudoPrefabSORecipe: "753d9e70603f6a140b05f30f176ec2dd",
  CustomRecipeSO: "83fb008bcc8e793429b02c178c430815",
  CustomRecipeOptionalBurgerSO: "e7bb274eb901e2042b1c49a42ecec9df",
  CustomRecipeOptionalPizzaSO: "60297950c88d0d646ac0eca5dc831262",
  CustomRecipeOptionalSandwichSO: "1dceb690bde9e10439e48644df81e9c9",
};

const FOOTPRINT_OVERRIDES = {
  ServingStation: { cellsX: 2, cellsZ: 1 },
  Service_Window: { cellsX: 2, cellsZ: 1 },
  Service_Window_Super: { cellsX: 4, cellsZ: 2 },
  gate: { cellsX: 2, cellsZ: 1 },
  // 所有水槽 2×1（含马克杯水槽 / 洗杯槽 / 各 DLC 水槽）
  Sink: { cellsX: 2, cellsZ: 1 },
  SinkGlass: { cellsX: 2, cellsZ: 1 },
  workstation_sink_mug_01_wood: { cellsX: 2, cellsZ: 1 },
  dlc09_workstation_sink_mug_01_wood: { cellsX: 2, cellsZ: 1 },
  dlc13_workstation_sink_01_wood: { cellsX: 2, cellsZ: 1 },
  workstation_sink_01_summer: { cellsX: 2, cellsZ: 1 },
  dlc08_workstation_01_tray_sink_circus: { cellsX: 2, cellsZ: 1 },
  dlc08_workstation_02_tray_sink_circus: { cellsX: 2, cellsZ: 1 },
  dlc08_workstation_03_tray_sink_circus: { cellsX: 2, cellsZ: 1 },
  // 正式版 common03 新增：洗杯/洗托盘水槽 2×1；上游空载具 Pushable_Object 2×2
  SinkMug: { cellsX: 2, cellsZ: 1 },
  SinkTray: { cellsX: 2, cellsZ: 1 },
  // 马克杯回收台：1×1 工作台
  workstation_mug_return: { cellsX: 1, cellsZ: 1 },
  dlc09_workstation_mug_return_winter: { cellsX: 1, cellsZ: 1 },
  // 上游 common04 自定义模板：工作台按 1×1，水槽/锅具按各自原生规则。
  custom_counter: { cellsX: 1, cellsZ: 1 },
  custom_counter_chopping: { cellsX: 1, cellsZ: 1 },
  custom_counter_sink: { cellsX: 2, cellsZ: 1 },
  custom_utensil_plate: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_tray: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_clean_plate_stack: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_dirty_plate: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_dirty_plate_stack: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_clean_tray_stack: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_dirty_tray: { cellsX: 0.9, cellsZ: 0.9 },
  custom_utensil_dirty_tray_stack: { cellsX: 0.9, cellsZ: 0.9 },
  custom_counter_ingredient_splitter: { cellsX: 1, cellsZ: 1 },
  Pushable_Object: { cellsX: 2, cellsZ: 2 },
  web_backpack_storage_01: { cellsX: 1, cellsZ: 1 },
  // 压力开关默认 2×2（2.4m×2.4m）；大莲花压力开关同为 2×2；火锅灶台铺满 2×2（大锅 2×2 锅沿外架其上）
  PressureSwitch: { cellsX: 2, cellsZ: 2 },
  cooking_region_floorburner: { cellsX: 2, cellsZ: 2 },
  web_cooking_region_floorburner: { cellsX: 2, cellsZ: 2 },
  web_dlc10_cooking_region_floorburner: { cellsX: 2, cellsZ: 2 },
  dlc13_lotuspressureswitch_large: { cellsX: 2, cellsZ: 2 },
  // 火锅大锅 2×2（与火锅灶台同占地，铺满）
  utensil_large_pot_01: { cellsX: 2, cellsZ: 2 },
  web_utensil_large_pot_01: { cellsX: 2, cellsZ: 2 },
  web_utensil_dlc10_large_pot_01: { cellsX: 2, cellsZ: 2 },
  // 可推动方块 = 可推动的大火锅，2×2
  pushable_object: { cellsX: 2, cellsZ: 2 },
  web_utensil_large_pot_01_pushable: { cellsX: 2, cellsZ: 2 },
  web_dlc10_pushable_object: { cellsX: 2, cellsZ: 2 },
  // 断头台 2×1（切菜台）；大炮 2×2
  workstation_guillotine_01: { cellsX: 2, cellsZ: 1 },
  dlc08_cannon: { cellsX: 2, cellsZ: 2 },
  dlc09_cannon: { cellsX: 2, cellsZ: 2 },
  // 半格小型厨具/工具 + 餐具（盘/杯/马克杯/餐盘）+ 锅具 + 喷火器：0.9 格。
  // 与 web/src/editor/state.ts FOOTPRINT_BY_ID、Assets/Editor/LayoutEditor/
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
  // multi-cell decor (by naming convention: xN = N 格长, Nunit = N 格)
  crate_raft_x2_01: { cellsX: 2, cellsZ: 1 },
  Crate_raft_x3_01: { cellsX: 3, cellsZ: 1 },
  Crate_raft_x10_01: { cellsX: 10, cellsZ: 1 },
  barrier_rope_2unit_01: { cellsX: 2, cellsZ: 1 },
};

/** Measured native footprints for art decor prefabs, generated inside Unity via
 *  "Layout Editor/导出装饰实测尺寸" (LayoutEditorFootprintDump.cs). Keyed by prefab id. */
function loadMeasuredFootprints() {
  const file = path.join(__dirname, "data", "measured-footprints.json");
  if (!fs.existsSync(file)) {
    console.warn("WARN: measured-footprints.json missing; decor footprints fall back to 1x1.");
    return new Map();
  }
  try {
    const raw = JSON.parse(fs.readFileSync(file, "utf8"));
    const map = new Map();
    for (const it of raw.items || []) {
      if (it && it.id && it.cellsX > 0 && it.cellsZ > 0) {
        map.set(it.id, {
          cellsX: it.cellsX,
          cellsZ: it.cellsZ,
          // Model bounds height (world units), when the dump included it.
          sizeY: it.sizeY > 0 ? it.sizeY : undefined,
        });
      }
    }
    console.log(`Measured footprints: ${map.size} entries`);
    return map;
  } catch (e) {
    console.warn(`WARN: measured-footprints.json unreadable: ${e.message}`);
    return new Map();
  }
}

/** Vertical model bounds for EVERY prefab (not just decor), generated inside Unity
 *  via "导出 3D 高度数据（全部 prefab）" (LayoutEditorFootprintDump.DumpBounds).
 *  Deliberately a separate file from measured-footprints.json: that one's
 *  cellsX/cellsZ is gated to decor only, and mixing measured gameplay footprints
 *  in would override the hand-tuned FOOTPRINT_OVERRIDES. The 3D view consumes
 *  only sizeY (box height) and minY (bottom face offset from the pivot). */
let MEASURED_BOUNDS = new Map();

function loadMeasuredBounds() {
  const file = path.join(__dirname, "data", "measured-bounds.json");
  if (!fs.existsSync(file)) {
    console.warn("WARN: measured-bounds.json missing; 3D box heights fall back to 1.0.");
    return new Map();
  }
  try {
    const raw = JSON.parse(fs.readFileSync(file, "utf8"));
    const map = new Map();
    for (const it of raw.items || []) {
      if (it && it.id && it.sizeY > 0) {
        map.set(it.id, {
          sizeY: it.sizeY,
          minY: Number.isFinite(it.minY) ? it.minY : 0,
        });
      }
    }
    console.log(`Measured bounds: ${map.size} entries`);
    return map;
  } catch (e) {
    console.warn(`WARN: measured-bounds.json unreadable: ${e.message}`);
    return new Map();
  }
}

/** catalog 的高度字段：优先全量实测，回退装饰实测（bounds 文件缺失时保持旧行为）。 */
function heightFieldsFor(id, decorMeasured) {
  const b = MEASURED_BOUNDS.get(id);
  const sizeY = b && b.sizeY > 0 ? b.sizeY : decorMeasured && decorMeasured.sizeY > 0 ? decorMeasured.sizeY : 0;
  if (!(sizeY > 0)) return {};
  const out = { height: Math.round(sizeY * 1000) / 1000 };
  // baseY 只在明显偏离 pivot 时写出（中心 pivot 的锅具等），省体积。
  if (b && Math.abs(b.minY) > 0.005) out.baseY = Math.round(b.minY * 1000) / 1000;
  return out;
}

const DEFAULT_PARENT = {
  horde: "Design/Counters",
  "hotpot/web": "Design/Counters",
  counters: "Design/Counters",
  utensils: "Design/Utensils",
  mechanisms: "Design/Counters",
  "mechanisms/doors": "Art/Scenery",
  Player: "Design/Chefs",
};

/** Core palette sections (strict order). */
const CORE_PALETTE = [
  { key: "counters/prep", labelZh: "核心 · 台面 / 准备", labelEn: "Countertops & prep" },
  { key: "counters/cooking", labelZh: "核心 · 烤制工作站", labelEn: "Cooking stations" },
  { key: "counters/sinks", labelZh: "核心 · 水槽 / 清洁", labelEn: "Sinks & cleaning" },
  { key: "counters/service", labelZh: "核心 · 出餐 / 加工", labelEn: "Serving & processing" },
  { key: "utensils/plates", labelZh: "核心 · 盘杯器具", labelEn: "Plates & glassware" },
  { key: "utensils/cooking", labelZh: "核心 · 锅具烤具", labelEn: "Cooking utensils" },
  { key: "hotpot/web", labelZh: "火锅 · Web（自定义桩）", labelEn: "Hotpot · Web (CustomStub)" },
  { key: "utensils/mixing", labelZh: "核心 · 搅拌器具", labelEn: "Mixing & blending" },
  { key: "utensils/tools", labelZh: "核心 · 工具 / 其他", labelEn: "Tools & misc" },
  { key: "mechanisms/joystick", labelZh: "核心 · 摇杆", labelEn: "Joystick & marker light" },
  { key: "mechanisms", labelZh: "核心 · 机关", labelEn: "Mechanisms" },
  { key: "mechanisms/doors", labelZh: "核心 · 门 / 自动门", labelEn: "Doors & automatic doors" },
  { key: "horde", labelZh: "核心 · 敌群", labelEn: "Horde" },
  { key: "surface", labelZh: "核心 · 空气墙/斜坡", labelEn: "Air walls & slopes" },
  { key: "Player", labelZh: "核心 · 厨师出生点", labelEn: "Chef spawns" },
];

const ART_THEME_ZH = {
  npc: "NPC 角色",
  npcs: "NPC 角色",
  "1_3": "1-3 关卡",
  animated: "动画装饰",
  arctic: "极地",
  battlements: "城垛",
  beach_theme: "海滩主题",
  characters: "角色",
  city: "城市",
  cityassets: "城市素材",
  courtyard: "庭院",
  data: "数据",
  dlc09_import: "DLC9 导入",
  dressing: "装饰件",
  dressing_assets: "装饰件",
  dressingassets: "装饰件",
  enemies: "敌人",
  fireworksmechanical: "烟花机关",
  gameenvironments: "环境",
  gui: "界面",
  horde: "部落",
  keep: "城堡",
  landscapemechanism: "地貌机关",
  magic: "魔法",
  map: "地图",
  mechanics: "机关",
  meshes: "网格件",
  misc: "杂项",
  night: "夜晚",
  onionhouse: "洋葱屋",
  outermapdressing: "外圈地图装饰",
  overcooked_legacy: "经典复刻",
  particle_fx: "粒子特效",
  particles: "粒子",
  prototype: "原型",
  revision_02: "修订版",
  s_summer_1_1: "夏日关卡 1-1",
  shared_kitchen: "共享厨房",
  sharedkitchen: "共享厨房",
  swamp: "沼泽",
  timelines: "演出",
  walls: "墙体",
  wizards_school: "魔法学校",
  city_sushi: "寿司城市场景",
  camping: "露营",
  circus: "马戏团",
  wizard: "魔法学校",
  space: "太空",
  graveyard: "墓地",
  raft: "木筏",
  mine: "矿洞",
  throne: "王座",
  foodtruck: "餐车",
  air_balloon: "热气球",
  dlc03_christmas: "圣诞 DLC",
  dlc07_horde: "部落 DLC",
  dlc08_circus: "马戏团 DLC",
  dlc09_wonderland: "仙境 DLC",
  dlc02_beach: "海滩 DLC",
  dlc05_camping: "露营 DLC",
  dlc04: "新年 · 火锅 DLC",
  dlc10: "新年 · 火锅 DLC2",
  dlc11_summer: "夏季饮料 DLC",
  dlc13: "中秋 · 巧克力 DLC",
  dlc09_camping: "露营（dlc09 换皮）",
  dlc09_circus: "马戏团（dlc09 换皮）",
  dlc09_battlements: "堡垒（dlc09 换皮）",
  dlc04_chinatown: "新年 · 唐人街",
  dlc09_festivemashup: "节日混搭 DLC",
  dlc10_lunar: "新春 · 灯会",
  dlc13_moonfestival: "中秋 · 灯会",
  floors: "主题地板",
  legacy: "经典 OC1",
};

/** 同一 DLC 因目录名不同分裂的主题（不同素材库各自命名）→ 展示层别名合并。
 *  只归一 categorize 返回的 theme（组键合并）；条目 guid / assetPath 不动。 */
const ART_THEME_ALIAS = {
  dlc13_moonfestival: "dlc13",
  dlc10_lunar: "dlc10",
};

// ---------------------------------------------------------------------------
// 装饰物品双维度分类（调色板「按类型 / 按用途」分组视图的数据来源）。
// 规则按数组顺序首次命中；id 匹配不区分大小写。调整词条须与
// layout-editor/web/src/editor/palette.ts 的分组渲染保持同一 key 语义。
// ---------------------------------------------------------------------------

/** 物品类型：按模型性质（建筑构件 / 地面铺装 / 植被 / …）。 */
const TYPE_KIND_TAXONOMY = [
  { key: "fx", zh: "特效粒子", re: /(^|_)(pfx|fx)(_|$)|particle|splash|fog|steam|smoke|dust|sparkle|wake|ripple|foam|bubble|puff/ },
  { key: "creature", zh: "角色生物", re: /npc|bird|seagull|rats?\b|fish|creature|robin|crowd|parrot|octopus|squid|crab\b|whale|shark|turtle|dragon|frog|snail|dolphin/ },
  { key: "water", zh: "水体", re: /water|river|pool|sea_|sea\b|lake|pond|waterfall|fountain|shoreline|wet_sand/ },
  { key: "lighting", zh: "灯具光源", re: /lantern|candle|sconce|torch|brazier|campfire|firepit|flame|lamppost|lamp_post|streetlight|street_light|spotlight|(^|_)lights?($|_)|traffic_light/ },
  { key: "ground", zh: "地面铺装", re: /tile|floor|path|road|pavement|cobble|carpet|(^|_)sand|_sand_|sand$|mud|snow(?!man)|grass_card|moss|paving|walkway|dirt|ground|decking|quad_tile|floorpiece|decal|mat\b/ },
  { key: "vegetation", zh: "植被", re: /tree|bush|grass|plant|flower|reed|bamboo|leaf|leaves|branch|vine|hedge|shrub|fern|wheat|palm|pine\b|trunk|mushroom|lily|lotus/ },
  { key: "building", zh: "建筑构件", re: /wall|brick|pillar|column|arch\b|arch_|door|window|fence|gate\b|roof|beam|plank|pipe|tower|lift|portcullis|canopy|awning|curtain|tent\b|hut\b|stall|market|bridge|stair|rail|balcony|chimney|battlement|keep\b|keep_|flag|banner|balloon|windmill|ladder|scaffold/ },
  { key: "rock", zh: "山石", re: /rock|stone|cliff|boulder|pebble|iceberg|icicle|floe/ },
  { key: "furniture", zh: "家具陈设", re: /table|chair|bench|sofa|shelf|cabinet|bed\b|sign\b|sign_|board\b|umbrella|crate|barrel|box\b|boxes|cart|trolley|hydrant|cone\b|bin\b|bucket|spade|paddle|oar\b|statue|vase|pot\b|jar|barrow|luggage|suitcase|barrier|ropeswing|beachball|airbed|clamshell|doodad|exterior|debris|sunbed|deckchair|parasol|hammock/ },
  { key: "other", zh: "其他", re: /$^/ },
];
/** 食材 / 成品菜模型（decor/food、decor/recipes 两类目录归并为一个类型）。 */
const TYPE_KIND_FOOD = { key: "food_model", zh: "食材成品菜模型" };

/** 物品用途：按关卡搭建动作（铺地 / 围合砌墙 / 环境点缀 / …）。 */
const USAGE_TAXONOMY = [
  { key: "creature", zh: "角色生物", typeKind: "creature" },
  { key: "waterscape", zh: "水域造景", typeKind: "water", re: /shoreline|wet_sand/ },
  { key: "ambience", zh: "氛围特效", typeKind: ["fx", "lighting"] },
  { key: "enclosure", zh: "围合砌墙", re: /wall|fence|gate\b|door|window|portcullis|battlement|pillar|column|arch\b|arch_/ },
  { key: "landmark", zh: "大型地标", re: /temple|pagoda|windmill|building|castle|keep\b|keep_|throne|statue|ferris|big_wheel|hut\b|tent\b|stall|market/ },
  { key: "flooring", zh: "铺地", typeKind: "ground" },
];
/** 用途兜底：绝大多数装饰都是环境点缀。 */
const USAGE_DEFAULT = { key: "dressing", zh: "环境点缀" };

function classifyTypeKind(item) {
  if (item.category === "decor/food" || item.category === "decor/recipes") {
    return TYPE_KIND_FOOD.key;
  }
  const lower = (item.id || "").toLowerCase();
  for (const t of TYPE_KIND_TAXONOMY) {
    if (t.re.test(lower)) return t.key;
  }
  return "other";
}

function classifyUsage(item) {
  const typeKind = item.typeKind || classifyTypeKind(item);
  const lower = (item.id || "").toLowerCase();
  for (const u of USAGE_TAXONOMY) {
    if (u.typeKind) {
      const kinds = Array.isArray(u.typeKind) ? u.typeKind : [u.typeKind];
      if (kinds.includes(typeKind)) return u.key;
    }
    if (u.re && u.re.test(lower)) return u.key;
  }
  return USAGE_DEFAULT.key;
}

/** Utensil stack rules (使用手册 §3.3, extended with DLC stations). */
const UTENSIL_STACK = {
  // 老鼠偷食材：藏身工作台底下（y≈0 贴地），hostRule 豁免工作台 AABB 叠放检测
  // 并吸附台面中心（藏身台即摆放吸附的那张台面）
  RatHeist: { y: 0.05, hostRule: "counter_standard" },
  Plate: { y: 0.5, hostRule: "counter_standard" },
  CleanPlateStack: { y: 0.5, hostRule: "counter_standard" },
  Glass: { y: 0.5, hostRule: "counter_standard" },
  CleanGlassStack: { y: 0.5, hostRule: "counter_standard" },
  FireExtinguisher: { y: 1, hostRule: "counter_standard" },
  Flamethrower: { y: 1, hostRule: "counter_standard" },
  WaterGun: { y: 1, hostRule: "counter_standard" },
  Pot: { y: 0.6, hostRule: "cooker" },
  Steamer: { y: 0.6, hostRule: "cooker" },
  FryPan: { y: 0.6, hostRule: "cooker" },
  FrierBasket: { y: 0.6, hostRule: "frying_station" },
  MixerBowl: { y: 0.6, hostRule: "mixer" },
  BlenderCup: { y: 0.6, hostRule: "blender" },
  GriddlePan: { y: 0.6, hostRule: "campfire" },
  Skewer: { y: 1, hostRule: "barbeque" },
  ToastingFork: { y: 0.6, hostRule: "campfire" },
  Bellows: { y: 0.6, hostRule: "campfire" },

  // ---- 新增 DLC 厨具（锅具/烤具挂灶台，搅拌碗挂搅拌台，盘杯工具上台面） ----
  dlc03_utensil_pot: { y: 0.6, hostRule: "cooker" },
  dlc09_utensil_pot: { y: 0.6, hostRule: "cooker" },
  dlc09_utensil_frying_pan: { y: 0.6, hostRule: "cooker" },
  dlc07_utensil_pot_01: { y: 0.6, hostRule: "cooker" },
  dlc07_utensil_frying_pan_01: { y: 0.6, hostRule: "cooker" },
  dlc08_utensil_pot_01: { y: 0.6, hostRule: "cooker" },
  dlc08_utensil_frying_pan: { y: 0.6, hostRule: "cooker" },
  utensil_large_pot_01: { y: 0.6, hostRule: "cooker" },
  web_utensil_large_pot_01: { y: 0.1, hostRule: "cooker" },
  web_utensil_dlc10_large_pot_01: { y: 0.1, hostRule: "cooker" },
  // 可移动火锅：与静态大锅同位（y=0.2 贴地放灶台上，载体自身有 Rigidbody，不抬高）
  web_utensil_large_pot_01_pushable: { y: 0.1, hostRule: "cooker" },
  web_dlc10_pushable_object: { y: 0.1, hostRule: "cooker" },
  dlc08_frierbasket: { y: 0.6, hostRule: "frying_station" },
  dlc03_utensil_mixer: { y: 0.6, hostRule: "mixer" },
  dlc09_utensil_mixer: { y: 0.6, hostRule: "mixer" },
  dlc07_utensil_mixer_01: { y: 0.6, hostRule: "mixer" },
  dlc08_utensil_mixer_01: { y: 0.6, hostRule: "mixer" },
  dlc13_utensil_mixer_01: { y: 0.6, hostRule: "mixer" },
  cleanmugstack: { y: 0.5, hostRule: "counter_standard" },
  dirtymug: { y: 0.5, hostRule: "counter_standard" },
  dirtymugstack: { y: 0.5, hostRule: "counter_standard" },
  dlc09_cleanmugstack: { y: 0.5, hostRule: "counter_standard" },
  dlc09_dirtymug: { y: 0.5, hostRule: "counter_standard" },
  dlc09_dirtymugstack: { y: 0.5, hostRule: "counter_standard" },
  dlc11_cleanglassstack: { y: 0.5, hostRule: "counter_standard" },
  dlc11_dirtyglass: { y: 0.5, hostRule: "counter_standard" },
  dlc11_dirtyglassstack: { y: 0.5, hostRule: "counter_standard" },
  equipment_mug_01: { y: 0.5, hostRule: "counter_standard" },
  web_teacup: { y: 0.5, hostRule: "counter_standard" },
  web_teacup_stack_clean: { y: 0.5, hostRule: "counter_standard" },
  web_teacup_dirty: { y: 0.5, hostRule: "counter_standard" },
  web_teacup_stack_dirty: { y: 0.5, hostRule: "counter_standard" },
  dlc09_equipment_mug_01: { y: 0.5, hostRule: "counter_standard" },
  dlc11_equipment_glass_01: { y: 0.5, hostRule: "counter_standard" },
  dlc08_equipment_tray: { y: 0.5, hostRule: "counter_standard" },
  dlc08_cleantraystack: { y: 0.5, hostRule: "counter_standard" },
  dlc08_dirtytray: { y: 0.5, hostRule: "counter_standard" },
  dlc08_dirtytraystack: { y: 0.5, hostRule: "counter_standard" },
  utensil_ingredient_spray_01: { y: 1, hostRule: "counter_standard" },
  dlc09_utensil_ingredient_spray: { y: 1, hostRule: "counter_standard" },
  utensil_big_ol_spoon: { y: 0.6, hostRule: "counter_standard" },
  utensil_dlc10_big_ol_spoon: { y: 0.6, hostRule: "counter_standard" },
  utensil_coalbucket_01: { y: 1, hostRule: "counter_standard" },
  p_dlc7_coal_bucket_coal_01: { y: 1, hostRule: "counter_standard" },
  dlc08_utensil_fire_extinguisher: { y: 1, hostRule: "counter_standard" },
  utensil_roasting_tray: { y: 0.1, hostRule: "counter_standard" },
  dlc09_utensil_roasting_tray: { y: 0.1, hostRule: "counter_standard" },
  // 通用内容 common03 变体（与上方 generic/同类变体保持一致的叠放规则）：
  // 缺失 stack → 前端 isStackUtensilCatalog=false → 渲染无厨具内缩（尺寸不同）、不叠放宿主。
  dlc02_utensil_frying_pan: { y: 0.6, hostRule: "cooker" },
  dlc05_utensil_frying_pan: { y: 0.6, hostRule: "cooker" },
  utensil_griddlepan: { y: 0.6, hostRule: "campfire" },
  utensil_skewer_01: { y: 1, hostRule: "barbeque" },
  utensil_toasting_fork_01: { y: 0.6, hostRule: "campfire" },
  dlc02_utensil_mixer: { y: 0.6, hostRule: "mixer" },
  dlc05_utensil_mixer: { y: 0.6, hostRule: "mixer" },
  utensil_blender_01: { y: 0.6, hostRule: "blender" },
  cleanglassstack: { y: 0.5, hostRule: "counter_standard" },
  dirtyglassstack: { y: 0.5, hostRule: "counter_standard" },
  equipment_glass_01: { y: 0.5, hostRule: "counter_standard" },
  utensil_bellows_01: { y: 0.6, hostRule: "campfire" },
  utensil_fire_extinguisher_02: { y: 1, hostRule: "counter_standard" },
  utensil_water_gun_01: { y: 1, hostRule: "counter_standard" },
};

/** Utensil subcategory assignment for finer palette grouping. */
const UTENSIL_SUBCATEGORY = {
  Plate: "utensils/plates",
  CleanPlateStack: "utensils/plates",
  CleanGlassStack: "utensils/plates",
  Glass: "utensils/plates",

  Pot: "utensils/cooking",
  FryPan: "utensils/cooking",
  Steamer: "utensils/cooking",
  FrierBasket: "utensils/cooking",
  GriddlePan: "utensils/cooking",
  Skewer: "utensils/cooking",
  ToastingFork: "utensils/cooking",

  MixerBowl: "utensils/mixing",
  BlenderCup: "utensils/mixing",

  FireExtinguisher: "utensils/tools",
  Flamethrower: "utensils/tools",
  WaterGun: "utensils/tools",
  Bellows: "utensils/tools",

  // ---- 新增 DLC 厨具 ----
  // 锅具烤具
  dlc03_utensil_pot: "utensils/cooking",
  dlc09_utensil_pot: "utensils/cooking",
  dlc09_utensil_frying_pan: "utensils/cooking",
  dlc09_utensil_roasting_tray: "utensils/cooking",
  utensil_roasting_tray: "utensils/cooking",
  dlc07_utensil_pot_01: "utensils/cooking",
  dlc07_utensil_frying_pan_01: "utensils/cooking",
  dlc08_utensil_pot_01: "utensils/cooking",
  dlc08_utensil_frying_pan: "utensils/cooking",
  dlc08_frierbasket: "utensils/cooking",
  utensil_large_pot_01: "utensils/cooking",
  // 可移动火锅 = 载具+锅组合（锅具分类，支持食材填充）
  // 搅拌器具
  dlc03_utensil_mixer: "utensils/mixing",
  dlc09_utensil_mixer: "utensils/mixing",
  dlc07_utensil_mixer_01: "utensils/mixing",
  dlc08_utensil_mixer_01: "utensils/mixing",
  dlc13_utensil_mixer_01: "utensils/mixing",
  // 盘杯器具（马克杯/玻璃杯/托盘）
  cleanmugstack: "utensils/plates",
  dirtymug: "utensils/plates",
  dirtymugstack: "utensils/plates",
  dlc09_cleanmugstack: "utensils/plates",
  dlc09_dirtymug: "utensils/plates",
  dlc09_dirtymugstack: "utensils/plates",
  dlc11_cleanglassstack: "utensils/plates",
  dlc11_dirtyglass: "utensils/plates",
  dlc11_dirtyglassstack: "utensils/plates",
  equipment_mug_01: "utensils/plates",
  dlc09_equipment_mug_01: "utensils/plates",
  dlc11_equipment_glass_01: "utensils/plates",
  dlc08_equipment_tray: "utensils/plates",
  dlc08_cleantraystack: "utensils/plates",
  dlc08_dirtytray: "utensils/plates",
  dlc08_dirtytraystack: "utensils/plates",
  // 工具/其他
  utensil_ingredient_spray_01: "utensils/tools",
  dlc09_utensil_ingredient_spray: "utensils/tools",
  utensil_big_ol_spoon: "utensils/tools",
  utensil_dlc10_big_ol_spoon: "utensils/tools",
  utensil_coalbucket_01: "utensils/tools",
  p_dlc7_coal_bucket_coal_01: "utensils/tools",
  dlc08_utensil_fire_extinguisher: "utensils/tools",
  // ---- 第二批 DLC 厨具（2026-08 补全）----
  dlc02_utensil_frying_pan: "utensils/cooking",
  dlc05_utensil_frying_pan: "utensils/cooking",
  utensil_griddlepan: "utensils/cooking",
  utensil_toasting_fork_01: "utensils/cooking",
  utensil_skewer_01: "utensils/cooking",
  dlc02_utensil_mixer: "utensils/mixing",
  dlc05_utensil_mixer: "utensils/mixing",
  utensil_blender_01: "utensils/mixing",
  cleanglassstack: "utensils/plates",
  dirtyglassstack: "utensils/plates",
  equipment_glass_01: "utensils/plates",
  utensil_bellows_01: "utensils/tools",
  utensil_water_gun_01: "utensils/tools",
  utensil_fire_extinguisher_02: "utensils/tools",
};

/** Counter subcategory assignment for finer palette grouping. */
const COUNTER_SUBCATEGORY = {
  Cooker: "counters/cooking",
  FryingStation: "counters/cooking",
  Oven: "counters/cooking",
  Barbeque: "counters/cooking",
  Campfire: "counters/cooking",

  Sink: "counters/sinks",
  SinkGlass: "counters/sinks",
  SinkMug: "counters/sinks",
  SinkTray: "counters/sinks",
  dispenser_coal_01: "counters/service",
  GlassReturn: "counters/sinks",
  PlateReturn: "counters/sinks",
  Bin: "counters/sinks",

  Counter: "counters/prep",
  CounterCorner: "counters/prep",
  CounterCornerFloat: "counters/prep",
  ChoppingCounter: "counters/prep",

  Mixer: "counters/service",
  Blender: "counters/service",
  ServingStation: "counters/service",
  Dispenser: "counters/service",
  ConveyorStation: "mechanisms",

  // ---- 新增 DLC 工作站 ----
  // 烤制工作站
  oven_furnace_medieval: "counters/cooking",
  oven_medieval: "counters/cooking",
  dlc09_oven: "counters/cooking",
  dlc08_oven_02: "counters/cooking",
  cooking_region_floorburner: "counters/cooking",
  workstation_furnace_01: "counters/cooking",
  dlc13_workstation_cooker_01: "counters/cooking",
  // 水槽/清洁/回收
  workstation_sink_mug_01_wood: "counters/sinks",
  dlc09_workstation_sink_mug_01_wood: "counters/sinks",
  workstation_sink_01_summer: "counters/sinks",
  dlc13_workstation_sink_01_wood: "counters/sinks",
  dlc08_workstation_01_tray_sink_circus: "counters/sinks",
  dlc08_workstation_02_tray_sink_circus: "counters/sinks",
  dlc08_workstation_03_tray_sink_circus: "counters/sinks",
  workstation_mug_return: "counters/sinks",
  dlc09_workstation_mug_return_winter: "counters/sinks",
  dlc11_workstation_glass_return_01: "counters/sinks",
  dlc08_workstation_tray_return: "counters/sinks",
  dlc13_workstation_bin_01: "counters/sinks",
  dlc13_workstation_plate_return: "counters/sinks",
  // 出餐/加工
  workstation_mixer_01: "counters/service",
  dlc10_workstation_mixer: "counters/service",
  dlc08_workstation_mixer: "counters/service",
  dlc13_workstation_mixer_01: "counters/service",
  dlc13_workstation_plate_station: "counters/service",
  dlc11_drink_dispenser: "counters/service",
  dlc11_condiment_dispenser: "counters/service",
  dlc08_drink_machine: "counters/service",
  dlc08_condiment_dispenser: "counters/service",
  // ---- 第二批 DLC 工作站（2026-08 补全）----
  workstation_guillotine_01: "counters/prep",
  workstation_barbeque_01: "counters/cooking",
  workstation_campfire_01: "counters/cooking",
  workstation_blender_01: "counters/service",
  workstation_mixer_02: "counters/service",
  workstation_glass_return_01: "counters/sinks",
  workstation_service_hatch: "counters/service",
  service_window: "counters/service",
  p_dlc08_servicehatch_01: "counters/service",
};

/** 机关类 prefab 的显式分类覆盖：传送带站归入机关；食材生成器/背包归入出餐/加工；
 *  可推动方块实为可推动大火锅，归入锅具。 */
const MECHANISM_CATEGORY_OVERRIDE = {
  AttachingFoodSpawner: "counters/service",
  Backpack: "counters/service",
  web_backpack_storage_01: "counters/service",
  pushable_object: "utensils/cooking",
  // 正式版新增机制
  Pushable_Object: "utensils/cooking",
  ToggleSwitch: "mechanisms",
  wind_snow_left: "mechanisms",
  wind_snow_right: "mechanisms",
};

/** Palette ordering: utensils cluster by paired workstation, counters by workflow. */
const HOST_SORT_ORDER = [
  "cooker",
  "frying_station",
  "mixer",
  "blender",
  "barbeque",
  "campfire",
  "counter_standard",
];

const COUNTER_SORT_ORDER = [
  "Counter",
  "CounterCorner",
  "ChoppingCounter",
  "Dispenser",
  "Cooker",
  "FryingStation",
  "Oven",
  "Mixer",
  "Blender",
  "Barbeque",
  "Campfire",
  "Sink",
  "SinkGlass",
  "Bin",
  "ServingStation",
  "PlateReturn",
  "GlassReturn",
  "ConveyorStation",
];

/** Recipe family derived from the recipe id (mirrors LayoutEditorCatalogApi.RecipeTypeOf). */
/** Recipe family derived from the recipe id (mirrors RecipeTypeOf in LayoutEditorCatalogApi.cs).
 *  New-DLC ids are lowercase with dlcXX_ prefixes; matching is substring-based (case-insensitive),
 *  ordered so the most specific family wins. */
function recipeTypeOf(id) {
  const lower = id.toLowerCase();
  const has = (s) => lower.includes(s);
  // md_* 套餐（组装类：成品/子产物 + 餐盘上菜）优先于 burger 子串判定。
  // 正式版 common03 改名 md_* → DLC08_MD_*（dlc08_md_ 前缀同样命中）。
  if (lower.startsWith("md_") || /^dlc\d+_md_/.test(lower)) return "mealdeal";
  const map = {
    Burger: "burger",
    Burrito: "burrito",
    Cake: "cake",
    Fry: "fry",
    Fried: "fry",
    Pasta: "pasta",
    Pizza: "pizza",
    Salad: "salad",
    Steamed: "steamed",
    Sushi: "sushi",
    Kebob: "kebab",
    Smoothie: "smoothie",
    Breakfast: "breakfast",
    Smores: "smores",
    Mixed: "batter",
    Mushroom: "pizza",
    Soup: "soup",
  };
  const mapped = map[id.split("_")[0]];
  if (mapped === "cake" && has("pancake")) return "pancake";
  if (mapped === "cake" && (id === "Cake_Chocolate_SO" || id === "Cake_Plain_SO")) return "pancake";
  if (mapped) return mapped;
  if (has("fruitplatter")) return "fruitplatter";
  if (has("moonpie")) return "moonpie";
  if (has("christmaspudding")) return "pudding";
  // Web_Pudding_*（commonW3 布丁）归入官方布丁大类。
  if (lower.startsWith("web_pudding")) return "pudding";
  if (has("hotpot")) return "hotpot";
  if (has("hotchoc")) return "hotchocolate";
  if (has("sodafloat") || has("float")) return "float";
  // Web_IceCream_*（commonW3 冰淇淋）与官方 IceCream 区分目录分类。
  if (has("icecream") && lower.startsWith("web_icecream")) return "ice_cream";
  if (has("icecream")) return "icecream";
  if (has("milkslush")) return "milk_slush";
  if (has("donut")) return "donut";
  if (has("hotdog") || has("frankfurter")) return "hotdog";
  if (has("fruitpie")) return "pie";
  if (has("roastedmarshmallow")) return "smores"; // 烤棉花糖归入棉花糖饼干（先于 roast）
  if (has("roast")) return "roast";
  // Web_FriedRice_*（commonW3 炒饭）须在通用 fried→fry 之前判定。
  if (has("friedrice")) return "fried_rice";
  if (has("fried")) return "fry";
  if (has("cheesestick") || has("onionrings")) return "fry";
  if (has("smoothie")) return "smoothie";
  if (has("kebob")) return "kebab";
  if (has("burger")) return "burger";
  if (has("pancake")) return "pancake";
  if (has("salad") || (has("cucumber") && has("onion")) || (has("tomato_") && has("onion"))) return "salad";
  if (has("soup")) return "soup";
  if (has("pizza")) return "pizza";
  if (has("pasta")) return "pasta";
  if (has("sushi")) return "sushi";
  if (has("burrito")) return "burrito";
  if (has("milktea") || has("milk_tea")) return "milktea";
  if (has("smores") || has("roastedmarshmallow")) return "smores";
  if (has("breakfast")) return "breakfast";
  if (has("steamed")) return "steamed";
  if (has("mixed")) return "batter";
  return "other";
}

/** common03 通用菜谱分数估算（镜像后端 LayoutEditorRecipeKnowledge.EstimateCommon03RecipeScore）：
 *  分数 = 20 × 食材种类数 + 难度加成，clamp [20,120]、级距 20。 */
function estimateCommon03RecipeScore(id, step, ingredients) {
  const distinct = new Set((ingredients || []).filter(Boolean));
  const lower = String(id || "").toLowerCase();
  let bonus;
  if (/(pancake|donut)/.test(lower)) bonus = 40;
  else if (/(cake|pie|moonpie|pudding)/.test(lower)) bonus = 40;
  else if (step === "Mixer" || step === "MixingBowl" || step === "OvenCakeTin") bonus = 60;
  else if (["Pot", "OvenTray", "Steamer", "DeepFatFryer", "RoastingTray", "HotPot", "KebabSkewer", "ToastingFork", "GriddlePan", "Blender"].includes(step)) bonus = 20;
  else bonus = 0;
  return Math.max(20, Math.min(120, 20 * distinct.size + bonus));
}

function readGuid(metaPath) {
  if (!fs.existsSync(metaPath)) return null;
  const text = fs.readFileSync(metaPath, "utf8");
  const m = text.match(/^guid:\s*([a-f0-9]+)/m);
  return m ? m[1] : null;
}

function parseManualTable(md) {
  const idToRow = new Map();
  const lines = md.split("\n");
  for (const line of lines) {
    if (!line.startsWith("|")) continue;
    if (line.includes("---|")) continue;
    const parts = line
      .split("|")
      .map((p) => p.trim())
      .filter((p) => p.length > 0);
    if (parts.length < 2) continue;
    const id = parts[0];
    const zh = parts[1];
    const en = parts.length >= 3 ? parts[2] : id;
    const loc = parts.length >= 4 ? parts[3] : "";
    const isGameplayPrefab = loc.includes("prefabs/");
    if (id === "ID" || id.includes("文件位置")) continue;
    if (/^[A-Za-z0-9_][A-Za-z0-9_.\- ]*$/.test(id) && zh && !zh.startsWith("`")) {
      const prev = idToRow.get(id);
      if (!prev || (isGameplayPrefab && !prev.fromPrefab)) {
        idToRow.set(id, { zh, en, fromPrefab: isGameplayPrefab });
      }
    }
  }
  return idToRow;
}

function categorize(assetPath) {
  const hordeId = path.basename(assetPath, ".prefab");
  if (HORDE_PREFABS[hordeId] && assetPath === `${HORDE_PREFABS[hordeId].root || HORDE_PREFAB_ROOT}/${hordeId}.prefab`) {
    return { category: HORDE_PREFABS[hordeId].category, theme: null };
  }
  // 归一化：通用内容源库（common03）与旧关卡集 custom_web / custom_ingredients 副本 → 只保留分类段。
  // common03 按 prefabs/{dlcXX|core}/{category}/ 组织，需先跳过 dlc 段。
  let rel = assetPath.replace(/^Assets\/common0[12]\/prefabs\/?/, "");
  rel = rel.replace(/^Assets\/common03\/prefabs\/?/, "");
  rel = rel.replace(/^Assets\/commonW1\/prefabs\/?/, "");
  rel = rel.replace(/^Assets\/commonW2\/prefabs\/?/, "");
  rel = rel.replace(/^Assets\/commonW4\/prefabs\/?/, "");
  rel = rel.replace(/^Assets\/commonW6\/prefabs\/oc2dlc\/?/, "");
  rel = rel.replace(/^Assets\/LevelSets\/[^/]+\/(custom_web|custom_ingredients)\/prefabs\/?/, "");
  rel = rel.replace(/^(?:core|dlc\d+)\//, "");
  const seg = rel.split("/");
  const id = seg[seg.length - 1].replace(/\.prefab$/, "");
  // DLC5 露营自动门：功能门归核心层「门 / 自动门」，默认父级保持 Art/Scenery。
  if (id === "p_dlc5_door_01") {
    return { category: "mechanisms/doors", theme: null };
  }
  // 上游 common04 自定义模板 / 模块分料机（没有 prefabs/ 层级）。
  if (assetPath.includes("/common04/custom_counter/")) {
    return { category: id.includes("sink") ? "counters/sinks" : "counters/prep", theme: null };
  }
  if (assetPath.includes("/common04/custom_utensil/")) {
    return { category: "utensils/cooking", theme: null };
  }
  if (assetPath.includes("/Modules/IngredientSplitter/")) {
    return { category: "counters/prep", theme: null };
  }
  // Web 火锅专区（commonW1/prefabs/web/hotpot/）：六件统一独占分组（与 common03 原版并存双轨）
  if (seg[0] === "web" && seg[1] === "hotpot") {
    return { category: "hotpot/web", theme: null };
  }
  // 热水器（commonW5/prefabs/kettle/）：站台类，入酱料机同组（counters/service）。
  if (assetPath.includes("/commonW5/prefabs/kettle/")) {
    return { category: "counters/service", theme: null };
  }
  // 茶杯 / 茶杯堆（commonW5/prefabs/teacups/）：盘杯器具组。
  if (assetPath.includes("/commonW5/prefabs/teacups/")) {
    return { category: "utensils/plates", theme: null };
  }
  // 可上菜传送带站（commonW5/prefabs/mechanisms/）：机关组，与传送带站同组。
  if (assetPath.includes("/commonW5/prefabs/mechanisms/")) {
    return { category: "mechanisms", theme: null };
  }
  // 洗茶杯水槽 / 茶杯回收台（commonW5/prefabs/counters/）。
  if (assetPath.includes("/commonW5/prefabs/counters/")) {
    return { category: id.includes("sink") ? "counters/sinks" : "counters/service", theme: null };
  }
  if (seg[0] === "backgrounds" && seg.length > 1) {
    return { category: "art", theme: ART_THEME_ALIAS[seg[1]] ?? seg[1] };
  }
  if (seg[0] === "counters") {
    const sub = COUNTER_SUBCATEGORY[id] || "counters/service";
    return { category: sub, theme: null };
  }
  if (seg[0] === "utensils") {
    const sub = UTENSIL_SUBCATEGORY[id] || "utensils/tools";
    return { category: sub, theme: null };
  }
  if (seg[0] === "mechanisms") {
    const over = MECHANISM_CATEGORY_OVERRIDE[id];
    return over ? { category: over, theme: null } : { category: "mechanisms", theme: null };
  }
  if (seg[0] === "Player" || rel === "Player.prefab") return { category: "Player", theme: null };
  if (seg[0] === "art" && seg.length > 1) {
    return { category: "art", theme: ART_THEME_ALIAS[seg[1]] ?? seg[1] };
  }
  if (seg[0] === "art") return { category: "art", theme: "misc" };
  if (seg[0] === "decor" && seg[1] === "food") return { category: "decor/food", theme: null };
  if (seg[0] === "decor" && seg[1] === "recipes") return { category: "decor/recipes", theme: null };
  return { category: "other", theme: (ART_THEME_ALIAS[seg[0]] ?? seg[0]) || "misc" };
}

function layoutMetaFor(id, category) {
  if (category === "decor/food" || category === "decor/recipes") {
    return { layoutTier: "decor" };
  }
  if (category === "art" || category === "other") {
    const surf = surfaceMeta(id);
    if (surf.surfaceTier) return { layoutTier: "floor", ...surf };
    return { layoutTier: "decor", ...surf };
  }
  const surf = surfaceMeta(id);
  if (FLOOR_LAYERED_SURFACE_IDS.has(id)) {
    // 压力开关（含 DLC13 莲花）是核心层机关：仍按表面物铺地，但归核心层编辑/保存。
    return { layoutTier: "core", ...surf };
  }
  const meta = { layoutTier: "core", ...surf };
  const stack = UTENSIL_STACK[id];
  if (stack) meta.stack = stack;
  return meta;
}

/** 特殊表面机关：压力开关（含莲花压力开关）铺在地板上，但归核心层编辑/保存。 */
const FLOOR_LAYERED_SURFACE_IDS = new Set([
  "PressureSwitch",
  "dlc13_lotuspressureswitch_large",
  "dlc13_lotuspressureswitch_small",
]);

/** Match layout-editor/web/src/editor/catalog.ts isWaterBackgroundCat (no FX/props). */
function isWaterBackgroundId(id) {
  const lower = id.toLowerCase();
  if (/(pfx|splash|particle|wake|gun|lantern|waterwheel|mooncake|seagull|seaweed|seafloat|seawave)/.test(lower)) {
    return false;
  }
  if (id === "raft_water" || id === "city_water" || id === "dynamic_raft_water") return true;
  if (/waterbase|water_edge|mapwater/.test(lower)) return true;
  if (/(^|_)(water|river|ocean|poolwater|sea_plane|sea_shore)(_|$)/.test(lower)) return true;
  return false;
}

/** Legacy theme water prefabs that may live outside the normal common0x scan roots. */
const LEGACY_WATER_PREFAB_CANDIDATES = [
  {
    id: "city_water",
    theme: "city",
    paths: [
      "Assets/commonW1/prefabs/backgrounds/city/city_water.prefab",
      "Assets/common03/prefabs/core/themes/city_water.prefab",
      "Assets/common01/prefabs/art/city/city_water.prefab",
    ],
  },
  {
    id: "dynamic_raft_water",
    theme: "raft",
    paths: [
      "Assets/commonW1/prefabs/backgrounds/raft/dynamic_raft_water.prefab",
      "Assets/common03/prefabs/core/themes/dynamic_raft_water.prefab",
      "Assets/common01/prefabs/art/raft/dynamic_raft_water.prefab",
    ],
  },
];

function injectLegacyWaterPrefabs(items, measuredFootprints) {
  for (const spec of LEGACY_WATER_PREFAB_CANDIDATES) {
    if (items.some((it) => it.id === spec.id)) continue;
    for (const rel of spec.paths) {
      const full = path.join(repoRoot, rel);
      if (!fs.existsSync(full)) continue;
      const guid = readGuid(full + ".meta");
      if (!guid) continue;
      const { category } = categorize(rel);
      const measured = measuredFootprints.get(spec.id);
      const fp = FOOTPRINT_OVERRIDES[spec.id] || measured || { cellsX: 1, cellsZ: 1 };
      items.push({
        id: spec.id,
        guid,
        assetPath: rel.replace(/\\/g, "/"),
        category,
        theme: spec.theme,
        defaultParent: "Art",
        footprint: fp,
        ...heightFieldsFor(spec.id, measured),
        layoutTier: "decor",
      });
      console.log(`Injected legacy water prefab: ${spec.id} (${rel})`);
      break;
    }
  }
}

/** Floor/background classification for the floor layer. */
function surfaceMeta(id) {
  const lower = id.toLowerCase();
  let surfaceTier = null;
  let surfaceKind = null;

  if (id === "cooking_region_floorburner" || id === "dlc10_cooking_region_floorburner"
    || id === "web_cooking_region_floorburner" || id === "web_dlc10_cooking_region_floorburner") {
    // 火锅地面灶台：id 含 "floor" 会命中下方地板子串规则，但它是核心玩法物品
    // （counters/cooking，大锅叠放其上），绝不能归入地板层。此处显式短路。
  } else if (FLOOR_LAYERED_SURFACE_IDS.has(id)) {
    surfaceTier = "floor";
    surfaceKind = "solid";
  } else if (/^sky$|background/.test(lower)) {
    surfaceTier = "background";
    surfaceKind = "background";
  } else if (id === "raft_water" || id === "alien_gue" || id === "sand_01") {
    // Theme background planes (water / alien goo / sand), placed as backdrops
    // and switched via the background-theme dropdown.
    surfaceTier = "background";
    surfaceKind = "background";
  } else if (isWaterBackgroundId(id)) {
    // DLC / beach / camp water planes and coast strips — background layer only.
    surfaceTier = "background";
    surfaceKind = "background";
  } else if (/^dlc\d+_ground_/.test(lower)) {
    // OC1 大型地面（如 dlc5_ground_camp 露营地地面）：整块拉伸的地面预制件，视为地板
    surfaceTier = "floor";
    surfaceKind = "ground";
  } else if (/^raft_raft_/.test(lower)) {
    surfaceTier = "floor";
    surfaceKind = "raft";
  } else if (/floor|carpet|blacktiles|walkway/.test(lower)) {
    surfaceTier = "floor";
    if (/ice/.test(lower)) surfaceKind = "ice";
    else if (/snow/.test(lower)) surfaceKind = "snow";
    else if (/sand/.test(lower)) surfaceKind = "sand";
    else if (/alien/.test(lower)) surfaceKind = "alien";
    else if (/walkway/.test(lower)) surfaceKind = "walkway";
    else if (/carpet/.test(lower)) surfaceKind = "carpet";
    else if (/p_floor_section/.test(lower)) surfaceKind = "section";
    else surfaceKind = "solid";
  } else if (id === "Travelator") {
    surfaceTier = "floor";
    surfaceKind = "conveyor";
  }

  const out = {};
  if (surfaceTier) out.surfaceTier = surfaceTier;
  if (surfaceKind) out.surfaceKind = surfaceKind;
  return out;
}

function readPseudoPrefabSoGuid(prefabPath) {
  try {
    const txt = fs.readFileSync(prefabPath, "utf8");
    const m = txt.match(/pseudoPrefabSO:\s*\{fileID:\s*\d+,\s*guid:\s*([a-f0-9]+),/);
    return m ? m[1] : undefined;
  } catch {
    return undefined;
  }
}

/** commonW6 调色板去重键：去掉 wrapper/source 两层 hash 与副本序号。 */
function commonW6BaseId(id) {
  let b = id;
  for (let i = 0; i < 2; i++) b = b.replace(/_[0-9a-f]{8}$/i, "");
  return b.replace(/\s*\(\d+\)$/, "").trim().toLowerCase();
}

function walkPrefabs(dir, baseAssetsPath, out, measuredFootprints, onlyIds) {
  const baseAbs = path.resolve(repoRoot, baseAssetsPath);
  if (!fs.existsSync(dir)) return;
  for (const name of fs.readdirSync(dir)) {
    const full = path.join(dir, name);
    const stat = fs.statSync(full);
    if (stat.isDirectory()) {
      if (!onlyIds) walkPrefabs(full, baseAssetsPath, out, measuredFootprints);
    } else if (name.endsWith(".prefab")) {
      if (onlyIds && !onlyIds.has(name.replace(/\.prefab$/, ""))) continue;
      const assetPath = path
        .join(baseAssetsPath, path.relative(baseAbs, path.resolve(full)))
        .replace(/\\/g, "/");
      const id = name.replace(/\.prefab$/, "");
      const horde = HORDE_PREFABS[id];
      const isHorde = horde && assetPath === `${horde.root || HORDE_PREFAB_ROOT}/${id}.prefab`;
      const guid = readGuid(full + ".meta");
      if (!guid) continue;
      const { category, theme } = categorize(assetPath);
      // Priority: hand-authored override > Unity-measured (decor only) > 1x1.
      const isDecorCategory =
        category === "art" || category === "other" || category === "decor/food" || category === "decor/recipes";
      const measured = isDecorCategory ? measuredFootprints.get(id) : undefined;
      const fp =
        (horde && !isHorde ? undefined : FOOTPRINT_OVERRIDES[id]) ||
        measured ||
        { cellsX: 1, cellsZ: 1 };
      out.push({
        id,
        guid,
        assetPath,
        category,
        theme,
        defaultParent: DEFAULT_PARENT[category] || DEFAULT_PARENT[category.split("/")[0]] || "Art",
        footprint: fp,
        // Intrinsic model height (measured bounds size Y) for the height-range
        // palette filter AND the 3D view's box extrusion; baseY is the bottom
        // face offset from the pivot (centre-pivoted pots are negative).
        ...(isHorde ? {} : heightFieldsFor(id, measured)),
        ...layoutMetaFor(id, category),
        ...(isHorde ? { customStubKind: horde.kind } : {}),
        // CustomStub 依赖标签（web 打标 + 真机按需载入依据）
        ...(needsStubFor(id, assetPath) ? { needsStub: true } : {}),
        ...(category === "decor/food"
          ? {
              ingredientDecor: true,
              ingredientGuid: readPseudoPrefabSoGuid(full),
            }
          : {}),
        ...(category === "decor/recipes"
          ? {
              recipeDecor: true,
              recipeGuid: readPseudoPrefabSoGuid(full),
            }
          : {}),
      });
    }
  }
}

function buildPaletteGroups(byCategory) {
  const groups = [];

  for (const def of CORE_PALETTE) {
    const list = byCategory[def.key] || [];
    if (list.length === 0) continue;
    groups.push({
      key: def.key,
      labelZh: def.labelZh,
      labelEn: def.labelEn,
      layoutTier: "core",
      itemCount: list.length,
    });
  }

  // Floor / background surfaces (aggregated across all categories/themes).
  // 压力开关（FLOOR_LAYERED_SURFACE_IDS）留在核心「机关」分组，不并入地板/背景组。
  const surfaceItems = [];
  for (const key of Object.keys(byCategory)) {
    for (const it of byCategory[key]) {
      if (it.surfaceTier && !FLOOR_LAYERED_SURFACE_IDS.has(it.id)) surfaceItems.push(it);
    }
  }
  if (surfaceItems.length > 0) {
    groups.push({
      key: "surface/floor",
      labelZh: "地板 / 背景",
      labelEn: "Floor & background surfaces",
      layoutTier: "floor",
      itemCount: surfaceItems.length,
    });
    byCategory["surface/floor"] = surfaceItems;
  }

  const artKeys = Object.keys(byCategory)
    .filter((k) => k.startsWith("art/"))
    .sort((a, b) => {
      const ta = a.slice(4);
      const tb = b.slice(4);
      if (ta === "npc") return -1;
      if (tb === "npc") return 1;
      return ta.localeCompare(tb);
    });

  if ((byCategory["decor/food"] || []).length > 0) {
    groups.push({
      key: "decor/food",
      labelZh: "装饰 · 食材模型",
      labelEn: "Decor · food props",
      layoutTier: "decor",
      itemCount: byCategory["decor/food"].length,
    });
  }

  if ((byCategory["decor/recipes"] || []).length > 0) {
    groups.push({
      key: "decor/recipes",
      labelZh: "装饰 · 成品菜",
      labelEn: "Decor · plated dishes",
      layoutTier: "decor",
      itemCount: byCategory["decor/recipes"].length,
    });
  }

  for (const key of artKeys) {
    // 去重后为空的主题组不输出（跨库同名条目全部让位给更高优先级来源时）
    if (!byCategory[key] || byCategory[key].length === 0) continue;
    const theme = key.slice(4);
    const themeZh = ART_THEME_ZH[theme] || theme;
    const labelZh =
      theme === "npc" ? "装饰 · NPC 角色" : `装饰 · ${themeZh}`;
    groups.push({
      key,
      labelZh,
      labelEn: theme === "npc" ? "Decor · NPC" : `Decor · ${theme}`,
      layoutTier: "decor",
      itemCount: byCategory[key].length,
    });
  }

  const otherKeys = Object.keys(byCategory).filter(
    (k) =>
      !k.startsWith("art/") &&
      !k.startsWith("surface/") &&
      k !== "decor/food" &&
      k !== "decor/recipes" &&
      !CORE_PALETTE.some((c) => c.key === k)
  );
  for (const key of otherKeys.sort()) {
    if (!byCategory[key] || byCategory[key].length === 0) continue;
    groups.push({
      key,
      labelZh: `其他 · ${key}`,
      labelEn: key,
      layoutTier: "decor",
      itemCount: byCategory[key].length,
    });
  }

  return groups;
}

function tidyCatalogNameZh(zh) {
  if (!zh) return zh;
  return zh.replace(/\s*[×xX]\d+\s*$/u, "").trim();
}

// ---------------------------------------------------------------------------
// Shared asset index + Unity YAML field parsing
// ---------------------------------------------------------------------------

function listFilesRecursive(dir, filter) {
  const out = [];
  if (!fs.existsSync(dir)) return out;
  for (const name of fs.readdirSync(dir)) {
    const full = path.join(dir, name);
    const stat = fs.statSync(full);
    if (stat.isDirectory()) out.push(...listFilesRecursive(full, filter));
    else if (filter(name)) out.push(full);
  }
  return out;
}

function toAssetPath(absPath) {
  return path.relative(repoRoot, absPath).replace(/\\/g, "/");
}

/** guid -> { id, assetPath } for every asset under the given roots. */
function buildGuidIndex(roots) {
  const index = new Map();
  for (const root of roots) {
    const abs = path.join(repoRoot, root);
    for (const meta of listFilesRecursive(abs, (n) => n.endsWith(".meta"))) {
      const guid = readGuid(meta);
      if (!guid) continue;
      const assetPath = toAssetPath(meta.replace(/\.meta$/, ""));
      index.set(guid, { id: path.basename(assetPath).replace(/\.[^.]+$/, ""), assetPath });
    }
  }
  return index;
}

const REF_RE = /\{fileID:\s*\d+,\s*guid:\s*([a-f0-9]+),/;

function parseRefGuid(line) {
  const m = line.match(REF_RE);
  return m ? m[1] : null;
}

/** Minimal field extractor for PseudoPrefabSO / recipe ScriptableObject YAML. */
function parseUnityAsset(filePath) {
  const text = fs.readFileSync(filePath, "utf8");
  const lines = text.split("\n");
  const out = { compositionGuids: [], optionalGuids: [], sauceGuids: [] };
  let listTarget = null;
  for (const line of lines) {
    const trimmed = line.trim();
    let m;
    if ((m = trimmed.match(/^m_Script:\s*\{fileID:\s*\d+,\s*guid:\s*([a-f0-9]+)/))) {
      out.scriptGuid = m[1];
    } else if ((m = trimmed.match(/^(\w+):\s*(.*)$/))) {
      const key = m[1];
      const value = m[2];
      listTarget = null;
      if (key === "score") out.score = Number(value) || 0;
      else if (key === "uID") out.uID = Number(value) || 0;
      else if (key === "type") out.recipeType = Number(value) || 0;
      else if (key === "prefabName") out.prefabName = value;
      else if (key === "bundleName") out.bundleName = value;
      else if (key === "assetPath") out.targetAssetPath = value;
      else if (key === "recipeName") out.recipeName = value;
      else if (key === "cookingStepSO") out.cookingStepGuid = parseRefGuid(value);
      else if (key === "platingStepSO") out.platingStepGuid = parseRefGuid(value);
      else if (key === "compositionSOs") listTarget = out.compositionGuids;
      else if (key === "optionalSOs") listTarget = out.optionalGuids;
      else if (key === "sauceSOs") listTarget = out.sauceGuids;
    } else if (listTarget && trimmed.startsWith("- ")) {
      const guid = parseRefGuid(trimmed);
      if (guid) listTarget.push(guid);
    } else if (!trimmed.startsWith("-")) {
      listTarget = null;
    }
  }
  return out;
}

// ---------------------------------------------------------------------------
// Name fallbacks (mirror LayoutEditorManualLookup)
// ---------------------------------------------------------------------------

function fallbackNameZh(id) {
  if (!id) return "—";
  return id.endsWith("SO") ? id.slice(0, -2) : id;
}

function fallbackNameEn(id) {
  if (!id) return "—";
  const base = id.endsWith("SO") ? id.slice(0, -2) : id;
  return base.replace(/([a-z])([A-Z])/g, "$1 $2");
}

function loadDictionary() {
  if (!fs.existsSync(DICTIONARY_PATH)) {
    console.warn(`WARN: dictionary file missing: ${DICTIONARY_PATH}`);
    return new Map();
  }
  const raw = JSON.parse(fs.readFileSync(DICTIONARY_PATH, "utf8"));
  const map = new Map();
  for (const entry of raw.names || []) {
    if (entry && entry.id) map.set(entry.id, { zh: entry.zh, en: entry.en });
  }
  return map;
}

let commonW6NamesCache = null;
function loadCommonW6Names() {
  if (commonW6NamesCache) return commonW6NamesCache;
  const map = new Map();
  if (!fs.existsSync(COMMONW6_NAMES_PATH)) { commonW6NamesCache = map; return map; }
  const raw = JSON.parse(fs.readFileSync(COMMONW6_NAMES_PATH, "utf8"));
  for (const entry of raw.names || []) {
    if (entry && entry.id) map.set(entry.id.toLowerCase(), { zh: entry.zh, en: entry.en });
  }
  commonW6NamesCache = map;
  return map;
}

/** Footprints + display names from commonW1 background manifest. */
function loadCommonW1Manifest() {
  const manifestPath = path.join(__dirname, "data/commonw1-backgrounds.json");
  if (!fs.existsSync(manifestPath)) {
    console.warn(`WARN: commonW1 manifest missing: ${manifestPath}`);
    return { names: new Map(), footprints: {} };
  }
  const raw = JSON.parse(fs.readFileSync(manifestPath, "utf8"));
  const names = new Map();
  const footprints = {};
  for (const item of raw.items || []) {
    if (!item?.id) continue;
    if (item.zh) names.set(item.id, { zh: item.zh, en: item.en || item.id });
    if (item.cellsX > 0 && item.cellsZ > 0) {
      footprints[item.id] = { cellsX: item.cellsX, cellsZ: item.cellsZ };
    }
  }
  return { names, footprints };
}

/** Lookup order: names-dictionary.json -> commonW6 names -> 使用手册.md -> id fallback. */
function lookupName(dictionary, idToRow, id) {
  // commonW6 的资产名带 1~2 层 _<8位hash> 后缀；先剥掉再查词典。
  const bases = [id];
  let b = id;
  for (let i = 0; i < 2; i++) {
    const next = b.replace(/_[0-9a-f]{8}$/i, "");
    if (next === b) break;
    b = next;
    bases.push(b);
  }
  const commonW6 = loadCommonW6Names();
  for (let i = 0; i < bases.length; i++) {
    const key = bases[i];
    const low = key.toLowerCase();
    const alias = key.replace(/\s+/g, "_");
    const dict = dictionary.get(key) || dictionary.get(low) || dictionary.get(key.replace(/SO$/, ""))
      || dictionary.get(alias) || dictionary.get(alias.toLowerCase());
    if (dict?.zh) {
      let zh = dict.zh;
      const suffix = key.match(/\s*\((\d+)\)$/);
      if (suffix && i > 0 && !new RegExp("(^|[ ·-])" + suffix[1] + "$").test(zh)) zh += " ·" + suffix[1];
      return { nameZh: zh, nameEn: dict.en || fallbackNameEn(key) };
    }
    const w6 = commonW6.get(low);
    if (w6?.zh) return { nameZh: w6.zh, nameEn: w6.en || fallbackNameEn(key) };
    const row = idToRow.get(key) || idToRow.get(low) || idToRow.get(key.replace(/SO$/, ""));
    if (row?.zh) {
      let zh = tidyCatalogNameZh(row.zh);
      const suffix = key.match(/\s*\((\d+)\)$/);
      if (suffix && i > 0 && !new RegExp("(^|[ ·-])" + suffix[1] + "$").test(zh)) zh += " ·" + suffix[1];
      return { nameZh: zh, nameEn: row.en || fallbackNameEn(key) };
    }
  }
  return {
    nameZh: tidyCatalogNameZh(fallbackNameZh(id)),
    nameEn: fallbackNameEn(id),
  };
}

/** "core" / "custom" / "dlcXX" / "levelset" from an asset path.
 *  common03 通用内容按 dlc 子目录归 dlcXX，无 dlc 目录则归 core（无 web 分组）。 */
function foodGroupOf(assetPath) {
  if (assetPath.includes("/commonW2/")) return assetPath.includes("/custom_recipes/burger/") ? "burger" : "commonw2";
  if (assetPath.includes("/commonW6/")) return "commonw6";
  if (assetPath.includes("/commonW3/")) return "commonw3";
  // commonW5 增量库（卷饼菜谱 / Web 食材）独立分组。
  if (assetPath.includes("/commonW5/")) return "commonw5";
  if (assetPath.includes("/custom_recipes/")) return "levelset";
  // 旧 Web 拷贝目录（机制已废弃，仅兼容历史数据）：无 dlc 目录 → core。
  if (assetPath.includes("/custom_ingredients/")) return "levelset";
  if (assetPath.includes("/CustomRecipes/")) return "custom";
  const m = assetPath.match(/\/(dlc\d+)\//);
  if (m) return m[1];
  return "core";
}

// ---------------------------------------------------------------------------
// Food scans
// ---------------------------------------------------------------------------

/** 全部关卡集的 custom_web（及旧 custom_ingredients）子目录（历史拷贝）。 */
function levelSetCustomDirs(sub) {
  const dirs = [];
  const setsRoot = path.join(repoRoot, "Assets/LevelSets");
  if (!fs.existsSync(setsRoot)) return dirs;
  for (const setName of fs.readdirSync(setsRoot)) {
    for (const dirName of ["custom_web", "custom_ingredients"]) {
      const d = path.join(setsRoot, setName, dirName, sub);
      if (fs.existsSync(d)) dirs.push(toAssetPath(d));
    }
  }
  return dirs;
}

/** Canonical ingredient id: lowercase prefabName when it diverges from filename;
 *  core *SO assets keep filename (FlourSO prefabName=Flour → FlourSO). */
function ingredientCatalogId(fields, fileId) {
  if (/choppedbun/i.test(fileId || "")) return fileId;
  const pn = fields.prefabName && String(fields.prefabName).trim();
  if (!pn || pn === fileId) return fileId;
  if (fileId.endsWith("SO") && !pn.endsWith("SO")) return fileId;
  if (pn === pn.toLowerCase()) return pn;
  return fileId;
}

function scanIngredients(dictionary, idToRow) {
  // 通用内容（common03）条目 guid 稳定（.meta 随库提交），静态 json 即权威来源；
  // 不扫关卡集 custom_web/custom_ingredients 旧拷贝（机制已废弃）。
  const roots = [
    "Assets/common01/food/Ingredients",
    "Assets/common02/food/Ingredients",
    "Assets/common03/food/Ingredients",
    // commonW1：上游已删、按需保留的用户食材包装（dlc11_ketchup/mustard、
    // dlc09_whippedcream 等，位于 pseudo_prefab_so/<dlc>/food/）
    "Assets/commonW1/pseudo_prefab_so/dlc11/food",
    "Assets/commonW1/pseudo_prefab_so/dlc09/food",
    // commonW5：辣椒 / 茶叶 / 葱（本地 prefab 直引）。
    "Assets/commonW5/pseudo_prefab_so/food",
  ];
  const list = [];
  const seen = new Set();
  for (const root of roots) {
    for (const file of listFilesRecursive(path.join(repoRoot, root), (n) => n.endsWith(".asset"))) {
      const fields = parseUnityAsset(file);
      if (fields.scriptGuid !== SCRIPT_GUID.PseudoPrefabSO) continue;
      const guid = readGuid(file + ".meta");
      if (!guid || !seen.add(guid)) continue;
      const assetPath = toAssetPath(file);
      const fileId = path.basename(file, ".asset");
      const id = ingredientCatalogId(fields, fileId);
      list.push({
        guid,
        id,
        ...lookupName(dictionary, idToRow, id),
        assetPath,
        group: foodGroupOf(assetPath),
        // node 型（目标非 .prefab）：无实体 prefab，食材箱/生成器不可用
        ...(fields.targetAssetPath && !/\.prefab$/i.test(fields.targetAssetPath)
          ? { nodeOnly: true }
          : {}),
      });
    }
  }
  list.sort((a, b) => a.nameZh.localeCompare(b.nameZh));
  return list;
}

function loadKnowledge() {
  if (!fs.existsSync(KNOWLEDGE_PATH)) {
    console.warn(`WARN: knowledge file missing: ${KNOWLEDGE_PATH}`);
    return { recipes: {}, skip: [], cookSteps: [] };
  }
  const raw = JSON.parse(fs.readFileSync(KNOWLEDGE_PATH, "utf8"));
  const recipes = {};
  for (const entry of raw.recipes || []) recipes[entry.id] = entry;
  return {
    recipes,
    skip: new Set(raw.skip || []),
    cookSteps: new Set(raw.cookSteps || []),
  };
}

// Utensil / workstation sets per cooking step (mirrors StepUtensils in
// LayoutEditorRecipeKnowledge.cs). First entry = station, last = cooking vessel.

/** 面粉/蛋家族（与 recipeKnowledge.ts 的 FLOUR/EGG_INGREDIENTS 一致）：
 *  面粉系菜谱（蛋糕/松饼/月饼/派/布丁）的搅拌分组判定用。 */
const FLOUR_INGREDIENTS = new Set(["FlourSO", "dlc09_flour", "dlc13_flour"]);
const EGG_INGREDIENTS = new Set(["EggSO", "DLC05_Egg", "dlc09_egg", "dlc13_egg"]);
// 汉堡类需要煎制的肉排/鸡排叶食材（镜像 recipeGroups.ts BURGER_COOKED_INGREDIENTS）
const BURGER_COOKED_INGREDIENTS = new Set(["MeatSO", "dlc04_meat", "dlc10_meat", "dlc08_chicken", "NuggetChickenSO"]);
const STEP_UTENSILS = {
  Pot: ["Cooker", "Pot"],
  FryingPan: ["Cooker", "FryPan"],
  DeepFatFryer: ["FryingStation", "FrierBasket"],
  OvenTray: ["Oven"],
  Steamer: ["Cooker", "Steamer"],
  Mixer: ["Mixer", "MixerBowl", "Oven"],
  Blender: ["Blender", "BlenderCup"],
  GriddlePan: ["Campfire", "GriddlePan"],
  KebabSkewer: ["Barbeque", "Skewer"],
  ToastingFork: ["Campfire", "ToastingFork"],
  MixingBowl: ["Mixer", "MixerBowl"],
  HotPot: ["web_cooking_region_floorburner", "web_utensil_large_pot_01"],
  RoastingTray: ["Oven", "utensil_roasting_tray"],
  // 蛋糕模具没有独立道具：容器就是搅拌碗（连碗进烤箱）
  OvenCakeTin: ["Oven", "MixerBowl"],
};

/** Recipe-book ingredient grouping (mirrors ComputeCookingGroups in LayoutEditorRecipeKnowledge.cs).
 *  Rules (evaluated in order):
 *  - 半成品：直接按自身烹饪步骤成组。
 *  - 煎锅中间产物覆盖：汉堡肉排 → FryingPan，面包胚/生菜保持生。
 *  - 寿司：只有寿司米煮（Pot），鱼/虾/海苔生食，不进蒸笼。
 *  - 卷饼：米饭煮，卷饼皮不处理，其余煎。
 *  - 棉花糖饼干：只有棉花糖烤，其余不处理。
 *  - 意面：意面煮，其余食材各自煎（分开成组）。
 *  - 炸物：所有食材分别炸（分开成组）。
 *  - 面糊/面团（含面粉，非蛋糕族）：**全部食材一起搅拌**；最终锅具图标作为标记组追加
 *    （前端 mergeFinalMarkers 合并为一格双图标，如 烧麦 = 搅拌碗 + 蒸笼）。
 *  - 蛋糕/布丁：全部食材搅拌碗，烤箱为空标记组（与松饼/烧麦同语义）。 */
function computeCookingGroups(recipe, allRecipes, cookSteps, byId) {
  const { cookingStep: finalStep, ingredients, type, intermediate } = recipe;
  if (!ingredients || !ingredients.length) return [];
  const isCookStep = (s) => !!s && cookSteps.has(s);

  if (intermediate) {
    const step = isCookStep(finalStep) ? finalStep : "";
    return [{ step, utensils: STEP_UTENSILS[step] || [], ingredients }];
  }

  // Mixed 类型自定义菜谱：
  //  - 若自身烹饪步骤本身就是混合步骤（Blender / Mixer / MixingBowl），
  //    该步骤即搅拌本身 → 只显示该混合图标（单图标，如冰蓝莓沙 = 搅拌机）。
  //  - Web/官方果汁（Mixed + Glass / type=smoothie）：无 cookingStep 时走 Blender。
  //  - 否则先搅拌（MixingBowl）再烹饪（最终步骤标记，并入同格双图标），
  //    例：面团+肉搅拌 → MixingBowl 组 + 烹饪步骤标记组。
  if (recipe.mixing) {
    let mixStep = finalStep;
    if (mixStep !== "Blender" && mixStep !== "Mixer" && mixStep !== "MixingBowl") {
      const flourBranch =
        ingredients.some((i) => FLOUR_INGREDIENTS.has(i)) && ingredients.some((i) => EGG_INGREDIENTS.has(i));
      const smoothie =
        !flourBranch &&
        !isCookStep(finalStep) &&
        (type === "smoothie" || recipe.platingStep === "Glass");
      mixStep = smoothie ? "Blender" : "MixingBowl";
    }
    if (mixStep === "Blender" || mixStep === "Mixer" || mixStep === "MixingBowl") {
      return [{ step: mixStep, utensils: STEP_UTENSILS[mixStep] || [], ingredients: [...ingredients] }];
    }
    const groups = [{ step: "MixingBowl", utensils: STEP_UTENSILS["MixingBowl"] || [], ingredients: [...ingredients] }];
    if (isCookStep(finalStep)) {
      groups.push({ step: finalStep, utensils: STEP_UTENSILS[finalStep] || [], ingredients: [] });
    }
    return groups;
  }

  // 自定义菜谱的"工序"分组：按直接组成展开
  // —— 每个子菜谱（含烹饪步骤的）单独成组，互不合并；子菜谱为 Mixed（mixing）时即使无
  //    cookingStep 也按 MixingBowl 成组（搅拌）；普通食材归生组。组成顺序即组顺序。
  // 例：「炸薯条+炸鱼排+蘑菇汤」套餐中炸薯条与炸鱼排即使同为 DeepFatFryer 也分开显示；
  //    CheesePrawn = 面糊（Mixed 子菜谱）搅拌 + 炸制（自身烹饪步骤标记）。
  // 有自身烹饪步骤（两阶段，如炒饭）：已烹饪子菜谱步骤作该食材角标（米 → Pot 角标），
  //    普通食材并入主框，自身步骤作主图标（煎锅）；仅搅拌子菜谱 → 搅拌框 + 自身步骤标记；
  //    全生食材组成（如 Fried2_Shrimp）→ 自身烹饪步骤包裹全部（单框）。
  // 纯叶食材组成（如汤的 TomatoSO/EggSO）不是子菜谱，不应走分步展开。
  //（镜像 LayoutEditorRecipeKnowledge.cs / recipeGroups.ts）
  // 布丁（pudding）组成只有面糊中间产物，展示与蛋糕一致（搅拌 + 烤箱），走面粉分支。
  if (recipe.compositionIds && recipe.compositionIds.length > 0 && !recipe.intermediate && type !== "pudding") {
    const hasStepSub = recipe.compositionIds.some((cid) => {
      const sub = byId.get(cid);
      return !!sub && (isCookStep(sub.cookingStep) || sub.mixing);
    });
    if (hasStepSub) {
      const finalHasStep = isCookStep(finalStep);
      const compResult = [];
      const compPlain = [];
      const customMixSubIds = [];
      const badgeSteps = {};
      const mainIngs = [];
      const keepBoxes = [];
      const subGroups = new Map();
      // 烹饪类子菜谱按出现次数计数：重复的煎/炸子菜谱（如两块煎肉排）各自成锅。
      const cookOccur = new Map();
      const pushSubGroup = (step, compId, ings, splitEach) => {
        let key = step + "::" + compId;
        if (splitEach) {
          const n = (cookOccur.get(key) || 0) + 1;
          cookOccur.set(key, n);
          key = key + "#" + n;
        }
        if (!subGroups.has(key)) {
          subGroups.set(key, { step, utensils: STEP_UTENSILS[step] || [], ingredients: [] });
        }
        for (const ing of ings) subGroups.get(key).ingredients.push(ing);
      };
      for (const compId of recipe.compositionIds) {
        const sub = byId.get(compId);
        if (sub && (sub.ingredients || []).length > 0) {
          const subCook = isCookStep(sub.cookingStep) ? sub.cookingStep : "";
          if (sub.mixing && subCook) {
            // 搅拌+烹饪的中间产物（如 搅拌+烤箱）：搅拌组 + 紧随的空标记组，
            // 前端 mergeFinalMarkers 合并为一格双图标（搅拌碗 + 烹饪步骤）
            pushSubGroup("MixingBowl", compId, sub.ingredients);
            pushSubGroup(subCook, compId, []);
            continue;
          }
          const subStep = subCook || (sub.mixing ? "MixingBowl" : "");
          if (sub.isCustom && sub.mixing && !subCook) customMixSubIds.push(compId);
          if (!subStep) {
            for (const ing of sub.ingredients) compPlain.push(ing);
            continue;
          }
          // 纯烹饪类子菜谱（煎肉排/炸物）：每次出现各自成锅，不并入同组
          pushSubGroup(subStep, compId, sub.ingredients, !!subCook && !sub.mixing);
        } else {
          compPlain.push(compId);
        }
      }
      if (finalHasStep) {
        // 两阶段烹饪：搅拌子菜谱保留独立搅拌框；已烹饪子菜谱步骤作食材角标并入主框
        for (const [key, g] of subGroups) {
          // Mixer / MixingBowl 都是搅拌步骤（如月饼引用的面糊 Mixer 中间产物）
          if (g.step === "MixingBowl" || g.step === "Mixer") {
            keepBoxes.push(g);
            continue;
          }
          // 搅拌+烹饪子菜谱的空标记组（烹饪步骤）：跟随搅拌框，前端合并为同格双图标
          if (g.ingredients.length === 0) {
            keepBoxes.push(g);
            continue;
          }
          for (const ing of g.ingredients) {
            mainIngs.push(ing);
            (badgeSteps[ing] = badgeSteps[ing] || []).push(g.step);
          }
        }
        for (const ing of compPlain) mainIngs.push(ing);
        // 终锅只有自定义 Mixed 节点时不单独成框（镜像 recipeGroups.ts）。
        if (mainIngs.length > 0) {
          for (const id of customMixSubIds) mainIngs.push(id);
        }
        compResult.push(...keepBoxes);
        if (mainIngs.length) {
          compResult.push({
            step: finalStep,
            utensils: STEP_UTENSILS[finalStep] || [],
            ingredients: mainIngs,
            ingredientSteps: Object.keys(badgeSteps).length ? badgeSteps : undefined,
          });
        } else if (keepBoxes.length) {
          compResult.push({ step: finalStep, utensils: STEP_UTENSILS[finalStep] || [], ingredients: [] });
        } else {
          compResult.push({ step: finalStep, utensils: STEP_UTENSILS[finalStep] || [], ingredients: compPlain });
        }
      } else {
        if (compPlain.length) compResult.unshift({ step: "", utensils: [], ingredients: compPlain });
        for (const g of subGroups.values()) compResult.push(g);
      }
      return compResult;
    }
    // 全生食材组成 + 自身烹饪步骤：包裹全部（如 Fried2_Shrimp 鱼虾同框）
    if (isCookStep(finalStep)) {
      return [{ step: finalStep, utensils: STEP_UTENSILS[finalStep] || [], ingredients: recipe.ingredients || recipe.compositionIds }];
    }
  }

  const prep = new Map(); // ingredient -> step ("" = raw)

  if (finalStep === "FryingPan") {
    const candidates = allRecipes
      .filter(
        (r) =>
          r.intermediate &&
          isCookStep(r.cookingStep) &&
          (r.cookingStep === "FryingPan" || r.cookingStep === "MixingBowl") &&
          (r.ingredients || []).length > 0 &&
          (r.ingredients || []).every((ing) => ingredients.includes(ing))
      )
      .sort((a, b) => b.ingredients.length - a.ingredients.length || a.id.localeCompare(b.id));
    for (const cand of candidates) {
      for (const ing of cand.ingredients) {
        if (!prep.has(ing)) prep.set(ing, cand.cookingStep);
      }
    }
  }

  // 食材本身是半成品（如月饼引用搅拌面糊 dlc13_mixedflouregg*）：
  // 按半成品自身的烹饪步骤成组；最终烹饪步骤（烤箱）作为标记组追加。
  let interBranch = false;
  {
    for (const ing of ingredients) {
      const sub = byId.get(ing);
      if (sub && sub.intermediate && isCookStep(sub.cookingStep)) {
        if (!prep.has(ing)) prep.set(ing, sub.cookingStep);
        interBranch = true;
      }
    }
  }

  let flourBranch = false;
  let finalMarkerStep = "";
  const cakeLike = type === "cake" || type === "pudding";
  if (type === "sushi") {
    // 实际菜谱：寿司米进煮锅（BoiledSushiRice = Pot），鱼/虾/海苔生食，不进蒸笼。
    for (const ing of ingredients) {
      prep.set(ing, ing === "SushiRiceSO" || ing === "RiceSO" ? "Pot" : "");
    }
  } else if (type === "burrito") {
    for (const ing of ingredients) {
      prep.set(ing, ing === "TortillaSO" ? "" : ing === "SushiRiceSO" || ing === "RiceSO" ? "Pot" : "FryingPan");
    }
  } else if (type === "smores") {
    for (const ing of ingredients) {
      prep.set(ing, ing === "DLC05_Marshmallow" ? "ToastingFork" : "");
    }
  } else if (finalStep === "Pot" && ingredients.includes("PastaSO")) {
    for (const ing of ingredients) {
      prep.set(ing, ing === "PastaSO" ? "Pot" : "FryingPan");
    }
  } else if (type === "hotdog") {
    // 只有热狗肠需要煮；洋葱单独煎；面包/芥末/番茄酱无需烹饪
    // （含 common03 正式版新 id：DLC08_Frankfurter 等）
    for (const ing of ingredients) {
      prep.set(ing, ing === "frankfurter" || ing === "dlc11_frankfurter" || ing === "DLC08_Frankfurter" ? "Pot" : ing === "dlc08_onion" || ing === "dlc11_onion" ? "FryingPan" : "");
    }
  } else if (type === "burger") {
    // 汉堡：只有肉排/鸡排需要煎（FryingPan）；面包/菠萝/生菜/番茄/黄瓜/芝士保持生。
    // 多块肉排各自成锅（splitPerIngredient 处理）。
    for (const ing of ingredients) {
      prep.set(ing, BURGER_COOKED_INGREDIENTS.has(ing) ? "FryingPan" : "");
    }
  } else if (type === "hotchocolate") {
    // 全程只有牛奶+巧克力需要煮；奶油/棉花糖是单独的（无需烹饪）
    for (const ing of ingredients) {
      prep.set(ing, ing === "milk" || ing === "dlc09_milk" || ing === "DLC03_Milk" || ing === "dlc03_chocolate" || ing === "dlc09_chocolate" || ing === "DLC03_Chocolate" ? "Pot" : "");
    }
  } else if (type === "float") {
    // 冰淇淋汽水：汽水单独（无需搅拌）；牛奶/口味/冰块进搅拌机（Blender）
    for (const ing of ingredients) {
      prep.set(ing, ing === "orangesoda" || ing === "rootbeer" || ing === "DLC11_OrangeSoda" || ing === "DLC11_RootBeer" ? "" : "Blender");
    }
  } else if ((finalStep === "DeepFatFryer" && type !== "donut") || (type === "fry" && !isCookStep(finalStep))) {
    // 名称前缀推断的 fry（如 FriedEgg）不得覆盖显式烹饪步骤（FryingPan 等）；
    // 甜甜圈走搅拌+炸篮分支（flourBranch）
    for (const ing of ingredients) prep.set(ing, "DeepFatFryer");
  } else if (
    cakeLike ||
    (ingredients.some((i) => FLOUR_INGREDIENTS.has(i)) && finalStep !== "Mixer" && finalStep !== "MixingBowl")
  ) {
    // 蛋糕/布丁、面糊/面团（松饼/烧麦）：**全部食材一起进搅拌碗**，终锅退化为空标记组
    //   —— bundle 实测原版就是这条链：SteamedSpecial_Carrot ← MixedFlourCarrot
    //   （面粉+胡萝卜整体搅拌）→ Steamer；Pancake_Chocolate ← MixedFlourEggChocolate
    //   （面粉+蛋+巧克力整体搅拌）→ FryingPan。此前把非面粉食材丢进终锅，既让卡片
    //   显示成两个独立框，也让自动填充往蒸笼/煎锅塞生食材（顶掉原版 lookup，
    //   这道菜在游戏里直接做不出来）。
    // 面粉/蛋判定用全家族集合（FlourSO/dlc09/dlc13 变体），dlc 变体菜谱同样分组。
    flourBranch = true;
    finalMarkerStep = cakeLike ? "OvenTray" : isCookStep(finalStep) ? finalStep : "";
    for (const ing of ingredients) {
      prep.set(ing, "MixingBowl");
    }
  }

  const anyAssigned = [...prep.values()].some((s) => s !== "");
  const fallbackStep = anyAssigned ? "" : isCookStep(finalStep) ? finalStep : "";
  for (const ing of ingredients) {
    if (!prep.has(ing)) prep.set(ing, fallbackStep);
  }

  const groupMap = new Map();
  const order = [];
  for (const ing of ingredients) {
    const st = prep.get(ing);
    if (!groupMap.has(st)) {
      groupMap.set(st, []);
      order.push(st);
    }
    groupMap.get(st).push(ing);
  }

  const ordered = order.filter((s) => s !== "");
  const markerStep =
    flourBranch && finalMarkerStep
      ? finalMarkerStep
      : (flourBranch || interBranch) && isCookStep(finalStep)
        ? finalStep
        : "";
  if (markerStep && isCookStep(markerStep) && !groupMap.has(markerStep) && order.length > 0) {
    ordered.push(markerStep);
  }

  const splitPerIngredient =
    (finalStep === "DeepFatFryer" && type !== "donut") || (type === "fry" && !isCookStep(finalStep)) || (finalStep === "Pot" && ingredients.includes("PastaSO")) || type === "burger";

  const result = [];
  if (groupMap.has("")) result.push({ step: "", utensils: [], ingredients: groupMap.get("") });
  for (const st of ordered) {
    const ings = groupMap.get(st) || [];
    if (splitPerIngredient && st !== "" && ings.length > 1) {
      for (const ing of ings) {
        result.push({ step: st, utensils: STEP_UTENSILS[st] || [], ingredients: [ing] });
      }
    } else {
      result.push({ step: st, utensils: STEP_UTENSILS[st] || [], ingredients: ings });
    }
  }
  return result;
}

function loadAudioKnowledge() {
  const empty = {
    baseBundles: ["bundle47"],
    alwaysLoadedBundles: ["bundle18"],
    mandatoryDirectoryIds: [],
    directoryEvents: [],
    themes: [],
    deathThemes: [],
    ambienceLabels: [],
    itemAudioRules: [],
  };
  if (!fs.existsSync(AUDIO_KNOWLEDGE_PATH)) {
    console.warn(`WARN: audio knowledge file missing: ${AUDIO_KNOWLEDGE_PATH}`);
    return empty;
  }
  try {
    const raw = JSON.parse(fs.readFileSync(AUDIO_KNOWLEDGE_PATH, "utf8"));
    return {
      baseBundles: raw.baseBundles || empty.baseBundles,
      alwaysLoadedBundles: raw.alwaysLoadedBundles || empty.alwaysLoadedBundles,
      mandatoryDirectoryIds: raw.mandatoryDirectoryIds || [],
      directoryEvents: raw.directoryEvents || [],
      themes: raw.themes || [],
      deathThemes: raw.deathThemes || [],
      ambienceLabels: raw.ambienceLabels || [],
      itemAudioRules: raw.itemAudioRules || [],
    };
  } catch (e) {
    console.warn(`WARN: audio knowledge file unreadable: ${e.message}`);
    return empty;
  }
}

// Mirrors recipeGroups.ts / LayoutEditorRecipeKnowledge.ComputeSaladSubgroups.
function deriveSaladSubgroups(r) {
  if (r.type !== "salad" || r.group === "levelset" ||
      (r.assetPath ?? "").replace(/\\/g, "/").startsWith("Assets/LevelSets/")) return [];
  const ingredients = r.ingredients ?? [];
  const leaves = ingredients.filter((id) => !["mustard", "DLC08_Mustard", "dlc11_mustard", "ketchup", "DLC08_Ketchup", "dlc11_ketchup"].includes(id));
  if (leaves.length > 0 && leaves.every((id) => ["LettuceSO", "TomatoSO", "CucumberSO"].includes(id)))
    return ["non_dlc11_official"];
  const mustard = ingredients.some((id) => ["mustard", "DLC08_Mustard", "dlc11_mustard"].includes(id));
  const ketchup = ingredients.some((id) => ["ketchup", "DLC08_Ketchup", "dlc11_ketchup"].includes(id));
  const groups = [mustard ? (ketchup ? "both_sauces" : "mustard_only") : (ketchup ? "ketchup_only" : "no_sauce")];
  if (r.isCustom === false) groups.push("official");
  return groups;
}

const WEB_RECIPE_ROOTS = [2, 3, 5, 6].map(n => `Assets/commonW${n}/custom_recipes`);

function scanRecipes(dictionary, idToRow, guidIndex, knowledge, ingredientIds) {
  // 通用内容（common03）菜谱 guid 稳定（.meta 随库提交），静态 json 即权威来源；
  // 不扫关卡集 custom_web 旧拷贝（机制已废弃）。
  const roots = [
    "Assets/common01/food/Recipes",
    "Assets/common01/food/CustomRecipes",
    "Assets/common02/food/Recipes",
    "Assets/common03/food/Recipes",
    // 上游剧情菜谱/模型库（knowledge 未收录时按原资产回退展示）。
    "Assets/common03/food/Recipes_Patch",
    "Assets/commonW1/pseudo_prefab_so/dlc11/food",
    ...WEB_RECIPE_ROOTS,
  ];
  const customByGuid = new Map();
  const originalByGuid = new Map();
  let originals = [];
  for (const root of roots) {
    for (const file of listFilesRecursive(path.join(repoRoot, root), (n) => n.endsWith(".asset"))) {
      const fields = parseUnityAsset(file);
      const isCustom =
        fields.scriptGuid === SCRIPT_GUID.CustomRecipeSO ||
        fields.scriptGuid === SCRIPT_GUID.CustomRecipeOptionalBurgerSO ||
        fields.scriptGuid === SCRIPT_GUID.CustomRecipeOptionalPizzaSO ||
        fields.scriptGuid === SCRIPT_GUID.CustomRecipeOptionalSandwichSO;
      const isOriginal = fields.scriptGuid === SCRIPT_GUID.PseudoPrefabSORecipe;
      if (!isCustom && !isOriginal) continue;
      const guid = readGuid(file + ".meta");
      if (!guid) continue;
      const entry = { file, guid, id: path.basename(file, ".asset"), assetPath: toAssetPath(file), fields, isCustom };
      if (isCustom) customByGuid.set(guid, entry);
      else {
        originals.push(entry);
        originalByGuid.set(guid, entry);
      }
    }
  }

  const list = [];
  const skipped = [];
  const webNames = new Map();
  for (const root of WEB_RECIPE_ROOTS) {
    const file = path.join(repoRoot, root, "names.json");
    if (!fs.existsSync(file)) continue;
    const { names } = JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
    webNames.set(root, new Map((names ?? []).map(n => [n.id, n])));
  }

  for (const entry of customByGuid.values()) {
    // Internal partial-state anchors stay indexed for recursive dependencies, not catalog choices.
    if (entry.id.startsWith("Web_SauceSalad_Optional_")) continue;
    const { fields } = entry;
    const ingredientIds = [];
    const stats = { ings: 0, cooks: 0 };
    const seenCustom = new Set();
    const expand = (guid) => {
      const sub = customByGuid.get(guid);
      if (sub) {
        if (seenCustom.has(guid)) return;
        seenCustom.add(guid);
        const stepId = sub.fields.cookingStepGuid ? guidIndex.get(sub.fields.cookingStepGuid)?.id || "" : "";
        if (sub.fields.cookingStepGuid && knowledge.cookSteps.has(stepId)) stats.cooks++;
        for (const g of sub.fields.compositionGuids) expand(g);
        seenCustom.delete(guid); // Prevent cycles, but keep repeated portions.
        return;
      }
      // 官方成品菜（PseudoPrefabSORecipe）：按知识库展开为底层叶食材，
      // 而不是把菜谱 id 本身当食材（镜像 LayoutEditorRecipeKnowledge.Collect）
      const orig = originalByGuid.get(guid);
      if (orig) {
        const k = knowledge.recipes[orig.id] || knowledge.recipes[`${orig.fields.prefabName}_SO`];
        if (k && (k.ingredients || []).length > 0) {
          stats.ings += k.ingredients.length;
          for (const ing of k.ingredients) ingredientIds.push(ing);
          return;
        }
      }
      stats.ings++;
      const leaf = guidIndex.get(guid);
      const leafId = leaf ? leaf.id : guid;
      ingredientIds.push(leafId);
    };
    if (fields.cookingStepGuid) {
      const stepId = guidIndex.get(fields.cookingStepGuid)?.id || "";
      if (knowledge.cookSteps.has(stepId)) stats.cooks++;
    }
    seenCustom.add(entry.guid);
    for (const g of fields.compositionGuids) expand(g);

    const step = fields.cookingStepGuid ? guidIndex.get(fields.cookingStepGuid)?.id || "" : "";
    const ingredientCount = stats.ings > 0 ? stats.ings : ingredientIds.length;
    const group = foodGroupOf(entry.assetPath);
    const rawScore = fields.score || 0;
    const score = entry.assetPath.includes("/common03/") && rawScore > 0 ? estimateCommon03RecipeScore(entry.id, step, ingredientIds) : rawScore;
    const parts = entry.assetPath.split("/");
    const names = webNames.get(parts.slice(0, 3).join("/"));
    const webName = names?.get(entry.id);
    const family = parts[3] === "milk_tea" ? "milktea" : parts[3];
    const optionalKind = fields.scriptGuid === SCRIPT_GUID.CustomRecipeOptionalBurgerSO ? "burger"
      : fields.scriptGuid === SCRIPT_GUID.CustomRecipeOptionalPizzaSO ? "pizza"
      : fields.scriptGuid === SCRIPT_GUID.CustomRecipeOptionalSandwichSO ? "sandwich" : "";
    list.push({
      guid: entry.guid,
      id: entry.id,
      ...lookupName(dictionary, idToRow, entry.id),
      ...(webName ? { nameZh: webName.zh, nameEn: webName.en } : {}),
      ...(optionalKind ? { optionalKind } : {}),
      assetPath: entry.assetPath,
      cookingStep: step,
      ...(names ? { platingStep: fields.platingStepGuid ? guidIndex.get(fields.platingStepGuid)?.id || "" : "" } : {}),
      ingredients: ingredientIds,
      compositionIds: (fields.compositionGuids || []).map((g) => guidIndex.get(g)?.id || g),
      ingredientCount,
      cookingStepCount: stats.cooks,
      score,
      isCustom: true,
      ...(fields.recipeType === 3 ? { mixing: true } : {}),
      group,
      type: names && entry.id !== "Web_MixedFlourEgg" ? family : recipeTypeOf(entry.id),
      intermediate: score <= 0,
    });
  }

  for (const entry of originals) {
    const { fields, id } = entry;
    if (knowledge.skip.has(id) || knowledge.skip.has(fields.prefabName)) {
      skipped.push({ id, assetPath: entry.assetPath, reason: "knowledge skip" });
      continue;
    }
    let k = knowledge.recipes[id] || knowledge.recipes[`${fields.prefabName}_SO`];
    if (!k && entry.assetPath.includes("/Recipes_Patch/"))
      k = { step: "", ingredients: [], plating: "", composition: [] };
    if (!k) {
      skipped.push({ id, assetPath: entry.assetPath, reason: "no composition info" });
      continue;
    }
    const step = k.step || "";
    const ings = k.ingredients || [];
    for (const ing of ings) {
      if (!ingredientIds.has(ing))
        console.warn(`WARN: knowledge ${id}: unknown ingredient id ${ing}`);
    }
    const group = foodGroupOf(entry.assetPath);
    const rawScore = fields.score || 0;
    // orderable 覆盖（knowledge 显式标记，如 DLC08_chickenburger 单点鸡肉汉堡）：
    // score<=0 的官方菜谱默认当中间产物，标记后按估算分上架、可点单。
    const webName = webNames.get(entry.assetPath.split("/").slice(0, 3).join("/"))?.get(id);
    const orderable = !!k.orderable;
    const score = entry.assetPath.includes("/common03/") && (rawScore > 0 || orderable) ? estimateCommon03RecipeScore(id, step, ings) : rawScore;
    list.push({
      guid: entry.guid,
      id,
      ...lookupName(dictionary, idToRow, id),
      ...(webName ? { nameZh: webName.zh, nameEn: webName.en } : {}),
      assetPath: entry.assetPath,
      cookingStep: step,
      // 官方菜谱也输出组成/装盘（如月饼=搅拌中间产物→烤箱、md_* 套餐=产物组装+餐盘），
      // 数据来自 recipe-knowledge.json 的 composition/plating 扩展字段。
      platingStep: k.plating || "",
      ingredients: ings,
      compositionIds: Array.isArray(k.composition) && k.composition.length > 0 ? k.composition : undefined,
      ingredientCount: ings.length,
      cookingStepCount: step && knowledge.cookSteps.has(step) ? 1 : 0,
      score,
      isCustom: false,
      group,
      type: recipeTypeOf(id),
      intermediate: score <= 0 && !orderable,
    });
  }

  // 上游剧情菜谱/模型库（Recipes_Patch）：PseudoPrefabSO 包裹游戏原 orderdefinition。
  // model_so/ 是模型包装，不是菜谱；只收 Recipes_Patch 根下的 orderdefinition 包装。
  const patchRoot = path.join(repoRoot, "Assets/common03/food/Recipes_Patch");
  const patchSeen = new Set();
  if (fs.existsSync(patchRoot)) {
    for (const file of listFilesRecursive(patchRoot, (n) => n.endsWith(".asset"))) {
      const assetPath = toAssetPath(file).replace(/\\/g, "/");
      if (assetPath.includes("/model_so/")) continue;
      const fields = parseUnityAsset(file);
      if (fields.scriptGuid !== SCRIPT_GUID.PseudoPrefabSO) continue;
      const guid = readGuid(file + ".meta");
      if (!guid || !patchSeen.add(guid)) continue;
      const id = path.basename(file, ".asset");
      // 步骤/食材同样取自 recipe-knowledge.json（与官方 PseudoPrefabSORecipe 分支一致）；
      // 这里曾硬编码空值，导致 FriedChicken 等上游中间产物即便已收录也永远没有
      // 烹饪步骤角标与组成（FriedChicken 实为 FryingPan 煎制，而非无步骤）。
      const k =
        knowledge.recipes[id] ||
        (fields.prefabName ? knowledge.recipes[`${fields.prefabName}_SO`] : null) ||
        { step: "", ingredients: [], plating: "" };
      const step = k.step || "";
      const ings = (k.ingredients || []).filter((ing) => {
        if (ingredientIds.has(ing)) return true;
        console.warn(`WARN: knowledge ${id}: unknown ingredient id ${ing}`);
        return false;
      });
      list.push({
        guid,
        id,
        ...lookupName(dictionary, idToRow, id),
        assetPath,
        cookingStep: step,
        platingStep: k.plating || "",
        ingredients: ings,
        ingredientCount: ings.length,
        cookingStepCount: step && knowledge.cookSteps.has(step) ? 1 : 0,
        score: 0,
        isCustom: false,
        group: foodGroupOf(assetPath),
        type: recipeTypeOf(id),
        intermediate: true,
      });
    }
  }

  // 与 Unity 和前端一致，保留最先收录的配方，避免 Recipes_Patch 的同名空包装覆盖 FriedMeat。
  const recipeById = new Map();
  for (const r of list) if (r.id && !recipeById.has(r.id)) recipeById.set(r.id, r);
  for (const r of list) {
    r.cookingGroups = computeCookingGroups(r, list, knowledge.cookSteps, recipeById);
    if (r.type === "salad") r.saladSubgroups = deriveSaladSubgroups(r);
  }

  list.sort((a, b) => a.nameZh.localeCompare(b.nameZh, "zh-CN"));
  return { list, skipped };
}

function scanCookingSteps(dictionary, idToRow) {
  const dirs = [
    { root: "Assets/common01/food/CookingSteps", kind: "cooking" },
    { root: "Assets/common02/food/CookingSteps", kind: "cooking" },
    { root: "Assets/common01/food/PlatingSteps", kind: "plating" },
    { root: "Assets/common02/food/PlatingSteps", kind: "plating" },
    { root: "Assets/common03/food/CookingSteps", kind: "cooking" },
    { root: "Assets/common03/food/PlatingSteps", kind: "plating" },
  ];
  const list = [];
  const seen = new Set();
  for (const { root, kind } of dirs) {
    for (const file of listFilesRecursive(path.join(repoRoot, root), (n) => n.endsWith(".asset"))) {
      const fields = parseUnityAsset(file);
      if (fields.scriptGuid !== SCRIPT_GUID.PseudoPrefabSO) continue;
      const guid = readGuid(file + ".meta");
      if (!guid || !seen.add(guid)) continue;
      const id = path.basename(file, ".asset");
      list.push({
        guid,
        id,
        ...lookupName(dictionary, idToRow, id),
        kind,
        assetPath: toAssetPath(file),
        bundleName: fields.bundleName || "",
        group: foodGroupOf(toAssetPath(file)),
      });
    }
  }
  list.sort((a, b) => a.kind.localeCompare(b.kind) || a.id.localeCompare(b.id));
  return list;
}

// ---------------------------------------------------------------------------
// Audio + floor material scans
// ---------------------------------------------------------------------------

function scanPseudoSoFolder(roots) {
  const list = [];
  const seen = new Set();
  for (const root of roots) {
    for (const file of listFilesRecursive(path.join(repoRoot, root), (n) => n.endsWith(".asset"))) {
      const guid = readGuid(file + ".meta");
      if (!guid || !seen.add(guid)) continue;
      const fields = parseUnityAsset(file);
      list.push({
        guid,
        id: path.basename(file, ".asset"),
        assetPath: toAssetPath(file),
        bundleName: fields.bundleName || "",
      });
    }
  }
  return list;
}

function scanAudioCatalog(dictionary, idToRow) {
  const musicRoots = [
    "Assets/common01/pseudo_prefab_so/audio/music",
    "Assets/common02/pseudo_prefab_so/audio/music",
    // commonW5：OC1 / AYCE 主题 BGM。
    "Assets/commonW5/pseudo_prefab_so/audio/music",
  ];
  const dirRoots = [
    "Assets/common01/pseudo_prefab_so/audio/AudioDirectories",
    "Assets/common02/pseudo_prefab_so/audio/AudioDirectories",
  ];
  const soRoots = ["Assets/common01/pseudo_prefab_so", "Assets/common02/pseudo_prefab_so"];

  const music = scanPseudoSoFolder(musicRoots).map((m) => {
    const names = lookupName(dictionary, idToRow, m.id);
    return {
      guid: m.guid,
      id: m.id,
      assetPath: m.assetPath,
      bundleName: m.bundleName,
      nameZh: names.nameZh,
      nameEn: names.nameEn,
    };
  });
  music.sort((a, b) => a.id.localeCompare(b.id));

  const audioDirectories = scanPseudoSoFolder(dirRoots).map((m) => {
    const names = lookupName(dictionary, idToRow, m.id);
    return {
      guid: m.guid,
      id: m.id,
      assetPath: m.assetPath,
      bundleName: m.bundleName,
      nameZh: names.nameZh,
      nameEn: names.nameEn,
    };
  });
  audioDirectories.sort((a, b) => a.id.localeCompare(b.id));

  const deathEffects = scanPseudoSoFolder(soRoots)
    .filter((m) => m.id.includes("WaterSplash") || m.id.includes("DeathEffect"))
    .map((m) => {
      const names = lookupName(dictionary, idToRow, m.id);
      return {
        guid: m.guid,
        id: m.id,
        assetPath: m.assetPath,
        nameZh: names.nameZh,
        nameEn: names.nameEn,
      };
    });
  deathEffects.sort((a, b) => a.id.localeCompare(b.id));

  return { music, audioDirectories, deathEffects };
}

const SIZE_TAG_RE = /_(\d+)x(\d+)(?:_|$)/;

function floorRelevance(id) {
  const n = id.toLowerCase();
  if (n.includes("floor")) return 100;
  if (n.includes("raft")) return 95;
  if (n.includes("blacktiles") || n.includes("carpet")) return 90;
  if (n.includes("path")) return 80;
  if (n.includes("sky") || n.includes("background")) return 70;
  return 0;
}

// ---------------------------------------------------------------------------
// Counter appearance catalog
// ---------------------------------------------------------------------------

const THEME_NAMES_ZH = {
  "": "默认",
  // 食材箱 Dispenser01–05。主题键只有这五只箱子在用。
  // 04 = dispenser_crate_04（与「圣诞」同一 prefab），05 = dispenser_crate_05（与「部落」同一 prefab）。
  "01": "原木",
  "02": "暗木",
  "03": "浅木",
  "04": "圣诞",
  "05": "部落",
  Camping: "露营",
  Camping1: "露营 1",
  Camping2: "露营 2",
  Circus: "马戏团",
  Circus01: "马戏团 1",
  Circus02: "马戏团 2",
  Circus03: "马戏团 3",
  Dark: "暗黑",
  Edge: "边缘",
  Gold: "黄金",
  Old: "旧式",
  Space: "太空",
  Space02: "太空 2",
  Slim: "窄式",
  SlimNoBlock: "窄式·无障碍",
  Airballoon: "热气球",
  Wizard: "魔法",
  Beach: "海滩",
  Beach01: "海滩 1",
  Beach02: "海滩 2",
  BeachGlass: "海滩·玻璃",
  // common03 新增外观主题（import-dlc-content COUNTER_APPEARANCES）
  Pink: "粉色",
  Swamp: "沼泽",
  Medieval1: "部落 1",
  Medieval2: "部落 2",
  Medieval3: "部落 3",
  Medieval4: "部落 4",
  Float: "漂流",
  Wood13: "木纹·中秋",
  // 工作台外观主题（STATION_APPEARANCES）
  Black: "黑色",
  DarkWood: "暗木",
  OldWood: "旧木",
  Medieval: "部落",
  Medieval4: "部落 4",
  Circus: "马戏团",
  Circus04: "马戏团 4",
  Winter: "冬季",
  Circus1: "马戏团 1",
  Circus2: "马戏团 2",
  Circus3: "马戏团 3",
  Circus4: "马戏团 4",
  // 上菜台/食材箱外观主题
  Blue: "蓝色",
  Red: "红色",
  BlueSlim: "蓝色·窄式",
  RedSlim: "红色·窄式",
  Unlit: "无光照",
  Christmas: "圣诞",
  Firewood: "木柴",
  // commonW5 桌台皮肤
  Jungle: "丛林",
  Anniversary: "生日",
};

/** 把各类型文件名后缀收成同一主题键，使「统一全部」能覆盖切菜台等。
 *  例：普通桌 CounterCircus（实为马戏团 2）与切菜台 Circus02 对齐；
 *  Counter02（prefab 为部落 4）与 Medieval4 对齐。托盘水槽保持独立主题。 */
function canonicalCounterTheme(theme, prefabName) {
  const file = String(prefabName || "").replace(/\\/g, "/").split("/").pop().toLowerCase();
  if (!file) return theme;
  if (file.includes("medieval")) {
    if (/04|medieval_04|medieval4|_4(?:_|$)/.test(file)) return "Medieval4";
    if (/03|medieval_03|medieval3|_3(?:_|$)/.test(file)) return "Medieval3";
    if (/02|medieval_02|medieval2|_2(?:_|$)/.test(file)) return "Medieval2";
    return "Medieval";
  }
  if (file.includes("circus")) {
    if (file.includes("tray")) return theme;
    if (/04|_4(?:_|$)/.test(file)) return "Circus04";
    if (/03|_3(?:_|$)/.test(file)) return "Circus03";
    if (/02|_2(?:_|$)/.test(file)) return "Circus02";
    if (/01|_1(?:_|$)/.test(file)) return "Circus01";
  }
  if ((theme === "China" || theme === "Wood13") && file.includes("dlc13") && file.includes("wood"))
    return "Wood13";
  return theme;
}

const COUNTER_TYPE_NAMES_ZH = {
  Counter: "普通桌台",
  CounterCorner: "角落桌台",
  ChoppingCounter: "切菜台",
  Sink: "洗碗池",
  ServingStation: "上菜口",
  Dispenser: "食材箱",
  Bin: "垃圾桶",
  Cooker: "灶台",
  FryingStation: "油炸台",
  Oven: "烤箱",
  Mixer: "搅拌台",
  PlateReturn: "脏盘台",
  ConveyorStation: "传送带",
};

function scanCounterAppearances(dictionary, idToRow) {
  // 材质球提取产物（Unity 菜单 Layout Editor/导出桌台皮肤图标与主色）：
  // guid → { color: "#rrggbb", file: "<Type>_<Theme>.png" }。缺失时不阻塞（color/icon 字段省略）。
  let skinByGuid = new Map();
  const skinSidecar = path.join(repoRoot, "layout-editor/scripts/data/counter-skin-icons.json");
  if (fs.existsSync(skinSidecar)) {
    try {
      const sidecar = JSON.parse(fs.readFileSync(skinSidecar, "utf8"));
      skinByGuid = new Map(Object.entries(sidecar.items ?? {}));
    } catch (e) {
      console.warn(`counter-skin-icons.json 解析失败，跳过合并: ${e.message}`);
    }
  }
  const roots = [
    "Assets/common01/pseudo_prefab_so/counters",
    "Assets/common02/pseudo_prefab_so/counters",
  ];
  // common03 各 dlc 目录下的外观皮肤（core/dlc02/…/dlc13 自动发现；其它目录的
  // workstation_* SO 无 Counter 族前缀，不会被误收）
  // 正式版 common03 结构重组：counters 直达（pseudo_prefab_so/counters/）。
  // 旧结构（pseudo_prefab_so/<dlc>/counters）已删除；commonW1 保持分组目录。
  const c03Counters = "Assets/common03/pseudo_prefab_so/counters";
  if (fs.existsSync(path.join(repoRoot, c03Counters))) roots.push(c03Counters);
  const w1SoRoot = path.join(repoRoot, "Assets/commonW1/pseudo_prefab_so");
  if (fs.existsSync(w1SoRoot)) {
    for (const name of fs.readdirSync(w1SoRoot)) {
      const counters = `Assets/commonW1/pseudo_prefab_so/${name}/counters`;
      if (fs.existsSync(path.join(repoRoot, counters))) roots.push(counters);
    }
  }
  // commonW2 工作台皮肤（部落 2/3、马戏团水槽 4 等）：与 commonW1 一样按 dlc 子目录发现。
  const w2SoRoot = path.join(repoRoot, "Assets/commonW2/pseudo_prefab_so");
  if (fs.existsSync(w2SoRoot)) {
    for (const name of fs.readdirSync(w2SoRoot)) {
      const counters = `Assets/commonW2/pseudo_prefab_so/${name}/counters`;
      if (fs.existsSync(path.join(repoRoot, counters))) roots.push(counters);
    }
  }
  // commonW5 桌台皮肤（丛林 / 生日）：固定 counters 目录。
  if (fs.existsSync(path.join(repoRoot, "Assets/commonW5/pseudo_prefab_so/counters")))
    roots.push("Assets/commonW5/pseudo_prefab_so/counters");
  // commonW6 食材箱 / 灶台皮肤（bundle 引用；灶台仅木纹·中秋）。
  if (fs.existsSync(path.join(repoRoot, "Assets/commonW6/pseudo_prefab_so/counters")))
    roots.push("Assets/commonW6/pseudo_prefab_so/counters");
  const byType = {};
  const seen = new Set();

  for (const root of roots) {
    for (const file of listFilesRecursive(path.join(repoRoot, root), (n) => n.endsWith(".asset"))) {
      const guid = readGuid(file + ".meta");
      if (!guid || !seen.add(guid)) continue;
      const fields = parseUnityAsset(file);
      if (fields.scriptGuid !== SCRIPT_GUID.PseudoPrefabSO) continue;
      const id = path.basename(file, ".asset");

      let counterType = null;
      const sortedTypes = Object.keys(COUNTER_TYPE_NAMES_ZH).sort((a, b) => b.length - a.length);
      for (const ct of sortedTypes) {
        if (id.startsWith(ct)) {
          counterType = ct;
          break;
        }
      }
      if (!counterType) continue;

      const rawTheme = id.slice(counterType.length).replace(/SO$/, "");
      const themeSuffix = canonicalCounterTheme(rawTheme, fields.prefabName || "");
      const themeName = THEME_NAMES_ZH[themeSuffix] ?? themeSuffix;

      if (!byType[counterType]) byType[counterType] = [];
      const dict = dictionary.get(id);
      const enDefault = `${counterType} ${themeSuffix || "Default"}`.replace(/([a-z])([A-Z])/g, "$1 $2").trim();
      const zhDefault = `${COUNTER_TYPE_NAMES_ZH[counterType] || counterType} · ${themeName}`;
      const nameZh = dict?.zh || zhDefault;
      const nameEn = dict?.en || enDefault;
      const displayZh = `${nameZh}（${nameEn}）`;
      const skin = skinByGuid.get(guid);
      const entry = {
        guid,
        id,
        assetPath: toAssetPath(file),
        nameZh: displayZh,
        nameEn,
        theme: themeSuffix,
        themeName,
        bundleName: fields.bundleName || "",
      };
      if (skin?.color) entry.color = skin.color;
      if (skin?.file) entry.icon = skin.file.replace(/\.png$/, "");
      byType[counterType].push(entry);
    }
  }

  for (const ct of Object.keys(byType)) {
    byType[ct].sort((a, b) => a.nameZh.localeCompare(b.nameZh));
  }
  return byType;
}

const SWITCH_MATERIAL_NAMES_ZH = {
  Grey: "灰色",
  mat_sk_switch_01: "开关材质 01",
  mat_sk_switch_02: "开关材质 02",
  mat_sk_switch_unoccupied: "未占用开关材质",
};

function scanSwitchMaterials(dictionary, idToRow) {
  const roots = [
    "Assets/common01/pseudo_prefab_so/mechanisms/Switch",
    "Assets/common02/pseudo_prefab_so/mechanisms/Switch",
  ];
  const list = [];
  const seen = new Set();

  for (const root of roots) {
    if (!fs.existsSync(path.join(repoRoot, root))) continue;
    for (const file of listFilesRecursive(path.join(repoRoot, root), (n) => n.endsWith(".asset"))) {
      const guid = readGuid(file + ".meta");
      if (!guid || !seen.add(guid)) continue;
      const fields = parseUnityAsset(file);
      if (fields.scriptGuid !== SCRIPT_GUID.PseudoPrefabSO) continue;
      // 只收真正的材质 SO：同目录混有 Switch.asset / PressureSwitch.asset
      // （指向 prefab），选中会让宿主 LoadAsset<Material> 失败并触发重入。
      const materialAssetPath = (fields.assetPath || "").replace(/\\/g, "/");
      if (!/\.mat$/i.test(materialAssetPath)) continue;
      const id = path.basename(file, ".asset");
      const dict = dictionary.get(id);
      const swZh = SWITCH_MATERIAL_NAMES_ZH[id];
      const nameZh = dict?.zh || swZh || fallbackNameZh(id);
      const nameEn = dict?.en || fallbackNameEn(id);
      const displayZh = `${nameZh}（${nameEn}）`;
      list.push({
        guid,
        id,
        assetPath: toAssetPath(file),
        materialAssetPath,
        nameZh: displayZh,
        nameEn,
      });
    }
  }
  list.sort((a, b) => a.nameZh.localeCompare(b.nameZh));
  return list;
}

function scanFloorMaterials(dictionary, idToRow) {
  const roots = [];
  const setsRoot = path.join(repoRoot, "Assets/LevelSets");
  if (fs.existsSync(setsRoot)) {
    for (const setName of fs.readdirSync(setsRoot)) {
      const matDir = path.join(setsRoot, setName, "materials");
      if (fs.existsSync(matDir) && fs.statSync(matDir).isDirectory())
        roots.push({ root: matDir, source: setName });
    }
  }
  for (const shared of ["Assets/common01/materials", "Assets/common02/materials", "Assets/commonW1/materials", "Assets/commonW2/materials"]) {
    const abs = path.join(repoRoot, shared);
    if (fs.existsSync(abs)) roots.push({ root: abs, source: path.basename(path.dirname(shared)) });
  }

  const list = [];
  const seen = new Set();
  for (const { root, source } of roots) {
    for (const file of listFilesRecursive(root, (n) => n.endsWith(".mat"))) {
      const guid = readGuid(file + ".meta");
      if (!guid || !seen.add(guid)) continue;
      const id = path.basename(file, ".mat");
      const size = id.match(SIZE_TAG_RE);
      const names = lookupName(dictionary, idToRow, id);
      // 贴图缩略图（extract-floormat-icons.py 产物；选择器展示材质球图）
      const icon = fs.existsSync(path.join(OUT_DIR, "icons", "floor-materials", id + ".png"));
      list.push({
        guid,
        id,
        assetPath: toAssetPath(file),
        nameZh: names.nameZh,
        nameEn: names.nameEn,
        sizeTag: size ? `${size[1]}x${size[2]}` : "",
        source,
        ...(icon ? { icon: true } : {}),
      });
    }
  }
  list.sort((a, b) => floorRelevance(b.id) - floorRelevance(a.id) || a.nameZh.localeCompare(b.nameZh));
  return list;
}

// ---------------------------------------------------------------------------

/** Stamps `icon: true` on entries that have an extracted PNG under web/public/icons/<sub>/<id>.png.
 *  Icons are produced by scripts/extract-icons.py (run separately). */
function stampIcons(list, sub) {
  const dir = path.join(OUT_DIR, "icons", sub);
  let count = 0;
  for (const it of list) {
    if (!it.id) continue;
    const iconSub = it.ingredientDecor ? "ingredients" : it.recipeDecor ? "recipes" : sub;
    const iconDir = path.join(OUT_DIR, "icons", iconSub);
    const has = fs.existsSync(path.join(iconDir, it.id + ".png"));
    it.icon = has;
    if (has) count++;
  }
  if (list.length) console.log(`Icons: ${count}/${list.length} ${sub} have a PNG`);
}

function writeCatalogFile(fileName, payload) {
  if (DRY_RUN) {
    console.log(`Dry run: ${fileName} (${payload.itemCount ?? "?"} entries)`);
    return;
  }
  const outPath = path.join(OUT_DIR, fileName);
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, JSON.stringify(payload, null, 2), "utf8");
  console.log(`Wrote ${payload.itemCount ?? "?"} entries to ${outPath}`);
  if (fs.existsSync(DIST_DIR)) {
    const dest = path.join(DIST_DIR, fileName);
    fs.mkdirSync(path.dirname(dest), { recursive: true });
    fs.copyFileSync(outPath, dest);
    console.log(`Synced ${fileName} to ${DIST_DIR}`);
  }
}

function writeCounterAppearances(dictionary, idToRow) {
  const counterAppearances = scanCounterAppearances(dictionary, idToRow);
  let caCount = 0;
  for (const v of Object.values(counterAppearances)) caCount += v.length;
  console.log(`Counter appearance options: ${caCount} across ${Object.keys(counterAppearances).length} types`);
  writeCatalogFile("counter-appearances.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    itemCount: caCount,
    typeNames: COUNTER_TYPE_NAMES_ZH,
    themeNames: THEME_NAMES_ZH,
    byType: counterAppearances,
  });
}

function updateHordeOnly() {
  const nativeItems = [];
  for (const root of new Set(Object.values(HORDE_PREFABS).map((spec) => spec.root || HORDE_PREFAB_ROOT))) {
    walkPrefabs(path.join(repoRoot, root), root, nativeItems, new Map(), new Set(Object.keys(HORDE_PREFABS)));
  }
  for (const [id, spec] of Object.entries(HORDE_PREFABS)) {
    const item = nativeItems.find((it) => it.id === id);
    if (!item || !/^[a-f0-9]{32}$/.test(item.guid) || item.layoutTier !== "core") {
      throw new Error(`Missing or invalid native Horde prefab: ${id}`);
    }
    item.nameZh = spec.nameZh;
    item.nameEn = spec.nameEn || (id === "gate" ? "Horde Lockable Gate" : "Horde Service Window");
  }
  const targetGuids = new Set(nativeItems.map((it) => it.guid));
  if (nativeItems.length !== Object.keys(HORDE_PREFABS).length || targetGuids.size !== nativeItems.length) throw new Error("Expected one unique GUID per Horde prefab");

  // Plan both mirrors before writing; retain all unrelated entries and metadata.
  const updates = [];
  for (const dir of [OUT_DIR, DIST_DIR]) {
    if (dir === DIST_DIR && !fs.existsSync(dir)) continue;
    const originals = new Map();
    const read = (name) => {
      if (path.isAbsolute(name) || name.split(/[\\/]/).includes("..")) throw new Error(`Invalid catalog path: ${name}`);
      const text = fs.readFileSync(path.join(dir, name), "utf8");
      originals.set(name, text);
      return JSON.parse(text.replace(/^\uFEFF/, ""));
    };
    const manifest = read("catalog.json");
    manifest.schemaVersion = SCHEMA_VERSION;
    const chunkNames = manifest.itemChunks;
    if (!Array.isArray(chunkNames) || !chunkNames.length || new Set(chunkNames).size !== chunkNames.length) {
      throw new Error(`Expected an existing chunked catalog in ${dir}`);
    }
    const chunks = chunkNames.map(read);
    for (const [index, chunk] of chunks.entries()) {
      if (!Array.isArray(chunk.items) || chunk.itemCount !== chunk.items.length || chunk.index !== index) {
        throw new Error(`Invalid catalog chunk: ${chunkNames[index]}`);
      }
    }
    const before = chunks.flatMap((chunk) => chunk.items);
    if (manifest.itemCount !== before.length) throw new Error(`Catalog count mismatch in ${dir}`);
    const replacements = nativeItems.map((native) => {
      const previous = before.find((it) => it.guid === native.guid);
      const item = { ...previous, ...native, icon: previous?.icon ?? false };
      if (!native.needsStub) delete item.needsStub;
      return item;
    });
    const items = [...replacements, ...before.filter((it) => !targetGuids.has(it.guid))];
    const affectedCategories = new Set([...replacements, ...before.filter((it) => targetGuids.has(it.guid))].map((it) => it.category));
    for (const category of affectedCategories) {
      const count = (list) => new Set(list.filter((it) => it.category === category).map((it) => it.id)).size;
      const delta = count(items) - count(before);
      const group = manifest.paletteGroups.find((it) => it.key === category);
      const nextCount = (group?.itemCount ?? count(before)) + delta;
      // Keep one existing group (and its metadata), removing groups emptied by migration.
      manifest.paletteGroups = manifest.paletteGroups.filter((it) => it.key !== category || (it === group && nextCount > 0));
      if (nextCount <= 0) continue;
      if (group) group.itemCount = nextCount;
      else {
        const def = CORE_PALETTE.find((it) => it.key === category);
        if (!def) throw new Error(`Missing Horde palette definition: ${category}`);
        const order = CORE_PALETTE.findIndex((it) => it.key === category);
        const insertionIndex = manifest.paletteGroups.findIndex((it) => {
          const index = CORE_PALETTE.findIndex((def) => def.key === it.key);
          return index < 0 || index > order;
        });
        manifest.paletteGroups.splice(insertionIndex < 0 ? manifest.paletteGroups.length : insertionIndex, 0,
          { ...def, layoutTier: "core", itemCount: nextCount });
      }
    }
    manifest.itemCount = items.length;
    const chunkSize = Math.max(...chunks.map((chunk) => chunk.items.length));
    if (!chunkSize) throw new Error(`Empty catalog in ${dir}`);
    const nextChunkCount = Math.ceil(items.length / chunkSize);
    const nextNames = [];
    for (let index = 0; index < Math.max(chunks.length, nextChunkCount); index++) {
      const name = chunkNames[index] ?? `catalog/items.${index}.json`;
      const chunk = chunks[index] ?? { schemaVersion: manifest.schemaVersion, index };
      const slice = items.slice(index * chunkSize, (index + 1) * chunkSize);
      // Keep an existing empty tail rather than deleting a file with possible extra metadata.
      updates.push({ dir, name, payload: { ...chunk, schemaVersion: SCHEMA_VERSION, itemCount: slice.length, items: slice }, originals });
      nextNames.push(name);
    }
    manifest.itemChunks = nextNames;
    updates.push({ dir, name: "catalog.json", payload: manifest, originals });
    console.log(`Horde only (${path.basename(dir)}): ${before.length} -> ${items.length} items, ${nextNames.length} chunks`);
  }
  const writes = [];
  for (const { dir, name, payload, originals } of updates) {
    const previous = originals.get(name);
    if (previous !== undefined && JSON.stringify(JSON.parse(previous.replace(/^\uFEFF/, ""))) === JSON.stringify(payload)) continue;
    const dest = path.join(dir, name);
    if (previous === undefined ? fs.existsSync(dest) : fs.readFileSync(dest, "utf8") !== previous) {
      throw new Error(`Catalog changed during update: ${dest}`);
    }
    writes.push({ dest, text: JSON.stringify(payload, null, 2) + (previous?.endsWith("\n") ? "\n" : "") });
  }
  if (!DRY_RUN) for (const { dest, text } of writes) fs.writeFileSync(dest, text, "utf8");
  console.log(`Horde only: ${writes.length} catalog files ${DRY_RUN ? "would change; no files written" : "changed"}`);
}

function updateNamesOnly() {
  const dictionary = loadDictionary();
  const manual = fs.existsSync(MANUAL_PATH) ? fs.readFileSync(MANUAL_PATH, "utf8") : "";
  const idToRow = parseManualTable(manual);
  const writes = [];
  for (const dir of [OUT_DIR, DIST_DIR]) {
    if (!fs.existsSync(dir)) continue;
    const index = JSON.parse(fs.readFileSync(path.join(dir, "catalog.json"), "utf8"));
    let changed = 0;
    for (const file of index.itemChunks) {
      if (!/^catalog\/items\.\d+\.json$/.test(file)) throw new Error(`Invalid catalog chunk: ${file}`);
      const dest = path.join(dir, file);
      const original = fs.readFileSync(dest, "utf8");
      const chunk = JSON.parse(original);
      let dirty = false;
      for (const item of chunk.items) {
        if (/[\u3400-\u9fff]/.test(item.nameZh || "")) continue;
        const names = lookupName(dictionary, idToRow, item.id);
        if (!/[\u3400-\u9fff]/.test(names.nameZh)) throw new Error(`Missing Chinese name: ${item.id}`);
        Object.assign(item, names);
        dirty = true;
        changed++;
      }
      if (dirty) writes.push({ dest, original, text: JSON.stringify(chunk, null, 2) + (original.endsWith("\n") ? "\n" : "") });
    }
    console.log(`Names only (${path.basename(dir)}): ${changed} untranslated names repaired`);
  }
  for (const { dest, original } of writes) {
    if (fs.readFileSync(dest, "utf8") !== original) throw new Error(`Catalog changed during update: ${dest}`);
  }
  if (!DRY_RUN) for (const { dest, text } of writes) fs.writeFileSync(dest, text, "utf8");
  console.log(`Names only: ${writes.length} files ${DRY_RUN ? "would change; no files written" : "changed"}`);
}

function writeFoodCatalog(dictionary, idToRow, recipesOnly = false) {
  const guidIndex = buildGuidIndex([
    "Assets/common01/food",
    "Assets/common02/food",
    "Assets/common03/food/Ingredients",
    "Assets/common03/food/Recipes",
    "Assets/common03/food/CookingSteps",
    "Assets/common03/food/PlatingSteps",
    "Assets/commonW1/food",
    "Assets/commonW1/pseudo_prefab_so/dlc11/food",
    ...WEB_RECIPE_ROOTS,
  ]);
  const knowledge = loadKnowledge();

  const ingredients = scanIngredients(dictionary, idToRow);
  // Recipe leaves use the same canonical ids as the ingredient catalog / bridge.
  for (const ing of ingredients) guidIndex.set(ing.guid, { id: ing.id, assetPath: ing.assetPath });
  stampIcons(ingredients, "ingredients");
  if (!recipesOnly) writeCatalogFile("ingredients.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    itemCount: ingredients.length,
    ingredients,
  });

  const ingredientIds = new Set(ingredients.map((i) => i.id));
  const { list: recipes, skipped } = scanRecipes(dictionary, idToRow, guidIndex, knowledge, ingredientIds);
  stampIcons(recipes, "recipes");
  // recipes.json 切分：小索引 + 按 group（core/custom/dlcXX）分组文件。
  const recipesByGroup = {};
  for (const r of recipes) (recipesByGroup[r.group || "core"] ??= []).push(r);
  const recipeGroups = Object.keys(recipesByGroup).sort();
  const recipeGroupFiles = {};
  for (const g of recipeGroups) {
    const list = recipesByGroup[g];
    recipeGroupFiles[g] = `recipes/${g}.json`;
    writeCatalogFile(recipeGroupFiles[g], {
      schemaVersion: SCHEMA_VERSION,
      group: g,
      itemCount: list.length,
      recipes: list,
    });
  }
  writeCatalogFile("recipes.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    itemCount: recipes.length,
    groups: recipeGroups,
    groupFiles: recipeGroupFiles,
  });
  // 清理本轮已不存在分组的陈旧 recipes/<group>.json（如 dlc09/dlc10 资产随
  // common03 正式版消失后旧分片残留，schemaVersion 停在旧版会被误读）。
  // public 与 dist 同清（同 items.N 分片清理）。
  if (!DRY_RUN && !recipesOnly) {
    const liveFiles = new Set(Object.values(recipeGroupFiles).map((f) => path.basename(f)));
    for (const dir of [OUT_DIR, DIST_DIR]) {
      const rDir = path.join(dir, "recipes");
      if (!fs.existsSync(rDir)) continue;
      for (const f of fs.readdirSync(rDir)) {
        if (/^(core|custom|dlc\d+)\.json$/.test(f) && !liveFiles.has(f)) {
          fs.unlinkSync(path.join(rDir, f));
          console.log(`Removed stale recipe group ${dir === DIST_DIR ? "(dist) " : ""}recipes/${f}`);
        }
      }
    }
  }
  if (recipesOnly) return;
  if (skipped.length > 0)
    console.log(`Skipped ${skipped.length} recipes:\n  ${skipped.map((s) => `${s.id} (${s.reason})`).join("\n  ")}`);
  // 缺知识条目清单落盘（此前只输出 stdout，构建后即丢失）：供逐条核对回补
  // recipe-knowledge.json。reason: knowledge skip = skip 名单命中；no composition info
  // = 待补录。文件随构建全量重写，勿手工编辑。
  {
    const skippedPath = path.join(repoRoot, "layout-editor/scripts/data/recipe-knowledge-skipped.json");
    const skippedDoc = {
      comment:
        "AUTO-GENERATED by build-catalog.mjs — 官方食谱中未进入 recipes.json 的清单。" +
        "no composition info = recipe-knowledge.json 缺条目（待核对游戏组成后补录）；knowledge skip = skip 名单命中的可选/运行时变体。",
      schemaVersion: 1,
      generatedAt: new Date().toISOString(),
      count: skipped.length,
      skipped,
    };
    fs.writeFileSync(skippedPath, JSON.stringify(skippedDoc, null, 2) + "\n");
    console.log(`Wrote ${skipped.length} entries to ${skippedPath}`);
  }

  // 菜谱 ingredients[] 与食材 catalog 交叉校验（中间产物菜谱 id 不计入缺口）。
  {
    const ingIds = new Set(ingredients.map((i) => i.id));
    const recipeIds = new Set(recipes.map((r) => r.id));
    const resolveIng = (ing) => {
      if (!ing || ingIds.has(ing)) return true;
      // Re-scan: filename → canonical id alias (same rule as ingredientCatalogId).
      for (const root of [
        "Assets/common01/food/Ingredients",
        "Assets/common02/food/Ingredients",
        "Assets/common03/food/Ingredients",
      ]) {
        const abs = path.join(repoRoot, root);
        if (!fs.existsSync(abs)) continue;
        for (const file of listFilesRecursive(abs, (n) => n.endsWith(".asset"))) {
          const fileId = path.basename(file, ".asset");
          if (fileId !== ing) continue;
          const fields = parseUnityAsset(file);
          if (ingIds.has(ingredientCatalogId(fields, fileId))) return true;
        }
      }
      return false;
    };
    const missing = new Map();
    for (const r of recipes) {
      for (const ing of r.ingredients || []) {
        if (!ing || resolveIng(ing) || recipeIds.has(ing)) continue;
        missing.set(ing, (missing.get(ing) || 0) + 1);
      }
    }
    const gaps = [...missing.entries()]
      .sort((a, b) => b[1] - a[1])
      .map(([id, recipeRefs]) => ({ id, recipeRefs }));
    const gapsPath = path.join(repoRoot, "layout-editor/scripts/data/ingredient-id-gaps.json");
    const gapsDoc = {
      comment:
        "AUTO-GENERATED by build-catalog.mjs — 菜谱引用的食材 id 在 ingredients.json 中找不到（且非中间产物菜谱 id）。",
      schemaVersion: 1,
      generatedAt: new Date().toISOString(),
      count: gaps.length,
      gaps,
    };
    fs.writeFileSync(gapsPath, JSON.stringify(gapsDoc, null, 2) + "\n");
    if (gaps.length > 0) {
      console.warn(
        `WARN: ${gaps.length} recipe ingredient ids missing from catalog:\n  ${gaps.map((g) => `${g.id} (${g.recipeRefs} refs)`).join("\n  ")}`
      );
    }
    console.log(`Wrote ${gaps.length} entries to ${gapsPath}`);
  }
}

function main() {
  if (process.argv.includes("--names-only")) {
    updateNamesOnly();
    return;
  }
  if (process.argv.includes("--horde-only")) {
    updateHordeOnly();
    return;
  }
  const manual = fs.existsSync(MANUAL_PATH) ? fs.readFileSync(MANUAL_PATH, "utf8") : "";
  const idToRow = parseManualTable(manual);
  const dictionary = loadDictionary();
  const commonW1Manifest = loadCommonW1Manifest();
  for (const [id, names] of commonW1Manifest.names) {
    dictionary.set(id, names);
  }
  Object.assign(FOOTPRINT_OVERRIDES, commonW1Manifest.footprints);

  if (process.argv.includes("--recipes-only")) {
    writeFoodCatalog(dictionary, idToRow, true);
    return;
  }
  if (process.argv.includes("--only-counter-appearances")) {
    writeCounterAppearances(dictionary, idToRow);
    return;
  }

  const items = [];
  const measuredFootprints = loadMeasuredFootprints();
  MEASURED_BOUNDS = loadMeasuredBounds();
  for (const root of PREFAB_ROOTS) {
    const base = root.includes("common01") ? "Assets/common01/prefabs" : "Assets/common02/prefabs";
    walkPrefabs(root, base, items, measuredFootprints);
  }
  // 通用内容源库（common03）与旧关卡集 custom_ingredients 副本（道具占位 prefab）。
  // 注意：不在此去重 —— 已放置场景物品可能引用 common03 资产 guid，保留全部条目
  // 保证 guid 始终可解析；去重在 buildPaletteGroups 展示层完成。
  const common03Root = path.join(repoRoot, "Assets/common03");
  const common03PrefabRoot = path.join(common03Root, "prefabs");
  walkPrefabs(common03PrefabRoot, "Assets/common03/prefabs", items, measuredFootprints);
  const commonW1PrefabRoot = path.join(repoRoot, "Assets/commonW1/prefabs");
  walkPrefabs(commonW1PrefabRoot, "Assets/commonW1/prefabs", items, measuredFootprints);
  // oc2_dlc_story 原版补充造景（commonW6）：只收 art/ 下的调色板条目，
  // _sources / variants / supplement 是场景内部变体，不进调色板。
  const commonW6PaletteRoot = path.join(repoRoot, "Assets/commonW6/prefabs/oc2dlc/art");
  if (fs.existsSync(commonW6PaletteRoot)) {
    const start = items.length;
    walkPrefabs(commonW6PaletteRoot, "Assets/commonW6/prefabs/oc2dlc", items, measuredFootprints);
    // 同一 base 的多个场景副本只保留一条调色板条目（优先已有预览图的条目）。
    const grouped = new Map();
    for (let i = start; i < items.length; i++) {
      const it = items[i];
      const key = commonW6BaseId(it.id);
      const prev = grouped.get(key);
      const decorFrontDir = path.join(repoRoot, "exports", "decor", "front");
      const hasPng = fs.existsSync(path.join(decorFrontDir, it.guid + ".png"));
      const prevPng = prev ? fs.existsSync(path.join(decorFrontDir, prev.guid + ".png")) : false;
      if (!prev || (hasPng && !prevPng)) grouped.set(key, it);
    }
    items.length = start;
    for (const it of grouped.values()) items.push(it);
  }
  // commonW5 热水器 / 茶杯 / 茶杯堆（完整本地功能 prefab）。
  for (const sub of ["kettle", "teacups", "counters", "mechanisms"]) {
    const dir = path.join(repoRoot, "Assets/commonW5/prefabs", sub);
    if (fs.existsSync(dir)) walkPrefabs(dir, `Assets/commonW5/prefabs/${sub}`, items, measuredFootprints);
  }
  // 上游 common04：自定义工作台 / 锅具模板（custom_ingredient 不进入摆放面板，
  // 由“自定义管理”页作为食材模板管理）。
  const common04Root = path.join(repoRoot, "Assets/common04");
  for (const sub of ["custom_counter", "custom_utensil"]) {
    const dir = path.join(common04Root, sub);
    if (fs.existsSync(dir)) walkPrefabs(dir, `Assets/common04/${sub}`, items, measuredFootprints);
  }
  for (const root of new Set(Object.values(HORDE_PREFABS).map((spec) => spec.root || HORDE_PREFAB_ROOT))) {
    walkPrefabs(path.join(repoRoot, root), root, items, measuredFootprints, new Set(Object.keys(HORDE_PREFABS)));
  }
  const commonW4PrefabRoot = path.join(repoRoot, "Assets/commonW4/prefabs");
  if (fs.existsSync(commonW4PrefabRoot)) {
    walkPrefabs(commonW4PrefabRoot, "Assets/commonW4/prefabs", items, measuredFootprints);
  }
  // 上游模块：分料机（IngredientSplitter）模板/实例；自定义管理页克隆到关卡集。
  const splitterRoot = path.join(repoRoot, "Assets/Modules/IngredientSplitter");
  if (fs.existsSync(splitterRoot)) {
    walkPrefabs(splitterRoot, "Assets/Modules/IngredientSplitter", items, measuredFootprints);
  }
  // commonW2 编辑器增量装饰（dlc-first：prefabs/<dlcXX|core>/art/<theme>/）。
  // 只收 art/（装饰层）；counters/utensils/mechanisms 不进调色板——核心层零新增，
  // 已放置场景按 guid 引用不受影响。
  const commonW2PrefabRoot = path.join(repoRoot, "Assets/commonW2/prefabs");
  if (fs.existsSync(commonW2PrefabRoot)) {
    for (const seg of fs.readdirSync(commonW2PrefabRoot)) {
      const artDir = path.join(commonW2PrefabRoot, seg, "art");
      if (fs.existsSync(artDir) && fs.statSync(artDir).isDirectory()) {
        walkPrefabs(artDir, "Assets/commonW2/prefabs", items, measuredFootprints);
      }
    }
  }
  for (const dir of levelSetCustomDirs("prefabs")) {
    walkPrefabs(path.join(repoRoot, dir), dir, items, measuredFootprints);
  }
  injectLegacyWaterPrefabs(items, measuredFootprints);

  // 合成核心物品：空气墙（隐形碰撞块，无 prefab，场景应用时生成 BoxCollider）。
  // 作为「核心层」物品：layoutTier=core → 在核心层编辑/保存；应用为 1×1×1.132 碰撞盒
  // （1.132 为魔法数，导出时据此识别），不生成地板自带的 y=0.4 Col_Floor。
  items.push({
    id: "AirWall",
    guid: "0d0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a",
    assetPath: "",
    category: "surface",
    theme: null,
    defaultParent: "Design/Collision",
    footprint: { cellsX: 1, cellsZ: 1 },
    layoutTier: "core",
    surfaceKind: "airwall",
  });

  // 合成核心物品：空气斜坡（可行走斜坡，v9）。Ground 层旋转 BoxCollider
  //（名称 Col_AirSlope 识别；SlopedGround 层与 Players 的物理碰撞在本工程矩阵
  // 中关闭、玩家会穿过，故用 Ground）：玩家可沿坡在不同高度地板间行走
  //（例：1m → 2m）。guid = md5("synthetic:AirSlope")，与
  // SceneLayoutExporter.AirSlopeCatalogGuid 逐字符一致。
  items.push({
    id: "AirSlope",
    guid: "ad9efda5019002d0edbfb92d10e6a306",
    assetPath: "",
    category: "surface",
    theme: null,
    defaultParent: "Design/Collision",
    footprint: { cellsX: 1, cellsZ: 1 },
    layoutTier: "core",
    surfaceKind: "airslope",
  });

  for (const item of items) {
    const names = lookupName(dictionary, idToRow, item.id);
    item.nameZh = names.nameZh;
    item.nameEn = names.nameEn;
    const horde = HORDE_PREFABS[item.id];
    if (horde && item.assetPath === `${horde.root || HORDE_PREFAB_ROOT}/${item.id}.prefab`) {
      item.nameZh = HORDE_PREFABS[item.id].nameZh;
      item.nameEn = horde.nameEn || (item.id === "gate" ? "Horde Lockable Gate" : "Horde Service Window");
    }
    // 装饰层双维度分类（调色板「按类型 / 按用途」分组视图）
    if (item.layoutTier === "decor" || item.layoutTier === "floor") {
      item.typeKind = classifyTypeKind(item);
      item.usage = classifyUsage(item);
    }
  }

  items.sort((a, b) => {
    // Frontend catalogById keeps the first entry; native Horde wins over old decor.
    const nativeA = a.category === "horde";
    const nativeB = b.category === "horde";
    if (nativeA !== nativeB) return nativeA ? -1 : 1;
    const c = a.category.localeCompare(b.category);
    if (c !== 0) return c;
    if (a.category === "utensils" || a.category.startsWith("utensils/")) {
      const ha = HOST_SORT_ORDER.indexOf(a.stack?.hostRule ?? "counter_standard");
      const hb = HOST_SORT_ORDER.indexOf(b.stack?.hostRule ?? "counter_standard");
      if (ha !== hb) return ha - hb;
    }
    if (a.category === "counters" || a.category.startsWith("counters/")) {
      const ca = COUNTER_SORT_ORDER.indexOf(a.id);
      const cb = COUNTER_SORT_ORDER.indexOf(b.id);
      if (ca !== cb) return (ca < 0 ? 99 : ca) - (cb < 0 ? 99 : cb);
    }
    return a.id.localeCompare(b.id);
  });

  if (DRY_RUN) {
    for (const [id, spec] of Object.entries(HORDE_PREFABS)) {
      const matches = items.filter((item) => item.id === id);
      const item = matches[0];
      const fp = FOOTPRINT_OVERRIDES[id];
      if (!item || item.assetPath !== `${spec.root || HORDE_PREFAB_ROOT}/${id}.prefab`
        || item.layoutTier !== "core" || item.customStubKind !== spec.kind || !!item.needsStub !== needsStubFor(id, item.assetPath)
        || item.footprint.cellsX !== fp.cellsX || item.footprint.cellsZ !== fp.cellsZ || !/^[a-f0-9]{32}$/.test(item.guid)) {
        throw new Error(`Invalid native Horde catalog entry: ${id}`);
      }
      console.log(JSON.stringify(item));
    }
    const hordeItems = items.filter((item) => item.assetPath.startsWith("Assets/common04/game_environment/"));
    if (hordeItems.length !== 2) throw new Error("Horde catalog must contain only the two placeable prefabs");
    console.log(`Dry run: ${items.length} palette items; native Horde contracts passed; no files written.`);
    return;
  }

  const byCategory = {};
  for (const item of items) {
    const key = item.category === "art" && item.theme ? `art/${item.theme}` : item.category;
    if (!byCategory[key]) byCategory[key] = [];
    byCategory[key].push(item);
  }

  // 摇杆专区：终端家族（摇杆 ×2 + 摇杆灯）从 mechanisms 单独成组
  //（item.category 保持 mechanisms 不变——defaultParent/卡片配色按顶级类目走）。
  const JOYSTICK_IDS = new Set([
    "MultiControlTerminal",
    "DLC08_MultiControlTerminal",
    "ControlTerminal_Marker",
  ]);
  const joystickItems = [];
  for (const key of Object.keys(byCategory)) {
    const list = byCategory[key];
    const kept = list.filter((it) => {
      if (JOYSTICK_IDS.has(it.id)) {
        joystickItems.push(it);
        return false;
      }
      return true;
    });
    if (kept.length !== list.length) byCategory[key] = kept;
  }
  if (joystickItems.length > 0) {
    joystickItems.sort((a, b) => a.id.localeCompare(b.id));
    byCategory["mechanisms/joystick"] = joystickItems;
  }

  // 展示层去重：同一 id 多来源时优先 commonW1 > common03 > 其它 > custom_web 拷贝。
  function catalogSourcePriority(assetPath) {
    if (/\/commonW1\//.test(assetPath)) return 4;
    if (/\/commonW6\//.test(assetPath)) return 3;
    if (/\/common03\//.test(assetPath)) return 3;
    if (/\/custom_(web|ingredients)\//.test(assetPath)) return 0;
    return 2;
  }
  for (const key of Object.keys(byCategory)) {
    if (key.startsWith("surface/")) continue;
    const byId = new Map();
    for (const it of byCategory[key]) {
      const prev = byId.get(it.id);
      if (!prev) {
        byId.set(it.id, it);
        continue;
      }
      if (catalogSourcePriority(it.assetPath) > catalogSourcePriority(prev.assetPath)) {
        byId.set(it.id, it);
      }
    }
    byCategory[key] = [...byId.values()];
  }

  // Floor/background surface items belong ONLY to the floor palette, not their decor group.
  // 压力开关例外：留在核心「机关」分组。
  const surfaceItems = [];
  for (const key of Object.keys(byCategory)) {
    byCategory[key] = byCategory[key].filter((it) => {
      if (it.surfaceTier && !FLOOR_LAYERED_SURFACE_IDS.has(it.id)) {
        surfaceItems.push(it);
        return false;
      }
      return true;
    });
  }
  if (surfaceItems.length > 0) {
    const surfaceById = new Map();
    for (const it of surfaceItems) {
      const prev = surfaceById.get(it.id);
      if (!prev || catalogSourcePriority(it.assetPath) > catalogSourcePriority(prev.assetPath)) {
        surfaceById.set(it.id, it);
      }
    }
    byCategory["surface/floor"] = [...surfaceById.values()];
  }

  const paletteGroups = buildPaletteGroups(byCategory);

  // catalog.json 切分：小索引 + 分块 items（前端并行加载后合并，行为不变）。
  // byCategory 不再静态输出 —— 由前端按 category/theme 规则在加载时重建，
  // 消除与 items 的 2x 冗余，文件变小且 git diff 按块隔离。
  stampIcons(items, "catalog");
  const ITEM_CHUNK_SIZE = 200;
  const chunks = [];
  for (let i = 0; i < items.length; i += ITEM_CHUNK_SIZE) chunks.push(items.slice(i, i + ITEM_CHUNK_SIZE));
  chunks.forEach((chunk, i) => {
    writeCatalogFile(`catalog/items.${i}.json`, {
      schemaVersion: SCHEMA_VERSION,
      index: i,
      itemCount: chunk.length,
      items: chunk,
    });
  });
  // 清理本轮未覆盖的陈旧高分片（items 变少时旧 items.N.json 会残留——曾导致
  // 已删除资产的幽灵条目被下游误读）。public 与 dist 同清。
  for (const dir of [OUT_DIR, DIST_DIR]) {
    const catDir = path.join(dir, "catalog");
    if (!fs.existsSync(catDir)) continue;
    for (const f of fs.readdirSync(catDir)) {
      const m = f.match(/^items\.(\d+)\.json$/);
      if (m && parseInt(m[1], 10) >= chunks.length) {
        fs.unlinkSync(path.join(catDir, f));
        console.log(`Removed stale chunk ${dir === DIST_DIR ? "(dist) " : ""}${f}`);
      }
    }
  }
  writeCatalogFile("catalog.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    gridCellSize: 1.2,
    itemCount: items.length,
    itemChunks: chunks.map((_, i) => `catalog/items.${i}.json`),
    paletteGroups,
    paletteGroups,
    taxonomy: (() => {
      // 展示顺序（与规则匹配顺序无关）：常见大类在前，兜底在后
      const typeOrder = [
        "building", "ground", "furniture", "vegetation", "rock",
        "lighting", "water", "fx", "creature", TYPE_KIND_FOOD.key, "other",
      ];
      const usageOrder = [
        "flooring", "enclosure", "landmark", USAGE_DEFAULT.key,
        "ambience", "waterscape", "creature",
      ];
      const pick = (arr, order) =>
        order
          .map((key) => arr.find((t) => t.key === key))
          .filter((t) => t != null)
          .map(({ key, zh }) => ({ key, zh }));
      return {
        typeKind: pick([TYPE_KIND_FOOD, ...TYPE_KIND_TAXONOMY], typeOrder),
        usage: pick([...USAGE_TAXONOMY, USAGE_DEFAULT], usageOrder),
      };
    })(),
  });

  writeFoodCatalog(dictionary, idToRow);

  const cookingSteps = scanCookingSteps(dictionary, idToRow);
  writeCatalogFile("cooking-steps.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    itemCount: cookingSteps.length,
    cookingSteps,
  });

  const audio = scanAudioCatalog(dictionary, idToRow);
  const audioKnowledge = loadAudioKnowledge();
  writeCatalogFile("audio-catalog.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    itemCount: audio.music.length + audio.audioDirectories.length + audio.deathEffects.length,
    music: audio.music,
    audioDirectories: audio.audioDirectories,
    deathEffects: audio.deathEffects,
    baseBundles: audioKnowledge.baseBundles,
    alwaysLoadedBundles: audioKnowledge.alwaysLoadedBundles,
    mandatoryDirectoryIds: audioKnowledge.mandatoryDirectoryIds,
    directoryEvents: audioKnowledge.directoryEvents,
    themes: audioKnowledge.themes,
    deathThemes: audioKnowledge.deathThemes,
    ambienceLabels: audioKnowledge.ambienceLabels,
    itemAudioRules: audioKnowledge.itemAudioRules ?? [],
  });

  const materials = scanFloorMaterials(dictionary, idToRow);
  writeCatalogFile("floor-materials.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    itemCount: materials.length,
    materials,
  });

  writeCounterAppearances(dictionary, idToRow);

  const switchMaterials = scanSwitchMaterials(dictionary, idToRow);
  console.log(`Switch materials: ${switchMaterials.length}`);
  writeCatalogFile("switch-materials.json", {
    generatedAt: new Date().toISOString(),
    schemaVersion: SCHEMA_VERSION,
    materials: switchMaterials,
  });

  // Copy the AssetBundle dependency graph (extracted from the game manifest) so the web UI can
  // compute transitive closures client-side for accurate BGM bundle-missing warnings.
  const manifestSrc = path.join(__dirname, "data", "bundle-manifest.json");
  if (fs.existsSync(manifestSrc)) {
    for (const dir of [OUT_DIR, DIST_DIR]) {
      if (!fs.existsSync(dir)) continue;
      fs.copyFileSync(manifestSrc, path.join(dir, "bundle-manifest.json"));
    }
    console.log(`Copied bundle-manifest.json to ${path.basename(OUT_DIR)}`);
  }

  // Copy the update log (layout-editor/UPDATE_LOG.md) for 功能说明 → 更新日志
  // (fetch /UPDATE_LOG.md → parseChangelog in web/src/changelog.ts).
  const updateLogSrc = path.resolve(__dirname, "../UPDATE_LOG.md");
  if (fs.existsSync(updateLogSrc)) {
    for (const dir of [OUT_DIR, DIST_DIR]) {
      if (!fs.existsSync(dir)) continue;
      fs.copyFileSync(updateLogSrc, path.join(dir, "UPDATE_LOG.md"));
    }
    console.log(`Copied UPDATE_LOG.md to ${path.basename(OUT_DIR)}`);
  }

  const ghostStylesSrc = path.join(__dirname, "data", "web-killer-ghost-styles.json");
  if (fs.existsSync(ghostStylesSrc)) {
    for (const dir of [OUT_DIR, DIST_DIR]) {
      if (!fs.existsSync(dir)) continue;
      fs.copyFileSync(ghostStylesSrc, path.join(dir, "web-killer-ghost-styles.json"));
    }
    console.log(`Copied web-killer-ghost-styles.json to ${path.basename(OUT_DIR)}`);
  }
}

main();
