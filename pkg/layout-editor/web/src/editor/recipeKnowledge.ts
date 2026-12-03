import { S } from "./state";
import { VARIANT_TO_BASE } from "./itemVariants";
import type { RecipeEntry } from "../types";
import { crateIngredientId, FLOUR_INGREDIENTS, EGG_INGREDIENTS, isCookStepLike } from "../recipeGroups";
import { CHOP_INGREDIENT_PATTERN, CHOP_WHOLE_IDS } from "../autoScoreKnowledge";
import { fetchRecipeCatalog } from "../api";
import { fetchLevelRecipeUsage } from "../levelRecipeUsage";
import { ingredientCategoryOf, visibleRecipes } from "../ingredientLabels";

/** 可作为锅具 allowedIngredientSOs 的中间产物节点（score≤0，非 optional 组装定义）。 */
export function isUtensilIntermediateRecipe(r: RecipeEntry): boolean {
  if ((r.score ?? 0) > 0) return false;
  if (r.optionalKind === "burger" || r.optionalKind === "pizza" || r.optionalKind === "sandwich") return false;
  if (r.id === "OptionalBurger" || /burgerassembly/i.test(r.id)) return false;
  return !!(r.intermediate || r.isCustom);
}

/** 从菜谱目录提取可手动/自动填入锅具的中间产物列表（去重展示层）。 */
export function utensilIntermediateRecipes(recipes: RecipeEntry[]): RecipeEntry[] {
  return visibleRecipes(recipes.filter(isUtensilIntermediateRecipe));
}

/** 直接组成里带烹饪步骤的子菜谱：叶食材 id → 子菜谱 id（炒饭煮米、煎肉排等）。 */
function cookedCompositionLeafMap(
  r: RecipeEntry,
  interById: Map<string, RecipeEntry>,
  isMixSub: (x: RecipeEntry) => boolean
): Map<string, string> {
  const map = new Map<string, string>();
  for (const cid of r.compositionIds ?? []) {
    const sub = interById.get(cid);
    if (!sub || isMixSub(sub) || !isCookStepLike(sub.cookingStep)) continue;
    for (const leaf of sub.ingredients ?? []) map.set(leaf, sub.id);
  }
  return map;
}

/** 中间产物菜谱 → 食材分类（用于选择器分类 chips 与过滤）。 */
export function recipeCategoryOf(r: RecipeEntry): string {
  const fromId = ingredientCategoryOf(r.id);
  if (fromId !== "other") return fromId;
  for (const ing of r.ingredients ?? []) {
    const c = ingredientCategoryOf(ing);
    if (c !== "other") return c;
  }
  return "other";
}

export const STEP_UTENSILS: Record<string, string[]> = {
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
  // 蛋糕模具没有独立道具：游戏里面糊就是在搅拌碗里搅拌后连碗进烤箱
  // （utensil_cake_tin_01 从未进素材库，此前会报「不在道具目录中」幽灵 id 警告）
  OvenCakeTin: ["Oven", "MixerBowl"],
};

export const CHOPPABLE_INGREDIENTS = new Set([
  "LettuceSO",
  "TomatoSO",
  "OnionSO",
  "CarrotSO",
  "CucumberSO",
  "MushroomSO",
  // DLC 可切食材（青菜/洋葱(DLC8)：dlc04 火锅青菜、dlc08 洋葱圈的前置；
  // dlc10_bokchoy 经 NODE_INGREDIENT_SOURCES 已归并为 bokchoy）
  "bokchoy",
  "dlc08_onion",
]);

/** 需切菜台处理的食材（已切好的变体不算）。 */
export function ingredientNeedsChopCounter(id: string): boolean {
  if (CHOP_INGREDIENT_PATTERN.test(id)) return false;
  return CHOP_WHOLE_IDS.has(id) || CHOPPABLE_INGREDIENTS.has(id);
}

/** 面粉/蛋家族：唯一数据源在 recipeGroups.ts（分组算法与填充算法共用同一份清单）。 */
export { FLOUR_INGREDIENTS, EGG_INGREDIENTS };

/** 装盘容器 id → 对应的容器堆道具 id（PlatingStep → CleanPlateStack 类）。
 *  关卡菜谱分析区据此推荐盘子堆/杯子堆。 */
export const PLATING_STACK_BY_STEP: Record<string, string> = {
  Plate: "CleanPlateStack",
  Glass: "CleanGlassStack",
  Mug: "cleanmugstack",
};

/** 需要的容器堆：盘子堆默认；含玻璃杯装盘的菜谱时额外要求杯子堆。 */
export function requiredPlateStacks(platingSteps: Iterable<string>): string[] {
  const set = new Set<string>(["CleanPlateStack"]);
  for (const p of platingSteps) {
    const stack = PLATING_STACK_BY_STEP[p];
    if (stack) set.add(stack);
  }
  return [...set];
}

export const PLATE_CLEANUP: { dirty: string; sink: string; ret: string }[] = [
  { dirty: "dirtyplatestack", sink: "Sink", ret: "PlateReturn" },
];
export const GLASS_CLEANUP: { dirty: string; sink: string; ret: string }[] = [
  { dirty: "dlc11_dirtyglassstack", sink: "SinkGlass", ret: "GlassReturn" },
];
export const MUG_CLEANUP: { dirty: string; sink: string; ret: string }[] = [
  // 马克杯套装（写回时后端自动补挂 stub，dlc09 皮肤可用）
  { dirty: "dirtymugstack", sink: "workstation_sink_mug_01_wood", ret: "workstation_mug_return" },
];
export const TEACUP_CLEANUP: { dirty: string; sink: string; ret: string }[] = [
  // 茶杯套装（commonW5 本地化 AYCE 资源）：洗茶杯水槽 + 茶杯回收台；
  // 脏茶杯堆由回收台在游戏内生成，不纳入自动填充
  { dirty: "web_teacup_stack_dirty", sink: "web_sink_teacup", ret: "web_teacup_return" },
];
export const TRAY_CLEANUP: { dirty: string; sink: string; ret: string }[] = [
  // 餐盘套装：普通水槽洗不了餐盘，必须洗餐盘水槽（dlc08 马戏团）+ 餐盘回收台
  { dirty: "dlc08_dirtytraystack", sink: "dlc08_workstation_01_tray_sink_circus", ret: "dlc08_workstation_tray_return" },
];

