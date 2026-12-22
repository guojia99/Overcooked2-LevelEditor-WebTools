using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LevelEditorStub;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CustomStub
{
    // OptionalBurger replaces both the chopped bun and the optional plate's native
    // HotdogCosmeticDecisions with a Burrito (90 degree rotation, separate layers).
    // Restore the native renderer before it subscribes to composition changes.
    internal static class UnifiedHotdogVisuals
    {
        const string AssemblyName = "Web_UnifiedHotdogAssembly";
        const string Cosmetics = "assets/downloadablecontent/dlc08/dlc_assets/data/orderdefinitions/hotdogcosmeticprefabs.asset";
        static bool active, installed, warned;
        static FieldInfo layers, bun, definition, hotdogBun, hotdogDefinition, hotdogLookup, composition;
        static Type hotdog;
        static ScriptableObject sceneLookup;
        static readonly List<ScriptableObject> owned = new List<ScriptableObject>();

        internal static void SetSceneActive(bool enabled, LevelInfoSO playInfo)
        {
            active = false;
            foreach (var so in owned) if (so != null) Object.Destroy(so);
            owned.Clear();
            sceneLookup = null;
            warned = false;
            if (playInfo != null && playInfo.optionalRecipeMatchListItems != null)
                foreach (var so in playInfo.optionalRecipeMatchListItems)
                {
                    var recipe = so as CustomRecipeSO;
                    if (recipe != null && recipe.recipeName == AssemblyName) enabled = true;
                }
            if (!enabled) return;
            try
            {
                if (!installed)
                {
                    var burrito = GameApi.Find("BurritoCosmeticDecisions");
                    hotdog = GameApi.Find("HotdogCosmeticDecisions");
                    layers = GameApi.Field(GameApi.Find("OverlapModelsMealDecisions"), "m_prefabLookup");
                    bun = GameApi.Field(burrito, "m_emptyTortilla");
                    definition = GameApi.Field(burrito, "m_tortillaOrderDefinition");
                    hotdogBun = GameApi.Field(hotdog, "m_emptyBun");
                    hotdogDefinition = GameApi.Field(hotdog, "m_emptyHotdogDefinition");
                    hotdogLookup = GameApi.Field(hotdog, "m_prefabLookup");
                    composition = GameApi.Field(GameApi.Find("CompositeOrderNode"), "m_composition");
                    if (layers == null || bun == null || definition == null || hotdogBun == null ||
                        hotdogDefinition == null || hotdogLookup == null || composition == null)
                        throw new MissingFieldException("hotdog cosmetics");
                    var start = burrito.GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (start == null) throw new MissingMethodException(burrito.Name, "Start");
                    new Harmony("oc2.unified.hotdog").Patch(start, new HarmonyMethod(
                        typeof(UnifiedHotdogVisuals).GetMethod("BeforeStart", BindingFlags.Static | BindingFlags.NonPublic)));
                    installed = true;
                }
                active = true;
            }
            catch (Exception ex) { Warn(ex); }
        }

        static void Warn(Exception ex)
        {
            if (warned) return;
            warned = true;
            StubLog.LogWarn("[UnifiedHotdog] Using original optional renderer: " + ex);
        }

        static bool BeforeStart(Component __instance)
        {
            if (!active) return true;
            Component native = null;
            try
            {
                var restrictions = layers.GetValue(__instance) as ScriptableObject;
                if (restrictions == null || restrictions.name != "Lookup_" + AssemblyName) return true;
                var empty = bun.GetValue(__instance) as GameObject;
                var node = definition.GetValue(__instance) as ScriptableObject;
                if (empty == null || node == null || Uid(node) != 262914) return true;
                if (sceneLookup == null)
                {
                    if (warned) return true;
                    sceneLookup = BuildLookup(restrictions);
                }
                native = __instance.gameObject.AddComponent(hotdog);
                hotdogBun.SetValue(native, empty);
                hotdogDefinition.SetValue(native, node);
                hotdogLookup.SetValue(native, sceneLookup);
                Object.Destroy(__instance);
                return false;
            }
            catch (Exception ex)
            {
                if (native != null) Object.Destroy(native);
                Warn(ex);
                return true;
            }
        }

        static int Uid(object node) { return (int)GameApi.NodeUidField.GetValue(node); }

        // Only alias display keys. Never change a recipe, its UID, the container's
        // restrictions, or the cache on the shared DLC08 lookup.
        static int NativeUid(int uid)
        {
            switch (uid)
            {
                case 58376413: return 296572; // boiled frankfurter
                case 58417361: return 461172; // fried onions
                case 890084: return 158482;   // ketchup
                case 890076: return 17094;    // mustard
                default: return uid;
            }
        }

        static ScriptableObject BuildLookup(ScriptableObject restrictions)
        {
            var bundle = GameApi.GetAssetBundle("bundle354");
            var original = bundle == null ? null : bundle.LoadAsset(Cosmetics, GameApi.OrderToPrefabLookupType);
            if (original == null) throw new InvalidOperationException("DLC08 HotdogCosmeticPrefabs missing");
            var aliases = new Dictionary<int, object>();
            foreach (var item in (Array)GameApi.LookupArrayField.GetValue(restrictions))
            {
                var node = GameApi.LookupContentField.GetValue(item);
                int uid = Uid(node);
                if (NativeUid(uid) != uid) aliases[NativeUid(uid)] = node;
            }
            if (aliases.Count != 4) throw new InvalidOperationException("Incomplete unified hotdog ingredients");
            var entries = new List<object>();
            var seen = new HashSet<int>();
            foreach (var item in (Array)GameApi.LookupArrayField.GetValue(original))
            {
                var recipe = GameApi.LookupContentField.GetValue(item);
                var model = GameApi.LookupPrefabField.GetValue(item) as GameObject;
                if (model == null) throw new InvalidOperationException("Incomplete DLC08 hotdog models");
                if (!seen.Add(Uid(recipe))) continue;
                var parts = (Array)composition.GetValue(recipe);
                // The native and unified dispenser can be mixed on the same bun.
                // Generate only the substitutions present in this complete model.
                var variants = new List<Array> { parts };
                for (int i = 0; i < parts.Length; ++i)
                {
                    object replacement;
                    if (!aliases.TryGetValue(Uid(parts.GetValue(i)), out replacement)) continue;
                    int count = variants.Count;
                    for (int j = 0; j < count; ++j)
                    {
                        var copy = (Array)variants[j].Clone();
                        copy.SetValue(replacement, i);
                        variants.Add(copy);
                    }
                }
                foreach (var variant in variants)
                {
                    var key = recipe;
                    if (variant != parts)
                    {
                        var clone = ScriptableObject.CreateInstance(composition.DeclaringType);
                        owned.Add(clone);
                        composition.SetValue(clone, variant);
                        key = clone;
                    }
                    var entry = Activator.CreateInstance(GameApi.ContentPrefabLookupType);
                    GameApi.LookupContentField.SetValue(entry, key);
                    GameApi.LookupPrefabField.SetValue(entry, model);
                    entries.Add(entry);
                }
            }
            if (entries.Count == 0) throw new InvalidOperationException("DLC08 hotdog models missing");
            var lookup = ScriptableObject.CreateInstance(GameApi.OrderToPrefabLookupType);
            owned.Add(lookup);
            var array = Array.CreateInstance(GameApi.ContentPrefabLookupType, entries.Count);
            for (int i = 0; i < entries.Count; ++i) array.SetValue(entries[i], i);
            GameApi.LookupArrayField.SetValue(lookup, array);
            return lookup;
        }
    }
}
