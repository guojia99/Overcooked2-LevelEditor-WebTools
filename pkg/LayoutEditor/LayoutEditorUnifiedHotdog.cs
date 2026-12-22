using System.Collections.Generic;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

/// <summary>统一热狗沿用 DLC08 面包，但炸洋葱和酱料使用统一节点。
/// 仅登记成品或原版的 OptionalHotdogs 不会更新面包的 PreparationContainer。</summary>
internal static class LayoutEditorUnifiedHotdog
{
    private const string AssemblyPath = "Assets/commonW6/recipe_support/Web_UnifiedHotdogAssembly.asset";

    internal static bool IsAssembly(ScriptableObject so)
    {
        return so is CustomRecipeOptionalBurgerSO && AssetDatabase.GetAssetPath(so) == AssemblyPath;
    }

    internal static bool UsesAssembly(LevelInfoSO info)
    {
        return info != null && info.optionalRecipeMatchListItems != null &&
            System.Array.Exists(info.optionalRecipeMatchListItems, IsAssembly);
    }

    // 调用者传入所有有效模式的菜单；不能用当前页或无效模式残留的菜谱判断。
    internal static void SyncOptionals(LevelInfoSO info, IEnumerable<ScriptableObject> recipes)
    {
        var selected = new List<CustomRecipeSO>();
        foreach (var recipe in recipes)
        {
            if (recipe is CustomRecipeSO && AssetDatabase.GetAssetPath(recipe).StartsWith(
                "Assets/commonW6/custom_recipes/hotdog/Web_Unified_DLC08_Hotdog_", System.StringComparison.Ordinal))
            {
                selected.Add((CustomRecipeSO)recipe);
            }
        }
        var items = new List<ScriptableObject>(info.optionalRecipeMatchListItems ?? new ScriptableObject[0]);
        if (selected.Count == 0)
        {
            // 只删除本功能专属的组装项。共享酱料、手动可选项及其他汉堡不归此处管理。
            if (items.RemoveAll(IsAssembly) > 0) info.optionalRecipeMatchListItems = items.ToArray();
            return;
        }
        var assembly = AssetDatabase.LoadAssetAtPath<CustomRecipeOptionalBurgerSO>(AssemblyPath);
        if (assembly == null || assembly.optionalSOs == null || assembly.optionalSOs.Length < 4)
            throw new System.InvalidOperationException("统一热狗组装资源缺失或不完整：" + AssemblyPath);
        if (!items.Contains(assembly)) items.Add(assembly);
        // 预制件白名单和联机匹配表是两个入口；同步登记组成中的熟制节点与调味机输出。
        foreach (var custom in selected)
        {
            if (custom.compositionSOs == null) continue;
            foreach (var part in custom.compositionSOs)
                if (part != null && System.Array.IndexOf(assembly.optionalSOs, part) >= 0 && !items.Contains(part))
                    items.Add(part);
        }
        info.optionalRecipeMatchListItems = items.ToArray();
    }
}
