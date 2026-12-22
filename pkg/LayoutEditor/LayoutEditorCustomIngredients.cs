using System;
using System.Collections.Generic;
using System.IO;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 通用内容源库（Assets/common03）与背景占位库（Assets/commonW1）的引用校验与 bundle 依赖注册。
///
/// 历史机制（已废弃）：源库曾在 Assets/Editor/LayoutEditor/Import 下，无法进入
/// AssetBundle 构建，保存时把用到的资产拷入 Assets/LevelSets/&lt;set&gt;/custom_web/
/// （分配新 guid、改写引用）。现源库已迁移到 Assets/common03/（folder meta 的
/// assetBundleName=common03），可直接被 Tools/Build AssetBundles 打成 common03
/// bundle，关卡/场景**直接引用 common03 内资产**，不再依赖后端动态同步/拷贝。
/// 原「Web 内置」白名单/manifest 门槛已随 common03 通用化移除，内容全量可用。
///
/// 本类保留的职责：
///  1. EnsureDocCopies()：仅校验——场景文档仍引用历史 Import/custom_web 资产时告警。
///  2. EnsureWebDependencies()：把关卡引用到的 common03 资产所需 bundle
///     （common03 本体 + 各资产 bundleName 指向的游戏原 bundle）注册进
///     LevelInfoSO.dependencies。仅写入 StreamingAssets/Windows 下已存在的 bundle，
///     防御宿主 PseudoPrefabManager 对缺失 bundle 抛 KeyNotFoundException。
///
/// common03 与 common01/common02 同级：后端正常扫描、前端菜单全量可用（无白名单/
/// manifest/web 分组）。宿主文件一律不动。
/// </summary>
public static class LayoutEditorCustomIngredients
{
    /// <summary>通用内容源库根目录（由 Assets/Editor/LayoutEditor/Import 迁移而来）。</summary>
    public const string Common03Root = "Assets/common03";

    /// <summary>背景与食材/成品菜装饰占位源库（prefab + .meta，打包为 commonW1 bundle）。</summary>
    public const string CommonW1Root = "Assets/commonW1";

    /// <summary>Burger大全共享汉堡菜谱库（打包为 commonW2 bundle）。</summary>
    public const string CommonW2Root = "Assets/commonW2";

    /// <summary>Web 扩展菜谱共享库（沙拉 + 果汁，打包为 commonW3 bundle）。</summary>
    public const string CommonW3Root = "Assets/commonW3";

    /// <summary>Web 储物背包等机制增量（打包为 commonW4 bundle）。</summary>
    public const string CommonW4Root = "Assets/commonW4";

    /// <summary>Web 增量库：OC1/AYCE BGM、桌台皮肤、食材、卷饼菜谱（打包为 commonW5 bundle）。</summary>
    public const string CommonW5Root = "Assets/commonW5";

    /// <summary>oc2_dlc_story 造景/地板补充库（bundle 引用 SO + 空壳 wrapper，打包为 commonW6 bundle）。</summary>
    public const string CommonW6Root = "Assets/commonW6";

    /// <summary>上游通用素材库（自定义食材/锅具/工作台模板与 supplies，打包为 common04 bundle）。</summary>
    public const string Common04Root = "Assets/common04";

    /// <summary>关卡集自定义内容目录（custom_content，bundle 名 &lt;set&gt;/custom_content）。</summary>
    public const string CustomContentDirName = "custom_content";

    /// <summary>旧 custom_web 拷贝目录名（机制已废弃，仅为兼容读取历史数据保留）。</summary>
    public const string CustomDirName = "custom_web";

    /// <summary>common03 bundle 名（folder meta assetBundleName）。</summary>
    public const string Common03BundleName = "common03";

    /// <summary>commonW1 bundle 名（folder meta assetBundleName）。</summary>
    public const string CommonW1BundleName = "commonW1";

    /// <summary>commonW2 bundle 名（folder meta assetBundleName）。</summary>
    public const string CommonW2BundleName = "commonW2";

    /// <summary>commonW3 bundle 名（folder meta assetBundleName）。</summary>
    public const string CommonW3BundleName = "commonW3";

    public const string CommonW4BundleName = "commonW4";

    /// <summary>commonW5 bundle 名（folder meta assetBundleName）。</summary>
    public const string CommonW5BundleName = "commonW5";

    /// <summary>commonW6 bundle 名（folder meta assetBundleName）。</summary>
    public const string CommonW6BundleName = "commonW6";

    /// <summary>common04 bundle 名（folder meta assetBundleName）。</summary>
    public const string Common04BundleName = "common04";

    /// <summary>场景保存时从 doc 收集到的 common03 引用所需游戏 bundle，
    ///  由随后 SyncLevelInfo → EnsureWebDependencies 一并注册。</summary>
    private static readonly HashSet<string> _pendingDocBundles = new HashSet<string>(StringComparer.Ordinal);
    private static string _docLevelSet;