/** 奶油喷罐道具 id（仅识别用：场景里任一款在场都算已有喷罐）。 */
export const CREAM_SPRAY_IDS = ["utensil_ingredient_spray_01", "dlc09_utensil_ingredient_spray"];
/** 自动填充默认放置的奶油喷罐：DLC3 版（dlc09 版不自动填充，且其 m_OrderPrefab
 *  原版数据即损坏——由 LayoutEditorIngredientSprayPatch 在 Play 期补齐的是 dlc03 版路径）。 */
export const CREAM_SPRAY_DEFAULT_ID = "utensil_ingredient_spray_01";
/** 奶油喷罐可喷出的发泡奶油食材 id（含 common03 正式版新 id DLC03_WhippedCream）。 */
export const CREAM_INGREDIENT_IDS = ["whippedcream", "dlc09_whippedcream", "DLC03_WhippedCream"];

/** 识别需要奶油喷罐的菜谱：仅按「食材含发泡奶油」判定。
 *  冰淇淋汽水/冰淇淋的奶+冰+口味走搅拌机（Blender），不需要喷罐。 */
export function recipeNeedsCreamSpray(r: RecipeEntry): boolean {
  const ings = r.ingredients ?? [];
  return ings.some((i) => CREAM_INGREDIENT_IDS.includes(i));
}

/** 汽水机（DLC11 饮料机）道具 id：冰淇淋汽水的汽水从这里取（放置形态 + 开关联动循环切换）。 */
export const SODA_MACHINE_IDS = ["dlc11_drink_dispenser"];
/** 汽水机可输出的汽水食材 id（node 型，无实体 prefab，不能进食材箱）。
 *  含 common03 正式版新 id（DLC11_OrangeSoda/DLC11_RootBeer）。 */
export const SODA_MACHINE_INGREDIENT_IDS = ["orangesoda", "rootbeer", "DLC11_OrangeSoda", "DLC11_RootBeer"];

/** 饮料机（DLC8）道具 id：套餐的饮料从这里取（放置形态 + 开关联动循环切换）。 */
export const DRINK_MACHINE_IDS = ["dlc08_drink_machine"];
/** 饮料机可输出的饮料食材 id（含 common03 正式版新 id DLC08_Drink01/02/03）。 */
export const DRINK_MACHINE_INGREDIENT_IDS = ["drink01", "drink02", "drink03", "DLC08_Drink01", "DLC08_Drink02", "DLC08_Drink03"];

/** 识别需要汽水机的菜谱：食材含汽水（橙味汽水/沙士汽水）。
 *  汽水是 node 型食材，运行时只能由汽水机产出 —— 不建食材箱。 */
export function recipeNeedsSodaMachine(r: RecipeEntry): boolean {
  return (r.ingredients ?? []).some((i) => SODA_MACHINE_INGREDIENT_IDS.includes(i));
}

/** 识别需要饮料机（DLC8）的菜谱：食材含饮料（套餐）。 */
export function recipeNeedsDrinkMachine(r: RecipeEntry): boolean {
  return (r.ingredients ?? []).some((i) => DRINK_MACHINE_INGREDIENT_IDS.includes(i));
}

/** 酱料机道具 id：dlc08 马戏团酱料机 + dlc11 夏季换皮（各自只出本 dlc 酱料）。 */
export const CONDIMENT_MACHINE_IDS = ["dlc08_condiment_dispenser", "dlc11_condiment_dispenser"];
/** 酱料食材 id（node 型，只能由酱料机产出）：dlc08 番茄酱/芥末酱 + dlc11 换皮
 *  （含 common03 正式版新 id DLC08_Ketchup/DLC08_Mustard）。 */
export const CONDIMENT_MACHINE_INGREDIENT_IDS = ["ketchup", "mustard", "DLC08_Ketchup", "DLC08_Mustard", "dlc11_ketchup", "dlc11_mustard"];
/** 酱料食材 → 所属酱料机 prefab id（dlc11 换皮酱料只认 dlc11 机器，其余归 dlc08）。 */
export function condimentMachineForIngredient(id: string): string | null {
  if (id === "dlc11_ketchup" || id === "dlc11_mustard") return "dlc11_condiment_dispenser";
  if (CONDIMENT_MACHINE_INGREDIENT_IDS.includes(id)) return "dlc08_condiment_dispenser";
  return null;
}
/** 识别需要酱料机的菜谱：食材含酱料（热狗的番茄酱/芥末酱等，node 型，只能酱料机产出）。 */
export function recipeNeedsCondimentMachine(r: RecipeEntry): boolean {
  return (r.ingredients ?? []).some((i) => CONDIMENT_MACHINE_INGREDIENT_IDS.includes(i));
}

/** 特殊分配器（饮料机 / 汽水饮料机 / 两代酱料机）prefab id → 可输出食材 id 清单。
 *  非特殊分配器返回 null（普通食材箱 = 全食材可选）。
 *
 *  ⚠ 这是**唯一**一份分配器白名单（SSOT）：直接复用上面三组「新旧双 id」清单。
 *  历史教训（2026-09-15 修）：stubControls 曾另存一份只写 common03 正式版 id 的
 *  白名单（DLC08_Drink01/DLC08_Ketchup/DLC11_OrangeSoda…），而 2026-09-10 起后端
 *  LayoutEditorCatalogApi.IngredientCatalogId 改为取小写 prefabName（→ drink01 /
 *  ketchup / orangesoda），白名单与目录 id 全部错开，交集为空 —— 酱料机/饮料机/
 *  汽水机的选择弹窗变成空列表，组合也配不上默认输出。新增分配器一律在此登记。 */
export function dispenserIngredientIds(prefabId: string): string[] | null {
  if (!prefabId) return null;
  if (DRINK_MACHINE_IDS.includes(prefabId)) return DRINK_MACHINE_INGREDIENT_IDS;
  if (SODA_MACHINE_IDS.includes(prefabId)) return SODA_MACHINE_INGREDIENT_IDS;
  if (CONDIMENT_MACHINE_IDS.includes(prefabId)) {
    // dlc11 换皮酱料只认 dlc11 机器，其余归 dlc08
    return CONDIMENT_MACHINE_INGREDIENT_IDS.filter((id) => condimentMachineForIngredient(id) === prefabId);
  }
  return null;
}

/** 全部特殊分配器 prefab id（自检 / 遍历用）。 */
export function allDispenserPrefabIds(): string[] {
  return [...DRINK_MACHINE_IDS, ...SODA_MACHINE_IDS, ...CONDIMENT_MACHINE_IDS];
}

export function recipeNeedsMug(r: RecipeEntry): boolean {
  // 官方热可可按类型；自定义菜谱按所选装盘容器（装盘容器下拉含马克杯）
  return (r.type ?? "") === "hotchocolate" || (r.platingStep ?? "") === "Mug";
}

