using System.Collections.Generic;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 烤菜烤盘「默认能放」：把所选烤菜菜谱的叶食材自动登记为烤盘额外食材。
///
/// 背景：编辑器推荐/放置的基础版烤盘（utensil_roasting_tray，dlc07/bundle297）内置
/// m_approvedContentsList（DLC07_RoastingTrayObjectsLookup）只含基础/dlc07 烤菜食材节点
/// （Beef_Roast uID 54456、Chicken_Roast 32308 等）；dlc09 烤菜食材（dlc09_beef_roast
/// 等，uID 380152/380168/380160/380188/380176）是另一组独立节点。未登记时运行时
/// CookableContainer.AllowItemPlacement 查 GetPrefabForNode 找不到节点而拒绝放入。
/// 只有前端「自动填充道具」才写 allowedIngredientGuids，手动放置烤盘时不登记 →
/// 进游戏放不进去。
///
/// 处理：保存布局（SceneLayoutApplier.Apply）与保存菜谱（SetLevelRecipes）后，把
/// LevelInfo 所选菜谱中 RoastingTray 步骤菜谱的叶食材（PseudoPrefabSO）登记为场景里
/// 所有烤盘 stub 的 allowedIngredientSOs（布局写回只增不删，保存菜谱覆盖）：
///  - 已有派生 stub（自动填充过）→ 直接追加 allowedIngredientSOs；
///  - 只有基础 stub（手动放置）→ 复用 LayoutEditorStubIO.ApplyStub 补挂派生
///    stub + 派生运行时组件（PseudoPrefabCookingUtensil.Setup 才会重建
///    approvedContents），并写入叶食材。
/// 按关卡实际所选菜谱取食材，dlc07 与 dlc09 都覆盖，不依赖前端时机。宿主文件一律不动。
/// </summary>
public static class LayoutEditorRoastTrayFill
{
    /// <summary>把所选烤菜菜谱的叶食材合并进场景所有烤盘 stub 的 allowedIngredientSOs（只增不删）。</summary>
    public static void EnsureRoastTrayIngredients(LevelInfoSO info)
    {
        ApplyTrayIngredients(info, true);
    }

    /// <summary>保存菜谱时覆盖同步：仅保留当前 LevelInfo 烤菜菜谱所需食材。</summary>
    public static void SyncRoastTrayIngredients(LevelInfoSO info)
    {
        ApplyTrayIngredients(info, false);
    }

