import type {
  AmbienceCatalog,
  AudioCatalog,
  AudioDirectoryCatalog,
  AudioExportManifest,
  AudioKnowledge,
  AssignmentResult,
  AssetOptimizeResult,
  AssetOptimizeUsage,
  BundleAnalysis,
  BunReplaceResult,
  BunUsageReport,
  BurgerCreateRequest,
  BurgerCreateResult,
  BurgerDefinitionList,
  BurgerDefinitionUpdate,
  CameraInfo,
  CookingStepCatalog,
  CookingStepEntry,
  CounterAppearanceCatalog,
  Counter3dManifest,
  CustomMusicEntry,
  CustomMusicUploadResult,
  CustomRecipeConfig,
  CustomRecipeEdit,
  CustomRecipeReferences,
  CustomRecipeSummary,
  CustomContentCatalogItem,
  CustomContentEdit,
  CustomContentItem,
  CustomContentMeta,
  CustomContentHierarchy,
  CustomContentModelSource,
  CustomContentOptions,
  CustomContentTemplate,
  DeathEffectCatalog,
  DepsExportManifest,
  FloorMaterial,
  FloorMaterialCatalog,
  GridInfo,
  IconStatusList,
  IngredientEntry,
  LayoutDocument,
  LevelAssignmentData,
  LevelOrderSequence,
  OrderSequenceResult,
  LevelWorkloadData,
  WorkloadResult,
  LevelDetail,
  LevelList,
  SetResourceStats,
  LevelRecipes,
  LevelOptionalItem,
  LevelReadmeResult,
  OptionalPresets,
  LevelSetInfo,
  LevelSetList,
  LevelSetScene,
  MatchlistSuggestion,
  MusicCatalog,
  PerPlayerConfig,
  LevelGameMode,
  LevelModeConfig,
  HordeSmartPreviewRequest,
  HordeSmartPreviewResponse,
  RecipeEntry,
  SetExportStatus,
  SetStubStatus,
  SwitchMaterialCatalog,
  SwitchMaterialOption,
  WriteBackHistoryDetail,
  WriteBackHistoryItem,
  WriteBackHistoryList,
} from "./types";
import { inspectHordeSmartProfile } from "./hordeModeLogic";

const STALE_BRIDGE_MSG =
  "API 返回了网页而非 JSON。请在 Unity 中确认 Editor 脚本已编译无报错，停止并重新启动 Layout Editor Bridge。";

async function readApiJson<T>(r: Response): Promise<T> {
  const ct = r.headers.get("content-type") ?? "";
  const text = await r.text();
  if (text.trimStart().startsWith("<") || ct.includes("text/html")) {
    throw new Error(STALE_BRIDGE_MSG);
  }
  let data: T;
  try {
    data = JSON.parse(text) as T;
  } catch {
    throw new Error(`API 响应不是合法 JSON：${text.slice(0, 120)}`);
  }
  if (!r.ok) {
    const err = data as { error?: string };
    throw new Error(err.error ?? `请求失败 (${r.status})`);
  }
  return data;
}

const RECIPE_CATALOG_TTL_MS = 30_000;
const RECIPE_CATALOG_CACHE_LIMIT = 6;
const recipeCatalogCache = new Map<string, {
  promise: Promise<RecipeEntry[]>;
  expiresAt: number;
}>();

function invalidateRecipeCatalog(): void {
  recipeCatalogCache.clear();
}

async function readRecipeMutation<T>(response: Promise<Response>): Promise<T> {
  invalidateRecipeCatalog();
  try {
    return await readApiJson<T>(await response);
  } finally {
    invalidateRecipeCatalog();
  }
}

if (typeof window !== "undefined") {
  window.addEventListener("focus", invalidateRecipeCatalog);
  window.addEventListener("pageshow", invalidateRecipeCatalog);
}
if (typeof document !== "undefined") {
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") invalidateRecipeCatalog();
  });
}

export type HealthInfo = {
  ok: boolean;
  recipeApi?: boolean;
  schemaVersion?: number;
  hordeSmartConfigVersion?: number;
  knowledgeLoaded?: boolean;
  dictionaryLoaded?: boolean;
};

export async function fetchHealth(): Promise<boolean> {
  try {
    const info = await fetchHealthInfo();
    return info.ok;
  } catch {
    return false;
  }
}

export async function fetchHealthInfo(): Promise<HealthInfo> {
  const r = await fetch("/api/health");
  return readApiJson<HealthInfo>(r);
}

export async function fetchLevelSets(): Promise<LevelSetScene[]> {
  const r = await fetch("/api/level-sets");
  const data = await readApiJson<{ scenes?: LevelSetScene[] }>(r);
  return data.scenes ?? [];
}