/** 奶茶类（热水器烧水；热水由 HotWaterSO 节点产出，不是食材箱）。 */
export function recipeNeedsKettle(r: RecipeEntry): boolean {
  const type = (r.type ?? "").toLowerCase();
  if (type === "milktea" || type === "milk_tea") return true;
  if ((r.id ?? "").startsWith("Web_MilkTea_")) return true;
  return (r.ingredients ?? []).includes("HotWaterSO");
}

/** 拼盘/套餐类（餐盘组装装盘）：水果拼盘 + 马戏团套餐。成品放餐盘（tray）
 *  而非普通盘子——普通水槽洗不了餐盘，需要洗餐盘水槽 + 餐盘回收台。 */
export function recipeNeedsTray(r: RecipeEntry): boolean {
  const t = r.type ?? "";
  return t === "fruitplatter" || t === "mealdeal";
}

export function recipeNeedsGlass(r: RecipeEntry): boolean {
  const t = r.type ?? "";
  return t === "float" || t === "icecream" || t === "smoothie";
}

/** 每族「重复 DLC 换皮」默认屏蔽的来源组：只保留族内首选 DLC 一版，避免菜单里出现
 *  同一道菜的多个 DLC 皮肤（换皮菜品规格一致，重复上架无意义）。
 *  2026-09-03 common03 正式版换名后各族的唯一家：火锅=dlc04（旧 dlc10 资产已消失，
 *  原「保留 dlc10 屏蔽 dlc04」会把火锅整族屏蔽——已修正）、热可可=dlc03、
 *  烤肉=dlc07、布丁=dlc03、果盘=dlc04、热狗=dlc08；屏蔽项留作对应旧组资产回归时使用。 */
export const DUPLICATE_DLC_BLOCK: Record<string, string[]> = {
  hotdog: ["dlc11"],
  hotchocolate: ["dlc09"],
  hotpot: [],
  roast: ["dlc09"],
  pudding: ["dlc09"],
  fruitplatter: ["dlc13"],
};

/** 该菜谱是否属于「默认屏蔽的重复 DLC」来源组。 */
export function isRecipeDlcBlocked(r: RecipeEntry): boolean {
  const blocked = DUPLICATE_DLC_BLOCK[r.type ?? ""];
  if (!blocked) return false;
  return blocked.includes(r.group ?? "");
}

/** DLC 换皮/变体 → 功能等价的基础道具 id：场景里放了变体即视为具备基础功能
 *  （如放了 dlc09_oven 就算有了 Oven），供自动填充/缺失分析使用。
 *  唯一数据源见 itemVariants.ts（调色板合并与右键换肤同源）。 */
/** 功能等价 → 基础道具（设备需求归一化）。与 VARIANT_TO_BASE 分离：
 *  可移动火锅（载具锅）与静态大锅功能等价（场景里放了任一款即视为「已有火锅」），
 *  但它不是换肤变体——palette 需独立出卡（2026-09-03 Web 火锅双轨）。 */
export const FUNCTIONAL_BASE: Record<string, string> = {
  ...VARIANT_TO_BASE,
  web_utensil_large_pot_01_pushable: "web_utensil_large_pot_01",
};

/** 把一个 prefab id 归一化为其功能基础 id（变体→基础；非变体→自身）。 */
export function functionalBaseId(id: string): string {
  return FUNCTIONAL_BASE[id] ?? id;
}

export const INTERMEDIATE_ASSIGN: Record<string, Record<string, string[]>> = {
  pancake: { "FryPan": ["MixedFlourEggStrawberry", "MixedFlourEggBlueberry"], "MixerBowl": ["MixedFlourEggStrawberry", "MixedFlourEggBlueberry"] },
  pancake_strawberry: { "FryPan": ["MixedFlourEggStrawberry"], "MixerBowl": ["MixedFlourEggStrawberry"] },
  pancake_blueberry: { "FryPan": ["MixedFlourEggBlueberry"], "MixerBowl": ["MixedFlourEggBlueberry"] },
  burger: { "FryPan": ["FriedMeat"] },
  fry_chips: { "FrierBasket": ["FriedPotato"] },
  fry_fish: { "FrierBasket": ["FriedFish"] },
  // 月饼：搅拌面糊（半成品）→ 搅拌碗（烤箱为工作站，不分配食材）
  moonpie: {
    "MixerBowl": [
      "DLC13_mixedfloureggchocolate",
      "DLC13_mixedfloureggchocolatestrawberry",
      "DLC13_mixedfloureggstrawberries",
      "DLC13_mixedfloureggwatermelon",
    ],
  },
};

export function intermediateKeysForRecipe(r: RecipeEntry): string[] {
  const keys = new Set<string>();
  const id = r.id ?? "";
  const type = r.type ?? "";
  const ings = r.ingredients ?? [];
  const step = r.cookingStep ?? "";

  // 面糊（半成品）→ 煎锅 + 搅拌碗
  const isPancake = type === "pancake" || id.includes("Pancake") || id === "Cake_Chocolate_SO" || id === "Cake_Plain_SO";
  if (isPancake) {
    const strawberry = ings.includes("PancakeStrawberry") || id.includes("Strawberry");
    const blueberry = ings.includes("Blueberry") || id.includes("Blueberry");
    if (strawberry) keys.add("pancake_strawberry");
    if (blueberry) keys.add("pancake_blueberry");
    if (!strawberry && !blueberry) keys.add("pancake");
  }
  // 肉排 → 煎锅
  if (type === "burger" || id.startsWith("Burger_") || (step === "FryingPan" && ings.includes("MeatSO"))) {
    keys.add("burger");
  }
  // 炸薯条 / 炸鱼排 → 炸锅（炸篮）
  const isFry = type === "fry" || step === "DeepFatFryer" || id.startsWith("Fry_");
  if (isFry) {
    if (ings.includes("PotatoSO") || id === "Fry_Chips_SO" || id === "Fry_All_SO") keys.add("fry_chips");
    if (ings.includes("FishSO") || id.includes("Fish")) keys.add("fry_fish");
  }
  // 月饼：食材即搅拌面糊半成品 → 搅拌碗
  if (type === "moonpie" || id.includes("moonpie")) keys.add("moonpie");
  return [...keys];
}

