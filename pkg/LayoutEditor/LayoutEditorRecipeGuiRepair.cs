using System;
using System.Collections.Generic;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

/// <summary>Repair authored recipe GUI data before dependency collection and export.</summary>
public static class LayoutEditorRecipeGuiRepair
{
    public static bool FillMissingIcons(CustomRecipeSO recipe)
    {
        if (recipe == null || recipe is ICustomRecipeOptional) return false;
        string iconName = null;
        var mixed = recipe.type == CustomRecipeSO.RecipeType.Mixed;
        if (mixed)
        {
            if (recipe.mixingIcon != null || recipe.mixingIconSO != null) return false;
            var step = recipe.cookingStepSO != null ? recipe.cookingStepSO.prefabName : "";
            if (string.IsNullOrEmpty(step) || step == "MixingBowl") iconName = "MixerIcon";
            else if (step == "Blender") iconName = "BlenderIcon";
        }
        else if (recipe.type == CustomRecipeSO.RecipeType.Cooked
            || recipe.type == CustomRecipeSO.RecipeType.Null && recipe.cookingStepSO != null)
        {
            if (recipe.cookingStepIcon != null || recipe.cookingStepIconSO != null) return false;
            var step = recipe.cookingStepSO != null ? recipe.cookingStepSO.prefabName : "";
            switch (step)
            {
                case "DeepFatFryer": iconName = "DeepFatFryerIcon"; break;
                case "FryingPan": iconName = "FryingPanIcon"; break;
                case "Pot": iconName = "PotIcon"; break;
                case "OvenTray":
                case "OvenCakeTin": iconName = "OvenIcon"; break;
                case "GriddlePan": iconName = "SplitPanIcon"; break;
                case "Steamer": iconName = "SteamerIcon"; break;
                case "KebabSkewer": iconName = "GrillIcon"; break;
                case "ToastingFork": iconName = "CampfireIcon"; break;
            }
        }
        if (iconName == null) return false;
        var icon = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(
            "Assets/common01/food/CookingSteps/" + iconName + ".asset");
        if (icon == null)
            icon = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(
                "Assets/common02/food/CookingSteps/icons/" + iconName + ".asset");
        if (icon == null) return false;
        Undo.RecordObject(recipe, "Repair recipe step icon");
        if (mixed) recipe.mixingIconSO = icon;
        else recipe.cookingStepIconSO = icon;
        EditorUtility.SetDirty(recipe);
        return true;
    }

    public static void SyncLevel(LevelInfoSO info)
    {
        if (info == null) return;
        var menus = LayoutEditorLevelModeStore.CollectAllRecipes(info);
        // Optional is shared by 1P-4P. Remove a duplicate only when every player
        // configuration registers the recipe as a menu node.
        var selected = new HashSet<ScriptableObject>(menus);
        var players = new[] { info.config_1p, info.config_2p, info.config_3p, info.config_4p };
        foreach (var player in players)
        {
            var playerMenu = new HashSet<ScriptableObject>();
            if (info.levelType == LevelInfoSO.LevelType.Campaign)
            {
                var baseMenu = info.recipes ?? new ScriptableObject[0];
                var count = info.debugRecipeCount == 0 ? baseMenu.Length
                    : Math.Max(0, Math.Min(info.debugRecipeCount, baseMenu.Length));
                for (int i = 0; i < count; i++) playerMenu.Add(baseMenu[i]);
                if (player != null)
                    foreach (var recipe in player.scriptedRecipes ?? new ScriptableObject[0]) playerMenu.Add(recipe);
            }
            else if (info.levelType == LevelInfoSO.LevelType.Dynamic)
            {
                if (info.recipeListSOs != null)
                    foreach (var list in info.recipeListSOs)
                        if (list != null)
                            foreach (var recipe in list.recipes ?? new ScriptableObject[0]) playerMenu.Add(recipe);
            }
            else if (info.levelType == LevelInfoSO.LevelType.Horde && player != null
                && player.hordeLevelConfig != null && player.hordeLevelConfig.hordeWaveDataSOs != null)
            {
                foreach (var wave in player.hordeLevelConfig.hordeWaveDataSOs)
                    if (wave != null && wave.recipeListSO != null)
                        foreach (var recipe in wave.recipeListSO.recipes ?? new ScriptableObject[0]) playerMenu.Add(recipe);
            }
            selected.IntersectWith(playerMenu);
        }
        var optional = info.optionalRecipeMatchListItems;
        if (optional != null)
        {
            var kept = new List<ScriptableObject>();
            foreach (var item in optional)
            {
                // The host registers Optional nodes before menu nodes. Optional copies have
                // no order GUI; the first same-UID node wins network deserialization.
                if (item is CustomRecipeSO && !(item is ICustomRecipeOptional) && selected.Contains(item))
                    continue;
                kept.Add(item);
            }
            if (kept.Count != optional.Length)
            {
                Undo.RecordObject(info, "Repair duplicate recipe GUI registration");
                info.optionalRecipeMatchListItems = kept.ToArray();
                EditorUtility.SetDirty(info);
            }
        }

        var path = AssetDatabase.GetAssetPath(info).Replace('\\', '/').Split('/');
        if (path.Length < 4 || path[0] != "Assets" || path[1] != "LevelSets") return;
        var ownedRoot = "Assets/LevelSets/" + path[2] + "/custom_recipes/";
        var pending = new Stack<ScriptableObject>(menus);
        foreach (var item in info.optionalRecipeMatchListItems ?? new ScriptableObject[0]) pending.Push(item);
        var visited = new HashSet<ScriptableObject>();
        while (pending.Count > 0)
        {
            var item = pending.Pop();
            if (item == null || !visited.Add(item)) continue;
            var recipe = item as CustomRecipeSO;
            if (recipe == null) continue;
            if (AssetDatabase.GetAssetPath(recipe).StartsWith(ownedRoot, StringComparison.Ordinal))
                FillMissingIcons(recipe);
            foreach (var child in recipe.compositionSOs ?? new ScriptableObject[0]) pending.Push(child);
            foreach (var child in recipe.optionalSOs ?? new ScriptableObject[0]) pending.Push(child);
        }
    }
}