export async function fetchLayout(assetPath: string): Promise<LayoutDocument> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/scene/layout?${q}`);
  if (!r.ok) throw new Error("无法加载场景布局");
  return r.json();
}

/** Replace the scene camera with the template camera and read back the saved camera. */
export async function repairSceneCamera(sceneAssetPath: string): Promise<CameraInfo> {
  const unconfirmed = "相机修复结果未确认，请先在 Unity 核对当前场景后再重试。";
  let response: Response;
  try {
    response = await fetch("/api/scene/camera/repair", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ sceneAssetPath }),
      signal: AbortSignal.timeout(120_000),
    });
  } catch {
    throw new Error(unconfirmed);
  }
  const data = await readApiJson<{ cameraInfo?: CameraInfo }>(response);
  if (!data.cameraInfo?.position) throw new Error(unconfirmed);
  return data.cameraInfo;
}

/** 移除当前场景中源预制件缺失（pseudoPrefabSO 为空）的损坏实例，返回移除数量。 */
export async function repairBrokenPrefabs(assetPath?: string): Promise<number> {
  const q = new URLSearchParams();
  if (assetPath) q.set("assetPath", assetPath);
  const r = await fetch(`/api/scene/repair-broken?${q}`, { method: "POST" });
  if (!r.ok) throw new Error("修复失败");
  const data = await r.json().catch(() => ({}));
  return data.removed ?? 0;
}

/** only scopes the write-back to one layer: "" = full, "items" / "decor" / "floors".
 *  返回本次写回的告警（绑定丢弃等，Unity 侧透传；空数组 = 无）。 */
export async function saveLayout(doc: LayoutDocument, snap: number, syncWalkable = false, only = ""): Promise<string[]> {
  const q = new URLSearchParams({ snap: String(snap) });
  if (syncWalkable) q.set("syncWalkable", "1");
  if (only) q.set("only", only);
  const data = await readRecipeMutation<{ warnings?: unknown }>(fetch(`/api/scene/layout?${q}`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(doc),
  }));
  const warnings = Array.isArray((data as { warnings?: unknown }).warnings)
    ? (data as { warnings: unknown[] }).warnings
    : [];
  return warnings.filter((w): w is string => typeof w === "string");
}

export async function fetchGrid(): Promise<GridInfo> {
  const r = await fetch("/api/grid");
  if (!r.ok) throw new Error("无法读取网格");
  return r.json();
}

/** 前端重建 byCategory（镜像 build-catalog.mjs categorize 的分组规则：
 *  category==='art' 且带 theme 时按 `art/{theme}` 分组，其余按 category）。 */
/** 同 id 多来源条目的展示优先级（镜像 build-catalog.mjs catalogSourcePriority）：
 *  commonW1 > common03 > common01/02/W2 > 关卡集旧拷贝。 */
function catalogSourcePriority(assetPath: string | undefined): number {
  const p = assetPath ?? "";
  if (p.includes("/commonW1/")) return 4;
  if (p.includes("/common03/")) return 3;
  if (/\/custom_(web|ingredients)\//.test(p)) return 0;
  return 2;
}

function deriveCatalogByCategory(
  items: import("./types").CatalogItem[]
): Record<string, import("./types").CatalogItem[]> {
  const by: Record<string, import("./types").CatalogItem[]> = {};
  for (const it of items) {
    const key = it.category === "art" && it.theme ? `art/${it.theme}` : it.category;
    (by[key] ??= []).push(it);
  }
  // 同 id 跨库去重（仅展示分组；S.catalogById 仍含全量 guid 供引用解析）：
  // 同名条目在多个素材库各有一份（不同 guid），不去重时调色板会重复出卡。
  for (const key of Object.keys(by)) {
    const byId = new Map<string, import("./types").CatalogItem>();
    for (const it of by[key]) {
      const prev = byId.get(it.id);
      if (!prev || catalogSourcePriority(it.assetPath) > catalogSourcePriority(prev.assetPath)) {
        byId.set(it.id, it);
      }
    }
    by[key] = [...byId.values()];
  }
  return by;
}

/** catalog.json 已切分为「小索引 + 分块 items」：并行加载后合并为原 Catalog 结构，
 *  byCategory 由 items 运行时重建（不再静态输出，消除 2x 冗余）。 */
export async function loadCatalog(): Promise<import("./types").Catalog> {
  const r = await fetch("/catalog.json");
  if (!r.ok) throw new Error("无法加载 catalog.json，请先运行 build-catalog");
  const index = (await r.json()) as {
    generatedAt: string;
    schemaVersion?: number;
    gridCellSize: number;
    itemCount: number;
    itemChunks?: string[];
    paletteGroups?: import("./types").CatalogPaletteGroup[];
    taxonomy?: import("./types").CatalogTaxonomy;
  };
  const items: import("./types").CatalogItem[] = [];
  const chunks = index.itemChunks ?? [];
  if (chunks.length > 0) {
    const loaded = await Promise.all(
      chunks.map(async (f) => {
        const rr = await fetch(`/${f}`);
        if (!rr.ok) throw new Error(`无法加载 ${f}，请先运行 build-catalog`);
        const data = await rr.json();
        return (data.items ?? []) as import("./types").CatalogItem[];
      })
    );
    for (const c of loaded) items.push(...c);
  }
  return {
    generatedAt: index.generatedAt,
    schemaVersion: index.schemaVersion,
    gridCellSize: index.gridCellSize,
    itemCount: items.length,
    items,
    byCategory: deriveCatalogByCategory(items),
    paletteGroups: index.paletteGroups,
    taxonomy: index.taxonomy,
  };
}

/** Static catalog JSON fallback (build-catalog.mjs output) when the Unity bridge is offline. */
async function fetchStaticCatalog<T>(fileName: string): Promise<T> {
  const r = await fetch(`/${fileName}`);
  if (!r.ok) throw new Error(`无法加载 ${fileName}，请先运行 build-catalog`);
  return r.json() as Promise<T>;
}

/** 过滤静态目录中的关卡集 custom_web / custom_ingredients 拷贝条目，
 *  防止旧构建产物里的过期 guid 被拿去保存。 */
function dropLevelSetCopies<T extends { assetPath?: string }>(entries: T[], fileName: string): T[] {
  const kept = entries.filter((e) => {
    const p = e.assetPath ?? "";
    return !p.includes("/custom_web/") && !p.includes("/custom_ingredients/") && !p.includes("/LevelSets/");
  });
  const dropped = entries.length - kept.length;
  if (dropped > 0) {
    console.debug(`[catalog] 静态 ${fileName} 兜底：丢弃 ${dropped} 条关卡集拷贝条目`);
  }
  return kept;
}

export async function fetchIngredients(levelSet?: string): Promise<IngredientEntry[]> {
  // 通用内容（common03）食材：后端动态接口直接下发（含 common01/02/common03）；
  // 传入 levelSet 时，只额外包含该关卡集 custom_content 的自定义食材。
  try {
    const q = new URLSearchParams();
    if (levelSet) q.set("levelSet", levelSet);
    const r = await fetch(`/api/catalog/ingredients${q.toString() ? `?${q}` : ""}`);
    const data = await readApiJson<{ ingredients?: IngredientEntry[] }>(r);
    return data.ingredients ?? [];
  } catch {
    console.debug("[catalog] /api/catalog/ingredients 不可用，回退静态 ingredients.json");
    const data = await fetchStaticCatalog<{ ingredients?: IngredientEntry[] }>("ingredients.json");
    return dropLevelSetCopies(data.ingredients ?? [], "ingredients.json");
  }
}

export async function fetchFloorMaterials(levelSet: string): Promise<FloorMaterial[]> {
  try {
    const q = new URLSearchParams({ levelSet });
    const r = await fetch(`/api/catalog/floor-materials?${q}`);
    const data = await readApiJson<FloorMaterialCatalog>(r);
    return data.materials ?? [];
  } catch {
    const data = await fetchStaticCatalog<FloorMaterialCatalog>("floor-materials.json");
    const all = data.materials ?? [];
    if (!levelSet) return all;
    return [...all].sort((a, b) => {
      const ra = a.source === levelSet ? 1 : 0;
      const rb = b.source === levelSet ? 1 : 0;
      return rb - ra;
    });
  }
}

/** recipes.json 已切分为「小索引 + 按 group 分组文件」：并行加载后合并。 */
async function fetchStaticRecipes(): Promise<RecipeEntry[]> {
  const r = await fetch("/recipes.json");
  if (!r.ok) throw new Error("无法加载 recipes.json，请先运行 build-catalog");
  const index = (await r.json()) as { groupFiles?: Record<string, string>; itemCount?: number };
  const files = Object.values(index.groupFiles ?? {});
  const all: RecipeEntry[] = [];
  if (files.length > 0) {
    const groups = await Promise.all(
      files.map(async (f) => {
        const rr = await fetch(`/${f}`);
        if (!rr.ok) throw new Error(`无法加载 ${f}，请先运行 build-catalog`);
        const data = await rr.json();
        return (data.recipes ?? []) as RecipeEntry[];
      })
    );
    for (const g of groups) all.push(...g);
  }
  return all;
}

export async function fetchRecipeCatalog(levelSet: string): Promise<RecipeEntry[]> {
  let entry = recipeCatalogCache.get(levelSet);
  if (entry && Date.now() >= entry.expiresAt) {
    recipeCatalogCache.delete(levelSet);
    entry = undefined;
  }
  if (!entry) {
    const next = { promise: Promise.resolve<RecipeEntry[]>([]), expiresAt: Infinity };
    next.promise = loadRecipeCatalog(levelSet).then(({ recipes, cacheable }) => {
      // A mutation or eviction may have replaced this pending entry.
      if (recipeCatalogCache.get(levelSet) === next) {
        if (cacheable) next.expiresAt = Date.now() + RECIPE_CATALOG_TTL_MS;
        else recipeCatalogCache.delete(levelSet);
      }
      return recipes;
    }, error => {
      if (recipeCatalogCache.get(levelSet) === next) recipeCatalogCache.delete(levelSet);
      throw error;
    });
    recipeCatalogCache.set(levelSet, next);
    if (recipeCatalogCache.size > RECIPE_CATALOG_CACHE_LIMIT) {
      recipeCatalogCache.delete(recipeCatalogCache.keys().next().value!);
    }
    entry = next;
  }
  return structuredClone(await entry.promise);
}

async function loadRecipeCatalog(levelSet: string): Promise<{ recipes: RecipeEntry[]; cacheable: boolean }> {
  // 通用内容（common03）菜谱：后端动态接口直接下发（含 common01/02/common03），
  // 失败时回退静态 recipes.json（索引 + 分组文件）。
  let recipes: RecipeEntry[];
  let cacheable = true;
  try {
    const q = new URLSearchParams({ levelSet });
    const r = await fetch(`/api/recipes?${q}`);
    const data = await readApiJson<{ recipes?: RecipeEntry[] }>(r);
    recipes = data.recipes ?? [];
  } catch {
    cacheable = false;
    console.debug("[catalog] /api/recipes 不可用，回退静态 recipes.json");
    recipes = await fetchStaticRecipes().catch(() => []);
    recipes = dropLevelSetCopies(recipes, "recipes.json");
  }
  for (const r of recipes) {
    // 旧版 Unity 服务把 commonW6 的目录名直接作为分类，统一后再分组和筛选。
    if (r.type === "milk_tea") r.type = "milktea";
    // The commonW5 bridge name map supplies Chinese but returns the asset id as English.
    if (r.id === "Web_MixedFlourEgg" && r.group === "commonw5") {
      r.nameEn = "Plain Pancake Batter";
    }
    if (r.type === "sushi" && r.cookingStep === "Steamer") {
      r.cookingStep = "Pot";
    }
  }
  return { recipes, cacheable };
}

export async function fetchCookingSteps(): Promise<CookingStepEntry[]> {
  const data = await fetchStaticCatalog<CookingStepCatalog>("cooking-steps.json");
  return data.cookingSteps ?? [];
}

export async function fetchLevelRecipes(assetPath: string, readOnly = false): Promise<LevelRecipes> {
  const q = new URLSearchParams({ assetPath });
  if (readOnly) q.set("readOnly", "true");
  const r = await fetch(`/api/level-recipes?${q}`);
  return readApiJson<LevelRecipes>(r);
}

/** Optional 一键填充候选（hotdog 两套 / 披萨部件；guid 与旧自动填充同源）。 */
export async function fetchOptionalPresets(): Promise<OptionalPresets> {
  const r = await fetch("/api/level/optional-presets");
  return readApiJson<OptionalPresets>(r);
}

/** 覆盖写入 optionalRecipeMatchListItems（菜谱管理 Optional tab 写回）。 */
export async function saveOptionalItems(
  levelInfoAssetPath: string,
  guids: string[]
): Promise<void> {
  const r = await fetch("/api/level/optional-items", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ levelInfoAssetPath, guids }),
  });
  await readApiJson<{ ok?: boolean; error?: string }>(r);
}

/** 同步本关 BurgerOptional 并推导 optionalRecipeMatchListItems（所选汉堡夹心全集 + 中间产物）。 */
export async function computeBurgerOptionals(
  levelInfoAssetPath: string,
  recipeGuids: string[]
): Promise<{ guids: string[]; items: LevelOptionalItem[] }> {
  const data = await readRecipeMutation<{ guids?: string[]; items?: LevelOptionalItem[] }>(fetch("/api/recipes/compute-burger-optionals", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ levelInfoAssetPath, recipeGuids }),
  }));
  return { guids: data.guids ?? [], items: data.items ?? [] };
}

/** 🍕 披萨一键填充：有统一披萨时用共享生熟表，否则生成本关生熟表；含蘑菇时附加蘑菇节点。 */
export async function computePizzaOptionals(
  levelInfoAssetPath: string,
  recipeGuids: string[]
): Promise<{ guids: string[]; items: LevelOptionalItem[] }> {
  const data = await readRecipeMutation<{ guids?: string[]; items?: LevelOptionalItem[] }>(fetch("/api/recipes/compute-pizza-optionals", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ levelInfoAssetPath, recipeGuids }),
  }));
  return { guids: data.guids ?? [], items: data.items ?? [] };
}

/** 覆盖写入 includeRecipeMatchLists（菜谱管理 Matchlist tab 写回）。 */
export async function saveMatchlists(
  levelInfoAssetPath: string,
  keys: string[]
): Promise<void> {
  const r = await fetch("/api/level/matchlists", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ levelInfoAssetPath, keys }),
  });
  await readApiJson<{ ok?: boolean; error?: string }>(r);
}

/** 服务端按 LevelInfo 实际资产引用推断需要的 DLC 匹配表（只算不写）。
 *  依据 = PseudoPrefabSO.assetPath 的 `Assets/downloadablecontent/<dlcNN>/` 前缀，
 *  比前端按 catalog group 的启发式更权威（能抓到自定义菜谱深层嵌套的官方 DLC 节点，
 *  如 Burger大全早餐堡里的 dlc05 Breakfast_Bacon_Egg）。 */
export async function fetchMatchlistSuggestion(
  levelInfoAssetPath: string
): Promise<MatchlistSuggestion> {
  const r = await fetch(
    `/api/level/matchlists/suggest?levelInfoAssetPath=${encodeURIComponent(levelInfoAssetPath)}`
  );
  const d = await readApiJson<Partial<MatchlistSuggestion>>(r);
  return {
    required: d.required ?? [],
    current: d.current ?? [],
    missing: d.missing ?? [],
    skipped: d.skipped ?? [],
  };
}

export async function saveLevelRecipes(
  levelInfoAssetPath: string,
  recipeGuids: string[]
): Promise<string | null> {
  const data = await readRecipeMutation<{ ok?: boolean; message?: string }>(fetch("/api/level-recipes", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ levelInfoAssetPath, recipeGuids }),
  }));
  return data.message ?? null;
}

// ---------- Level admin ----------

export async function fetchSets(): Promise<LevelSetInfo[]> {
  const r = await fetch("/api/sets");
  const data = await readApiJson<LevelSetList>(r);
  return data.sets ?? [];
}

export async function fetchLevels(setName: string): Promise<LevelList["levels"]> {
  const set = encodeURIComponent(setName);
  const r = await fetch(`/api/sets/${set}/levels`);
  const data = await readApiJson<LevelList>(r);
  return data.levels ?? [];
}

/** 每关依赖资源统计（场景 guid 引用 + LevelInfoSO 菜谱/食材引用，按来源库去重计数；只读）。 */
export async function fetchResourceStats(setName: string): Promise<SetResourceStats> {
  const set = encodeURIComponent(setName);
  const r = await fetch(`/api/sets/${set}/resource-stats`);
  return readApiJson<SetResourceStats>(r);
}

export async function fetchLevelDetail(assetPath: string): Promise<LevelDetail> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/level?${q}`, { cache: "no-store" });
  return readApiJson<LevelDetail>(r);
}