export const STEP_CONTAINER: Record<string, string> = {
  FryingPan: "FryPan",
  MixingBowl: "MixerBowl",
  DeepFatFryer: "FrierBasket",
  Pot: "Pot",
  Steamer: "Steamer",
  GriddlePan: "GriddlePan",
  KebabSkewer: "Skewer",
  ToastingFork: "ToastingFork",
  Mixer: "MixerBowl",
  Blender: "BlenderCup",
  // 火锅：食材装进大锅（叠放在地面灶台上）
  HotPot: "web_utensil_large_pot_01",
  // 烤菜：食材装进烤盘（叠放在烤箱/工作台上）
  RoastingTray: "utensil_roasting_tray",
  // 蛋糕模具（OvenCakeTin）没有独立道具，容器就是搅拌碗：食材由 MixingBowl 组
  // 直接进碗（见 STEP_UTENSILS 注释），这里不再登记——避免空标记组把碗里已装填的
  // 食材清单 clear 掉、退化回原版 lookup。
};

export const WORKSTATION_UTENSILS = new Set([
  "Oven",
  "Cooker",
  "Mixer",
  "Blender",
  "FryingStation",
  "Campfire",
  "Barbeque",
]);

export function isFlourBranchRecipe(r: RecipeEntry): boolean {
  const ings = r.ingredients ?? [];
  return ings.some((i) => FLOUR_INGREDIENTS.has(i)) && ings.some((i) => EGG_INGREDIENTS.has(i));
}

/** Mixed 自定义菜谱是否走搅拌杯（BlenderCup）。Web 果汁清空 cookingStepSO，仅靠 mixing 会误入搅拌碗。 */
export function isBlenderMixRecipe(r: RecipeEntry): boolean {
  if (!r.mixing) return false;
  const step = r.cookingStep ?? "";
  if (step === "Blender") return true;
  if (step === "Mixer" || step === "MixingBowl") return false;
  if (isFlourBranchRecipe(r)) return false;
  if (step && step !== "Blender" && STEP_UTENSILS[step]) return false;
  return (
    r.type === "smoothie" ||
    r.platingStep === "Glass" ||
    r.category === "smoothie" ||
    r.category === "milk_slush" ||
    r.category === "ice_cream"
  );
}

/** 搅拌型中间产物：官方面糊用 cookingStep=Mixer/MixingBowl；自定义 Mixed 类型用 mixing 标记。 */
export function isMixIntermediate(inter: RecipeEntry): boolean {
  const step = inter.cookingStep ?? "";
  return step === "Mixer" || step === "MixingBowl" || !!inter.mixing;
}

const PLAIN_PANCAKE_BATTER_ID = "Web_MixedFlourEgg";

export function findBatterIntermediateForRecipe(r: RecipeEntry): RecipeEntry | undefined {
  const interById = new Map(S.intermediatesCache.map((x) => [x.id, x]));
  // 组成直接引用搅拌中间产物（如 mooncake_meat → Mixed_FlourEggMeat）
  for (const cid of r.compositionIds ?? []) {
    const sub = interById.get(cid);
    if (sub && isMixIntermediate(sub)) return sub;
  }
  const leafs = new Set(r.ingredients ?? []);
  // This native node is only the original plain pancake's implicit batter.
  // Other flour/egg recipes must keep their own batter or the native lookup fallback.
  if (r.id === "Cake_Plain_SO" && !r.isCustom && r.cookingStep === "FryingPan" &&
      (r.ingredients ?? []).length === 2 && leafs.has("FlourSO") && leafs.has("EggSO")) {
    const plain = interById.get(PLAIN_PANCAKE_BATTER_ID);
    if (plain && isMixIntermediate(plain)) return plain;
  }
  let best: RecipeEntry | undefined;
  for (const inter of S.intermediatesCache) {
    if (inter.id === PLAIN_PANCAKE_BATTER_ID) continue;
    if (!isMixIntermediate(inter)) continue;
    const ings = inter.ingredients ?? [];
    if (ings.length === 0 || !ings.every((i) => leafs.has(i))) continue;
    if (!best || ings.length > (best.ingredients ?? []).length) best = inter;
  }
  return best;
}

export function recipeLacksIntermediate(r: RecipeEntry): boolean {
  // Mixed 类型自定义菜谱：叶食材直接进搅拌碗，无需单独面糊中间产物
  if (r.mixing) return false;
  if (!isFlourBranchRecipe(r)) return false;
  const interById = new Map(S.intermediatesCache.map((x) => [x.id, x]));
  for (const i of r.ingredients ?? []) {
    const sub = interById.get(i);
    if (sub && isMixIntermediate(sub)) return false;
  }
  return !findBatterIntermediateForRecipe(r);
}

export function missingIntermediateRecipes(recipes: RecipeEntry[]): RecipeEntry[] {
  return recipes.filter(recipeLacksIntermediate);
}

export function leafIngredientIds(id: string): string[] {
  const inter = S.intermediatesCache.find((x) => x.id === id);
  const ings = inter?.ingredients;
  return ings && ings.length > 0 ? ings : [id];
}

/** 单个容器的填充结果。
 *  - clear = **强制清空指令**：把锅具的 allowedIngredientSOs 写成空数组，让运行时
 *    回落原版 lookup（见 computeUtensilIngredientFill 里的「整锅下锅」说明）。
 *    clear 优先级高于 ings/intermediates —— 同一口锅既被「整锅下锅」的菜谱占用、
 *    又被别的菜谱塞生食材时，部分覆盖会把两边都做废，清空才能同时服务。
 *  - capacity = 该容器「一份菜同时要装几件」，多菜谱取最大值、下限 1。 */
export interface UtensilFillEntry {
  ings: string[];
  intermediates: string[];
  capacity: number;
  clear: boolean;
}

/** 寿司食材不进蒸笼：米饭走煮锅，鱼/虾/海苔按菜谱生食或煎。 */
const SUSHI_INGREDIENT_IDS = new Set([
  "SushiRiceSO",
  "RiceSO",
  "SushiFishSO",
  "SushiPrawnSO",
  "SeaweedSO",
]);

function isSushiIngredient(id: string): boolean {
  return SUSHI_INGREDIENT_IDS.has(id);
}

