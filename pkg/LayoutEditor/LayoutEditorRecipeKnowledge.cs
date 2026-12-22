using System;
using System.Collections.Generic;
using System.IO;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Recipe composition knowledge. Primary source: layout-editor/scripts/data/recipe-knowledge.json
/// (shared with build-catalog.mjs). Hardcoded tables below are a fallback when the file is missing.
/// </summary>
public static class LayoutEditorRecipeKnowledge
{
    /// <summary>Bumped together with SCHEMA_VERSION in build-catalog.mjs.
    ///  v6（2026-09-15）：传送门方向 teleportal.exitOnly（旧桥接 JsonUtility 静默丢弃）。
    ///  v7（2026-09-19）：老鼠偷食材 ratHeist stub DTO（旧桥不认识 stubKind=RatHeist，
    ///  写回会静默丢参数）。
    ///  v8（2026-10-08）：燃烧弹射器波次（item.burner.waves）——旧桥不认识
    ///  waves 字段，写回会静默丢落点/时序，靠版本告警拦旧桥。</summary>
    public const int BridgeSchemaVersion = 12;

    // Mirrors deriveSaladSubgroups in recipeGroups.ts / build-catalog.mjs.
    public static string[] ComputeSaladSubgroups(RecipeEntryDto recipe)
    {
        if (recipe == null || recipe.type != "salad" || recipe.group == "levelset"
            || (!string.IsNullOrEmpty(recipe.assetPath)
                && recipe.assetPath.Replace('\\', '/').StartsWith("Assets/LevelSets/", StringComparison.Ordinal)))
            return new string[0];
        var mustard = false;
        var ketchup = false;
        var hasLeaf = false;
        var storyLeavesOnly = true;
        foreach (var id in recipe.ingredients ?? new string[0])
        {
            if (id == "mustard" || id == "DLC08_Mustard" || id == "dlc11_mustard") { mustard = true; continue; }
            if (id == "ketchup" || id == "DLC08_Ketchup" || id == "dlc11_ketchup") { ketchup = true; continue; }
            hasLeaf = true;
            if (id != "LettuceSO" && id != "TomatoSO" && id != "CucumberSO") storyLeavesOnly = false;
        }
        if (hasLeaf && storyLeavesOnly) return new[] { "non_dlc11_official" };
        var groups = new List<string>();
        groups.Add(mustard ? (ketchup ? "both_sauces" : "mustard_only") : (ketchup ? "ketchup_only" : "no_sauce"));
        if (!recipe.isCustom) groups.Add("official");
        return groups.ToArray();
    }

    /// <summary>面粉/蛋家族（与前端 recipeKnowledge.ts 一致）：面粉系菜谱
    ///  （蛋糕/松饼/月饼/派/布丁，含 dlc09/dlc13 变体）的搅拌分组判定用。</summary>
    private static readonly HashSet<string> FlourIngredients = new HashSet<string>(StringComparer.Ordinal)
    {
        "FlourSO", "dlc09_flour", "dlc13_flour"
    };
    private static readonly HashSet<string> EggIngredients = new HashSet<string>(StringComparer.Ordinal)
    {
        "EggSO", "DLC05_Egg", "dlc09_egg", "dlc13_egg"
    };
    // 汉堡类需要煎制的肉排/鸡排叶食材（镜像 recipeGroups.ts BURGER_COOKED_INGREDIENTS）。
    private static readonly HashSet<string> BurgerCookedIngredients = new HashSet<string>(StringComparer.Ordinal)
    {
        "MeatSO", "dlc04_meat", "dlc10_meat", "dlc08_chicken", "NuggetChickenSO"
    };

