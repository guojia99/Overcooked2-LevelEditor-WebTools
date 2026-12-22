using System;
using System.Collections.Generic;
using System.IO;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

public static class LayoutEditorCatalogApi
{
    /// <summary>commonW2 共享库内**非汉堡**分类（fry/ 炸物、pasta/ 意面…）的 food group id。
    ///  库内 custom_recipes/burger/ 子树仍为 "burger"（🍔 Burger大全）。
    ///  ⚠ 三处同步：本常量 ↔ 前端 ingredientLabels.ts 的 FOOD_GROUP_ZH ↔ recipeList.ts 徽标分支。</summary>
    internal const string CommonW2Group = "commonw2";

    /// <summary>commonW3 Web 扩展菜谱共享库（沙拉大全 + Web 果汁大全）的 food group id。
    ///  ⚠ 三处同步：本常量 ↔ 前端 ingredientLabels.ts 的 FOOD_GROUP_ZH ↔ recipeList.ts 徽标分支。</summary>
    internal const string CommonW3Group = "commonw3";

    /// <summary>commonW5 卷饼菜谱共享库（Web_Burrito_*）的 food group id。
    ///  ⚠ 三处同步：本常量 ↔ 前端 ingredientLabels.ts 的 FOOD_GROUP_ZH ↔ recipeList.ts 徽标分支。</summary>
    internal const string CommonW5Group = "commonw5";
    internal const string CommonW6Group = "commonw6";

    /// <summary>meta 直读 guid 与 AssetDatabase 注册 guid 脱同步（插件直写 meta /
    ///  陈旧内存注册）时强制重导入修复，返回 AssetDatabase 认可的 guid。
    ///  保存菜谱时 GUIDToAssetPath 依赖 AssetDatabase 映射，此处必须保证一致。</summary>
    private static string HealGuidDesync(string assetPath, string metaGuid)
    {
        var dbGuid = AssetDatabase.AssetPathToGUID(assetPath);
        if (dbGuid == metaGuid)
            return metaGuid;
        LayoutEditorLog.LogWarning("[Catalog] guid 脱同步（meta=" + metaGuid + ", AssetDatabase="
            + (string.IsNullOrEmpty(dbGuid) ? "<未注册>" : dbGuid) + "），强制重导入: " + assetPath);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        var after = AssetDatabase.AssetPathToGUID(assetPath);
        if (string.IsNullOrEmpty(after))
            LayoutEditorLog.LogWarning("[Catalog] 重导入后 guid 仍无法解析: " + assetPath);
        return string.IsNullOrEmpty(after) ? metaGuid : after;
    }

    public static IngredientCatalogDto ScanIngredients(string levelSet = null, bool readOnly = false)
    {
        var list = new List<IngredientEntryDto>();
        var roots = new List<string>
        {
            "Assets/common01/food/Ingredients",
            "Assets/common02/food/Ingredients",
            // 通用内容源库（Assets/common03）：与 common01/common02 同级直接扫描。
            "Assets/common03/food/Ingredients",
            // 编辑器增量库（Assets/commonW1）：dlc11_ketchup/mustard 等上游已删、按需保留的
            // 用户食材包装（与 build-catalog.mjs 静态目录同源；缺扫会让 dlc11 酱料机白名单
            // 在桥在线时整体失效 → auditDispenserWhitelists 误报、选择弹窗退化为全食材）。
            "Assets/commonW1/pseudo_prefab_so/dlc11/food",
            // Web 食材增量库（Assets/commonW5）：辣椒 / 茶叶 / 葱（本地 prefab 直引）。
            "Assets/commonW5/pseudo_prefab_so/food"
        };
        roots.AddRange(LayoutEditorLevelAdminApi.LevelSetCustomIngredientFolders(levelSet));

        var seen = new HashSet<string>();

        foreach (var root in roots)
        {
            foreach (var asset in LayoutEditorLevelAdminApi.ScanAssetsByScript(root, LayoutEditorLevelAdminApi.PseudoPrefabScriptGuid))
            {
                if (!seen.Add(asset.guid))
                    continue;

                var path = asset.assetPath;
                var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
                if (so == null)
                    continue;

                var guid = readOnly ? AssetDatabase.AssetPathToGUID(path) : HealGuidDesync(path, asset.guid);
                var id = IngredientCatalogId(so, Path.GetFileNameWithoutExtension(path));
                string nameZh;
                string nameEn;
                LayoutEditorManualLookup.TryGet(id, out nameZh, out nameEn);
                var entry = new IngredientEntryDto
                {
                    guid = guid,
                    id = id,
                    nameZh = nameZh,
                    nameEn = nameEn,
                    assetPath = path,
                    group = FoodGroupOf(path)
                };
                // 关卡集 custom_content 自定义食材：显示名/图标取自 CustomContentConfig
                //（用户输入的中英文名 + 上传图标），优先于 ManualLookup 的裸 id 回退——
                // 食材箱/食材选择器里可按中文名与自定义图标辨认。
                if (path.IndexOf("/custom_content/", StringComparison.Ordinal) >= 0)
                {
                    string ccZh;
                    string ccEn;
                    string ccIcon;
                    if (LayoutEditorCustomContentApi.TryGetIngredientDisplay(path, out ccZh, out ccEn, out ccIcon))
                    {
                        entry.nameZh = ccZh;
                        entry.nameEn = ccEn;
                        entry.iconUrl = ccIcon;
                    }
                }
                // 数据保留全部条目（Web 内置源库 + 关卡集副本）：
                // 已放置的场景物品可能引用任一 guid，去重只在 UI 展示层进行。
                list.Add(entry);
            }
        }

        list.Sort((a, b) => string.Compare(a.nameZh, b.nameZh, StringComparison.Ordinal));
        return new IngredientCatalogDto { ingredients = list.ToArray() };
    }

    /** Canonical ingredient id: lowercase prefabName when it diverges from filename;
     *  core *SO assets keep filename (FlourSO prefabName=Flour → FlourSO). */
    internal static string IngredientCatalogId(PseudoPrefabSO so, string fileId)
    {
        if (so == null || string.IsNullOrEmpty(fileId))
            return fileId;
        if (fileId.IndexOf("ChoppedBun", StringComparison.OrdinalIgnoreCase) >= 0)
            return fileId;
        var pn = so.prefabName;
        if (string.IsNullOrEmpty(pn) || pn == fileId)
            return fileId;
        if (fileId.EndsWith("SO") && !pn.EndsWith("SO"))
            return fileId;
        if (pn == pn.ToLowerInvariant())
            return pn;
        return fileId;
    }

    /** "core" / "custom" / "dlcXX" / "levelset" — mirrors foodGroupOf in build-catalog.mjs.
     *  common03 通用内容按 dlc 子目录归 dlcXX，无 dlc 目录则归 core（无 web 分组）。 */
    internal static string FoodGroupOf(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return "core";
        // commonW2 共享库：独立分组（先于 /custom_recipes/ 判定）。
        // ⚠ commonW2 ≠ 汉堡大全：库内 custom_recipes/burger/ 子树才是「🍔 Burger大全」，
        //   其余一级分类（fry/ 炸物、pasta/ 意面…）归中性组 "commonw2"（前端「📚 扩展菜谱」）。
        //   前端 FOOD_GROUP_ZH（ingredientLabels.ts）与徽标（recipeList.ts）按这两个组分别渲染。
        if (assetPath.IndexOf("/commonW2/", StringComparison.Ordinal) >= 0)
            return IsCommonW2BurgerCategory(assetPath) ? "burger" : CommonW2Group;
        // commonW3 Web 扩展菜谱共享库：salad/ + smoothie/ 等同组（custom_recipes/*）。
        if (assetPath.IndexOf("/commonW3/", StringComparison.Ordinal) >= 0)
            return CommonW3Group;
        // commonW5 卷饼菜谱共享库（custom_recipes/burrito/*）。
        if (assetPath.IndexOf("/commonW5/", StringComparison.Ordinal) >= 0)
            return CommonW5Group;
        if (assetPath.IndexOf("/commonW6/", StringComparison.Ordinal) >= 0)
            return CommonW6Group;
        if (assetPath.IndexOf("/custom_recipes/", StringComparison.Ordinal) >= 0)
            return "levelset";
        // 旧 Web 拷贝目录（机制已废弃，仅兼容历史数据）：按通用内容处理
        // （无 dlc 目录 → core）。
        // 已拷入关卡集的自定义食材（与 custom_recipes 同机制打包）。
        if (assetPath.IndexOf("/custom_ingredients/", StringComparison.Ordinal) >= 0
            || assetPath.IndexOf("/custom_content/", StringComparison.Ordinal) >= 0)
            return "levelset";
        if (assetPath.IndexOf("/CustomRecipes/", StringComparison.Ordinal) >= 0)
            return "custom";
        var m = System.Text.RegularExpressions.Regex.Match(assetPath, @"/(dlc\d+)/");
        if (m.Success)
            return m.Groups[1].Value;
        return "core";
    }

    /** Recipe family derived from the recipe id (mirrors recipeTypeOf in build-catalog.mjs).
     *  New-DLC ids are lowercase with dlcXX_ prefixes; matching is substring-based
     *  (case-insensitive), ordered so the most specific family wins. */
    internal static string RecipeTypeOf(string id)
    {
        if (string.IsNullOrEmpty(id))
            return "other";
        var lower = id.ToLowerInvariant();
        var head = id.Split('_')[0];
        // md_* 套餐（组装类：成品/子产物 + 餐盘上菜）优先于 burger 子串判定。
        // 正式版 common03 改名 md_* → DLC08_MD_*（dlcXX_md_ 前缀同样命中）。
        if (lower.StartsWith("md_", StringComparison.Ordinal)
            || (lower.StartsWith("dlc", StringComparison.Ordinal) && lower.Contains("_md_")))
            return "mealdeal";
        string mapped = null;
        switch (head)
        {
            case "Burger": mapped = "burger"; break;
            case "Burrito": mapped = "burrito"; break;
            case "Cake": mapped = "cake"; break;
            case "Fry":
            case "Fried": mapped = "fry"; break;
            case "Pasta": mapped = "pasta"; break;
            case "Pizza": mapped = "pizza"; break;
            case "Salad": mapped = "salad"; break;
            case "Steamed": mapped = "steamed"; break;
            case "Sushi": mapped = "sushi"; break;
            case "Kebob": mapped = "kebab"; break;
            case "Smoothie": mapped = "smoothie"; break;
            case "Breakfast": mapped = "breakfast"; break;
            case "Smores": mapped = "smores"; break;
            case "Mixed": mapped = "batter"; break;
            case "Mushroom": mapped = "pizza"; break;
            case "Soup": mapped = "soup"; break;
        }
        if (mapped == "cake" && lower.IndexOf("pancake", StringComparison.Ordinal) >= 0)
            return "pancake";
        if (mapped == "cake" && (id == "Cake_Chocolate_SO" || id == "Cake_Plain_SO"))
            return "pancake";
        if (mapped != null)
            return mapped;
        if (lower.IndexOf("fruitplatter", StringComparison.Ordinal) >= 0)
            return "fruitplatter";
        if (lower.IndexOf("moonpie", StringComparison.Ordinal) >= 0)
            return "moonpie";
        if (lower.IndexOf("christmaspudding", StringComparison.Ordinal) >= 0)
            return "pudding";
        // Web_Pudding_*（commonW3 布丁）归入官方布丁大类。
        if (lower.StartsWith("web_pudding", StringComparison.Ordinal))
            return "pudding";
        if (lower.IndexOf("hotpot", StringComparison.Ordinal) >= 0)
            return "hotpot";
        if (lower.IndexOf("hotchoc", StringComparison.Ordinal) >= 0)
            return "hotchocolate";
        if (lower.IndexOf("sodafloat", StringComparison.Ordinal) >= 0 || lower.IndexOf("float", StringComparison.Ordinal) >= 0)
            return "float";
        // Web_IceCream_*（commonW3 冰淇淋）与官方 IceCream 区分目录分类。
        if (lower.IndexOf("icecream", StringComparison.Ordinal) >= 0
            && lower.StartsWith("web_icecream", StringComparison.Ordinal))
            return "ice_cream";
        if (lower.IndexOf("icecream", StringComparison.Ordinal) >= 0)
            return "icecream";
        if (lower.IndexOf("milkslush", StringComparison.Ordinal) >= 0)
            return "milk_slush";
        if (lower.IndexOf("donut", StringComparison.Ordinal) >= 0)
            return "donut";
        if (lower.IndexOf("hotdog", StringComparison.Ordinal) >= 0 || lower.IndexOf("frankfurter", StringComparison.Ordinal) >= 0)
            return "hotdog";
        if (lower.IndexOf("fruitpie", StringComparison.Ordinal) >= 0)
            return "pie";
        // 烤棉花糖归入「棉花糖饼干」（smores）组（先于 roast 判定，避免被 roast 抢先）
        if (lower.IndexOf("roastedmarshmallow", StringComparison.Ordinal) >= 0)
            return "smores";
        if (lower.IndexOf("roast", StringComparison.Ordinal) >= 0)
            return "roast";
        // Web_FriedRice_*（commonW3 炒饭）须在通用 fried→fry 之前判定。
        if (lower.IndexOf("friedrice", StringComparison.Ordinal) >= 0)
            return "fried_rice";
        if (lower.IndexOf("fried", StringComparison.Ordinal) >= 0)
            return "fry";
        if (lower.IndexOf("cheesestick", StringComparison.Ordinal) >= 0 || lower.IndexOf("onionrings", StringComparison.Ordinal) >= 0)
            return "fry";
        if (lower.IndexOf("smoothie", StringComparison.Ordinal) >= 0)
            return "smoothie";
        if (lower.IndexOf("kebob", StringComparison.Ordinal) >= 0)
            return "kebab";
        if (lower.IndexOf("burger", StringComparison.Ordinal) >= 0)
            return "burger";
        if (lower.IndexOf("pancake", StringComparison.Ordinal) >= 0)
            return "pancake";
        if (lower.IndexOf("salad", StringComparison.Ordinal) >= 0 ||
            (lower.IndexOf("cucumber", StringComparison.Ordinal) >= 0 && lower.IndexOf("onion", StringComparison.Ordinal) >= 0) ||
            (lower.IndexOf("tomato_", StringComparison.Ordinal) >= 0 && lower.IndexOf("onion", StringComparison.Ordinal) >= 0))
            return "salad";
        if (lower.IndexOf("soup", StringComparison.Ordinal) >= 0)
            return "soup";
        if (lower.IndexOf("pizza", StringComparison.Ordinal) >= 0)
            return "pizza";
        if (lower.IndexOf("pasta", StringComparison.Ordinal) >= 0)
            return "pasta";
        if (lower.IndexOf("sushi", StringComparison.Ordinal) >= 0)
            return "sushi";
        if (lower.IndexOf("burrito", StringComparison.Ordinal) >= 0)
            return "burrito";
        // 奶茶家族（commonW5 custom_recipes/milk_tea，Web_MilkTea_*）
        if (lower.IndexOf("milktea", StringComparison.Ordinal) >= 0 ||
            lower.IndexOf("milk_tea", StringComparison.Ordinal) >= 0)
            return "milktea";
        if (lower.IndexOf("smores", StringComparison.Ordinal) >= 0 ||
            lower.IndexOf("roastedmarshmallow", StringComparison.Ordinal) >= 0)
            return "smores";
        if (lower.IndexOf("breakfast", StringComparison.Ordinal) >= 0)
            return "breakfast";
        if (lower.IndexOf("steamed", StringComparison.Ordinal) >= 0)
            return "steamed";
        if (lower.IndexOf("mixed", StringComparison.Ordinal) >= 0)
            return "batter";
        return "other";
    }

