/** 资产文件名 id → canonical catalog id（过渡期兼容旧数据/静态 json 混用）。 */
export const INGREDIENT_ALIASES = {
  DLC03_Chocolate: "dlc03_chocolate",
  DLC03_DriedFruit: "driedfruit",
  DLC03_Marshmallow: "marshmallow",
  DLC03_Milk: "milk",
  DLC03_Orange: "orange",
  DLC03_WhippedCream: "whippedcream",
  DLC04_Meat: "dlc04_meat",
  DLC04_Orange: "dlc04_orange",
  DLC04_Prawn: "dlc04_prawn",
  DLC04_BokChoy: "bokchoy",
  DLC04_Noodles: "noodles",
  DLC04_Grapes: "grapes",
  DLC04_Peach: "peach",
  DLC07_Apple: "apple",
  DLC07_BeefRoast: "beef_roast",
  DLC07_Blackberry: "blackberry",
  DLC07_Broccoli: "broccoli",
  DLC07_Cheese: "dlc07_cheese",
  DLC07_Cherry: "cherry",
  DLC07_ChickenRoast: "chicken_roast",
  DLC07_Leek: "leek",
  DLC07_Potato: "dlc07_potato",
  DLC08_Cheese_Sticks: "dlc08_cheese_sticks",
  DLC08_Chicken: "dlc08_chicken",
  DLC08_ChoppedBun: "DLC08_ChoppedBun",
  DLC08_Drink01: "drink01",
  DLC08_Drink02: "drink02",
  DLC08_Drink03: "drink03",
  DLC08_Frankfurter: "frankfurter",
  DLC08_HotdogBun: "hotdogbun",
  DLC08_Ketchup: "ketchup",
  DLC08_Mustard: "mustard",
  DLC08_Onion: "dlc08_onion",
  DLC08_Onion_Ring: "dlc08_onion_ring",
  DLC08_Potato: "dlc08_potato",
  DLC08_Raspberry: "raspberry",
  DLC11_Corn: "dlc11_corn",
  DLC11_Cucumber: "dlc11_cucumber",
  DLC11_Icecube: "icecube",
  DLC11_Lettuce: "dlc11_lettuce",
  DLC11_Milk: "dlc11_milk",
  DLC11_Onion_Salad: "dlc11_onion_salad",
  DLC11_OrangeSoda: "orangesoda",
  DLC11_RootBeer: "rootbeer",
  DLC11_Tomato: "dlc11_tomato",
  DLC11_Vanilla: "dlc11_vanilla",
  DLC13_Chocolate: "dlc13_chocolate",
  DLC13_Egg: "dlc13_egg",
  DLC13_Flour: "dlc13_flour",
  DLC13_Melon: "dlc13_melon",
  DLC13_Strawberry: "dlc13_strawberry",
};

/** node 型食材（匹配节点，无实体 prefab）→ 食材箱可生成的整食材；
 *  以及建箱等价替换（同 uID 节点的核心版/dlc04 版优先）。
 *  - 沙拉洋葱：原版 dlc11 关卡食材箱给整个沙拉洋葱（dlc11_onion_salad，prefab 型，
 *    切 8 刀变 ChoppedOnion_Salad 匹配 dlc11onion_salad 节点）；节点本体不能进食材箱
 *    （运行时 LoadAsset<GameObject> 为 null → PseudoPrefabDispenser.Setup NRE）。
 *  - DLC10 火锅/拼盘食材 → DLC04 版（uID 718144~718150 一一相等，换皮复用）：
 *    dlc10_* 建箱统一映射到无前缀/dlc04 版（bundle226），少一个 bundle 依赖；
 *    混选两套换皮菜谱时也只建一套箱（uID 等价，一箱即匹配两套订单）。
 *  汉堡面包皮和披萨面团按菜谱实际引用的 id 处理，不做跨来源替换。 */
export const NODE_INGREDIENT_SOURCES = {
  dlc11onion_salad: "dlc11_onion_salad",
  dlc10_bokchoy: "bokchoy",
  dlc10_meat: "dlc04_meat",
  dlc10_orange: "dlc04_orange",
  dlc10_prawn: "dlc04_prawn",
  dlc10_grapes: "grapes",
  dlc10_noodles: "noodles",
  dlc10_peach: "peach",
};

/** 奶油喷罐道具 id（仅识别用：场景里任一款在场都算已有喷罐）。 */
export const CREAM_SPRAY_IDS = ["utensil_ingredient_spray_01", "dlc09_utensil_ingredient_spray"];
/** 奶油喷罐可喷出的发泡奶油食材 id（含 common03 正式版新 id DLC03_WhippedCream）。 */
export const CREAM_INGREDIENT_IDS = ["whippedcream", "dlc09_whippedcream", "DLC03_WhippedCream"];

