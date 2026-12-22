using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CustomStub
{
    // OptionalBurger allows fillings without a bun. The game's last-match cache
    // can therefore plate a finished lettuce salad as a stack of burger slices
    // even when the exact recipe was registered before the optional.
    internal static class UnifiedSaladPlating
    {
        static readonly Type Node = GameApi.OrderDefinitionNodeType;
        static readonly Type Assembled = GameApi.Find("AssembledDefinitionNode");
        static readonly FieldInfo Prefab = GameApi.Field(Node, "m_platingPrefab");
        static readonly FieldInfo Step = GameApi.Field(Node, "m_platingStep");
        static readonly FieldInfo Parts = GameApi.Field(GameApi.Find("CompositeAssembledNode"), "m_composition");
        static MethodInfo matches;
        static bool installed;
        static ObjectOrder[] salads;

        struct ObjectOrder
        {
            internal ScriptableObject order;
            internal GameObject prefab;
        }

        internal static void ResetForLevel()
        {
            salads = null;
            if (installed || Node == null || Assembled == null || Prefab == null || Step == null || Parts == null) return;
            var utils = GameApi.Find("GameUtils");
            if (utils == null) return;
            var plate = utils.GetMethod("GetOrderPlatingPrefab", new[] { Assembled, Step.FieldType });
            matches = Assembled.GetMethod("Matching", new[] { Assembled, Node });
            if (plate == null || matches == null) return;
            new Harmony("oc2.unified.saladplate").Patch(plate, null, new HarmonyMethod(
                typeof(UnifiedSaladPlating).GetMethod("PreferExactSalad", BindingFlags.Static | BindingFlags.NonPublic)));
            installed = true;
        }

        static void PreferExactSalad(object __0, object __1, ref GameObject __result)
        {
            if (__result == null || !Parts.DeclaringType.IsInstanceOfType(__0) ||
                !__result.name.StartsWith("CompositeBurger", StringComparison.Ordinal)) return;
            try
            {
                var parts = Parts.GetValue(__0) as Array;
                if (parts == null || parts.Length < 2 || parts.Length > 3) return;
                if (salads == null)
                {
                    var orders = GameApi.GetAllOrderNodes();
                    if (orders == null || orders.Length == 0) return;
                    var list = new System.Collections.Generic.List<ObjectOrder>();
                    foreach (var item in orders)
                    {
                        var node = item as ScriptableObject;
                        if (node == null || (node.name != "Web_LSalad_Tomato" && node.name != "Web_LSalad_Cucumber" &&
                            node.name != "Web_LSalad_TomatoCucumber")) continue;
                        list.Add(new ObjectOrder { order = node, prefab = Prefab.GetValue(node) as GameObject });
                    }
                    salads = list.ToArray();
                }
                foreach (var candidate in salads)
                {
                    if (candidate.order == null || candidate.prefab == null || Step.GetValue(candidate.order) != __1) continue;
                    if (!(bool)matches.Invoke(null, new object[] { __0, candidate.order })) continue;
                    __result = candidate.prefab;
                    return;
                }
            }
            catch (Exception e)
            {
                salads = new ObjectOrder[0];
                StubLog.LogWarn("[CustomStub] 保留原装盘模型: " + e.Message);
            }
        }
    }
}