    // commonW6 按目录分组，目录名与菜谱类型的映射须和 build-catalog.mjs 一致。
    private static string UnifiedRecipeTypeOfPath(string assetPath)
    {
        var category = assetPath.Replace('\\', '/').Split('/')[3];
        return category == "milk_tea" ? "milktea" : category;
    }

    /// <summary>Burger大全二级分类 = commonW2/custom_recipes/burger/&lt;子目录&gt;/ 的目录名。
    ///  未分目录（直接放 burger/ 下）返回 ""。目录即事实，显示名见
    ///  LayoutEditorLevelAdminApi.BurgerSubcategories()。</summary>
    internal static string BurgerSubtypeOfPath(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return "";
        var prefix = LayoutEditorLevelAdminApi.CommonW2RecipesDir + "/"
            + LayoutEditorLevelAdminApi.BurgerCategoryId + "/";
        var normalized = assetPath.Replace('\\', '/');
        if (!normalized.StartsWith(prefix, StringComparison.Ordinal))
            return "";
        var rest = normalized.Substring(prefix.Length);
        var slash = rest.IndexOf('/');
        return slash > 0 ? rest.Substring(0, slash) : "";
    }

    /** commonW2 共享库内，资产是否落在「burger」一级分类目录下
     *  （custom_recipes/burger/**）。库内其它分类目录（如 fry/ 炸物）返回 false，
     *  以便这些菜谱在 /recipes 页按真实类型（RecipeTypeOf）归组，而非一律「汉堡」。 */
    internal static bool IsCommonW2BurgerCategory(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        var prefix = LayoutEditorLevelAdminApi.CommonW2RecipesDir + "/"
            + LayoutEditorLevelAdminApi.BurgerCategoryId + "/";
        return assetPath.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal);
    }

    // Partial-state anchors remain available to optional registration and serialization.
    internal static bool IsInternalRecipe(string id)
    {
        return id != null && id.StartsWith("Web_SauceSalad_Optional_", StringComparison.Ordinal);
    }

    public static RecipeCatalogDto ScanRecipes(string levelSet, bool readOnly = false)
    {
        var list = new List<RecipeEntryDto>();
        var folders = new List<string>
        {
            "Assets/common01/food/Recipes",
            "Assets/common01/food/CustomRecipes",
            "Assets/common02/food/Recipes",
            // 通用内容源库（Assets/common03）：与 common01/common02 同级直接扫描。
            "Assets/common03/food/Recipes",
            // 上游剧情菜谱/模型库（Recipes_Patch）：PseudoPrefabSORecipe 包裹游戏原
            // orderdefinition；knowledge 缺条目时按原资产 score/id 回退展示。
            "Assets/common03/food/Recipes_Patch"
        };

        if (!string.IsNullOrEmpty(levelSet))
        {
            var levelData = "Assets/LevelSets/" + levelSet + "/data";
            if (LayoutEditorLevelAdminApi.AssetFolderExists(levelData))
                folders.Add(levelData);

            var customRecipesDir = "Assets/LevelSets/" + levelSet + "/custom_recipes";
            if (LayoutEditorLevelAdminApi.AssetFolderExists(customRecipesDir))
                folders.Add(customRecipesDir);

            var customWebDir = "Assets/LevelSets/" + levelSet + "/custom_web";
            if (LayoutEditorLevelAdminApi.AssetFolderExists(customWebDir))
                folders.Add(customWebDir);
        }

        // Burger大全（commonW2 共享汉堡库）：所有关卡集的关卡均可选用。
        if (LayoutEditorLevelAdminApi.AssetFolderExists(LayoutEditorLevelAdminApi.CommonW2RecipesDir))
            folders.Add(LayoutEditorLevelAdminApi.CommonW2RecipesDir);

        // Web 扩展菜谱（commonW3 共享库）：同上，所有关卡集的关卡均可选用。
        if (LayoutEditorLevelAdminApi.AssetFolderExists(LayoutEditorLevelAdminApi.CommonW3RecipesDir))
            folders.Add(LayoutEditorLevelAdminApi.CommonW3RecipesDir);

        // 卷饼菜谱（commonW5 共享库）：同上，所有关卡集的关卡均可选用。
        if (LayoutEditorLevelAdminApi.AssetFolderExists(LayoutEditorLevelAdminApi.CommonW5RecipesDir))
            folders.Add(LayoutEditorLevelAdminApi.CommonW5RecipesDir);
        if (LayoutEditorLevelAdminApi.AssetFolderExists(LayoutEditorLevelAdminApi.CommonW6RecipesDir))
            folders.Add(LayoutEditorLevelAdminApi.CommonW6RecipesDir);

        Dictionary<string, string> sharedNames = null;
        Dictionary<string, string> w3Names = null;
        Dictionary<string, string> w5Names = null;
        Dictionary<string, string> w6Names = null;
        var seen = new HashSet<string>();
        for (int f = 0; f < folders.Count; f++)
        {
            if (!LayoutEditorLevelAdminApi.AssetFolderExists(folders[f]))
                continue;

            // 同轮扫描自定义四类型与原版，保持自定义类型优先级（不依赖 AssetDatabase 索引）。
            var assets = LayoutEditorLevelAdminApi.ScanCustomRecipeAssets(folders[f], true);
            for (int i = 0; i < assets.Count; i++)
            {
                var asset = assets[i];
                if (!seen.Add(asset.guid))
                    continue;

                var path = asset.assetPath;
                if (IsInternalRecipe(Path.GetFileNameWithoutExtension(path)))
                    continue;
                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (so == null)
                    continue;

                if (!(so is PseudoPrefabSORecipe) && !(so is CustomRecipeSO))
                    continue;

                var guid = readOnly ? AssetDatabase.AssetPathToGUID(path) : HealGuidDesync(path, asset.guid);
                var id = Path.GetFileNameWithoutExtension(path);
                var custom = so as CustomRecipeSO;
                var isCustom = custom != null;

                string zh;
                string en;
                var group = FoodGroupOf(path);
                if (group == "levelset")
                    LayoutEditorManualLookup.TryGetLevelSetName(levelSet, id, out zh, out en);
                else if (group == "burger" || group == CommonW2Group)
                {
                    // commonW2 共享库（汉堡大全 burger/ 与其余分类 fry/、pasta/…）：
                    // 一律按 recipeName 查共享库 names.json（两个 group 同一份字典）。
                    if (sharedNames == null)
                        sharedNames = LayoutEditorLevelAdminApi.LoadCustomRecipeZhMap(LayoutEditorLevelAdminApi.CommonW2RecipesDir);
                    var nameKey = custom != null && !string.IsNullOrEmpty(custom.recipeName) ? custom.recipeName : id;
                    if (!sharedNames.TryGetValue(nameKey, out zh) || string.IsNullOrEmpty(zh))
                        zh = id;
                    en = nameKey;
                }
                else if (group == CommonW3Group)
                {
                    // commonW3 Web 扩展菜谱：查本库自己的 names.json（Web 前缀命名）。
                    if (w3Names == null)
                        w3Names = LayoutEditorLevelAdminApi.LoadCustomRecipeZhMap(LayoutEditorLevelAdminApi.CommonW3RecipesDir);
                    var nameKey = custom != null && !string.IsNullOrEmpty(custom.recipeName) ? custom.recipeName : id;
                    if (!w3Names.TryGetValue(nameKey, out zh) || string.IsNullOrEmpty(zh))
                        zh = id;
                    en = nameKey;
                }
                else if (group == CommonW5Group)
                {
                    // commonW5 卷饼菜谱：查本库自己的 names.json。
                    if (w5Names == null)
                        w5Names = LayoutEditorLevelAdminApi.LoadCustomRecipeZhMap(LayoutEditorLevelAdminApi.CommonW5RecipesDir);
                    var nameKey = custom != null && !string.IsNullOrEmpty(custom.recipeName) ? custom.recipeName : id;
                    if (!w5Names.TryGetValue(nameKey, out zh) || string.IsNullOrEmpty(zh))
                        zh = id;
                    en = nameKey;
                }
                else if (group == CommonW6Group)
                {
                    // commonW6 统一菜谱：查本库自己的 names.json。
                    if (w6Names == null)
                        w6Names = LayoutEditorLevelAdminApi.LoadCustomRecipeZhMap(LayoutEditorLevelAdminApi.CommonW6RecipesDir);
                    var nameKey = custom != null && !string.IsNullOrEmpty(custom.recipeName) ? custom.recipeName : id;
                    if (!w6Names.TryGetValue(nameKey, out zh) || string.IsNullOrEmpty(zh))
                        zh = id;
                    en = nameKey;
                }
                else
                    LayoutEditorManualLookup.TryGet(id, out zh, out en);

                string step;
                string[] ings;
                string[] compositionIds = null;
                string originalPlating = "";
                bool orderable = false;
                int ingCount;
                int cookCount;
                int score;
                if (isCustom)
                {
                    step = LayoutEditorRecipeKnowledge.CustomCookingStep(custom);
                    ings = LayoutEditorRecipeKnowledge.CustomIngredients(custom).ToArray();
                    compositionIds = DirectCompositionIds(custom);
                    LayoutEditorRecipeKnowledge.CustomStats(custom, out ingCount, out cookCount);
                    if (ingCount == 0) ingCount = ings.Length;
                    score = custom.score;
                }
                else
                {
                    var original = so as PseudoPrefabSORecipe;
                    if (LayoutEditorRecipeKnowledge.IsSkipped(id) ||
                        (original != null && LayoutEditorRecipeKnowledge.IsSkipped(original.prefabName)))
                        continue;
                    // 官方菜谱也下发组成/装盘（与 build-catalog.mjs 静态输出对齐）：
                    // 前端锅具装填的「组成 Cooked 中间产物双填」分支、菜谱卡片组成展开依赖
                    // compositionIds（如 md_* 套餐 = 面包+煎肉排+炸薯条节点），缺失会导致
                    // 汉堡套餐自动匹配锅具只剩生食材、漏掉全部中间产物节点。
                    var known = LayoutEditorRecipeKnowledge.TryGetOriginalEntry(
                        id, out step, out ings, out compositionIds, out originalPlating, out orderable);
                    if (!known && original != null)
                        known = LayoutEditorRecipeKnowledge.TryGetOriginalEntry(
                            original.prefabName + "_SO", out step, out ings, out compositionIds, out originalPlating, out orderable);
                    if (!known)
                    {
                        if (original == null)
                            continue;
                        // 上游剧情菜谱/模型库的 knowledge 尚未收录：保留资产本身，按原
                        // score/id 展示（步骤与组成留空，仍可在菜谱选择器中选用）。
                        step = "";
                        ings = new string[0];
                        compositionIds = null;
                        originalPlating = "";
                        orderable = false;
                    }
                    if (compositionIds != null && compositionIds.Length == 0)
                        compositionIds = null;
                    ingCount = ings.Length;
                    cookCount = LayoutEditorRecipeKnowledge.IsCookStep(step) ? 1 : 0;
                    score = original != null ? original.score : 0;
                }

                // common03 通用菜谱：用难度估算分覆盖资产里的 100（对齐游戏攻略：20×食材+难度加成）。
                // 中间产物（资产 score<=0，如烤棉花糖/冰淇淋）保持 0 分、不作为关卡菜谱；
                // orderable 覆盖（knowledge 显式标记，如 DLC08_chickenburger 单点鸡肉汉堡）
                // 同样走估算分并可点单。
                if (path.IndexOf("/common03/", StringComparison.Ordinal) >= 0 && (score > 0 || orderable))
                    score = LayoutEditorRecipeKnowledge.EstimateCommon03RecipeScore(id, step, ings);

                list.Add(new RecipeEntryDto
                {
                    guid = guid,
                    id = id,
                    nameZh = zh,
                    nameEn = en,
                    assetPath = path,
                    cookingStep = step,
                    platingStep = isCustom
                        ? (custom.platingStepSO != null
                            ? Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(custom.platingStepSO))
                            : "")
                        : originalPlating,
                    ingredients = ings,
                    compositionIds = compositionIds,
                    ingredientCount = ingCount,
                    cookingStepCount = cookCount,
                    score = score,
                    isCustom = isCustom,
                    group = group,
                    // 汉堡大全 = commonW2/custom_recipes/burger/ 子树（FoodGroupOf 已据此判出
                    // group=="burger"；库内其余分类为 group==CommonW2Group）。非该子树一律回落
                    // 到按 id 推断的真实菜谱类型，出现在 /recipes 对应大类下（fry→炸物、pasta→意面）。
                    // 统一版沿用原分类，避免按原始 id 猜错（如套餐归入汉堡）。
                    type = group == CommonW6Group ? UnifiedRecipeTypeOfPath(path)
                        : (group == "burger" && IsCommonW2BurgerCategory(path)) ? "burger" : RecipeTypeOf(id),
                    subtype = (group == "burger" && IsCommonW2BurgerCategory(path)) ? BurgerSubtypeOfPath(path) : "",
                    intermediate = score <= 0 && !orderable,
                    mixing = isCustom && custom.type == CustomRecipeSO.RecipeType.Mixed,
                    optionalKind = LayoutEditorOptionalRecipe.KindOf(custom)
                });
            }
        }

        // 上游剧情菜谱/模型库（Recipes_Patch）：PseudoPrefabSO 包裹游戏原 orderdefinition。
        // model_so/ 是模型包装，不是菜谱；只收 Recipes_Patch 根下的 orderdefinition 包装。
        var patchRoot = "Assets/common03/food/Recipes_Patch";
        if (LayoutEditorLevelAdminApi.AssetFolderExists(patchRoot))
        {
            foreach (var asset in LayoutEditorLevelAdminApi.ScanAssetsByScript(patchRoot, LayoutEditorLevelAdminApi.PseudoPrefabScriptGuid))
            {
                if (!seen.Add(asset.guid))
                    continue;
                var path = asset.assetPath.Replace("\\", "/");
                if (path.IndexOf("/model_so/", StringComparison.Ordinal) >= 0)
                    continue;
                var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
                if (so == null)
                    continue;
                var id = Path.GetFileNameWithoutExtension(path);
                string zh, en;
                LayoutEditorManualLookup.TryGet(id, out zh, out en);

                // 步骤/食材与官方 PseudoPrefabSORecipe 分支同源（recipe-knowledge.json）：
                // 这里曾硬编码空值，导致 FriedChicken 等上游中间产物在 /recipes 里既没有
                // 烹饪步骤角标也没有组成（FriedChicken 实为 FryingPan 煎制）。
                string step;
                string[] ings;
                string[] compositionIds = null;
                string originalPlating = "";
                bool orderable = false;
                var known = LayoutEditorRecipeKnowledge.TryGetOriginalEntry(
                    id, out step, out ings, out compositionIds, out originalPlating, out orderable);
                if (!known && !string.IsNullOrEmpty(so.prefabName))
                    known = LayoutEditorRecipeKnowledge.TryGetOriginalEntry(
                        so.prefabName + "_SO", out step, out ings, out compositionIds, out originalPlating, out orderable);
                if (!known)
                {
                    step = "";
                    ings = new string[0];
                    compositionIds = null;
                    originalPlating = "";
                    orderable = false;
                }
                if (compositionIds != null && compositionIds.Length == 0)
                    compositionIds = null;

                list.Add(new RecipeEntryDto
                {
                    guid = readOnly ? AssetDatabase.AssetPathToGUID(path) : HealGuidDesync(path, asset.guid),
                    id = id,
                    nameZh = zh,
                    nameEn = en,
                    assetPath = path,
                    cookingStep = step,
                    platingStep = originalPlating,
                    ingredients = ings,
                    compositionIds = compositionIds,
                    ingredientCount = ings.Length,
                    cookingStepCount = LayoutEditorRecipeKnowledge.IsCookStep(step) ? 1 : 0,
                    score = 0,
                    isCustom = false,
                    group = FoodGroupOf(path),
                    type = RecipeTypeOf(id),
                    subtype = "",
                    intermediate = true,
                    mixing = false,
                    optionalKind = ""
                });
            }
        }

        // 数据保留全部条目（Web 内置源库 + 关卡集副本）；去重只在 UI 展示层进行。
        foreach (var r in list)
        {
            r.cookingGroups = LayoutEditorRecipeKnowledge.ComputeCookingGroups(r, list);
            r.saladSubgroups = LayoutEditorRecipeKnowledge.ComputeSaladSubgroups(r);
        }

        list.Sort((a, b) => string.Compare(a.nameZh, b.nameZh, StringComparison.Ordinal));
        return new RecipeCatalogDto { recipes = list.ToArray() };
    }

    public static LevelRecipesDto GetLevelRecipes(string sceneAssetPath, bool readOnly = false)
    {
        var info = LayoutEditorLevelInfoResolver.ResolveForScene(sceneAssetPath);
        if (info == null)
        {
            LayoutEditorLog.LogWarning("[Recipes] GetLevelRecipes: 未找到 LevelInfoSO, scene=" + sceneAssetPath);
            return new LevelRecipesDto
            {
                recipeGuids = new string[0],
                recipeIds = new string[0],
                optionalItems = new LevelOptionalItemDto[0],
                matchlists = new LevelMatchlistDto[0]
            };
        }

        var guids = new List<string>();
        var ids = new List<string>();
        var removedNonRecipe = new List<string>();
        if (info.recipes != null)
        {
            for (int i = 0; i < info.recipes.Length; i++)
            {
                var r = info.recipes[i];
                if (r == null)
                    continue;
                // 历史脏引用：recipes 里混入的非菜谱资产（如食材 SO）不返回给前端
                // （否则前端会把它们当已选菜谱回传），并在此从 LevelInfo 中清除。
                if (!(r is PseudoPrefabSORecipe) && !(r is CustomRecipeSO))
                {
                    removedNonRecipe.Add(AssetDatabase.GetAssetPath(r));
                    if (!readOnly) info.recipes[i] = null;
                    continue;
                }
                var path = AssetDatabase.GetAssetPath(r);
                if (!string.IsNullOrEmpty(path))
                {
                    guids.Add(AssetDatabase.AssetPathToGUID(path));
                    ids.Add(Path.GetFileNameWithoutExtension(path));
                }
            }
        }
        if (!readOnly && removedNonRecipe.Count > 0)
        {
            LayoutEditorLog.LogWarning("[Recipes] LevelInfo.recipes 混入非菜谱资产，已清理: "
                + string.Join(", ", removedNonRecipe.ToArray()));
            var kept = new List<ScriptableObject>();
            foreach (var r in info.recipes)
                if (r != null)
                    kept.Add(r);
            info.recipes = kept.ToArray();
            EditorUtility.SetDirty(info);
            AssetDatabase.SaveAssets();
        }

        LayoutEditorLog.Log("[Recipes] GetLevelRecipes: scene=" + sceneAssetPath
            + " -> levelInfo=" + AssetDatabase.GetAssetPath(info)
            + ", 已选 " + guids.Count + " 道: guid=[" + string.Join(", ", guids.ToArray())
            + "] id=[" + string.Join(", ", ids.ToArray()) + "]");

        var nativeGuids = new List<string>();
        foreach (var recipe in LayoutEditorLevelModeStore.CollectAllRecipes(info, false))
            nativeGuids.Add(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(recipe)));
        return new LevelRecipesDto
        {
            gameMode = LayoutEditorLevelModeStore.GetMode(info),
            nativeRecipeGuids = nativeGuids.ToArray(),
            levelInfoAssetPath = AssetDatabase.GetAssetPath(info),
            levelName = info.levelName,
            recipeGuids = guids.ToArray(),
            recipeIds = ids.ToArray(),
            optionalItems = BuildOptionalItemDtos(info),
            matchlists = BuildMatchlistDtos(info)
        };
    }

    /// <summary>LevelInfoSO.optionalRecipeMatchListItems → dto（菜谱管理 Optional tab 回显）。
    ///  kind 分类与 OptionalPresets 的候选一致，前端据此渲染类型徽章。</summary>
    private static LevelOptionalItemDto[] BuildOptionalItemDtos(LevelInfoSO info)
    {
        if (info == null || info.optionalRecipeMatchListItems == null)
            return new LevelOptionalItemDto[0];
        var list = new List<LevelOptionalItemDto>();
        var seen = new HashSet<ScriptableObject>();
        foreach (var so in info.optionalRecipeMatchListItems)
        {
            if (so == null || !seen.Add(so))
                continue;
            var p = AssetDatabase.GetAssetPath(so);
            if (string.IsNullOrEmpty(p))
                continue;
            var id = Path.GetFileNameWithoutExtension(p);
            list.Add(OptionalItemDtoFromSo(so));
        }
        return list.ToArray();
    }

    private static LevelOptionalItemDto OptionalItemDtoFromSo(ScriptableObject so)
    {
        if (so == null)
            return null;
        var p = AssetDatabase.GetAssetPath(so);
        if (string.IsNullOrEmpty(p))
            return null;
        var id = Path.GetFileNameWithoutExtension(p);
        return new LevelOptionalItemDto
        {
            guid = AssetDatabase.AssetPathToGUID(p),
            id = id,
            group = FoodGroupOf(p),
            kind = ClassifyOptionalItem(so, id)
        };
    }

    private static string ClassifyOptionalItem(ScriptableObject so, string id)
    {
        var lower = (id ?? "").ToLowerInvariant();
        if (so is CustomRecipeOptionalBurgerSO)
            return "burger-optional";
        // 本关 PizzaOptional_*（与 stock 同型）必须先于 CustomRecipeSO 通用分支
        if (so is CustomRecipeOptionalPizzaSO)
            return "pizza-optional";
        if (so is CustomRecipeOptionalSandwichSO)
            return "sandwich-optional";
        if (so is CustomRecipeSO)
            return "custom-recipe";
        if (Array.IndexOf(PizzaOptionalGuids, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so))) >= 0)
            return "pizza-optional";
        if (lower.Contains("ketchup") || lower.Contains("mustard"))
            return "condiment";
        if (lower.Contains("boiledfrankfurter"))
            return "boiledfrankfurter";
        if (so is PseudoPrefabSORecipe && lower.Contains("optional"))
            return "hotdog-optional";
        if (so is PseudoPrefabSORecipe)
            return "recipe";
        return "node";
    }

    /// <summary>LevelInfoSO.includeRecipeMatchLists → dto（菜谱管理 Matchlist tab 回显）。</summary>
    private static LevelMatchlistDto[] BuildMatchlistDtos(LevelInfoSO info)
    {
        if (info == null || info.includeRecipeMatchLists == null)
            return new LevelMatchlistDto[0];
        var list = new List<LevelMatchlistDto>();
        foreach (var ml in info.includeRecipeMatchLists)
        {
            if (ml == null)
                continue;
            var p = AssetDatabase.GetAssetPath(ml);
            if (string.IsNullOrEmpty(p))
                continue;
            list.Add(new LevelMatchlistDto
            {
                key = MatchlistKeyOfPath(p),
                guid = AssetDatabase.AssetPathToGUID(p),
                bundleName = ml.bundleName
            });
        }
        return list.ToArray();
    }

    /// <summary>StreamingAssets/Windows 下是否存在该 bundle 文件（插件只把已构建的 bundle
    ///  写入 dependencies，避免宿主原版 PseudoPrefabManager 因缺失 bundle 抛异常）。</summary>
    public static bool BundleFileExists(string bundleName)
    {
        if (string.IsNullOrEmpty(bundleName))
            return false;
        var path = Path.Combine(Application.streamingAssetsPath, "Windows/" + bundleName).Replace('\\', '/');
        return File.Exists(path);
    }

    public static string SetLevelRecipes(LevelRecipesUpdateDto update, out string note)
    {
        note = null;
        if (update == null || string.IsNullOrEmpty(update.levelInfoAssetPath))
            return "Missing levelInfoAssetPath.";

        var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(update.levelInfoAssetPath);
        if (info == null)
            return "LevelInfoSO not found.";
        if (info.levelType != LevelInfoSO.LevelType.Campaign)
            return "SetLevelRecipes 仅支持 Campaign；Dynamic/Horde 请使用模式配置 API。";

        LayoutEditorLog.Log("[Recipes] SetLevelRecipes: levelInfo=" + update.levelInfoAssetPath
            + ", 收到 guid " + (update.recipeGuids != null ? update.recipeGuids.Length : 0) + " 个: ["
            + (update.recipeGuids != null ? string.Join(", ", update.recipeGuids) : "") + "]");

        // 关卡集名（注册 custom_recipes / Web 内置 bundle 依赖时用）。
        string levelSet = null;
        var pathParts = (update.levelInfoAssetPath ?? "").Replace('\\', '/').Split('/');
        if (pathParts.Length > 2 && pathParts[1] == "LevelSets")
            levelSet = pathParts[2];

        var recipes = new List<ScriptableObject>();
        var dropped = new List<string>();
        if (update.recipeGuids != null)
        {
            for (int i = 0; i < update.recipeGuids.Length; i++)
            {
                var g = update.recipeGuids[i];
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (string.IsNullOrEmpty(path))
                {
                    LayoutEditorLog.LogWarning("[Recipes] guid 无法解析，丢弃（AssetDatabase 未导入或 guid 已失效）: " + g);
                    dropped.Add(g);
                    continue;
                }
                // 历史 Import 源库（Assets/Editor/...，已迁移到 Assets/common03）引用不可写入。
                if (path.IndexOf("/Editor/LayoutEditor/Import/", StringComparison.Ordinal) >= 0)
                {
                    LayoutEditorLog.LogWarning("[Recipes] 收到历史 Import 源 guid（源库已迁移 common03），丢弃: "
                        + Path.GetFileNameWithoutExtension(path) + " (" + g + ")");
                    dropped.Add(Path.GetFileNameWithoutExtension(path));
                    continue;
                }
                // common03 资产可直接写入 LevelInfo：随 common03 bundle 打包。
                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (so != null)
                {
                    // 类型校验：recipes 只接受菜谱资产（原始菜谱/自定义菜谱）。
                    // 历史脏引用（如食材 SO 混入 recipes）在此剔除，不计入错误——保存即清理。
                    if (!(so is PseudoPrefabSORecipe) && !(so is CustomRecipeSO))
                    {
                        LayoutEditorLog.LogWarning("[Recipes] guid 指向非菜谱资产，已从保存集中剔除: "
                            + path + " (" + g + ")");
                        continue;
                    }
                    recipes.Add(so);
                }
                else
                {
                    LayoutEditorLog.LogWarning("[Recipes] 资产加载失败，丢弃: " + path + " (" + g + ")");
                    dropped.Add(Path.GetFileNameWithoutExtension(path));
                }
            }
        }

        Undo.RecordObject(info, "Layout Editor Recipes");
        info.recipes = recipes.ToArray();

        // optionalRecipeMatchListItems / includeRecipeMatchLists 不再自动重建：
        // 由菜谱管理的「Optional 参数管理」「Matchlist 管理」两个 tab 手动配置
        //（SetOptionalItems / SetMatchlists，支持披萨/Hotdog 一键填充候选），
        // 保存菜谱只写 recipes——已有条目不会被覆盖，也不会因取消勾选菜谱被清掉。
        // 例外：所选含成品汉堡时自动同步本关 BurgerOptional 并替换 auto-managed
        // 汉堡条目（详见下方同步块），避免换菜谱后夹心残渣导致面包叠层失效。

        // 仅根据当前已选菜谱覆盖重建 allIngredients（不扫描场景食材箱，清除无关遗留食材）。
        LayoutEditorAllIngredientsFill.AutoFillIngredientsFromSelectedRecipes(info);

        // 同理覆盖重建 allCookingSteps：收集菜谱（含嵌套中间产物/汉堡夹心）用到的
        // 烹饪步骤。缺失会在装盘时 NRE（详见 SyncCookingStepsFromSelectedRecipes 注释）。
        SyncCookingStepsFromSelectedRecipes(info);

        // Register burger, milk-tea, sushi and mixed intermediates before dependencies.
        var burgerSyncNote = SyncSpecialRecipeOptionals(info);

        // DLC 匹配表自动补全（必须在 EnsureWebDependencies 之前：后者靠读
        // includeRecipeMatchLists 注册 bundle 依赖，晚了就漏包）。
        // 只增不删：Matchlist tab 手填条目一律保留。详见 LayoutEditorMatchlistMap 类注释
        //（早餐汉堡引用 DLC05 官方节点 Breakfast_Bacon_Egg，缺 dlc05 匹配表时盘子接不起来）。
        var matchlistNote = LayoutEditorMatchlistMap.EnsureRequiredMatchlists(info);

        // 按当前 LevelInfo 引用覆盖重建 bundle 依赖（不保留旧菜谱遗留的 dependencies）。
        if (levelSet != null)
            LayoutEditorCustomIngredients.EnsureWebDependencies(levelSet, info, true);

        // 烤盘/火锅：按当前菜谱同步 allowedIngredientSOs（覆盖，不保留旧菜谱遗留项）。
        LayoutEditorRoastTrayFill.SyncRoastTrayIngredients(info);
        LayoutEditorHotPotFill.SyncHotPotIngredients(info);
        LayoutEditorSteamerFill.SyncSteamerIngredients(info);
        LayoutEditorPancakeFill.SyncLoadedScenes(info);

        EditorUtility.SetDirty(info);

        var manager = UnityEngine.Object.FindObjectOfType<PseudoPrefabManagerStub>();
        if (manager != null && manager.levelInfo == info)
            EditorUtility.SetDirty(manager);

        // 立即落盘：仅 SetDirty 的改动会在域重载（改任意 C#）或忘记手动保存时丢失。
        AssetDatabase.SaveAssets();

        var writtenIds = new List<string>();
        foreach (var r in recipes)
        {
            var rp = AssetDatabase.GetAssetPath(r);
            writtenIds.Add(string.IsNullOrEmpty(rp) ? "?" : Path.GetFileNameWithoutExtension(rp));
        }
        LayoutEditorLog.Log("[Recipes] SetLevelRecipes 完成: 写入 " + recipes.Count + " 道 [" +
            string.Join(", ", writtenIds.ToArray()) + "]" +
            (dropped.Count > 0 ? ", 丢弃 " + dropped.Count + " 个" : ""));

        if (dropped.Count > 0)
            return "已写入 " + recipes.Count + " 道菜谱；以下菜谱未能写入（guid 无法解析，或未安装到本关卡集的内置菜谱）："
                + string.Join("、", dropped.ToArray());
        note = JoinNotes(burgerSyncNote, matchlistNote);
        return null;
    }

    /// <summary>拼接非空提示（保存菜谱可能同时触发汉堡同步与匹配表补全）。</summary>
    private static string JoinNotes(string a, string b)
    {
        if (string.IsNullOrEmpty(a))
            return string.IsNullOrEmpty(b) ? null : b;
        if (string.IsNullOrEmpty(b))
            return a;
        return a + "；" + b;
    }

    /// <summary>保存菜谱时的汉堡 optional 自动同步：所选含成品汉堡 → 同步本关 BurgerOptional
    /// （夹心全集 + bunSO 对齐主面包）并把 [BurgerOptional] + 中间产物 merge 进
    /// optionalRecipeMatchListItems（替换 auto-managed 旧条目，保留其它条目）。
    /// 无汉堡时不改动。返回给前端展示的结果说明（null = 无事发生）。</summary>
    /// <summary>按当前已选菜谱覆盖重建 allCookingSteps：递归收集 CustomRecipeSO
    /// （含嵌套中间产物 compositionSOs/optionalSOs、汉堡组装的夹心与面包）用到的
    /// cookingStepSO。
    /// 背景（2026-09-12 装盘 NRE）：GameUtils.GetCookingStepData 只认关卡
    /// RecipeMatchList 缓存的烹饪步骤；剧情表只有本传 10 个（煎锅/深炸锅等），
    /// DLC 步骤（GriddlePan uID=20295 等）不在其中。自定义菜谱用到而关卡未登记时，
    /// 客户端反序列化 CookedCompositeAssembledNode.m_cookingStep = null →
    /// IsMatch 空引用 → LayoutContents 整体异常 → 盘子里的汉堡模型全部不显示。
    /// LevelConfigSetup 会把 allCookingSteps 并入关卡 match list，是编辑器 Play
    /// 与真机模组的共同通路（真机模组读同一 info bundle 数据）。</summary>
    public static void SyncCookingStepsFromSelectedRecipes(LevelInfoSO info)
    {
        if (info == null)
            return;
        var steps = new HashSet<PseudoPrefabSO>();
        var visited = new HashSet<ScriptableObject>();
        var complete = true;
        var recipes = LayoutEditorLevelModeStore.CollectAllRecipes(info);
        if (recipes != null)
        {
            foreach (var r in recipes)
                complete &= CollectCookingSteps(r, steps, visited);
        }
        // Unknown metadata is not evidence that authored steps are obsolete.
        if (!complete && info.allCookingSteps != null)
            foreach (var step in info.allCookingSteps)
                if (step != null)
                    steps.Add(step);
        var list = new List<PseudoPrefabSO>(steps);
        list.Sort(delegate (PseudoPrefabSO a, PseudoPrefabSO b)
        {
            return string.CompareOrdinal(AssetDatabase.GetAssetPath(a), AssetDatabase.GetAssetPath(b));
        });
        var old = info.allCookingSteps ?? new PseudoPrefabSO[0];
        var changed = old.Length != list.Count;
        if (!changed)
        {
            for (int i = 0; i < old.Length; i++)
            {
                if (old[i] != list[i])
                {
                    changed = true;
                    break;
                }
            }
        }
        if (!changed)
            return;
        Undo.RecordObject(info, "Layout Editor Cooking Steps");
        info.allCookingSteps = list.ToArray();
        EditorUtility.SetDirty(info);
        var names = new List<string>();
        foreach (var s in list)
            names.Add(s != null ? s.name : "?");
        LayoutEditorLog.Log("[Recipes] allCookingSteps 已按菜谱重建: " + info.name
            + " -> [" + string.Join(", ", names.ToArray()) + "]");
    }

    /// <summary>Web 背包自定义菜谱初填：把 doc 里 WebBackpack.initialFillGuids 中的
    /// CustomRecipeSO（含嵌套自定义子菜谱）幂等注入 LevelInfoSO.optionalRecipeMatchListItems
    /// ——运行时按 uID 从关卡匹配表解析节点（CustomRecipeSO 不在游戏 bundle，
    /// 无法走 SO 加载路径）。纯追加去重，不做回收（多余条目只增识别能力，无害）。</summary>
    public static void SyncWebBackpackOptionalItems(LevelInfoSO info, LayoutDocumentDto doc)
    {
        if (info == null || doc == null || doc.items == null)
            return;
        var wanted = new HashSet<ScriptableObject>();
        foreach (var it in doc.items)
        {
            if (it == null || it.webBackpack == null || it.webBackpack.initialFillGuids == null)
                continue;
            foreach (var g in it.webBackpack.initialFillGuids)
            {
                if (string.IsNullOrEmpty(g))
                    continue;
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (string.IsNullOrEmpty(path))
                    continue;
                var custom = AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(path);
                if (custom == null)
                    continue;
                CollectCustomRecipesRecursive(custom, wanted);
            }
        }
        if (wanted.Count == 0)
            return;
        var oldItems = info.optionalRecipeMatchListItems ?? new ScriptableObject[0];
        var merged = new List<ScriptableObject>();
        var seen = new HashSet<ScriptableObject>();
        int added = 0;
        foreach (var so in wanted)
        {
            if (so != null && seen.Add(so))
            {
                merged.Add(so);
                added++;
            }
        }
        foreach (var old in oldItems)
        {
            if (old != null && seen.Add(old))
                merged.Add(old);
        }
        if (added == 0)
            return;
        Undo.RecordObject(info, "Layout Editor Web Backpack Optional");
        info.optionalRecipeMatchListItems = merged.ToArray();
        EditorUtility.SetDirty(info);
        var names = new List<string>();
        foreach (var so in merged)
            names.Add(so != null ? so.name : "?");
        LayoutEditorLog.Log("[WebBackpack] 自定义初填已注入 optionalRecipeMatchListItems: "
            + info.name + "（新增 " + added + " 条 -> [" + string.Join(", ", names.ToArray()) + "]）");
    }

    private static void CollectCustomRecipesRecursive(CustomRecipeSO so, HashSet<ScriptableObject> into)
    {
        if (so == null || !into.Add(so))
            return;
        if (so.compositionSOs != null)
        {
            foreach (var c in so.compositionSOs)
            {
                var sub = c as CustomRecipeSO;
                if (sub != null)
                    CollectCustomRecipesRecursive(sub, into);
            }
        }
        if (so.optionalSOs != null)
        {
            foreach (var o in so.optionalSOs)
            {
                var sub = o as CustomRecipeSO;
                if (sub != null)
                    CollectCustomRecipesRecursive(sub, into);
            }
        }
    }

    private static bool CollectCookingSteps(ScriptableObject so, HashSet<PseudoPrefabSO> steps, HashSet<ScriptableObject> visited)
    {
        if (so == null || !visited.Add(so))
            return true;
        var custom = so as CustomRecipeSO;
        if (custom == null)
        {
            // 官方菜谱（PseudoPrefabSORecipe，如 DLC04 火锅 DLC04_Hotpot_*）：
            // 关卡 RecipeMatchList 默认只含本传步骤，DLC 步骤（火锅 HotPot uID=20069、
            // 烤盘等）不在其中 → 客户端反序列化 CookedCompositeAssembledNode 时
            // GameUtils.GetCookingStepData 返回 null → IsMatch 空引用
            //（2026-11-12 大勺连续取放火锅内容物实证）。
            // 首选 recipe-knowledge 的 step 字段（官方菜谱 id → "HotPot"），
            // 直接映射本地 food/CookingSteps 包装，无需加载 bundle。
            return CollectOfficialRecipeCookingSteps(so, steps);
        }
        var complete = true;
        if (custom.cookingStepSO != null)
            steps.Add(custom.cookingStepSO);
        if (custom.compositionSOs != null)
        {
            foreach (var c in custom.compositionSOs)
                complete &= CollectCookingSteps(c, steps, visited);
        }
        if (custom.optionalSOs != null)
        {
            foreach (var o in custom.optionalSOs)
                complete &= CollectCookingSteps(o, steps, visited);
        }
        var burger = so as CustomRecipeOptionalBurgerSO;
        if (burger != null && burger.bunSO != null)
            complete &= CollectCookingSteps(burger.bunSO, steps, visited);
        return complete;
    }

    /// <summary>官方菜谱 → 烹饪步骤包装。主通道 recipe-knowledge（step 名 ↔
    /// food/CookingSteps/*.asset 文件名/prefabName）；知识表未收录时退回载入
    /// OrderDefinitionNode 树按 uID 映射。缓存未就绪时返回不完整，保留旧配置。</summary>
    private static bool CollectOfficialRecipeCookingSteps(ScriptableObject recipeSO, HashSet<PseudoPrefabSO> steps)
    {
        var recipe = recipeSO as PseudoPrefabSORecipe;
        if (recipe == null)
            return true; // 食材/步骤 SO 是叶子，不需要 runtime getter。
        var id = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(recipeSO));
        string step;
        string[] ings;
        if (LayoutEditorRecipeKnowledge.TryGetOriginal(id, out step, out ings)
            || LayoutEditorRecipeKnowledge.TryGetOriginal(recipe.prefabName + "_SO", out step, out ings)
            || LayoutEditorRecipeKnowledge.TryGetOriginal(recipe.prefabName, out step, out ings))
        {
            if (string.IsNullOrEmpty(step))
                return true;
            var wrap = FindCookingStepWrapperByName(step);
            if (wrap != null)
            {
                steps.Add(wrap);
                return true;
            }
        }
        var order = ReadAvailableRecipeMetadata<OrderDefinitionNode>(recipe);
        return order != null && CollectCookingStepsFromOrder(order, steps, new HashSet<int>());
    }

    // The host's LoadAsset retries a missing asset by calling DeInit/Init on
    // the entire scene. Metadata fallback can use local or already loaded assets.
    private static T ReadAvailableRecipeMetadata<T>(PseudoPrefabSO so) where T : UnityEngine.Object
    {
        var direct = so.asset as T;
        if (direct != null)
            return direct;
        if (!CacheReady() || string.IsNullOrEmpty(so.bundleName) || string.IsNullOrEmpty(so.assetPath))
            return null;
        try
        {
            var bundle = LevelEditor.PseudoPrefabManager.GetAssetBundle(so.bundleName);
            return bundle != null ? bundle.LoadAsset<T>(so.assetPath) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>兜底：遍历官方菜谱 OrderDefinitionNode 树，按 uID 收集烹饪步骤。</summary>
    private static bool CollectCookingStepsFromOrder(OrderDefinitionNode node, HashSet<PseudoPrefabSO> steps, HashSet<int> seen)
    {
        if (node == null)
            return false;
        var complete = true;
        var cooked = node as CookedCompositeOrderNode;
        if (cooked != null && cooked.m_cookingStep == null)
            complete = false;
        if (cooked != null && cooked.m_cookingStep != null && seen.Add(cooked.m_cookingStep.m_uID))
        {
            var wrap = FindCookingStepWrapperByUid(cooked.m_cookingStep.m_uID);
            if (wrap != null)
                steps.Add(wrap);
            else
                complete = false;
        }
        var comp = node as CompositeOrderNode;
        if (comp != null && comp.m_composition != null)
        {
            for (int i = 0; i < comp.m_composition.Length; i++)
                complete &= CollectCookingStepsFromOrder(comp.m_composition[i], steps, seen);
        }
        return complete;
    }

    private static Dictionary<string, PseudoPrefabSO> s_cookingStepWrappersByName;
    private static Dictionary<int, PseudoPrefabSO> s_cookingStepWrappersByUid;
    private static bool s_cookingStepWrappersEnriched;

    internal static bool CacheReady()
    {
        var manager = LayoutEditorManagerCompat.Current;
        return manager != null && !manager.prepareForBuilding
            && LayoutEditorAssetBundleLifetime.HasManifest(manager);
    }

    private static readonly string[] CookingStepFolders =
    {
        "Assets/common01/food/CookingSteps",
        "Assets/common02/food/CookingSteps",
        "Assets/common03/food/CookingSteps",
    };

    private static void EnsureCookingStepWrappers(bool enrich)
    {
        if (s_cookingStepWrappersByName == null || s_cookingStepWrappersByName.Count == 0)
        {
            s_cookingStepWrappersByName = new Dictionary<string, PseudoPrefabSO>(StringComparer.OrdinalIgnoreCase);
            s_cookingStepWrappersByUid = new Dictionary<int, PseudoPrefabSO>();
            s_cookingStepWrappersEnriched = false;
            for (int i = 0; i < CookingStepFolders.Length; i++)
            {
                if (!AssetDatabase.IsValidFolder(CookingStepFolders[i]))
                    continue;
                var guids = AssetDatabase.FindAssets("t:PseudoPrefabSO", new[] { CookingStepFolders[i] });
                for (int j = 0; j < guids.Length; j++)
                {
                    var path = AssetDatabase.GUIDToAssetPath(guids[j]);
                    var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
                    if (so == null)
                        continue;
                    var fileName = Path.GetFileNameWithoutExtension(path);
                    if (!string.IsNullOrEmpty(fileName) && !s_cookingStepWrappersByName.ContainsKey(fileName))
                        s_cookingStepWrappersByName.Add(fileName, so);
                    if (!string.IsNullOrEmpty(so.prefabName) && !s_cookingStepWrappersByName.ContainsKey(so.prefabName))
                        s_cookingStepWrappersByName.Add(so.prefabName, so);
                }
            }
        }
        if (!enrich || s_cookingStepWrappersEnriched || !CacheReady())
            return;
        var byUid = new Dictionary<int, PseudoPrefabSO>();
        var complete = s_cookingStepWrappersByName.Count > 0;
        foreach (var so in new HashSet<PseudoPrefabSO>(s_cookingStepWrappersByName.Values))
        {
            var data = ReadAvailableRecipeMetadata<CookingStepData>(so);
            if (data == null)
                complete = false;
            else if (!byUid.ContainsKey(data.m_uID))
                byUid.Add(data.m_uID, so);
        }
        // Do not seal an empty/partial UID map after Prepare or a failed lookup.
        if (complete)
        {
            s_cookingStepWrappersByUid = byUid;
            s_cookingStepWrappersEnriched = true;
        }
    }

    private static PseudoPrefabSO FindCookingStepWrapperByName(string step)
    {
        if (string.IsNullOrEmpty(step))
            return null;
        EnsureCookingStepWrappers(false);
        PseudoPrefabSO wrap;
        return s_cookingStepWrappersByName.TryGetValue(step, out wrap) ? wrap : null;
    }

    private static PseudoPrefabSO FindCookingStepWrapperByUid(int uid)
    {
        EnsureCookingStepWrappers(true);
        PseudoPrefabSO wrap;
        return s_cookingStepWrappersByUid.TryGetValue(uid, out wrap) ? wrap : null;
    }

    // All native menus share one registration pass; only derived Optional data changes.
    internal static string SyncSpecialRecipeOptionals(LevelInfoSO info)
    {
        if (info == null) return null;
        var path = AssetDatabase.GetAssetPath(info);
        var parts = path.Split('/');
        var levelSet = parts.Length > 2 && parts[1] == "LevelSets" ? parts[2] : null;
        var recipes = new List<ScriptableObject>(LayoutEditorLevelModeStore.CollectAllRecipes(info));
        var note = levelSet != null ? SyncBurgerOptionalsForSavedRecipes(path, levelSet, recipes, info) : null;
        SyncMilkTeaIntermediate(info, recipes);
        SyncCustomSubRecipeOptionals(info, recipes);
        SyncTomatoPastaOptional(info, recipes);
        SyncBurritoOptional(info, recipes);
        SyncUnifiedPizzaOptionals(info, recipes);
        SyncUnifiedSmoresOptional(info, recipes);
        SyncMealDealSides(info, recipes);
        SyncSushiOptionalCombo(info, recipes);
        // Salad's legacy helper reads recipes directly. Never change the real menu
        // or its mode merely to present the aggregate to this consumer.
        var projection = UnityEngine.Object.Instantiate(info);
        try
        {
            projection.recipes = recipes.ToArray();
            LayoutEditorSaladSauceFactory.SyncOptionals(projection);
            LayoutEditorUnifiedHotdog.SyncOptionals(projection, recipes);
            info.optionalRecipeMatchListItems = projection.optionalRecipeMatchListItems;
        }
        finally { UnityEngine.Object.DestroyImmediate(projection); }
        return note;
    }

    internal static bool UsesCookedMixedBatter(LevelInfoSO info)
    {
        if (info == null)
            return false;
        var visited = new HashSet<ScriptableObject>();
        return ContainsCookedMixedBatter(LayoutEditorLevelModeStore.CollectAllRecipes(info), visited)
            || ContainsCookedMixedBatter(info.optionalRecipeMatchListItems, visited);
    }

    private static bool ContainsCookedMixedBatter(ScriptableObject[] recipes, HashSet<ScriptableObject> visited)
    {
        foreach (var source in recipes ?? new ScriptableObject[0])
        {
            var recipe = source as CustomRecipeSO;
            if (recipe == null || !visited.Add(recipe))
                continue;
            if (recipe.type == CustomRecipeSO.RecipeType.Cooked && recipe.compositionSOs != null)
                foreach (var ingredient in recipe.compositionSOs)
                {
                    var mixed = ingredient as CustomRecipeSO;
                    if (mixed != null && mixed.type == CustomRecipeSO.RecipeType.Mixed)
                        return true;
                    var original = ingredient as PseudoPrefabSORecipe;
                    if (original != null && !string.IsNullOrEmpty(original.assetPath)
                        && original.assetPath.Replace('\\', '/').IndexOf("/orderdefinitions/mixedingredients/",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            if (ContainsCookedMixedBatter(recipe.compositionSOs, visited)
                || ContainsCookedMixedBatter(recipe.optionalSOs, visited))
                return true;
        }
        return false;
    }

    private static string SyncBurgerOptionalsForSavedRecipes(
        string levelInfoAssetPath,
        string levelSet,
        List<ScriptableObject> recipes,
        LevelInfoSO info)
    {
        var burgers = new List<ScriptableObject[]>();
        var intermediates = new HashSet<ScriptableObject>();
        for (int i = 0; i < recipes.Count; i++)
        {
            var layers = BurgerLayersFromSelectedRecipe(recipes[i]);
            if (layers == null)
                continue;
            burgers.Add(layers);
            CollectCustomSubRecipesFromBurger(layers, intermediates);
        }
        if (burgers.Count == 0)
            return null;

        var items = SyncLevelBurgerOptionalAndGetItems(levelInfoAssetPath, levelSet, burgers, intermediates);
        if (items == null)
            return null;

        var merged = new List<ScriptableObject>();
        var seen = new HashSet<ScriptableObject>();
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null && seen.Add(items[i]))
                merged.Add(items[i]);
        }
        var kept = 0;
        var oldItems = info.optionalRecipeMatchListItems ?? new ScriptableObject[0];
        for (int i = 0; i < oldItems.Length; i++)
        {
            var old = oldItems[i];
            if (old == null || !seen.Add(old))
                continue;
            if (IsAutoManagedBurgerOptionalItem(old))
                continue;
            merged.Add(old);
            kept++;
        }
        info.optionalRecipeMatchListItems = merged.ToArray();

        var names = new List<string>();
        for (int i = 0; i < merged.Count; i++)
            names.Add(merged[i].name);
        LayoutEditorLog.Log("[Optional] 保存菜谱自动同步：optionalRecipeMatchListItems = ["
            + string.Join(", ", names.ToArray()) + "]（替换汉堡组装，保留其它 " + kept + " 条）");
        return "已自动同步本关 BurgerOptional（夹心 "
            + (merged.Count > 0 ? (merged.Count - kept) : 0) + " 条 + 保留其它 " + kept + " 条 optional）";
    }

    // ============================================================
    // Optional / Matchlist 手动管理（菜谱管理两个 tab；替代旧自动填充）
    // ============================================================

    /// <summary>commonW1 matchlist 包装白名单（key → Assets/commonW1/.../core/matchlists/&lt;key&gt;_recipematchlist.asset）。</summary>
    private static readonly string[] MatchlistKeys =
    {
        "dlc02", "dlc03", "dlc04", "dlc05", "dlc07",
        "dlc08", "dlc09", "dlc10", "dlc11", "dlc13", "combineddlc",
    };

    /// <summary>自选披萨 optional 部件 guid（前 2 个通用；第 3 个为蘑菇披萨变体）。
    ///  与旧 SetLevelRecipes 自动填充同源。</summary>
    private static readonly string[] PizzaOptionalGuids =
    {
        "c8a3b9520d25f674a89e274226dee7cf",
        "b38643b6c45e859479f6105f5d0ec839",
        "1072f0ef3ba328546a7a5bb84d983d6e",
    };

    private static string MatchlistWrapperPath(string key)
    {
        return "Assets/commonW1/pseudo_prefab_so/core/matchlists/" + key + "_recipematchlist.asset";
    }

    /// <summary>白名单校验（供 LayoutEditorMatchlistMap 复用，避免复制常量表）。</summary>
    internal static bool IsKnownMatchlistKey(string key)
    {
        return !string.IsNullOrEmpty(key) && Array.IndexOf(MatchlistKeys, key) >= 0;
    }

    /// <summary>key → 包装资产路径（供 LayoutEditorMatchlistMap 复用）。</summary>
    internal static string MatchlistWrapperPathOf(string key)
    {
        return MatchlistWrapperPath(key);
    }

    internal static string MatchlistKeyOfPath(string assetPath)
    {
        var name = Path.GetFileNameWithoutExtension(assetPath ?? "");
        const string suffix = "_recipematchlist";
        if (name.EndsWith(suffix, StringComparison.Ordinal))
            name = name.Substring(0, name.Length - suffix.Length);
        return name;
    }

    /// <summary>一键填充候选：hotdog（按 DLC 两套：可选菜谱 + 酱料 + 水煮香肠）与披萨部件。
    ///  guid 与旧自动填充逻辑同源（CollectHotdog* / PizzaOptionalGuids），
    ///  web 端「披萨/Hotdog 一键填充」按钮据此把候选加进列表，是否写回由用户决定。</summary>
    public static OptionalPresetsDto GetOptionalPresets()
    {
        var items = new List<OptionalPresetItemDto>();
        var hot08 = CollectHotdogSet(false);
        var hot11 = CollectHotdogSet(true);
        var hot08Guids = new List<string>();
        var hot11Guids = new List<string>();

        Action<ScriptableObject, string, string> add = (so, kind, zh) =>
        {
            var p = AssetDatabase.GetAssetPath(so);
            if (string.IsNullOrEmpty(p))
                return;
            var g = AssetDatabase.AssetPathToGUID(p);
            var id = Path.GetFileNameWithoutExtension(p);
            items.Add(new OptionalPresetItemDto
            {
                guid = g,
                id = id,
                group = FoodGroupOf(p),
                kind = kind,
                nameZh = zh ?? ""
            });
        };
        foreach (var so in hot08)
        {
            add(so, PresetKindOf(so), PresetZhOf(so));
            var g = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so));
            if (!string.IsNullOrEmpty(g))
                hot08Guids.Add(g);
        }
        foreach (var so in hot11)
        {
            add(so, PresetKindOf(so), PresetZhOf(so));
            var g = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(so));
            if (!string.IsNullOrEmpty(g))
                hot11Guids.Add(g);
        }
        foreach (var g in PizzaOptionalGuids)
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (string.IsNullOrEmpty(p))
                continue;
            items.Add(new OptionalPresetItemDto
            {
                guid = g,
                id = Path.GetFileNameWithoutExtension(p),
                group = FoodGroupOf(p),
                kind = "pizza-optional",
                nameZh = ""
            });
        }

        // Burger大全（commonW2）组装定义：汉堡关卡的 optionalRecipeMatchListItems 候选。
        if (LayoutEditorLevelAdminApi.AssetFolderExists(LayoutEditorLevelAdminApi.CommonW2RecipesDir))
        {
            var zhMap = LayoutEditorLevelAdminApi.LoadCustomRecipeZhMap(LayoutEditorLevelAdminApi.CommonW2RecipesDir);
            foreach (var asset in LayoutEditorLevelAdminApi.ScanAssetsByScript(
                         LayoutEditorLevelAdminApi.CommonW2RecipesDir,
                         LayoutEditorLevelAdminApi.OptionalBurgerScriptGuid))
            {
                var so = AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(asset.assetPath);
                var id = Path.GetFileNameWithoutExtension(asset.assetPath);
                var nameKey = so != null && !string.IsNullOrEmpty(so.recipeName) ? so.recipeName : id;
                string zh;
                if (!zhMap.TryGetValue(nameKey, out zh) || string.IsNullOrEmpty(zh))
                    zh = id;
                items.Add(new OptionalPresetItemDto
                {
                    guid = asset.guid,
                    id = id,
                    group = "burger",
                    kind = "burger-optional",
                    nameZh = zh
                });
            }
        }

        // Sandwich 组装定义（2026-11 上游 ICustomRecipeOptional）：本关/共享库里的
        // CustomRecipeOptionalSandwichSO 都可作为 optionalRecipeMatchListItems 候选。
        foreach (var folder in LayoutEditorLevelAdminApi.AllCustomRecipeFolders())
        {
            if (!LayoutEditorLevelAdminApi.AssetFolderExists(folder))
                continue;
            foreach (var asset in LayoutEditorLevelAdminApi.ScanAssetsByScript(
                         folder, LayoutEditorLevelAdminApi.OptionalSandwichScriptGuid))
            {
                if (items.Exists(x => x.guid == asset.guid))
                    continue;
                var so = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalSandwichSO>(asset.assetPath);
                var id = Path.GetFileNameWithoutExtension(asset.assetPath);
                var nameZh = so != null && !string.IsNullOrEmpty(so.recipeName) ? so.recipeName : id;
                items.Add(new OptionalPresetItemDto
                {
                    guid = asset.guid,
                    id = id,
                    group = FoodGroupOf(asset.assetPath),
                    kind = "sandwich-optional",
                    nameZh = nameZh
                });
            }
        }

        // Web 意面家族（commonW5/pasta）：煎寿司鱼/虾中间产物预设——注册进
        // optionalRecipeMatchListItems 后，煎好的鱼/虾可单独装盘上菜
        // （GameUtils.GetOrderPlatingPrefab 命中其 m_platingPrefab）。
        var pastaToppingGuids = new List<string>();
        var pastaZh = new Dictionary<string, string>
        {
            { "Web_Seafood_Pasta_FishNode", "煎寿司鱼（意面料）" },
            { "Web_Seafood_Pasta_PrawnNode", "煎寿司虾（意面料）" },
            { "Web_Seafood_Pasta_ToppingsCombo", "意面拼盘（鱼/虾组合装盘）" },
        };
        var pastaOrderDefDir = LayoutEditorLevelAdminApi.CommonW5RecipesDir + "/pasta/orderdefinitions";
        if (LayoutEditorLevelAdminApi.AssetFolderExists(pastaOrderDefDir))
        {
            foreach (var asset in LayoutEditorLevelAdminApi.ScanAssetsByScript(
                         pastaOrderDefDir,
                         LayoutEditorLevelAdminApi.CustomRecipeScriptGuid))
            {
                var id = Path.GetFileNameWithoutExtension(asset.assetPath);
                string zh;
                if (!pastaZh.TryGetValue(id, out zh))
                    continue;
                items.Add(new OptionalPresetItemDto
                {
                    guid = asset.guid,
                    id = id,
                    group = CommonW5Group,
                    kind = "pasta-optional",
                    nameZh = zh
                });
                pastaToppingGuids.Add(asset.guid);
            }
        }

        return new OptionalPresetsDto
        {
            items = items.ToArray(),
            pizzaFillGuids = new[] { PizzaOptionalGuids[0], PizzaOptionalGuids[1] },
            pizzaMushroomGuids = new[] { PizzaOptionalGuids[2] },
            hotdogFillGuidsDlc08 = hot08Guids.ToArray(),
            hotdogFillGuidsDlc11 = hot11Guids.ToArray(),
            pastaToppingGuids = pastaToppingGuids.ToArray(),
        };
    }

    /// <summary>按所选成品汉堡夹心全集同步本关 BurgerOptional，并返回 optional 候选 guid：
    ///  [BurgerOptional] + CustomRecipeSO 中间产物。</summary>
    public static string[] ComputeBurgerOptionalFillGuids(string levelInfoAssetPath, string[] selectedRecipeGuids)
    {
        var intermediates = new HashSet<ScriptableObject>();

        string levelSet = null;
        var pathParts = (levelInfoAssetPath ?? "").Replace('\\', '/').Split('/');
        if (pathParts.Length > 2 && pathParts[1] == "LevelSets")
            levelSet = pathParts[2];

        var selectedBurgers = new List<ScriptableObject[]>();
        if (selectedRecipeGuids != null)
        {
            for (int i = 0; i < selectedRecipeGuids.Length; i++)
            {
                var g = selectedRecipeGuids[i];
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (string.IsNullOrEmpty(path))
                {
                    LayoutEditorLog.LogWarning("[Optional] 汉堡填充：菜谱 guid 无法解析: " + g);
                    continue;
                }
                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                var layers = BurgerLayersFromSelectedRecipe(so);
                if (layers == null)
                    continue;
                selectedBurgers.Add(layers);
                CollectCustomSubRecipesFromBurger(layers, intermediates);
            }
        }

        var items = SyncLevelBurgerOptionalAndGetItems(levelInfoAssetPath, levelSet, selectedBurgers, intermediates);
        if (items == null)
            return new string[0];

        var guids = new List<string>();
        var seenGuids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < items.Count; i++)
            AppendOptionalGuid(items[i], guids, seenGuids);

        LayoutEditorLog.Log("[Optional] ComputeBurgerOptionalFillGuids: " + guids.Count + " 条 ["
            + string.Join(", ", guids.ToArray()) + "]");
        return guids.ToArray();
    }

    /// <summary>同步本关 BurgerOptional（夹心全集 + bunSO 对齐关卡主面包），返回应注册的
    /// optional SO 列表（[BurgerOptional] + 中间产物，去重去空）。调用方需先用
    /// CollectCustomSubRecipesFromBurger 收集中间产物。null = 无汉堡/无夹心/创建失败。</summary>
    internal static List<ScriptableObject> SyncLevelBurgerOptionalAndGetItems(
        string levelInfoAssetPath,
        string levelSet,
        List<ScriptableObject[]> selectedBurgers,
        HashSet<ScriptableObject> intermediates)
    {
        if (selectedBurgers == null || selectedBurgers.Count == 0)
            return null;

        CustomRecipeOptionalBurgerSO levelOptional;
        var createErr = LayoutEditorBurgerApi.FindOrCreateLevelBurgerOptional(
            levelInfoAssetPath, levelSet, out levelOptional);
        if (createErr != null)
        {
            LayoutEditorLog.LogWarning("[Optional] 汉堡填充：" + createErr);
            return null;
        }

        var bunWarning = LayoutEditorBurgerApi.SyncLevelBurgerOptionalFromLayers(levelOptional, selectedBurgers);
        if (!string.IsNullOrEmpty(bunWarning))
            LayoutEditorLog.LogWarning("[Optional] 汉堡填充：" + bunWarning);

        if (!LayoutEditorBurgerApi.BurgerOptionalHasFillerLayers(levelOptional))
        {
            LayoutEditorLog.LogWarning("[Optional] 汉堡填充：所选汉堡均无夹心层（纯面包），无需注册 BurgerOptional");
            return null;
        }

        var items = new List<ScriptableObject>();
        var seen = new HashSet<ScriptableObject>();
        if (levelOptional != null && seen.Add(levelOptional))
            items.Add(levelOptional);
        if (intermediates != null)
        {
            foreach (var sub in intermediates)
            {
                if (sub == null || sub == levelOptional)
                    continue;
                if (seen.Add(sub))
                    items.Add(sub);
            }
        }
        return items;
    }

    /// <summary>奶茶中间产物同步：所选含 commonW5 或 commonW6 奶茶成品（score&gt;0）时，
    /// 把 Web_MilkTea_HotWater（热水，score=0）加进 optionalRecipeMatchListItems
    /// （幂等：已在 recipes/optional 中则跳过）。中间产物节点带内容物模型
    /// （Web_TeaContents_Water），杯中只热水时按其显示清水而非 Sludge。</summary>
    private static void SyncMilkTeaIntermediate(LevelInfoSO info, System.Collections.Generic.List<ScriptableObject> recipes)
    {
        if (info == null || recipes == null)
            return;
        bool hasFinal = false;
        bool explicitlySelected = false;
        for (int i = 0; i < recipes.Count; i++)
        {
            var cr = recipes[i] as CustomRecipeSO;
            if (cr == null || string.IsNullOrEmpty(cr.recipeName))
                continue;
            if (!cr.recipeName.StartsWith("Web_MilkTea_", System.StringComparison.Ordinal) &&
                !cr.recipeName.StartsWith("Web_Unified_MilkTea_", System.StringComparison.Ordinal))
                continue;
            if (cr.recipeName == "Web_MilkTea_HotWater")
                explicitlySelected = true;
            else if (cr.score > 0)
                hasFinal = true;
        }
        if (!hasFinal || explicitlySelected)
            return;
        var inter = AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(
            "Assets/commonW5/custom_recipes/milk_tea/Web_MilkTea_HotWater.asset");
        if (inter == null)
            return;
        var old = info.optionalRecipeMatchListItems ?? new ScriptableObject[0];
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i] == inter)
                return;
        }
        var merged = new System.Collections.Generic.List<ScriptableObject>(old);
        merged.Add(inter);
        info.optionalRecipeMatchListItems = merged.ToArray();
        LayoutEditorLog.Log("[MilkTea] 已自动加入热水中间产物到 optionalRecipeMatchListItems（杯中清水显示）");
    }

    /// <summary>Web 寿司通配可选同步：所选含 Web_Sushi_* 成品（score&gt;0）时，
    /// 把 Web_Sushi_OptionalCombo（optional=[海苔,米饭,青瓜,鱼,虾]、装盘=原版
    /// CompositeSushi 载体）加进 optionalRecipeMatchListItems（幂等，只增不删）。
    /// 含「鱼+虾」的组合跨原版两张 OptionalSushi 通配表、无节点可匹配 →
    /// GetOrderPlatingPrefab=null → 盘上黑块；本通配让任意中间组合都落到载体，
    /// 由（运行时扩展过的）SushiCosmeticPrefabs 查找表渲染卷/成品视觉。</summary>
    internal static void SyncSushiOptionalCombo(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        if (info == null || recipes == null)
            return;
        bool hasFinal = false;
        bool explicitlySelected = false;
        foreach (var item in recipes)
        {
            var cr = item as CustomRecipeSO;
            if (cr == null || string.IsNullOrEmpty(cr.recipeName))
                continue;
            if (!cr.recipeName.StartsWith("Web_Sushi_", System.StringComparison.Ordinal))
                continue;
            if (cr.recipeName == "Web_Sushi_OptionalCombo")
                explicitlySelected = true;
            else if (cr.score > 0)
                hasFinal = true;
        }
        if (!hasFinal || explicitlySelected)
            return;
        var combo = AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(
            "Assets/commonW5/custom_recipes/sushi/Web_Sushi_OptionalCombo.asset");
        if (combo == null)
            return;
        var old = info.optionalRecipeMatchListItems ?? new ScriptableObject[0];
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i] == combo)
                return;
        }
        var merged = new System.Collections.Generic.List<ScriptableObject>(old);
        merged.Add(combo);
        info.optionalRecipeMatchListItems = merged.ToArray();
        LayoutEditorLog.Log("[Sushi] 已自动加入寿司组合通配到 optionalRecipeMatchListItems（鱼+虾中间组合装盘视觉）");
    }

    private const string UnifiedPizzaRawPath = "Assets/commonW6/recipe_support/Web_UnifiedPizzaUncooked.asset";
    private const string UnifiedPizzaCookedPath = "Assets/commonW6/recipe_support/Web_UnifiedPizzaCooked.asset";

    private static bool IsUnifiedPizza(CustomRecipeSO dish)
    {
        return dish != null && dish.score > 0 && AssetDatabase.GetAssetPath(dish).StartsWith(
            "Assets/commonW6/custom_recipes/pizza/Web_Unified_Pizza_", StringComparison.Ordinal);
    }

    private static CustomRecipeOptionalPizzaSO LoadUnifiedPizza(bool cooked)
    {
        var path = cooked ? UnifiedPizzaCookedPath : UnifiedPizzaRawPath;
        var pizza = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalPizzaSO>(path);
        if (pizza == null || pizza.cooked != cooked || pizza.doughSO == null || pizza.modelSO == null ||
            pizza.optionalSOs == null || pizza.optionalSOs.Length != 8 || Array.Exists(pizza.optionalSOs, x => x == null))
            throw new InvalidOperationException("披萨组装资源缺失或不完整：" + path);
        return pizza;
    }

    // 饼底和成品各自使用首个匹配的 Optional。旧关卡可能仍带有只认原版浇头的表，
    // 保留这些手动项，但统一披萨在场时必须先命中带完整生、熟模型的表。
    internal static void SyncUnifiedPizzaOptionals(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        if (info == null || recipes == null) return;
        bool required = false;
        foreach (var recipe in recipes)
        {
            if (!IsUnifiedPizza(recipe as CustomRecipeSO)) continue;
            required = true;
            break;
        }
        var items = new List<ScriptableObject>(info.optionalRecipeMatchListItems ?? new ScriptableObject[0]);
        int removed = items.RemoveAll(x => x is CustomRecipeOptionalPizzaSO &&
            (AssetDatabase.GetAssetPath(x) == UnifiedPizzaRawPath || AssetDatabase.GetAssetPath(x) == UnifiedPizzaCookedPath));
        if (required)
        {
            int index = items.FindIndex(x => x is CustomRecipeOptionalPizzaSO);
            if (index < 0) index = items.Count;
            items.Insert(index, LoadUnifiedPizza(false));
            items.Insert(index + 1, LoadUnifiedPizza(true));
        }
        if (required || removed > 0) info.optionalRecipeMatchListItems = items.ToArray();
    }

    // 夹心饼干沿用汉堡式叠层。原版表只认 DLC05 的水果和巧克力，统一食材需单独绑定。
    // Each side is plated separately by ClientTrayCosmeticDecisions. A scored
    // meal-deal order alone cannot supply a prefab for a single tray slot.
    internal static void SyncMealDealSides(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        if (info == null || recipes == null) return;
        var items = new List<ScriptableObject>(info.optionalRecipeMatchListItems ?? new ScriptableObject[0]);
        bool changed = false;
        foreach (var item in recipes)
        {
            var dish = item as CustomRecipeSO;
            if (dish == null || dish.compositionSOs == null || !AssetDatabase.GetAssetPath(dish).StartsWith(
                "Assets/commonW6/custom_recipes/mealdeal/Web_Unified_DLC08_MD_", StringComparison.Ordinal)) continue;
            foreach (var part in dish.compositionSOs)
            {
                var side = part as CustomRecipeSO;
                if (side == null || items.Contains(side)) continue;
                if (side.recipeName != "Web_UnifiedPrep_DLC08_FriedChips" &&
                    side.recipeName != "Web_UnifiedPrep_FriedCheese_Sticks" && side.recipeName != "Web_Unified_onionrings") continue;
                items.Add(side);
                changed = true;
            }
        }
        if (changed) info.optionalRecipeMatchListItems = items.ToArray();
    }

    private const string SmoresAssemblyPath = "Assets/commonW6/recipe_support/Web_UnifiedSmoresAssembly.asset";

    internal static void SyncUnifiedSmoresOptional(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        if (info == null || recipes == null) return;
        bool required = false;
        foreach (var recipe in recipes)
        {
            var dish = recipe as CustomRecipeSO;
            if (dish != null && dish.score > 0 && AssetDatabase.GetAssetPath(dish).StartsWith(
                "Assets/commonW6/custom_recipes/smores/Web_Unified_Smores_", StringComparison.Ordinal))
            {
                required = true;
                break;
            }
        }
        var items = new List<ScriptableObject>(info.optionalRecipeMatchListItems ?? new ScriptableObject[0]);
        int removed = items.RemoveAll(x => x is CustomRecipeOptionalBurgerSO && AssetDatabase.GetAssetPath(x) == SmoresAssemblyPath);
        if (required)
        {
            var assembly = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalBurgerSO>(SmoresAssemblyPath);
            if (assembly == null || assembly.bunSO == null || assembly.modelSO == null ||
                assembly.optionalSOs == null || assembly.optionalSOs.Length != 4 || Array.Exists(assembly.optionalSOs, x => x == null) ||
                assembly.ingredientModelSOs == null || assembly.ingredientModelSOs.Length != 4 || Array.Exists(assembly.ingredientModelSOs, x => x == null))
                throw new InvalidOperationException("夹心饼干组装资源缺失或不完整：" + SmoresAssemblyPath);
            int index = items.FindIndex(x => x is CustomRecipeOptionalBurgerSO && ((CustomRecipeOptionalBurgerSO)x).bunSO == assembly.bunSO);
            items.Insert(index < 0 ? items.Count : index, assembly);
        }
        if (required || removed > 0) info.optionalRecipeMatchListItems = items.ToArray();
    }

    // 原版 OptionalBurrito 只接受 Rice 煮成的 BoiledRice。统一和双馅卷饼使用
    // SushiRice；同一个饼皮的手持、装盘和接料限制都须使用兼容两种熟饭的表。
    private const string BurritoAssemblyPath = "Assets/commonW6/recipe_support/Web_UnifiedBurritoAssembly.asset";

    internal static void SyncBurritoOptional(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        if (info == null || recipes == null) return;
        bool required = false;
        foreach (var recipe in recipes)
        {
            var dish = recipe as CustomRecipeSO;
            if (dish == null || dish.score <= 0) continue;
            string path = AssetDatabase.GetAssetPath(dish);
            if (path.StartsWith("Assets/commonW6/custom_recipes/burrito/Web_Unified_Burrito_", StringComparison.Ordinal) ||
                path.StartsWith("Assets/commonW5/custom_recipes/burrito/Web_Burrito_", StringComparison.Ordinal))
            {
                required = true;
                break;
            }
        }
        var items = new List<ScriptableObject>(info.optionalRecipeMatchListItems ?? new ScriptableObject[0]);
        if (!required)
        {
            if (items.RemoveAll(x => x is CustomRecipeOptionalBurgerSO && AssetDatabase.GetAssetPath(x) == BurritoAssemblyPath) > 0)
                info.optionalRecipeMatchListItems = items.ToArray();
            return;
        }
        var assembly = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalBurgerSO>(BurritoAssemblyPath);
        if (assembly == null || assembly.bunSO == null || assembly.optionalSOs == null ||
            assembly.optionalSOs.Length != 5 || Array.Exists(assembly.optionalSOs, x => x == null))
            throw new InvalidOperationException("卷饼组装资源缺失或不完整：" + BurritoAssemblyPath);
        if (items.Contains(assembly)) return;
        items.Add(assembly);
        info.optionalRecipeMatchListItems = items.ToArray();
    }

    // 原版 PanFriedTomatoes 匹配 PastaTomato，不匹配统一的 DLC11 番茄。
    // 单独装盘时只查关卡匹配表，不会向下查找成品的 compositionSOs。
    internal static void SyncTomatoPastaOptional(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        if (info == null || recipes == null) return;
        var tomato = AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(
            "Assets/commonW6/custom_recipes/pasta/Web_UnifiedPrep_PanFriedTomatoes.asset");
        if (tomato == null) return;
        bool required = false;
        foreach (var item in recipes)
        {
            var dish = item as CustomRecipeSO;
            if (dish != null && dish.compositionSOs != null && Array.IndexOf(dish.compositionSOs, tomato) >= 0)
            {
                required = true;
                break;
            }
        }
        var items = new List<ScriptableObject>(info.optionalRecipeMatchListItems ?? new ScriptableObject[0]);
        if (items.Contains(tomato) == required) return;
        if (required) items.Add(tomato);
        else items.RemoveAll(x => x == tomato);
        info.optionalRecipeMatchListItems = items.ToArray();
    }

    /// <summary>所选菜谱树中的 0 分自定义搅拌子菜谱（面团/面糊等）幂等注入
    /// optionalRecipeMatchListItems：搅拌锅需要这些节点进入关卡 RecipeMatchList，
    /// 否则自定义搅拌中间产物只能停留在编辑端展示，运行时无法产出/被下一步锅具识别。</summary>
    private static void SyncCustomSubRecipeOptionals(LevelInfoSO info, System.Collections.Generic.List<ScriptableObject> recipes)
    {
        if (info == null || recipes == null)
            return;
        var subs = new HashSet<ScriptableObject>();
        for (int i = 0; i < recipes.Count; i++)
        {
            var recipe = recipes[i] as CustomRecipeSO;
            if (recipe != null)
                AddNestedCustomSubRecipes(recipe, subs);
        }
        if (subs.Count == 0)
            return;

        var oldItems = info.optionalRecipeMatchListItems ?? new ScriptableObject[0];
        var merged = new System.Collections.Generic.List<ScriptableObject>(oldItems);
        var seen = new HashSet<ScriptableObject>();
        for (int i = 0; i < merged.Count; i++)
        {
            if (merged[i] != null)
                seen.Add(merged[i]);
        }
        var added = 0;
        foreach (var sub in subs)
        {
            var custom = sub as CustomRecipeSO;
            if (custom == null || custom.score > 0 || custom.type != CustomRecipeSO.RecipeType.Mixed)
                continue;
            if (seen.Add(sub))
            {
                merged.Add(sub);
                added++;
            }
        }
        if (added == 0)
            return;
        info.optionalRecipeMatchListItems = merged.ToArray();
        LayoutEditorLog.Log("[Optional] 保存菜谱自动同步：加入自定义搅拌中间产物 " + added
            + " 条到 optionalRecipeMatchListItems");
    }

    internal static bool IsAutoManagedBurgerOptionalItem(ScriptableObject so)
    {
        if (so is CustomRecipeOptionalBurgerSO)
            return !LayoutEditorUnifiedHotdog.IsAssembly(so) && AssetDatabase.GetAssetPath(so) != BurritoAssemblyPath
                && AssetDatabase.GetAssetPath(so) != SmoresAssemblyPath;
        var cr = so as CustomRecipeSO;
        if (cr == null || cr.score > 0)
            return false;
        var id = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(cr)) ?? "";
        return LayoutEditorBurgerApi.IsFinishedBurgerRecipe(cr)
            || id.IndexOf("BurgerAssembly", StringComparison.OrdinalIgnoreCase) >= 0
            || id.EndsWith("_filler", StringComparison.OrdinalIgnoreCase)
            || id.EndsWith("_夹心", StringComparison.Ordinal);
    }

    private static void AppendOptionalGuid(ScriptableObject so, List<string> guids, HashSet<string> seenGuids)
    {
        if (so == null)
            return;
        var p = AssetDatabase.GetAssetPath(so);
        if (string.IsNullOrEmpty(p))
            return;
        var guid = AssetDatabase.AssetPathToGUID(p);
        if (string.IsNullOrEmpty(guid) || !seenGuids.Add(guid))
            return;
        guids.Add(guid);
    }

    public static BurgerOptionalComputeResultDto ComputeBurgerOptionalFill(BurgerOptionalComputeRequestDto req)
    {
        if (req == null)
            return new BurgerOptionalComputeResultDto
            {
                guids = new string[0],
                items = new LevelOptionalItemDto[0]
            };
        var guids = ComputeBurgerOptionalFillGuids(req.levelInfoAssetPath, req.recipeGuids);
        var items = new List<LevelOptionalItemDto>();
        for (int i = 0; i < guids.Length; i++)
        {
            var path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(path))
                continue;
            var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            var dto = OptionalItemDtoFromSo(so);
            if (dto != null)
                items.Add(dto);
        }
        return new BurgerOptionalComputeResultDto
        {
            guids = guids,
            items = items.ToArray()
        };
    }

    // ============================================================
    // 🍕 披萨一键填充（本关 PizzaOptional 生成/更新，仿汉堡 BurgerOptional 模式）
    // ============================================================
    // 背景（2026-09-30 橄榄披萨无法合并事故）：stock Pizza_Optional_*_SO 的
    // optionalSOs 只有原版 5 浇头（番茄/奶酪/蘑菇/鸡肉/辣肠），注册进
    // optionalRecipeMatchListItems 后运行时 RecipeHelper.GetIngredientPrefabForOptional
    // 会用它整体替换面坯 prefab 的原版浇头白名单（m_containerRestrictions）——
    // dlc05 橄榄被白名单挡掉，橄榄放不到披萨皮上。测试1~5 optional 为空时面坯
    // 保持原版白名单（含橄榄）反而正常；原版 OC1_Story_4_1 的 optional 结构
    //（自选披萨生/熟 + 蘑菇节点）即本填充的目标形态。
    // 修复：不从 common01 改模板，改为按所选披萨在 data/{关卡}/ 生成
    // PizzaOptional_{Uncooked,Cooked}.asset（CopyAsset 复制 stock 模板后把
    // optionalSOs 扩为「原版 5 种 ∪ 所选披萨配料」；模型数组保留模板值，
    // 新增浇头下标越界时运行时 GetOrderToPrefabLookup 自动回退原版面坯
    // lookup 取外观）。

    internal const string LevelPizzaOptionalUncookedFileName = "PizzaOptional_Uncooked";
    internal const string LevelPizzaOptionalCookedFileName = "PizzaOptional_Cooked";
    /** 无 CustomRecipeConfig 的关卡集使用的 uID 起始段（stock 自选披萨占 9990300-9990302）。 */
    private const int LevelPizzaOptionalUidFallbackBase = 9990311;

    private static readonly string[] PizzaDoughIds = { "DoughSO", "DLC05_Dough" };

    private static bool IsPizzaDoughId(string id)
    {
        return !string.IsNullOrEmpty(id) && Array.IndexOf(PizzaDoughIds, id) >= 0;
    }

    private static bool IsPizzaDoughAsset(ScriptableObject so)
    {
        if (so == null)
            return false;
        var p = AssetDatabase.GetAssetPath(so);
        if (string.IsNullOrEmpty(p))
            return false;
        return IsPizzaDoughId(Path.GetFileNameWithoutExtension(p));
    }

    /// <summary>data/{level}/PizzaOptional_{Uncooked,Cooked}.asset 路径（与 BurgerOptional 同目录）。</summary>
    private static string LevelPizzaOptionalAssetPath(string levelInfoAssetPath, bool cooked)
    {
        if (string.IsNullOrEmpty(levelInfoAssetPath))
            return null;
        var dir = Path.GetDirectoryName(levelInfoAssetPath.Replace('\\', '/'));
        if (string.IsNullOrEmpty(dir))
            return null;
        return dir + "/" + (cooked ? LevelPizzaOptionalCookedFileName : LevelPizzaOptionalUncookedFileName) + ".asset";
    }

    /// <summary>🍕 披萨一键填充：统一披萨复用兼容生熟表，其他披萨生成/更新本关 PizzaOptional_{Uncooked,Cooked}
    ///  并返回应注册的 optional guid：[本关自选披萨生, 本关自选披萨熟] +
    ///  （浇头含蘑菇时）Mushroom_For_Pizza_SO。所选无披萨 / 模板缺失返回空。</summary>
    public static BurgerOptionalComputeResultDto ComputePizzaOptionalFill(BurgerOptionalComputeRequestDto req)
    {
        if (req == null || string.IsNullOrEmpty(req.levelInfoAssetPath))
            return new BurgerOptionalComputeResultDto
            {
                guids = new string[0],
                items = new LevelOptionalItemDto[0]
            };

        var toppings = new List<ScriptableObject>();
        bool unified;
        var hasPizza = CollectPizzaToppings(req.recipeGuids, toppings, out unified);
        if (!hasPizza)
        {
            LayoutEditorLog.LogWarning("[Optional] 披萨填充：所选菜谱中未发现披萨（组成含面坯）");
            return new BurgerOptionalComputeResultDto
            {
                guids = new string[0],
                items = new LevelOptionalItemDto[0]
            };
        }

        CustomRecipeOptionalPizzaSO uncooked;
        CustomRecipeOptionalPizzaSO cooked;
        if (unified)
        {
            // 只追加 optionalSOs 会使新增食材失去模型，运行时据此拒绝加料。
            uncooked = LoadUnifiedPizza(false);
            cooked = LoadUnifiedPizza(true);
        }
        else
        {
            string levelSet = null;
            var pathParts = req.levelInfoAssetPath.Replace('\\', '/').Split('/');
            if (pathParts.Length > 2 && pathParts[1] == "LevelSets")
                levelSet = pathParts[2];
            CustomRecipeConfigSO config = null;
            if (levelSet != null)
            {
                var recipesDir = LayoutEditorLevelAdminApi.LevelSetsRoot + "/" + levelSet + "/custom_recipes";
                if (LayoutEditorLevelAdminApi.AssetFolderExists(recipesDir))
                    config = AssetDatabase.LoadAssetAtPath<CustomRecipeConfigSO>(recipesDir + "/CustomRecipeConfig.asset");
            }

            var uncookedPath = LevelPizzaOptionalAssetPath(req.levelInfoAssetPath, false);
            var cookedPath = LevelPizzaOptionalAssetPath(req.levelInfoAssetPath, true);
            var err = SyncLevelPizzaOptionalPair(uncookedPath, cookedPath, toppings, config, out uncooked, out cooked);
            if (err != null)
            {
                LayoutEditorLog.LogWarning("[Optional] 披萨填充：" + err);
                return new BurgerOptionalComputeResultDto
                {
                    guids = new string[0],
                    items = new LevelOptionalItemDto[0]
                };
            }
        }

        var guids = new List<string>();
        var seenGuids = new HashSet<string>(StringComparer.Ordinal);
        AppendOptionalGuid(uncooked, guids, seenGuids);
        AppendOptionalGuid(cooked, guids, seenGuids);
        // 蘑菇节点（与旧自动填充/OC1_Story_4_1 对齐）：浇头含蘑菇时随填充注册
        if (ContainsMushroomTopping(toppings))
        {
            var mushroomPath = AssetDatabase.GUIDToAssetPath(PizzaOptionalGuids[2]);
            if (!string.IsNullOrEmpty(mushroomPath))
            {
                var g = AssetDatabase.AssetPathToGUID(mushroomPath);
                if (!string.IsNullOrEmpty(g) && seenGuids.Add(g))
                    guids.Add(g);
            }
        }

        var items = new List<LevelOptionalItemDto>();
        for (int i = 0; i < guids.Count; i++)
        {
            var path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(path))
                continue;
            var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            var dto = OptionalItemDtoFromSo(so);
            if (dto != null)
                items.Add(dto);
        }

        LayoutEditorLog.Log("[Optional] ComputePizzaOptionalFill: " + guids.Count + " 条 ["
            + string.Join(", ", guids.ToArray()) + "]，浇头 "
            + (uncooked.optionalSOs != null ? uncooked.optionalSOs.Length : 0) + " 种");
        return new BurgerOptionalComputeResultDto
        {
            guids = guids.ToArray(),
            items = items.ToArray()
        };
    }

    /// <summary>收集所选披萨菜谱的浇头全集（去面坯）：自定义披萨（CustomRecipeSO
    ///  组成含面坯）走 compositionSOs；DLC 原始披萨（PseudoPrefabSORecipe）走
    ///  RecipeKnowledge 组成 → LoadIngredientSo 解析（Pizza_Olives = 面+番茄+奶酪+橄榄）。
    ///  返回 false = 所选无披萨。</summary>
    private static bool CollectPizzaToppings(string[] recipeGuids, List<ScriptableObject> toppings, out bool unified)
    {
        unified = false;
        var hasPizza = false;
        if (recipeGuids == null)
            return false;
        for (int i = 0; i < recipeGuids.Length; i++)
        {
            var path = AssetDatabase.GUIDToAssetPath(recipeGuids[i]);
            if (string.IsNullOrEmpty(path))
                continue;
            var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (so == null)
                continue;

            var custom = so as CustomRecipeSO;
            if (custom != null)
            {
                if (so is CustomRecipeOptionalPizzaSO)
                    continue; // 自选披萨定义本身不算所选成品披萨
                var comps = custom.compositionSOs;
                if (comps == null)
                    continue;
                var dough = false;
                for (int j = 0; j < comps.Length; j++)
                    if (IsPizzaDoughAsset(comps[j]))
                        dough = true;
                if (!dough)
                    continue;
                hasPizza = true;
                if (IsUnifiedPizza(custom)) unified = true;
                for (int j = 0; j < comps.Length; j++)
                {
                    if (comps[j] == null || IsPizzaDoughAsset(comps[j]))
                        continue;
                    if (!toppings.Contains(comps[j]))
                        toppings.Add(comps[j]);
                }
                continue;
            }

            var original = so as PseudoPrefabSORecipe;
            if (original == null)
                continue;
            var pathKey = Path.GetFileNameWithoutExtension(path);
            string step;
            string[] ings;
            if (!LayoutEditorRecipeKnowledge.TryGetOriginal(pathKey, out step, out ings) &&
                !LayoutEditorRecipeKnowledge.TryGetOriginal(original.prefabName + "_SO", out step, out ings) &&
                !LayoutEditorRecipeKnowledge.TryGetOriginal(original.prefabName, out step, out ings))
                continue;
            var doughKnown = false;
            for (int j = 0; j < ings.Length; j++)
                if (IsPizzaDoughId(ings[j]))
                    doughKnown = true;
            if (!doughKnown)
                continue;
            hasPizza = true;
            for (int j = 0; j < ings.Length; j++)
            {
                if (IsPizzaDoughId(ings[j]))
                    continue;
                var ing = LayoutEditorRoastTrayFill.LoadIngredientSo(ings[j]);
                if (ing != null && !toppings.Contains(ing))
                    toppings.Add(ing);
            }
        }
        return hasPizza;
    }

    private static bool ContainsMushroomTopping(List<ScriptableObject> toppings)
    {
        if (toppings == null)
            return false;
        for (int i = 0; i < toppings.Count; i++)
        {
            var p = AssetDatabase.GetAssetPath(toppings[i]);
            if (string.IsNullOrEmpty(p))
                continue;
            var name = Path.GetFileNameWithoutExtension(p);
            if (name.IndexOf("mushroom", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    /// <summary>确保 data/{level}/PizzaOptional_{Uncooked,Cooked}.asset 与所选浇头同步：
    ///  首次从 common01 stock 模板 CopyAsset（源只读），此后每次覆盖写 optionalSOs
    ///  （模板原版 5 浇头在前 ∪ 所选披萨配料）。返回 null = 成功。</summary>
    private static string SyncLevelPizzaOptionalPair(
        string uncookedPath,
        string cookedPath,
        List<ScriptableObject> toppings,
        CustomRecipeConfigSO config,
        out CustomRecipeOptionalPizzaSO uncooked,
        out CustomRecipeOptionalPizzaSO cooked)
    {
        uncooked = null;
        cooked = null;
        if (string.IsNullOrEmpty(uncookedPath) || string.IsNullOrEmpty(cookedPath))
            return "无效的 LevelInfo 路径。";

        var tmplUncooked = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalPizzaSO>(
            AssetDatabase.GUIDToAssetPath(PizzaOptionalGuids[0]));
        var tmplCooked = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalPizzaSO>(
            AssetDatabase.GUIDToAssetPath(PizzaOptionalGuids[1]));
        if (tmplUncooked == null || tmplCooked == null)
            return "未找到 common01 自选披萨模板（Pizza_Optional_*_SO）。";

        // 浇头并集：模板原版 5 种在前（顺序稳定），所选披萨配料追加在后
        var union = new List<ScriptableObject>();
        var seen = new HashSet<ScriptableObject>();
        var stockOpts = tmplUncooked.optionalSOs ?? new ScriptableObject[0];
        for (int i = 0; i < stockOpts.Length; i++)
            if (stockOpts[i] != null && seen.Add(stockOpts[i]))
                union.Add(stockOpts[i]);
        for (int i = 0; i < toppings.Count; i++)
            if (toppings[i] != null && seen.Add(toppings[i]))
                union.Add(toppings[i]);
        if (union.Count == 0)
            return "自选披萨浇头为空。";

        var err = SyncLevelPizzaOptionalOne(tmplUncooked, uncookedPath, LevelPizzaOptionalUncookedFileName, union, config, out uncooked);
        if (err != null)
            return err;
        err = SyncLevelPizzaOptionalOne(tmplCooked, cookedPath, LevelPizzaOptionalCookedFileName, union, config, out cooked);
        if (err != null)
            return err;

        AssetDatabase.SaveAssets();
        LayoutEditorLog.Log("[Optional] 已同步本关自选披萨：[" + uncookedPath + ", " + cookedPath
            + "] 浇头 " + union.Count + " 种");
        return null;
    }

    private static string SyncLevelPizzaOptionalOne(
        CustomRecipeOptionalPizzaSO template,
        string assetPath,
        string recipeName,
        List<ScriptableObject> union,
        CustomRecipeConfigSO config,
        out CustomRecipeOptionalPizzaSO asset)
    {
        asset = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalPizzaSO>(assetPath);
        if (asset == null)
        {
            var templatePath = AssetDatabase.GetAssetPath(template);
            if (string.IsNullOrEmpty(templatePath) || !AssetDatabase.CopyAsset(templatePath, assetPath))
                return "创建本关 " + recipeName + " 失败：" + assetPath;
            asset = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalPizzaSO>(assetPath);
            if (asset == null)
                return "本关 " + recipeName + " 加载失败。";
            asset.recipeName = recipeName;
            asset.uID = NextPizzaOptionalUid(config);
            // 模型数组（raw/cookedPizzaIngredientPrefabSOs/Prefabs）保持模板原值：
            // 新增浇头（橄榄等）下标越界 → 运行时回退原版面坯 lookup 取外观
        }
        asset.optionalSOs = union.ToArray();
        EditorUtility.SetDirty(asset);
        return null;
    }

    /// <summary>自选披萨 uID：优先关卡集 CustomRecipeConfig 序列段；无 config 的
    ///  关卡集退回固定 9990311 起（stock 自选披萨占 9990300-9990302）。</summary>
    private static int NextPizzaOptionalUid(CustomRecipeConfigSO config)
    {
        if (config != null)
        {
            int uid;
            do
            {
                uid = config.uidPrefix * 1000 + config.nextSequence;
                config.nextSequence++;
            } while (LayoutEditorLevelAdminApi.IsUidConflicting(uid));
            EditorUtility.SetDirty(config);
            return uid;
        }
        int fallback = LevelPizzaOptionalUidFallbackBase;
        while (LayoutEditorLevelAdminApi.IsUidConflicting(fallback))
            fallback++;
        return fallback;
    }

    // DLC08 meal-deal nodes include sides and drinks alongside the burger. Only
    // their bun and cooked patty belong in the bun's preparation restrictions.
    internal static ScriptableObject[] BurgerLayersFromSelectedRecipe(ScriptableObject recipe)
    {
        var custom = recipe as CustomRecipeSO;
        if (custom != null)
        {
            if (!LayoutEditorBurgerApi.IsFinishedBurgerRecipe(custom)) return null;
            // CommonW6 meal deals also contain sides and drinks. Only the bun and
            // cooked patty belong in BurgerOptional, just like their DLC8 originals.
            var path = AssetDatabase.GetAssetPath(custom) ?? "";
            if (!path.StartsWith("Assets/commonW6/custom_recipes/mealdeal/", StringComparison.Ordinal))
                return custom.compositionSOs;
            var burger = new List<ScriptableObject>();
            foreach (var part in custom.compositionSOs)
            {
                if (part == null) continue;
                var partId = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(part));
                if (LayoutEditorBurgerApi.IsBurgerBunId(partId) || partId == "Web_UnifiedPrep_FriedMeat"
                    || partId == "Web_UnifiedPrep_FriedChickenBurger") burger.Add(part);
            }
            return burger.Count == 2 ? burger.ToArray() : null;
        }
        var original = recipe as PseudoPrefabSORecipe;
        if (original == null)
            return null;
        var id = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(original));
        if (id == null || !id.StartsWith("DLC08_MD_", StringComparison.Ordinal)
            || id.IndexOf("_burger_", StringComparison.Ordinal) < 0)
            return null;
        string step, plating;
        string[] ingredients, composition;
        bool orderable;
        if (!LayoutEditorRecipeKnowledge.TryGetOriginalEntry(id, out step, out ingredients,
            out composition, out plating, out orderable))
            return null;
        var layers = new List<ScriptableObject>();
        foreach (var part in composition ?? new string[0])
        {
            if (!LayoutEditorBurgerApi.IsBurgerBunId(part)
                && part != "FriedMeat" && part != "DLC08_friedchickenburger")
                continue;
            var layer = LayoutEditorLevelAdminApi.FindPseudoPrefabOrCustomRecipe(part);
            if (layer == null)
            {
                LayoutEditorLog.LogWarning("[Optional] 汉堡套餐组成无法解析: " + id + " -> " + part);
                return null;
            }
            layers.Add(layer);
        }
        return layers.Count == 2 ? layers.ToArray() : null;
    }

    private static void CollectCustomSubRecipesFromBurger(
        ScriptableObject[] layers,
        HashSet<ScriptableObject> resultSet)
    {
        foreach (var c in layers ?? new ScriptableObject[0])
        {
            if (c == null)
                continue;
            var cp = AssetDatabase.GetAssetPath(c);
            if (string.IsNullOrEmpty(cp))
                continue;
            var id = Path.GetFileNameWithoutExtension(cp);
            if (LayoutEditorBurgerApi.IsBurgerBunId(id))
                continue;
            var sub = c as CustomRecipeSO;
            if (sub == null)
                continue;
            if (resultSet.Add(sub))
                AddNestedCustomSubRecipes(sub, resultSet);
        }
    }

    private static string PresetKindOf(ScriptableObject so)
    {
        var p = AssetDatabase.GetAssetPath(so);
        return ClassifyOptionalItem(so, Path.GetFileNameWithoutExtension(p ?? ""));
    }

    private static string PresetZhOf(ScriptableObject so)
    {
        var lower = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(so) ?? "").ToLowerInvariant();
        if (lower.Contains("ketchup")) return "番茄酱";
        if (lower.Contains("mustard")) return "芥末酱";
        if (lower.Contains("boiledfrankfurter")) return "水煮热狗肠";
        return "";
    }

    /// <summary>覆盖写入 optionalRecipeMatchListItems（菜谱管理 Optional tab 的「写回」）。
    ///  guid 解析失败的条目跳过并列名回告警；写后重建 bundle 依赖（EnsureWebDependencies
    ///  含 optional 条目扫描）并立即落盘。返回 null = 成功，否则为告警文本。</summary>
    public static string SetOptionalItems(LevelOptionalItemsUpdateDto update)
    {
        if (update == null || string.IsNullOrEmpty(update.levelInfoAssetPath))
            return "Missing levelInfoAssetPath.";
        var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(update.levelInfoAssetPath);
        if (info == null)
            return "LevelInfoSO not found.";

        var arr = new List<ScriptableObject>();
        var dropped = new List<string>();
        var seen = new HashSet<UnityEngine.Object>();
        if (update.guids != null)
        {
            foreach (var g in update.guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                var so = string.IsNullOrEmpty(path)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (so == null)
                {
                    dropped.Add(string.IsNullOrEmpty(path) ? g : Path.GetFileNameWithoutExtension(path));
                    continue;
                }
                if (seen.Add(so))
                    arr.Add(so);
            }
        }

        Undo.RecordObject(info, "Layout Editor Optional Items");
        info.optionalRecipeMatchListItems = arr.ToArray();
        var activeRecipes = LayoutEditorLevelModeStore.CollectAllRecipes(info);
        LayoutEditorUnifiedHotdog.SyncOptionals(info, activeRecipes);
        SyncTomatoPastaOptional(info, activeRecipes);
        SyncBurritoOptional(info, activeRecipes);
        SyncUnifiedPizzaOptionals(info, activeRecipes);
        SyncUnifiedSmoresOptional(info, activeRecipes);
        SyncMealDealSides(info, activeRecipes);
        SyncSushiOptionalCombo(info, activeRecipes);
        FinalizeLevelInfoWrite(info, update.levelInfoAssetPath);

        LayoutEditorLog.Log("[Optional] SetOptionalItems 完成: 写入 " + arr.Count + " 条 ["
            + string.Join(", ", arr.ConvertAll(x => x.name).ToArray()) + "]"
            + (dropped.Count > 0 ? ", 跳过 " + dropped.Count + " 条" : ""));
        if (dropped.Count > 0)
            return "已写入 " + arr.Count + " 条；以下条目 guid 无法解析，已跳过：" + string.Join("、", dropped.ToArray());
        return null;
    }

    /// <summary>覆盖写入 includeRecipeMatchLists（菜谱管理 Matchlist tab 的「写回」）。
    ///  key 不在白名单（MatchlistKeys）的跳过并列名。返回 null = 成功，否则为告警文本。</summary>
    public static string SetMatchlists(LevelMatchlistsUpdateDto update)
    {
        if (update == null || string.IsNullOrEmpty(update.levelInfoAssetPath))
            return "Missing levelInfoAssetPath.";
        var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(update.levelInfoAssetPath);
        if (info == null)
            return "LevelInfoSO not found.";

        var arr = new List<PseudoPrefabSO>();
        var dropped = new List<string>();
        if (update.keys != null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in update.keys)
            {
                if (string.IsNullOrEmpty(key) || !seen.Add(key))
                    continue;
                if (Array.IndexOf(MatchlistKeys, key) < 0)
                {
                    dropped.Add(key);
                    continue;
                }
                var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(MatchlistWrapperPath(key));
                if (so == null)
                {
                    dropped.Add(key + "（包装资产缺失）");
                    continue;
                }
                arr.Add(so);
            }
        }

        Undo.RecordObject(info, "Layout Editor Matchlists");
        info.includeRecipeMatchLists = arr.ToArray();
        FinalizeLevelInfoWrite(info, update.levelInfoAssetPath);

        LayoutEditorLog.Log("[Matchlist] SetMatchlists 完成: 写入 " + arr.Count + " 个 ["
            + string.Join(", ", arr.ConvertAll(x => x.prefabName).ToArray()) + "]"
            + (dropped.Count > 0 ? ", 跳过 " + dropped.Count + " 个" : ""));
        if (dropped.Count > 0)
            return "已写入 " + arr.Count + " 个；以下 key 无效或资产缺失，已跳过：" + string.Join("、", dropped.ToArray());
        return null;
    }

    /// <summary>LevelInfo 写入收尾：重建 bundle 依赖 + SetDirty（含 PseudoPrefabManagerStub）
    ///  + 立即 SaveAssets（防域重载丢失）。与 SetLevelRecipes 尾部同款。</summary>
    private static void FinalizeLevelInfoWrite(LevelInfoSO info, string levelInfoAssetPath)
    {
        string levelSet = null;
        var pathParts = (levelInfoAssetPath ?? "").Replace('\\', '/').Split('/');
        if (pathParts.Length > 2 && pathParts[1] == "LevelSets")
            levelSet = pathParts[2];
        if (levelSet != null)
            LayoutEditorCustomIngredients.EnsureWebDependencies(levelSet, info, true);
        EditorUtility.SetDirty(info);
        var manager = UnityEngine.Object.FindObjectOfType<PseudoPrefabManagerStub>();
        if (manager != null && manager.levelInfo == info)
            EditorUtility.SetDirty(manager);
        AssetDatabase.SaveAssets();
    }

    /// <summary>Hotdog 一键填充集合（可选菜谱 + 酱料 + 水煮香肠，按 DLC 两套）。
    ///  GetOptionalPresets 据此生成候选 guid；旧自动填充逻辑同源。</summary>
    private static List<ScriptableObject> CollectHotdogSet(bool dlc11)
    {
        var set = new HashSet<ScriptableObject>();
        CollectHotdogOptionalRecipes(set, dlc11);
        CollectHotdogCondiments(set, dlc11);
        CollectHotdogBoiledFrankfurter(set, dlc11);
        return new List<ScriptableObject>(set);
    }

    /// <summary>Hotdog 自由拼接：common03 里游戏内置的可选热狗菜谱
    ///  （optional_bun_* / optional_frankfurter_* / optional_onions_* / optionalhotdogs）。
    ///  它们在 optionalRecipeMatchListItems 中按 OrderDefinitionNode 加载（PseudoPrefabSORecipe
    ///  走 PseudoPrefabSO 分支），从而让游戏能匹配「自由组装」的热狗（任意面包/香肠/浇头组合）。
    ///  <paramref name="dlc11"/> 只扫 dlc11 变体，否则只扫 dlc08（避免引入关卡未依赖的 bundle）。</summary>
    private static void CollectHotdogOptionalRecipes(HashSet<ScriptableObject> existing, bool dlc11)
    {
        string[] roots = dlc11
            ? new[] { "Assets/common03/food/Recipes/dlc11" }
            : new[] { "Assets/common03/food/Recipes/dlc08" };
        foreach (var root in roots)
        {
            if (!AssetDatabase.IsValidFolder(root))
                continue;
            foreach (var guid in AssetDatabase.FindAssets("t:PseudoPrefabSORecipe", new[] { root }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrEmpty(name) ||
                    name.IndexOf("optional", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (so != null)
                    existing.Add(so);
            }
        }
    }

    /// <summary>Hotdog 酱料：番茄酱/芥末酱（dlc08 或 dlc11）的 node 型食材 SO。
    ///  只能进 optionalRecipeMatchListItems（宿主 allIngredients 加载路径按 GameObject
    ///  加载，node 型无 prefab 会返回 null 崩溃）；此处按 id 从 common03/Ingredients 解析。</summary>
    private static void CollectHotdogCondiments(HashSet<ScriptableObject> existing, bool dlc11)
    {
        string[] rootAndIds = dlc11
            ? new[] { "Assets/commonW1/pseudo_prefab_so/dlc11/food/dlc11_ketchup.asset",
                      "Assets/commonW1/pseudo_prefab_so/dlc11/food/dlc11_mustard.asset" }
            : new[] { "Assets/common03/food/Ingredients/dlc08/DLC08_Ketchup.asset",
                      "Assets/common03/food/Ingredients/dlc08/DLC08_Mustard.asset" };
        foreach (var path in rootAndIds)
        {
            var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (so != null)
                existing.Add(so);
        }
    }

    /// <summary>煮热狗肠（boiledfrankfurter，热狗烹饪中间产物）：
    ///  它的 OrderDefinitionNode 自带 m_platingStep + m_platingPrefab（可单独装盘），
    ///  必须进匹配表，否则玩家煮熟的肠单独放上盘子时 Plate.CanPlaceOnPlate 的
    ///  GetOrderPlatingPrefab 找不到对应节点而无法放盘。</summary>
    private static void CollectHotdogBoiledFrankfurter(HashSet<ScriptableObject> existing, bool dlc11)
    {
        string[] paths = dlc11
            ? new[] { "Assets/commonW1/pseudo_prefab_so/dlc11/food/dlc11_boiledfrankfurter.asset" }
            : new[] { "Assets/common03/food/Recipes/dlc08/DLC08_boiledfrankfurter.asset" };
        foreach (var p in paths)
        {
            var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(p);
            if (so != null)
                existing.Add(so);
        }
    }

    /// <summary>自定义菜谱的组成里是否嵌套了其他菜谱（子菜谱/中间产物）。
    ///  纯食材组成的菜谱（如煎蛋 = 鸡蛋）无需注册 optionalRecipeMatchListItems。</summary>
    private static bool HasSubRecipe(CustomRecipeSO so)
    {
        if (so == null || so.compositionSOs == null)
            return false;
        foreach (var c in so.compositionSOs)
        {
            if (c is CustomRecipeSO)
                return true;
        }
        return false;
    }

    /// <summary>登记组成里的自定义子菜谱（面糊等中间产物），否则运行时匹配表无法识别
    ///  搅拌产物节点（参考热狗关 AddHotdogBoiledFrankfurter）。</summary>
    private static void AddNestedCustomSubRecipes(CustomRecipeSO so, HashSet<ScriptableObject> existing)
    {
        if (so == null || so.compositionSOs == null)
            return;
        foreach (var c in so.compositionSOs)
        {
            CustomRecipeSO sub = c as CustomRecipeSO;
            if (sub != null && existing.Add(sub))
                AddNestedCustomSubRecipes(sub, existing);
        }
    }

    private static string[] DirectCompositionIds(CustomRecipeSO so)
    {
        if (so == null)
            return null;
        var entries = new List<ScriptableObject>();
        if (so.compositionSOs != null)
            entries.AddRange(so.compositionSOs);
        if (LayoutEditorOptionalRecipe.IsAssembly(so))
            LayoutEditorOptionalRecipe.CollectAssemblyIngredientRefs(so, entries);
        else if (so.optionalSOs != null)
            entries.AddRange(so.optionalSOs);
        if (entries.Count == 0)
            return null;
        var ids = new List<string>();
        foreach (var c in entries)
        {
            if (c == null)
                continue;
            var cp = AssetDatabase.GetAssetPath(c);
            if (string.IsNullOrEmpty(cp))
                continue;
            var fileId = Path.GetFileNameWithoutExtension(cp);
            var official = c as PseudoPrefabSORecipe;
            if (official != null)
            {
                string step;
                string[] ings;
                if (LayoutEditorRecipeKnowledge.TryGetOriginal(fileId, out step, out ings) ||
                    LayoutEditorRecipeKnowledge.TryGetOriginal(official.prefabName + "_SO", out step, out ings) ||
                    LayoutEditorRecipeKnowledge.TryGetOriginal(official.prefabName, out step, out ings))
                {
                    if (ings != null)
                    {
                        foreach (var ing in ings)
                            if (!string.IsNullOrEmpty(ing))
                                ids.Add(ing);
                    }
                    continue;
                }
            }
            // 子菜谱保留菜谱 id；食材 SO 规范化为目录 id（对齐 CustomIngredients，
            // DLC11_Cucumber → dlc11_cucumber），前端按 id 解析中文名与工序分组。
            var pseudo = c as PseudoPrefabSO;
            ids.Add(pseudo != null
                ? IngredientCatalogId(pseudo, fileId)
                : fileId);
        }
        return ids.ToArray();
    }
}