export function computeUtensilIngredientFill(
  recipes: RecipeEntry[]
): Map<string, UtensilFillEntry> {
  // 数据驱动（与游戏 OrderDefinitionNode / FryableObjectsLookup 一致，bundle 实测）：
  //  - 汤类：全部叶食材直接进汤锅（OnionCarrotPotatoSoup comp=3 食材节点, step=Pot）；
  //  - 热狗：香肠进汤锅、洋葱进煎锅（面包/酱料不加热，按 cookingGroups 分组）；
  //  - 搅拌类：叶食材进搅拌杯（BlenderCup，MixableContainer.approved）；
  //  - 面粉系（派/布丁/甜甜圈/松饼）：搅拌碗 ← 面糊叶食材；最终热锅（炸篮/煎锅）
  //    ← 面糊中间产物节点本身（Donut comp=1 面糊节点；原版 FryableObjectsLookup 含
  //    MixedFlourEgg 系节点而非生面粉）；烤箱类工作站无 stub，跳过。
  //  - 食材直接引用混合中间产物的菜谱同面糊规则。
  //  - Cooked 型中间产物两阶段（如炒饭）：前置锅（汤锅）← 叶生食材（生米），
  //    终锅（煎锅）← 中间产物节点（煮米 Web_FriedRice_RicePrep），不把生米写进煎锅。
  //    单阶段子菜谱（套餐煎肉排）仍在前置锅放生食材（MeatSO）。
  //  - Mixed 型中间产物的终锅优先取其自身 cookingStep（无自身步骤才回退菜谱步骤，
  //    官方面糊 + donut 语义不变）。
  //  - **搅拌后整锅下终锅、且编辑器没有对应面糊中间产物的菜谱（烧麦/核心松饼）**：
  //    搅拌碗 ← 全部叶食材；终锅（蒸笼/煎锅）标记为 clear = **清空**。理由（bundle 实测）：
  //      · SteamerPrefabLookup = [uncookedfish, MixedFlourCarrot, MixedFlourPrawns,
  //        MixedFlourMeat]，FryableObjectsLookup = [meat, mixedflouregg,
  //        mixedfloureggchocolate, prawn, uncookedfish, mushroom, …]
  //        —— 原版表本来就同时认得面团和生食材；
  //      · PseudoPrefabCookingUtensil.Setup 只在 allowedIngredientSOs 非空时才**整表替换**
  //        原版 lookup，所以「不写」才是对的。此前往蒸笼塞 [CarrotSO] 顶掉原版表，
  //        面团进不去，这道菜在游戏里直接做不出来。
  //      · 搅拌碗写生食材是安全的：那是 MixableContainer.m_ApprovedIngredients（准入），
  //        输出模型走另一张 MixerPrefabLookup（含 mixedflourcarrot/meat/prawns），不被覆盖。
  const result = new Map<string, UtensilFillEntry>();
  const entry = (ut: string): UtensilFillEntry => {
    let e = result.get(ut);
    if (!e) {
      e = { ings: [], intermediates: [], capacity: 0, clear: false };
      result.set(ut, e);
    }
    return e;
  };
  const addIng = (ut: string, iid: string) => {
    // 寿司（米饭/寿司鱼/寿司虾/海苔）不是蒸笼菜：米饭进煮锅，鱼虾生食或进煎锅。
    if (ut === "Steamer" && isSushiIngredient(iid)) return;
    const e = entry(ut);
    if (!e.ings.includes(iid)) e.ings.push(iid);
  };
  const addInter = (ut: string, iid: string) => {
    const e = entry(ut);
    if (!e.intermediates.includes(iid)) e.intermediates.push(iid);
  };
  /** 容量：按「单道菜谱一次要装几件」取最大值（汤锅 3、搅拌碗 2~4、蒸笼/煎锅 1），
   *  与 bundle 实测的原版容量一致；不按跨菜谱食材种类数累加。 */
  const bump = (ut: string, n: number) => {
    const e = entry(ut);
    if (n > e.capacity) e.capacity = n;
  };

  const interById = new Map(S.intermediatesCache.map((x) => [x.id, x]));
  const isMixStep = (s?: string) => s === "Mixer" || s === "MixingBowl";
  const isMixSub = (x: RecipeEntry) => isMixStep(x.cookingStep) || !!x.mixing;
  // 菜谱最终热锅容器（工作站无 stub，返回空）
  const finalVesselOf = (r: RecipeEntry): string => {
    const uts = STEP_UTENSILS[r.cookingStep ?? ""] ?? [];
    const vessel = uts[uts.length - 1];
    return vessel && !WORKSTATION_UTENSILS.has(vessel) ? vessel : "";
  };
  // 中间产物自身的终锅：其 cookingStep 的最后一个非工作站容器（空 = 无）。
  // commonW2 的中间产物把烹饪步骤写在自己身上（如 EggSausage→GriddlePan、
  // FriedPrawn→DeepFatFryer），不能只看引用它的菜谱自身的步骤。
  const subVesselOf = (sub: RecipeEntry): string => {
    const uts = STEP_UTENSILS[sub.cookingStep ?? ""] ?? [];
    const vessel = uts[uts.length - 1];
    return vessel && !WORKSTATION_UTENSILS.has(vessel) ? vessel : "";
  };

  for (const r of recipes) {
    if (!r || r.intermediate) continue;
    const cookedLeafMap = cookedCompositionLeafMap(r, interById, isMixSub);
    const parentVessel = finalVesselOf(r);
    // 组成里的 Cooked 型子菜谱：在其自身前置锅填叶生食材（汤锅←生米、煎锅←生肉排）。
    // 中间产物节点由终锅 cookingGroups 分支写入（炒饭煎锅←煮米节点）。放在 mix 分支之前。
    for (const cid of r.compositionIds ?? []) {
      const sub = interById.get(cid);
      if (!sub || isMixSub(sub)) continue;
      const vessel = subVesselOf(sub);
      if (!vessel) continue;
      const leafs = sub.ingredients ?? [];
      for (const leaf of leafs) addIng(vessel, leaf);
      bump(vessel, Math.max(1, leafs.length));
    }
    // 食材直接引用混合中间产物（月饼型：食材即面糊半成品）
    const refMix = (r.ingredients ?? [])
      .map((i) => interById.get(i))
      .filter((x): x is RecipeEntry => !!x && isMixSub(x));
    if (refMix.length > 0) {
      for (const b of refMix) {
        const leafs = b.ingredients ?? [];
        for (const ing of leafs) addIng("MixerBowl", ing);
        bump("MixerBowl", Math.max(1, leafs.length));
        const vessel = subVesselOf(b) || finalVesselOf(r);
        if (vessel) {
          addInter(vessel, b.id);
          if (vessel !== "Steamer" && b.id !== PLAIN_PANCAKE_BATTER_ID)
            for (const ing of leafs) addIng(vessel, ing);
          bump(vessel, 1);
        }
      }
      continue;
    }
    // 组成引用搅拌中间产物（如 mooncake_meat → Mixed_FlourEggMeat）
    const mixComps = (r.compositionIds ?? [])
      .map((cid) => interById.get(cid))
      .filter((x): x is RecipeEntry => !!x && isMixSub(x));
    if (mixComps.length > 0) {
      for (const b of mixComps) {
        const leafs = b.ingredients ?? [];
        for (const ing of leafs) addIng("MixerBowl", ing);
        bump("MixerBowl", Math.max(1, leafs.length));
        // 混合型（浆类）节点进终锅，但其叶食材必须先搅拌——只填节点不双填；
        // 终锅优先取中间产物自身步骤（肉排浆/虾浆自带 FryingPan/DeepFatFryer），
        // 无自身步骤才回退菜谱步骤（官方面糊 + donut 语义不变）。
        const vessel = subVesselOf(b) || finalVesselOf(r);
        if (vessel) {
          addInter(vessel, b.id);
          if (vessel !== "Steamer" && b.id !== PLAIN_PANCAKE_BATTER_ID)
            for (const ing of leafs) addIng(vessel, ing);
          bump(vessel, 1);
        }
      }
      continue;
    }
    // 果汁（Mixed + Glass / smoothie）：叶食材进搅拌杯，与官方 Smoothie_* 一致
    if (isBlenderMixRecipe(r)) {
      const leafs = r.ingredients ?? [];
      for (const ing of leafs) addIng("BlenderCup", ing);
      bump("BlenderCup", Math.max(1, leafs.length));
      continue;
    }
    // Mixed 类型：叶食材直接进搅拌碗（如 mooncake_Orange 四料直接搅拌）
    if (r.mixing && isFlourBranchRecipe(r)) {
      const leafs = r.ingredients ?? [];
      for (const ing of leafs) addIng("MixerBowl", ing);
      bump("MixerBowl", Math.max(1, leafs.length));
      const vessel = finalVesselOf(r);
      if (vessel) {
        addInter(vessel, r.id);
        bump(vessel, 1);
      }
      continue;
    }
    // 面粉系：面糊中间产物为准（其食材表=真实下搅拌碗的内容）
    if (isFlourBranchRecipe(r)) {
      const batter = findBatterIntermediateForRecipe(r);
      if (batter) {
        const leafs = batter.ingredients ?? [];
        for (const ing of leafs) addIng("MixerBowl", ing);
        bump("MixerBowl", Math.max(1, leafs.length));
        const vessel = subVesselOf(batter) || finalVesselOf(r);
        if (vessel) {
          addInter(vessel, batter.id);
          bump(vessel, 1);
        }
        continue;
      }
      // 无面糊中间产物：按展示分组兜底（全部叶食材→搅拌碗 + 终锅空标记组）
    }
    // 直接加热类：按 cookingGroups 的步骤分组把叶食材放进对应容器；
    // 组成员是混合中间产物时——混合容器（搅拌碗）加其叶食材、加热容器加中间产物节点。
    // 容量按**单个分组**的件数取最大（炸物/汉堡的分锅组各自 1 件，汤锅一组 3 件）。
    for (const g of r.cookingGroups ?? []) {
      // 寿司菜谱的步骤只认煮锅。历史分组若仍标 Steamer，米饭改写入煮锅，其余不进蒸笼。
      const sushiSteamer = r.type === "sushi" && g.step === "Steamer";
      const container = STEP_CONTAINER[sushiSteamer ? "Pot" : g.step];
      if (!container) continue;
      let gIngs = g.ingredients ?? [];
      if (sushiSteamer) {
        gIngs = gIngs.filter((ing) => ing === "SushiRiceSO" || ing === "RiceSO");
        if (gIngs.length === 0) continue;
      }
      if (gIngs.length === 0) {
        if (r.isCustom) {
          const ingredientIds = new Set(S.ingredientsCache.map((i) => i.id));
          const customSubs = (r.compositionIds ?? []).filter((cid) => {
            const sub = interById.get(cid);
            return sub ? !!sub.isCustom : !ingredientIds.has(cid);
          });
          if (customSubs.length > 0) {
            for (const cid of customSubs) addInter(container, cid);
            bump(container, customSubs.length);
            continue;
          }
        }
        // 空标记组（搅拌后整锅下终锅）：把终锅标记为清空，让运行时保留原版 lookup
        // （蒸笼认得三种烧麦面团 + 鱼、煎锅认得松饼面糊 + 肉/虾/鱼）。
        entry(container).clear = true;
        bump(container, 1);
        continue;
      }
      for (const ing of gIngs) {
        const sub = interById.get(ing);
        if (sub && isMixSub(sub)) {
          if (container === "MixerBowl") {
            for (const leaf of sub.ingredients ?? []) addIng(container, leaf);
          } else {
            addInter(container, sub.id);
          }
        } else if (parentVessel && parentVessel === container && cookedLeafMap.has(ing)) {
          // 两阶段终锅（炒饭）：已在前置锅煮熟的叶食材 → 中间产物节点，不写回生食材
          addInter(container, cookedLeafMap.get(ing)!);
        } else if (sub && isCookStepLike(sub.cookingStep) && (sub.intermediate || sub.isCustom)) {
          addInter(container, ing);
        } else {
          addIng(container, ing);
        }
      }
      bump(container, gIngs.length);
    }
  }
  for (const e of result.values()) {
    if (e.capacity < 1) e.capacity = 1;
  }
  return result;
}