export async function fetchMusicCatalog(): Promise<MusicCatalog["music"]> {
  try {
    const r = await fetch("/api/catalog/music");
    const data = await readApiJson<MusicCatalog>(r);
    return data.music ?? [];
  } catch {
    const data = await fetchStaticCatalog<AudioCatalog>("audio-catalog.json");
    return data.music ?? [];
  }
}

export async function fetchAudioDirectoryCatalog(): Promise<AudioDirectoryCatalog["audioDirectories"]> {
  try {
    const r = await fetch("/api/catalog/audio-directories");
    const data = await readApiJson<AudioDirectoryCatalog>(r);
    return data.audioDirectories ?? [];
  } catch {
    const data = await fetchStaticCatalog<AudioCatalog>("audio-catalog.json");
    return data.audioDirectories ?? [];
  }
}

export async function fetchAmbiences(): Promise<string[]> {
  const r = await fetch("/api/catalog/ambiences");
  const data = await readApiJson<AmbienceCatalog>(r);
  return data.ambiences ?? [];
}

export async function fetchDeathEffects(): Promise<DeathEffectCatalog["deathEffects"]> {
  try {
    const r = await fetch("/api/catalog/death-effects");
    const data = await readApiJson<DeathEffectCatalog>(r);
    return data.deathEffects ?? [];
  } catch {
    const data = await fetchStaticCatalog<AudioCatalog>("audio-catalog.json");
    return data.deathEffects ?? [];
  }
}

export async function fetchAudioKnowledge(): Promise<AudioKnowledge> {
  const empty: AudioKnowledge = {
    baseBundles: ["bundle47"],
    alwaysLoadedBundles: ["bundle18"],
    mandatoryDirectoryIds: [],
    directoryEvents: [],
    themes: [],
    deathThemes: [],
    ambienceLabels: [],
    itemAudioRules: [],
  };
  try {
    const r = await fetch("/api/catalog/audio-directories");
    const data = await readApiJson<AudioDirectoryCatalog>(r);
    return {
      baseBundles: data.baseBundles ?? empty.baseBundles,
      alwaysLoadedBundles: data.alwaysLoadedBundles ?? empty.alwaysLoadedBundles,
      mandatoryDirectoryIds: data.mandatoryDirectoryIds ?? [],
      availableAmbiences: data.availableAmbiences ?? [],
      directoryEvents: data.directoryEvents ?? [],
      themes: data.themes ?? [],
      deathThemes: data.deathThemes ?? [],
      ambienceLabels: data.ambienceLabels ?? [],
      itemAudioRules: data.itemAudioRules ?? [],
    };
  } catch {
    const data = await fetchStaticCatalog<AudioCatalog>("audio-catalog.json");
    return {
      baseBundles: data.baseBundles ?? empty.baseBundles,
      alwaysLoadedBundles: data.alwaysLoadedBundles ?? empty.alwaysLoadedBundles,
      mandatoryDirectoryIds: data.mandatoryDirectoryIds ?? [],
      availableAmbiences: data.availableAmbiences ?? [],
      directoryEvents: data.directoryEvents ?? [],
      themes: data.themes ?? [],
      deathThemes: data.deathThemes ?? [],
      ambienceLabels: data.ambienceLabels ?? [],
      itemAudioRules: data.itemAudioRules ?? [],
    };
  }
}