/** 汽水机（DLC11 饮料机）道具 id：冰淇淋汽水的汽水从这里取（放置形态 + 开关联动循环切换）。 */
export const SODA_MACHINE_IDS = ["dlc11_drink_dispenser"];
/** 汽水机可输出的汽水食材 id（node 型，无实体 prefab，不能进食材箱）。
 *  含 common03 正式版新 id（DLC11_OrangeSoda/DLC11_RootBeer）。 */
export const SODA_MACHINE_INGREDIENT_IDS = ["orangesoda", "rootbeer", "DLC11_OrangeSoda", "DLC11_RootBeer"];

/** 饮料机（DLC8）道具 id：套餐的饮料从这里取（放置形态 + 开关联动循环切换）。 */
export const DRINK_MACHINE_IDS = ["dlc08_drink_machine"];
/** 饮料机可输出的饮料食材 id（含 common03 正式版新 id DLC08_Drink01/02/03）。 */
export const DRINK_MACHINE_INGREDIENT_IDS = ["drink01", "drink02", "drink03", "DLC08_Drink01", "DLC08_Drink02", "DLC08_Drink03"];

/** 酱料机道具 id：dlc08 马戏团酱料机 + dlc11 夏季换皮（各自只出本 dlc 酱料）。 */
export const CONDIMENT_MACHINE_IDS = ["dlc08_condiment_dispenser", "dlc11_condiment_dispenser"];
/** 酱料食材 id（node 型，只能由酱料机产出）：dlc08 番茄酱/芥末酱 + dlc11 换皮
 *  （含 common03 正式版新 id DLC08_Ketchup/DLC08_Mustard）。 */