export function computeIntermediatesForUtensils(recipes: RecipeEntry[]): Map<string, string[]> {
  const result = new Map<string, string[]>();
  const add = (ut: string, iid: string) => {
    if (ut === "Steamer" && isSushiIngredient(iid)) return;
    if (!result.has(ut)) result.set(ut, []);
    if (!result.get(ut)!.includes(iid)) result.get(ut)!.push(iid);
  };
  const interById = new Map(S.intermediatesCache.map((x) => [x.id, x]));
  for (const r of recipes) {
    // 家族过滤：INTERMEDIATE_ASSIGN 的预设中间产物（如核心系面糊）只有其叶食材
    // ⊆ 本菜谱叶食材（经一层中间产物展开）时才适用——避免 dlc09/dlc13 变体松饼
    // 混入核心系的草莓/蓝莓面糊。
    const expandedLeafs = new Set((r.ingredients ?? []).flatMap((i) => leafIngredientIds(i)));
    for (const key of intermediateKeysForRecipe(r)) {
      const assign = INTERMEDIATE_ASSIGN[key];
      if (!assign) continue;
      for (const [ut, iids] of Object.entries(assign)) {
        for (const iid of iids) {
          const iidLeafs = leafIngredientIds(iid);
          if (!iidLeafs.every((l) => expandedLeafs.has(l))) continue;
          // 混合型中间产物（面糊）进加热锅具时注册节点本身（原版 FryableObjectsLookup
          // 含 MixedFlourEgg 系节点而非生面粉）；搅拌碗仍展开叶食材。
          const sub = interById.get(iid);
          if (sub && isMixIntermediate(sub) && ut !== "MixerBowl") {
            add(ut, sub.id);
            continue;
          }
          for (const ing of iidLeafs) add(ut, ing);
        }
      }
    }
  }
  for (const r of recipes) {
    if (!isFlourBranchRecipe(r) && !(r.compositionIds ?? []).includes(PLAIN_PANCAKE_BATTER_ID)) continue;
    const inter = findBatterIntermediateForRecipe(r);
    if (!inter) continue;
    const batter = inter.ingredients ?? [];
    for (const ing of batter) add("MixerBowl", ing);
    const uts = STEP_UTENSILS[r.cookingStep ?? ""] ?? [];
    const vessel = uts[uts.length - 1];
    if (vessel && !WORKSTATION_UTENSILS.has(vessel)) {
      add(vessel, inter.id);
    }
  }
  // 泛化兜底：用户自建的中间产物/自定义菜谱（如煎蛋）按「叶食材 ⊂ 菜谱叶食材 + 步骤匹配」
  // 自动分配——同样只分配叶食材（鸡蛋），而非菜谱本身。
  for (const r of recipes) {
    const leafs = new Set(r.ingredients ?? []);
    for (const inter of S.intermediatesCache) {
      if (inter.id === PLAIN_PANCAKE_BATTER_ID) continue;
      if (inter.group !== "levelset") continue;
      const container = inter.mixing ? "MixerBowl" : STEP_CONTAINER[inter.cookingStep ?? ""];
      if (!container) continue;
      const ings = inter.ingredients ?? [];
      if (ings.length === 0 || !ings.every((i) => leafs.has(i))) continue;
      for (const ing of ings) add(container, ing);
    }
  }
  // Mixed 类型自定义菜谱：叶食材直接进搅拌碗
  for (const r of recipes) {
    if (!r.mixing || !isFlourBranchRecipe(r)) continue;
    for (const ing of r.ingredients ?? []) add("MixerBowl", ing);
  }
  // The supplemental pass runs after the main fill: never repopulate a vessel
  // that must retain its native lookup for another selected recipe's missing batter.
  for (const [ut, fill] of computeUtensilIngredientFill(recipes)) {
    if (fill.clear) result.delete(ut);
  }
  return result;
}

