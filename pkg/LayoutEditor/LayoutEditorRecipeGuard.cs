using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LevelEditor;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

// 既拦截 Web 提交的候选引用，也检查老关卡/外部导入资产。不要先把候选值写到 SO。
internal static class LayoutEditorRecipeGuard
{
    private const int MaxDepth = 64;
    private const int MaxExpansion = 4096;

    internal static string CheckRecipe(CustomRecipeSO root, ScriptableObject[] composition,
        ScriptableObject[] optional, ScriptableObject[] sauces)
    {
        var path = new HashSet<CustomRecipeSO>();
        path.Add(root); // 新建时还没有 SO，也要给根节点保留一层。
        int remaining = MaxExpansion;
        return CheckParts(composition, path, ref remaining) ?? CheckParts(optional, path, ref remaining)
            ?? CheckParts(sauces, path, ref remaining);
    }

    private static string CheckParts(ScriptableObject[] parts, HashSet<CustomRecipeSO> path, ref int remaining)
    {
        if (parts == null) return null;
        foreach (var part in parts)
        {
            // 计入同一节点在不同分支的每次展开，限制无环但呈指数增长的配方树。
            if (--remaining < 0) return "菜谱展开超过 " + MaxExpansion + " 项，请精简组成。";
            var child = part as CustomRecipeSO;
            if (child == null) continue;
            if (!path.Add(child)) return "菜谱循环引用：" + child.name + "，请检查组成、可选配料及酱料。";
            if (path.Count > MaxDepth) return "菜谱引用超过 " + MaxDepth + " 层：" + child.name;
            var sandwich = child as CustomRecipeOptionalSandwichSO;
            var error = CheckParts(child.compositionSOs, path, ref remaining)
                ?? CheckParts(child.optionalSOs, path, ref remaining)
                ?? CheckParts(sandwich == null ? null : sandwich.sauceSOs, path, ref remaining);
            if (error != null) return error;
            path.Remove(child); // 同一食材或子菜谱可以出现多次。
        }
        return null;
    }

    internal static string CheckNext(GameObject root, GameObject next, out GameObject terminal, bool creating = false)
    {
        terminal = next;
        int rootSteps = creating || root != null ? 1 : 0;
        HashSet<GameObject> visited = null;
        while (terminal != null)
        {
            if (terminal == root) return "可加工下一形态循环引用：" + terminal.name;
            var workable = terminal.GetComponent<WorkableItem>();
            if (workable == null) return null;
            if (visited == null) visited = new HashSet<GameObject>();
            if (!visited.Add(terminal)) return "可加工下一形态循环引用：" + terminal.name;
            if (visited.Count + rootSteps > MaxDepth)
                return "可加工下一形态超过 " + MaxDepth + " 层：" + terminal.name;
            terminal = workable.m_nextPrefab;
        }
        return "可加工下一形态引用无效或加工链未连接。";
    }
}

[InitializeOnLoad]
internal static class LayoutEditorRecipeGuardPatch
{
    static LayoutEditorRecipeGuardPatch()
    {
        var harmony = new Harmony("oc2.layouteditor.recipe-guard");
        Install(harmony, "GetIngredientOrderNode", typeof(GameObject), "BeforePrefab");
        Install(harmony, "GetItemOrderNode", typeof(GameObject), "BeforePrefab");
        Install(harmony, "GetOrderDefinitionNodeCustomRecipe", typeof(CustomRecipeSO), "BeforeRecipe");
    }

    private static void Install(Harmony harmony, string name, Type argument, string prefix)
    {
        try
        {
            var original = typeof(RecipeHelper).GetMethod(name, new[] { argument });
            var guard = typeof(LayoutEditorRecipeGuardPatch).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic);
            harmony.Patch(original, prefix: new HarmonyMethod(guard));
        }
        catch (Exception ex) { Debug.LogError("[recipe-guard] " + name + ": " + ex.Message); }
    }

    private static bool BeforePrefab(ref GameObject __0)
    {
        if (__0 == null) return false;
        GameObject terminal;
        var error = LayoutEditorRecipeGuard.CheckNext(null, __0, out terminal);
        if (error != null) throw new InvalidOperationException(error + "（起点：" + __0.name + "）");
        __0 = terminal; // 原方法从终点读取 OrderNode，不重复走链。
        return true;
    }

    private static void BeforeRecipe(CustomRecipeSO __0)
    {
        if (__0 == null) return;
        var sandwich = __0 as CustomRecipeOptionalSandwichSO;
        var error = LayoutEditorRecipeGuard.CheckRecipe(__0, __0.compositionSOs, __0.optionalSOs,
            sandwich == null ? null : sandwich.sauceSOs);
        if (error != null) throw new InvalidOperationException(error);
    }
}
