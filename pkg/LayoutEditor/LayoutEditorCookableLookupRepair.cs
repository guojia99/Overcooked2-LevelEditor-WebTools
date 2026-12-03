using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LevelEditor;
using UnityEditor;
using UnityEngine;

// The host caches every row at Start and sets its cached flag before the loop.
// Repair the Play instance first so a missing node cannot leave a partial cache.
[InitializeOnLoad]
internal static class LayoutEditorCookableLookupRepair
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo LookupArray =
        typeof(OrderToPrefabLookup).GetField("m_lookupArray", InstanceFields);
    private const string CakeLookupPath = "assets/data/orderdefinitions/cakeprefablookup.asset";
    private const string CakeNodeFolder = "assets/data/orderdefinitions/mixedingredients/";
    // The row order and recipe IDs are those serialized in bundle18's CakePrefabLookup.
    private static readonly string[] CakeNodes =
    {
        "mixedflouregghoneycomb", "mixedflouregghoneycombchocolate", "mixedflouregghoneycombcarrot"
    };
    private static readonly int[] CakeNodeIds = { 16424, 16631, 16630 };

    static LayoutEditorCookableLookupRepair()
    {
        var start = typeof(CookableContainer).GetMethod("Start", InstanceFields);
        if (start == null || LookupArray == null)
            return;
        try
        {
            new Harmony("oc2.layouteditor.cookablelookup").Patch(start,
                prefix: new HarmonyMethod(typeof(LayoutEditorCookableLookupRepair)
                    .GetMethod("BeforeStart", BindingFlags.Static | BindingFlags.NonPublic)));
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[CookableLookup] 无法安装 Unity Play 许可表修复: " + ex);
        }
    }

    private static void BeforeStart(CookableContainer __instance)
    {
        if (!Application.isPlaying || __instance == null)
            return;
        var source = __instance.m_approvedContentsList;
        if (source == null)
            return;

        var rows = (OrderToPrefabLookup.ContentPrefabLookup[])LookupArray.GetValue(source);
        List<OrderToPrefabLookup.ContentPrefabLookup> validRows = null;
        AssetBundle cakeBundle = null;
        int restored = 0;
        for (int i = 0; rows != null && i < rows.Length; i++)
        {
            var row = rows[i];
            if (row != null && row.m_content != null)
            {
                if (validRows != null)
                    validRows.Add(row);
                continue;
            }
            if (validRows == null)
            {
                cakeBundle = FindNativeCakeBundle(source, rows);
                validRows = new List<OrderToPrefabLookup.ContentPrefabLookup>(rows.Length);
                for (int j = 0; j < i; j++)
                    validRows.Add(rows[j]);
            }
            if (cakeBundle == null || row == null)
                continue;
            var content = cakeBundle.LoadAsset<OrderDefinitionNode>(CakeNodeFolder + CakeNodes[i] + ".asset");
            if (content == null || content.m_uID != CakeNodeIds[i])
                continue;
            validRows.Add(new OrderToPrefabLookup.ContentPrefabLookup
            {
                m_content = content,
                m_prefab = row.m_prefab,
                m_amountAllowed = row.m_amountAllowed,
                m_restrictedContent = row.m_restrictedContent
            });
            restored++;
        }
        if (validRows == null)
            return;

        var repaired = ScriptableObject.CreateInstance<OrderToPrefabLookup>();
        repaired.name = source.name + " (Play)";
        repaired.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        LookupArray.SetValue(repaired, validRows.ToArray());
        __instance.m_approvedContentsList = repaired;
        string context = "[CookableLookup] " + LayoutEditorHierarchy.GetHierarchyPath(__instance.transform)
            + " 的许可表 " + source.name;
        int unresolved = rows.Length - validRows.Count;
        if (unresolved > 0)
            Debug.LogWarning(context + " 恢复 " + restored + " 条引用，Unity Play 跳过剩余 "
                + unresolved + " 条缺失条目。", __instance);
        else
            Debug.Log(context + " 已从 bundle18 恢复全部 " + restored + " 条缺失引用。", __instance);
    }

    private static AssetBundle FindNativeCakeBundle(OrderToPrefabLookup source,
        OrderToPrefabLookup.ContentPrefabLookup[] rows)
    {
        if (source.name != "CakePrefabLookup" || rows.Length != CakeNodes.Length
            || PseudoPrefabManager.Instance == null)
            return null;
        AssetBundle bundle;
        try
        {
            bundle = PseudoPrefabManager.GetAssetBundle("bundle18");
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
        if (bundle == null || bundle.LoadAsset<OrderToPrefabLookup>(CakeLookupPath) != source)
            return null;
        for (int i = 0; i < rows.Length; i++)
            if (rows[i] != null && rows[i].m_content != null && rows[i].m_content.m_uID != CakeNodeIds[i])
                return null;
        return bundle;
    }
}