export function computeRequiredUtensils(ingredientIds: Set<string>, steps: Set<string>, platingSteps?: Iterable<string>, recipes?: RecipeEntry[]): string[] {
  const set = new Set<string>(["ServingStation", "Bin"]);
  const recs = recipes ?? [];
  const hasGlassPlating = platingSteps ? [...platingSteps].includes("Glass") : false;
  const needMug = recs.some(recipeNeedsMug);
  const needKettle = recs.some(recipeNeedsKettle);
  const needGlass = recs.some(recipeNeedsGlass) || hasGlassPlating;
  const needTray = recs.some(recipeNeedsTray);
  const needPlate =
    recs.length === 0 || recs.some((r) => !recipeNeedsMug(r) && !recipeNeedsGlass(r) && !recipeNeedsTray(r));
  if (needPlate) {
    set.add("CleanPlateStack");
    for (const c of PLATE_CLEANUP) {
      // 脏容器堆（c.dirty）由回收台在游戏内自动生成，不纳入自动填充
      set.add(c.sink);
      set.add(c.ret);
    }
  }
  if (needTray) {
    // 拼盘/套餐：干净餐盘堆 + 洗餐盘水槽 + 餐盘回收台（普通盘子/水槽洗不了餐盘）
    set.add("dlc08_cleantraystack");
    for (const c of TRAY_CLEANUP) {
      set.add(c.sink);
      set.add(c.ret);
    }
  }
  if (needGlass) {
    set.add("CleanGlassStack");
    for (const c of GLASS_CLEANUP) {
      set.add(c.sink);
      set.add(c.ret);
    }
  }
  if (needMug) {
    // 奶茶使用 commonW5 本地茶杯体系：茶杯堆 + 单只茶杯 + 洗茶杯水槽 + 茶杯回收台。
    // 热可可等仍用核心 cleanmugstack + 原版马克杯水槽/回收台。
    set.add(needKettle ? "web_teacup_stack_clean" : "cleanmugstack");
    if (needKettle) set.add("web_teacup");
    for (const c of needKettle ? TEACUP_CLEANUP : MUG_CLEANUP) {
      set.add(c.sink);
      set.add(c.ret);
    }
  }
  if (needKettle) {
    // 热水器本体；开关由 recipesDialogs 按 kettle_switch 组合/联动补齐。
    set.add("web_kettle_hotwater");
    set.add("web_teacup");
    set.add("web_teacup_stack_clean");
    // 即使 platingStep 缺失，奶茶也必须有洗茶杯水槽 + 茶杯回收台。
    for (const c of TEACUP_CLEANUP) {
      set.add(c.sink);
      set.add(c.ret);
    }
  }
  if (platingSteps && needPlate) {
    // 纯拼盘/套餐选择（needPlate=false）不补普通盘子堆；Glass 装盘由 needGlass 分支覆盖
    for (const s of requiredPlateStacks(platingSteps)) set.add(s);
  }
  if (recipes) {
    for (const r of recipes) {
      if (recipeNeedsCreamSpray(r)) {
        // 只要求默认 DLC3 喷罐（不自动填充 dlc09 版；已有任一款喷罐由
        // recipesDialogs 按 CREAM_SPRAY_IDS 识别为满足）
        set.add(CREAM_SPRAY_DEFAULT_ID);
      }
      // 冰淇淋汽水：汽水从汽水机取（放置形态机器 + 开关联动循环切换）
      if (recipeNeedsSodaMachine(r)) {
        for (const id of SODA_MACHINE_IDS) set.add(id);
        set.add("Switch");
      }
      // 套餐：饮料从饮料机取（放置形态机器 + 开关联动循环切换）
      if (recipeNeedsDrinkMachine(r)) {
        for (const id of DRINK_MACHINE_IDS) set.add(id);
        set.add("Switch");
      }
    }
  }
  for (const s of steps) (STEP_UTENSILS[s] ?? []).forEach((u) => set.add(u));
  for (const r of recs) {
    if (isFlourBranchRecipe(r)) {
      set.add("Mixer");
      set.add("MixerBowl");
    }
  }
  // 自定义菜谱/中间产物（递归组装策略）：其叶食材 ⊆ 已选菜谱叶食材时，
  // 该菜谱自身的烹饪步骤也产生锅具需求（如鸡蛋汉堡 → 煎蛋 → 煎锅）。
  for (const inter of S.intermediatesCache) {
    const step = inter.cookingStep ?? "";
    if (!step || inter.group !== "levelset") continue;
    const ings = inter.ingredients ?? [];
    if (ings.length === 0 || !ings.every((i) => ingredientIds.has(i))) continue;
    (STEP_UTENSILS[step] ?? []).forEach((u) => set.add(u));
  }
  for (const ing of ingredientIds) {
    if (ingredientNeedsChopCounter(ing)) set.add("ChoppingCounter");
    if (ing === "FlourSO") {
      set.add("Mixer");
      set.add("MixerBowl");
    }
    if (ing === "SushiRiceSO" || ing === "RiceSO") {
      set.add("Cooker");
      set.add("Pot");
    }
    if (ing === "PastaSO") {
      set.add("FryPan");
    }
  }
  for (const r of recs) {
    for (const ing of r.ingredients ?? []) {
      if (ingredientNeedsChopCounter(ing)) set.add("ChoppingCounter");
    }
  }
  // 输出统一为家族基准 id（变体→基础）：与 existingPrefabIds 的 functionalBaseId
  // 归一化对齐——场景里放的是哪个皮肤都算「已有」，自动放置/提示用默认皮肤。
  return [...set].map(functionalBaseId);
}