export async function fetchBundleAnalysis(assetPath: string): Promise<BundleAnalysis> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/level/bundles?${q}`);
  return readApiJson<BundleAnalysis>(r);
}

export interface BundleManifest {
  dependencies: { name: string; deps: string[] }[];
}

let _bundleGraph: Map<string, string[]> | null = null;

/** Loads the static AssetBundle dependency graph (bundle-manifest.json). Empty map on failure. */
export async function fetchBundleGraph(): Promise<Map<string, string[]>> {
  if (_bundleGraph) return _bundleGraph;
  try {
    const r = await fetch("/bundle-manifest.json");
    const data = await readApiJson<BundleManifest>(r);
    _bundleGraph = new Map(
      (data.dependencies ?? []).map((e) => [e.name, e.deps ?? []])
    );
  } catch {
    _bundleGraph = new Map();
  }
  return _bundleGraph;
}

/** Transitive closure of bundle seeds following the manifest dependency graph. */
export function bundleClosure(graph: Map<string, string[]>, seeds: Iterable<string>): Set<string> {
  const seen = new Set<string>();
  const stack: string[] = [];
  for (const s of seeds) if (s) stack.push(s);
  while (stack.length) {
    const b = stack.pop()!;
    if (!seen.add(b)) continue;
    const ds = graph.get(b);
    if (ds) for (const d of ds) if (!seen.has(d)) stack.push(d);
  }
  return seen;
}

// ---------- Audio export manifest ----------

let _audioExports: AudioExportManifest | null = null;

export async function fetchAudioExports(): Promise<AudioExportManifest | null> {
  if (_audioExports) return _audioExports;
  try {
    const r = await fetch("/api/audio/exports");
    if (r.ok) {
      _audioExports = await readApiJson<AudioExportManifest>(r);
      return _audioExports;
    }
  } catch { /* ignore */ }
  return null;
}

export function getAudioStreamUrl(relPath: string): string {
  return `/api/audio/stream?path=${encodeURIComponent(relPath)}`;
}

// ---------- Icon status ----------

export async function fetchIconsStatus(): Promise<IconStatusList> {
  const r = await fetch("/api/icons/status");
  return readApiJson<IconStatusList>(r);
}

export interface SetCreateBody {
  setName: string;
  levelSetName: string;
  levelSetNameZH: string;
  author: string;
}

export interface SetInfoUpdateBody {
  setName: string;
  levelSetName: string;
  levelSetNameZH: string;
  author: string;
  version: string;
}

export async function createSet(body: SetCreateBody): Promise<void> {
  const r = await fetch("/api/set/create", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

/** Permanently delete a level set folder and all its contents. */
export async function deleteSet(setName: string): Promise<void> {
  const r = await fetch("/api/set/delete", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export async function updateSetInfo(body: SetInfoUpdateBody): Promise<void> {
  const r = await fetch("/api/set/info", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

/** 启动关卡集导出（打包 → zip）。setNames 传多个集名即合并导出到同一 zip
 *  （OC2DIYLevel/levels/<set1>/、<set2>/… 并列，依赖包只带一份）。
 *  mode：all（关卡+依赖，默认）| levels（仅关卡集）| deps（仅依赖包）。
 *  depsVersion：deps 模式的依赖包打包版本（默认 = StubVersion.Value，建议与 requires.txt 一致）。
 *  selectedLevels：逐关卡选择性导出（仅单集；元素 = 场景名 sceneName；省略/空 =
 *  全量导出）。部分导出时 info bundle 内 levelInfos 会被临时过滤为入选关卡，
 *  zip 只携带入选 s_* 场景 bundle（后端构建后自动还原源资产）。
 *  任务在 Unity 后台异步执行，进度用 fetchSetExportStatus 轮询。 */
export async function startSetExport(
  setNames: string[],
  mode: "all" | "levels" | "deps" = "all",
  depsVersion?: string,
  selectedLevels?: string[]
): Promise<string> {
  const body: Record<string, unknown> = { setNames, mode };
  if (depsVersion) body.depsVersion = depsVersion;
  if (selectedLevels && selectedLevels.length > 0) body.selectedLevels = selectedLevels;
  try {
    const r = await fetch("/api/set/export", {
      method: "POST",
      signal: AbortSignal.timeout(30000),
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body),
    });
    const accepted = await readApiJson<{ ok?: boolean; exportId: string }>(r);
    return accepted.exportId;
  } catch (error) {
    throw new Error(`${error instanceof Error ? error.message : error}。启动结果尚未确认，请先查询导出状态，勿直接重复启动。`);
  }
}

export async function fetchSetExportStatus(): Promise<SetExportStatus> {
  const r = await fetch("/api/set/export/status", { cache: "no-store", signal: AbortSignal.timeout(10000) });
  return readApiJson<SetExportStatus>(r);
}

/** 依赖包清单（deps 导出弹窗展示用）：逐条目存在性/大小 + 运行时编译状态 +
 *  上次打包版本（预填）。 */
export async function fetchDepsExportManifest(): Promise<DepsExportManifest> {
  const r = await fetch("/api/set/export/deps-manifest");
  return readApiJson<DepsExportManifest>(r);
}

// ==================== Web 资源导出（音频 / 桌台 / 装饰双视图） ====================

export type WebAssetCategory = "audio" | "counter-icons" | "counter-3d" | "decor" | "food-icons";

export interface WebAssetCategoryInfo {
  available: boolean;
  manifest: string;
  baseUrl: string;
  count: number;
  backCount: number;
  iconCount: number;
  version: string;
}

export interface WebAssetsManifest {
  version: string;
  generatedAt: string;
  audio: WebAssetCategoryInfo;
  counterSkins: WebAssetCategoryInfo;
  decor: WebAssetCategoryInfo;
  /** 菜谱/食材原图。count = 菜谱张数，iconCount = 食材张数。旧桥可能缺此字段。 */
  foodIcons?: WebAssetCategoryInfo;
}

export interface WebAssetExportSummary {
  audioClips: number;
  audioFailed: number;
  counterIcons: number;
  counterIconsFailed: number;
  counter3d: number;
  counter3dFailed: number;
  decorFront: number;
  decorBack: number;
  decorDetailFront: number;
  decorDetailBack: number;
  decorModels: number;
  decorMissing: number;
  decorFailed: number;
  foodRecipes?: number;
  foodIngredients?: number;
  foodIconsFailed?: number;
}

export interface WebAssetExportStatus {
  status: "idle" | "running" | "done" | "error";
  phase: string;
  progress: number;
  message: string;
  error: string;
  startedAt: string;
  finishedAt: string;
  durationMs: number;
  categories: string[];
  force: boolean;
  summary: WebAssetExportSummary;
}

export async function startWebAssetsExport(force: boolean, categories: WebAssetCategory[]): Promise<void> {
  const r = await fetch("/api/web-assets/export", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ force, categories }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export async function fetchWebAssetsExportStatus(): Promise<WebAssetExportStatus> {
  const r = await fetch("/api/web-assets/export/status", { cache: "no-store" });
  return readApiJson<WebAssetExportStatus>(r);
}

export async function fetchWebAssetsManifest(): Promise<WebAssetsManifest> {
  const r = await fetch("/api/web-assets/manifest", { cache: "no-store" });
  return readApiJson<WebAssetsManifest>(r);
}

// ==================== CustomStub（随机食材箱等关卡代码）web 工具 ====================

/** 关卡集 CustomStub 状态（已拷贝/漂移/DLL 新鲜度）。编辑器未装 CustomStub 时抛错（501）。 */
export async function fetchSetStubStatus(setName: string): Promise<SetStubStatus> {
  const r = await fetch(`/api/set/stub/status?set=${encodeURIComponent(setName)}`);
  return readApiJson<SetStubStatus>(r);
}

/** 拷贝母本到关卡集（首次）/ 同步更新（漂移时）。返回结果文案。
 *  可能触发域重载（连接重置属预期），调用方需轮询 health 恢复。 */
export async function stubCopyToSet(setName: string): Promise<string> {
  const r = await fetch("/api/set/stub/copy", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName }),
  });
  const d = await readApiJson<{ ok?: boolean; message?: string }>(r);
  return d.message ?? "";
}

/** 编译 Stub DLL 一键全链路：同步母本 → Unity 编译 → 域重载后自动 staging。
 *  返回结果文案；连接重置属预期，调用方需轮询 health → status 至 dllState=fresh。 */
export async function stubCompileDll(setName: string): Promise<string> {
  const r = await fetch("/api/set/stub/compile", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName }),
  });
  const d = await readApiJson<{ ok?: boolean; message?: string }>(r);
  return d.message ?? "";
}

/** 下载导出的 zip。fileName 来自导出完成状态的 zipFileName（也可作为回退查找名）。 */
export async function downloadSetExportZip(
  setName: string,
  fileName: string
): Promise<{ blob: Blob; fileName: string }> {
  const q = new URLSearchParams({ setName, fileName });
  const r = await fetch(`/api/set/export/download?${q}`, { signal: AbortSignal.timeout(300000) });
  if (!r.ok) {
    const err = await r.json().catch(() => ({}));
    throw new Error(err.error ?? `下载失败（HTTP ${r.status}）`);
  }
  const cd = r.headers.get("Content-Disposition") ?? "";
  const m = /filename="?([^";]+)"?/.exec(cd);
  return { blob: await r.blob(), fileName: m?.[1] || fileName };
}

export interface LevelCreateBody {
  setName: string;
  levelId: string;
  levelName: string;
  levelNameZH: string;
  gameMode?: LevelGameMode;
}

export async function createLevel(body: LevelCreateBody): Promise<void> {
  const r = await fetch("/api/level/create", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

/** newSceneName 是场景文件 / sceneName / AssetBundle 后缀，可含 s_。目录名由后端按场景名推导。 */
export async function renameLevel(setName: string, levelId: string, newSceneName: string): Promise<void> {
  const r = await fetch("/api/level/rename", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, levelId, newSceneName }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export interface LevelInfoUpdateBody {
  assetPath: string;
  levelName: string;
  levelNameZH: string;
  // sceneName 已移除直改入口（不挪文件的直改会导致场景失联），改名走 renameLevel。
  debugRecipeCount: number;
  disableDynamicParenting: boolean;
  /** Omitted/false update flag preserves existing value, including legacy requests. */
  updateEnableRespawnBounds?: boolean;
  enableRespawnBounds?: boolean;
  minOrderCount: number;
  maxOrderCount: number;
  gridHalfSizeX: number;
  gridHalfSizeY: number;
  gridHalfSizeZ: number;
  dependencies: string[];
}

export async function fetchLevelModeConfig(assetPath: string): Promise<LevelModeConfig> {
  const r = await fetch(`/api/level/mode-config?assetPath=${encodeURIComponent(assetPath)}`, {
    cache: "no-store", signal: AbortSignal.timeout(30_000),
  });
  return readApiJson<LevelModeConfig>(r);
}

/** Read-only computation. Safe to repeat; it never saves mode or scene assets. */
export async function previewHordeSmartConfig(body: HordeSmartPreviewRequest): Promise<HordeSmartPreviewResponse> {
  const config = inspectHordeSmartProfile(body.config.hordeSmartConfig).kind === "empty"
    ? { ...body.config, hordeSmartConfig: null } : body.config;
  const r = await fetch("/api/level/horde-smart-preview", {
    method: "POST", cache: "no-store",
    headers: { "Content-Type": "application/json" }, body: JSON.stringify({ ...body, config }),
  });
  return readApiJson<HordeSmartPreviewResponse>(r);
}

export async function updateLevelModeConfig(body: LevelModeConfig): Promise<void> {
  const profile = inspectHordeSmartProfile(body.hordeSmartConfig);
  if (profile.kind === "invalid" || profile.kind === "future") throw new Error(profile.error);
  // Compatibility for an older Bridge that returns Unity's empty inline object.
  // Normalize only the serialized request; leave the caller's authoring data intact.
  const request = profile.kind === "empty" ? { ...body, hordeSmartConfig: null } : body;
  const r = await fetch("/api/level/mode-config", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(request),
    signal: AbortSignal.timeout(120_000),
  });
  const result = await readApiJson<{ ok?: boolean; error?: string }>(r);
  if (result.error || result.ok !== true) throw new Error(result.error || "后端未确认保存。");
}

/** Changing controllers is separate from saving phase/wave data. Always verify the resulting mode. */
export async function changeLevelMode(assetPath: string, gameMode: LevelGameMode, convertHordeObjects = false): Promise<LevelDetail> {
  const r = await fetch("/api/level/mode", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, gameMode, convertHordeObjects }),
  });
  const result = await readApiJson<{ ok?: boolean; error?: string }>(r);
  if (result.error || result.ok !== true) throw new Error(result.error || "切换模式未得到成功确认。");
  try {
    const detail = await fetchLevelDetail(assetPath);
    if (!detail || detail.gameMode !== gameMode) throw new Error("回读的关卡模式与请求不一致。");
    return detail;
  } catch (error) {
    throw new Error(`后端已确认切换，但详情回读失败：${error instanceof Error ? error.message : error}。请先重新加载详情核实当前模式。`);
  }
}

export async function updateLevelInfo(body: LevelInfoUpdateBody): Promise<void> {
  const r = await fetch("/api/level/info", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  await readApiJson<{ ok?: boolean }>(r);
  if (body.updateEnableRespawnBounds) {
    const saved = await fetchLevelDetail(body.assetPath);
    if (saved.enableRespawnBounds !== body.enableRespawnBounds) throw new Error("enableRespawnBounds 保存后读回不一致，请重新加载核实。");
  }
}

export interface LevelConfigUpdateBody {
  assetPath: string;
  /** Each omitted/null config is unchanged. All supplied players validate before any mutation.
   * scriptedRecipes null/omitted preserves, [] clears; Campaign only; Web enabled is exclusive. */
  config_1p?: PerPlayerConfig | null;
  config_2p?: PerPlayerConfig | null;
  config_3p?: PerPlayerConfig | null;
  config_4p?: PerPlayerConfig | null;
}

export async function updateLevelConfig(body: LevelConfigUpdateBody): Promise<void> {
  const r = await fetch("/api/level/config", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export interface LevelAudioUpdateBody {
  sceneAssetPath: string;
  inLevelMusicGuid: string;
  /** 自定义 BGM 文件名（data/bgm/ 下，含扩展名）；非空时优先于 inLevelMusicGuid。 */
  customMusicFile: string;
  ambiences: string[];
  audioDirectoryGuids: string[];
  onDeathEffectGuid: string;
}

export async function updateLevelAudio(body: LevelAudioUpdateBody): Promise<void> {
  const r = await fetch("/api/level/audio", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

// ---------- Custom level BGM (data/bgm/) ----------

export async function fetchCustomMusic(setName: string): Promise<CustomMusicEntry[]> {
  const r = await fetch(`/api/level/music/custom?set=${encodeURIComponent(setName)}`);
  const data = await readApiJson<{ files?: CustomMusicEntry[] }>(r);
  return data.files ?? [];
}

export async function uploadCustomMusic(
  setName: string,
  fileName: string,
  data: ArrayBuffer | Uint8Array | Blob
): Promise<CustomMusicUploadResult> {
  const r = await fetch(
    `/api/level/music/custom/upload?set=${encodeURIComponent(setName)}&file=${encodeURIComponent(fileName)}`,
    {
      method: "POST",
      headers: { "Content-Type": "application/octet-stream" },
      body: data as BodyInit,
    }
  );
  return await readApiJson<CustomMusicUploadResult>(r);
}

export async function deleteCustomMusic(setName: string, fileName: string): Promise<void> {
  const r = await fetch("/api/level/music/custom/delete", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, fileName }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export function getCustomMusicStreamUrl(setName: string, fileName: string): string {
  return `/api/level/music/custom/stream?set=${encodeURIComponent(setName)}&file=${encodeURIComponent(fileName)}`;
}

export async function deleteLevel(setName: string, levelId: string): Promise<void> {
  const r = await fetch("/api/level/delete", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, levelId }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export async function deleteLevels(setName: string, levelIds: string[]): Promise<void> {
  const r = await fetch("/api/level/delete-batch", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, levelIds }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export interface LevelDeletePreviewItem {
  levelId: string;
  paths: string[];
}

export async function fetchDeletePreviewBatch(
  setName: string,
  levelIds: string[]
): Promise<LevelDeletePreviewItem[]> {
  const r = await fetch("/api/level/delete-preview-batch", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, levelIds }),
  });
  const data = await readApiJson<{ levels?: LevelDeletePreviewItem[] }>(r);
  return data.levels ?? [];
}

export async function reorderLevels(setName: string, levelIds: string[]): Promise<void> {
  const r = await fetch("/api/level/reorder", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, levelIds }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

/** 批量保存关卡分组（仅传发生变化的关卡；group="" 表示取消分组）。 */
export interface LevelGroupItem {
  levelId: string;
  assetPath: string;
  group: string;
}

export async function saveLevelGroups(setName: string, items: LevelGroupItem[]): Promise<void> {
  const r = await fetch("/api/level/group-save", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, items }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export async function fetchDeletePreview(setName: string, levelId: string): Promise<string[]> {
  const q = new URLSearchParams({ setName, levelId });
  const r = await fetch(`/api/level/delete-preview?${q}`);
  const data = await readApiJson<{ paths?: string[] }>(r);
  return data.paths ?? [];
}

export async function reloadPseudo(): Promise<void> {
  const r = await fetch("/api/reload", { method: "POST" });
  await readApiJson<{ ok?: boolean }>(r);
}

export async function setDeathTheme(sceneAssetPath: string, theme: string): Promise<void> {
  const r = await fetch("/api/scene/death", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ sceneAssetPath, theme }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

export async function setKillPlaneBounds(
  sceneAssetPath: string,
  cx: number,
  cz: number,
  sx: number,
  sz: number
): Promise<void> {
  const r = await fetch("/api/scene/killplane", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ sceneAssetPath, cx, cz, sx, sz }),
  });
  await readApiJson<{ ok?: boolean }>(r);
}

/** Upload an image-floor texture (base64) into the level set's data dir.
 *  Returns the asset path of the imported texture, e.g.
 *  "Assets/LevelSets/<set>/data/<fileName>". */
export async function uploadImageFloor(
  setName: string,
  fileName: string,
  base64: string
): Promise<string> {
  const r = await fetch("/api/level/image-upload", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, fileName, base64 }),
  });
  const data = await readApiJson<{ texturePath?: string; error?: string }>(r);
  return data.texturePath ?? "";
}

/** URL that serves the raw bytes of a data-dir asset (for canvas preview). */
export function imageFloorUrl(texturePath: string): string {
  return `/api/level/data-file?path=${encodeURIComponent(texturePath)}`;
}

/** 随机食材箱问号图标样式（Assets/commonW1/question_mark/*.png，Unity 侧目录扫描）。 */
export type QuestionMarkStyle = {
  name: string;
  guid: string;
  isDefault: boolean;
};

export async function fetchQuestionMarks(): Promise<QuestionMarkStyle[]> {
  const r = await fetch("/api/catalog/questionmarks");
  const data = await readApiJson<{ items: QuestionMarkStyle[] }>(r);
  return data.items ?? [];
}

/** 问号图标缩略图 URL（回源 PNG）。 */
export function questionMarkIconUrl(guid: string): string {
  return `/api/catalog/questionmarks/icon?guid=${encodeURIComponent(guid)}`;
}

/** 空气候卡片图标 URL（回源 Assets/commonW1/random_crate/air_icon.png；缺失 404 →
 * 前端回落「∅ 空气」文字占位）。 */
export function crateAirIconUrl(): string {
  return "/api/catalog/crate-air/icon";
}

/** Upload a level screenshot image (base64) into the level's data dir.
 *  Assigns the imported Sprite to LevelInfoSO.screenshot. */
export async function uploadScreenshot(
  assetPath: string,
  fileName: string,
  base64: string
): Promise<string> {
  const r = await fetch("/api/level/screenshot-upload", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, fileName, base64 }),
  });
  const data = await readApiJson<{ texturePath?: string; error?: string }>(r);
  return data.texturePath ?? "";
}

/** Capture the active Unity scene camera as a JPEG data URL payload. */
export async function captureUnityScreenshot(
  assetPath: string,
  width: number,
  height: number,
  quality = 90
): Promise<{ base64: string; width: number; height: number }> {
  const r = await fetch("/api/level/screenshot-capture", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, width, height, quality }),
  });
  const data = await readApiJson<{ base64?: string; width?: number; height?: number }>(r);
  return { base64: data.base64 ?? "", width: data.width ?? width, height: data.height ?? height };
}

// ---------- 汇总页导出背景图 ----------

export interface SummaryBgResult {
  path: string;
  dim: number;
}

/** 上传汇总导出背景图（base64）。fileName/base64 留空 = 只更新遮罩浓度。
 *  落盘在关卡 data 目录的 summary_bg~/（Unity 忽略 → 不进 AssetBundle、不增大分发包）。 */
export async function saveSummaryBg(
  assetPath: string,
  dim: number,
  fileName = "",
  base64 = ""
): Promise<SummaryBgResult> {
  const r = await fetch("/api/level/summary-bg-upload", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, fileName, base64, dim }),
  });
  const data = await readApiJson<{ path?: string; dim?: number }>(r);
  return { path: data.path ?? "", dim: data.dim ?? dim };
}

export async function clearSummaryBg(assetPath: string): Promise<void> {
  const r = await fetch("/api/level/summary-bg-clear", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath }),
  });
  await readApiJson<{ path?: string }>(r);
}

// ---------- 菜谱分工配置 / 汇总页 readme（关卡 data 目录数据文件，`~` 目录不进包） ----------

/** 读取分工配置；未配置或文件缺失返回 null。 */
export async function fetchLevelAssignment(assetPath: string): Promise<LevelAssignmentData | null> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/level/assignment?${q}`);
  const data = await readApiJson<AssignmentResult>(r);
  if (!data.exists || !data.json) return null;
  try {
    return JSON.parse(data.json) as LevelAssignmentData;
  } catch {
    throw new Error("分工配置解析失败（assignment.json 不是合法 JSON，可在分工模式页重新保存覆盖）");
  }
}

