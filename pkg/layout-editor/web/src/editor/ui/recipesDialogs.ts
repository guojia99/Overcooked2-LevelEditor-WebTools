import { syncMachineButtons, CONDIMENT_BUTTON, DRINK_BUTTON } from "../machineButtons";
import { cancelBtnHtml, primaryBtnHtml, modalBtnHtml, chipBtnHtml } from "../../ui/views/button";
import { recipeUtensilUsage, type UtensilUsageRow } from "../../../../scripts/lib/recipe-utensils.mjs";
import { auditIngredients, type AuditRow } from "../../../../scripts/lib/ingredient-audit.mjs";
import { inRecipeScope, ingredientNameForRecipe as resolveRecipeIngredientName, recipeIconId, type RecipeScope } from "../../../../scripts/lib/recipe-scope.mjs";
import {
  S,
  CELL,
  EditorItem
} from "../state";
import {
  computeRequiredUtensils,
  STEP_UTENSILS,
  computeIntermediatesForUtensils,
  computeUtensilIngredientFill,
  recipeNeedsCreamSpray,
  recipeNeedsSodaMachine,
  recipeNeedsDrinkMachine,
  recipeNeedsCondimentMachine,
  recipeNeedsKettle,
  condimentMachineForIngredient,
  SODA_MACHINE_INGREDIENT_IDS,
  DRINK_MACHINE_INGREDIENT_IDS,
  CONDIMENT_MACHINE_INGREDIENT_IDS,
  recipeLacksIntermediate,
  missingIntermediateRecipes,
  functionalBaseId,
  leafIngredientIds,
  CREAM_SPRAY_IDS,
  CREAM_SPRAY_DEFAULT_ID,
  CREAM_INGREDIENT_IDS,
  isRecipeDlcBlocked,
  utensilIntermediateRecipes
} from "../recipeKnowledge";
import { comboById, addCombo } from "../combos";
import {
  prefabIdFromPath,
  escHtml
} from "../coords";
import {
  catalogItemById,
  ingredientEntryById,
  customRecipeIconUrl,
  ingredientGuidById
} from "../catalog";
import {
  openModal,
  closeModal,
  ingredientIconImg
} from "../../modals";
import { setStatus } from "../status";
import { showBusy, hideBusy } from "../../busy";
import {
  addFromCatalog,
  placementBase,
  itemWorldAABB
} from "../items";
import { itemLayerOfIt } from "../catalog";
import { utensilCapacityOrDefault } from "../stubControls";
import { applyUtensilIngredientFill, applyPastaPanModels } from "./utensilManager";
import { foodGroupLabel, visibleRecipes } from "../../ingredientLabels";
import {
  groupRecipesByType,
  recipeTypeLabel,
  RECIPE_TYPE_ORDER,
} from "../../recipeTypes";
import { tidyCatalogNameZh } from "../../displayLabels";
import {
  fetchHealthInfo,
  STALE_BRIDGE_MSG,
  fetchRecipeCatalog,
  fetchLevelRecipes,
  fetchOptionalPresets,
  computeBurgerOptionals,
  computePizzaOptionals,
  saveOptionalItems,
  saveMatchlists,
  fetchMatchlistSuggestion,
  saveLevelRecipes,
  fetchLevelOrderSequence,
  saveLevelOrderSequence
} from "../../api";
import {
  NODE_INGREDIENT_SOURCES,
  crateIngredientId,
  equivalentCrateIds,
  BUN_CORE_ID,
  groupSalads,
} from "../../recipeGroups";
import { cardIngredientName, rlCardHtml, rlCompactCardHtml, STEP_ICON_SRC } from "../../recipeCard";
import { itemInCurrentPart } from "../partLevel";
import {
  emptyRecipePickerFilters,
  COOK_STEP_LABEL_ZH,
  collectTypesFromRecipes,
  collectCookStepsFromRecipes,
  collectUtensilsFromRecipes,
  utensilFilterLabel,
  utensilIconSrc,
  collectLeafIngredientsFromRecipes,
  recipeMatchesFilters,
  countActivePickerFilters,
  type RecipePickerFilterState,
  type ScoreFilter,
} from "../../recipePickerFilters";
import type { RecipeEntry, LevelOptionalItem, LevelRecipes, LevelOrderSequence, OrderSequenceGroup, OptionalPresets, MatchlistSuggestion } from "../../types";

export type RecipeTab = "select" | "selected" | "autofill" | "optional" | "matchlist" | "orderseq";

export interface RecipesDialogOptions {
  openTab?: RecipeTab;
  /** 关卡集（缺省用当前场景关卡集）。 */
  setName?: string;
  /** Reuse the full picker for a native wave/phase draft without writing Campaign recipes. */
  menu?: {
    title: string;
    recipes: RecipeEntry[];
    recipeGuids: string[];
    onConfirm: (guids: string[]) => void;
  };
}

const TAB_META: Record<RecipeTab, { label: string; emoji: string; needScene: boolean }> = {
  select: { label: "选择菜谱", emoji: "🍽️", needScene: true },
  selected: { label: "已选菜谱", emoji: "✅", needScene: true },
  autofill: { label: "自动填充道具", emoji: "🧺", needScene: true },
  optional: { label: "Optional 参数", emoji: "🧩", needScene: true },
  matchlist: { label: "Matchlist", emoji: "📋", needScene: true },
  orderseq: { label: "订单顺序", emoji: "🧾", needScene: true },
};

// 打开前要等健康检查 + 菜谱目录 + 关卡菜谱三个请求，首次较慢；
// 用全局忙碌遮罩（与其他长耗时操作同一加载动画）过渡，遮罩持续到弹窗渲染完成。
export function openRecipesDialog(opts: RecipesDialogOptions = {}): Promise<void> {
  showBusy("加载菜谱数据…");
  return openRecipesDialogInner(opts).finally(() => hideBusy());
}