    /// <summary>Utensil / workstation sets per cooking step (mirrors STEP_UTENSILS in build-catalog.mjs
    ///  and the web frontend). First entry is the station, last entry the actual cooking vessel.</summary>
    public static readonly Dictionary<string, string[]> StepUtensils = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        { "Pot", new[] { "Cooker", "Pot" } },
        { "FryingPan", new[] { "Cooker", "FryPan" } },
        { "DeepFatFryer", new[] { "FryingStation", "FrierBasket" } },
        { "OvenTray", new[] { "Oven" } },
        { "Steamer", new[] { "Cooker", "Steamer" } },
        { "Mixer", new[] { "Mixer", "MixerBowl", "Oven" } },
        { "Blender", new[] { "Blender", "BlenderCup" } },
        { "GriddlePan", new[] { "Campfire", "GriddlePan" } },
        { "KebabSkewer", new[] { "Barbeque", "Skewer" } },
        { "ToastingFork", new[] { "Campfire", "ToastingFork" } },
        { "MixingBowl", new[] { "Mixer", "MixerBowl" } },
        { "HotPot", new[] { "web_cooking_region_floorburner", "web_utensil_large_pot_01" } },
        { "RoastingTray", new[] { "Oven", "utensil_roasting_tray" } },
        // 蛋糕模具没有独立道具：容器就是搅拌碗（连碗进烤箱）
        { "OvenCakeTin", new[] { "Oven", "MixerBowl" } },
    };

    public static string[] UtensilsForStep(string step)
    {
        string[] utensils;
        if (!string.IsNullOrEmpty(step) && StepUtensils.TryGetValue(step, out utensils))
            return utensils;
        return new string[0];
    }

    private static bool ContainsAnyIngredient(string[] ids, HashSet<string> set)
    {
        if (ids == null)
            return false;
        for (int i = 0; i < ids.Length; i++)
        {
            if (set.Contains(ids[i]))
                return true;
        }
        return false;
    }

    /// <summary>Recipe-book ingredient grouping (mirrors computeCookingGroups in build-catalog.mjs).
    ///  Rules (evaluated in order):
    ///  - 半成品：直接按自身烹饪步骤成组。
    ///  - 煎锅中间产物覆盖：汉堡肉排 → FryingPan，面包胚/生菜保持生。
    ///  - 寿司：只有寿司米煮（Pot），鱼/虾/海苔生食，不进蒸笼。
    ///  - 卷饼：米饭煮，卷饼皮不处理，其余煎。
    ///  - 棉花糖饼干：只有棉花糖烤，其余不处理。
    ///  - 意面：意面煮，其余食材各自煎（分开成组）。
    ///  - 炸物：所有食材分别炸（分开成组）。
    ///  - 面糊/面团（含面粉，非蛋糕族）：全部食材一起搅拌；最终锅具图标作为标记组追加
    ///    （前端 mergeFinalMarkers 合并为一格双图标，如 烧麦 = 搅拌碗 + 蒸笼）。
    ///  - 蛋糕/布丁：面粉鸡蛋搅拌，其余进烤箱。 </summary>
    /// <summary>烹饪类子菜谱按出现次数计数（split 拆锅用），每次 ComputeCookingGroups
    ///  组成分支开始时清空。 </summary>
    private static readonly Dictionary<string, int> s_cookOccur = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>组成展开子组累加：key "step::compId"，同一子菜谱重复出现并入同一组，
    ///  不同子菜谱即使步骤相同也分开（顺序由 subOrder 保持）。
    ///  splitEach=true（纯烹饪类子菜谱，如两块煎肉排）：每次出现各自成组（key 追加 #n），
    ///  显示为两口锅。 </summary>
    private static void AddCompSubGroup(
        Dictionary<string, List<string>> subGroups,
        List<string> subOrder,
        string step,
        string compId,
        string[] ings,
        bool splitEach)
    {
        var key = step + "::" + compId;
        if (splitEach)
        {
            int n;
            s_cookOccur.TryGetValue(key, out n);
            n += 1;
            s_cookOccur[key] = n;
            key = key + "#" + n;
        }
        List<string> lst;
        if (!subGroups.TryGetValue(key, out lst))
        {
            lst = new List<string>();
            subGroups[key] = lst;
            subOrder.Add(key);
        }
        if (ings == null)
            return;
        foreach (var ing in ings)
            lst.Add(ing);
    }

    private static void AddCompSubGroup(
        Dictionary<string, List<string>> subGroups,
        List<string> subOrder,
        string step,
        string compId,
        string[] ings)
    {
        AddCompSubGroup(subGroups, subOrder, step, compId, ings, false);
    }

    private static bool IsFlourBranchRecipe(RecipeEntryDto recipe)
    {
        if (recipe == null || recipe.ingredients == null)
            return false;
        var flour = false;
        var egg = false;
        foreach (var i in recipe.ingredients)
        {
            if (FlourIngredients.Contains(i)) flour = true;
            if (EggIngredients.Contains(i)) egg = true;
        }
        return flour && egg;
    }

    /// <summary>Mixed 自定义菜谱是否走搅拌杯（BlenderCup）而非搅拌碗。
    ///  Web 果汁清空 cookingStepSO，仅靠 mixing=true 会误入 MixingBowl。</summary>
    private static bool IsBlenderMixRecipe(RecipeEntryDto recipe)
    {
        if (recipe == null || !recipe.mixing)
            return false;
        var step = recipe.cookingStep ?? "";
        if (step == "Blender")
            return true;
        if (step == "Mixer" || step == "MixingBowl")
            return false;
        if (IsFlourBranchRecipe(recipe))
            return false;
        if (!string.IsNullOrEmpty(step) && IsCookStep(step))
            return false;
        var type = recipe.type ?? "";
        var plating = recipe.platingStep ?? "";
        return type == "smoothie" || plating == "Glass";
    }

    public static RecipeCookingGroupDto[] ComputeCookingGroups(RecipeEntryDto recipe, List<RecipeEntryDto> allRecipes)
    {
        var finalStep = recipe != null ? recipe.cookingStep : "";
        var ingredients = recipe != null ? recipe.ingredients : null;
        var type = recipe != null ? recipe.type : "";
        var intermediate = recipe != null && recipe.intermediate;
        if (ingredients == null || ingredients.Length == 0)
            return new RecipeCookingGroupDto[0];

        // Web 意面家族（commonW5/pasta）：煮意面(Pot)+煎寿司鱼/虾(FryingPan) 的
        // 分步组成无法从扁平 ingredients 推断，按 id 显式给出（鲜鱼=鱼、鲜虾=虾、
        // 海鲜=鱼+虾），与 gen-commonw5-pasta.mjs 的 composition 一一对应。
        if (recipe != null &&
            (recipe.id == "Web_Seafood_Pasta" || recipe.id == "Web_Fish_Pasta" || recipe.id == "Web_Prawn_Pasta"))
        {
            var pastaGroups = new List<RecipeCookingGroupDto>
            {
                new RecipeCookingGroupDto { step = "Pot", utensils = UtensilsForStep("Pot"), ingredients = new[] { "PastaSO" } },
            };
            if (recipe.id != "Web_Prawn_Pasta")
                pastaGroups.Add(new RecipeCookingGroupDto { step = "FryingPan", utensils = UtensilsForStep("FryingPan"), ingredients = new[] { "SushiFishSO" } });
            if (recipe.id != "Web_Fish_Pasta")
                pastaGroups.Add(new RecipeCookingGroupDto { step = "FryingPan", utensils = UtensilsForStep("FryingPan"), ingredients = new[] { "PrawnSO" } });
            return pastaGroups.ToArray();
        }

        if (intermediate)
        {
            var step = IsCookStep(finalStep) ? finalStep : "";
            return new[]
            {
                new RecipeCookingGroupDto { step = step, utensils = UtensilsForStep(step), ingredients = ingredients }
            };
        }

        // Mixed 类型自定义菜谱：
        //  - 若自身烹饪步骤本身就是混合步骤（Blender / Mixer / MixingBowl），
        //    该步骤即搅拌本身 → 只显示该混合图标（单图标，如冰蓝莓沙 = 搅拌机）。
        //  - Web/官方果汁（Mixed + Glass 装盘 / type=smoothie）：无 cookingStep 时走 Blender。
        //  - 否则先搅拌（MixingBowl）再烹饪（最终步骤标记，并入同格双图标），
        //    例：面团+肉搅拌 → MixingBowl 组 + 烹饪步骤标记组。
        if (recipe != null && recipe.mixing)
        {
            var mixStep = finalStep;
            if (mixStep != "Blender" && mixStep != "Mixer" && mixStep != "MixingBowl")
                mixStep = IsBlenderMixRecipe(recipe) ? "Blender" : "MixingBowl";
            if (mixStep == "Blender" || mixStep == "Mixer" || mixStep == "MixingBowl")
            {
                return new[]
                {
                    new RecipeCookingGroupDto { step = mixStep, utensils = UtensilsForStep(mixStep), ingredients = ingredients }
                };
            }
            var mixGroups = new List<RecipeCookingGroupDto>
            {
                new RecipeCookingGroupDto { step = "MixingBowl", utensils = UtensilsForStep("MixingBowl"), ingredients = ingredients }
            };
            if (IsCookStep(finalStep))
                mixGroups.Add(new RecipeCookingGroupDto { step = finalStep, utensils = UtensilsForStep(finalStep), ingredients = new string[0] });
            return mixGroups.ToArray();
        }

        // 自定义菜谱的"工序"分组：按直接组成展开 —— 每个子菜谱（含烹饪步骤的）单独成组，
        // 互不合并；子菜谱为 Mixed（mixing）时即使无 cookingStep 也按 MixingBowl 成组（搅拌）；
        // 普通食材归生组。组成顺序即组顺序。
        // 例：「炸薯条+炸鱼排+蘑菇汤」套餐中炸薯条与炸鱼排即使同为 DeepFatFryer 也分开显示；
        //    CheesePrawn = 面糊（Mixed 子菜谱）搅拌 + 炸制（自身烹饪步骤标记）。
        // 有自身烹饪步骤（两阶段，如炒饭）：已烹饪子菜谱步骤作该食材角标（米 → Pot 角标），
        //    普通食材并入主框，自身步骤作主图标（煎锅）；仅搅拌子菜谱 → 搅拌框 + 自身步骤标记；
        //    全生食材组成（如 Fried2_Shrimp）→ 自身烹饪步骤包裹全部（单框）。
        // 纯叶食材组成（如汤的 TomatoSO/EggSO）不是子菜谱，不应走分步展开。
        // 布丁（pudding）组成只有面糊中间产物，展示与蛋糕一致（搅拌 + 烤箱），走面粉分支。
        if (recipe != null && recipe.compositionIds != null && recipe.compositionIds.Length > 0 &&
            !recipe.intermediate && type != "pudding")
        {
            var byId = new Dictionary<string, RecipeEntryDto>(StringComparer.Ordinal);
            if (allRecipes != null)
            {
                foreach (var r in allRecipes)
                {
                    if (r == null || string.IsNullOrEmpty(r.id))
                        continue;
                    if (!byId.ContainsKey(r.id))
                        byId[r.id] = r;
                }
            }

            bool hasStepSub = false;
            foreach (var cid in recipe.compositionIds)
            {
                RecipeEntryDto sub;
                if (string.IsNullOrEmpty(cid) || !byId.TryGetValue(cid, out sub) || sub == null)
                    continue;
                if (IsCookStep(sub.cookingStep) || sub.mixing)
                {
                    hasStepSub = true;
                    break;
                }
            }

            if (hasStepSub)
            {
                bool finalHasStep = IsCookStep(finalStep);
                var compResult = new List<RecipeCookingGroupDto>();
                var compPlain = new List<string>();
                var customMixSubIds = new List<string>();
                // subGroups: key "step::compId" → List<string>（可继续追加）；
                // subOrder 记录分组顺序，最终统一转成 DTO。
                var subGroups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                var subOrder = new List<string>();
                s_cookOccur.Clear();
                foreach (var compId in recipe.compositionIds)
                {
                    if (string.IsNullOrEmpty(compId))
                        continue;
                    RecipeEntryDto sub;
                    if (byId.TryGetValue(compId, out sub) && sub != null &&
                        sub.ingredients != null && sub.ingredients.Length > 0)
                    {
                        var subCook = IsCookStep(sub.cookingStep) ? sub.cookingStep : "";
                        if (sub.mixing && subCook != "")
                        {
                            // 搅拌+烹饪的中间产物（如 搅拌+烤箱）：搅拌组 + 紧随的空标记组，
                            // 前端 mergeFinalMarkers 合并为一格双图标（搅拌碗 + 烹饪步骤）
                            AddCompSubGroup(subGroups, subOrder, "MixingBowl", compId, sub.ingredients);
                            AddCompSubGroup(subGroups, subOrder, subCook, compId, new string[0]);
                            continue;
                        }
                        var subStep = subCook != "" ? subCook : (sub.mixing ? "MixingBowl" : "");
                        if (sub.isCustom && sub.mixing && subCook == "")
                            customMixSubIds.Add(compId);
                        if (subStep == "")
                        {
                            foreach (var ing in sub.ingredients)
                                compPlain.Add(ing);
                            continue;
                        }
                        // 纯烹饪类子菜谱（煎肉排/炸物）：每次出现各自成锅，不并入同组
                        AddCompSubGroup(subGroups, subOrder, subStep, compId, sub.ingredients, subCook != "" && !sub.mixing);
                    }
                    else
                    {
                        compPlain.Add(compId);
                    }
                }

                if (finalHasStep)
                {
                    // 两阶段烹饪：搅拌子菜谱保留独立搅拌框；已烹饪子菜谱步骤作食材角标并入主框
                    var badgeMap = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    var mainIngs = new List<string>();
                    var keepBoxes = new List<RecipeCookingGroupDto>();
                    foreach (var key in subOrder)
                    {
                        var lst = subGroups[key];
                        var step = key.Substring(0, key.IndexOf("::", StringComparison.Ordinal));
                        // Mixer / MixingBowl 都是搅拌步骤（如月饼引用的面糊 Mixer 中间产物）
                        if (step == "MixingBowl" || step == "Mixer")
                        {
                            keepBoxes.Add(new RecipeCookingGroupDto { step = step, utensils = UtensilsForStep(step), ingredients = lst.ToArray() });
                            continue;
                        }
                        // 搅拌+烹饪子菜谱的空标记组（烹饪步骤）：跟随搅拌框，
                        // 前端 mergeFinalMarkers 并入同格双图标
                        if (lst.Count == 0)
                        {
                            keepBoxes.Add(new RecipeCookingGroupDto { step = step, utensils = UtensilsForStep(step), ingredients = new string[0] });
                            continue;
                        }
                        foreach (var ing in lst)
                        {
                            mainIngs.Add(ing);
                            List<string> steps;
                            if (!badgeMap.TryGetValue(ing, out steps))
                            {
                                steps = new List<string>();
                                badgeMap[ing] = steps;
                            }
                            steps.Add(step);
                        }
                    }
                    foreach (var ing in compPlain)
                        mainIngs.Add(ing);
                    // 终锅只有自定义 Mixed 节点时不单独成框（节点无食材图标，会变成空白炸篮/蒸笼）。
                    // 留空标记，前端 mergeFinalMarkers 把终锅图标并到搅拌框。已有其他食材时仍放入节点。
                    if (mainIngs.Count > 0)
                    {
                        foreach (var customMixSubId in customMixSubIds)
                            mainIngs.Add(customMixSubId);
                    }

                    compResult.AddRange(keepBoxes);
                    if (mainIngs.Count > 0)
                    {
                        var stepsArr = new List<RecipeIngredientStepDto>();
                        foreach (var kv in badgeMap)
                            stepsArr.Add(new RecipeIngredientStepDto { ingredient = kv.Key, steps = kv.Value.ToArray() });
                        compResult.Add(new RecipeCookingGroupDto
                        {
                            step = finalStep,
                            utensils = UtensilsForStep(finalStep),
                            ingredients = mainIngs.ToArray(),
                            ingredientSteps = stepsArr.Count > 0 ? stepsArr.ToArray() : null
                        });
                    }
                    else if (keepBoxes.Count > 0)
                    {
                        // 只有搅拌子菜谱（如 CheesePrawn）：自身烹饪步骤作为标记组（并入同格双图标）
                        compResult.Add(new RecipeCookingGroupDto { step = finalStep, utensils = UtensilsForStep(finalStep), ingredients = new string[0] });
                    }
                    else
                    {
                        // 组成全是生食材：当前烹饪步骤包裹全部（如 Fried2_Shrimp 鱼虾同框）
                        compResult.Add(new RecipeCookingGroupDto { step = finalStep, utensils = UtensilsForStep(finalStep), ingredients = compPlain.ToArray() });
                    }
                }
                else
                {
                    if (compPlain.Count > 0)
                        compResult.Insert(0, new RecipeCookingGroupDto { step = "", utensils = new string[0], ingredients = compPlain.ToArray() });
                    foreach (var key in subOrder)
                    {
                        var lst = subGroups[key];
                        var step = key.Substring(0, key.IndexOf("::", StringComparison.Ordinal));
                        compResult.Add(new RecipeCookingGroupDto { step = step, utensils = UtensilsForStep(step), ingredients = lst.ToArray() });
                    }
                }
                return compResult.ToArray();
            }
            // 全生食材组成 + 自身烹饪步骤：包裹全部（如 Fried2_Shrimp 鱼虾同框）
            if (IsCookStep(finalStep))
            {
                var allIngs = recipe.ingredients != null && recipe.ingredients.Length > 0
                    ? recipe.ingredients
                    : recipe.compositionIds;
                return new[]
                {
                    new RecipeCookingGroupDto { step = finalStep, utensils = UtensilsForStep(finalStep), ingredients = allIngs }
                };
            }
        }

        var prep = new Dictionary<string, string>(StringComparer.Ordinal); // ingredient -> step ("" = raw)

        if (finalStep == "FryingPan")
        {
            var candidates = new List<RecipeEntryDto>();
            if (allRecipes != null)
            {
                foreach (var r in allRecipes)
                {
                    if (!r.intermediate || !IsCookStep(r.cookingStep))
                        continue;
                    if (r.cookingStep != "FryingPan" && r.cookingStep != "MixingBowl")
                        continue;
                    if (r.ingredients == null || r.ingredients.Length == 0)
                        continue;
                    bool subset = true;
                    foreach (var ing in r.ingredients)
                    {
                        if (Array.IndexOf(ingredients, ing) < 0)
                        {
                            subset = false;
                            break;
                        }
                    }
                    if (subset)
                        candidates.Add(r);
                }
            }
            candidates.Sort((a, b) =>
            {
                int c = b.ingredients.Length.CompareTo(a.ingredients.Length);
                if (c != 0)
                    return c;
                return string.Compare(a.id, b.id, StringComparison.Ordinal);
            });
            foreach (var cand in candidates)
            {
                foreach (var ing in cand.ingredients)
                {
                    if (!prep.ContainsKey(ing))
                        prep[ing] = cand.cookingStep;
                }
            }
        }

        // 食材本身是半成品（如月饼引用搅拌面糊 dlc13_mixedflouregg*）：
        // 按半成品自身的烹饪步骤成组；最终烹饪步骤（烤箱）作为标记组追加。
        bool interBranch = false;
        if (allRecipes != null)
        {
            var interById = new Dictionary<string, RecipeEntryDto>(StringComparer.Ordinal);
            foreach (var r in allRecipes)
            {
                if (r == null || string.IsNullOrEmpty(r.id) || interById.ContainsKey(r.id))
                    continue;
                interById[r.id] = r;
            }
            foreach (var ing in ingredients)
            {
                RecipeEntryDto sub;
                if (interById.TryGetValue(ing, out sub) && sub != null &&
                    sub.intermediate && IsCookStep(sub.cookingStep))
                {
                    if (!prep.ContainsKey(ing))
                        prep[ing] = sub.cookingStep;
                    interBranch = true;
                }
            }
        }

        bool flourBranch = false;
        string finalMarkerStep = "";
        var cakeLike = type == "cake" || type == "pudding";
        if (type == "sushi")
        {
            // 实际菜谱：寿司米进煮锅（BoiledSushiRice = Pot），鱼/虾/海苔生食，不进蒸笼。
            foreach (var ing in ingredients)
                prep[ing] = (ing == "SushiRiceSO" || ing == "RiceSO") ? "Pot" : "";
        }
        else if (type == "burrito")
        {
            foreach (var ing in ingredients)
            {
                prep[ing] = ing == "TortillaSO"
                    ? ""
                    : (ing == "SushiRiceSO" || ing == "RiceSO") ? "Pot" : "FryingPan";
            }
        }
        else if (type == "smores")
        {
            foreach (var ing in ingredients)
                prep[ing] = ing == "DLC05_Marshmallow" ? "ToastingFork" : "";
        }
        else if (finalStep == "Pot" && Array.IndexOf(ingredients, "PastaSO") >= 0)
        {
            foreach (var ing in ingredients)
                prep[ing] = ing == "PastaSO" ? "Pot" : "FryingPan";
        }
        else if (type == "hotdog")
        {
            // 只有热狗肠需要煮；洋葱单独煎；面包/芥末/番茄酱无需烹饪
            // （含 common03 正式版新 id：DLC08_Frankfurter 等）
            foreach (var ing in ingredients)
            {
                if (ing == "frankfurter" || ing == "dlc11_frankfurter" || ing == "DLC08_Frankfurter")
                    prep[ing] = "Pot";
                else if (ing == "dlc08_onion" || ing == "dlc11_onion")
                    prep[ing] = "FryingPan";
                else
                    prep[ing] = "";
            }
        }
        else if (type == "burger")
        {
            // 汉堡：只有肉排/鸡排需要煎（FryingPan）；面包/菠萝/生菜/番茄/黄瓜/芝士保持生。
            // 多块肉排各自成锅（下方 splitPerIngredient 处理）。
            foreach (var ing in ingredients)
                prep[ing] = BurgerCookedIngredients.Contains(ing) ? "FryingPan" : "";
        }
        else if (type == "hotchocolate")
        {
            // 全程只有牛奶+巧克力需要煮；奶油/棉花糖是单独的（无需烹饪）
            foreach (var ing in ingredients)
            {
                if (ing == "milk" || ing == "dlc09_milk" || ing == "DLC03_Milk" || ing == "dlc03_chocolate" || ing == "dlc09_chocolate" || ing == "DLC03_Chocolate")
                    prep[ing] = "Pot";
                else
                    prep[ing] = "";
            }
        }
        else if (type == "float")
        {
            // 冰淇淋汽水：汽水单独（无需搅拌）；牛奶/口味/冰块进搅拌机（Blender）
            foreach (var ing in ingredients)
            {
                if (ing == "orangesoda" || ing == "rootbeer" || ing == "DLC11_OrangeSoda" || ing == "DLC11_RootBeer")
                    prep[ing] = "";
                else
                    prep[ing] = "Blender";
            }
        }
        else if ((finalStep == "DeepFatFryer" && type != "donut") || (type == "fry" && !IsCookStep(finalStep)))
        {
            // 名称前缀推断的 fry（如 FriedEgg）不得覆盖显式烹饪步骤（FryingPan 等）
            // 甜甜圈走搅拌+炸篮分支（下方 flourBranch）
            foreach (var ing in ingredients)
                prep[ing] = "DeepFatFryer";
        }
        else if (cakeLike || (ContainsAnyIngredient(ingredients, FlourIngredients) && finalStep != "Mixer" && finalStep != "MixingBowl"))
        {
            // 蛋糕/布丁、面糊/面团（松饼/烧麦）：**全部食材一起进搅拌碗**，终锅退化为空标记组
            //   —— bundle 实测原版就是这条链：SteamedSpecial_Carrot ← MixedFlourCarrot
            //   （面粉+胡萝卜整体搅拌）→ Steamer；Pancake_Chocolate ← MixedFlourEggChocolate
            //   （面粉+蛋+巧克力整体搅拌）→ FryingPan。此前把非面粉食材丢进终锅，既让卡片
            //   显示成两个独立框，也让自动填充往蒸笼/煎锅塞生食材（顶掉原版 lookup）。
            // 面粉/蛋判定用全家族集合（FlourSO/dlc09/dlc13 变体）。
            flourBranch = true;
            finalMarkerStep = cakeLike ? "OvenTray" : (IsCookStep(finalStep) ? finalStep : "");
            foreach (var ing in ingredients)
                prep[ing] = "MixingBowl";
        }

        bool anyAssigned = false;
        foreach (var kv in prep)
        {
            if (kv.Value != "")
            {
                anyAssigned = true;
                break;
            }
        }
        var fallbackStep = anyAssigned ? "" : (IsCookStep(finalStep) ? finalStep : "");
        foreach (var ing in ingredients)
        {
            if (!prep.ContainsKey(ing))
                prep[ing] = fallbackStep;
        }

        var groupMap = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var ing in ingredients)
        {
            var st = prep[ing];
            List<string> lst;
            if (!groupMap.TryGetValue(st, out lst))
            {
                lst = new List<string>();
                groupMap[st] = lst;
                order.Add(st);
            }
            lst.Add(ing);
        }

        var ordered = new List<string>();
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] != "")
                ordered.Add(order[i]);
        }
        string markerStep = "";
        if (flourBranch && !string.IsNullOrEmpty(finalMarkerStep))
            markerStep = finalMarkerStep;
        else if ((flourBranch || interBranch) && IsCookStep(finalStep))
            markerStep = finalStep;
        if (!string.IsNullOrEmpty(markerStep) && IsCookStep(markerStep) && !groupMap.ContainsKey(markerStep) && order.Count > 0)
            ordered.Add(markerStep);

        bool splitPerIngredient = (finalStep == "DeepFatFryer" && type != "donut") ||
            (type == "fry" && !IsCookStep(finalStep)) ||
            (finalStep == "Pot" && Array.IndexOf(ingredients, "PastaSO") >= 0) ||
            type == "burger";

        var result = new List<RecipeCookingGroupDto>();
        List<string> raw;
        if (groupMap.TryGetValue("", out raw) && raw.Count > 0)
            result.Add(new RecipeCookingGroupDto { step = "", utensils = new string[0], ingredients = raw.ToArray() });
        for (int i = 0; i < ordered.Count; i++)
        {
            var st = ordered[i];
            List<string> lst;
            groupMap.TryGetValue(st, out lst);
            var ings = lst ?? new List<string>();
            if (splitPerIngredient && st != "" && ings.Count > 1)
            {
                for (int j = 0; j < ings.Count; j++)
                {
                    result.Add(new RecipeCookingGroupDto
                    {
                        step = st,
                        utensils = UtensilsForStep(st),
                        ingredients = new[] { ings[j] }
                    });
                }
            }
            else
            {
                result.Add(new RecipeCookingGroupDto
                {
                    step = st,
                    utensils = UtensilsForStep(st),
                    ingredients = ings.ToArray()
                });
            }
        }
        return result.ToArray();
    }

    private struct Entry
    {
        public string Step;
        public string[] Ingredients;
        /** 直接组成 id（食材/子菜谱混合，如 md_* 套餐 = 面包+煎肉排+炸薯条）；空 = 无组成信息。 */
        public string[] Composition;
        /** 装盘容器 id（Plate / Glass / Mug；"" = 无/未知）。 */
        public string Plating;
        /** score=0 但允许作为订单菜谱（如 DLC08_chickenburger 单点鸡肉汉堡）。 */
        public bool Orderable;
    }