export async function saveLevelAssignment(assetPath: string, data: LevelAssignmentData): Promise<void> {
  const r = await fetch("/api/level/assignment-save", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, json: JSON.stringify(data) }),
  });
  await readApiJson<AssignmentResult>(r);
}

export async function clearLevelAssignment(assetPath: string): Promise<void> {
  const r = await fetch("/api/level/assignment-clear", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath }),
  });
  await readApiJson<AssignmentResult>(r);
}

// ---------- 订单顺序（order_seq~/order_seq.json；场景载体由写回/导出烘焙） ----------

/** 读取订单顺序配置；未配置或文件缺失返回 null（= 原版随机出单）。 */
export async function fetchLevelOrderSequence(assetPath: string): Promise<LevelOrderSequence | null> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/level/order-sequence?${q}`, { cache: "no-store" });
  const data = await readApiJson<OrderSequenceResult>(r);
  if (!data.exists) return null;
  try {
    const parsed = JSON.parse(data.json);
    if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) throw new Error("Expected object");
    return parsed as LevelOrderSequence;
  } catch {
    throw new Error("订单顺序配置解析失败（order_seq.json 不是合法 JSON，可在菜谱管理重新保存覆盖）");
  }
}

/** Enabled Web sequence requires Campaign and empty native arrays for every player.
 * Never clear native sequences implicitly. Backend is authoritative; verify saved JSON by GET. */
export async function saveLevelOrderSequence(assetPath: string, data: LevelOrderSequence): Promise<void> {
  if (data.enabled) {
    const detail = await fetchLevelDetail(assetPath);
    if (detail.gameMode !== "Campaign") throw new Error("Web OrderSequence 仅支持 Campaign。");
    if (detail.configs.some(config => (config.scriptedRecipes?.length ?? 0) > 0)) {
      throw new Error("原生 scriptedRecipes 非空；请先在关卡配置中显式清空全部人数序列。");
    }
  }
  const r = await fetch("/api/level/order-sequence-save", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, json: JSON.stringify(data) }),
  });
  await readApiJson<OrderSequenceResult>(r);
  const saved = await fetchLevelOrderSequence(assetPath);
  if (JSON.stringify(saved) !== JSON.stringify(data)) throw new Error("订单顺序保存后读回不一致，请重新加载核实。");
}

/** 清除订单顺序配置（场景载体由下一次写回/导出清理）。 */
export async function clearLevelOrderSequence(assetPath: string): Promise<void> {
  const r = await fetch("/api/level/order-sequence-clear", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath }),
  });
  await readApiJson<OrderSequenceResult>(r);
}

export async function fetchLevelWorkload(assetPath: string): Promise<LevelWorkloadData | null> {
  const q = new URLSearchParams({ assetPath });
  const data = await readApiJson<WorkloadResult>(await fetch(`/api/level/workload?${q}`));
  if (!data.exists || !data.json) return null;
  return JSON.parse(data.json) as LevelWorkloadData;
}

export async function saveLevelWorkload(assetPath: string, data: LevelWorkloadData): Promise<void> {
  const r = await fetch("/api/level/workload-save", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, json: JSON.stringify(data) }),
  });
  await readApiJson<WorkloadResult>(r);
}

/** 读取汇总页 readme HTML；未编辑过返回 ""。 */
export async function fetchLevelReadme(assetPath: string): Promise<string> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/level/readme?${q}`);
  const data = await readApiJson<LevelReadmeResult>(r);
  return data.exists ? data.html ?? "" : "";
}