export const CONDIMENT_MACHINE_INGREDIENT_IDS = ["ketchup", "mustard", "DLC08_Ketchup", "DLC08_Mustard", "dlc11_ketchup", "dlc11_mustard"];
/** 酱料食材 → 所属酱料机 prefab id（dlc11 换皮酱料只认 dlc11 机器，其余归 dlc08）。 */
export function condimentMachineForIngredient(id) {
  if (id === "dlc11_ketchup" || id === "dlc11_mustard") return "dlc11_condiment_dispenser";
  if (CONDIMENT_MACHINE_INGREDIENT_IDS.includes(id)) return "dlc08_condiment_dispenser";
  return null;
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
export function dispenserIngredientIds(prefabId) {
  if (!prefabId) return null;
  if (DRINK_MACHINE_IDS.includes(prefabId)) return DRINK_MACHINE_INGREDIENT_IDS;
  if (SODA_MACHINE_IDS.includes(prefabId)) return SODA_MACHINE_INGREDIENT_IDS;
  if (CONDIMENT_MACHINE_IDS.includes(prefabId)) {
    // dlc11 换皮酱料只认 dlc11 机器，其余归 dlc08
    return CONDIMENT_MACHINE_INGREDIENT_IDS.filter((id) => condimentMachineForIngredient(id) === prefabId);
  }
  return null;
}

// 只读快照计算。菜谱、机器的默认清单和食材目录可能使用三种不同代际的 id。
const key = value => (value ?? '').replaceAll('-', '').toLowerCase();
const fileId = path => (path ?? '').split('/').pop().replace(/\.prefab$/i, '');
const machines = {
  dlc08_drink_machine: '饮料机', dlc11_drink_dispenser: '汽水饮料机',
  dlc08_condiment_dispenser: '酱料机', dlc11_condiment_dispenser: '夏季酱料机',
};

export function auditIngredients({ level, selected = level.recipeGuids, recipes, ingredients, items }) {
  const byGuid = rows => new Map(rows.filter(r => r.guid).map(r => [key(r.guid), r]));
  const foods = byGuid(ingredients), menu = byGuid(recipes);
  const ids = new Map(ingredients.map(i => [i.id.toLowerCase(), i]));
  const dishIds = new Map(recipes.map(r => [r.id, r]));
  const required = new Map(), supplied = new Map(), warnings = new Set();
  if (!ingredients.length) warnings.add('食材目录为空，请等目录加载完成再检查');
  const normalize = id => {
    const alias = INGREDIENT_ALIASES[id] ?? id;
    const food = NODE_INGREDIENT_SOURCES[alias] ?? alias;
    if (CREAM_INGREDIENT_IDS.includes(food)) return 'whippedcream';
    if (food === 'Web_MilkTea_HotWater') return 'HotWaterSO';
    return ids.get(food.toLowerCase())?.id ?? food;
  };
  function record(map, id, source) {
    const food = normalize(id);
    // 煤炭是熔炉燃料，并非菜谱食材。其他箱子、随机箱和背包也能配置煤炭。
    if (map === supplied && food.toLowerCase() === 'dlc07_coal') return;
    if (!map.has(food)) map.set(food, new Set());
    map.get(food).add(source);
  }
  function expand(map, recipe, source, parents = new Set()) {
    if (parents.has(recipe) || !recipe.ingredients?.length) {
      warnings.add(`${source}：无法展开 ${recipe.nameZh || recipe.id}`);
      return;
    }
    parents.add(recipe);
    for (const id of recipe.ingredients) {
      const nested = dishIds.get(id);
      if (nested && !ids.has(id.toLowerCase())) expand(map, nested, source, parents);
      else record(map, id, source);
    }
    parents.delete(recipe);
  }
  // Campaign 用当前勾选草稿替代普通菜单。其余模式不引用休眠 Campaign 菜单。
  const campaign = !level.gameMode || level.gameMode === 'Campaign';
  if (!level.gameMode || !Array.isArray(level.nativeRecipeGuids)) warnings.add('旧版桥接未提供原生菜单，仅检查当前勾选菜谱');
  const guids = new Set([...(campaign ? selected : []), ...(level.nativeRecipeGuids ?? [])]);
  const fallback = new Map(level.recipeGuids.map((g, i) => [key(g), level.recipeIds?.[i]]));
  if (!guids.size) warnings.add('没有可检查的菜谱');
  for (const guid of guids) {
    const recipe = menu.get(key(guid)) ?? dishIds.get(fallback.get(key(guid)));
    if (recipe) expand(required, recipe, recipe.nameZh || recipe.id);
    else warnings.add(`找不到菜谱：${guid}`);
  }

  for (const [i, item] of items.entries()) {
    const pid = item.prefabId || fileId(item.prefabAssetPath);
    const label = type => `${type} #${i + 1}`;
    const addGuids = (guids, type) => {
      for (const guid of guids ?? []) {
        if (!guid) continue; // 空背包格、空气不产出食材
        const food = foods.get(key(guid)), dish = menu.get(key(guid));
        if (food) record(supplied, food.id, label(type));
        else if (dish) expand(supplied, dish, `${label(type)}（${dish.nameZh || dish.id}）`);
        else warnings.add(`${label(type)}：无法识别 ${guid}`);
      }
    };
    // 新背包已有填充列表时，旧 dispenser 中的单项只是兼容字段。
    if (item.webBackpack?.initialFillGuids?.length) {
      addGuids(item.webBackpack.initialFillGuids, '背包');
      continue;
    }
    addGuids(item.foodSpawner?.attachmentPrefabGuids, '食材生成器');
    const fixed = item.dispenser?.spawnerItemPrefabGuid;
    const random = item.dispenser?.randomItemGuids;
    const outputs = dispenserIngredientIds(pid);
    if (outputs) {
      const configured = item.soArray?.pseudoPrefabGuids;
      if (configured?.length) addGuids(configured, machines[pid]);
      else if (fixed) addGuids([fixed], machines[pid]);
      else for (const id of outputs) record(supplied, id, label(`${machines[pid]}（内置）`));
    } else if (CREAM_SPRAY_IDS.includes(pid)) record(supplied, 'whippedcream', label('奶油喷罐'));
    else if (pid === 'web_kettle_hotwater') record(supplied, 'HotWaterSO', label('热水器'));
    else if (random?.length) addGuids(random, '随机食材箱');
    else if (pid === 'RandomDispenser' || item.dispenser?.airWeight >= 1)
      warnings.add(`${label('随机食材箱')}：未配置真实候选食材`);
    else if (fixed) addGuids([fixed], pid === 'Backpack' || item.webBackpack ? '背包' : '食材箱');
    else if (pid === 'Dispenser' || pid === 'Backpack')
      warnings.add(`${label(pid === 'Backpack' ? '背包' : '食材箱')}：未设置食材`);
  }
  const difference = (a, b) => [...a].filter(([id]) => !b.has(id)).map(([id, sources]) => ({
    id, name: ids.get(id.toLowerCase())?.nameZh || (id === 'HotWaterSO' ? '热水' : id), sources: [...sources],
  }));
  return {
    missing: difference(required, supplied),
    unrelated: required.size ? difference(supplied, required) : [],
    warnings: [...warnings],
    supplied: [...supplied].map(([id, sources]) => ({
      id, name: ids.get(id.toLowerCase())?.nameZh || (id === 'HotWaterSO' ? '热水' : id), sources: [...sources],
    })),
  };
}