#pragma warning disable 0649 // fields assigned by JsonUtility deserialization
    [Serializable]
    private class KnowledgeDoc
    {
        public int schemaVersion;
        public string[] cookSteps;
        public string[] skip;
        public KnowledgeEntry[] recipes;
    }

    [Serializable]
    private class KnowledgeEntry
    {
        public string id;
        public string step;
        public string[] ingredients;
        public string[] composition;
        public string plating;
        public bool orderable;
    }
#pragma warning restore 0649

    private static Dictionary<string, Entry> _originals;
    private static HashSet<string> _skip;
    private static HashSet<string> _cookSteps;
    private static bool _loaded;
    private static bool _knowledgeFileLoaded;
    private static DateTime _lastWriteTime;

    /// <summary>False when the shared JSON is missing/unreadable and hardcoded fallback tables are in use.</summary>
    public static bool KnowledgeFileLoaded
    {
        get
        {
            EnsureLoaded();
            return _knowledgeFileLoaded;
        }
    }

    private static void EnsureLoaded()
    {
        var path = KnowledgePath();
        var writeTime = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
        if (_loaded && writeTime == _lastWriteTime)
            return;
        _loaded = true;
        _lastWriteTime = writeTime;

        if (TryLoadFromJson(out _originals, out _skip, out _cookSteps))
        {
            _knowledgeFileLoaded = true;
            return;
        }
        _knowledgeFileLoaded = false;

        _originals = BuildOriginals();
        _skip = new HashSet<string>();
        _cookSteps = new HashSet<string>
        {
            "FryingPan", "Pot", "OvenTray", "DeepFatFryer", "Steamer", "Mixer",
        };
    }

    private static string KnowledgePath()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "../layout-editor/scripts/data/recipe-knowledge.json"));
    }

    private static bool TryLoadFromJson(out Dictionary<string, Entry> originals, out HashSet<string> skip, out HashSet<string> cookSteps)
    {
        originals = null;
        skip = null;
        cookSteps = null;

        var path = KnowledgePath();
        if (!File.Exists(path))
            return false;

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch
        {
            return false;
        }

        KnowledgeDoc doc;
        try
        {
            doc = JsonUtility.FromJson<KnowledgeDoc>(text);
        }
        catch
        {
            return false;
        }
        if (doc == null)
            return false;

        originals = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if (doc.recipes != null)
        {
            foreach (var r in doc.recipes)
            {
                if (r == null || string.IsNullOrEmpty(r.id))
                    continue;
                originals[r.id] = new Entry
                {
                    Step = r.step ?? "",
                    Ingredients = r.ingredients ?? new string[0],
                    Composition = r.composition ?? new string[0],
                    Plating = r.plating ?? "",
                    Orderable = r.orderable,
                };
            }
        }

        skip = new HashSet<string>(doc.skip ?? new string[0]);
        cookSteps = new HashSet<string>(doc.cookSteps ?? new string[0]);
        return true;
    }

    /// <summary>Reload the JSON knowledge file (e.g. after editing it).</summary>
    public static void InvalidateCache()
    {
        _loaded = false;
    }

    private static Dictionary<string, Entry> BuildOriginals()
    {
        var d = new Dictionary<string, Entry>();

        Put(d, "Burger_Plain_SO", "FryingPan", "DLC02_ChoppedBun", "MeatSO");
        Put(d, "Burger_Cheese_SO", "FryingPan", "DLC02_ChoppedBun", "CheeseSO", "MeatSO");
        Put(d, "Burger_LettuceTomato_SO", "FryingPan", "DLC02_ChoppedBun", "LettuceSO", "TomatoSO", "MeatSO");
        Put(d, "Burger_CheeseLettuce_SO", "FryingPan", "DLC02_ChoppedBun", "CheeseSO", "LettuceSO", "MeatSO");

        // 原版 BoiledRice 用普通米；统一 / 双馅卷饼从各自的配方读取 SushiRiceSO。
        Put(d, "Burrito_Chicken_SO", "FryingPan", "TortillaSO", "RiceSO", "BurritoChickenSO");
        Put(d, "Burrito_Meat_SO", "FryingPan", "TortillaSO", "RiceSO", "BurritoMeatSO");
        Put(d, "Burrito_Mushroom_SO", "FryingPan", "TortillaSO", "RiceSO", "MushroomSO");

        Put(d, "Cake_Plain_SO", "FryingPan", "FlourSO", "EggSO");
        Put(d, "Cake_Honey_SO", "Mixer", "FlourSO", "EggSO", "HoneycombSO");
        Put(d, "Cake_Chocolate_SO", "FryingPan", "FlourSO", "EggSO", "ChocolateSO");
        Put(d, "Cake_HoneyCarrot_SO", "Mixer", "FlourSO", "EggSO", "HoneycombSO", "CarrotSO");
        Put(d, "Cake_HoneyChocolate_SO", "Mixer", "FlourSO", "EggSO", "HoneycombSO", "ChocolateSO");

        Put(d, "Fry_Chips_SO", "DeepFatFryer", "PotatoSO");
        Put(d, "Fry_Chicken_SO", "DeepFatFryer", "NuggetChickenSO");
        Put(d, "Fry_All_SO", "DeepFatFryer", "PotatoSO", "NuggetChickenSO");

        Put(d, "OnionCarrotPotatoSoup_SO", "Pot", "OnionSO", "CarrotSO", "PotatoSO");

        Put(d, "Pasta_Marinara_SO", "Pot", "PastaSO", "FishSO", "PrawnSO");
        // 肉酱意面用的是绞肉 BurritoMeat（uID 19964），不是肉排 Meat（12958）：
        // bundle 实测 Pasta_MeatOnly_New = Composite([BoiledPasta, FriedBurritoMeat])，
        // 而 FriedBurritoMeat = Cooked([BurritoMeat], FryingPan)。写成 MeatSO 会让煎好的
        // 肉排与意面在盘子里合不上（结构不匹配），订单永远无法完成。
        Put(d, "Pasta_MeatOnly_SO", "Pot", "PastaSO", "BurritoMeatSO");
        Put(d, "Pasta_MushroomOnly_SO", "Pot", "PastaSO", "MushroomSO");
        // 番茄意面的番茄是意面番茄 PastaTomato（uID 16506），不是沙拉番茄 Tomato（15580）：
        // bundle 实测 Pasta_TomatoOnly_New = Mixed([BoiledPasta, PanFriedTomatoes])，
        // PanFriedTomatoes = Cooked([PastaTomato], FryingPan)。写成 TomatoSO 会让普通番茄
        // 进煎锅（自动填充白名单放行），煎出的 Cooked(Tomato) 在 matchlist 中没有
        // platingStep=Plate 的装盘节点 → 盘子接不住煎番茄（GetOrderPlatingPrefab 返回 null）。
        Put(d, "Pasta_TomatoOnly_SO", "Pot", "PastaSO", "PastaTomatoSO");

        Put(d, "Pizza_Plain_SO", "OvenTray", "DLC05_Dough", "TomatoSO", "CheeseSO");
        Put(d, "Pizza_Peperoni_SO", "OvenTray", "DLC05_Dough", "TomatoSO", "CheeseSO", "PepperoniSO");
        Put(d, "Pizza_Chicken_SO", "OvenTray", "DLC05_Dough", "TomatoSO", "CheeseSO", "ChickenSO");
        Put(d, "Pizza_Olives", "OvenTray", "DoughSO", "TomatoSO", "CheeseSO", "Olive");

        Put(d, "Salad_Plain_SO", "", "LettuceSO", "TomatoSO", "OnionSO");
        Put(d, "Salad_Cucumber_SO", "", "LettuceSO", "TomatoSO", "CucumberSO");
        Put(d, "Salad_Tomato_SO", "", "LettuceSO", "TomatoSO");

        Put(d, "Steamed_Carrot_SO", "Steamer", "FlourSO", "CarrotSO");
        Put(d, "Steamed_Fish_SO", "Steamer", "FishSO");
        Put(d, "Steamed_Meat_SO", "Steamer", "FlourSO", "MeatSO");
        Put(d, "Steamed_Prawns_SO", "Steamer", "FlourSO", "PrawnSO");

        Put(d, "Sushi_PlainFish_SO", "Pot", "SeaweedSO", "SushiRiceSO", "SushiFishSO");
        Put(d, "Sushi_PlainPrawn_SO", "Pot", "SeaweedSO", "SushiRiceSO", "SushiPrawnSO");
        Put(d, "Sushi_Cucumber_SO", "Pot", "SeaweedSO", "SushiRiceSO", "CucumberSO");
        Put(d, "Sushi_Fish_SO", "Pot", "SeaweedSO", "SushiRiceSO", "SushiFishSO");
        Put(d, "Sushi_All_SO", "Pot", "SeaweedSO", "SushiRiceSO", "SushiFishSO", "CucumberSO");

        return d;
    }

    private static void Put(Dictionary<string, Entry> d, string id, string step, params string[] ings)
    {
        d[id] = new Entry { Step = step, Ingredients = ings };
    }

    public static bool TryGetOriginal(string id, out string step, out string[] ingredients)
    {
        EnsureLoaded();
        Entry e;
        if (id != null && _originals.TryGetValue(id, out e))
        {
            step = e.Step;
            ingredients = e.Ingredients;
            return true;
        }
        step = "";
        ingredients = new string[0];
        return false;
    }

    /// <summary>官方菜谱完整知识条目（步骤/叶食材/直接组成/装盘/可点单覆盖）。
    ///  供 ScanRecipes 下发 compositionIds/platingStep 给前端（与 build-catalog.mjs 静态输出对齐）。</summary>
    public static bool TryGetOriginalEntry(string id, out string step, out string[] ingredients,
        out string[] composition, out string plating, out bool orderable)
    {
        EnsureLoaded();
        Entry e;
        if (id != null && _originals.TryGetValue(id, out e))
        {
            step = e.Step;
            ingredients = e.Ingredients;
            composition = e.Composition ?? new string[0];
            plating = e.Plating ?? "";
            orderable = e.Orderable;
            return true;
        }
        step = "";
        ingredients = new string[0];
        composition = new string[0];
        plating = "";
        orderable = false;
        return false;
    }

    /// <summary>Recipes listed in knowledge skip[] (score-0 optional/model variants) are excluded from catalogs.</summary>
    public static bool IsSkipped(string id)
    {
        EnsureLoaded();
        return id != null && _skip.Contains(id);
    }

    public static List<string> CustomIngredients(CustomRecipeSO so)
    {
        var ids = new List<string>();
        Collect(so, ids, new HashSet<UnityEngine.Object>());
        return ids;
    }

    public static bool IsCookStep(string step)
    {
        EnsureLoaded();
        return !string.IsNullOrEmpty(step) && _cookSteps.Contains(step);
    }

    public static void CustomStats(CustomRecipeSO so, out int ingredientCount, out int cookingStepCount)
    {
        var ings = 0;
        var cooks = 0;
        CollectStats(so, ref ings, ref cooks, new HashSet<UnityEngine.Object>());
        ingredientCount = ings;
        cookingStepCount = cooks;
    }

    private static List<ScriptableObject> BuildTraversalEntries(CustomRecipeSO so)
    {
        var entries = new List<ScriptableObject>();
        if (so.compositionSOs != null)
            entries.AddRange(so.compositionSOs);
        if (LayoutEditorOptionalRecipe.IsAssembly(so))
            LayoutEditorOptionalRecipe.CollectAssemblyIngredientRefs(so, entries);
        else if (so.optionalSOs != null)
            entries.AddRange(so.optionalSOs);
        return entries;
    }

    private static void CollectStats(CustomRecipeSO so, ref int ings, ref int cooks, HashSet<UnityEngine.Object> seen)
    {
        if (so == null || !seen.Add(so))
            return;
        if (so.cookingStepSO != null && IsCookStep(CustomCookingStep(so)))
            cooks++;
        var entries = BuildTraversalEntries(so);
        foreach (var c in entries)
        {
            if (c == null)
                continue;
            var sub = c as CustomRecipeSO;
            if (sub != null)
            {
                CollectStats(sub, ref ings, ref cooks, seen);
                continue;
            }
            // 官方成品菜：按底层叶食材计数（与 Collect 的展开口径一致）
            var official = c as PseudoPrefabSORecipe;
            if (official != null)
            {
                var officialPath = AssetDatabase.GetAssetPath(official);
                var pathKey = string.IsNullOrEmpty(officialPath) ? "" : Path.GetFileNameWithoutExtension(officialPath);
                string ostep;
                string[] oings;
                if (TryGetOriginal(pathKey, out ostep, out oings) ||
                    TryGetOriginal(official.prefabName + "_SO", out ostep, out oings) ||
                    TryGetOriginal(official.prefabName, out ostep, out oings))
                {
                    ings += oings.Length;
                    continue;
                }
            }
            ings++;
        }
        seen.Remove(so); // 只阻断环，同一份备料出现两次应计两份。
    }

    public static string CustomCookingStep(CustomRecipeSO so)
    {
        if (so == null || so.cookingStepSO == null)
            return "";
        var path = AssetDatabase.GetAssetPath(so.cookingStepSO);
        return string.IsNullOrEmpty(path) ? "" : Path.GetFileNameWithoutExtension(path);
    }

    private static void Collect(CustomRecipeSO so, List<string> ids, HashSet<UnityEngine.Object> seen)
    {
        if (so == null || !seen.Add(so))
            return;
        var entries = BuildTraversalEntries(so);
        foreach (var c in entries)
        {
            if (c == null)
                continue;
            var sub = c as CustomRecipeSO;
            if (sub != null)
            {
                Collect(sub, ids, seen);
                continue;
            }
            // 官方成品菜（PseudoPrefabSORecipe）：展开为底层叶食材（对齐
            //  LayoutEditorAllIngredientsFill.CollectCustomRecipeIngredients），
            //  而不是把菜谱 id 本身当食材——否则菜谱管理里会把它错当成食材箱。
            var official = c as PseudoPrefabSORecipe;
            if (official != null)
            {
                var officialPath = AssetDatabase.GetAssetPath(official);
                var pathKey = string.IsNullOrEmpty(officialPath) ? "" : Path.GetFileNameWithoutExtension(officialPath);
                string ostep;
                string[] oings;
                if (TryGetOriginal(pathKey, out ostep, out oings) ||
                    TryGetOriginal(official.prefabName + "_SO", out ostep, out oings) ||
                    TryGetOriginal(official.prefabName, out ostep, out oings))
                {
                    foreach (var ing in oings)
                        if (!string.IsNullOrEmpty(ing))
                            ids.Add(ing);
                    continue;
                }
            }
            var path = AssetDatabase.GetAssetPath(c);
            if (string.IsNullOrEmpty(path))
                continue;
            var fileId = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(fileId))
                continue;
            // 规范化为目录 id（DLC11_Cucumber → dlc11_cucumber，与食材字典/前端
            // INGREDIENT_ALIASES 同一套规则）：否则菜谱卡片直接显示未翻译的文件名，
            // 且 BurgerCookedIngredients 等小写白名单匹配不到（煎制分组失效）。
            var pseudo = c as PseudoPrefabSO;
            ids.Add(pseudo != null
                ? LayoutEditorCatalogApi.IngredientCatalogId(pseudo, fileId)
                : fileId);
        }
        seen.Remove(so);
    }

    /// <summary>common03 通用菜谱分数估算：分数 = 20 × 食材种类数 + 烹调难度加成，
    ///  clamp [20,120]、级距 20（对齐游戏攻略：材料越多越高、烹调越麻烦越高）。
    ///  加成：搅拌+烘焙(蛋糕/派/月饼/布丁)=40；搅拌+煎炸(松饼/甜甜圈)=40；搅拌步骤=60；
    ///  煮/炸/蒸/烤/火锅/烤串/搅拌机(Blender)=20；组装/切菜/煎(FryingPan)=0。</summary>
    public static int EstimateCommon03RecipeScore(string id, string step, string[] ingredients)
    {
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        if (ingredients != null)
        {
            foreach (var i in ingredients)
                if (!string.IsNullOrEmpty(i))
                    distinct.Add(i);
        }
        var lower = (id ?? "").ToLowerInvariant();
        int bonus;
        // 先判「搅拌+煎/炸」再判「搅拌+烤」（pancake 含 cake 子串，顺序关键）
        if (lower.Contains("pancake") || lower.Contains("donut"))
            bonus = 40;
        else if (lower.Contains("cake") || lower.Contains("pie") || lower.Contains("moonpie") || lower.Contains("pudding"))
            bonus = 40;
        else if (step == "Mixer" || step == "MixingBowl" || step == "OvenCakeTin")
            bonus = 60;
        else if (step == "Pot" || step == "OvenTray" || step == "Steamer" || step == "DeepFatFryer"
            || step == "RoastingTray" || step == "HotPot" || step == "KebabSkewer" || step == "ToastingFork"
            || step == "GriddlePan" || step == "Blender")
            bonus = 20;
        else
            bonus = 0;
        var score = 20 * distinct.Count + bonus;
        return Mathf.Clamp(score, 20, 120);
    }
}