export async function saveLevelReadme(assetPath: string, html: string): Promise<void> {
  const r = await fetch("/api/level/readme-save", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath, html }),
  });
  await readApiJson<LevelReadmeResult>(r);
}

export async function clearLevelReadme(assetPath: string): Promise<void> {
  const r = await fetch("/api/level/readme-clear", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath }),
  });
  await readApiJson<LevelReadmeResult>(r);
}

// ---------- Custom Recipe Management ----------

export async function fetchCustomRecipeConfig(setName: string): Promise<CustomRecipeConfig> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-recipes/config?${q}`);
  return readApiJson<CustomRecipeConfig>(r);
}

export async function fetchLibraryCustomRecipeConfig(libraryId: string): Promise<CustomRecipeConfig> {
  const q = new URLSearchParams({ libraryId });
  const r = await fetch(`/api/custom-recipes/config?${q}`);
  return readApiJson<CustomRecipeConfig>(r);
}

export async function fetchCustomRecipes(setName: string): Promise<CustomRecipeSummary[]> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-recipes?${q}`);
  const data = await readApiJson<{ recipes?: CustomRecipeSummary[] }>(r);
  return data.recipes ?? [];
}

export async function fetchLibraryCustomRecipes(libraryId: string): Promise<CustomRecipeSummary[]> {
  const q = new URLSearchParams({ libraryId });
  const r = await fetch(`/api/custom-recipes?${q}`);
  const data = await readApiJson<{ recipes?: CustomRecipeSummary[] }>(r);
  return data.recipes ?? [];
}

export async function fetchCustomRecipeReferences(setName: string): Promise<CustomRecipeReferences> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-recipes/references?${q}`);
  return readApiJson<CustomRecipeReferences>(r);
}

export async function fetchLibraryCustomRecipeReferences(libraryId: string): Promise<CustomRecipeReferences> {
  const q = new URLSearchParams({ libraryId });
  const r = await fetch(`/api/custom-recipes/references?${q}`);
  return readApiJson<CustomRecipeReferences>(r);
}

// ---------- 一键统一面包皮 ----------

/** 扫描本关卡集 custom_recipes 内全部面包层 + 可选目标面包皮（commonW2 的只读展示）。 */
export async function fetchBunUsage(setName: string): Promise<BunUsageReport> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-recipes/bun-usage?${q}`);
  const data = await readApiJson<Partial<BunUsageReport>>(r);
  return {
    buns: data.buns ?? [],
    usages: data.usages ?? [],
    sharedUsages: data.sharedUsages ?? [],
  };
}

