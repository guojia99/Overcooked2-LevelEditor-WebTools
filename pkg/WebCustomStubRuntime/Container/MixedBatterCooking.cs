using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LevelEditorStub;
using UnityEngine;

namespace CustomStub
{
    // A stove's native CanCook demands a complete recipe when its only content
    // is mixed batter. A selected recipe can require more ingredients in the pan.
    internal static class MixedBatterCooking
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool s_sceneActive;
        private static bool s_installed;
        private static bool s_warned;
        private static FieldInfo s_stationPot;
        private static FieldInfo s_stationFlammable;
        private static MethodInfo s_onFire;
        private static Type s_cookedOrder;
        private static Type s_mixedAssembled;
        private static FieldInfo s_orderStep;
        private static FieldInfo s_orderContents;
        private static FieldInfo s_orderProgress;
        private static FieldInfo s_mixedProgress;
        private static readonly HashSet<int> s_customCookedUids = new HashSet<int>();

        internal static void SetSceneActive(bool active)
        {
            s_sceneActive = false;
            s_customCookedUids.Clear();
            if (!active)
                return;
            var manager = UnityEngine.Object.FindObjectOfType<PseudoPrefabManagerStub>();
            var info = manager != null ? manager.levelInfo : null;
            if (info == null)
                return;
            var visited = new HashSet<ScriptableObject>();
            CollectCustomCookedRecipes(info.recipes, visited);
            CollectCustomCookedRecipes(info.optionalRecipeMatchListItems, visited);
            foreach (var list in info.recipeListSOs ?? new RecipeListSO[0])
                if (list != null)
                    CollectCustomCookedRecipes(list.recipes, visited);
            foreach (var config in new[] { info.config_1p, info.config_2p, info.config_3p, info.config_4p })
            {
                if (config == null)
                    continue;
                CollectCustomCookedRecipes(config.scriptedRecipes, visited);
                if (config.hordeLevelConfig == null)
                    continue;
                foreach (var wave in config.hordeLevelConfig.hordeWaveDataSOs ?? new HordeWaveDataSO[0])
                    if (wave != null && wave.recipeListSO != null)
                        CollectCustomCookedRecipes(wave.recipeListSO.recipes, visited);
            }
            s_sceneActive = s_customCookedUids.Count > 0;
            if (s_sceneActive)
                EnsureInstalled();
        }

        private static void CollectCustomCookedRecipes(ScriptableObject[] recipes, HashSet<ScriptableObject> visited)
        {
            foreach (var source in recipes ?? new ScriptableObject[0])
            {
                var recipe = source as CustomRecipeSO;
                if (recipe == null || !visited.Add(recipe))
                    continue;
                if (recipe.type == CustomRecipeSO.RecipeType.Cooked)
                    s_customCookedUids.Add(recipe.uID);
                CollectCustomCookedRecipes(recipe.compositionSOs, visited);
                CollectCustomCookedRecipes(recipe.optionalSOs, visited);
            }
        }

        private static void EnsureInstalled()
        {
            if (s_installed)
                return;
            try
            {
                var station = GameApi.Find("ServerCookingStation");
                var flammable = GameApi.Find("ServerFlammable");
                s_cookedOrder = GameApi.Find("CookedCompositeOrderNode");
                s_mixedAssembled = GameApi.Find("MixedCompositeAssembledNode");
                if (station == null || flammable == null || s_cookedOrder == null || s_mixedAssembled == null)
                    return;
                s_stationPot = station.GetField("m_itemPot", Instance);
                s_stationFlammable = station.GetField("m_flammable", Instance);
                s_onFire = flammable.GetMethod("OnFire", Instance);
                s_orderStep = s_cookedOrder.GetField("m_cookingStep", Instance);
                s_orderContents = s_cookedOrder.GetField("m_composition", Instance);
                s_orderProgress = s_cookedOrder.GetField("m_progress", Instance);
                s_mixedProgress = s_mixedAssembled.GetField("m_progress", Instance);
                var canCook = station.GetMethod("CanCook", Instance);
                if (canCook == null || s_stationPot == null || s_stationFlammable == null || s_onFire == null
                    || s_orderStep == null || s_orderContents == null || s_orderProgress == null
                    || s_mixedProgress == null || GameApi.NodeConvertMethod == null || GameApi.NodeUidField == null
                    || GameApi.CookedCompositeStepField == null || GameApi.CompositeCompositionField == null)
                    return;
                new Harmony("oc2.customstub.mixed-batter-cooking").Patch(canCook, null,
                    new HarmonyMethod(typeof(MixedBatterCooking).GetMethod("AfterCanCook",
                        BindingFlags.Static | BindingFlags.NonPublic)));
                s_installed = true;
            }
            catch (Exception ex)
            {
                Warn(ex);
            }
        }

        private static void AfterCanCook(object __instance, object _contents, ref bool __result)
        {
            if (!s_sceneActive || __result || _contents == null)
                return;
            try
            {
                var batter = _contents;
                object step = null;
                if (GameApi.CookedCompositeAssembledNodeType.IsInstanceOfType(_contents))
                {
                    var contents = GameApi.CompositeCompositionField.GetValue(_contents) as Array;
                    if (contents == null || contents.Length != 1)
                        return;
                    batter = contents.GetValue(0);
                    step = GameApi.CookedCompositeStepField.GetValue(_contents);
                }
                if (batter == null || !s_mixedAssembled.IsInstanceOfType(batter)
                    || Convert.ToInt32(s_mixedProgress.GetValue(batter)) != 1)
                    return;
                var pot = s_stationPot.GetValue(__instance);
                var fire = s_stationFlammable.GetValue(__instance);
                if (pot == null || fire != null && (bool)s_onFire.Invoke(fire, null))
                    return;
                if (step == null)
                {
                    var accessStep = pot.GetType().GetProperty("AccessCookingType", Instance);
                    step = accessStep != null ? accessStep.GetValue(pot, null) : null;
                }
                if (step == null)
                    return;
                var stepUid = step.GetType().GetField("m_uID", Instance);
                if (stepUid == null)
                    return;
                var nodes = GameApi.GetAllOrderNodes();
                foreach (var node in nodes ?? new object[0])
                {
                    if (node == null || !s_cookedOrder.IsInstanceOfType(node)
                        || !s_customCookedUids.Contains((int)GameApi.NodeUidField.GetValue(node))
                        || Convert.ToInt32(s_orderProgress.GetValue(node)) != 1)
                        continue;
                    var expectedStep = s_orderStep.GetValue(node);
                    if (expectedStep == null || !stepUid.GetValue(step).Equals(stepUid.GetValue(expectedStep)))
                        continue;
                    var ingredients = s_orderContents.GetValue(node) as Array;
                    foreach (var ingredient in ingredients ?? new object[0])
                    {
                        if (ingredient == null)
                            continue;
                        var expected = GameApi.NodeConvertMethod.Invoke(ingredient, null);
                        if (expected != null && s_mixedAssembled.IsInstanceOfType(expected) && expected.Equals(batter))
                        {
                            __result = true;
                            return;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Warn(ex);
            }
        }

        private static void Warn(Exception ex)
        {
            if (s_warned)
                return;
            s_warned = true;
            StubLog.LogWarn("[MixedBatterCooking] 分步面糊烹饪检查失败: " + ex.Message);
        }
    }
}
