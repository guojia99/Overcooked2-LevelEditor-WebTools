using System.Collections.Generic;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class LayoutEditorSteamerFill
{
    public static void SyncSteamerIngredients(LevelInfoSO info)
    {
        if (info == null)
            return;
        var steamerInputs = CollectSteamerInputs(info);
        RemoveSushiFromSteamers(info, steamerInputs);
        ApplyIngredients(steamerInputs, delegate(PseudoPrefabStub stub) {
            return IsSteamer(stub) && LayoutEditorLevelModeStore.OwnsRecipeConsumer(info, stub);
        }, 1);
        ApplyIngredients(CollectMixerInputs(info), delegate(PseudoPrefabStub stub) {
            return IsMixerBowl(stub) && LayoutEditorLevelModeStore.OwnsRecipeConsumer(info, stub);
        }, 4);
    }

    /// <summary>清理历史寿司误填项，保留实际蒸菜需要的共享食材（例如蒸鱼的 SushiFishSO）。</summary>
    private static void RemoveSushiFromSteamers(LevelInfoSO info, List<ScriptableObject> required)
    {
        bool sceneDirty = false;
        foreach (var stub in Object.FindObjectsOfType<PseudoPrefabStub>())
        {
            if (stub == null || stub.gameObject == null || !IsSteamer(stub)
                || !LayoutEditorLevelModeStore.OwnsRecipeConsumer(info, stub))
                continue;
            var derived = stub.gameObject.GetComponent<PseudoPrefabCookingUtensilStub>();
            if (derived == null || derived.allowedIngredientSOs == null)
                continue;
            var kept = new List<ScriptableObject>();
            bool removed = false;
            foreach (var so in derived.allowedIngredientSOs)
            {
                if (so == null)
                {
                    removed = true;
                    continue;
                }
                if (IsSushiNotForSteamer(so) && !required.Contains(so))
                {
                    removed = true;
                    continue;
                }
                kept.Add(so);
            }
            if (!removed)
                continue;
            derived.allowedIngredientSOs = kept.ToArray();
            sceneDirty = true;
        }
        if (sceneDirty)
            MarkScenesDirty();
    }

    private static bool IsSushiNotForSteamer(ScriptableObject so)
    {
        if (so == null)
            return false;
        var name = so.name;
        return name == "SushiRiceSO" || name == "RiceSO" || name == "SushiFishSO" ||
            name == "SushiPrawnSO" || name == "SeaweedSO";
    }

    private static void ApplyIngredients(
        List<ScriptableObject> required,
        System.Func<PseudoPrefabStub, bool> match,
        int capacity)
    {
        if (required.Count == 0)
            return;

        bool sceneDirty = false;
        foreach (var stub in Object.FindObjectsOfType<PseudoPrefabStub>())
        {
            if (stub == null || stub.gameObject == null || !match(stub))
                continue;
            var go = stub.gameObject;
            var derived = go.GetComponent<PseudoPrefabCookingUtensilStub>();
            if (derived == null)
            {
                var guids = new List<string>();
                foreach (var so in required)
                {
                    var path = AssetDatabase.GetAssetPath(so);
                    if (!string.IsNullOrEmpty(path))
                        guids.Add(AssetDatabase.AssetPathToGUID(path));
                }
                if (guids.Count == 0)
                    continue;
                var item = new LayoutItemDto
                {
                    stubKind = "CookingUtensil",
                    cookingUtensil = new LayoutCookingUtensilStubDto
                    {
                        capacity = capacity,
                        allowedIngredientGuids = guids.ToArray(),
                    },
                };
                LayoutEditorStubIO.ApplyStub(go, item);
                sceneDirty = true;
            }
            else
            {
                if (MergeIngredients(derived, required)) sceneDirty = true;
                // 旧图的空碗可能只允许一件，补白名单的同时保证能容纳面粉和馅料。
                if (capacity > 1 && derived.capacity == 1 && required.Count > 1)
                {
                    derived.capacity = 2;
                    sceneDirty = true;
                }
            }
        }

        if (sceneDirty)
            MarkScenesDirty();
    }

    private static void MarkScenesDirty()
    {
        foreach (var stub in Object.FindObjectsOfType<PseudoPrefabCookingUtensilStub>())
        {
            if (stub == null || stub.gameObject == null)
                continue;
            var scene = stub.gameObject.scene;
            if (scene.IsValid())
                EditorSceneManager.MarkSceneDirty(scene);
        }
    }

    // 原版烧麦是面粉 + 一种馅料。通用 PseudoPrefabSO 会被锅具当作生食材，
    // 所以终锅使用指向 bundle18 原节点的 PseudoPrefabSORecipe 引用。
    private static void AddOriginalInputs(ScriptableObject recipe, bool mixer, List<ScriptableObject> result)
    {
        if (recipe == null) return;
        string step;
        string[] ingredients;
        if (!LayoutEditorRecipeKnowledge.TryGetOriginal(recipe.name, out step, out ingredients)
            || step != "Steamer" || ingredients == null) return;
        string dough = null;
        switch (recipe.name)
        {
            case "Steamed_Carrot_SO": dough = "MixedFlourCarrot"; break;
            case "Steamed_Meat_SO": dough = "MixedFlourMeat"; break;
            case "Steamed_Prawns_SO": dough = "MixedFlourPrawns"; break;
        }
        if (!mixer && dough != null)
        {
            var node = AssetDatabase.LoadAssetAtPath<PseudoPrefabSORecipe>(
                "Assets/commonW6/recipe_support/" + dough + ".asset");
            if (node != null && !result.Contains(node)) result.Add(node);
            return;
        }
        if (mixer != (dough != null)) return;
        foreach (var id in ingredients)
        {
            var so = LayoutEditorRoastTrayFill.LoadIngredientSo(id);
            if (so != null && !result.Contains(so)) result.Add(so);
        }
    }

    private static List<ScriptableObject> CollectSteamerInputs(LevelInfoSO info)
    {
        var result = new List<ScriptableObject>();
        if (info == null)
            return result;
        foreach (var recipe in LayoutEditorLevelModeStore.CollectAllRecipes(info))
        {
            var custom = recipe as CustomRecipeSO;
            if (custom == null)
            {
                AddOriginalInputs(recipe, false, result);
                continue;
            }
            if (LayoutEditorRecipeKnowledge.CustomCookingStep(custom) != "Steamer")
                continue;
            if (custom.compositionSOs == null)
                continue;
            foreach (var comp in custom.compositionSOs)
            {
                if (comp == null)
                    continue;
                if ((comp is CustomRecipeSO || comp is PseudoPrefabSO || comp is PseudoPrefabSORecipe)
                    && !result.Contains(comp))
                    result.Add(comp);
            }
        }
        return result;
    }

    private static List<ScriptableObject> CollectMixerInputs(LevelInfoSO info)
    {
        var result = new List<ScriptableObject>();
        if (info == null)
            return result;
        foreach (var recipe in LayoutEditorLevelModeStore.CollectAllRecipes(info))
        {
            var custom = recipe as CustomRecipeSO;
            if (custom == null)
            {
                AddOriginalInputs(recipe, true, result);
                continue;
            }
            if (LayoutEditorRecipeKnowledge.CustomCookingStep(custom) != "Steamer")
                continue;
            if (custom.compositionSOs == null)
                continue;
            foreach (var comp in custom.compositionSOs)
            {
                var sub = comp as CustomRecipeSO;
                if (sub == null || sub.type != CustomRecipeSO.RecipeType.Mixed ||
                    sub.compositionSOs == null)
                    continue;
                foreach (var subComp in sub.compositionSOs)
                {
                    if (subComp == null || !(subComp is PseudoPrefabSO))
                        continue;
                    if (!result.Contains(subComp))
                        result.Add(subComp);
                }
            }
        }
        return result;
    }

    private static bool IsSteamer(PseudoPrefabStub stub)
    {
        if (stub.gameObject == null)
            return false;
        if (stub.gameObject.name.IndexOf("steamer", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        var so = stub.pseudoPrefabSO;
        return so != null && so.prefabName != null &&
            so.prefabName.IndexOf("steamer", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsMixerBowl(PseudoPrefabStub stub)
    {
        if (stub.gameObject == null)
            return false;
        if (stub.gameObject.name.IndexOf("mixerbowl", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        var so = stub.pseudoPrefabSO;
        return so != null && so.prefabName != null &&
            so.prefabName.IndexOf("mixerbowl", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool MergeIngredients(PseudoPrefabCookingUtensilStub stub, List<ScriptableObject> extra)
    {
        var cur = stub.allowedIngredientSOs;
        var merged = new List<ScriptableObject>();
        var seen = new HashSet<Object>();
        if (cur != null)
        {
            foreach (var so in cur)
            {
                if (so != null && seen.Add(so))
                    merged.Add(so);
            }
        }
        bool changed = false;
        foreach (var so in extra)
        {
            if (so != null && seen.Add(so))
            {
                merged.Add(so);
                changed = true;
            }
        }
        if (!changed)
            return false;
        stub.allowedIngredientSOs = merged.ToArray();
        return true;
    }
}