/** 把选中菜谱里的面包层原位换成 targetBunId。只改菜谱资产，不联动关卡/场景。 */
export async function replaceBun(body: {
  setName: string;
  targetBunId: string;
  assetPaths: string[];
  dryRun?: boolean;
}): Promise<BunReplaceResult> {
  const response = fetch("/api/custom-recipes/replace-bun", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = body.dryRun
    ? await readApiJson<Partial<BunReplaceResult>>(await response)
    : await readRecipeMutation<Partial<BunReplaceResult>>(response);
  return {
    changed: data.changed ?? 0,
    layers: data.layers ?? 0,
    recipes: data.recipes ?? [],
    skipped: data.skipped ?? [],
    warnings: data.warnings ?? [],
  };
}

// ---------- 资产瘦身（自定义菜谱页 📦） ----------

/** 扫描本关卡集 custom_recipes 的贴图/模型导入参数（瘦身前概览，不改任何文件）。 */
export async function fetchAssetOptimizeUsage(setName: string): Promise<AssetOptimizeUsage> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-recipes/optimize-usage?${q}`);
  const data = await readApiJson<Partial<AssetOptimizeUsage>>(r);
  return {
    setName: data.setName ?? setName,
    recipesDir: data.recipesDir ?? "",
    dirExists: data.dirExists ?? false,
    textures: data.textures ?? [],
    models: data.models ?? [],
  };
}

/** 一键瘦身：只改 .meta 导入参数（贴图 maxTextureSize / 模型 meshCompression+读写+优化），
 *  不改源 FBX/PNG；重新导出关卡集后 bundle 变小。 */
export async function optimizeCustomRecipeAssets(body: {
  setName: string;
  textureMaxSize: number;
  iconMaxSize: number;
  meshCompression: string;
  dryRun?: boolean;
}): Promise<AssetOptimizeResult> {
  const response = fetch("/api/custom-recipes/optimize", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = body.dryRun
    ? await readApiJson<Partial<AssetOptimizeResult>>(await response)
    : await readRecipeMutation<Partial<AssetOptimizeResult>>(response);
  return {
    texturesChanged: data.texturesChanged ?? 0,
    modelsChanged: data.modelsChanged ?? 0,
    details: data.details ?? [],
    skipped: data.skipped ?? [],
  };
}

// ---------- Burger大全 组装工作台（commonW2 共享汉堡库） ----------

/** 汉堡工作台数据。includeModelless=true 时额外下发「无堆叠模型」的自定义菜谱候选
 *  （默认后端过滤掉——选了运行时也看不见；开关用于排查）。 */
export async function fetchBurgerDefinitions(
  setName?: string,
  includeModelless = false
): Promise<BurgerDefinitionList> {
  const params = new URLSearchParams();
  if (setName) params.set("setName", setName);
  if (includeModelless) params.set("includeModelless", "1");
  const q = params.toString() ? `?${params}` : "";
  const r = await fetch(`/api/burger/definitions${q}`);
  return readApiJson<BurgerDefinitionList>(r);
}

export async function createBurger(body: BurgerCreateRequest): Promise<BurgerCreateResult> {
  return readRecipeMutation<BurgerCreateResult>(fetch("/api/burger/create", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }));
}

export async function updateBurgerDefinition(body: BurgerDefinitionUpdate): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/burger/definition/update", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }));
}

export async function createCustomRecipe(body: CustomRecipeEdit): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/custom-recipes/create", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }));
}

export async function updateCustomRecipe(body: CustomRecipeEdit): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/custom-recipes/update", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }));
}

export async function deleteCustomRecipe(assetPath: string): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/custom-recipes/delete", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ assetPath }),
  }));
}

export async function uploadCustomRecipeIcon(
  setName: string,
  recipeAssetPath: string,
  fileName: string,
  base64: string
): Promise<string> {
  const data = await readRecipeMutation<{ texturePath?: string; error?: string }>(fetch("/api/custom-recipes/upload-icon", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, recipeAssetPath, fileName, base64 }),
  }));
  return data.texturePath ?? "";
}

export async function uploadCustomRecipeModel(
  setName: string,
  recipeAssetPath: string,
  fileName: string,
  base64: string
): Promise<CustomRecipeUploadResult> {
  return uploadCustomRecipeModelFiles(setName, recipeAssetPath, [{ fileName, base64 }]);
}

export interface CustomRecipeUploadFile {
  fileName: string;
  base64: string;
}

export interface CustomRecipeUploadResult {
  ok?: boolean;
  error?: string;
  /** Unity 导入后的模型原始尺寸（不含配置变换），用于按 Unity 实际尺寸校准缩放/位置。 */
  rawSizeX?: number;
  rawSizeY?: number;
  rawSizeZ?: number;
  rawMinY?: number;
}

/** 上传模型 + 贴图组合（第一个 .fbx/.obj 为主模型，其余 PNG/JPG 为贴图）。
 *  返回 Unity 导入后的原始尺寸，前端据此自动校准缩放/位置。 */
export async function uploadCustomRecipeModelFiles(
  setName: string,
  recipeAssetPath: string,
  files: CustomRecipeUploadFile[]
): Promise<CustomRecipeUploadResult> {
  return readRecipeMutation<CustomRecipeUploadResult>(fetch("/api/custom-recipes/upload-model", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, recipeAssetPath, files }),
  }));
}

export interface CustomRecipeModelTemplate {
  id: string;
  assetPath: string;
  isDefault: boolean;
  sizeBytes: number;
}

/** 内置模板网格列表（commonW2 自制模型库的只读 FBX）。 */
export async function fetchModelTemplates(): Promise<CustomRecipeModelTemplate[]> {
  const r = await fetch("/api/custom-recipes/model-templates");
  const d = await readApiJson<{ templates?: CustomRecipeModelTemplate[] }>(r);
  return d.templates ?? [];
}

/** 模板网格模式：不传 FBX，后端从模板库**拷贝一份字节**到本菜谱 models 目录并改名，
 *  配前端生成的贴图即可零建模做出夹心模型。files 只放贴图（可为空）。 */
export async function uploadCustomRecipeTemplateModel(
  setName: string,
  recipeAssetPath: string,
  templateMeshId: string,
  files: CustomRecipeUploadFile[]
): Promise<CustomRecipeUploadResult> {
  return readRecipeMutation<CustomRecipeUploadResult>(fetch("/api/custom-recipes/upload-model", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      setName,
      recipeAssetPath,
      files,
      useTemplateMesh: true,
      templateMeshId,
    }),
  }));
}

/** 列出菜谱 models 目录内的模型/贴图文件（供 3D 在线预览）。 */
export async function fetchCustomRecipeModelFiles(assetPath: string): Promise<string[]> {
  const r = await fetch(`/api/custom-recipes/model-files?assetPath=${encodeURIComponent(assetPath)}`);
  const data = await readApiJson<{ files?: string[] }>(r);
  return data.files ?? [];
}

export interface CustomRecipeModelSource {
  /** 网格所在资产目录；"" = 没有可预览的本地网格。 */
  dirAssetPath: string;
  /** 主网格文件名（.fbx/.obj）；"" = 无。 */
  modelFile: string;
  /** 该目录下与本模型相关的文件（网格 + 主贴图 + 可选 .mtl）。 */
  files: string[];
}

/** 解析菜谱可预览的网格来源。兼容两种形态：
 *  ① 上传约定目录 `<菜谱目录>/models/<id>/`；
 *  ② `CustomRecipeSO.model` 引用的共享 prefab（commonW2 扁平模型库）。
 *  旧桥没有该端点时抛错，调用方需回退到 fetchCustomRecipeModelFiles。 */
export async function fetchCustomRecipeModelSource(assetPath: string): Promise<CustomRecipeModelSource> {
  const r = await fetch(`/api/custom-recipes/model-source?assetPath=${encodeURIComponent(assetPath)}`);
  const d = await readApiJson<Partial<CustomRecipeModelSource>>(r);
  return {
    dirAssetPath: d.dirAssetPath ?? "",
    modelFile: d.modelFile ?? "",
    files: d.files ?? [],
  };
}

export interface CustomRecipeScanDiag {
  setName: string;
  recipesDir: string;
  dirExists: boolean;
  scannedCount: number;
  loadedCount: number;
  fsAssets: string[];
}

export interface CustomRecipeDiagnose {
  assetPath: string;
  error?: string;
  modelDirect: boolean;
  modelSOBased: boolean;
  modelPath?: string;
  modelType?: string;
  modelStructure?: string;
  rendererCount: number;
  meshCount: number;
  materialCount: number;
  boundsMinX: number;
  boundsMinY: number;
  boundsMinZ: number;
  boundsSizeX: number;
  boundsSizeY: number;
  boundsSizeZ: number;
  compositionCount: number;
  cookingStepSet: boolean;
  platingStepSet: boolean;
  platingPrefabSet: boolean;
  modelScale: number;
  modelRotationX: number;
  modelRotationY: number;
  modelRotationZ: number;
  modelPositionX: number;
  modelPositionY: number;
  modelPositionZ: number;
}

/** 菜谱模型/装盘链路诊断（只读），排查"模型在游戏中不显示"。 */
export async function diagnoseCustomRecipe(assetPath: string): Promise<CustomRecipeDiagnose> {
  const r = await fetch(`/api/custom-recipes/diagnose?assetPath=${encodeURIComponent(assetPath)}`);
  return readApiJson<CustomRecipeDiagnose>(r);
}

/** 诊断：文件系统上实际存在哪些菜谱资产（桥为新代码时可用）。 */
export async function fetchCustomRecipeScanDiag(setName: string): Promise<CustomRecipeScanDiag> {
  const r = await fetch(`/api/custom-recipes/debug-scan?setName=${encodeURIComponent(setName)}`);
  const data = await readApiJson<CustomRecipeScanDiag>(r);
  return data;
}

export async function addCustomRecipeCategory(setName: string, id: string, zh: string, en: string): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/custom-recipes/category/add", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, id, zh, en }),
  }));
}

export async function renameCustomRecipeCategory(setName: string, oldId: string, newId: string, newZh: string, newEn: string): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/custom-recipes/category/rename", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, oldId, newId, newZh, newEn }),
  }));
}

export async function deleteCustomRecipeCategory(setName: string, category: string): Promise<void> {
  await readRecipeMutation<{ ok?: boolean }>(fetch("/api/custom-recipes/category/delete", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, category }),
  }));
}

export async function fetchCounterAppearances(): Promise<CounterAppearanceCatalog> {
  const data = await fetchStaticCatalog<CounterAppearanceCatalog>("counter-appearances.json");
  return data;
}

/** 桌台皮肤 3D 资产 manifest（Unity 菜单导出；桥在线时经 /api/counter-skins/3d/ 只读路由）。 */
export async function fetchCounter3dManifest(): Promise<Counter3dManifest> {
  const r = await fetch("/api/counter-skins/3d/manifest.json");
  if (!r.ok) throw new Error(`counter-skins/3d manifest ${r.status}`);
  const data = await readApiJson<Counter3dManifest>(r);
  _counter3dVersion = data.generatedAt ?? "";
  return data;
}

let _counter3dVersion = "";

/** 3D 资产文件 URL（带 generatedAt 防旧缓存）。 */
export function counter3dUrl(name: string): string {
  const v = _counter3dVersion;
  return `/api/counter-skins/3d/${encodeURIComponent(name)}${v ? `?v=${encodeURIComponent(v)}` : ""}`;
}

let _counterIconVersion = "";
let _counterIconVersionPromise: Promise<void> | null = null;

/** 桌台图标清单（exports/counter-skins/icons/manifest.json）：只取版本号做缓存击穿。 */
export function ensureCounterIconVersion(): Promise<void> {
  if (_counterIconVersionPromise) return _counterIconVersionPromise;
  _counterIconVersionPromise = fetch("/api/counter-skins/icons/manifest.json", { cache: "no-cache" })
    .then((r) => (r.ok ? (r.json() as Promise<{ version?: string }>) : null))
    .then((m) => {
      _counterIconVersion = m?.version ?? "";
    })
    .catch(() => {
      _counterIconVersion = "";
    });
  return _counterIconVersionPromise;
}

/** 桌台图标 URL（位于 exports/counter-skins/icons，经后端只读路由）。 */
export function counterSkinIconUrl(file: string): string {
  const name = file.replace(/\.png$/i, "");
  const v = _counterIconVersion;
  return `/api/counter-skins/icon/${encodeURIComponent(name)}.png${v ? `?v=${encodeURIComponent(v)}` : ""}`;
}

export async function fetchSwitchMaterials(): Promise<SwitchMaterialOption[]> {
  const data = await fetchStaticCatalog<SwitchMaterialCatalog>("switch-materials.json");
  // 只保留真正的材质 SO；旧目录缺 materialAssetPath 时按已知 prefab SO id 兜底过滤
  //（选中非材质会让宿主 LoadAsset<Material> 失败并触发 PseudoPrefab 重入）。
  return (data.materials ?? []).filter((m) => {
    if (m.materialAssetPath) return /\.mat$/i.test(m.materialAssetPath);
    return m.id !== "Switch" && m.id !== "PressureSwitch";
  });
}

// ---------- Write-back History（关卡管理「工具与历史」弹窗消费） ----------

/** 某关最近 15 次写回记录清单（含 diff 概要计数），新→旧。 */
export async function fetchWriteBackHistory(setName: string, levelId: string): Promise<WriteBackHistoryItem[]> {
  const q = new URLSearchParams({ set: setName, level: levelId });
  const data = await readApiJson<WriteBackHistoryList>(await fetch(`/api/writeback/history?${q}`));
  return data.items ?? [];
}

/** 单条写回历史记录的完整 meta + diff（变动对比明细）。 */
export async function fetchWriteBackHistoryDetail(
  setName: string,
  levelId: string,
  record: string
): Promise<WriteBackHistoryDetail> {
  const q = new URLSearchParams({ set: setName, level: levelId, record });
  return readApiJson<WriteBackHistoryDetail>(await fetch(`/api/writeback/history/detail?${q}`));
}

/** 单条写回历史记录的完整布局文档（恢复到画布用；side = before | after）。 */
export async function fetchWriteBackHistoryDoc(
  setName: string,
  levelId: string,
  record: string,
  side: "before" | "after"
): Promise<LayoutDocument> {
  const q = new URLSearchParams({ set: setName, level: levelId, record, side });
  return readApiJson<LayoutDocument>(await fetch(`/api/writeback/history/doc?${q}`));
}

export { STALE_BRIDGE_MSG };

// ---------- Custom Content Management ----------

export async function fetchCustomContentTemplates(kind = ""): Promise<CustomContentTemplate[]> {
  const q = new URLSearchParams();
  if (kind) q.set("kind", kind);
  const r = await fetch(`/api/custom-content/templates?${q}`);
  const data = await readApiJson<{ templates?: CustomContentTemplate[] }>(r);
  return data.templates ?? [];
}

export async function fetchCustomContentMeta(): Promise<CustomContentMeta> {
  const r = await fetch("/api/custom-content/meta");
  return readApiJson<CustomContentMeta>(r);
}

export async function fetchCustomContentList(setName: string, kind = ""): Promise<CustomContentItem[]> {
  const q = new URLSearchParams({ setName });
  if (kind) q.set("kind", kind);
  const r = await fetch(`/api/custom-content/list?${q}`);
  const data = await readApiJson<{ items?: CustomContentItem[] }>(r);
  return data.items ?? [];
}

export async function fetchCustomContentCatalog(setName: string): Promise<CustomContentCatalogItem[]> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-content/catalog?${q}`);
  const data = await readApiJson<{ items?: CustomContentCatalogItem[] }>(r);
  return data.items ?? [];
}

