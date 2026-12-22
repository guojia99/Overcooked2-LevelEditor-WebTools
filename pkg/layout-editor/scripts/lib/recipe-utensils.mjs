/** Web 菜谱卡、自动填充与用具统计共用的工序表，对应 LayoutEditorRecipeKnowledge.cs。 */
export const STEP_UTENSILS = {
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

export function recipeNeedsMug(r) {
  // 官方热可可按类型；自定义菜谱按所选装盘容器（装盘容器下拉含马克杯）
  return (r.type ?? "") === "hotchocolate" || (r.platingStep ?? "") === "Mug";
}

/** 奶茶类（热水器烧水；热水由 HotWaterSO 节点产出，不是食材箱）。 */
export function recipeNeedsKettle(r) {
  const type = (r.type ?? "").toLowerCase();
  if (type === "milktea" || type === "milk_tea") return true;
  if ((r.id ?? "").startsWith("Web_MilkTea_")) return true;
  return (r.ingredients ?? []).includes("HotWaterSO");
}

/** 套餐类使用餐盘（tray）；水果拼盘使用普通盘子。
 *  餐盘需要洗餐盘水槽 + 餐盘回收台，普通盘子走普通餐具清洗链路。 */
export function recipeNeedsTray(r) {
  return (r.type ?? "") === "mealdeal";
}

export function recipeNeedsGlass(r) {
  const t = r.type ?? "";
  return t === "float" || t === "icecream" || t === "smoothie";
}

// 展示的是每道菜实际使用的餐具和工序，不计回收台、水槽等通用设施。
const tableware = {
  CleanPlateStack: '普通盘子', dlc08_cleantraystack: '餐盘', CleanGlassStack: '玻璃杯',
  cleanmugstack: '马克杯', web_teacup_stack_clean: '茶杯',
};
const cookware = {
  Pot: '煮锅', FryPan: '煎锅', GriddlePan: '煎盘', FrierBasket: '炸篮', Steamer: '蒸笼',
  MixerBowl: '搅拌碗', BlenderCup: '搅拌杯', Skewer: '烤串签', ToastingFork: '烘烤叉',
  web_utensil_large_pot_01: '大火锅', utensil_roasting_tray: '烤盘',
};
const stations = {
  Cooker: '灶台', FryingStation: '炸台', Oven: '烤箱', Mixer: '搅拌台', Blender: '搅拌机',
  Barbeque: '烧烤架', Campfire: '篝火', web_cooking_region_floorburner: '火锅灶台', web_kettle_hotwater: '热水器',
};

function servingContainer(recipe) {
  // 套餐的原生装盘字段可能为 Plate，奶茶也可能没有装盘字段。
  if (recipeNeedsTray(recipe) || recipe.platingStep === 'Tray') return 'dlc08_cleantraystack';
  if (recipeNeedsKettle(recipe)) return 'web_teacup_stack_clean';
  if (recipeNeedsMug(recipe)) return 'cleanmugstack';
  if (recipeNeedsGlass(recipe) || recipe.platingStep === 'Glass') return 'CleanGlassStack';
  return 'CleanPlateStack';
}

function utensilsForDish(recipe, byId) {
  const used = new Set([servingContainer(recipe)]);
  const seen = new Set();
  function visit(part) {
    if (!part || seen.has(part)) return;
    seen.add(part);
    function addStep(step, utensils) {
      if (part.type === 'sushi' && step === 'Steamer') step = 'Pot';
      const inferred = Object.hasOwn(STEP_UTENSILS, step) ? STEP_UTENSILS[step] : [];
      for (const id of [...inferred, ...(utensils ?? [])]) {
        // 搅拌组的旧清单包含烤箱，甜甜圈等后续可能是油炸，仅在烘烤工序计烤箱。
        if (id === 'Oven' && step === 'Mixer') continue;
        used.add(part.type === 'sushi' && id === 'Steamer' ? 'Pot' : id);
      }
    }
    if (recipeNeedsKettle(part)) used.add('web_kettle_hotwater');
    // Mixed 既可能是面糊，也可能是只用搅拌杯的果昔。优先读明确的混合工序。
    if (part.mixing && !part.cookingGroups?.some(g => ['Blender', 'Mixer', 'MixingBowl'].includes(g.step))) {
      const blender = part.cookingStep === 'Blender' || (!part.cookingStep &&
        (part.platingStep === 'Glass' || part.type === 'smoothie'));
      addStep(blender ? 'Blender' : 'MixingBowl');
    }
    addStep(part.cookingStep);
    for (const group of part.cookingGroups ?? []) {
      addStep(group.step, group.utensils);
      for (const extra of group.extraSteps ?? []) addStep(extra.step, extra.utensils);
      // Unity 给出 [{ ingredient, steps }]，静态目录给出 { ingredient: steps }。
      for (const pair of Object.values(group.ingredientSteps ?? {})) {
        for (const step of (Array.isArray(pair) ? pair : pair?.steps) ?? []) addStep(step);
      }
    }
    // 旧目录可能仅在 ingredients 中保留中间产物引用。
    const composition = part.compositionIds?.length ? part.compositionIds : null;
    for (const id of composition ?? part.ingredients ?? []) {
      const sub = byId.get(id);
      if (composition || sub?.intermediate) visit(sub);
    }
  }
  visit(recipe);
  return used;
}

const guidKey = guid => (guid ?? '').replaceAll('-', '').toLowerCase();

/** 已选草稿可替代 Campaign 普通菜单。原生阶段/波次的单独草稿只传 selected。 */
export function recipeUtensilUsage({ recipes, level, selected = level?.recipeGuids ?? [], wholeLevel = false }) {
  const byGuid = new Map(recipes.filter(r => r.guid).map(r => [guidKey(r.guid), r]));
  const byId = new Map(recipes.map(r => [r.id, r]));
  const fallback = new Map((level?.recipeGuids ?? []).map((g, i) => [guidKey(g), level.recipeIds?.[i]]));
  const warnings = new Set();
  const guids = new Set();
  if (!wholeLevel || !level?.gameMode || level.gameMode === 'Campaign') {
    for (const guid of selected) guids.add(guidKey(guid));
  }
  if (wholeLevel) {
    if (!level?.gameMode || !Array.isArray(level.nativeRecipeGuids)) warnings.add('旧版桥接未提供完整原生菜单，统计可能不全');
    for (const guid of level?.nativeRecipeGuids ?? []) guids.add(guidKey(guid));
  }
  const dishes = new Map();
  for (const guid of guids) {
    const recipe = byGuid.get(guid) ?? byId.get(fallback.get(guid));
    if (!recipe) warnings.add(`找不到菜谱：${guid}`);
    else if (!dishes.has(recipe.id)) dishes.set(recipe.id, recipe);
  }
  const sources = new Map();
  for (const recipe of dishes.values()) {
    for (const id of utensilsForDish(recipe, byId)) {
      if (!sources.has(id)) sources.set(id, []);
      sources.get(id).push({ id: recipe.id, name: recipe.nameZh || recipe.id });
    }
  }
  const rows = labels => Object.entries(labels).filter(([id]) => sources.has(id))
    .map(([id, name]) => ({ id, name, count: sources.get(id).length, recipes: sources.get(id) }))
    .sort((a, b) => b.count - a.count);
  return { total: dishes.size, tableware: rows(tableware), cookware: rows(cookware), stations: rows(stations), warnings: [...warnings] };
}