    /// <summary>旧 custom_web 拷贝目录（兼容读取历史数据用，新逻辑不再写入）。</summary>
    public static string CustomIngredientsDir(string levelSet)
    {
        return "Assets/LevelSets/" + levelSet + "/" + CustomDirName;
    }

    /// <summary>是否 common03 源库内资产（通用内容）。</summary>
    public static bool IsCommon03Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.IndexOf("/common03/", StringComparison.Ordinal) >= 0;
    }

    /// <summary>是否 commonW1 背景占位源库内资产。</summary>
    public static bool IsCommonW1Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.IndexOf("/commonW1/", StringComparison.Ordinal) >= 0;
    }

    /// <summary>关卡是否引用了 commonW2 Burger大全资产（菜谱 recipes / 组装定义 optionalRecipeMatchListItems，
    ///  含其内部引用：关卡集本地汉堡菜谱的面包/夹心/堆叠模型可指向 commonW2 素材）。</summary>
    private static bool ReferencesCommonW2(LevelInfoSO info)
    {
        if (info == null)
            return false;
        foreach (var r in DependencyRecipes(info))
        {
            if (ReferencesCommonW2Deep(r))
                return true;
        }
        foreach (var r in info.optionalRecipeMatchListItems ?? new ScriptableObject[0])
        {
            if (ReferencesCommonW2Deep(r))
                return true;
        }
        return false;
    }

    /// <summary>资产本身在 commonW2，或其组成/可选夹心/面包/堆叠模型引用 commonW2 资产。</summary>
    private static bool ReferencesCommonW2Deep(ScriptableObject so)
    {
        if (so == null)
            return false;
        if (IsCommonW2Asset(AssetDatabase.GetAssetPath(so)))
            return true;
        var recipe = so as CustomRecipeSO;
        if (recipe == null)
            return false;
        foreach (var c in recipe.compositionSOs ?? new ScriptableObject[0])
            if (IsCommonW2Asset(c != null ? AssetDatabase.GetAssetPath(c) : null))
                return true;
        foreach (var c in recipe.optionalSOs ?? new ScriptableObject[0])
            if (IsCommonW2Asset(c != null ? AssetDatabase.GetAssetPath(c) : null))
                return true;
        if (LayoutEditorOptionalRecipe.IsAssembly(recipe))
        {
            var refs = new List<ScriptableObject>();
            LayoutEditorOptionalRecipe.CollectAssemblySoRefs(recipe, refs);
            for (int i = 0; i < refs.Count; i++)
                if (refs[i] != null && IsCommonW2Asset(AssetDatabase.GetAssetPath(refs[i])))
                    return true;
        }
        var burger = so as CustomRecipeOptionalBurgerSO;
        if (burger != null)
        {
            foreach (var m in burger.ingredientModels ?? new GameObject[0])
                if (IsCommonW2Asset(m != null ? AssetDatabase.GetAssetPath(m) : null))
                    return true;
        }
        return false;
    }

    /// <summary>是否 commonW2 Burger大全共享库内资产。</summary>
    public static bool IsCommonW2Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.StartsWith(CommonW2Root + "/", StringComparison.Ordinal);
    }

    /// <summary>关卡是否引用了 commonW3 沙拉大全资产（菜谱本体在 commonW3，
    ///  或关卡集本地菜谱的组成/成品模型指向 commonW3 素材）。</summary>
    private static bool ReferencesCommonW3(LevelInfoSO info)
    {
        if (info == null)
            return false;
        foreach (var r in DependencyRecipes(info))
        {
            if (ReferencesCommonW3Deep(r))
                return true;
        }
        foreach (var r in info.optionalRecipeMatchListItems ?? new ScriptableObject[0])
        {
            if (ReferencesCommonW3Deep(r))
                return true;
        }
        return false;
    }

    /// <summary>资产本身在 commonW3，或其组成/成品模型（modelSO）引用 commonW3 资产。</summary>
    private static bool ReferencesCommonW3Deep(ScriptableObject so)
    {
        if (so == null)
            return false;
        if (IsCommonW3Asset(AssetDatabase.GetAssetPath(so)))
            return true;
        var recipe = so as CustomRecipeSO;
        if (recipe == null)
            return false;
        foreach (var c in recipe.compositionSOs ?? new ScriptableObject[0])
            if (IsCommonW3Asset(c != null ? AssetDatabase.GetAssetPath(c) : null))
                return true;
        foreach (var c in recipe.optionalSOs ?? new ScriptableObject[0])
            if (IsCommonW3Asset(c != null ? AssetDatabase.GetAssetPath(c) : null))
                return true;
        if (recipe.modelSO != null && IsCommonW3Asset(AssetDatabase.GetAssetPath(recipe.modelSO)))
            return true;
        return false;
    }

    /// <summary>是否 commonW3 沙拉大全共享库内资产。</summary>
    public static bool IsCommonW3Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.StartsWith(CommonW3Root + "/", StringComparison.Ordinal);
    }

    /// <summary>本关卡集是否有任意关卡需要 commonW3 bundle（导出 zip 按需携带）。
    ///  扫描 data/ 下全部 LevelInfo（含子目录），按菜谱实际引用判定，
    ///  并兼容 dependencies 已写入 commonW3 的历史数据。</summary>
    public static bool SetNeedsCommonW3Bundle(string levelSet)
    {
        if (string.IsNullOrEmpty(levelSet))
            return false;
        var dataDir = "Assets/LevelSets/" + levelSet + "/data";
        if (!AssetDatabase.IsValidFolder(dataDir))
            return false;
        foreach (var guid in AssetDatabase.FindAssets("t:LevelInfoSO", new[] { dataDir }))
        {
            var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (info == null)
                continue;
            if (ReferencesCommonW3(info))
                return true;
            if (info.dependencies != null)
            {
                for (int i = 0; i < info.dependencies.Length; i++)
                {
                    var d = info.dependencies[i];
                    if (!string.IsNullOrEmpty(d) &&
                        string.Equals(d, CommonW3BundleName, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        return false;
    }

    /// <summary>关卡是否引用了 commonW5 卷饼库 / 食材 / BGM / 桌台皮肤资产。</summary>
    private static bool ReferencesCommonW5(LevelInfoSO info)
    {
        if (info == null)
            return false;
        // OC1/AYCE BGM：LevelInfo.inLevelMusicSO 指向 commonW5 音乐 SO。
        if (info.inLevelMusicSO != null && IsCommonW5Asset(AssetDatabase.GetAssetPath(info.inLevelMusicSO)))
            return true;
        foreach (var r in DependencyRecipes(info))
        {
            if (ReferencesCommonW5Deep(r))
                return true;
        }
        foreach (var r in info.allIngredients ?? new ScriptableObject[0])
        {
            if (r != null && IsCommonW5Asset(AssetDatabase.GetAssetPath(r)))
                return true;
        }
        foreach (var r in info.optionalRecipeMatchListItems ?? new ScriptableObject[0])
        {
            if (ReferencesCommonW5Deep(r))
                return true;
        }
        return false;
    }

    /// <summary>资产本身在 commonW5，或其组成/成品模型引用 commonW5 资产。</summary>
    private static bool ReferencesCommonW5Deep(ScriptableObject so)
    {
        if (so == null)
            return false;
        if (IsCommonW5Asset(AssetDatabase.GetAssetPath(so)))
            return true;
        var recipe = so as CustomRecipeSO;
        if (recipe == null)
            return false;
        foreach (var c in recipe.compositionSOs ?? new ScriptableObject[0])
            if (IsCommonW5Asset(c != null ? AssetDatabase.GetAssetPath(c) : null))
                return true;
        foreach (var c in recipe.optionalSOs ?? new ScriptableObject[0])
            if (IsCommonW5Asset(c != null ? AssetDatabase.GetAssetPath(c) : null))
                return true;
        if (recipe.modelSO != null && IsCommonW5Asset(AssetDatabase.GetAssetPath(recipe.modelSO)))
            return true;
        return false;
    }

    /// <summary>是否 commonW5 增量库内资产。</summary>
    public static bool IsCommonW5Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.StartsWith(CommonW5Root + "/", StringComparison.Ordinal);
    }

    /// <summary>是否 commonW6 原版补充库内资产。</summary>
    public static bool IsCommonW6Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.StartsWith(CommonW6Root + "/", StringComparison.Ordinal);
    }

    /// <summary>本关卡集是否有任意关卡需要 commonW5 bundle（导出 zip 按需携带）。</summary>
    public static bool SetNeedsCommonW5Bundle(string levelSet)
    {
        if (string.IsNullOrEmpty(levelSet))
            return false;
        var dataDir = "Assets/LevelSets/" + levelSet + "/data";
        if (!AssetDatabase.IsValidFolder(dataDir))
            return false;
        foreach (var guid in AssetDatabase.FindAssets("t:LevelInfoSO", new[] { dataDir }))
        {
            var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (info == null)
                continue;
            if (ReferencesCommonW5(info))
                return true;
            if (info.dependencies != null)
            {
                for (int i = 0; i < info.dependencies.Length; i++)
                {
                    var d = info.dependencies[i];
                    if (!string.IsNullOrEmpty(d) &&
                        string.Equals(d, CommonW5BundleName, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        return false;
    }

    /// <summary>本关卡集是否有任意关卡需要 commonW2 bundle（导出 zip 按需携带）。
    ///  扫描 data/ 下全部 LevelInfo（含子目录），按菜谱实际引用判定，
    ///  并兼容 dependencies 已写入 commonW2 的历史数据。</summary>
    public static bool SetNeedsCommonW2Bundle(string levelSet)
    {
        if (string.IsNullOrEmpty(levelSet))
            return false;
        var dataDir = "Assets/LevelSets/" + levelSet + "/data";
        if (!AssetDatabase.IsValidFolder(dataDir))
            return false;
        foreach (var guid in AssetDatabase.FindAssets("t:LevelInfoSO", new[] { dataDir }))
        {
            var info = AssetDatabase.LoadAssetAtPath<LevelInfoSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (info == null)
                continue;
            if (ReferencesCommonW2(info))
                return true;
            if (info.dependencies != null)
            {
                for (int i = 0; i < info.dependencies.Length; i++)
                {
                    var d = info.dependencies[i];
                    if (!string.IsNullOrEmpty(d) &&
                        string.Equals(d, CommonW2BundleName, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        return false;
    }

    /// <summary>是否本地源库资产（common03 / commonW1 / common01 / common02）：这些目录里的
    ///  wrapper prefab 与 PseudoPrefabSO 都按 bundleName 指向游戏原 bundle，
    ///  可安全解析注册依赖（AddDependency 只收实际存在的 bundle）。</summary>
    private static bool IsLocalSourceAsset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return IsCommon03Asset(assetPath)
            || IsCommonW1Asset(assetPath)
            || IsCommonW4Asset(assetPath)
            || IsCommonW6Asset(assetPath)
            || IsCommon04Asset(assetPath)
            || IsCustomContentAsset(assetPath)
            || assetPath.IndexOf("/common01/", StringComparison.Ordinal) >= 0
            || assetPath.IndexOf("/common02/", StringComparison.Ordinal) >= 0;
    }

    /// <summary>保存布局（/api/scene/layout）时调用：仅校验文档中的历史引用
    ///  （历史 Import / custom_web 拷贝引用告警，提示重新放置），并收集 doc 引用到的
    ///  common03 资产所需游戏 bundle，供 SyncLevelInfo 注册依赖。
    ///  不再做任何拷贝/引用改写。返回空映射（保留签名兼容调用方）。</summary>
    public static Dictionary<string, string> EnsureDocCopies(string levelSet, LayoutDocumentDto doc)
    {
        var map = new Dictionary<string, string>();
        if (doc == null || doc.items == null)
            return map;
        _pendingDocBundles.Clear();
        _docLevelSet = levelSet;
        foreach (var it in doc.items)
        {
            if (it == null)
                continue;
            ValidateDocGuid(it.prefabGuid);
            ValidateDocGuid(it.pseudoPrefabGuid);
            LayoutEditorCommonW6Dependencies.CollectBundleNamesForGuid(
                it.prefabGuid, _pendingDocBundles);
            LayoutEditorCommonW6Dependencies.CollectBundleNamesForGuid(
                it.pseudoPrefabGuid, _pendingDocBundles);
            if (it.dispenser != null)
                ValidateDocGuid(it.dispenser.spawnerItemPrefabGuid);
            // 随机食材箱：候选食材的 bundle 也要进依赖收集（CustomStub.RandomCrate
            // 运行时按 bundleName 直读食材 prefab；菜谱保存重建 dependencies 时
            // 依赖 _pendingDocBundles 里这份收集，避免随机食材的 bundle 被挤掉）
            if (it.dispenser != null && it.dispenser.randomItemGuids != null)
                foreach (var g in it.dispenser.randomItemGuids)
                    ValidateDocGuid(g);
            if (it.foodSpawner != null && it.foodSpawner.attachmentPrefabGuids != null)
                foreach (var g in it.foodSpawner.attachmentPrefabGuids)
                    ValidateDocGuid(g);
            if (it.cookingUtensil != null && it.cookingUtensil.allowedIngredientGuids != null)
                foreach (var g in it.cookingUtensil.allowedIngredientGuids)
                    ValidateDocGuid(g);
            if (it.cleanPlateStack != null)
                ValidateDocGuid(it.cleanPlateStack.platePrefabGuid);
            if (it.meshWithMaterial != null)
            {
                ValidateDocGuid(it.meshWithMaterial.pseudoPrefabGuid);
                ValidateDocGuid(it.meshWithMaterial.materialGuid);
                LayoutEditorCommonW6Dependencies.CollectBundleNamesForGuid(
                    it.meshWithMaterial.pseudoPrefabGuid, _pendingDocBundles);
                LayoutEditorCommonW6Dependencies.CollectBundleNamesForGuid(
                    it.meshWithMaterial.materialGuid, _pendingDocBundles);
            }
            if (it.soArray != null && it.soArray.pseudoPrefabGuids != null)
                foreach (var g in it.soArray.pseudoPrefabGuids)
                {
                    ValidateDocGuid(g);
                    LayoutEditorCommonW6Dependencies.CollectBundleNamesForGuid(
                        g, _pendingDocBundles);
                }
            if (it.webBackpack != null && it.webBackpack.initialFillGuids != null)
                foreach (var g in it.webBackpack.initialFillGuids)
                    ValidateDocGuid(g);
            if (!string.IsNullOrEmpty(it.prefabAssetPath) && IsCommonW4Asset(it.prefabAssetPath))
                _pendingDocBundles.Add(CommonW4BundleName);
            if (!string.IsNullOrEmpty(it.prefabAssetPath) && IsCustomContentAsset(it.prefabAssetPath))
            {
                if (!string.IsNullOrEmpty(levelSet))
                    _pendingDocBundles.Add(levelSet + "/" + CustomContentDirName);
                _pendingDocBundles.Add(Common04BundleName);
            }
            if (!string.IsNullOrEmpty(it.prefabAssetPath) && IsCommon04Asset(it.prefabAssetPath))
                _pendingDocBundles.Add(Common04BundleName);
            if (!string.IsNullOrEmpty(it.prefabAssetPath) && IsCommonW5Asset(it.prefabAssetPath))
                _pendingDocBundles.Add(CommonW5BundleName);
            if (!string.IsNullOrEmpty(it.prefabAssetPath) && IsCommonW6Asset(it.prefabAssetPath))
                _pendingDocBundles.Add(CommonW6BundleName);
        }
        return map;
    }

    public static bool IsCommonW4Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.StartsWith(CommonW4Root + "/", StringComparison.Ordinal);
    }

    public static bool IsCommon04Asset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.StartsWith(Common04Root + "/", StringComparison.Ordinal);
    }

    /// <summary>是否关卡集自定义内容目录（Assets/LevelSets/&lt;set&gt;/custom_content/）资产。</summary>
    public static bool IsCustomContentAsset(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        return assetPath.IndexOf("/" + CustomContentDirName + "/", StringComparison.Ordinal) >= 0;
    }

    /// <summary>校验单个 doc 引用 guid：历史引用告警；common03 引用收集其游戏 bundle。</summary>
    private static void ValidateDocGuid(string guid)
    {
        if (string.IsNullOrEmpty(guid))
            return;
        var path = AssetDatabase.GUIDToAssetPath(guid);
        if (string.IsNullOrEmpty(path))
            return; // 无法解析的 guid 由上层既有逻辑处理
        if (path.IndexOf("/Editor/LayoutEditor/Import/", StringComparison.Ordinal) >= 0)
        {
            LayoutEditorLog.LogWarning("[通用内容] 场景仍引用已迁移的 Import 源库资产（请删除并重新放置）: " + path);
            return;
        }
        if (path.IndexOf("/" + CustomDirName + "/", StringComparison.Ordinal) >= 0)
        {
            LayoutEditorLog.LogWarning("[通用内容] 场景仍引用已废弃的 custom_web 拷贝（请删除并重新放置为 common03 资产）: " + path);
            return;
        }
        // 自定义内容（per-set custom_content）与上游 common04 supplies：依赖包/关卡
        // 侧统一注册 common04；custom_content 本身由 item prefab 路径在
        // EnsureDocCopies 里按 levelSet 注册。
        if (IsCustomContentAsset(path) || IsCommon04Asset(path))
        {
            _pendingDocBundles.Add(Common04BundleName);
            if (IsCustomContentAsset(path) && !string.IsNullOrEmpty(_docLevelSet))
                _pendingDocBundles.Add(_docLevelSet + "/" + CustomContentDirName);
            return;
        }
        // commonW5 本地直引资产（音乐 SO / 桌台皮肤 SO / 食材 SO / 菜谱）：
        // 记录 commonW5 依赖（Loader 常驻加载，这里用于导出 zip 与 dependencies 一致性）。
        if (IsCommonW5Asset(path))
        {
            _pendingDocBundles.Add(CommonW5BundleName);
            return;
        }
        // commonW6 原版补充库（造景/地板 bundle 引用 SO；目标 bundle 由 LayoutEditorCommonW6Dependencies 同步）。
        if (IsCommonW6Asset(path))
        {
            _pendingDocBundles.Add(CommonW6BundleName);
            LayoutEditorCommonW6Dependencies.CollectBundleNamesForAsset(
                path, _pendingDocBundles);
            return;
        }
        // 依赖注册仅针对本地源库资产（common03 / common01 / common02）：
        // 这里的 wrapper prefab / SO 都指向游戏原 bundle（AddDependency 只收
        // StreamingAssets 实际存在的 bundle，多注册无害）。
        if (!IsLocalSourceAsset(path))
            return;
        var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
        if (so != null && !string.IsNullOrEmpty(so.bundleName))
        {
            _pendingDocBundles.Add(so.bundleName);
            return;
        }
        // guid 指向 wrapper prefab（新放置物品的 prefabGuid 即此形态）而非 SO：
        // 读其 PseudoPrefabStub 家族指向的 PseudoPrefabSO（含真实 bundleName），
        // 否则首次保存时 bundle 依赖缺失，编辑器 Reload 按缺失 bundle 实例化
        // 抛 KeyNotFoundException（被吞）→ 场景里该物品为空。
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
            return;
        foreach (var stub in prefab.GetComponents<PseudoPrefabStub>())
        {
            if (stub == null || stub.pseudoPrefabSO == null)
                continue;
            if (!string.IsNullOrEmpty(stub.pseudoPrefabSO.bundleName))
                _pendingDocBundles.Add(stub.pseudoPrefabSO.bundleName);
            var stackStub = stub as PseudoPrefabCleanPlateStackStub;
            if (stackStub != null && stackStub.platePseudoPrefabSO != null &&
                !string.IsNullOrEmpty(stackStub.platePseudoPrefabSO.bundleName))
                _pendingDocBundles.Add(stackStub.platePseudoPrefabSO.bundleName);
        }
    }

    /// <summary>保存菜谱（SetLevelRecipes）/场景写回后调用：注册 common03 相关 bundle 依赖。
    ///  不再做任何拷贝/引用改写。返回 0（保留签名兼容调用方）。</summary>
    public static int SyncLevelInfo(string levelSet, LevelInfoSO info)
    {
        if (info == null)
            return 0;
        EnsureWebDependencies(levelSet, info);
        return 0;
    }

    /// <summary>（已废弃）custom_web 全量同步机制随 common03 迁移退役，保留方法壳兼容调用方。</summary>
    public static int SyncAllWebContent(string levelSet)
    {
        return 0;
    }

    /// <summary>（已废弃）custom_web prefab 副本修复机制退役，保留方法壳兼容调用方。</summary>
    public static int RepairAllPrefabCopies(string levelSet)
    {
        return 0;
    }

    /// <summary>（已废弃）custom_web 副本 guid/分数修复机制退役，保留方法壳兼容调用方。</summary>
    public static void RepairLevelSet(string levelSet)
    {
    }

    // -------------------------------------------------------------
    // Dependencies
    // -------------------------------------------------------------

    /// <summary>兼容旧调用：等同于 EnsureWebDependencies。</summary>
    public static void EnsureAllWebBundleDependencies(string levelSet, LevelInfoSO info)
    {
        EnsureWebDependencies(levelSet, info);
    }

    /// <summary>Collect existing native bundleXX references from recipes and scene data.
    /// Shared/custom bundle delivery and preview loading use separate paths.</summary>
    public static void EnsureWebDependencies(string levelSet, LevelInfoSO info)
    {
        EnsureWebDependencies(levelSet, info, false);
    }

    /// <param name="replaceExisting">true：按当前 LevelInfo 引用重建 dependencies（保存菜谱覆盖写回）；
    ///  false：在已有 dependencies 上追加（场景写回）。</param>
    public static void EnsureWebDependencies(string levelSet, LevelInfoSO info, bool replaceExisting)
    {
        if (info == null)
            return;
        LayoutEditorRecipeGuiRepair.SyncLevel(info);
        // Legacy salad consumers read recipes directly, including Campaign scripted orders.
        // Keep the active native menu intact and never re-enter Store.SyncRecipeData.
        var projection = UnityEngine.Object.Instantiate(info);
        try
        {
            projection.recipes = LayoutEditorLevelModeStore.CollectAllRecipes(info);
            EnsureWebDependenciesCore(levelSet, projection, replaceExisting);
            info.optionalRecipeMatchListItems = projection.optionalRecipeMatchListItems;
            LayoutEditorRecipeGuiRepair.SyncLevel(info);
            info.dependencies = projection.dependencies;
            EditorUtility.SetDirty(info);
        }
        finally { UnityEngine.Object.DestroyImmediate(projection); }
    }

    private static ScriptableObject[] DependencyRecipes(LevelInfoSO info)
    {
        return LayoutEditorLevelModeStore.CollectAllRecipes(info);
    }

    private static void EnsureWebDependenciesCore(string levelSet, LevelInfoSO info, bool replaceExisting)
    {
        var recipes = DependencyRecipes(info);
        var deps = replaceExisting
            ? new List<string>()
            : new List<string>(info.dependencies ?? new string[0]);
        if (levelSet != null)
        {
            foreach (var r in recipes)
            {
                var custom = r as CustomRecipeSO;
                if (custom == null || custom.platingStepSO == null)
                    continue;
                AddDependency(deps, custom.platingStepSO.bundleName);
            }
        }
        AddDependency(deps, Common03BundleName);
        AddDependency(deps, CommonW1BundleName);
        // Burger大全：仅当关卡实际选用 commonW2 菜谱/组装定义时注册 commonW2 依赖。
        if (ReferencesCommonW2(info))
            AddDependency(deps, CommonW2BundleName);
        // 沙拉大全：仅当关卡实际选用 commonW3 菜谱（或本地菜谱引用其素材）时注册。
        if (ReferencesCommonW3(info))
            AddDependency(deps, CommonW3BundleName);
        // commonW5：卷饼库 / Web 食材 / OC1·AYCE BGM / 桌台皮肤被引用时注册。
        if (ReferencesCommonW5(info) || _pendingDocBundles.Contains(CommonW5BundleName))
            AddDependency(deps, CommonW5BundleName);
        // The pan's native batter wrapper is recipe-driven, not an Optional item.
        if (LayoutEditorPancakeFill.HasPlainPancake(info))
        {
            AddDependency(deps, CommonW5BundleName);
            AddDependency(deps, "bundle18");
        }
        if (_pendingDocBundles.Contains(CommonW4BundleName))
            AddDependency(deps, CommonW4BundleName);
        foreach (var b in _pendingDocBundles)
            AddDependency(deps, b);

        if (recipes.Length > 0)
        {
            foreach (var r in recipes)
            {
                if (r == null)
                    continue;
                var rp = AssetDatabase.GetAssetPath(r);
                if (string.IsNullOrEmpty(rp) || !IsCommon03Asset(rp))
                    continue;
                // 菜谱资产自身指向的游戏 bundle（真实菜谱 prefab 所在）
                var pseudo = r as PseudoPrefabSO;
                if (pseudo != null && !string.IsNullOrEmpty(pseudo.bundleName))
                    AddDependency(deps, pseudo.bundleName);
                // 叶食材的游戏 bundle（食材未必出现在 allIngredients 中）
                var id = Path.GetFileNameWithoutExtension(rp);
                string step;
                string[] ings;
                if (LayoutEditorRecipeKnowledge.TryGetOriginal(id, out step, out ings))
                {
                    foreach (var ing in ings)
                        AddWebAssetBundleDep(deps, "Ingredients", ing);
                }
            }
        }
        if (info.allIngredients != null)
        {
            foreach (var ing in info.allIngredients)
            {
                if (ing == null)
                    continue;
                var ip = AssetDatabase.GetAssetPath(ing);
                if (string.IsNullOrEmpty(ip) || !IsCommon03Asset(ip))
                    continue;
                if (!string.IsNullOrEmpty(ing.bundleName))
                    AddDependency(deps, ing.bundleName);
            }
        }
        if (info.includeRecipeMatchLists != null)
        {
            foreach (var ml in info.includeRecipeMatchLists)
            {
                if (ml == null)
                    continue;
                if (!string.IsNullOrEmpty(ml.bundleName))
                    AddDependency(deps, ml.bundleName);
            }
        }
        // allCookingSteps（官方 DLC 菜谱步骤登记，尤其火锅 HotPot / 烤盘）：
        // 包装指向的 bundle 必须进 dependencies，否则真机 LoadAsset 抛 KeyNotFoundException。
        if (info.allCookingSteps != null)
        {
            foreach (var cs in info.allCookingSteps)
            {
                if (cs == null)
                    continue;
                if (!string.IsNullOrEmpty(cs.bundleName))
                    AddDependency(deps, cs.bundleName);
            }
        }
        // optionalRecipeMatchListItems（菜谱管理 Optional tab 手动写入的 DLC 菜谱/
        // hotdog 酱料/披萨部件等）：按反射读 bundleName 注册（与 LevelAdminApi
        // AnalyzeBundles 的 CollectBundleNames 同款），否则条目指向的 bundle
        // （如 dlc11 酱料 bundle427/428）不会进 dependencies，运行时 LoadAsset 抛
        // KeyNotFoundException。旧自动填充时代靠保存菜谱顺带写入，现在必须在此收口。
        if (info.optionalRecipeMatchListItems != null)
        {
            foreach (var so in info.optionalRecipeMatchListItems)
            {
                if (so == null)
                    continue;
                var bn = ReadBundleNameField(so);
                if (!string.IsNullOrEmpty(bn))
                    AddDependency(deps, bn);
            }
        }
        LayoutEditorSaladSauceFactory.SyncOptionals(info);
        LayoutEditorUnifiedHotdog.SyncOptionals(info, recipes);
        LayoutEditorCatalogApi.SyncTomatoPastaOptional(info, recipes);
        LayoutEditorCatalogApi.SyncBurritoOptional(info, recipes);
        LayoutEditorCatalogApi.SyncUnifiedPizzaOptionals(info, recipes);
        LayoutEditorCatalogApi.SyncUnifiedSmoresOptional(info, recipes);
        LayoutEditorCatalogApi.SyncMealDealSides(info, recipes);
        LayoutEditorCatalogApi.SyncSushiOptionalCombo(info, recipes);
        LayoutEditorSaladSauceFactory.AddDependencies(info, deps);
        {
            // Nested recipes, steps, plating and active Horde enemies can all
            // reference wrappers outside common03; register only existing native bundles.
            var paths = new List<string>();
            // Do not traverse player-config assets: their inactive mode fields may
            // still reference old scripted menus or Horde graphs.
            var roots = new List<UnityEngine.Object>(LayoutEditorLevelModeStore.CollectAllRecipes(info));
            roots.AddRange(LayoutEditorLevelModeStore.CollectHordeEnemies(info));
            if (info.allIngredients != null) roots.AddRange(info.allIngredients);
            if (info.allCookingSteps != null) roots.AddRange(info.allCookingSteps);
            if (info.includeRecipeMatchLists != null) roots.AddRange(info.includeRecipeMatchLists);
            if (info.optionalRecipeMatchListItems != null) roots.AddRange(info.optionalRecipeMatchListItems);
            // Newly repaired icon SOs may still be dirty. Read their in-memory
            // references instead of relying only on the imported dependency graph.
            var pendingRecipes = new Stack<UnityEngine.Object>(roots);
            var visitedRecipes = new HashSet<UnityEngine.Object>();
            while (pendingRecipes.Count > 0)
            {
                var recipe = pendingRecipes.Pop() as CustomRecipeSO;
                if (recipe == null || !visitedRecipes.Add(recipe)) continue;
                if (recipe.cookingStepIconSO != null) AddDependency(deps, recipe.cookingStepIconSO.bundleName);
                if (recipe.mixingIconSO != null) AddDependency(deps, recipe.mixingIconSO.bundleName);
                foreach (var child in recipe.compositionSOs ?? new ScriptableObject[0]) pendingRecipes.Push(child);
                foreach (var child in recipe.optionalSOs ?? new ScriptableObject[0]) pendingRecipes.Push(child);
            }
            foreach (var root in roots)
            {
                var path = AssetDatabase.GetAssetPath(root);
                if (!string.IsNullOrEmpty(path)) paths.Add(path);
            }
            if (paths.Count > 0)
                foreach (var path in AssetDatabase.GetDependencies(paths.ToArray(), true))
                {
                    var pseudo = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(path);
                    if (pseudo != null) AddDependency(deps, pseudo.bundleName);
                    AddDependency(deps, AssetDatabase.GetImplicitAssetBundleName(path));
                }
        }
        info.dependencies = LayoutEditorNativeDependencies.Filter(deps);
        EditorUtility.SetDirty(info);
    }

    /// <summary>反射读 bundleName 公有字段（PseudoPrefabSO / PseudoPrefabSORecipe /
    ///  CustomRecipeSO.platingStepSO 之外的各类 optional 条目统一处理）。</summary>
    private static string ReadBundleNameField(object obj)
    {
        if (obj == null)
            return null;
        var f = obj.GetType().GetField("bundleName", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        return f != null ? f.GetValue(obj) as string : null;
    }

    /// <summary>在 common03/&lt;sub&gt; 下按 id 找资产并注册其 bundleName 依赖。</summary>
    private static void AddWebAssetBundleDep(List<string> deps, string sub, string id)
    {
        if (string.IsNullOrEmpty(id))
            return;
        var absRoot = AbsPath(Common03Root + "/" + sub);
        if (!Directory.Exists(absRoot))
            return;
        var files = Directory.GetFiles(absRoot, id + ".asset", SearchOption.AllDirectories);
        if (files.Length == 0)
            return;
        var rel = Common03Root + "/" + sub + files[0].Substring(absRoot.Length).Replace('\\', '/');
        var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(rel);
        if (so != null && !string.IsNullOrEmpty(so.bundleName))
            AddDependency(deps, so.bundleName);
    }

    private static void AddDependency(List<string> deps, string bundleName)
    {
        if (!LayoutEditorNativeDependencies.IsNativeBundle(bundleName))
            return;
        if (deps.Contains(bundleName))
            return;
        if (!LayoutEditorCatalogApi.BundleFileExists(bundleName))
            return;
        deps.Add(bundleName);
    }

    // -------------------------------------------------------------
    // Web 内置菜谱：显式安装 / 移除（已废弃）
    // -------------------------------------------------------------

    /// <summary>（已废弃）通用内容改为 common03 直接引用，无需安装。</summary>
    public static string InstallRecipes(string levelSet, string[] ids)
    {
        return "通用内容已改为 common03 直接引用（静态 JSON 选取），无需安装。";
    }

    /// <summary>（已废弃）通用内容改为 common03 直接引用，无需卸载。</summary>
    public static WebRecipeUninstallResultDto UninstallRecipes(string levelSet, string[] ids)
    {
        return new WebRecipeUninstallResultDto
        {
            ok = false,
            error = "通用内容已改为 common03 直接引用（静态 JSON 选取），无需卸载。"
        };
    }

    // -------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------

    private static string AbsPath(string assetPath)
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "../" + assetPath)).Replace('\\', '/');
    }
}