export async function createCustomContent(body: CustomContentEdit): Promise<void> {
  await readRecipeMutation<{ ok?: boolean; error?: string }>(fetch("/api/custom-content/create", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }));
}

export async function updateCustomContent(body: CustomContentEdit): Promise<void> {
  await readRecipeMutation<{ ok?: boolean; error?: string }>(fetch("/api/custom-content/update", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }));
}

export async function fetchCustomContentOptions(setName: string): Promise<CustomContentOptions> {
  const q = new URLSearchParams({ setName });
  const r = await fetch(`/api/custom-content/options?${q}`);
  return readApiJson<CustomContentOptions>(r);
}

export async function fetchCustomContentHierarchy(assetPath: string): Promise<CustomContentHierarchy> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/custom-content/hierarchy?${q}`);
  return readApiJson<CustomContentHierarchy>(r);
}

export async function fetchCustomContentModelSource(assetPath: string): Promise<CustomContentModelSource> {
  const q = new URLSearchParams({ assetPath });
  const r = await fetch(`/api/custom-content/model-source?${q}`);
  return readApiJson<CustomContentModelSource>(r);
}

export function customContentModelFileUrl(assetPath: string, file: string): string {
  return `/api/custom-content/model-file?assetPath=${encodeURIComponent(assetPath)}&file=${encodeURIComponent(file)}`;
}

export async function deleteCustomContent(setName: string, kind: string, id: string): Promise<void> {
  await readRecipeMutation<{ ok?: boolean; error?: string }>(fetch("/api/custom-content/delete", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ setName, kind, id }),
  }));
}

export function customContentIconUrl(item: { assetPath: string; updatedAt?: string }, version?: string | number): string {
  const v = version ?? item.updatedAt;
  const suffix = v ? `&v=${encodeURIComponent(String(v))}` : "";
  return `/api/custom-content/icon?assetPath=${encodeURIComponent(item.assetPath)}${suffix}`;
}
