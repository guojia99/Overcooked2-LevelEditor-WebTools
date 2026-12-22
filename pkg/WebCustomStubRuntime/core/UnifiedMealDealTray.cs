using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CustomStub
{
    // Both tray adapters filter existing contents through the slot tables before
    // Tray.GetIngredientContents checks a new item. Extend the same tables for both.
    internal static class UnifiedMealDealTray
    {
        static readonly FieldInfo Slots = GameApi.Field(GameApi.Find("Tray"), "m_slots");
        static readonly Type Composite = GameApi.Find("CompositeOrderNode");
        static readonly FieldInfo Parts = GameApi.Field(Composite, "m_composition");
        static bool installed;

        internal static void Install()
        {
            if (installed || Slots == null || Parts == null || GameApi.LookupArrayField == null ||
                GameApi.LookupContentField == null || GameApi.NodeUidField == null) return;
            var harmony = new Harmony("oc2.unified.mealdeal");
            foreach (string name in new[] { "ServerTray", "ClientTray" })
            {
                Type type = GameApi.Find(name);
                if (type == null) continue;
                var start = type.GetMethod("StartSynchronising", new[] { typeof(Component) });
                if (start == null || start.DeclaringType != type) continue;
                harmony.Patch(start, new HarmonyMethod(typeof(UnifiedMealDealTray).GetMethod(
                    "BeforeStart", BindingFlags.NonPublic | BindingFlags.Static)));
            }
            installed = true;
        }

        static void BeforeStart(Component __0)
        {
            try
            {
                if (__0 == null || !Slots.DeclaringType.IsInstanceOfType(__0)) return;
                var slots = Slots.GetValue(__0) as ScriptableObject[];
                // Only the untouched DLC08 slot set. Custom trays and a second
                // synchronisation of the same instance retain their own lookups.
                if (slots == null || slots.Length != 3 || slots[0] == null || slots[1] == null || slots[2] == null ||
                    slots[0].name != "TrayBurgerSlot" || slots[1].name != "TraySideSlot" ||
                    slots[2].name != "TraySideDrinkSlot" || __0.GetComponent("SetupCustomTrayStub") != null) return;
                var orders = GameApi.GetAllOrderNodes();
                if (orders == null) return;
                Extend(__0, slots, orders);
            }
            catch (Exception e)
            {
                StubLog.LogWarn("[CustomStub] 套餐托盘保留原版格位: " + e.Message);
            }
        }

        static void Extend(Component tray, ScriptableObject[] slots, object[] orders)
        {
            var mains = new List<ScriptableObject>();
            var sides = new List<ScriptableObject>();
            var seen = new HashSet<int>();
            var owned = new List<ScriptableObject>();
            foreach (var value in orders)
            {
                var dish = value as ScriptableObject;
                if (dish == null || !dish.name.StartsWith("Web_Unified_DLC08_MD_", StringComparison.Ordinal) ||
                    !Composite.IsInstanceOfType(dish)) continue;
                var parts = Parts.GetValue(dish) as ScriptableObject[];
                if (parts == null || parts.Length < 3 || (int)GameApi.NodeUidField.GetValue(parts[0]) != 16088) continue;
                // Each deal starts with its actual bun + cooked meat. Drinks already
                // match the native third slot. No generic burger/salad wildcards.
                int meat = (int)GameApi.NodeUidField.GetValue(parts[1]);
                if (meat != 58407368 && meat != 58406499) continue;
                if (seen.Add(meat))
                {
                    mains.Add(parts[1]);
                    var burger = ScriptableObject.CreateInstance(Composite);
                    var layers = Array.CreateInstance(GameApi.OrderDefinitionNodeType, 2);
                    Array.Copy(parts, layers, 2);
                    Parts.SetValue(burger, layers);
                    mains.Add(burger);
                    owned.Add(burger);
                }
                for (int i = 2; i < parts.Length; i++)
                {
                    int id = (int)GameApi.NodeUidField.GetValue(parts[i]);
                    if ((id == 58395930 || id == 58447925 || id == 58431657) && seen.Add(id))
                        sides.Add(parts[i]);
                }
            }
            if (mains.Count == 0) return;
            var extended = (ScriptableObject[])slots.Clone();
            for (int i = 0; i < slots.Length; i++)
            {
                var extra = i == 0 ? mains : sides;
                if (extra.Count == 0) continue;
                var lookup = Object.Instantiate(slots[i]);
                owned.Add(lookup);
                var original = (Array)GameApi.LookupArrayField.GetValue(lookup);
                var entries = Array.CreateInstance(GameApi.ContentPrefabLookupType, original.Length + extra.Count);
                original.CopyTo(entries, 0);
                for (int j = 0; j < extra.Count; j++)
                {
                    var entry = Activator.CreateInstance(GameApi.ContentPrefabLookupType);
                    GameApi.LookupContentField.SetValue(entry, extra[j]);
                    entries.SetValue(entry, original.Length + j);
                }
                GameApi.LookupArrayField.SetValue(lookup, entries);
                extended[i] = lookup;
            }
            tray.gameObject.AddComponent<SlotOwner>().owned = owned;
            Slots.SetValue(tray, extended);
        }

        class SlotOwner : MonoBehaviour
        {
            internal List<ScriptableObject> owned;
            void OnDestroy()
            {
                if (owned != null) foreach (var item in owned) if (item != null) Destroy(item);
            }
        }
    }
}