    private static void ApplyTrayIngredients(LevelInfoSO info, bool merge)
    {
        if (info == null) return;
        var required = CollectRoastTrayIngredients(info);
        if (merge && required.Count == 0) return;

        // FindObjectsOfType 会漏掉未激活的分 P 根。只遍历此关已加载场景，不能改到资源或环境物件。
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!scene.IsValid() || !scene.isLoaded) continue;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var stub in root.GetComponentsInChildren<PseudoPrefabStub>(true))
            {
                if (stub == null || !IsRoastTray(stub) || LayoutEditorStubIO.IsUnderManagerEnvironment(stub.transform)
                    || !LayoutEditorLevelModeStore.OwnsRecipeConsumer(info, stub)) continue;
                var go = stub.gameObject;
                var tray = go.GetComponent<PseudoPrefabCookingUtensilStub>();
                if (tray == null)
                {
                    if (required.Count == 0) continue;
                    LayoutEditorStubIO.ApplyStub(go, new LayoutItemDto {
                        stubKind = "CookingUtensil",
                        cookingUtensil = new LayoutCookingUtensilStubDto {
                            capacity = LayoutEditorStubIO.NativeUtensilCapacityForId(go.name)
                        }
                    });
                    tray = go.GetComponent<PseudoPrefabCookingUtensilStub>();
                    if (tray == null) continue;
                }
                if (WriteIngredients(tray, required, merge)) EditorSceneManager.MarkSceneDirty(scene);
            }
        }
    }

    private static bool IsRoastTray(PseudoPrefabStub stub)
    {
        if (stub.gameObject == null)
            return false;
        if (stub.gameObject.name.IndexOf("roasting_tray", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        var so = stub.pseudoPrefabSO;
        return so != null && so.prefabName != null &&
            so.prefabName.IndexOf("roasting_tray", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // 与 StubIO 的写回路径一致：Unity 2017 prefab 实例直接赋数组会残留旧 Array.size，
    // 保存重开后食材变成 None。模型必须跟着食材迁移，不能按新的下标沿用旧槽位。
    private static bool WriteIngredients(PseudoPrefabCookingUtensilStub tray, List<PseudoPrefabSO> required, bool merge)
    {
        var serialized = new SerializedObject(tray);
        var allowed = serialized.FindProperty("allowedIngredientSOs");
        var previous = new List<Object>();
        var next = new List<Object>();
        for (int i = 0; i < allowed.arraySize; i++)
        {
            var so = allowed.GetArrayElementAtIndex(i).objectReferenceValue;
            previous.Add(so);
            if (merge && so != null && !next.Contains(so)) next.Add(so);
        }
        foreach (var so in required)
            if (!next.Contains(so)) next.Add(so);

        var capacity = serialized.FindProperty("capacity");
        if (next.Count > 0 && capacity.intValue <= 0)
            capacity.intValue = LayoutEditorStubIO.NativeUtensilCapacityForId(tray.name);
        foreach (var name in new[] { "models", "modelSOs" })
        {
            var models = serialized.FindProperty(name);
            if (models.arraySize == 0) continue;
            var old = new Object[models.arraySize];
            for (int i = 0; i < old.Length; i++) old[i] = models.GetArrayElementAtIndex(i).objectReferenceValue;
            models.arraySize = next.Count;
            for (int i = 0; i < next.Count; i++)
            {
                var index = previous.IndexOf(next[i]);
                models.GetArrayElementAtIndex(i).objectReferenceValue = index >= 0 && index < old.Length ? old[index] : null;
            }
        }
        allowed.arraySize = next.Count;
        for (int i = 0; i < next.Count; i++) allowed.GetArrayElementAtIndex(i).objectReferenceValue = next[i];
        return serialized.ApplyModifiedProperties();
    }

    /// <summary>收集 LevelInfo 所选菜谱中 RoastingTray 步骤菜谱的叶食材 PseudoPrefabSO
    ///  （从 common03/common01/common02 本地源库按 id 解析；dlc07/dlc09 都覆盖）。</summary>
    public static List<PseudoPrefabSO> CollectRoastTrayIngredients(LevelInfoSO info)
    {
        var result = new List<PseudoPrefabSO>();
        if (info == null)
            return result;
        var seen = new HashSet<Object>();
        foreach (var r in LayoutEditorLevelModeStore.CollectAllRecipes(info))
        {
            if (r == null)
                continue;
            var custom = r as CustomRecipeSO;
            if (custom != null)
            {
                if (LayoutEditorRecipeKnowledge.CustomCookingStep(custom) != "RoastingTray")
                    continue;
                var leaves = new List<PseudoPrefabSO>();
                LayoutEditorAllIngredientsFill.CollectCustomRecipeIngredients(custom, leaves, new HashSet<CustomRecipeSO>());
                foreach (var leaf in leaves)
                    if (seen.Add(leaf))
                        result.Add(leaf);
                continue;
            }
            var path = AssetDatabase.GetAssetPath(r);
            var id = string.IsNullOrEmpty(path) ? null : System.IO.Path.GetFileNameWithoutExtension(path);
            string step;
            string[] ings;
            var original = r as PseudoPrefabSORecipe;
            if (!LayoutEditorRecipeKnowledge.TryGetOriginal(id, out step, out ings) &&
                (original == null || (!LayoutEditorRecipeKnowledge.TryGetOriginal(original.prefabName + "_SO", out step, out ings) &&
                                      !LayoutEditorRecipeKnowledge.TryGetOriginal(original.prefabName, out step, out ings))))
                continue;
            if (step != "RoastingTray")
                continue;
            foreach (var ing in ings)
            {
                var so = LoadIngredientSo(ing);
                if (so != null && seen.Add(so))
                    result.Add(so);
            }
        }
        return result;
    }

    public static PseudoPrefabSO LoadIngredientSo(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        // 优先 common03（dlc 换皮）；基础食材（如 CarrotSO）在 common01/common02。
        // 与 LayoutEditorCustomIngredients.IsLocalSourceAsset 一致，只查本地源库。
        string[] roots =
        {
            "Assets/common03/food/Ingredients",
            "Assets/common01/food/Ingredients",
            "Assets/common02/food/Ingredients",
        };
        foreach (var root in roots)
        {
            var absRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../" + root));
            if (!System.IO.Directory.Exists(absRoot))
                continue;
            var files = System.IO.Directory.GetFiles(absRoot, id + ".asset", System.IO.SearchOption.AllDirectories);
            if (files.Length > 0)
            {
                var rel = root + files[0].Substring(absRoot.Length).Replace('\\', '/');
                var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(rel);
                if (so != null)
                    return so;
            }
        }
        // 文件名大小写 / prefabName 与文件名不一致时：遍历匹配 prefabName 或文件名（忽略大小写）。
        foreach (var root in roots)
        {
            var absRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../" + root));
            if (!System.IO.Directory.Exists(absRoot))
                continue;
            var files = System.IO.Directory.GetFiles(absRoot, "*.asset", System.IO.SearchOption.AllDirectories);
            for (var i = 0; i < files.Length; i++)
            {
                var rel = root + files[i].Substring(absRoot.Length).Replace('\\', '/');
                var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(rel);
                if (so == null)
                    continue;
                if (!string.IsNullOrEmpty(so.prefabName) &&
                    string.Equals(so.prefabName, id, System.StringComparison.OrdinalIgnoreCase))
                    return so;
                var fileId = System.IO.Path.GetFileNameWithoutExtension(files[i]);
                if (string.Equals(fileId, id, System.StringComparison.OrdinalIgnoreCase))
                    return so;
            }
        }
        return null;
    }
}