const MACHINE_OUTPUT_INGREDIENT_IDS = [
  ...SODA_MACHINE_INGREDIENT_IDS,
  ...DRINK_MACHINE_INGREDIENT_IDS,
  ...CREAM_INGREDIENT_IDS,
  ...CONDIMENT_MACHINE_INGREDIENT_IDS,
];

/** 汽水 / 饮料 / 奶油 / 酱料：机器或道具产出，食材箱和食材生成器都不该一键填进去。 */
function isMachineOutputIngredient(id: string): boolean {
  const lower = id.toLowerCase();
  return MACHINE_OUTPUT_INGREDIENT_IDS.some((x) => x.toLowerCase() === lower);
}

/** 食材生成器一键填充要排除的 id：机器产出，以及分类上的饮料 / 酱料。
 *  冰块仍可填（实体食材，不是饮料机产出）。 */
export function isExcludedFromSpawnerFill(id: string): boolean {
  if (isMachineOutputIngredient(id)) return true;
  const cat = ingredientCategoryOf(id);
  if (cat === "sauce") return true;
  if (cat === "drink" && !id.toLowerCase().includes("icecube")) return true;
  return false;
}

/** 把菜谱食材展开成可生成的叶 id。中间产物递归展开成组成食材，节点本身不进入结果。 */
export function expandSpawnerFillLeaves(
  id: string,
  intermediates: RecipeEntry[],
  stack: Set<string> = new Set()
): string[] {
  const normalized = crateIngredientId(id);
  const key = normalized.toLowerCase();
  if (stack.has(key)) return [];
  const inter =
    intermediates.find((x) => x.id === normalized) ??
    intermediates.find((x) => x.id.toLowerCase() === key) ??
    intermediates.find((x) => x.id === id) ??
    intermediates.find((x) => x.id.toLowerCase() === id.toLowerCase());
  if (!inter) return isExcludedFromSpawnerFill(normalized) ? [] : [normalized];
  const ings = inter.ingredients ?? [];
  if (ings.length === 0) return [];
  stack.add(key);
  const out: string[] = [];
  for (const child of ings) out.push(...expandSpawnerFillLeaves(child, intermediates, stack));
  stack.delete(key);
  return out;
}

/** 一组已保存菜谱 → 食材生成器应勾选的叶食材 id（去重，不含酱料 / 饮料 / 奶油 / 中间产物）。 */
export function collectSpawnerFillIngredientIds(recipes: RecipeEntry[], intermediates: RecipeEntry[]): string[] {
  const required = new Set<string>();
  for (const r of recipes) {
    for (const i of r.ingredients ?? []) {
      for (const leaf of expandSpawnerFillLeaves(i, intermediates)) required.add(leaf);
    }
  }
  return [...required];
}

async function savedLevelRecipes(): Promise<RecipeEntry[]> {
  const [level, recipes] = await Promise.all([
    fetchLevelRecipeUsage(S.scenePath).catch(() => null),
    fetchRecipeCatalog(S.currentLevelSet).catch(() => [] as RecipeEntry[]),
  ]);
  const byGuid = new Map(recipes.map((r) => [r.guid, r] as const));
  const byId = new Map(recipes.map((r) => [r.id, r] as const));
  const seen = new Set<RecipeEntry>();
  for (const g of level?.recipeGuids ?? []) {
    const r = byGuid.get(g);
    if (r) seen.add(r);
  }
  // Only Campaign usage carries active ordinary recipeIds for historical-copy
  // fallback. Horde/Dynamic must never consume dormant ordinary-menu IDs.
  for (const id of level?.recipeIds ?? []) {
    const r = byId.get(id);
    if (r) seen.add(r);
  }
  return [...seen];
}

/** 当前关卡已保存菜谱所需的「食材箱可产出」叶食材 id 清单：
 *  中间产物展开为叶子（leafIngredientIds）、节点型食材转换为可生成的实体食材
 *  （crateIngredientId）、汽水/饮料/奶油等机器或
 *  道具产出的排除。与菜谱弹窗 analysisInfo 的 reqIngs 同一套展开规则；
 *  随机食材箱编辑器「填充本关所需」复用。 */
export async function levelRequiredCrateIngredientIds(): Promise<string[]> {
  try {
    const seen = await savedLevelRecipes();
    const required = new Set<string>();
    for (const r of seen)
      (r.ingredients ?? []).forEach((i) =>
        leafIngredientIds(i).forEach((leaf) => required.add(crateIngredientId(leaf)))
      );
    return [...required].filter((i) => !isMachineOutputIngredient(i));
  } catch {
    return [];
  }
}

/** 食材生成器「填充本关菜谱」：叶食材，递归展开中间产物；酱料、饮料、奶油不填。 */
export async function levelRequiredSpawnerIngredientIds(): Promise<string[]> {
  try {
    const seen = await savedLevelRecipes();
    return collectSpawnerFillIngredientIds(seen, S.intermediatesCache);
  } catch {
    return [];
  }
}