async function openRecipesDialogInner(opts: RecipesDialogOptions = {}) {
  const menu = opts.menu;
  if (!menu) {
    const health = await fetchHealthInfo();
    if (!health.recipeApi) {
      setStatus(STALE_BRIDGE_MSG, false);
      return;
    }
  }
  const hasScene = !!menu || !!S.scenePath;

  let activeTab: RecipeTab = menu ? "select" : opts.openTab ?? "select";

  // ---------- 选择/已选 数据 ----------
  let recipes: RecipeEntry[] = menu?.recipes ?? [];
  let level: LevelRecipes | null = null;
  if (hasScene && !menu) {
    try {
      [recipes, level] = await Promise.all([
        fetchRecipeCatalog(opts.setName ?? S.currentLevelSet),
        fetchLevelRecipes(S.scenePath, true),
      ]);
    } catch (e) {
      setStatus((e as Error).message, false);
      return;
    }
    if (!level?.levelInfoAssetPath) {
      setStatus("未找到该场景对应的 LevelInfoSO", false);
      return;
    }
  }

  const selected = new Set<string>(menu?.recipeGuids ?? level?.recipeGuids ?? []);
  // ---------- Optional / Matchlist 手动管理状态 ----------
  // optionalRecipeMatchListItems / includeRecipeMatchLists 不再随「保存菜谱」自动
  // 重建，由这两个 tab 单独配置、单独写回（覆盖式；取消勾选/删除只影响对应数组）。
  let optionalItems: LevelOptionalItem[] = (level?.optionalItems ?? []).map((i) => ({ ...i }));
  let optionalDirty = false;
  const matchlistKeys = new Set<string>((level?.matchlists ?? []).map((m) => m.key));
  let matchlistDirty = false;
  // 服务端按资产引用推断的 DLC 匹配表（懒加载）：比前端 catalog group 启发式权威，
  // 能抓到自定义菜谱深层嵌套的官方 DLC 节点（如 Burger大全早餐堡里的 dlc05
  // Breakfast_Bacon_Egg）。保存菜谱时后端会自动补入 missing，这里只做展示与手动补全。
  let mlSuggestion: MatchlistSuggestion | null = null;
  let mlSuggestionRequest: Promise<void> | null = null;
  let mlSuggestionFailed = false;
  // Optional 与已选页共享元数据；首次使用时加载，不阻塞弹窗打开。
  let presets: OptionalPresets | null = null;
  let presetsRequest: Promise<void> | null = null;
  let presetsLoaded = false;
  // ---------- 订单顺序状态（order_seq~/order_seq.json，懒加载） ----------
  let orderSeq: LevelOrderSequence | null = null;
  let orderSeqRequest: Promise<void> | null = null;
  let orderSeqLoaded = false;
  let orderSeqFailed = false;
  let orderSeqDirty = false;
  let dialogContent: HTMLElement | null = null;

  const refreshLoadedTab = (...tabs: RecipeTab[]) => {
    // 旧弹窗的请求不得重绘后来打开、恰好使用相同 id 的弹窗。
    if (dialogContent && document.getElementById("rw-content") === dialogContent && tabs.includes(activeTab)) render();
  };

  const loadOptionalPresets = (): Promise<void> => {
    if (menu || !hasScene) return Promise.resolve();
    return presetsRequest ??= fetchOptionalPresets()
      .then((p) => {
        presets = p;
        // 只补全当前草稿的元数据，不恢复已删除条目或清除 dirty 状态。
        optionalItems = enrichOptionalItems(optionalItems);
      })
      .catch(() => {
        // 旧桥降级：保留用户草稿，已保存条目仍可查看/删除/写回。
      })
      .finally(() => {
        presetsLoaded = true;
        refreshLoadedTab("optional", "selected");
      });
  };

  const loadTabData = () => {
    if (menu || !hasScene) return;
    if (activeTab === "optional" || activeTab === "selected") void loadOptionalPresets();
    if (activeTab === "matchlist" && level?.levelInfoAssetPath && !mlSuggestionRequest) {
      mlSuggestionRequest = fetchMatchlistSuggestion(level.levelInfoAssetPath)
        .then((s) => { mlSuggestion = s; })
        .catch(() => { mlSuggestionFailed = true; })
        .finally(() => refreshLoadedTab("matchlist"));
    }
    if (activeTab === "orderseq" && level?.levelInfoAssetPath && !orderSeqRequest) {
      orderSeqRequest = fetchLevelOrderSequence(level.levelInfoAssetPath)
        .then((s) => {
          if (!orderSeqDirty) orderSeq = s;
        })
        .catch(() => { orderSeqFailed = true; })
        .finally(() => {
          orderSeqLoaded = true;
          refreshLoadedTab("orderseq");
        });
    }
  };
  // 默认屏蔽重复 DLC 换皮（同一道菜的多个 DLC 皮肤只保留首选一版，已选的不隐藏）。
  let scope: RecipeScope = "unified";
  let blockDupDlc = true;
  let pickerFilters: RecipePickerFilterState = emptyRecipePickerFilters();
  let filtersExpanded = true;
  let compactCardMode = false;
  let ingPopoverOpen = false;
  let orderable: RecipeEntry[] = [];
  let byGuid = new Map<string, RecipeEntry>();
  /** id → 菜谱/中间产物条目：套餐等组成项里查不到食材表的（FriedMeat 等
   *  中间产物）用它回退取中文名与成品贴图（icons/recipes）。 */
  let byRecipeId = new Map<string, RecipeEntry>();
  let levelSetRecipes: RecipeEntry[] = [];
  let officialBurgerRecipes: RecipeEntry[] = [];
  let coreRecipes: RecipeEntry[] = [];
  if (!menu) S.intermediatesCache = utensilIntermediateRecipes(recipes);

  /** 官方原生汉堡：type==burger 且非 commonW2（group!="burger"）、非本关（group!="levelset"）。
   *  单独成一个顶层分类，与 commonW2「🍔 Burger大全」区分。 */
  const isOfficialBurger = (r: RecipeEntry): boolean =>
    r.type === "burger" && r.group !== "burger" && r.group !== "levelset";

  /** 从 recipes 重建派生集合（加载或安装/移除后刷新）。 */
  const recomputeGroups = () => {
    byGuid = new Map(recipes.map((r) => [r.guid, r]));
    byRecipeId = new Map(recipes.map((r) => [r.id, r]));
    // 自定义菜谱（含 Composite/Mixed，score 可能为 0 被标 intermediate）一律可作为订单菜谱；
    // 只有非自定义的中间产物（如 score<=0 的匹配规则）排除在可点单之外。
    // 例外（不进选择菜谱清单）：
    //  - 组装定义（optionalKind=burger/pizza：OptionalBurger/*Assembly/_filler/本关
    //    BurgerOptional）——归 Optional tab 单独管理，不是可点单菜谱；
    //  - commonW2 Burger大全的组装配件（炸虾饼/煎肉排等 score=0 中间产物）——是成品
    //    汉堡的组成件；关卡集本地的 0 分自定义菜谱不受影响，保持可勾选。
    const candidates = recipes.filter(
      (r) =>
        (!r.intermediate || r.isCustom) &&
        r.optionalKind !== "burger" &&
        r.optionalKind !== "pizza" &&
        r.optionalKind !== "sandwich" &&
        !(r.intermediate && /\/commonW[26]\//.test(r.assetPath ?? "")),
    );
    if (!menu) S.intermediatesCache = utensilIntermediateRecipes(recipes);
    levelSetRecipes = candidates.filter((r) => r.group === "levelset");
    // 先按来源取候选，避免同名的关卡私有副本遮掉公共菜谱。
    orderable = visibleRecipes(candidates.filter((r) => inRecipeScope(r, scope)));
    const vis = orderable;
    // 官方原生汉堡（非 commonW2）单独成组；其余非本关归 core。
    const nonLevelset = vis.filter((r) => r.group !== "levelset");
    officialBurgerRecipes = nonLevelset.filter(isOfficialBurger);
    coreRecipes = nonLevelset.filter((r) => !isOfficialBurger(r));
  };
  // 勾选判定按「菜谱 id」而非 guid：同 id 的 Import/拷贝视为同一菜谱；保存仍用 guid 集合。
  const selectedIds = new Set<string>();
  /** 由 level 已保存的 guid/id 重建勾选 id 集合（含后端 recipeIds 兜底）。 */
  const syncSelectedIdsFromLevel = () => {
    selectedIds.clear();
    for (const r of recipes) if (selected.has(r.guid)) selectedIds.add(r.id);
    // 兜底：后端返回的菜谱 id 直接加入（已装副本不在当前目录时也能保持勾选）
    for (const id of level?.recipeIds ?? []) if (id) selectedIds.add(id);
  };
  syncSelectedIdsFromLevel();
  // 去重过滤依赖 selectedIds（已选变体保留可见），必须在 syncSelectedIdsFromLevel 之后
  recomputeGroups();

  const normalizeGuid = (g: string) => g.replace(/-/g, "").toLowerCase();

  type OptCand = { guid: string; id: string; nameZh: string; group: string; kind: string };

  const currentSetName = opts.setName ?? S.currentLevelSet;

  /** commonW1/W2/W3 共享库菜谱（assetPath 含 commonW 目录）：不是「本关」自定义菜谱。 */
  const isSharedCompendiumRecipe = (r: RecipeEntry): boolean => {
    const p = (r.assetPath ?? "").replace(/\\/g, "/");
    return /\/commonW\d*\//i.test(p);
  };

  /** 当前关卡集 custom_recipes/ 下的本地自定义菜谱（排除 commonW 共享库）。 */
  const isCurrentSetCustomRecipe = (r: RecipeEntry): boolean => {
    if (!r.isCustom || isSharedCompendiumRecipe(r)) return false;
    const p = (r.assetPath ?? "").replace(/\\/g, "/");
    if (currentSetName) return p.includes(`/LevelSets/${currentSetName}/custom_recipes/`);
    return r.group === "levelset";
  };

  /** 候选 = presets + DLC 原始菜谱 + 组装定义（burger/pizza optional）+ 本关成品菜。 */
  const optionalCandidates = (): OptCand[] => {
    const list: OptCand[] = [];
    const seen = new Set<string>();
    const push = (c: OptCand) => {
      if (!c.guid || seen.has(c.guid)) return;
      seen.add(c.guid);
      list.push(c);
    };
    for (const p of presets?.items ?? []) {
      push({ guid: p.guid, id: p.id, nameZh: p.nameZh ?? "", group: p.group ?? "", kind: p.kind ?? "node" });
    }
    // 本关自定义成品菜：仅当前关卡集 custom_recipes/（不含 commonW 共享库）。
    for (const r of levelSetRecipes) {
      if ((r.score ?? 0) <= 0 || !isCurrentSetCustomRecipe(r)) continue;
      push({ guid: r.guid, id: r.id, nameZh: r.nameZh ?? "", group: "levelset", kind: "custom-recipe" });
    }
    for (const r of recipes) {
      if (!r.guid || seen.has(r.guid)) continue;
      if (isCurrentSetCustomRecipe(r) && (r.score ?? 0) > 0) {
        push({
          guid: r.guid,
          id: r.id,
          nameZh: r.nameZh ?? "",
          group: "levelset",
          kind: "custom-recipe",
        });
        continue;
      }
      if (r.group && r.group.startsWith("dlc")) {
        push({ guid: r.guid, id: r.id, nameZh: r.nameZh ?? "", group: r.group, kind: "recipe" });
        continue;
      }
      if (r.optionalKind === "burger" || r.optionalKind === "pizza" || r.optionalKind === "sandwich") {
        push({
          guid: r.guid,
          id: r.id,
          nameZh: r.nameZh ?? "",
          group: r.group ?? "",
          kind: r.optionalKind === "pizza" ? "pizza-optional" : r.optionalKind === "sandwich" ? "sandwich-optional" : "burger-optional",
        });
      }
    }
    return list;
  };

  const resolveOptionalMeta = (guid: string, hints?: Partial<LevelOptionalItem>): LevelOptionalItem => {
    const ng = normalizeGuid(guid);
    const cand = optionalCandidates().find((c) => normalizeGuid(c.guid) === ng);
    if (cand) {
      return { guid, id: cand.id, group: cand.group, kind: cand.kind };
    }
    const r = byGuid.get(guid) ?? [...byGuid.values()].find((x) => normalizeGuid(x.guid) === ng);
    if (r) {
      let kind = hints?.kind;
      if (!kind) {
        if (r.optionalKind === "burger") kind = "burger-optional";
        else if (r.optionalKind === "pizza") kind = "pizza-optional";
        else if (r.optionalKind === "sandwich") kind = "sandwich-optional";
        else if (r.isCustom) kind = "custom-recipe";
        else kind = "node";
      }
      return { guid, id: r.id, group: r.group ?? hints?.group, kind };
    }
    if (hints?.id && hints.id !== guid) {
      let kind = hints.kind;
      return { guid, id: hints.id, group: hints.group, kind: kind ?? "node" };
    }
    return { guid, id: guid, group: hints?.group, kind: hints?.kind ?? "node" };
  };

  const enrichOptionalItems = (items: LevelOptionalItem[]): LevelOptionalItem[] =>
    items.map((it) => resolveOptionalMeta(it.guid, it));

  optionalItems = enrichOptionalItems(optionalItems);

  const toggleSelect = (guid: string, checked: boolean) => {
    if (checked) {
      selected.add(guid);
      const r = byGuid.get(guid);
      if (r) selectedIds.add(r.id);
    } else {
      selected.delete(guid);
      const r = byGuid.get(guid);
      if (r) {
        for (const g of selected) if (byGuid.get(g)?.id === r.id) selected.delete(g);
        selectedIds.delete(r.id);
      }
    }
  };

  /** 保留勾选的实际 GUID。仅有历史 id 且目录仍能解析时才回退。 */
  function guidsForSave(): string[] {
    if (menu) {
      // Keep native menu ordering, repeated entries and unlisted saved GUIDs.
      const out = menu.recipeGuids.filter(guid => selected.has(guid));
      const includedIds = new Set(out.map(guid => byGuid.get(guid)?.id ?? guid));
      for (const guid of selected) {
        const id = byGuid.get(guid)?.id ?? guid;
        if (!includedIds.has(id)) { out.push(guid); includedIds.add(id); }
      }
      return out;
    }
    const out = [...selected];
    const savedIds = new Set(out.map(g => byGuid.get(g)?.id));
    for (const id of selectedIds) {
      if (savedIds.has(id)) continue;
      const r = recipes.find(x => x.id === id);
      if (r) out.push(r.guid);
    }
    return out;
  }

  const catMeta: Record<string, { label: string; emoji: string; color: string }> = {
    levelset: { label: "自定义菜谱", emoji: "🍽️", color: "#3b82f6" },
    officialBurger: { label: "官方汉堡", emoji: "🍔", color: "#b45309" },
    core: { label: "Common", emoji: "📦", color: "#2d6a4f" },
  };


  const ingNameOf = (id: string, fallback?: string, recipe?: RecipeEntry): string =>
    resolveRecipeIngredientName(
      id,
      recipe ?? {},
      scope,
      ingredientEntryById(id)?.nameZh ?? fallback,
    );

  const cardOpts = (r: RecipeEntry) => ({
    allRecipes: recipes,
    ingredientName: (id: string) => cardIngredientName(id, r, ingredientEntryById(id)?.nameZh),
    iconSrc: (x: RecipeEntry) =>
      customRecipeIconUrl(x) ??
      (x.id && x.icon !== false
        ? `/icons/recipes/${encodeURIComponent(x.id)}.png`
        : "/icons/_placeholder.png"),
    extraBadge: r.group === "levelset" ? "本关" : undefined,
    warnBadge: recipeLacksIntermediate(r) ? "⚠ 无中间产物" : undefined,
  });

  function recipeCard(r: RecipeEntry): string {
    const checked = selectedIds.has(r.id) ? "checked" : "";
    const searchable = `${r.nameZh} ${r.nameEn ?? ""} ${r.id}`.toLowerCase();
    const opts = cardOpts(r);
    const cardHtml = compactCardMode ? rlCompactCardHtml(r, opts) : rlCardHtml(r, opts);
    return `<label class="rw-recipe-pick" data-name="${escHtml(searchable)}">
      <input type="checkbox" value="${r.guid}" data-recipe-id="${escHtml(r.id)}" ${checked}>
      ${cardHtml}
    </label>`;
  }

  function filterToolbarHtml(): string {
    if (activeTab !== "select") return "";
    const activeFilterCount = countActivePickerFilters(pickerFilters);
    const types = collectTypesFromRecipes(orderable, RECIPE_TYPE_ORDER);
    const steps = collectCookStepsFromRecipes(orderable, recipes);
    const utensils = collectUtensilsFromRecipes(orderable, recipes);
    const typeChips = types
      .map(({ type, count, iconRecipeId }) => {
        const active = pickerFilters.types.has(type);
        const icon = iconRecipeId
          ? `/icons/recipes/${encodeURIComponent(recipeIconId(iconRecipeId))}.png`
          : "";
        return `<button type="button" class="rw-filter-chip${active ? " active" : ""}" data-type="${escHtml(type)}" title="${escHtml(recipeTypeLabel(type))}">
          ${icon ? `<span class="rw-filter-chip-icon"><img src="${icon}" alt="" onerror="this.parentElement.classList.add('rw-filter-icon-missing')"></span>` : ""}
          <span class="rw-filter-chip-text">${escHtml(recipeTypeLabel(type))}</span>
          <span class="rw-filter-chip-count">${count}</span>
        </button>`;
      })
      .join("");
    const stepChips = steps
      .map((s) => {
        const active = pickerFilters.cookSteps.has(s);
        const icon = STEP_ICON_SRC[s] ?? "";
        return `<button type="button" class="rw-filter-chip${active ? " active" : ""}" data-step="${escHtml(s)}" title="${escHtml(COOK_STEP_LABEL_ZH[s] ?? s)}">
          ${icon ? `<span class="rw-filter-chip-icon"><img src="${icon}" alt="" onerror="this.parentElement.classList.add('rw-filter-icon-missing')"></span>` : ""}
          <span class="rw-filter-chip-text">${escHtml(COOK_STEP_LABEL_ZH[s] ?? s)}</span>
        </button>`;
      })
      .join("");
    const utensilChips = utensils
      .map((u) => {
        const cat = catalogItemById(u);
        const label = utensilFilterLabel(u, cat);
        const active = pickerFilters.utensils.has(u);
        const icon = utensilIconSrc(u);
        return `<button type="button" class="rw-filter-chip${active ? " active" : ""}" data-utensil="${escHtml(u)}" title="${escHtml(label)}">
          <span class="rw-filter-chip-icon"><img src="${icon}" alt="" onerror="this.parentElement.classList.add('rw-filter-icon-missing')"></span>
          <span class="rw-filter-chip-text">${escHtml(label)}</span>
        </button>`;
      })
      .join("");
    const selectedIngChips = [...pickerFilters.ingredients]
      .map(
        (id) =>
          `<span class="rw-ing-chip"><img src="/icons/ingredients/${encodeURIComponent(id)}.png" alt="" onerror="this.style.display='none'"><span>${escHtml(ingNameOf(id))}</span><button type="button" class="rw-ing-chip-rm" data-rm-ing="${escHtml(id)}" title="移除">×</button></span>`
      )
      .join("");
    const scoreVal =
      pickerFilters.score === "all" ? "all" : String(pickerFilters.score);
    const scoreOptions = [
      ["all", "全部分数"],
      ["20", "20 分"],
      ["40", "40 分"],
      ["60", "60 分"],
      ["80", "80 分"],
      ["100", "100 分"],
      ["120", "120 分"],
      ["other", "其他"],
    ]
      .map(
        ([v, label]) =>
          `<option value="${v}"${scoreVal === v ? " selected" : ""}>${label}</option>`
      )
      .join("");
    const leafIds = collectLeafIngredientsFromRecipes(orderable, leafIngredientIds).sort(
      (a, b) => ingNameOf(a).localeCompare(ingNameOf(b), "zh")
    );
    const popoverItems = leafIds
      .map((id) => {
        const on = pickerFilters.ingredients.has(id);
        return `<label class="rw-ing-pick-item"><input type="checkbox" data-ing-id="${escHtml(id)}" ${on ? "checked" : ""}><span class="rw-ing-pick-icon"><img src="/icons/ingredients/${encodeURIComponent(id)}.png" alt="" onerror="this.parentElement.classList.add('is-missing')"></span><span class="rw-ing-pick-name">${escHtml(ingNameOf(id))}</span></label>`;
      })
      .join("");
    const clearAllBtn =
      activeFilterCount > 0
        ? `<button type="button" class="rw-filter-reset" id="rw-clear-all-filters">清空全部</button>`
        : "";
    return `<div class="rw-toolbar-row">
        <button type="button" class="rw-filter-toggle${filtersExpanded ? " expanded" : ""}" id="rw-toggle-filters">
          <span class="rw-filter-toggle-icon" aria-hidden="true">${filtersExpanded ? "▼" : "▶"}</span>
          <span>筛选</span>
          ${activeFilterCount > 0 ? `<span class="rw-filter-badge">${activeFilterCount}</span>` : ""}
        </button>
        <label class="rw-tool-check"><input type="checkbox" id="rw-compact"${compactCardMode ? " checked" : ""}> 简易卡片</label>
        ${clearAllBtn}
      </div>
      ${filtersExpanded ? `<div class="rw-filters" id="rw-filters">
        <div class="rw-filter-section">
          <div class="rw-filter-section-head">
            <span class="rw-filter-label">菜谱分类</span>
            <button type="button" class="rw-filter-reset" data-clear-types>重置</button>
          </div>
          <div class="rw-filter-chips rw-filter-chips-types">
            ${typeChips || '<span class="muted small">—</span>'}
          </div>
        </div>
        <div class="rw-filter-section">
          <div class="rw-filter-section-head">
            <span class="rw-filter-label">烹饪方式</span>
            <button type="button" class="rw-filter-reset" data-clear-steps>重置</button>
          </div>
          <div class="rw-filter-chips">
            ${stepChips || '<span class="muted small">—</span>'}
          </div>
        </div>
        <div class="rw-filter-section">
          <div class="rw-filter-section-head">
            <span class="rw-filter-label">锅具</span>
            <button type="button" class="rw-filter-reset" data-clear-utensils>重置</button>
          </div>
          <div class="rw-filter-chips rw-filter-chips-wrap">
            ${utensilChips || '<span class="muted small">—</span>'}
          </div>
        </div>
        <div class="rw-filter-section rw-filter-row-inline">
          <span class="rw-filter-label">分数</span>
          <select id="rw-score" class="rl-select rw-score-select">${scoreOptions}</select>
          <button type="button" class="rw-filter-add-ing" id="rw-pick-ing">+ 食材</button>
          <div class="rw-ing-chips">${selectedIngChips}</div>
        </div>
        <div class="rw-ing-popover${ingPopoverOpen ? "" : " hidden"}" id="rw-ing-popover">
          <div class="rw-ing-popover-head">
            <span class="rw-ing-popover-title">选择原材料</span>
            <span class="rw-ing-popover-note">须同时包含</span>
          </div>
          <input type="search" id="rw-ing-search" class="ing-search" placeholder="搜索食材…" autocomplete="off">
          <div class="rw-ing-popover-list" id="rw-ing-popover-list">${popoverItems || '<span class="modal-hint">没有可筛选的原材料</span>'}</div>
        </div>
      </div>` : ""}`;
  }

  function typeGroupHtml(cat: string, type: string, items: RecipeEntry[]): string {
    const cards = type === "salad"
      ? groupSalads(items, activeTab === "select" && scope === "unified").map(([label, list]) =>
        `<div class="rl-subsection" style="width:100%;grid-column:1/-1;min-width:0"><h3 class="rl-subsection-title">${escHtml(label)}<span class="rl-section-count">${list.length}</span></h3><div class="rl-grid">${list.map(recipeCard).join("")}</div></div>`
      ).join("")
      : items.map(recipeCard).join("");
    const ids = [...new Set(items.map((r) => r.id))];
    const selCount = ids.filter((id) => selectedIds.has(id)).length;
    const allSelected = ids.length > 0 && selCount === ids.length;
    const selectAllBtn = activeTab === "select"
      ? `<button type="button" class="rw-group-select-all${allSelected ? " active" : ""}" title="${allSelected ? "取消勾选本组全部可见菜谱" : "勾选本组全部可见菜谱"}">${allSelected ? "取消全选" : "全选"}</button>`
      : "";
    return `<div class="rw-group" data-cat="${escHtml(cat)}" data-type="${escHtml(type)}">
      <div class="rw-group-header"><span class="rw-group-name">${escHtml(recipeTypeLabel(type))}</span><span class="rw-group-count"><span class="rw-group-sel">${selCount}</span>/<span class="rw-group-total">${ids.length}</span></span>${selectAllBtn}</div>
      <div class="rl-grid">${cards}</div>
    </div>`;
  }

  function catHtml(cat: "levelset" | "officialBurger" | "core", items: RecipeEntry[]): string {
    const meta = catMeta[cat];
    // 用传入的 items（已选/已搜索过滤后的子集）分组，而不是预计算的全量 catGroups
    const groups = groupRecipesByType(items).map(([type, arr]) => typeGroupHtml(cat, type, arr)).join("");
    if (!groups) return "";
    const ids = [...new Set(items.map((r) => r.id))];
    const selCount = ids.filter((id) => selectedIds.has(id)).length;
    const allSelected = ids.length > 0 && selCount === ids.length;
    const selectAllBtn = activeTab === "select"
      ? `<button type="button" class="rw-cat-select-all${allSelected ? " active" : ""}" title="${allSelected ? "取消勾选本分类下全部可见菜谱" : "勾选本分类下全部可见菜谱"}">${allSelected ? "取消本类" : "全选本类"}</button>`
      : "";
    return `<div class="rw-cat" data-cat="${cat}">
      <div class="rw-cat-header" style="border-color:${meta.color}">
        <span class="rw-cat-title">${meta.emoji} ${meta.label}</span><span class="rw-cat-actions" style="--rw-cat-accent:${meta.color}"><span class="rw-cat-count">${ids.length}</span>${selectAllBtn}</span>
      </div>
      ${groups}
    </div>`;
  }

  function selectedViewHtml(): string {
    // 已选视图走全量 recipes（而非 orderable）：此前误选进 LevelInfo.recipes 的
    // 组装定义/commonW2 组装配件在这里仍透明可见，可手动取消勾选后保存清除。
    const sel = recipes.filter(r => selected.has(r.guid));
    if (sel.length === 0) return '<p class="modal-hint">未选择菜谱，勾选左侧菜谱后显示在这里。</p>';
    const byCat: Record<string, RecipeEntry[]> = { levelset: [], officialBurger: [], core: [] };
    for (const r of sel) {
      if (r.group === "levelset") byCat.levelset.push(r);
      else if (isOfficialBurger(r)) byCat.officialBurger.push(r);
      else byCat.core.push(r);
    }
    let html = "";
    for (const cat of ["levelset", "officialBurger", "core"] as const) {
      if (byCat[cat].length === 0) continue;
      html += catHtml(cat, byCat[cat]);
    }
    return html;
  }

  function listHtmlFor(q: string): string {
    const lower = q.toLowerCase();
    const vis = (items: RecipeEntry[]) =>
      items.filter((r) => {
        // 默认屏蔽重复 DLC 换皮（已勾选的不隐藏，便于查看/取消）
        if (scope === "all" && blockDupDlc && isRecipeDlcBlocked(r) && !selectedIds.has(r.id)) return false;
        if (
          activeTab === "select" &&
          !recipeMatchesFilters(r, pickerFilters, leafIngredientIds, recipes)
        )
          return false;
        if (lower) {
          const hay = `${r.nameZh} ${r.nameEn ?? ""} ${r.id} ${(r.ingredients ?? []).map(i => `${i} ${ingNameOf(i, undefined, r)}`).join(" ")}`.toLowerCase();
          if (!hay.includes(lower)) return false;
        }
        return true;
      });
    if (activeTab === "selected") return selectedViewHtml();
    const parts: string[] = [];
    if (activeTab === "select") {
      if ((scope === "all" || scope === "local") && vis(levelSetRecipes).length) parts.push(catHtml("levelset", vis(levelSetRecipes)));
      if (vis(officialBurgerRecipes).length) parts.push(catHtml("officialBurger", vis(officialBurgerRecipes)));
      if (vis(coreRecipes).length) parts.push(catHtml("core", vis(coreRecipes)));
    }
    return parts.join("") || '<p class="modal-hint">没有匹配的菜谱</p>';
  }

  const currentRecipes = (): RecipeEntry[] =>
    [...selected].map((g) => byGuid.get(g)).filter((r): r is RecipeEntry => !!r);

  // 统计只读勾选草稿，独立于候选列表的搜索、范围和折叠状态。
  let usageExpanded: boolean | undefined;
  let usageItem = "";
  const nativeMode = level?.gameMode === "Horde" || level?.gameMode === "Dynamic";
  let wholeLevel = nativeMode;
  const refreshUsage = () => {
    const panel = dialogContent?.querySelector<HTMLDetailsElement>("#rw-usage");
    if (!panel?.open) return;
    const body = panel.querySelector<HTMLElement>(".rw-usage-body")!;
    const report = recipeUtensilUsage({ recipes, level, selected: guidsForSave(), wholeLevel });
    const rows = [...report.tableware, ...report.cookware, ...report.stations];
    if (!rows.some(row => row.id === usageItem)) usageItem = "";
    const group = (name: string, items: UtensilUsageRow[]) => !items.length ? "" : `
      <div class="rw-usage-group"><span class="rw-filter-label">${name}</span><div class="rw-filter-chips">${items.map(row =>
        chipBtnHtml(row.name, false, { "data-usage": row.id },
          "rw-usage-chip", `<strong>${row.count} 道</strong>`)).join("")}</div></div>`;
    const scopePicker = nativeMode || level?.nativeRecipeGuids?.length ? `
      <select class="rw-collapse-all" aria-label="统计范围">
        <option value="selected"${wholeLevel ? "" : " selected"}>当前勾选</option>
        <option value="level"${wholeLevel ? " selected" : ""}>本关全部${nativeMode ? level?.gameMode === "Horde" ? "波次" : "阶段" : "（含原生订单）"}</option>
      </select>` : "当前勾选";
    body.innerHTML = `<div class="rw-usage-hint">${scopePicker}<b>共 ${report.total} 道</b>
        ${report.total ? "每道菜在同一用具下只计一次，点击用具查看菜名。" : wholeLevel ? "本关暂无可统计的菜谱。" : "勾选菜谱后即可查看每种用具对应的菜谱数。"}</div>
      ${group("餐具", report.tableware)}${group("锅具", report.cookware)}${group("烹饪设备", report.stations)}
      <div class="rw-usage-dishes" aria-live="polite"></div>
      ${report.warnings.map(w => `<div class="rw-warn">${escHtml(w)}</div>`).join("")}`;
    body.querySelector("select")?.addEventListener("change", e => {
      wholeLevel = (e.target as HTMLSelectElement).value === "level";
      refreshUsage();
    });
    const chips = body.querySelectorAll<HTMLButtonElement>("[data-usage]");
    const showDishes = () => {
      const row = rows.find(r => r.id === usageItem);
      const names = new Set<string>();
      const duplicates = new Set<string>();
      for (const { name } of row?.recipes ?? []) {
        if (names.has(name)) duplicates.add(name);
        names.add(name);
      }
      body.querySelector<HTMLElement>(".rw-usage-dishes")!.textContent = row
        ? `${row.name} · ${row.count} 道　${row.recipes.map(r => duplicates.has(r.name) ? `${r.name}（${r.id}）` : r.name).join("、")}` : "";
      for (const chip of chips) {
        const active = chip.dataset.usage === usageItem;
        chip.classList.toggle("active", active);
        chip.setAttribute("aria-pressed", String(active));
      }
    };
    for (const chip of chips) chip.addEventListener("click", () => {
      usageItem = chip.dataset.usage === usageItem ? "" : chip.dataset.usage!;
      showDishes();
    });
    showDishes();
  };

  const auditCurrentScene = () => {
    if (!level) return null;
    return auditIngredients({
      level, selected, recipes, ingredients: S.ingredientsCache,
      items: S.items.filter(itemInCurrentPart).map(it => ({
        ...it, prefabId: S.catalogByGuid.get(it.prefabGuid)?.id,
      })),
    });
  };
  const suppliedIngredientSources = (report: ReturnType<typeof auditCurrentScene>) => {
    const sources = new Map<string, string[]>();
    for (const row of report?.supplied ?? []) {
      for (const id of equivalentCrateIds(row.id)) {
        const canonicalId = ingredientEntryById(id)?.id ?? id;
        const current = sources.get(canonicalId) ?? [];
        for (const source of row.sources) if (!current.includes(source)) current.push(source);
        sources.set(canonicalId, current);
      }
    }
    return sources;
  };
  const existingPrefabIds = (): Set<string> => {
    const s = new Set<string>();
    for (const it of S.items) {
      if (!itemInCurrentPart(it)) continue;
      const id = prefabIdFromPath(it.prefabAssetPath);
      s.add(id);
      s.add(functionalBaseId(id));
    }
    return s;
  };

  const analysisInfo = () => {
    const recs = currentRecipes();
    const reqIngs = new Set<string>();
    const steps = new Set<string>();
    const platingSteps = new Set<string>();
    for (const r of recs) {
      // 组成项里的中间产物（煎肉排/炸洋葱圈等）展开为叶食材（MeatSO/dlc08_onion_ring）
      // 进食材箱清单——半成品本身无实体食材条目，不能建箱（此前报「目录中找不到
      // 对应食材资产」），改由锅具装填（computeUtensilIngredientFill）分配到对应锅具。
      // crateIngredientId 只把节点型食材转换为能由食材箱生成的实体食材。
      // 汉堡面包皮和披萨面团保留菜谱的原始 ingredient id。
      (r.ingredients ?? []).forEach((i) =>
        leafIngredientIds(i).forEach((leaf) => {
          const crateId = crateIngredientId(leaf);
          reqIngs.add(ingredientEntryById(crateId)?.id ?? crateId);
        })
      );
      if (r.cookingStep) steps.add(r.type === "sushi" && r.cookingStep === "Steamer" ? "Pot" : r.cookingStep);
      // 套餐等无主步骤的菜谱：加工步骤在 cookingGroups 里（FryingPan 煎肉 /
      // DeepFatFryer 炸薯条洋葱圈芝士条），据此要求煎锅/炸锅工作台。
      // 寿司只产生煮锅，不因分组里残留的 Steamer 去补蒸笼。
      for (const g of r.cookingGroups ?? []) {
        if (!g.step) continue;
        steps.add(r.type === "sushi" && g.step === "Steamer" ? "Pot" : g.step);
      }
      if (r.platingStep) platingSteps.add(r.platingStep);
    }
    // Reuse the audit's complete source resolution so contents in fixed/random boxes,
    // backpacks, food spawners, and built-in machines suppress duplicate crate filling.
    const supplySources = suppliedIngredientSources(auditCurrentScene());
    const haveDisp = new Set(supplySources.keys());
    const havePref = existingPrefabIds();
    // node 型匹配节点（如沙拉洋葱 dlc11onion_salad）由其整食材食材箱覆盖。
    // 防御性二次归一只兜节点型食材，面包皮和面团保持原始 id。
    const crateIngId = (i: string) => NODE_INGREDIENT_SOURCES[i] ?? i;
    // 汽水是 node 型，由汽水机产出（需求体现在「锅具/道具」区），不进食材箱清单
    const fromSodaMachine = (i: string) => SODA_MACHINE_INGREDIENT_IDS.includes(i);
    // 套餐饮料由饮料机产出（机器 + 开关联动），不建普通食材箱
    const fromDrinkMachine = (i: string) => DRINK_MACHINE_INGREDIENT_IDS.includes(i);
    // 发泡奶油由奶油喷罐喷出（道具绑定），不建食材箱
    const fromCreamSpray = (i: string) => CREAM_INGREDIENT_IDS.includes(i);
    // 番茄酱/芥末酱由酱料机产出（node 型，机器区覆盖），不进食材箱清单
    const fromCondimentMachine = (i: string) => CONDIMENT_MACHINE_INGREDIENT_IDS.includes(i);
    // 热水由热水器（HotWaterSO 节点）产出，不建食材箱。
    const fromKettle = (i: string) => i === "HotWaterSO" || i === "Web_MilkTea_HotWater";
    const fromTool = (i: string) =>
      fromSodaMachine(i) || fromDrinkMachine(i) || fromCreamSpray(i) ||
      fromCondimentMachine(i) || fromKettle(i);
    const missingIngs = [...reqIngs].filter(
      (i) => {
        const canonicalId = ingredientEntryById(crateIngId(i))?.id ?? crateIngId(i);
        return !fromTool(i) && !haveDisp.has(i) && !haveDisp.has(canonicalId);
      }
    );
    // 奶油喷罐：需求只含默认 DLC3 款（不自动填充 dlc09 版）；
    // 场景里已有任一款（dlc03/dlc09）即视为满足，不误报缺失。
    const sprayGuids = CREAM_SPRAY_IDS.map((id) => catalogItemById(id)?.guid).filter((g): g is string => !!g);
    const hasAnySpray = S.items.some((it) => itemInCurrentPart(it) && !!it.prefabGuid && sprayGuids.includes(it.prefabGuid));
    // 无面粉的混合汉堡也要搅拌机；展示分组只显示了最后一道煎制工序。
    if (computeUtensilIngredientFill(recs, recipes).has("MixerBowl")) steps.add("MixingBowl");
    const reqUt0 = computeRequiredUtensils(
      new Set([...reqIngs].filter((i) => !fromTool(i))),
      steps,
      platingSteps,
      recs
    );
    // 目录校验闸门：需求 id 必须在目录中真实存在且有中文翻译——幽灵 id
    // （对应资产被删/未引入，如历史 common03 对齐上游时丢失的马克杯套装）
    // 不再出现在清单/不再尝试放置，聚合提示而非静默忽略。
    const ignoredUtIds = new Set<string>();
    const catalogValidUt = (list: string[]) =>
      list.filter((u) => {
        const cat = catalogItemById(u);
        if (cat && cat.nameZh) return true;
        ignoredUtIds.add(u);
        return false;
      });
    const reqUt = catalogValidUt(hasAnySpray ? reqUt0.filter((u) => u !== CREAM_SPRAY_DEFAULT_ID) : reqUt0);
    const missingUt = reqUt.filter((u) => !havePref.has(u));
    const missingIntermediateIds = missingIntermediateRecipes(recs).map((r) => r.id);
    return {
      reqIngs: new Set([...reqIngs].filter((i) => !fromTool(i))),
      steps,
      platingSteps,
      missingIngs,
      supplySources,
      reqUt,
      missingUt,
      missingIntermediateIds,
      ignoredUtIds: [...ignoredUtIds],
    };
  };

  // ---------- 自动填充道具（食材箱 + 锅具/道具） ----------

  /** 自动填充行空位放置：从游标起逐格右移，用落位后的真实 AABB 与场景现有
   *  物品（含本批已放）求交（只查核心物品层），被占则撤掉重试；成功后游标
   *  推进到已放物品右缘。此前按 idx*CELL 直线排开不检查占用——自动填充与
   *  场景已有道具重叠的根因。 */
  const placeAtFreeCell = (
    catId: string,
    cursor: { x: number },
    rowZ: number,
    recordHistory = true
  ): EditorItem | null => {
    const cat = catalogItemById(catId);
    if (!cat) return null;
    for (let step = 0; step < 96; step++) {
      const it = addFromCatalog(cat, cursor.x + step * CELL, rowZ, recordHistory);
      if (!it) return null;
      const box = itemWorldAABB(it);
      const EPS = 0.02;
      const clash = S.items.some((o) => {
        if (o === it || itemLayerOfIt(o) !== "items") return false;
        const b2 = itemWorldAABB(o);
        return (
          Math.min(box.maxX, b2.maxX) - Math.max(box.minX, b2.minX) > EPS &&
          Math.min(box.maxZ, b2.maxZ) - Math.max(box.minZ, b2.minZ) > EPS
        );
      });
      if (!clash) {
        cursor.x = Math.max(cursor.x + step * CELL, box.maxX + CELL);
        return it;
      }
      const i = S.items.indexOf(it);
      if (i >= 0) S.items.splice(i, 1);
    }
    setStatus(`画布空位不足，「${tidyCatalogNameZh(cat.nameZh, cat.id)}」未能放置（请先腾出一排空位）`, false);
    return null;
  };

  function fillMissingDispensers() {
    const cbs = document.querySelectorAll<HTMLInputElement>(".rw-ing-cb:checked");
    const selectedIngs = new Set<string>();
    for (const cb of cbs) selectedIngs.add(cb.value);
    if (selectedIngs.size === 0) return;
    const cat = catalogItemById("Dispenser");
    if (!cat) return;
    const base = placementBase();
    const cursor = { x: base.x };
    const unresolved: string[] = [];
    for (const ing of selectedIngs) {
      // 汽水（汽水机）、饮料（饮料机）、发泡奶油（喷罐）、番茄酱/芥末酱（酱料机）：
      // 都是机器/道具产出，不建食材箱
      if (
        SODA_MACHINE_INGREDIENT_IDS.includes(ing) ||
        DRINK_MACHINE_INGREDIENT_IDS.includes(ing) ||
        CREAM_INGREDIENT_IDS.includes(ing) ||
        CONDIMENT_MACHINE_INGREDIENT_IDS.includes(ing) ||
        ing === "HotWaterSO" || ing === "Web_MilkTea_HotWater"
      )
        continue;
      // node 型匹配节点 → 食材箱生成其整食材（如沙拉洋葱节点 → 整个沙拉洋葱）。
      // 其余食材使用上方需求清单中的原始 id。
      const crateId = NODE_INGREDIENT_SOURCES[ing] ?? ing;
      const guid = ingredientGuidById(crateId);
      if (!guid) {
        // 中间产物（煎肉排等）无实体食材条目、不建箱（叶食材展开后不应出现，防御）；
        // 仅对真正的未知食材报缺失
        if (!byRecipeId.has(ing)) unresolved.push(ing);
        continue;
      }
      const it = placeAtFreeCell("Dispenser", cursor, base.z);
      if (it) {
        it.dispenser = { spawnerItemPrefabGuid: guid };
      }
    }
    if (unresolved.length > 0) {
      setStatus(`食材箱未创建（目录中找不到对应食材资产）：${unresolved.join("、")}`, false);
    }
  }

  function fillMissingUtensils(selectedUt: Set<string>) {
    const recs = currentRecipes();

    // ---------- 放置规则 ----------
    // 1. 防重叠：placeAtFreeCell 从游标起逐格右移，用落位后的真实 AABB 与场景
    //    现有物品（含本批已放）求交，被占则撤掉试下一格——不再与已有道具叠位。
    // 2. 一个工作台只放一种锅具：按目录 stack 数据（stack.y+hostRule）判定堆叠对，
    //    第 i 个锅配第 i 个灶台、各占独立空位（此前同族锅全部叠在同一坐标）；
    //    落地件（Oven/Cooker 等 stack=None）独立放置，作为堆叠 base 被锅具消耗后
    //    （锅数 ≥1）不再重复落地一份。
    const catalogValid = (id: string) => {
      const cat = catalogItemById(id);
      return cat && cat.nameZh ? cat : null;
    };
    const isStackItem = (id: string) => catalogValid(id)?.stack?.y != null;
    const stackIds = [...selectedUt].filter((u) => isStackItem(u));
    const groundIds = [...selectedUt].filter((u) => !isStackItem(u));

    // 堆叠件 → 其 base（STEP_UTENSILS 首位；hostRule=counter_standard → Counter）。
    // 首个映射优先（不覆盖）：搅拌碗同时出现在 Mixer 与 OvenCakeTin（蛋糕模具=
    // 搅拌碗）两条目里，保留在搅拌台正上方——面糊先在搅拌台搅拌，再连碗进烤箱。
    const attachBase = new Map<string, string>();
    for (const ids of Object.values(STEP_UTENSILS)) {
      if (ids.length < 2) continue;
      const b = ids[0];
      for (let i = 1; i < ids.length; i++) {
        if (!attachBase.has(ids[i])) attachBase.set(ids[i], b);
      }
    }
    const counterStdRule = "counter_standard";
    for (const cat of S.catalogByGuid.values()) {
      if (cat.stack?.hostRule === counterStdRule && !attachBase.has(cat.id)) {
        attachBase.set(cat.id, "Counter");
      }
    }

    const base = placementBase();
    const fillRowZ = base.z - 2 * CELL;
    // placeAtFreeCell 为弹窗级共享 helper（见 fillMissingDispensers 上方），
    // 此处统一传锅具/道具行 z；堆叠件（锅）落在自己灶台正上方不参与查占。
    const cursor = { x: base.x };
    const placedItemIds: string[] = [];
    const baseConsumed = new Map<string, number>();
    for (const attId of stackIds) {
      const attCat = catalogValid(attId);
      if (!attCat) continue;
      const baseId = attachBase.get(attId);
      if (!baseId) {
        // 无 base 映射的堆叠件按落地件处理
        if (placeAtFreeCell(attId, cursor, fillRowZ)) placedItemIds.push(attId);
        continue;
      }
      const baseItem = placeAtFreeCell(baseId, cursor, fillRowZ);
      if (!baseItem) continue;
      placedItemIds.push(baseId);
      baseConsumed.set(baseId, (baseConsumed.get(baseId) ?? 0) + 1);
      // 锅具叠在自己灶台正上方（合法堆叠；不参与防重叠检查）
      const att = addFromCatalog(attCat, baseItem._wx ?? 0, baseItem._wz ?? 0);
      if (att && attCat.stack?.y != null) att.localPosition.y = attCat.stack.y;
      placedItemIds.push(attId);
    }
    for (const u of groundIds) {
      const consumed = baseConsumed.get(u) ?? 0;
      if (consumed > 0) {
        baseConsumed.set(u, consumed - 1);
        continue;
      }
      if (placeAtFreeCell(u, cursor, fillRowZ)) placedItemIds.push(u);
    }

    // 热水器 + 联动开关（奶茶：热水从热水器接出，HotWaterSO 不建食材箱）。
    // 无热水器 → 放置「热水器 + 开关」组合（自动联动）；已有热水器但缺开关
    // → 只补开关 + switchLink（与汽水机/饮料机同款）。
    {
      const kettleRecs = recs.filter(recipeNeedsKettle);
      if (kettleRecs.length > 0) {
        const kettleOf = () =>
          S.items.find((it) => prefabIdFromPath(it.prefabAssetPath ?? "") === "web_kettle_hotwater");
        let kettle = kettleOf();
        if (!kettle) {
          const def = comboById("kettle_switch");
          if (def) {
            addCombo(def, cursor.x, base.z - 3 * CELL);
            cursor.x += 4 * CELL;
            kettle = kettleOf();
          }
        }
        if (kettle) {
          const linked = S.switchLinks.some((l) => l.targetId === kettle.instanceId);
          if (!linked) {
            const swCat = catalogItemById("Switch");
            const sw = swCat
              ? addFromCatalog(swCat, (kettle._wx ?? 0) + 2 * CELL, kettle._wz ?? 0)
              : null;
            if (sw) {
              S.switchLinks.push({
                switchId: sw.instanceId,
                targetId: kettle.instanceId,
                trigger: "",
              });
            }
          }
        } else {
          setStatus("⚠️ 选中奶茶菜谱需要热水器（web_kettle_hotwater），但未能放置", false);
        }
      }
    }

    // 奶油喷罐：发泡奶油由喷罐喷出（不建食材箱）。缺失时自动放置一个并绑定奶油食材。
    const needCream = recs.some(recipeNeedsCreamSpray);
    const ingByGuid = new Map(S.ingredientsCache.map((i) => [i.id, i.guid]));
    const recipeById = new Map(recipes.map((r) => [r.id, r.guid]));
    if (needCream) {
      const creamGuids = CREAM_INGREDIENT_IDS.map((iid) => ingByGuid.get(iid)).filter((g): g is string => !!g);
      if (creamGuids.length === 0) {
        setStatus("⚠️ 选中菜谱需要奶油喷罐，但目录中找不到发泡奶油食材（whippedcream），喷罐未绑定", false);
      }
      let sprayFound = false;
      const bindSpray = (it: EditorItem) => {
        sprayFound = true;
        it.stubKind = "CookingUtensil";
        if (!it.cookingUtensil) it.cookingUtensil = {};
        it.cookingUtensil.capacity = utensilCapacityOrDefault(it);
        it.cookingUtensil.allowedIngredientGuids = [...creamGuids];
      };
      for (const sprayId of CREAM_SPRAY_IDS) {
        const sprayCat = catalogItemById(sprayId);
        if (!sprayCat) continue;
        for (const it of S.items) {
          if (it.prefabGuid === sprayCat.guid) bindSpray(it);
        }
      }
      if (!sprayFound) {
        const sprayCat = catalogItemById("utensil_ingredient_spray_01") ?? catalogItemById(CREAM_SPRAY_IDS[0]);
        const it = sprayCat ? placeAtFreeCell(sprayCat.id, cursor, fillRowZ, false) : null;
        if (it) {
          bindSpray(it);
        } else {
          setStatus("⚠️ 选中菜谱需要奶油喷罐，但未能自动放置（utensil_ingredient_spray_01）", false);
        }
      }
    }

    // 汽水机 + 联动开关（冰淇淋汽水：汽水为 node 型，只能由汽水机产出）。
    // 无机器 → 放置「汽水饮料机 + 开关」组合（自动联动）；机器可输出列表
    // 收窄为本关所需汽水；已有机器但缺开关联动 → 只补开关 + switchLink。
    {
      const sodaRecs = recs.filter(recipeNeedsSodaMachine);
      if (sodaRecs.length > 0) {
        const sodas = new Set<string>();
        for (const r of sodaRecs)
          for (const i of r.ingredients ?? [])
            if (SODA_MACHINE_INGREDIENT_IDS.includes(i)) sodas.add(i);
        const machineOf = () =>
          S.items.find((it) => itemInCurrentPart(it) && prefabIdFromPath(it.prefabAssetPath) === "dlc11_drink_dispenser");
        let machine = machineOf();
        if (!machine) {
          const def = comboById("drink_switch_icecream");
          if (def) {
            addCombo(def, cursor.x, base.z - 3 * CELL);
            cursor.x += 4 * CELL;
            machine = machineOf();
          }
        }
        if (machine) {
          const guids = [...new Set([...sodas].map(ingredientGuidById).filter((g): g is string => !!g))];
          if (guids.length > 0) {
            machine.stubKind = "Dispenser";
            machine.soArray = { pseudoPrefabGuids: guids };
            machine.dispenser = { spawnerItemPrefabGuid: guids[0] };
          }
          const linked = S.switchLinks.some((l) => l.targetId === machine.instanceId);
          if (!linked) {
            const swCat = catalogItemById(DRINK_BUTTON);
            const sw = swCat
              ? addFromCatalog(swCat, (machine._wx ?? 0) + 2 * CELL, machine._wz ?? 0)
              : null;
            if (sw) {
              S.switchLinks.push({
                switchId: sw.instanceId,
                targetId: machine.instanceId,
                trigger: "Next",
              });
            }
          }
        } else {
          setStatus("⚠️ 选中菜谱需要汽水机（dlc11_drink_dispenser），但未能放置", false);
        }
      }
    }

    // 饮料机 + 联动开关（套餐：饮料 drink01/02/03 由 DLC8 饮料机产出，不建普通食材箱）。
    // 逻辑同汽水机：无机器 → 放置「饮料机 + 开关」组合（自动联动）；可输出列表
    // 收窄为本关所需饮料；已有机器但缺开关联动 → 只补开关 + switchLink。
    {
      const drinkRecs = recs.filter(recipeNeedsDrinkMachine);
      if (drinkRecs.length > 0) {
        const drinks = new Set<string>();
        for (const r of drinkRecs)
          for (const i of r.ingredients ?? [])
            if (DRINK_MACHINE_INGREDIENT_IDS.includes(i)) drinks.add(i);
        const machineOf = () =>
          S.items.find((it) => itemInCurrentPart(it) && prefabIdFromPath(it.prefabAssetPath) === "dlc08_drink_machine");
        let machine = machineOf();
        if (!machine) {
          const def = comboById("drink_switch");
          if (def) {
            addCombo(def, cursor.x, base.z - 3 * CELL);
            cursor.x += 4 * CELL;
            machine = machineOf();
          }
        }
        if (machine) {
          const guids = [...new Set([...drinks].map(ingredientGuidById).filter((g): g is string => !!g))];
          if (guids.length > 0) {
            machine.stubKind = "Dispenser";
            machine.soArray = { pseudoPrefabGuids: guids };
            machine.dispenser = { spawnerItemPrefabGuid: guids[0] };
          }
          const linked = S.switchLinks.some((l) => l.targetId === machine.instanceId);
          if (!linked) {
            const swCat = catalogItemById(DRINK_BUTTON);
            const sw = swCat
              ? addFromCatalog(swCat, (machine._wx ?? 0) + 2 * CELL, machine._wz ?? 0)
              : null;
            if (sw) {
              S.switchLinks.push({
                switchId: sw.instanceId,
                targetId: machine.instanceId,
                trigger: "Next",
              });
            }
          }
        } else {
          setStatus("⚠️ 选中菜谱需要饮料机（dlc08_drink_machine），但未能放置", false);
        }
      }
    }

    // 酱料机 + 联动开关（热狗的番茄酱/芥末酱：node 型食材，只能由酱料机产出）。
    // 逻辑同饮料机：无机器 → 放置「酱料机 + 开关」组合（自动联动，dlc08）；可输出列表
    // 收窄为本关所需酱料；已有机器但缺开关联动 → 只补开关 + switchLink。
    // dlc11 换皮酱料（dlc11_ketchup/mustard）只认 dlc11 酱料机（无组合，手动摆放 + 接线）。
    {
      const condRecs = recs.filter(recipeNeedsCondimentMachine);
      if (condRecs.length > 0) {
        // 按机器家族分组收集所需酱料
        const needByMachine = new Map<string, Set<string>>();
        for (const r of condRecs)
          for (const i of r.ingredients ?? []) {
            const mid = condimentMachineForIngredient(i);
            if (!mid) continue;
            if (!needByMachine.has(mid)) needByMachine.set(mid, new Set<string>());
            needByMachine.get(mid)!.add(i);
          }
        for (const [machinePid, sauceIds] of needByMachine) {
          const machineOf = () =>
            S.items.find((it) => itemInCurrentPart(it) && prefabIdFromPath(it.prefabAssetPath) === machinePid);
          let machine: EditorItem | null | undefined = machineOf();
          if (!machine) {
            const def = machinePid === "dlc08_condiment_dispenser" ? comboById("condiment_switch") : undefined;
            if (def) {
              addCombo(def, cursor.x, base.z - 3 * CELL);
              cursor.x += 4 * CELL;
              machine = machineOf();
            } else {
              const mCat = catalogItemById(machinePid);
              machine = mCat ? placeAtFreeCell(machinePid, cursor, base.z - 3 * CELL, false) : null;
            }
          }
          if (machine) {
            const guids = [...new Set([...sauceIds].map(ingredientGuidById).filter((g): g is string => !!g))];
            if (guids.length > 0) {
              machine.stubKind = "Dispenser";
              machine.soArray = { pseudoPrefabGuids: guids };
              machine.dispenser = { spawnerItemPrefabGuid: guids[0] };
            }
            const linked = S.switchLinks.some((l) => l.targetId === machine.instanceId);
            if (!linked) {
              const swCat = catalogItemById(CONDIMENT_BUTTON);
              const sw = swCat
                ? addFromCatalog(swCat, (machine._wx ?? 0) + 2 * CELL, machine._wz ?? 0)
                : null;
              if (sw) {
                S.switchLinks.push({
                  switchId: sw.instanceId,
                  targetId: machine.instanceId,
                  trigger: "Next",
                });
              }
            }
          } else {
            setStatus(`⚠️ 选中菜谱需要酱料机（${machinePid}），但未能放置`, false);
          }
        }
      }
    }

    syncMachineButtons();

    // 锅具食材自动装填（数据驱动，镜像游戏 OrderDefinitionNode 组成）：
    // 汤类食材→汤锅、热狗肠→汤锅、洋葱→煎锅、搅拌类食材→搅拌杯、面糊食材→搅拌碗、
    // 面糊中间产物→炸篮等。按功能基础 id 匹配场景锅具（含 DLC 变体），覆盖写入 allowedIngredientSOs。
    // （与锅具管理页「按菜谱自动填充」共用 applyUtensilIngredientFill：
    //   含可移动火锅不挂 stub 的防护。）
    {
      const vesselFill = computeUtensilIngredientFill(recs, recipes);
      const ingGuid = new Map(S.ingredientsCache.map((i) => [i.id, i.guid]));
      applyUtensilIngredientFill(vesselFill, ingGuid, recipeById);
    }

    // 自动分配中间产物 + 搅拌杯装填（预设表补充官方菜谱家族；合并且去重，
    // 不覆盖上面的按需填充结果）
    if (S.autoIntermediates) {
      const intermediateMap = computeIntermediatesForUtensils(recs);
      for (const [placedId, intIds] of intermediateMap) {
        if (!intIds || intIds.length === 0) continue;
        const itCat = catalogItemById(placedId);
        if (!itCat) continue;
        const guidsToAdd = intIds
          .map((iid) => ingByGuid.get(iid) ?? recipeById.get(iid))
          .filter((g): g is string => !!g);
        if (guidsToAdd.length === 0) continue;
        for (const it of S.items) {
          if (!itemInCurrentPart(it) || it.prefabGuid !== itCat.guid) continue;
          it.stubKind = "CookingUtensil";
          if (!it.cookingUtensil) it.cookingUtensil = {};
          it.cookingUtensil.capacity = utensilCapacityOrDefault(it);
          const cur = it.cookingUtensil.allowedIngredientGuids ?? [];
          it.cookingUtensil.allowedIngredientGuids = [...new Set([...cur, ...guidsToAdd])];
        }
      }
    }

    // 海鲜、番茄意面的锅内模型按食材和熟制节点分别绑定。
    // 放在自动分配中间产物之后：追加型写入保持模型槽对齐不被打乱。
    {
      const pastaPans = applyPastaPanModels(recs, recipeById);
      if (pastaPans > 0)
        setStatus(`已为 ${pastaPans} 个煎锅补齐锅内模型（写回后生效）`, true);
    }
  }

  // ---------- 渲染 ----------
  const contentEl = () => document.getElementById("rw-content")!;
  const footerEl = () => document.getElementById("rw-footer")!;

  const tabsHtml = () => {
    const counts: Record<RecipeTab, number> = {
      select: orderable.length,
      selected: selectedIds.size,
      autofill: currentRecipes().length,
      optional: optionalItems.length,
      matchlist: matchlistKeys.size,
      orderseq: orderSeq?.groups.length ?? 0,
    };
    return (Object.keys(TAB_META) as RecipeTab[])
      .filter(k => !menu || k === "select" || k === "selected")
      .map((k) => {
        const m = TAB_META[k];
        const cnt = ` <span class="rw-tab-cnt">${counts[k]}${k === "optional" && optionalDirty ? "*" : ""}${k === "matchlist" && matchlistDirty ? "*" : ""}${k === "orderseq" && orderSeqDirty ? "*" : ""}</span>`;
        const title = m.needScene && !hasScene ? "需要先选择场景" : "";
        return `<button type="button" class="rw-tab${activeTab === k ? " active" : ""}" data-tab="${k}" title="${title}">${m.emoji} ${m.label}${cnt}</button>`;
      })
      .join("");
  };

  const render = (opts: { preserveScroll?: boolean } = {}) => {
    loadTabData();
    // 订单顺序内的增删/切组/改模式只重绘局部内容，保留滚动位置与搜索焦点，
    // 避免每次点选都跳回弹窗顶部。
    const panelBody = document.querySelector<HTMLElement>(".modal-panel.rw-recipes .modal-body");
    const prevScrollTop = panelBody?.scrollTop ?? 0;
    const prevAddScrollTop = document.getElementById("rw-os-add-grid")?.scrollTop ?? 0;
    const activeEl = document.activeElement;
    const focusEl =
      opts.preserveScroll &&
      activeEl &&
      (activeEl instanceof HTMLInputElement ||
        activeEl instanceof HTMLTextAreaElement ||
        activeEl instanceof HTMLSelectElement) &&
      activeEl.id.startsWith("rw-os-")
        ? activeEl
        : null;
    let focusSel: [number, number] | null = null;
    if (
      (focusEl instanceof HTMLInputElement || focusEl instanceof HTMLTextAreaElement) &&
      focusEl.selectionStart != null &&
      focusEl.selectionEnd != null
    ) {
      focusSel = [focusEl.selectionStart, focusEl.selectionEnd];
    }

    const tabsEl = document.getElementById("rw-tabs");
    if (tabsEl) tabsEl.innerHTML = tabsHtml();
    wireTabs();
    const el = contentEl();
    if (activeTab === "select" || activeTab === "selected") {
      if (!hasScene) { el.innerHTML = '<p class="modal-hint">请先在关卡编辑器中选择场景，再使用「选择菜谱」/「已选菜谱」。</p>'; renderFooter(); return; }
      const q = (document.getElementById("rw-search") as HTMLInputElement)?.value.trim().toLowerCase() ?? "";
      el.innerHTML = `<div class="rw-toolbar">
          ${activeTab === "select" ? `<select class="rw-collapse-all" id="rw-scope" aria-label="菜谱范围">
            ${Object.entries({unified: "统一菜谱", native: "原生菜谱", all: "全部菜谱", local: "本关自定义"})
              .map(([key, title]) => `<option value="${key}"${scope === key ? " selected" : ""}>${title}</option>`).join("")}
          </select>` : ""}
          <input type="search" id="rw-search" class="rw-search" value="${escHtml(q)}" placeholder="搜索菜谱 / 食材…" autocomplete="off">
          ${activeTab === "select" && scope === "all" ? `<button type="button" class="rw-collapse-all" id="rw-block-dup" title="${blockDupDlc ? "同一道菜的多个 DLC 皮肤只保留首选一版（热狗保留 DLC8、热可可保留 DLC3、火锅保留 DLC10、烤菜/布丁保留 DLC7/DLC3、水果拼盘保留 DLC4）" : "显示所有 DLC 皮肤变体"}">${blockDupDlc ? "屏蔽重复DLC ✓" : "显示重复DLC"}</button>` : ""}
          ${activeTab === "select" ? '<button type="button" class="rw-collapse-all" id="rw-collapse-all">收起全部</button>' : ""}
        </div>
        <details id="rw-usage" class="rw-usage"${(usageExpanded ?? activeTab === "selected") ? " open" : ""}>
          <summary>用具统计 <span>餐具 · 锅具 · 烹饪设备</span></summary>
          <div class="rw-usage-body"></div>
        </details>
        ${filterToolbarHtml()}
        <div class="rw-list${compactCardMode && activeTab === "select" ? " compact-mode" : ""}" id="rw-list">${listHtmlFor(q)}</div>`;
      const usage = el.querySelector<HTMLDetailsElement>("#rw-usage")!;
      if (usage.open) {
        usageExpanded = true;
        refreshUsage();
      }
      usage.addEventListener("toggle", () => {
        if (!usage.isConnected || usage.open === usageExpanded) return;
        usageExpanded = usage.open;
        if (usage.open) refreshUsage();
      });
      wireToolbarButtons();
      wireListCards();
    } else if (activeTab === "autofill") {
      if (!hasScene) { el.innerHTML = '<p class="modal-hint">请先在关卡编辑器中选择场景，再使用「自动填充道具」。</p>'; renderFooter(); return; }
      el.innerHTML = autofillHtml();
      wireAutofill();
    } else if (activeTab === "optional") {
      if (!hasScene) { el.innerHTML = '<p class="modal-hint">请先在关卡编辑器中选择场景，再使用「Optional 参数管理」。</p>'; renderFooter(); return; }
      el.innerHTML = optionalTabHtml();
      wireOptional();
    } else if (activeTab === "matchlist") {
      if (!hasScene) { el.innerHTML = '<p class="modal-hint">请先在关卡编辑器中选择场景，再使用「Matchlist 管理」。</p>'; renderFooter(); return; }
      el.innerHTML = matchlistTabHtml();
      wireMatchlist();
    } else if (activeTab === "orderseq") {
      if (!hasScene) { el.innerHTML = '<p class="modal-hint">请先在关卡编辑器中选择场景，再使用「订单顺序」。</p>'; renderFooter(); return; }
      el.innerHTML = orderSeqTabHtml();
      wireOrderSeq();
    }
    renderFooter();

    if (!opts.preserveScroll) return;
    if (panelBody) panelBody.scrollTop = prevScrollTop;
    const addGrid = document.getElementById("rw-os-add-grid");
    if (addGrid) addGrid.scrollTop = prevAddScrollTop;
    if (focusEl) {
      const next = document.getElementById(focusEl.id);
      if (next instanceof HTMLInputElement || next instanceof HTMLTextAreaElement) {
        next.focus();
        if (focusSel) {
          try {
            next.setSelectionRange(focusSel[0], focusSel[1]);
          } catch {
            // number/select 等控件不支持选区，忽略。
          }
        }
      } else if (next instanceof HTMLSelectElement) {
        next.focus();
      }
    }
  };

  /** 搜索输入：只重建列表区（不触碰工具栏/搜索框），避免焦点丢失导致只能输入一个字。 */
  const renderList = () => {
    const q = (document.getElementById("rw-search") as HTMLInputElement)?.value.trim().toLowerCase() ?? "";
    const listEl = document.getElementById("rw-list");
    if (!listEl) return;
    listEl.classList.toggle("compact-mode", compactCardMode && activeTab === "select");
    listEl.innerHTML = listHtmlFor(q);
    wireListCards();
  };

  const refreshFilterToolbar = () => {
    const content = contentEl();
    if (!document.getElementById("rw-list")) return;
    const temp = document.createElement("div");
    temp.innerHTML = filterToolbarHtml();
    const newRow = temp.querySelector(".rw-toolbar-row");
    const newFilters = temp.querySelector(".rw-filters");
    const oldRow = content.querySelector(".rw-toolbar-row");
    const oldFilters = content.querySelector(".rw-filters");
    if (newRow) oldRow?.replaceWith(newRow);
    if (newFilters) oldFilters?.replaceWith(newFilters);
    else oldFilters?.remove();
    wireFilterButtons();
  };

  const wireFilterButtons = () => {
    document.getElementById("rw-toggle-filters")?.addEventListener("click", () => {
      filtersExpanded = !filtersExpanded;
      render();
    });
    document.getElementById("rw-compact")?.addEventListener("change", (e) => {
      compactCardMode = (e.target as HTMLInputElement).checked;
      renderList();
    });
    document.getElementById("rw-score")?.addEventListener("change", (e) => {
      const v = (e.target as HTMLSelectElement).value;
      pickerFilters.score =
        v === "all" ? "all" : v === "other" ? "other" : (parseInt(v, 10) as ScoreFilter);
      refreshFilterToolbar();
      renderList();
    });
    document.getElementById("rw-clear-all-filters")?.addEventListener("click", () => {
      pickerFilters = emptyRecipePickerFilters();
      ingPopoverOpen = false;
      refreshFilterToolbar();
      renderList();
    });
    document.querySelectorAll<HTMLElement>(".rw-filter-chip[data-type]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const t = btn.dataset.type!;
        if (pickerFilters.types.has(t)) pickerFilters.types.delete(t);
        else pickerFilters.types.add(t);
        btn.classList.toggle("active", pickerFilters.types.has(t));
        refreshFilterToolbar();
        renderList();
      });
    });
    document.querySelector("[data-clear-types]")?.addEventListener("click", () => {
      pickerFilters.types.clear();
      refreshFilterToolbar();
      renderList();
    });
    document.querySelectorAll<HTMLElement>(".rw-filter-chip[data-step]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const s = btn.dataset.step!;
        if (pickerFilters.cookSteps.has(s)) pickerFilters.cookSteps.delete(s);
        else pickerFilters.cookSteps.add(s);
        btn.classList.toggle("active", pickerFilters.cookSteps.has(s));
        refreshFilterToolbar();
        renderList();
      });
    });
    document.querySelectorAll<HTMLElement>(".rw-filter-chip[data-utensil]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const u = btn.dataset.utensil!;
        if (pickerFilters.utensils.has(u)) pickerFilters.utensils.delete(u);
        else pickerFilters.utensils.add(u);
        btn.classList.toggle("active", pickerFilters.utensils.has(u));
        refreshFilterToolbar();
        renderList();
      });
    });
    document.querySelector("[data-clear-steps]")?.addEventListener("click", () => {
      pickerFilters.cookSteps.clear();
      refreshFilterToolbar();
      renderList();
    });
    document.querySelector("[data-clear-utensils]")?.addEventListener("click", () => {
      pickerFilters.utensils.clear();
      refreshFilterToolbar();
      renderList();
    });
    document.getElementById("rw-pick-ing")?.addEventListener("click", () => {
      ingPopoverOpen = !ingPopoverOpen;
      document.getElementById("rw-ing-popover")?.classList.toggle("hidden", !ingPopoverOpen);
    });
    document.querySelectorAll<HTMLElement>("[data-rm-ing]").forEach((btn) => {
      btn.addEventListener("click", () => {
        pickerFilters.ingredients.delete(btn.dataset.rmIng!);
        refreshFilterToolbar();
        renderList();
      });
    });
    const ingSearch = document.getElementById("rw-ing-search") as HTMLInputElement | null;
    const filterPopoverItems = (q: string) => {
      const lower = q.trim().toLowerCase();
      document.querySelectorAll<HTMLElement>(".rw-ing-pick-item").forEach((row) => {
        const id = row.querySelector<HTMLInputElement>("input")?.dataset.ingId ?? "";
        const name = row.querySelector(".rw-ing-pick-name")?.textContent ?? "";
        const show = !lower || id.toLowerCase().includes(lower) || name.toLowerCase().includes(lower);
        row.classList.toggle("hidden", !show);
      });
    };
    ingSearch?.addEventListener("input", () => filterPopoverItems(ingSearch.value));
    document.querySelectorAll<HTMLInputElement>("#rw-ing-popover-list input[type=checkbox]").forEach((cb) => {
      cb.addEventListener("change", () => {
        const id = cb.dataset.ingId!;
        if (cb.checked) pickerFilters.ingredients.add(id);
        else pickerFilters.ingredients.delete(id);
        refreshFilterToolbar();
        renderList();
      });
    });
  };

  /** 工具栏（搜索框 / 屏蔽重复DLC / 收起全部）接线 —— 仅整页 render 时调用。 */
  const wireToolbarButtons = () => {
    document.getElementById("rw-search")?.addEventListener("input", renderList);
    document.getElementById("rw-scope")?.addEventListener("change", (e) => {
      scope = (e.target as HTMLSelectElement).value as RecipeScope;
      pickerFilters = emptyRecipePickerFilters();
      ingPopoverOpen = false;
      (document.getElementById("rw-search") as HTMLInputElement).value = "";
      recomputeGroups();
      render();
    });
    document.getElementById("rw-block-dup")?.addEventListener("click", () => {
      blockDupDlc = !blockDupDlc;
      render();
    });
    document.getElementById("rw-collapse-all")?.addEventListener("click", () => {
      const listEl = document.getElementById("rw-list");
      if (!listEl) return;
      const groups = [...listEl.querySelectorAll<HTMLElement>(".rw-group")];
      const allCollapsed = groups.every((g) => g.classList.contains("collapsed"));
      groups.forEach((g) => g.classList.toggle("collapsed", !allCollapsed));
      const btn = document.getElementById("rw-collapse-all");
      if (btn) btn.textContent = allCollapsed ? "收起全部" : "展开全部";
    });
    if (activeTab === "select") wireFilterButtons();
  };

  /** 列表卡片接线：勾选 / 分组折叠（重建 #rw-list 后需重挂）。 */
  const wireListCards = () => {
    const listEl = document.getElementById("rw-list");
    if (!listEl) return;
    listEl.querySelectorAll<HTMLInputElement>("input[type=checkbox]").forEach((cb) => {
      const card = cb.closest(".rw-recipe-pick");
      if (card) card.classList.toggle("selected", cb.checked);
      cb.addEventListener("change", () => {
        toggleSelect(cb.value, cb.checked);
        syncListSelectionUi();
      });
    });
    listEl.querySelectorAll<HTMLElement>(".rw-group-header").forEach((hdr) => {
      hdr.addEventListener("click", () => hdr.parentElement?.classList.toggle("collapsed"));
    });
    listEl.querySelectorAll<HTMLButtonElement>(".rw-cat-select-all").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const cat = btn.closest<HTMLElement>(".rw-cat");
        if (cat) toggleBulkSelection(cat);
      });
    });
    listEl.querySelectorAll<HTMLButtonElement>(".rw-group-select-all").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const grp = btn.closest<HTMLElement>(".rw-group");
        if (grp) toggleBulkSelection(grp);
      });
    });
    updateSelectAllButtons();
  };

  const renderFooter = () => {
    const el = footerEl();
    if (activeTab === "select" || activeTab === "selected") {
      const shown = new Set(orderable.map(r => r.guid));
      const hidden = [...selected].filter(g => !shown.has(g)).length;
      const hint = activeTab === "select" && hidden ? `<span class="modal-hint">保留范围外已选 ${hidden} 道，可在「已选菜谱」查看</span>` : "";
      el.innerHTML = `${hint}${cancelBtnHtml()} ${modalBtnHtml("清空全部已选", "modal-btn", { id: "rw-clear-all" })} ${primaryBtnHtml(menu ? "确认菜谱" : "保存菜谱")}<span id="rw-save-status" role="alert"></span>`;
      document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
      document.getElementById("rw-clear-all")?.addEventListener("click", () => {
        selected.clear();
        selectedIds.clear();
        render();
      });
      document.querySelector("[data-ok]")?.addEventListener("click", async () => {
        try {
          const guids = guidsForSave();
          if (menu) {
            if (guids.length < 1 || guids.length > 256) throw new Error("每份菜单须选 1–256 道菜谱。");
            menu.onConfirm(guids);
            closeModal();
            return;
          }
          console.debug(`[recipes] 保存菜谱（覆盖）: levelInfo=${level!.levelInfoAssetPath}, 共 ${guids.length} 个 guid:`);
          for (const g of guids) {
            const r = byGuid.get(g);
            if (r) console.debug(`[recipes]   ${g} -> ${r.id} (${r.group}, ${r.assetPath ?? ""})`);
            else console.warn(`[recipes]   ${g} -> 不在当前目录中（后端可能丢弃该 guid）`);
          }
          const saveNote = await saveLevelRecipes(level!.levelInfoAssetPath, guids);
          // Web 意面家族：自动把煎寿司鱼/虾中间产物注册进 Optional（单独装盘上菜）
          let pastaNote = "";
          try {
            pastaNote = await autoRegisterPastaToppings(guids);
          } catch (e) {
            pastaNote = `；⚠️ 意面料自动注册失败：${(e as Error).message}`;
          }
          selected.clear();
          for (const g of guids) selected.add(g);
          closeModal();
          setStatus(`菜谱已覆盖写入 LevelInfo（${guids.length} 道）${saveNote ? `；${saveNote}` : ""}${pastaNote}`);
        } catch (e) {
          const status = document.getElementById("rw-save-status");
          if (status) status.textContent = (e as Error).message;
          if (!menu) setStatus((e as Error).message, false);
        }
      });
    } else if (activeTab === "optional") {
      el.innerHTML = `${cancelBtnHtml("关闭")} ${modalBtnHtml(`写回 Optional${optionalDirty ? `（${optionalItems.length} 条*）` : `（${optionalItems.length} 条）`}`, "modal-btn primary", { id: "rw-save-optional" })}`;
      document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
      document.getElementById("rw-save-optional")?.addEventListener("click", doSaveOptional);
    } else if (activeTab === "matchlist") {
      el.innerHTML = `${cancelBtnHtml("关闭")} ${modalBtnHtml(`写回 Matchlist${matchlistDirty ? `（${matchlistKeys.size} 个*）` : `（${matchlistKeys.size} 个）`}`, "modal-btn primary", { id: "rw-save-matchlist" })}`;
      document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
      document.getElementById("rw-save-matchlist")?.addEventListener("click", doSaveMatchlist);
    } else if (activeTab === "orderseq") {
      el.innerHTML = `${cancelBtnHtml("关闭")} ${modalBtnHtml(`保存订单顺序${orderSeqDirty ? "*" : ""}`, "modal-btn primary", { id: "rw-save-orderseq", ...(!orderSeqLoaded ? { disabled: "" } : {}) })}`;
      document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
      document.getElementById("rw-save-orderseq")?.addEventListener("click", doSaveOrderSeq);
    } else {
      el.innerHTML = `${cancelBtnHtml("关闭")}`;
      document.querySelector("[data-cancel]")?.addEventListener("click", closeModal);
    }
  };

  const wireTabs = () => {
    document.querySelectorAll<HTMLElement>(".rw-tab").forEach((btn) => {
      btn.addEventListener("click", () => {
        const tab = btn.dataset.tab as RecipeTab;
        if (TAB_META[tab].needScene && !hasScene) {
          setStatus("请先在编辑器中选择场景，再使用该功能", false);
          return;
        }
        activeTab = tab;
        render();
      });
    });
  };

  const updateGroupCounts = () => {
    const listEl = document.getElementById("rw-list");
    if (!listEl) return;
    listEl.querySelectorAll<HTMLElement>(".rw-group").forEach((grp) => {
      const selEl = grp.querySelector<HTMLElement>(".rw-group-sel");
      if (!selEl) return;
      const selectedInGroup = new Set<string>();
      grp.querySelectorAll<HTMLInputElement>("input[type=checkbox]").forEach((cb) => {
        if (cb.checked) selectedInGroup.add(cb.dataset.recipeId ?? cb.value);
      });
      selEl.textContent = String(selectedInGroup.size);
    });
  };

  const updateSelectAllButtons = () => {
    const listEl = document.getElementById("rw-list");
    if (!listEl) return;
    const statsOf = (root: Element) => {
      const ids = new Set<string>();
      root.querySelectorAll<HTMLInputElement>("input[data-recipe-id]").forEach((cb) => {
        const id = cb.dataset.recipeId;
        if (id) ids.add(id);
      });
      let selected = 0;
      for (const id of ids) if (selectedIds.has(id)) selected++;
      return { total: ids.size, selected };
    };
    listEl.querySelectorAll<HTMLElement>(".rw-cat-select-all").forEach((btn) => {
      const cat = btn.closest<HTMLElement>(".rw-cat");
      if (!cat) return;
      const { total, selected } = statsOf(cat);
      const allSelected = total > 0 && selected === total;
      btn.textContent = allSelected ? "取消本类" : "全选本类";
      btn.title = allSelected ? "取消勾选本分类下全部可见菜谱" : "勾选本分类下全部可见菜谱";
      btn.classList.toggle("active", allSelected);
    });
    listEl.querySelectorAll<HTMLElement>(".rw-group-select-all").forEach((btn) => {
      const grp = btn.closest<HTMLElement>(".rw-group");
      if (!grp) return;
      const { total, selected } = statsOf(grp);
      const allSelected = total > 0 && selected === total;
      btn.textContent = allSelected ? "取消全选" : "全选";
      btn.title = allSelected ? "取消勾选本组全部可见菜谱" : "勾选本组全部可见菜谱";
      btn.classList.toggle("active", allSelected);
    });
  };

  const syncListSelectionUi = () => {
    const listEl = document.getElementById("rw-list");
    if (!listEl) return;
    // The official view repeats sauce-group cards; selection is keyed by recipe id.
    listEl.querySelectorAll<HTMLInputElement>("input[data-recipe-id]").forEach((other) => {
      other.checked = selectedIds.has(other.dataset.recipeId!);
      other.closest(".rw-recipe-pick")?.classList.toggle("selected", other.checked);
    });
    updateGroupCounts();
    updateSelectAllButtons();
    refreshUsage();
    // 轻量刷新：只更新 tab 计数，不重建列表（保持滚动位置与搜索框焦点）
    const tabsEl = document.getElementById("rw-tabs");
    if (tabsEl) { tabsEl.innerHTML = tabsHtml(); wireTabs(); }
  };

  const toggleBulkSelection = (root: HTMLElement) => {
    const inputs = [...root.querySelectorAll<HTMLInputElement>("input[data-recipe-id]")];
    const ids = new Set<string>();
    for (const cb of inputs) {
      const id = cb.dataset.recipeId;
      if (id) ids.add(id);
    }
    if (ids.size === 0) return;
    const allSelected = [...ids].every((id) => selectedIds.has(id));
    const check = !allSelected;
    for (const cb of inputs) {
      const id = cb.dataset.recipeId!;
      if (check) {
        if (!selectedIds.has(id)) toggleSelect(cb.value, true);
      } else if (selectedIds.has(id)) {
        toggleSelect(cb.value, false);
      }
    }
    syncListSelectionUi();
  };

  /** 局部刷新自动填充内容（不动 tabs/footer），补齐后保持弹窗开启。 */
  const refreshAutofill = () => {
    const el = contentEl();
    if (!el) return;
    el.innerHTML = autofillHtml();
    wireAutofill();
  };

  // 检查只读当前弹窗及画布快照，不能调用补齐、序列化或重绘画布的路径。
  const checkIngredients = () => {
    const el = document.getElementById("rw-check-result");
    if (!el || !level) return;
    const report = auditCurrentScene();
    if (!report) return;
    const { missing, unrelated, warnings } = report;
    const rows = (heading: string, label: string, entries: AuditRow[]) => !entries.length ? "" :
      `<div class="rw-warn"><strong>${heading} (${entries.length})</strong>${entries.map(row =>
        `<div>${escHtml(ingNameOf(row.id, row.name))} · ${label}：${escHtml(row.sources.join("、"))}</div>`
      ).join("")}</div>`;
    el.innerHTML = rows("缺少食材", "需要它的菜谱", missing) + rows("无关食材", "供给来源", unrelated)
      + warnings.map(w => `<div class="rw-warn">${escHtml(w)}</div>`).join("");
    if (!el.innerHTML) el.innerHTML = '<p class="modal-hint ok">食材齐全，无缺少或无关食材</p>';
  };

  const autofillHtml = (): string => {
    const check = `<div class="rw-toolbar">${modalBtnHtml("一键检查食材", "modal-btn primary", { id: "rw-check-ing" })}
      <span class="modal-hint">只读 · ${S.partLevel?.enabled ? "当前分 P" : "本关"} · ${level?.gameMode === "Dynamic" ? "全部阶段" : level?.gameMode === "Horde" ? "全部人数及波次" : "已选菜谱及原生订单"}，含随机箱、背包和机器内置食材</span></div>
      <div id="rw-check-result" aria-live="polite"></div>`;
    const recs = currentRecipes();
    if (recs.length === 0) return check + '<p class="modal-hint">未选择菜谱，先勾选菜谱再查看食材清单与自动填充道具。</p>';
    const info = analysisInfo();
    const sourceHint = (sources: string[]) => {
      const labels = [...new Set(sources.map(source => source.replace(/（内置）/g, "")))];
      return labels.length ? `已由${labels.slice(0, 2).join("、")}${labels.length > 2 ? "等" : ""}提供` : "已具备";
    };
    const ingRows = [...info.reqIngs]
      .sort()
      .map((i) => {
        const ok = !info.missingIngs.includes(i);
        const checked = !ok;
        const sources = info.supplySources.get(i) ?? [];
        const ingredientRecipe = byRecipeId.get(i);
        const iName = ingNameOf(i, ingredientRecipe?.nameZh, ingredientRecipe);
        const entry = ingredientEntryById(i);
        return `<label class="rw-fill-card ${ok ? "ready" : "missing"}" title="${escHtml(sources.join("、"))}">
          <input type="checkbox" class="rw-ing-cb" data-missing="${ok ? "false" : "true"}" value="${escHtml(i)}" ${checked ? "checked" : ""}/>
          <span class="rw-fill-card-icon">${ingredientIconImg(entry)}</span>
          <span class="rw-fill-card-main"><strong>${escHtml(iName)}</strong><small>${escHtml(i)}</small></span>
          <span class="rw-fill-card-state">${ok ? escHtml(sourceHint(sources)) : "待补齐"}</span>
        </label>`;
      })
      .join("");
    const utRows = info.reqUt
      .map((u) => {
        const ok = !info.missingUt.includes(u);
        const cat = catalogItemById(u);
        const label = utensilFilterLabel(u, cat);
        return `<label class="rw-fill-card ${ok ? "ready" : "missing"}">
          <input type="checkbox" class="rw-ut-cb" value="${escHtml(u)}" ${ok ? "" : "checked"}/>
          <span class="rw-fill-card-icon"><img class="pc-img" loading="lazy" src="${escHtml(utensilIconSrc(u))}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'"></span>
          <span class="rw-fill-card-main"><strong>${escHtml(label)}</strong><small>${escHtml(u)}</small></span>
          <span class="rw-fill-card-state">${ok ? "已在场景" : "待补齐"}</span>
        </label>`;
      })
      .join("");
    return `<div class="rw-analysis-modal">${check}
      ${info.missingIntermediateIds.length
        ? `<div class="rw-warn">⚠ 以下菜谱缺少对应中间产物（面糊），请勿使用：${info.missingIntermediateIds.map((id) => escHtml(id)).join("、")}</div>`
        : ""}
      <div class="rw-autofill-modules">
        <section class="rw-autofill-section">
          <header class="rw-autofill-section-head"><strong>🥬 食材</strong><span>${info.reqIngs.size} 种 · ${info.missingIngs.length} 种待补齐</span></header>
          <p class="modal-hint">背包、随机食材箱、普通食材箱、生成器和机器内置食材都会计入；已具备的食材默认不参与补箱，勾选后可额外放置。</p>
          <div class="rw-fill-card-grid">${ingRows || '<p class="muted">无食材需求</p>'}</div>
          ${info.reqIngs.size
            ? `<div class="rw-toolbar">
                 <button type="button" class="rw-sel-all" id="rw-sel-all-ing">全选待补</button>
                 <button type="button" class="rw-sel-none" id="rw-sel-none-ing">全不选</button>
                 <button type="button" class="modal-btn primary rw-fill" id="rw-fill-ing">补齐选中食材</button>
               </div>`
            : `<p class="modal-hint ok">食材由机器直接供应，无需普通食材箱</p>`}
          ${!info.missingIngs.length && info.reqIngs.size ? '<p class="modal-hint ok">所需食材均已由场景供给</p>' : ""}
        </section>
        <section class="rw-autofill-section">
          <header class="rw-autofill-section-head"><strong>🍳 锅具 / 道具</strong><span>${info.reqUt.length} 项 · ${info.missingUt.length} 项待补齐</span></header>
          <p class="modal-hint">据菜谱烹饪方式推断，已存在的锅具和机器默认不重复放置。</p>
          <div class="rw-fill-card-grid">${utRows || '<p class="muted">无道具需求</p>'}</div>
          ${info.missingUt.length
            ? `<label class="ctx-stub-row" style="display:block;margin-top:8px"><input type="checkbox" id="an-auto-intermediates" ${S.autoIntermediates ? "checked" : ""} /> 自动分配中间产物到对应锅具（面糊/煎肉排/炸物等）</label>
               <p class="modal-hint">补齐的物体会放在画布上一排（互不堆叠），可拖动调整位置。</p>`
            : `<p class="modal-hint ok">锅具 / 道具已齐全</p>`}
          <div class="rw-toolbar" style="margin-top:8px">
            <button type="button" class="modal-btn primary" id="an-fill-ut" title="放置缺失锅具/机具并装填：锅具按已选菜谱分配可处理食材（煎锅←肉、炸篮←薯条/洋葱圈/芝士条等），饮料机/汽水机/酱料机/奶油喷罐自动放置并联动；锅具已齐时仅执行装填与联动（覆盖写入食材）">${info.missingUt.length ? `自动补全道具 (${info.missingUt.length})` : "🔄 锅具装填 / 机具联动"}</button>
          </div>
        </section>
      </div>
      ${info.ignoredUtIds?.length
        ? `<div class="rw-warn">⚠ 以下需求 id 不在道具目录中（资产缺失或未翻译），已忽略：${info.ignoredUtIds.map((u) => escHtml(u)).join("、")}</div>`
        : ""}
    </div>`;
  };

  const wireAutofill = () => {
    document.getElementById("rw-check-ing")?.addEventListener("click", checkIngredients);
    const autoCb = document.getElementById("an-auto-intermediates") as HTMLInputElement | null;
    if (autoCb) {
      autoCb.onchange = () => {
        S.autoIntermediates = autoCb.checked;
        const navCb = document.getElementById("chk-auto-intermediates") as HTMLInputElement | null;
        if (navCb) navCb.checked = S.autoIntermediates;
      };
    }
    document.getElementById("rw-sel-all-ing")?.addEventListener("click", () => {
      document.querySelectorAll<HTMLInputElement>(".rw-ing-cb").forEach((c) => {
        c.checked = c.dataset.missing === "true";
      });
    });
    document.getElementById("rw-sel-none-ing")?.addEventListener("click", () => {
      document.querySelectorAll<HTMLInputElement>(".rw-ing-cb").forEach((c) => { c.checked = false; });
    });
    // 食材补齐后只刷新自动填充内容，保持弹窗开启。
    const doFillIngredients = () => {
      try {
        fillMissingDispensers();
      } catch (e) {
        setStatus(`补齐食材失败：${(e as Error).message}`, false);
      }
      refreshAutofill();
    };
    document.getElementById("rw-fill-ing")?.addEventListener("click", doFillIngredients);
    document.getElementById("an-fill-ut")?.addEventListener("click", () => {
      try {
        const selectedUt = new Set<string>();
        document.querySelectorAll<HTMLInputElement>(".rw-ut-cb:checked").forEach((c) => selectedUt.add(c.value));
        fillMissingUtensils(selectedUt);
      } catch (e) {
        setStatus(`补全道具失败：${(e as Error).message}`, false);
      }
      refreshAutofill();
    });
  };

  // ---------- 🧩 Optional 参数管理 tab ----------
  // optionalRecipeMatchListItems 手动配置：DLC 原始菜谱 / hotdog 可选部件与酱料 /
  // 披萨部件等注册进关卡匹配表。保存菜谱不再自动重建此数组（旧关卡内容保留，
  // 可在此增删）。是否使用一键填充由用户决定，填充后仍需「写回 Optional」。
  let optPickerOpen = false;
  let optFilter = "all";

  /** 候选语义分类（用于筛选与分区展示）。 */
  const optCandCategory = (c: OptCand): string => {
    if (c.kind === "custom-recipe" || c.group === "levelset" || c.group === "custom") return "levelset";
    if (c.kind === "hotdog-optional" || c.kind === "condiment" || c.kind === "boiledfrankfurter") return "hotdog";
    if (c.kind === "pizza-optional") return "pizza";
    if (c.kind === "burger-optional") return "burger";
    if (c.kind === "sandwich-optional") return "sandwich";
    if (c.kind === "recipe") return c.group || "dlc";
    return "other";
  };

  const OPT_FILTERS = (): { id: string; label: string }[] => {
    const cands = optionalCandidates();
    const chips: { id: string; label: string }[] = [{ id: "all", label: "全部" }];
    if (cands.some((c) => optCandCategory(c) === "levelset")) chips.push({ id: "levelset", label: "本关成品" });
    if (cands.some((c) => optCandCategory(c) === "hotdog")) chips.push({ id: "hotdog", label: "热狗/酱料" });
    if (cands.some((c) => optCandCategory(c) === "pizza")) chips.push({ id: "pizza", label: "披萨部件" });
    if (cands.some((c) => optCandCategory(c) === "burger")) chips.push({ id: "burger", label: "汉堡组装" });
    if (cands.some((c) => optCandCategory(c) === "sandwich")) chips.push({ id: "sandwich", label: "三明治组装" });
    const dlcGroups = [...new Set(cands.filter((c) => c.kind === "recipe").map((c) => c.group).filter(Boolean))].sort();
    for (const g of dlcGroups) chips.push({ id: g, label: foodGroupLabel(g as never) || g });
    return chips;
  };

  const KIND_META: Record<string, { label: string; cls: string }> = {
    "recipe": { label: "DLC菜谱", cls: "kind-recipe" },
    "hotdog-optional": { label: "热狗可选", cls: "kind-hotdog" },
    "condiment": { label: "酱料", cls: "kind-condiment" },
    "boiledfrankfurter": { label: "煮肠", cls: "kind-condiment" },
    "pizza-optional": { label: "披萨部件", cls: "kind-pizza" },
    "burger-optional": { label: "汉堡组装", cls: "kind-custom" },
    "sandwich-optional": { label: "三明治组装", cls: "kind-custom" },
    "custom-recipe": { label: "本关成品", cls: "kind-finished" },
    "node": { label: "节点", cls: "kind-node" },
  };
  const kindMetaOf = (k?: string) => KIND_META[k ?? ""] ?? KIND_META.node;

  const optionalDisplayName = (it: LevelOptionalItem): string => {
    const cand = optionalCandidates().find((c) => c.guid === it.guid);
    if (cand?.nameZh) return cand.nameZh;
    const r = byGuid.get(it.guid) ?? byRecipeId.get(it.id);
    if (r?.nameZh) return r.nameZh;
    return it.id;
  };

  const addOptionalGuids = (guids: string[] | undefined, doneMsg: string, hintItems?: LevelOptionalItem[]) => {
    if (!guids || guids.length === 0) return;
    const hintByGuid = new Map((hintItems ?? []).map((i) => [normalizeGuid(i.guid), i]));
    const known = new Set(optionalItems.map((i) => i.guid));
    let added = 0;
    for (const g of guids) {
      if (known.has(g)) continue;
      const hint = hintByGuid.get(normalizeGuid(g));
      optionalItems.push(resolveOptionalMeta(g, hint));
      known.add(g);
      added++;
    }
    optionalDirty = true;
    setStatus(added ? `${doneMsg}（新增 ${added} 条，待写回）` : "候选条目已全部在列表中");
    render();
  };

  /** 自动管理的披萨 optional（一键填充整体替换）：stock 自选披萨生/熟
   *  （Pizza_Optional_*_SO，浇头白名单缺 DLC 橄榄，会收窄面坯原版白名单）、
   *  本关 PizzaOptional_*、蘑菇节点。用户手动加入的其他条目不受影响。 */
  const PIZZA_OPTIONAL_IDS = new Set([
    "Pizza_Optional_Uncooked_SO",
    "Pizza_Optional_Cooked_SO",
    "Mushroom_For_Pizza_SO",
    "PizzaOptional_Uncooked",
    "PizzaOptional_Cooked",
  ]);

  const isAutoManagedPizzaOptional = (it: LevelOptionalItem): boolean =>
    it.kind === "pizza-optional" || PIZZA_OPTIONAL_IDS.has(it.id);

  const selectedHasPizza = (): boolean =>
    [...selected].some((g) => byGuid.get(g)?.type === "pizza");

  const replacePizzaOptionalGuids = (
    guids: string[],
    doneMsg: string,
    hintItems?: LevelOptionalItem[],
  ): void => {
    const kept = optionalItems.filter((it) => !isAutoManagedPizzaOptional(it));
    const hintByGuid = new Map((hintItems ?? []).map((i) => [normalizeGuid(i.guid), i]));
    const newItems: LevelOptionalItem[] = [];
    const seen = new Set<string>();
    for (const g of guids) {
      const ng = normalizeGuid(g);
      if (seen.has(ng)) continue;
      seen.add(ng);
      const hint = hintByGuid.get(ng);
      newItems.push(resolveOptionalMeta(g, hint));
    }
    // 双保险：保留条目与新集合按归一化 guid 去重。
    optionalItems = [...newItems, ...kept.filter((it) => !seen.has(normalizeGuid(it.guid)))];
    optionalDirty = true;
    setStatus(`${doneMsg}（披萨相关 ${newItems.length} 条，已替换旧自选披萨条目）`);
    render();
  };

  const fillPizzaOptionals = async () => {
    if (!level?.levelInfoAssetPath) {
      setStatus("未找到 LevelInfoSO", false);
      return;
    }
    if (!selectedHasPizza()) {
      setStatus("未选择披萨菜谱（如橄榄披萨/蘑菇披萨）——填充需要按所选披萨推导浇头", false);
      return;
    }
    try {
      const { guids, items } = await computePizzaOptionals(level.levelInfoAssetPath, [...selected]);
      if (guids.length === 0) {
        setStatus("未能生成本关自选披萨（所选菜谱无披萨，或 common01 模板缺失）", false);
        return;
      }
      replacePizzaOptionalGuids(
        guids,
        "已按所选披萨填充生、熟配料",
        items,
      );
    } catch (e) {
      setStatus(`披萨填充失败：${(e as Error).message}`, false);
    }
  };

  const fillHotdogOptionals = () => {
    if (!presets) { setStatus("候选尚未加载完成，稍后再试", false); return; }
    // 统一版只需所选配方的熟制节点与酱料；面包组装项由后端随有效菜单维护。
    const ids = [...selectedIds];
    const unifiedDogs = recipes.filter((r) => selectedIds.has(r.id) && r.id.startsWith("Web_Unified_DLC08_Hotdog_"));
    const guids = new Set<string>();
    if (unifiedDogs.length) {
      for (const dog of unifiedDogs) {
        for (const part of dog.compositionIds ?? []) {
          if (part === "hotdogbun") continue;
          const guid = recipes.find((r) => r.id === part)?.guid ?? ingredientGuidById(part);
          if (guid) guids.add(guid);
        }
      }
    }
    const native11 = ids.some((id) => /dlc11/i.test(id) && /hotdog|frankfurter/i.test(id));
    if (native11) for (const guid of presets.hotdogFillGuidsDlc11 ?? []) guids.add(guid);
    if (ids.some((id) => /^DLC08_Hotdog_/i.test(id)) || (!native11 && !unifiedDogs.length))
      for (const guid of presets.hotdogFillGuidsDlc08 ?? []) guids.add(guid);
    addOptionalGuids([...guids], unifiedDogs.length ? "已加入热狗配料，保存菜谱时同步面包组装项" : "已加入原版热狗可选部件、酱料和煮肠");
  };

  /** Web 意面家族：煎寿司鱼/虾中间产物注册进 optional（recipeMatchList），
   *  注册后煎好的鱼/虾可单独装盘上菜（盘装煎鱼/煎虾视觉）。 */
  const fillPastaToppings = () => {
    if (!presets) { setStatus("候选尚未加载完成，稍后再试", false); return; }
    if (!presets.pastaToppingGuids || presets.pastaToppingGuids.length === 0) {
      setStatus("当前桥未提供意面料候选（需新版后端）", false);
      return;
    }
    addOptionalGuids(presets.pastaToppingGuids, "已加入意面料（煎寿司鱼/煎寿司虾，可单独装盘上菜）");
  };

  /** 意面料候选 guid：优先后端 presets，回退当前目录解析（中间产物条目）。 */
  const pastaToppingGuidList = (): string[] => {
    const order = [
      "Web_Seafood_Pasta_FishNode",
      "Web_Seafood_Pasta_PrawnNode",
      // 拼盘组合节点必须排在单鱼/单虾之后：GetOrderPlatingPrefab 取首个命中，
      // [鱼]/[虾] 单独装盘要先命中单节点直连装盘模型，再轮到组合节点（盘体+查找表）
      "Web_Seafood_Pasta_ToppingsCombo",
    ];
    if (presets?.pastaToppingGuids?.length) {
      const rank = (g: string) => {
        const i = order.indexOf(byGuid.get(g)?.id ?? "");
        return i < 0 ? order.length : i;
      };
      return [...presets.pastaToppingGuids].sort((a, b) => rank(a) - rank(b));
    }
    const out: string[] = [];
    for (const id of order) {
      const g = byRecipeId.get(id)?.guid;
      if (g) out.push(g);
    }
    return out;
  };

  /** 保存菜谱后调用：所选含意面家族时，把煎寿司鱼/虾中间产物并入 Optional 并立即
   *  写回（只增不删；GameUtils.GetOrderPlatingPrefab 命中其 m_platingPrefab——
   *  煎好的鱼/虾可单独装盘上菜，不再显示黑色「无匹配菜谱」占位）。返回状态附注。 */
  const autoRegisterPastaToppings = async (savedGuids: string[]): Promise<string> => {
    if (!level?.levelInfoAssetPath) return "";
    const hasPasta = savedGuids.some((g) => {
      const r = byGuid.get(g);
      if (!r) return false;
      const comps = r.compositionIds ?? [];
      return comps.includes("Web_Seafood_Pasta_FishNode") || comps.includes("Web_Seafood_Pasta_PrawnNode");
    });
    if (!hasPasta) return "";
    await loadOptionalPresets();
    const toppings = pastaToppingGuidList();
    if (toppings.length === 0)
      return "；⚠️ 意面菜谱已保存，但意面料 guid 解析失败（刷新菜谱目录后重存可补注册）";
    const known = new Set(optionalItems.map((i) => normalizeGuid(i.guid)));
    let added = 0;
    for (const g of toppings) {
      if (known.has(normalizeGuid(g))) continue;
      optionalItems.push(resolveOptionalMeta(g));
      known.add(normalizeGuid(g));
      added++;
    }
    if (added === 0) return "";
    await saveOptionalItems(level.levelInfoAssetPath, optionalItems.map((i) => i.guid));
    level.optionalItems = optionalItems.map((i) => ({ ...i }));
    optionalDirty = false;
    return `；已自动注册意面料 ${added} 条（煎寿司鱼/虾与鱼虾拼盘可单独装盘上菜）`;
  };

  /** 汉堡面包 id 判定：核心 ChoppedBunSO / DLC02_ChoppedBun / DLC8 DLC08_ChoppedBun
   *  三种写法都含 "choppedbun"（历史别名 dlc08_bun 已统一改名，无需特判）。 */
  const isBurgerBunId = (id: string): boolean =>
    id === BUN_CORE_ID || id.toLowerCase().includes("choppedbun");

  const isBurgerRecipe = (r: RecipeEntry): boolean => {
    if (r.type === "burger") return true;
    const comps = r.compositionIds ?? [];
    return comps.some((id) => isBurgerBunId(id));
  };

  const isBurgerAssemblyEntry = (it: LevelOptionalItem): boolean => {
    if (it.kind === "burger-optional") return true;
    if (/burgerassembly/i.test(it.id)) return true;
    const r = byGuid.get(it.guid);
    if (!r || (r.score ?? 0) > 0) return false;
    return (r.compositionIds ?? []).some((id) => isBurgerBunId(id));
  };

  /** 一键填充只替换汉堡组装定义。中间产物可能同时供其他菜谱使用。 */
  const isAutoManagedBurgerOptional = (it: LevelOptionalItem): boolean => {
    const r = byGuid.get(it.guid);
    if (r && (r.score ?? 0) > 0) return false;
    if (/(_filler|_夹心)$/i.test(it.id)) return true;
    return isBurgerAssemblyEntry(it);
  };

  /** ChoppedBun 组装定义（运行时仅第一个匹配生效；DLC08 鸡肉堡等其它面包不计入）。 */
  const isChoppedBunBurgerOptional = (it: LevelOptionalItem): boolean => {
    const r = byGuid.get(it.guid);
    if (r && (r.score ?? 0) > 0) return false;
    if (/chickenburgerassembly/i.test(it.id)) return false;
    if (it.id === "BurgerOptional") return true;
    if (/(_filler|_夹心|burgerassembly)$/i.test(it.id)) return true;
    if (it.kind === "burger-optional") {
      if (r && (r.compositionIds ?? []).some((id) => isBurgerBunId(id))) return true;
    }
    if (!r || (r.score ?? 0) > 0) return false;
    return (r.compositionIds ?? []).some((id) => isBurgerBunId(id));
  };

  const selectedHasBurger = (): boolean => {
    for (const g of selected) {
      const r = byGuid.get(g);
      if (r && isBurgerRecipe(r)) return true;
    }
    return false;
  };

  const optionalHasAssembly = (): boolean => optionalItems.some(isBurgerAssemblyEntry);

  const choppedBunAssemblyConflict = (): boolean =>
    optionalItems.filter(isChoppedBunBurgerOptional).length > 1;

  const replaceBurgerOptionalGuids = (
    guids: string[],
    doneMsg: string,
    hintItems?: LevelOptionalItem[],
  ): void => {
    const kept = optionalItems.filter((it) => !isAutoManagedBurgerOptional(it));
    const hintByGuid = new Map((hintItems ?? []).map((i) => [normalizeGuid(i.guid), i]));
    const newItems: LevelOptionalItem[] = [];
    const seen = new Set<string>();
    for (const g of guids) {
      const ng = normalizeGuid(g);
      if (seen.has(ng)) continue;
      seen.add(ng);
      const hint = hintByGuid.get(ng);
      newItems.push(resolveOptionalMeta(g, hint));
    }
    // 双保险：保留条目与新集合按归一化 guid 去重，杜绝任何途径的重复。
    optionalItems = [...newItems, ...kept.filter((it) => !seen.has(normalizeGuid(it.guid)))];
    optionalDirty = true;
    setStatus(`${doneMsg}（汉堡相关 ${newItems.length} 条，已替换旧组装定义）`);
    render();
  };

  /** 旧流程遗留组装（_filler / BurgerAssembly 等），不含本关 BurgerOptional 与填充的中间产物
   *  （中间产物组成不含面包，不会命中 isBurgerAssemblyEntry）。 */
  const isLegacyBurgerOptional = (it: LevelOptionalItem): boolean => {
    if (it.id === "BurgerOptional") return false;
    if (/burgerassembly/i.test(it.id) || /(_filler|_夹心)$/i.test(it.id)) return true;
    return isBurgerAssemblyEntry(it);
  };

  const clearLegacyBurgerOptionals = (): void => {
    const before = optionalItems.length;
    optionalItems = optionalItems.filter((it) => !isLegacyBurgerOptional(it));
    const removed = before - optionalItems.length;
    if (removed === 0) {
      setStatus("没有可清除的遗留汉堡组装（_filler / BurgerAssembly 等）", false);
      return;
    }
    optionalDirty = true;
    setStatus(`已移除 ${removed} 条遗留汉堡组装，请「写回 Optional」保存`);
    render();
  };

  // Only a duplicate of a selected recipe can be identified from these lists.
  const invalidOptionalIndexes = (): Set<number> => {
    const recipeGuids = new Set([...selected].map(normalizeGuid));
    const idx = new Set<number>();
    optionalItems.forEach((it, i) => {
      if (recipeGuids.has(normalizeGuid(it.guid))) idx.add(i);
    });
    return idx;
  };

  const clearInvalidOptionalItems = (): void => {
    const invalid = invalidOptionalIndexes();
    if (invalid.size === 0) {
      setStatus("没有可清理的无效 optional 条目", false);
      return;
    }
    optionalItems = optionalItems.filter((_, i) => !invalid.has(i));
    optionalDirty = true;
    setStatus(`已移除 ${invalid.size} 条重复注册的 Optional，请「写回 Optional」保存`);
    render();
  };

  const fillBurgerOptionalsFromSelected = async () => {
    if (!level?.levelInfoAssetPath) {
      setStatus("未找到 LevelInfoSO", false);
      return;
    }
    if (!selectedHasBurger()) {
      setStatus("未选择汉堡菜谱（成品汉堡或自定义汉堡）", false);
      return;
    }
    try {
      const { guids, items } = await computeBurgerOptionals(level.levelInfoAssetPath, [...selected]);
      if (guids.length === 0) {
        setStatus("未能推导出汉堡 optional（纯面包汉堡无需填充；请确认关卡集已有 CustomRecipeConfig）", false);
        return;
      }
      replaceBurgerOptionalGuids(
        guids,
        "已同步本关 BurgerOptional（所选汉堡夹心全集）",
        items,
      );
    } catch (e) {
      setStatus(`汉堡填充失败：${(e as Error).message}`, false);
    }
  };

  const optItemIconSrc = (it: LevelOptionalItem): string => {
    const r = byGuid.get(it.guid);
    if (r) {
      const custom = customRecipeIconUrl(r);
      if (custom) return custom;
      if (r.id && r.icon !== false) return `/icons/recipes/${encodeURIComponent(r.id)}.png`;
    }
    if (it.id) return `/icons/recipes/${encodeURIComponent(it.id)}.png`;
    return "/icons/_placeholder.png";
  };

  const optCandIconSrc = (c: OptCand): string => {
    const r = byGuid.get(c.guid);
    if (r) {
      const custom = customRecipeIconUrl(r);
      if (custom) return custom;
      if (r.id && r.icon !== false) return `/icons/recipes/${encodeURIComponent(r.id)}.png`;
    }
    if (c.id && c.kind !== "node") return `/icons/recipes/${encodeURIComponent(c.id)}.png`;
    return "/icons/_placeholder.png";
  };

  const optPickCardHtml = (c: OptCand, has: boolean): string => {
    const km = kindMetaOf(c.kind);
    const icon = optCandIconSrc(c);
    const sub =
      c.kind === "custom-recipe"
        ? `<span class="cr-badge-done">成品菜</span>`
        : `<span class="rw-opt-pick-kind ${km.cls}">${km.label}</span>`;
    return `<button type="button" class="pick-card rw-opt-pick-card${has ? " disabled selected" : ""}" data-oguid="${escHtml(c.guid)}"${has ? " disabled" : ""} title="${escHtml(c.id)}">
      <span class="pc-head">
        <img class="food-icon" loading="lazy" src="${escHtml(icon)}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'">
        <span class="pc-name">${escHtml(c.nameZh || c.id)}${sub}</span>
      </span>
      <span class="muted small rw-opt-pick-id">${escHtml(c.id)}</span>
    </button>`;
  };

  const optPickGridHtml = (items: OptCand[], known: Set<string>): string =>
    `<div class="pick-grid rw-opt-pick-grid">${items.map((c) => optPickCardHtml(c, known.has(c.guid))).join("")}</div>`;

  const optCandMatchesFilter = (c: OptCand): boolean => {
    if (optFilter === "all") return true;
    if (optFilter === "levelset") return optCandCategory(c) === "levelset";
    if (optFilter === "hotdog") return optCandCategory(c) === "hotdog";
    if (optFilter === "pizza") return optCandCategory(c) === "pizza";
    if (optFilter === "sandwich") return optCandCategory(c) === "sandwich";
    if (optFilter === "burger") return optCandCategory(c) === "burger";
    return c.group === optFilter;
  };

  /** 候选卡片（picker 整块与局部刷新共用）。 */
  const optCardsHtml = () => {
    const q = (document.getElementById("rw-opt-search") as HTMLInputElement)?.value.trim().toLowerCase() ?? "";
    const known = new Set(optionalItems.map((i) => i.guid));
    const filtered = optionalCandidates()
      .filter(optCandMatchesFilter)
      .filter((c) => !q || c.id.toLowerCase().includes(q) || c.nameZh.toLowerCase().includes(q));
    if (filtered.length === 0) return "";

    if (optFilter !== "all") return optPickGridHtml(filtered, known);

    const sections: string[] = [];
    const byCat = (cat: string) => filtered.filter((c) => optCandCategory(c) === cat);
    const band = (title: string, items: OptCand[]) => {
      if (!items.length) return;
      sections.push(`<div class="cp-section-band">${escHtml(title)}</div>${optPickGridHtml(items, known)}`);
    };

    band("本关自定义成品菜", byCat("levelset"));
    band("热狗可选 / 酱料 / 煮肠", byCat("hotdog"));
    band("披萨部件", byCat("pizza"));
    band("三明治组装", byCat("sandwich"));
    band("汉堡组装定义", byCat("burger"));

    const dlcGroups = [...new Set(filtered.filter((c) => c.kind === "recipe").map((c) => c.group).filter(Boolean))].sort();
    for (const g of dlcGroups) {
      const items = filtered.filter((c) => c.kind === "recipe" && c.group === g);
      band(foodGroupLabel(g as never) || g, items);
    }

    const other = filtered.filter((c) => {
      const cat = optCandCategory(c);
      return cat !== "levelset" && cat !== "hotdog" && cat !== "pizza" && cat !== "burger" && cat !== "sandwich" && c.kind !== "recipe";
    });
    band("其它节点", other);

    return sections.join("");
  };

  const optPickerHtml = () => {
    const chips = OPT_FILTERS()
      .map((f) => `<button type="button" class="cr-comp-chip${optFilter === f.id ? " active" : ""}" data-ofilter="${escHtml(f.id)}">${escHtml(f.label)}</button>`)
      .join("");
    const known = new Set(optionalItems.map((i) => i.guid));
    const total = optionalCandidates().length;
    const avail = optionalCandidates().filter((c) => !known.has(c.guid)).length;
    const levelsetCnt = optionalCandidates().filter((c) => optCandCategory(c) === "levelset").length;
    return `<div class="rw-opt-picker">
      <div class="rw-opt-picker-head">
        <span class="rw-opt-picker-title">添加条目</span>
        <span class="muted small">候选 ${total} · 可添加 ${avail}${levelsetCnt ? ` · 本关成品 ${levelsetCnt}` : ""}</span>
      </div>
      <div class="cr-comp-toolbar rw-opt-pick-toolbar">
        <input type="search" id="rw-opt-search" class="ing-search" placeholder="搜索候选（id / 名称）…" autocomplete="off">
        <div class="ing-groups">${chips}</div>
      </div>
      <div class="rw-opt-cand-list modal-scroll" id="rw-opt-cand-list">${optCardsHtml() || '<p class="rw-opt-empty muted">无匹配候选</p>'}</div>
    </div>`;
  };

  /** 候选搜索/筛选只重建候选列表区（保持输入焦点）。 */
  const refreshOptPickerList = () => {
    const el = document.getElementById("rw-opt-cand-list");
    if (!el) return;
    el.innerHTML = optCardsHtml() || '<p class="rw-opt-empty muted">无匹配候选</p>';
    wireOptCandCards();
  };

  const wireOptCandCards = () => {
    document.querySelectorAll<HTMLElement>(".rw-opt-pick-card:not([disabled])").forEach((card) => {
      card.addEventListener("click", () => {
        const g = card.dataset.oguid;
        if (!g || optionalItems.some((i) => i.guid === g)) return;
        const c = optionalCandidates().find((x) => x.guid === g);
        optionalItems.push(resolveOptionalMeta(g, c ? { id: c.id, group: c.group, kind: c.kind } : undefined));
        optionalDirty = true;
        render();
      });
    });
  };

  const optionalTabHtml = () => {
    const invalid = invalidOptionalIndexes();
    const rows = optionalItems
      .map((it, idx) => {
        const km = kindMetaOf(it.kind);
        const bad = invalid.has(idx);
        const icon = optItemIconSrc(it);
        const groupLabel = it.group ? foodGroupLabel(it.group as never) || it.group : "";
        return `<div class="rw-opt-item${bad ? " rw-opt-invalid" : ""}"${bad ? ' title="无效条目：已在所选菜谱中重复注册，或为不应注册的自定义菜谱/中间产物（历史自动填充残留）"' : ""}>
          <img class="rw-opt-item-icon" loading="lazy" src="${escHtml(icon)}" alt="" onerror="this.onerror=null;this.src='/icons/_placeholder.png'">
          <div class="rw-opt-item-body">
            <div class="rw-opt-item-head">
              <span class="rw-badge ${km.cls}">${km.label}</span>
              <span class="rw-opt-item-name">${bad ? "⚠ " : ""}${escHtml(optionalDisplayName(it))}</span>
            </div>
            <div class="rw-opt-item-meta muted">${escHtml(it.id)}${groupLabel ? ` · ${escHtml(groupLabel)}` : ""}</div>
          </div>
          <button type="button" class="rw-opt-del" data-odel="${idx}" title="删除该条目" aria-label="删除">✕</button>
        </div>`;
      })
      .join("");
    return `<details class="rw-opt-intro">
        <summary>什么是 Optional 参数？</summary>
        <p class="modal-hint">注册进关卡匹配表的额外节点：DLC 原始菜谱、Hotdog 可选部件/酱料、自选披萨部件、<b>本关汉堡夹心 BurgerOptional</b>、<b>本关自定义成品菜</b> 等。保存菜谱时汉堡与统一热狗的组装条目会自动同步；其余在此手动配置后单独「写回 Optional」。</p>
      </details>
      ${selectedHasBurger() && !optionalHasAssembly()
        ? '<div class="rw-warn">⚠ 已选汉堡，但 optional 未注册组装定义——运行时无法叠层，请使用「汉堡夹心」快捷填充后写回。</div>'
        : ""}
      ${choppedBunAssemblyConflict()
        ? '<div class="rw-warn">⚠ 检测到多个 ChoppedBun 组装定义——运行时仅第一个生效，请重新「汉堡夹心」填充或移除多余 assembly。</div>'
        : ""}
      ${presets ? "" : presetsLoaded ? '<div class="rw-warn">⚠ 一键填充候选加载失败或旧桥不支持——已保存条目仍可查看/删除/写回。</div>' : '<p class="modal-hint">一键填充候选加载中…</p>'}
      ${invalid.size
        ? `<div class="rw-warn">⚠ 有 <b>${invalid.size}</b> 条 Optional 已在所选菜谱中登记。可移除重复条目后写回。</div>`
        : ""}
      <div class="rw-opt-section">
        <div class="rw-opt-section-title">快捷填充</div>
        <div class="rw-opt-quick-grid">
          <button type="button" class="rw-opt-quick-btn" id="rw-opt-fill-burger-sel" title="生成 BurgerOptional.asset，夹心取所选汉堡全集">
            <span class="rw-opt-quick-icon">🍔</span>
            <span class="rw-opt-quick-text"><b>汉堡夹心</b><span class="muted small">按已选汉堡</span></span>
          </button>
          <button type="button" class="rw-opt-quick-btn" id="rw-opt-fill-pizza" title="按已选披萨填充生熟配料，兼容统一番茄和鸡肉">
            <span class="rw-opt-quick-icon">🍕</span>
            <span class="rw-opt-quick-text"><b>自选披萨</b><span class="muted small">按已选披萨</span></span>
          </button>
          <button type="button" class="rw-opt-quick-btn" id="rw-opt-fill-hotdog" title="加入 Hotdog 可选部件/酱料/煮肠">
            <span class="rw-opt-quick-icon">🌭</span>
            <span class="rw-opt-quick-text"><b>Hotdog</b><span class="muted small">统一 / DLC08 / DLC11</span></span>
          </button>
          <button type="button" class="rw-opt-quick-btn" id="rw-opt-fill-pasta" title="加入煎寿司鱼/煎寿司虾（意面料），注册后可单独装盘上菜">
            <span class="rw-opt-quick-icon">🍝</span>
            <span class="rw-opt-quick-text"><b>意面料</b><span class="muted small">煎鱼 / 煎虾装盘</span></span>
          </button>
          <button type="button" class="rw-opt-quick-btn rw-opt-quick-muted" id="rw-opt-clear-legacy-burger" title="移除遗留 _filler / BurgerAssembly">
            <span class="rw-opt-quick-icon">🧹</span>
            <span class="rw-opt-quick-text"><b>清除遗留组装</b><span class="muted small">汉堡历史残留</span></span>
          </button>
        </div>
      </div>
      <div class="rw-opt-section">
        <div class="rw-opt-section-head">
          <div class="rw-opt-section-title">已注册条目 <span class="rw-opt-count">${optionalItems.length}</span></div>
          <div class="rw-opt-section-actions">
            ${invalid.size ? `<button type="button" class="modal-btn small" id="rw-opt-clear-invalid">清理无效（${invalid.size}）</button>` : ""}
            <button type="button" class="modal-btn small primary" id="rw-opt-toggle-picker">${optPickerOpen ? "收起" : "＋ 添加条目"}</button>
          </div>
        </div>
        ${optPickerOpen ? optPickerHtml() : ""}
        <div class="rw-opt-list">${rows || '<p class="rw-opt-empty muted">暂无条目。使用上方快捷填充，或点击「添加条目」从候选中选择（含本关自定义成品菜）。</p>'}</div>
      </div>`;
  };

  const wireOptional = () => {
    document.getElementById("rw-opt-clear-invalid")?.addEventListener("click", clearInvalidOptionalItems);
    document.getElementById("rw-opt-fill-burger-sel")?.addEventListener("click", () => {
      void fillBurgerOptionalsFromSelected();
    });
    document.getElementById("rw-opt-clear-legacy-burger")?.addEventListener("click", clearLegacyBurgerOptionals);
    document.getElementById("rw-opt-fill-pizza")?.addEventListener("click", () => {
      void fillPizzaOptionals();
    });
    document.getElementById("rw-opt-fill-hotdog")?.addEventListener("click", fillHotdogOptionals);
    document.getElementById("rw-opt-fill-pasta")?.addEventListener("click", fillPastaToppings);
    document.getElementById("rw-opt-toggle-picker")?.addEventListener("click", () => {
      optPickerOpen = !optPickerOpen;
      render();
    });
    document.querySelectorAll<HTMLElement>(".rw-opt-picker [data-ofilter]").forEach((chip) => {
      chip.addEventListener("click", () => {
        optFilter = chip.dataset.ofilter ?? "all";
        document.querySelectorAll<HTMLElement>(".rw-opt-picker [data-ofilter]").forEach((c) => c.classList.toggle("active", c === chip));
        refreshOptPickerList();
      });
    });
    document.getElementById("rw-opt-search")?.addEventListener("input", refreshOptPickerList);
    wireOptCandCards();
    document.querySelectorAll<HTMLElement>(".rw-opt-del").forEach((btn) => {
      btn.addEventListener("click", () => {
        const idx = Number(btn.dataset.odel);
        if (Number.isInteger(idx) && idx >= 0 && idx < optionalItems.length) {
          optionalItems.splice(idx, 1);
          optionalDirty = true;
          render();
        }
      });
    });
  };

  const doSaveOptional = async () => {
    if (!level?.levelInfoAssetPath) return;
    try {
      await saveOptionalItems(level.levelInfoAssetPath, optionalItems.map((i) => i.guid));
      level.optionalItems = optionalItems.map((i) => ({ ...i }));
      optionalDirty = false;
      setStatus(`Optional 已写回（${optionalItems.length} 条）`);
      render();
    } catch (e) {
      setStatus((e as Error).message, false);
    }
  };

  // ---------- 📋 Matchlist 管理 tab ----------
  // includeRecipeMatchLists 手动勾选（commonW1 包装白名单）。
  // 2026-09-15 起：保存菜谱会由后端 LayoutEditorMatchlistMap 按资产引用**自动并集补入**
  // 缺失的 DLC 匹配表（只增不删，手填条目一律保留）；本 tab 仍可手动增删并覆盖写回。
  // story 匹配表由运行时无条件并入（bundle18），无需也不可在此配置。
  const ML_KEYS = ["dlc02", "dlc03", "dlc04", "dlc05", "dlc07", "dlc08", "dlc09", "dlc10", "dlc11", "dlc13", "combineddlc"];

  /** 服务端推断提示条：还缺什么 / 什么补不了。 */
  const matchlistSuggestHtml = (): string => {
    if (mlSuggestionFailed) return '<p class="modal-hint">服务端推断不可用或旧桥不支持，仍可手动勾选或按已选菜谱一键填充。</p>';
    if (!mlSuggestion) return "";
    const miss = mlSuggestion.missing.filter((k) => !matchlistKeys.has(k));
    const rows: string[] = [];
    if (miss.length > 0) {
      rows.push(`<div class="rw-ml-suggest warn">⚠️ 按已保存菜谱的资产引用推断还缺：<b>${miss.map(escHtml).join("、")}</b>
        —— 保存菜谱时后端会自动补入；也可点右侧按钮立即勾选。
        <button type="button" class="modal-btn" id="rw-ml-fill-suggest">补全缺失（${miss.length}）</button></div>`);
    } else if (mlSuggestion.required.length > 0) {
      rows.push(`<div class="rw-ml-suggest ok">✅ 服务端推断所需 DLC 匹配表（${mlSuggestion.required.map(escHtml).join("、")}）均已就位。</div>`);
    }
    if (mlSuggestion.skipped.length > 0) {
      rows.push(`<div class="rw-ml-suggest warn">⛔ 以下 DLC 无法自动补入：${mlSuggestion.skipped.map(escHtml).join("；")}
        （缺 commonW1 包装资产或 bundle 未构建，强行写入会导致运行时 KeyNotFoundException）</div>`);
    }
    return rows.join("");
  };

  const matchlistTabHtml = () => {
    const cards = ML_KEYS.map((k) => {
      const on = matchlistKeys.has(k);
      const needed = mlSuggestion?.required.includes(k) ?? false;
      return `<label class="rw-ml-card${on ? " on" : ""}${needed && !on ? " needed" : ""}">
        <input type="checkbox" data-mlkey="${escHtml(k)}" ${on ? "checked" : ""}/>
        <span class="rw-ml-key">${escHtml(k === "combineddlc" ? "combineddlc（组合包）" : (foodGroupLabel(k as never) || k))}${needed ? ' <span class="rw-ml-need">需要</span>' : ""}</span>
      </label>`;
    }).join("");
    return `<p class="modal-hint">includeRecipeMatchLists：并入对应 DLC 的整套匹配节点（食材/订单/可选自由拼接/套餐）。<b>保存菜谱时后端会按资产引用自动补入缺失项</b>（只增不删，手填条目保留）；本页可手动增删后覆盖写回。story 匹配表运行时始终并入，无需配置。<br>「一键填充」会递归已选菜谱的组成件推导 DLC 归属：自定义/Burger大全菜谱自身无 DLC 归属，但其面皮（dlc08）、菠萝（dlc02）、培根蛋（dlc05）等组成件有，会一并勾上。</p>
      ${matchlistSuggestHtml()}
      <div class="rw-toolbar">
        <button type="button" class="modal-btn" id="rw-ml-fill-sel">按已选菜谱一键填充</button>
      </div>
      <div class="rw-ml-grid">${cards}</div>`;
  };

  /** 递归推导一个菜谱涉及的 DLC 组。
   *  自定义/组合菜谱自身不带 DLC 归属（commonW2「Burger大全」group="burger"、
   *  关卡集 group="levelset"、common01 自定义 group="custom"），但其组成件可能来自
   *  各 DLC —— 汉堡大全的成品就是典型：面皮来自 dlc08（DLC08_ChoppedBun）、菠萝来自
   *  dlc02（BurgerPineapple）、培根蛋来自 dlc05。只看菜谱自身 group 会漏掉它们，
   *  「按已选菜谱一键填充」对整个 Burger大全一个 matchlist 都勾不上。
   *  递归 compositionIds（夹心中间产物可再嵌套，如 PanfriedMeatEgg → MixedMeatEgg）
   *  与 ingredients（叶食材），用 seen + depth 双重防环。 */
  const dlcGroupsOfRecipe = (
    r: RecipeEntry | undefined,
    seen: Set<string> = new Set<string>(),
    depth = 0,
  ): Set<string> => {
    const out = new Set<string>();
    if (!r || depth > 6 || seen.has(r.id)) return out;
    seen.add(r.id);
    if (r.group && r.group.startsWith("dlc")) out.add(r.group);
    for (const id of [...(r.compositionIds ?? []), ...(r.ingredients ?? [])]) {
      const sub = byRecipeId.get(id);
      if (sub) {
        for (const g of dlcGroupsOfRecipe(sub, seen, depth + 1)) out.add(g);
        continue;
      }
      const ing = ingredientEntryById(id);
      if (ing?.group && ing.group.startsWith("dlc")) out.add(ing.group);
    }
    return out;
  };

  const wireMatchlist = () => {
    document.querySelectorAll<HTMLInputElement>("[data-mlkey]").forEach((cb) => {
      cb.addEventListener("change", () => {
        const k = cb.dataset.mlkey ?? "";
        if (cb.checked) matchlistKeys.add(k);
        else matchlistKeys.delete(k);
        matchlistDirty = true;
        cb.closest(".rw-ml-card")?.classList.toggle("on", cb.checked);
        const tabsEl = document.getElementById("rw-tabs");
        if (tabsEl) { tabsEl.innerHTML = tabsHtml(); wireTabs(); }
        renderFooter();
      });
    });
    document.getElementById("rw-ml-fill-sel")?.addEventListener("click", () => {
      const dlcs = new Set<string>();
      for (const g of selected) {
        for (const d of dlcGroupsOfRecipe(byGuid.get(g))) dlcs.add(d);
      }
      let added = 0;
      const addedKeys: string[] = [];
      for (const k of dlcs) {
        if (ML_KEYS.includes(k) && !matchlistKeys.has(k)) {
          matchlistKeys.add(k);
          added++;
          addedKeys.push(k);
        }
      }
      matchlistDirty = true;
      setStatus(
        added
          ? `已勾选 ${added} 个 matchlist（${addedKeys.join("、")}，待写回）`
          : "已选菜谱未涉及新的 DLC",
      );
      render();
    });
    document.getElementById("rw-ml-fill-suggest")?.addEventListener("click", () => {
      const miss = (mlSuggestion?.missing ?? []).filter((k) => ML_KEYS.includes(k) && !matchlistKeys.has(k));
      for (const k of miss) matchlistKeys.add(k);
      matchlistDirty = miss.length > 0;
      setStatus(
        miss.length
          ? `已按服务端推断勾选 ${miss.length} 个 matchlist（${miss.join("、")}，待写回）`
          : "没有缺失的 matchlist",
      );
      render();
    });
  };

  const doSaveMatchlist = async () => {
    if (!level?.levelInfoAssetPath) return;
    try {
      const keys = ML_KEYS.filter((k) => matchlistKeys.has(k));
      await saveMatchlists(level.levelInfoAssetPath, keys);
      const prev = level.matchlists ?? [];
      level.matchlists = keys.map((key) => ({ key, guid: prev.find((m) => m.key === key)?.guid ?? "" }));
      matchlistDirty = false;
      setStatus(`Matchlist 已写回（${keys.length} 个）`);
      render();
    } catch (e) {
      setStatus((e as Error).message, false);
    }
  };

  // ---------- 订单顺序 tab（order_seq~/order_seq.json；写回/导出时烘焙进场景） ----------

  // 交互状态：当前组 tab / 添加面板开合、多选临时选择与搜索词；
  // 折叠状态和选中集合放在闭包里，整页重绘后不丢。
  let osActiveGroup = 0;
  let osAddOpen = false;
  let osAddQuery = "";
  const osAddPicked = new Set<string>();
  const osAddCollapsedCats = new Set<string>();
  const osAddCollapsedTypes = new Set<string>();

  // 组配色：组 tab 圆点与出单序列 token 共用，相邻组尽量高对比。
  const OS_GROUP_COLORS = [
    "#60a5fa", "#f59e0b", "#34d399", "#f472b6", "#a78bfa",
    "#22d3ee", "#fb923c", "#a3e635", "#e879f9", "#f87171",
  ];
  const osGroupColor = (gi: number): string =>
    OS_GROUP_COLORS[((gi % OS_GROUP_COLORS.length) + OS_GROUP_COLORS.length) % OS_GROUP_COLORS.length];

  const ensureOrderSeq = (): LevelOrderSequence => {
    if (!orderSeq) orderSeq = { enabled: false, endBehavior: "loop", groups: [] };
    return orderSeq;
  };

  const osRecipeLabel = (guid: string): string => {
    const r = byGuid.get(guid);
    return r ? r.nameZh || r.id : guid.slice(0, 8) + "…";
  };

  /** 与「选择菜谱」同一张完整菜谱卡；缺目录时用同壳占位，避免顺序网格高低不齐。 */
  const osRecipeCardHtml = (guid: string): string => {
    const r = byGuid.get(guid);
    if (r) return rlCardHtml(r, cardOpts(r));
    const label = osRecipeLabel(guid);
    return `<article class="rl-card os-missing-card">
      <div class="rl-product">
        <img src="/icons/_placeholder.png" alt="">
        <div class="rl-prod-name">${escHtml(label)}<span class="rl-prod-en">不在本关菜谱目录</span></div>
        <div class="rl-prod-badges"><span class="rl-badge rl-badge-warn">需修正</span></div>
      </div>
    </article>`;
  };

  /** 菜谱卡片（与选择菜谱同款 rl-card；拖拽排序 + 序号 + ✕ 移除）。 */
  const osCardHtml = (i: number, guid: string): string => {
    const r = byGuid.get(guid);
    const invalid = !r;
    return `<div class="os-card${invalid ? " invalid" : ""}" draggable="true" data-guid="${escHtml(guid)}" data-osi="${i}"`
      + ` title="${escHtml(osRecipeLabel(guid))}${invalid ? "（不在本关菜谱目录，保存前请修正）" : " · 拖拽调整顺序"}">`
      + `<span class="os-card-idx">${i + 1}</span>`
      + `<button type="button" class="os-card-del" data-osi="${i}" draggable="false" title="移除">✕</button>`
      + osRecipeCardHtml(guid)
      + `</div>`;
  };

  /** 组 tab 栏：点击切换 · 拖拽排序 · ✕ 删除；🎲=随机 / →=按序，圆点颜色与序列预览一致。 */
  const osGroupTabsHtml = (seq: LevelOrderSequence): string =>
    `<div class="os-gtabs" id="rw-os-gtabs">`
    + seq.groups
        .map(
          (g, gi) =>
            `<div class="os-gtab${gi === osActiveGroup ? " active" : ""}" draggable="true" data-gi="${gi}"`
            + ` title="点击切换 · 拖拽排序 · ${g.mode === 1 ? `随机${g.batchSize > 0 ? `抽${g.batchSize}道` : "全部出完"}` : "按序出"}">`
            + `<span class="os-gtab-dot" style="background:${osGroupColor(gi)}" aria-hidden="true"></span>`
            + `<span class="os-gtab-tag">${g.mode === 1 ? "🎲" : "→"}</span>组 ${gi + 1}`
            + `<span class="os-gtab-cnt">${g.recipeGuids.length}</span>`
            + `<span class="os-gtab-del" data-gi="${gi}" title="删除该组">✕</span>`
            + `</div>`,
        )
        .join("")
    + `<div class="os-gtab os-gtab-add" id="rw-os-addgroup" title="新增菜单组">＋</div>`
    + `</div>`;

  // ---------- 添加面板：按一级分类 / 二级类型（沙拉再分子组）分组批量选择 ----------

  type OsAddCat = "levelset" | "officialBurger" | "core";
  const OS_ADD_CATS: OsAddCat[] = ["levelset", "officialBurger", "core"];
  const osAddCatOf = (r: RecipeEntry): OsAddCat =>
    r.group === "levelset" ? "levelset" : isOfficialBurger(r) ? "officialBurger" : "core";
  const osAddPool = (): RecipeEntry[] =>
    [...selected].map((g) => byGuid.get(g)).filter((r): r is RecipeEntry => !!r);
  const osAddFilteredPool = (): RecipeEntry[] => {
    const pool = osAddPool();
    const q = osAddQuery.trim().toLowerCase();
    if (!q) return pool;
    return pool.filter(
      (r) => (r.nameZh || "").toLowerCase().includes(q) || r.id.toLowerCase().includes(q),
    );
  };
  const osAddStatsOfItems = (items: RecipeEntry[]): { total: number; picked: number } => {
    const guids = new Set(items.map((r) => r.guid));
    let picked = 0;
    for (const guid of guids) if (osAddPicked.has(guid)) picked++;
    return { total: guids.size, picked };
  };
  const osAddStats = (root: ParentNode): { total: number; picked: number } => {
    const guids = new Set<string>();
    root.querySelectorAll<HTMLElement>(".os-add-item").forEach((item) => {
      const guid = item.dataset.guid ?? "";
      if (guid) guids.add(guid);
    });
    let picked = 0;
    for (const guid of guids) if (osAddPicked.has(guid)) picked++;
    return { total: guids.size, picked };
  };
  const osAddCardHtml = (r: RecipeEntry): string => {
    const picked = osAddPicked.has(r.guid);
    return `<div class="rw-recipe-pick os-add-item${picked ? " picked selected" : ""}" data-guid="${escHtml(r.guid)}" title="${escHtml(r.nameZh || r.id)}（${escHtml(r.id)}）">`
      + osRecipeCardHtml(r.guid)
      + `</div>`;
  };
  const osAddTypeGroupHtml = (cat: OsAddCat, type: string, items: RecipeEntry[], searching: boolean): string => {
    const collapsed = !searching && osAddCollapsedTypes.has(`${cat}:${type}`);
    const stats = osAddStatsOfItems(items);
    const all = stats.total > 0 && stats.picked === stats.total;
    const cards = type === "salad"
      ? groupSalads(items)
          .map(
            ([label, list]) =>
              `<div class="rl-subsection os-add-subsection"><h3 class="rl-subsection-title">${escHtml(label)}<span class="rl-section-count">${list.length}</span></h3><div class="rl-grid">${list.map(osAddCardHtml).join("")}</div></div>`,
          )
          .join("")
      : `<div class="rl-grid">${items.map(osAddCardHtml).join("")}</div>`;
    return `<div class="rw-group${collapsed ? " collapsed" : ""}" data-type="${escHtml(type)}">
      <div class="rw-group-header">
        <span class="rw-group-name">${escHtml(recipeTypeLabel(type))}</span>
        <span class="rw-group-count"><span class="rw-group-sel">${stats.picked}</span>/<span class="rw-group-total">${stats.total}</span></span>
        <button type="button" class="rw-group-select-all${all ? " active" : ""}" title="勾选/取消本组全部可见菜谱">${all ? "取消全选" : "全选"}</button>
      </div>
      ${cards}
    </div>`;
  };
  const osAddCatHtml = (cat: OsAddCat, items: RecipeEntry[], searching: boolean): string => {
    if (!items.length) return "";
    const meta = catMeta[cat];
    const collapsed = !searching && osAddCollapsedCats.has(cat);
    const stats = osAddStatsOfItems(items);
    const all = stats.total > 0 && stats.picked === stats.total;
    const groups = groupRecipesByType(items)
      .map(([type, arr]) => osAddTypeGroupHtml(cat, type, arr, searching))
      .join("");
    return `<div class="rw-cat${collapsed ? " collapsed" : ""}" data-cat="${cat}">
      <div class="rw-cat-header" style="border-color:${meta.color}">
        <span class="rw-cat-title">${meta.emoji} ${meta.label}</span>
        <span class="rw-cat-actions" style="--rw-cat-accent:${meta.color}">
          <span class="rw-cat-count"><span class="rw-cat-sel">${stats.picked}</span>/<span class="rw-cat-total">${stats.total}</span></span>
          <button type="button" class="rw-cat-select-all${all ? " active" : ""}" title="勾选/取消本分类下全部可见菜谱">${all ? "取消本类" : "全选本类"}</button>
        </span>
      </div>
      ${groups}
    </div>`;
  };

  /** 多选添加面板网格（本关已选菜谱池，按分类/类型分组，支持搜索、批量点选）。 */
  const osAddGridHtml = (): string => {
    const pool = osAddFilteredPool();
    if (!pool.length) return '<span class="modal-hint">（无匹配菜谱——先在「选择菜谱」tab 勾选本关菜谱并保存）</span>';
    const searching = osAddQuery.trim().length > 0;
    const byCat: Record<OsAddCat, RecipeEntry[]> = { levelset: [], officialBurger: [], core: [] };
    for (const r of pool) byCat[osAddCatOf(r)].push(r);
    return OS_ADD_CATS.map((cat) => osAddCatHtml(cat, byCat[cat], searching)).join("");
  };

  const osAddConfirmHtml = (): string =>
    `<button type="button" class="modal-btn${osAddPicked.size ? " primary" : ""}" id="rw-os-add-confirm"${osAddPicked.size ? "" : " disabled"}>＋ 添加选中（${osAddPicked.size}）</button>`;

  const osAddPanelHtml = (): string => {
    const pool = osAddPool();
    const visible = osAddFilteredPool();
    const pickedVisible = visible.filter((r) => osAddPicked.has(r.guid)).length;
    const allVisible = visible.length > 0 && pickedVisible === visible.length;
    return `<div class="os-add-panel" id="rw-os-addpanel">`
      + `<div class="os-add-head">`
      + `<div class="os-add-head-copy">`
      + `<span class="os-add-title">从本关菜谱添加</span>`
      + `<span class="modal-hint">点选多道后一次加入，同一道可以重复出现</span>`
      + `</div>`
      + `<div class="os-add-bulk">`
      + `<span class="os-add-picked-count" id="rw-os-add-picked">已选 ${osAddPicked.size} / 共 ${pool.length}</span>`
      + `<button type="button" class="os-chip-btn" id="rw-os-add-all"${visible.length ? "" : " disabled"}>${allVisible ? `取消全选（${visible.length}）` : `全选全部（${visible.length}）`}</button>`
      + `<button type="button" class="os-chip-btn" id="rw-os-add-clear"${osAddPicked.size ? "" : " disabled"}>清空选择</button>`
      + `</div>`
      + `</div>`
      + `<input type="search" id="rw-os-add-search" class="rw-search" value="${escHtml(osAddQuery)}" placeholder="搜索菜谱…" autocomplete="off">`
      + `<div class="os-add-grid rw-list" id="rw-os-add-grid">${osAddGridHtml()}</div>`
      + `<div class="os-add-foot">${osAddConfirmHtml()}</div>`
      + `</div>`;
  };

  /** 当前组面板：模式 / 抽菜数（全部出完=0 或 自定义 N） / 卡片网格 / 添加入口。 */
  const osGroupPanelHtml = (seq: LevelOrderSequence): string => {
    const gi = osActiveGroup;
    const g = seq.groups[gi];
    if (!g) return '<p class="modal-hint">（无组）</p>';
    const batchCustom = g.batchSize > 0;
    return `<div class="os-panel">`
      + `<div class="os-panel-bar">`
      + `<label class="os-mode">模式 <select data-osa="mode">`
      + `<option value="0"${g.mode === 0 ? " selected" : ""}>按序出（列表顺序，可重复）</option>`
      + `<option value="1"${g.mode === 1 ? " selected" : ""}>随机（原版防重复加权）</option>`
      + `</select></label>`
      + (g.mode === 1
          ? `<label class="os-batch">抽菜数 `
            + `<select id="rw-os-batch-mode"><option value="all"${batchCustom ? "" : " selected"}>全部出完（N = 本组数量）</option><option value="custom"${batchCustom ? " selected" : ""}>抽 N 道…</option></select>`
            + (batchCustom ? ` <input type="number" min="1" max="999" value="${g.batchSize}" id="rw-os-batch-n" title="N = 1~999；大于组内菜谱数时重复抽取补足">` : "")
            + `</label>`
          : "")
      + `<button type="button" class="os-chip-btn os-group-del" data-osa="gdel" title="删除该组">✕ 删除组</button>`
      + `</div>`
      + `<div class="os-cards rw-list${g.mode === 1 ? " random" : ""}" id="rw-os-cards">`
      + (g.recipeGuids.length
          ? g.recipeGuids.map((guid, i) => osCardHtml(i, guid)).join("")
          : '<p class="modal-hint os-empty">（空组——点下方按钮添加菜谱）</p>')
      + `</div>`
      + `<div class="os-add-bar">`
      + `<button type="button" class="os-chip-btn" id="rw-os-toggle-add">＋ 添加菜谱${osAddOpen ? " ▴" : " ▾"}</button>`
      + `<span class="modal-hint">${g.mode === 1 ? "随机组出满 N 单换下一组（列表仅决定候选池）" : "按卡片顺序出单，同一菜谱可多次出现"}</span>`
      + `</div>`
      + (osAddOpen ? osAddPanelHtml() : "")
      + `</div>`;
  };

  interface OsPreviewToken {
    gi: number;
    text: string;
    title: string;
  }

  /** 一组在当前方向上的示意 token：最多展示两道菜；随机组只展示抽菜数量。
   *  ordered 倒放时菜序也倒过来（与 OrderSequenceDirector：s_cursor 从尾开始、s_dir 为负一致）。 */
  const osPreviewGroupToken = (gi: number, g: OrderSequenceGroup, dir: 1 | -1): OsPreviewToken => {
    const allNames = g.recipeGuids.map(osRecipeLabel);
    const fullTitle = allNames.length > 12
      ? `${allNames.slice(0, 12).join("、")}…（共 ${allNames.length} 道）`
      : allNames.join("、");
    if (g.mode === 1) {
      const distinct = new Set(g.recipeGuids).size;
      const n = g.batchSize > 0 ? g.batchSize : distinct;
      return {
        gi,
        text: n > 0 ? `🎲 随机 ${n} 道` : "🎲 空组",
        title: `组 ${gi + 1}：随机抽取 ${n} 道${fullTitle ? `（候选：${fullTitle}）` : ""}`,
      };
    }
    const guids = dir < 0 ? [...g.recipeGuids].reverse() : g.recipeGuids;
    if (!guids.length) return { gi, text: "空组", title: `组 ${gi + 1}：空组` };
    const shown = guids.slice(0, 2).map((guid) => escHtml(osRecipeLabel(guid)));
    const more = guids.length - shown.length;
    return {
      gi,
      text: shown.join(" · ") + (more > 0 ? ` +${more}` : ""),
      title: `组 ${gi + 1}：${fullTitle}`,
    };
  };

  /** 序列展开预览。组推进与运行时 AdvanceGroup 相同：钟摆在端点翻转方向后从相邻组继续，
   *  端点组不连播两次（两组即 A B A B…，不是 A B B A）。loop 两轮，stop 一轮，最多 24 项。 */
  const osPreviewTokens = (): { tokens: OsPreviewToken[]; truncated: boolean } => {
    const seq = orderSeq;
    if (!seq || seq.groups.length === 0) return { tokens: [], truncated: false };
    const groups = seq.groups;
    const n = groups.length;
    const all: OsPreviewToken[] = [];
    let gi = 0;
    let dir: 1 | -1 = 1;
    const maxVisits = seq.endBehavior === "stop" ? n : seq.endBehavior === "loop" ? n * 2 : n * 2 + 1;
    for (let visits = 0; visits < maxVisits; visits++) {
      all.push(osPreviewGroupToken(gi, groups[gi], dir));
      let next = gi + dir;
      if (next < 0 || next >= n) {
        if (seq.endBehavior === "pingpong") {
          dir = dir === 1 ? -1 : 1;
          next = gi + dir;
          if (next < 0 || next >= n) next = gi;
        } else if (seq.endBehavior === "loop") {
          dir = 1;
          next = 0;
        } else {
          break;
        }
      }
      gi = next;
    }
    const cap = 24;
    return { tokens: all.slice(0, cap), truncated: all.length > cap };
  };

  const orderSeqTabHtml = (): string => {
    if (!orderSeqLoaded) return '<p class="modal-hint">订单顺序配置加载中…</p>';
    const seq = ensureOrderSeq();
    if (osActiveGroup >= seq.groups.length) osActiveGroup = Math.max(0, seq.groups.length - 1);
    const preview = osPreviewTokens();
    return (orderSeqFailed ? '<p class="modal-hint">订单顺序配置加载失败或旧桥不支持，保留当前编辑内容；未配置时使用空配置，可手动编辑后保存。</p>' : "")
      + `<div class="rw-toolbar os-top">`
      + `<label class="os-enable"><input type="checkbox" id="rw-os-enabled"${seq.enabled ? " checked" : ""}> 启用自定义订单顺序</label>`
      + `<label class="os-end">全部播完后 <select id="rw-os-end">`
      + `<option value="loop"${seq.endBehavior === "loop" ? " selected" : ""}>循环重播</option>`
      + `<option value="pingpong"${seq.endBehavior === "pingpong" ? " selected" : ""}>倒序回放（钟摆 A B C D C B A…）</option>`
      + `<option value="stop"${seq.endBehavior === "stop" ? " selected" : ""}>停止出单</option>`
      + `</select></label>`
      + `<span class="modal-hint">未启用 = 原版加权随机出单</span>`
      + `</div>`
      + (seq.groups.length
          ? osGroupTabsHtml(seq) + osGroupPanelHtml(seq)
          : '<p class="modal-hint">尚未配置菜单组——点击下方按钮创建第一个组。</p>'
            + '<button type="button" class="os-chip-btn" id="rw-os-addgroup">＋ 新增菜单组</button>')
      + (preview.tokens.length
          ? `<div class="os-preview"><div class="os-preview-head">出单序列示意</div><div class="os-preview-flow">`
            + preview.tokens
                .map(
                  (t) =>
                    `<span class="os-preview-token" style="--os-g-color:${osGroupColor(t.gi)}" title="${escHtml(t.title)}">`
                    + `<span class="os-preview-gi">${t.gi + 1}</span>${t.text}</span>`,
                )
                .join('<span class="os-preview-sep">→</span>')
            + (preview.truncated
                ? '<span class="os-preview-sep">→</span><span class="os-preview-token os-preview-more">…</span>'
                : "")
            + `</div></div>`
          : "")
      + `<p class="modal-hint">保存写入 data/&lt;关卡&gt;/order_seq~/；随写回或导出自动烘焙进场景，编辑器 Play / 真机同路径生效。</p>`;
  };

  /** 通用拖拽（burgerMaker 范式：不依赖 drop 事件——dragover 实时换位 DOM，dragend
   *  按 DOM 现有顺序回写并重绘；嵌套按钮结构下 drop 经常不触发）。 */
  const wireOsDrag = (list: HTMLElement, itemSel: string, commit: () => void): void => {
    let dragEl: HTMLElement | null = null;
    list.querySelectorAll<HTMLElement>(itemSel).forEach((el) => {
      el.addEventListener("dragstart", (e) => {
        dragEl = el;
        el.classList.add("dragging");
        const dt = (e as DragEvent).dataTransfer;
        if (dt) {
          dt.effectAllowed = "move";
          dt.setData("text/plain", el.dataset.guid ?? el.dataset.gi ?? ""); // Firefox 必须 setData
        }
      });
      el.addEventListener("dragend", () => {
        el.classList.remove("dragging");
        dragEl = null;
        commit();
      });
      el.addEventListener("dragover", (e) => {
        e.preventDefault();
        if (!dragEl || dragEl === el) return;
        const rect = el.getBoundingClientRect();
        const ev = e as DragEvent;
        // 完整菜谱卡会换行：离中心更远的那一轴决定插到前面还是后面。
        const nx = (ev.clientX - rect.left) / Math.max(rect.width, 1) - 0.5;
        const ny = (ev.clientY - rect.top) / Math.max(rect.height, 1) - 0.5;
        const before = Math.abs(ny) > Math.abs(nx) ? ny < 0 : nx < 0;
        const anchor = before ? el : el.nextSibling;
        if (anchor === dragEl) return;
        list.insertBefore(dragEl, anchor);
      });
    });
  };

  const commitOsCards = (): void => {
    const seq = ensureOrderSeq();
    const g = seq.groups[osActiveGroup];
    const cardsEl = document.getElementById("rw-os-cards");
    if (!g || !cardsEl) return;
    const order = Array.from(cardsEl.querySelectorAll<HTMLElement>(".os-card")).map((c) => c.dataset.guid ?? "");
    if (order.length !== g.recipeGuids.length) return;
    if (order.join("\u0000") === g.recipeGuids.join("\u0000")) return;
    g.recipeGuids = order;
    orderSeqDirty = true;
    render({ preserveScroll: true }); // 序号 / 预览 / tab 计数同步
  };

  const commitOsGroups = (dragGi: number): void => {
    const seq = ensureOrderSeq();
    const tabsEl = document.getElementById("rw-os-gtabs");
    if (!tabsEl) return;
    const order = Array.from(tabsEl.querySelectorAll<HTMLElement>(".os-gtab[data-gi]")).map((t) =>
      Number(t.dataset.gi),
    );
    if (order.length !== seq.groups.length) return;
    const next = order.map((i) => seq.groups[i]);
    if (next.some((x) => x == null)) return;
    seq.groups = next;
    const at = order.indexOf(dragGi);
    osActiveGroup = at >= 0 ? at : Math.min(osActiveGroup, next.length - 1);
    orderSeqDirty = true;
    render({ preserveScroll: true });
  };

  /** 添加面板条目点选（局部刷新选中态/计数，不整页重绘）。 */
  const wireOsAddItems = (): void => {
    document.querySelectorAll<HTMLElement>("#rw-os-add-grid .os-add-item").forEach((item) => {
      item.addEventListener("click", () => {
        const guid = item.dataset.guid ?? "";
        if (!guid) return;
        if (osAddPicked.has(guid)) osAddPicked.delete(guid);
        else osAddPicked.add(guid);
        syncOsAddBulkUi();
      });
    });
  };

  const wireOsAddConfirm = (): void => {
    document.getElementById("rw-os-add-confirm")?.addEventListener("click", () => {
      const g = ensureOrderSeq().groups[osActiveGroup];
      if (!g || !osAddPicked.size) return;
      for (const guid of osAddPicked) g.recipeGuids.push(guid);
      osAddOpen = false;
      osAddPicked.clear();
      orderSeqDirty = true;
      render({ preserveScroll: true });
    });
  };

  /** 批量选择后只同步选中态、计数与按钮文案，保持搜索框焦点和滚动位置。 */
  const syncOsAddBulkUi = (): void => {
    const grid = document.getElementById("rw-os-add-grid");
    if (!grid) return;
    grid.querySelectorAll<HTMLElement>(".os-add-item").forEach((item) => {
      const on = osAddPicked.has(item.dataset.guid ?? "");
      item.classList.toggle("picked", on);
      item.classList.toggle("selected", on);
    });
    const updateBulk = (
      btn: Element | null,
      stats: { total: number; picked: number },
      label: (all: boolean, total: number) => string,
    ): void => {
      if (!(btn instanceof HTMLButtonElement)) return;
      const all = stats.total > 0 && stats.picked === stats.total;
      btn.textContent = label(all, stats.total);
      btn.disabled = stats.total === 0;
      btn.classList.toggle("active", all);
    };
    grid.querySelectorAll<HTMLElement>(".rw-cat").forEach((cat) => {
      const stats = osAddStats(cat);
      const sel = cat.querySelector<HTMLElement>(".rw-cat-sel");
      if (sel) sel.textContent = String(stats.picked);
      const total = cat.querySelector<HTMLElement>(".rw-cat-total");
      if (total) total.textContent = String(stats.total);
      updateBulk(cat.querySelector(".rw-cat-select-all"), stats, (all) => (all ? "取消本类" : "全选本类"));
    });
    grid.querySelectorAll<HTMLElement>(".rw-group").forEach((grp) => {
      const stats = osAddStats(grp);
      const sel = grp.querySelector<HTMLElement>(".rw-group-sel");
      if (sel) sel.textContent = String(stats.picked);
      const total = grp.querySelector<HTMLElement>(".rw-group-total");
      if (total) total.textContent = String(stats.total);
      updateBulk(grp.querySelector(".rw-group-select-all"), stats, (all) => (all ? "取消全选" : "全选"));
    });
    const allStats = osAddStats(grid);
    updateBulk(
      document.getElementById("rw-os-add-all"),
      allStats,
      (all, total) => (all ? `取消全选（${total}）` : `全选全部（${total}）`),
    );
    const pickedEl = document.getElementById("rw-os-add-picked");
    if (pickedEl) pickedEl.textContent = `已选 ${osAddPicked.size} / 共 ${osAddPool().length}`;
    const clearBtn = document.getElementById("rw-os-add-clear");
    if (clearBtn instanceof HTMLButtonElement) clearBtn.disabled = osAddPicked.size === 0;
    const confirmBtn = document.getElementById("rw-os-add-confirm");
    if (confirmBtn) confirmBtn.outerHTML = osAddConfirmHtml();
    wireOsAddConfirm();
  };

  /** 全选/取消全选一个分组（可见卡片范围）。 */
  const toggleOsAddBulk = (root: ParentNode): void => {
    const { total, picked } = osAddStats(root);
    if (!total) return;
    const check = picked < total;
    root.querySelectorAll<HTMLElement>(".os-add-item").forEach((item) => {
      const guid = item.dataset.guid ?? "";
      if (!guid) return;
      if (check) osAddPicked.add(guid);
      else osAddPicked.delete(guid);
    });
    syncOsAddBulkUi();
  };

  /** 添加面板网格接线：条目点选、分类/类型折叠、分组批量选择。 */
  const wireOsAddGrid = (): void => {
    wireOsAddItems();
    document.querySelectorAll<HTMLElement>("#rw-os-add-grid .rw-cat-header").forEach((hdr) => {
      hdr.addEventListener("click", (e) => {
        if ((e.target as HTMLElement).closest("button")) return;
        const cat = hdr.closest<HTMLElement>(".rw-cat");
        const key = cat?.dataset.cat ?? "";
        if (!key) return;
        if (osAddCollapsedCats.has(key)) osAddCollapsedCats.delete(key);
        else osAddCollapsedCats.add(key);
        cat?.classList.toggle("collapsed", osAddCollapsedCats.has(key));
      });
    });
    document.querySelectorAll<HTMLElement>("#rw-os-add-grid .rw-group-header").forEach((hdr) => {
      hdr.addEventListener("click", (e) => {
        if ((e.target as HTMLElement).closest("button")) return;
        const grp = hdr.closest<HTMLElement>(".rw-group");
        const cat = grp?.closest<HTMLElement>(".rw-cat")?.dataset.cat ?? "";
        const key = `${cat}:${grp?.dataset.type ?? ""}`;
        if (osAddCollapsedTypes.has(key)) osAddCollapsedTypes.delete(key);
        else osAddCollapsedTypes.add(key);
        grp?.classList.toggle("collapsed", osAddCollapsedTypes.has(key));
      });
    });
    document.querySelectorAll<HTMLButtonElement>("#rw-os-add-grid .rw-cat-select-all").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const cat = btn.closest<HTMLElement>(".rw-cat");
        if (cat) toggleOsAddBulk(cat);
      });
    });
    document.querySelectorAll<HTMLButtonElement>("#rw-os-add-grid .rw-group-select-all").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const grp = btn.closest<HTMLElement>(".rw-group");
        if (grp) toggleOsAddBulk(grp);
      });
    });
    syncOsAddBulkUi();
  };

  /** 添加面板顶部全局按钮（整页重绘时重挂一次）。 */
  const wireOsAddPanel = (): void => {
    document.getElementById("rw-os-add-all")?.addEventListener("click", () => {
      const grid = document.getElementById("rw-os-add-grid");
      if (grid) toggleOsAddBulk(grid);
    });
    document.getElementById("rw-os-add-clear")?.addEventListener("click", () => {
      osAddPicked.clear();
      syncOsAddBulkUi();
    });
  };

  /** 添加面板局部刷新：只重建网格（搜索框保持焦点）。 */
  const refreshOsAddGrid = (): void => {
    const grid = document.getElementById("rw-os-add-grid");
    if (grid) {
      grid.innerHTML = osAddGridHtml();
      grid.scrollTop = 0;
    }
    wireOsAddGrid();
  };

  /** 删除菜单组：非空组二次确认，避免误删已配置的整组菜谱。 */
  const deleteOsGroup = (gi: number): void => {
    const seq = ensureOrderSeq();
    const g = seq.groups[gi];
    if (!g) return;
    if (
      g.recipeGuids.length > 0 &&
      !window.confirm(`删除组 ${gi + 1}？组内 ${g.recipeGuids.length} 道菜将一并移除。`)
    ) {
      return;
    }
    const wasActive = gi === osActiveGroup;
    seq.groups.splice(gi, 1);
    if (gi < osActiveGroup) osActiveGroup -= 1;
    if (osActiveGroup >= seq.groups.length) osActiveGroup = Math.max(0, seq.groups.length - 1);
    if (wasActive || seq.groups.length === 0) {
      osAddOpen = false;
      osAddPicked.clear();
    }
    orderSeqDirty = true;
    render({ preserveScroll: true });
  };

  const wireOrderSeq = () => {
    if (!orderSeqLoaded) return;
    document.getElementById("rw-os-enabled")?.addEventListener("change", (e) => {
      ensureOrderSeq().enabled = (e.target as HTMLInputElement).checked;
      orderSeqDirty = true;
      render({ preserveScroll: true });
    });
    document.getElementById("rw-os-end")?.addEventListener("change", (e) => {
      ensureOrderSeq().endBehavior = (e.target as HTMLSelectElement).value as LevelOrderSequence["endBehavior"];
      orderSeqDirty = true;
      render({ preserveScroll: true });
    });
    document.getElementById("rw-os-addgroup")?.addEventListener("click", () => {
      ensureOrderSeq().groups.push({ mode: 0, batchSize: 0, recipeGuids: [] });
      osActiveGroup = ensureOrderSeq().groups.length - 1;
      osAddOpen = true; // 新组直接展开添加面板
      osAddPicked.clear();
      orderSeqDirty = true;
      render({ preserveScroll: true });
      requestAnimationFrame(() => {
        document.querySelector(".os-panel")?.scrollIntoView({ block: "nearest", behavior: "smooth" });
      });
    });

    const seq = ensureOrderSeq();
    const g = seq.groups[osActiveGroup];
    if (!g) return;

    // 组 tab：点击切换 / ✕ 删除（✕ 命中时不当切换处理）
    document.querySelectorAll<HTMLElement>("#rw-os-gtabs .os-gtab[data-gi]").forEach((tab) => {
      tab.addEventListener("click", (e) => {
        if ((e.target as HTMLElement).closest(".os-gtab-del")) {
          deleteOsGroup(Number(tab.dataset.gi));
          return;
        }
        osActiveGroup = Number(tab.dataset.gi);
        osAddOpen = false;
        osAddPicked.clear();
        render({ preserveScroll: true });
      });
    });
    const tabsEl = document.getElementById("rw-os-gtabs");
    if (tabsEl) {
      let dragTabGi = -1;
      tabsEl.querySelectorAll<HTMLElement>(".os-gtab[data-gi]").forEach((el) => {
        el.addEventListener("dragstart", () => {
          dragTabGi = Number(el.dataset.gi);
        });
      });
      wireOsDrag(tabsEl, ".os-gtab[data-gi]", () => commitOsGroups(dragTabGi));
    }

    // 面板工具条：模式 / 抽菜数 / 删除组
    document.querySelector<HTMLElement>('[data-osa="mode"]')?.addEventListener("change", (e) => {
      g.mode = (e.target as HTMLSelectElement).value === "1" ? 1 : 0;
      orderSeqDirty = true;
      render({ preserveScroll: true });
    });
    document.querySelector<HTMLElement>('[data-osa="gdel"]')?.addEventListener("click", () => {
      deleteOsGroup(osActiveGroup);
    });
    document.getElementById("rw-os-batch-mode")?.addEventListener("change", (e) => {
      g.batchSize = (e.target as HTMLSelectElement).value === "custom" ? Math.max(1, g.batchSize || 3) : 0;
      orderSeqDirty = true;
      render({ preserveScroll: true });
    });
    document.getElementById("rw-os-batch-n")?.addEventListener("change", (e) => {
      g.batchSize = Math.max(1, Math.min(999, parseInt((e.target as HTMLInputElement).value || "0", 10) || 1));
      (e.target as HTMLInputElement).value = String(g.batchSize);
      orderSeqDirty = true;
      render({ preserveScroll: true }); // tab 标签（抽 N 道）与预览同步
    });

    // 菜谱卡片：移除 / 拖拽排序
    document.querySelectorAll<HTMLElement>("#rw-os-cards .os-card-del").forEach((btn) => {
      btn.addEventListener("click", () => {
        const i = Number(btn.dataset.osi);
        g.recipeGuids.splice(i, 1);
        orderSeqDirty = true;
        render({ preserveScroll: true });
      });
    });
    const cardsEl = document.getElementById("rw-os-cards");
    if (cardsEl) wireOsDrag(cardsEl, ".os-card", commitOsCards);

    // 多选添加面板：开合 / 搜索（局部刷新保焦点）/ 点选 / 确认
    document.getElementById("rw-os-toggle-add")?.addEventListener("click", () => {
      osAddOpen = !osAddOpen;
      osAddPicked.clear();
      render({ preserveScroll: true });
    });
    const addSearch = document.getElementById("rw-os-add-search") as HTMLInputElement | null;
    addSearch?.addEventListener("input", () => {
      osAddQuery = addSearch.value;
      refreshOsAddGrid();
    });
    wireOsAddPanel();
    wireOsAddGrid();
  };

  const doSaveOrderSeq = async () => {
    if (!level?.levelInfoAssetPath || !orderSeqLoaded) return;
    const seq = ensureOrderSeq();
    if (seq.enabled) {
      if (seq.groups.length === 0) { setStatus("启用订单顺序至少需要 1 个菜单组", false); return; }
      for (let i = 0; i < seq.groups.length; i++) {
        if (seq.groups[i].recipeGuids.length === 0) {
          setStatus(`第 ${i + 1} 组至少需要 1 道菜谱`, false);
          return;
        }
      }
    }
    try {
      await saveLevelOrderSequence(level.levelInfoAssetPath, seq);
      orderSeqDirty = false;
      setStatus(
        seq.enabled
          ? `订单顺序已保存（${seq.groups.length} 组）——写回本关或导出关卡集后生效`
          : "订单顺序已保存（未启用 = 原版随机出单）",
      );
      render({ preserveScroll: true });
    } catch (e) {
      setStatus((e as Error).message, false);
    }
  };

  openModal(
    menu ? escHtml(menu.title) : `菜谱${hasScene && level ? " · " + (level.levelName || "未命名") : ""}`,
    `<div class="rw-tabs" id="rw-tabs">${tabsHtml()}</div>
     <div class="rw-content" id="rw-content"></div>`,
    `<div class="rw-footer" id="rw-footer"></div>`
  );
  document.querySelector(".modal-panel")?.classList.add("wide", "rw-recipes");
  dialogContent = document.getElementById("rw-content");

  render();
}
