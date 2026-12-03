#!/usr/bin/env python3
"""Exercise the Play repair against the original OrderToPrefabLookup cache."""
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr


ROOT = Path(__file__).resolve().parents[4]
SOURCES = (
    ROOT / "Assets/Editor/LayoutEditor/LayoutEditorCookableLookupRepair.cs",
    ROOT / "Assets/Scripts/Assembly-CSharp/OrderToPrefabLookup.cs",
)

HARNESS = r"""
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    [Flags] public enum HideFlags { DontSaveInEditor = 4, DontSaveInBuild = 16 }
    public class ScriptableObject : Object
    {
        public HideFlags hideFlags;
        public static T CreateInstance<T>() where T : ScriptableObject, new() { return new T(); }
    }
    public class GameObject : Object {}
    public class Transform : Object {}
    public class AssetBundle : Object
    {
        public readonly Dictionary<string, Object> assets = new Dictionary<string, Object>();
        public T LoadAsset<T>(string path) where T : Object
        {
            Object asset;
            return assets.TryGetValue(path, out asset) ? asset as T : null;
        }
    }
    public class SerializeField : Attribute {}
    public static class Application { public static bool isPlaying; }
    public static class Debug
    {
        public static int warnings;
        public static void LogWarning(string text, Object context = null) { warnings++; }
        public static void Log(string text, Object context) {}
    }
}
namespace UnityEditor { public class InitializeOnLoadAttribute : Attribute {} }
namespace LevelEditor
{
    public class PseudoPrefabManager
    {
        public static PseudoPrefabManager Instance;
        public readonly Dictionary<string, AssetBundle> bundles = new Dictionary<string, AssetBundle>();
        public static AssetBundle GetAssetBundle(string key) { return Instance.bundles[key]; }
    }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) { this.method = method; } public MethodInfo method; }
    public class Harmony
    {
        public static MethodInfo Prefix;
        public Harmony(string id) {}
        public void Patch(MethodInfo original, HarmonyMethod prefix) { Prefix = prefix.method; }
    }
}
public class CookableContainer : UnityEngine.Object
{
    public OrderToPrefabLookup m_approvedContentsList;
    public Transform transform;
    private void Start() { m_approvedContentsList.CacheAssembledOrderNodes(); }
}
public static class LayoutEditorHierarchy
{
    public static string GetHierarchyPath(Transform transform) { return "Design/Utensils/Bowl"; }
}
public class OrderDefinitionNode : ScriptableObject
{
    public int m_uID;
    public AssembledDefinitionNode Simpilfy() { return new AssembledDefinitionNode { id = name }; }
}
public class AssembledDefinitionNode
{
    public string id;
    public AssembledDefinitionNode Simpilfy() { return this; }
    public static bool MatchingAlreadySimple(AssembledDefinitionNode a, AssembledDefinitionNode b)
    { return a.id == b.id; }
}
public class OrderContentRestriction
{
    public OrderDefinitionNode m_content;
    public int m_amountAllowed;
    public OrderDefinitionNode[] m_restrictedContent;
}
public class Program
{
    static readonly FieldInfo Rows = typeof(OrderToPrefabLookup).GetField("m_lookupArray",
        BindingFlags.Instance | BindingFlags.NonPublic);
    static int checks;
    static void Check(bool value, string label) { checks++; if (!value) throw new Exception(label); }
    static OrderToPrefabLookup Lookup(params OrderToPrefabLookup.ContentPrefabLookup[] rows)
    {
        var lookup = new OrderToPrefabLookup { name = "SharedLookup" };
        Rows.SetValue(lookup, rows);
        return lookup;
    }
    static void Repair(CookableContainer bowl)
    {
        HarmonyLib.Harmony.Prefix.Invoke(null, new object[] { bowl });
    }
    static void NativeCake()
    {
        var manager = new LevelEditor.PseudoPrefabManager();
        LevelEditor.PseudoPrefabManager.Instance = manager;
        var bundle = new AssetBundle();
        manager.bundles.Add("bundle18", bundle);
        var names = new[] { "mixedflouregghoneycomb", "mixedflouregghoneycombchocolate", "mixedflouregghoneycombcarrot" };
        var ids = new[] { 16424, 16631, 16630 };
        string tablePath = "assets/data/orderdefinitions/cakeprefablookup.asset";
        var model = new GameObject { name = "native cake model" };
        var rows = new OrderToPrefabLookup.ContentPrefabLookup[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            rows[i] = new OrderToPrefabLookup.ContentPrefabLookup { m_prefab = model, m_amountAllowed = i + 1 };
            bundle.assets.Add("assets/data/orderdefinitions/mixedingredients/" + names[i] + ".asset",
                new OrderDefinitionNode { name = names[i], m_uID = ids[i] });
        }
        var native = Lookup(rows);
        native.name = "CakePrefabLookup";
        bundle.assets.Add(tablePath, native);
        var bowl = new CookableContainer { m_approvedContentsList = native };
        Repair(bowl);
        var repaired = bowl.m_approvedContentsList;
        repaired.CacheAssembledOrderNodes();
        var restrictions = repaired.GetContentRestrictions();
        Check(restrictions.Count == names.Length, "restore all three verified native cake rows");
        for (int i = 0; i < names.Length; i++)
        {
            Check(rows[i].m_content == null && restrictions[i].m_content.m_uID == ids[i]
                && restrictions[i].m_amountAllowed == i + 1
                && repaired.GetPrefabForNode(new AssembledDefinitionNode { id = names[i] }) == model,
                "reconnect native recipe " + names[i] + " without editing source row");
        }
        var sameName = Lookup(rows);
        sameName.name = native.name;
        bowl.m_approvedContentsList = sameName;
        Repair(bowl);
        Check(bowl.m_approvedContentsList.GetContentRestrictions().Count == 0,
            "name alone never grants native recipe identities");
        bundle.assets.Remove("assets/data/orderdefinitions/mixedingredients/" + names[1] + ".asset");
        bowl.m_approvedContentsList = native;
        Repair(bowl);
        Check(bowl.m_approvedContentsList.GetContentRestrictions().Count == 2, "retain the two resolved rows when one asset is unavailable");
    }
    public static void Main()
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorCookableLookupRepair).TypeHandle);
        Check(HarmonyLib.Harmony.Prefix != null, "prefix installed on CookableContainer.Start");
        var first = new OrderToPrefabLookup.ContentPrefabLookup
        {
            m_content = new OrderDefinitionNode { name = "flour" }, m_prefab = new GameObject(),
            m_amountAllowed = 2, m_restrictedContent = new[] { new OrderDefinitionNode { name = "egg" } }
        };
        var last = new OrderToPrefabLookup.ContentPrefabLookup
        {
            m_content = new OrderDefinitionNode { name = "carrot" }, m_prefab = new GameObject()
        };
        var missing = new OrderToPrefabLookup.ContentPrefabLookup();
        var destroyed = new OrderToPrefabLookup.ContentPrefabLookup
        {
            m_content = new OrderDefinitionNode { destroyed = true }
        };
        var source = Lookup(first, missing, null, destroyed, last);
        var bowl = new CookableContainer { m_approvedContentsList = source };
        Application.isPlaying = false;
        Repair(bowl);
        Check(bowl.m_approvedContentsList == source && Debug.warnings == 0, "edit mode leaves lookups unchanged");
        bool failed = false;
        try { source.CacheAssembledOrderNodes(); } catch (NullReferenceException) { failed = true; }
        Check(failed && last.m_simplifiedAssembledContent == null, "host baseline leaves incomplete cache");

        Application.isPlaying = true;
        Repair(bowl);
        var repaired = bowl.m_approvedContentsList;
        Check(repaired != source && Debug.warnings == 1, "Play creates a separate repaired lookup");
        Check(((Array)Rows.GetValue(source)).Length == 5 && ((Array)Rows.GetValue(repaired)).Length == 2,
            "only null or destroyed content rows are removed from the copy");
        repaired.CacheAssembledOrderNodes();
        Check(repaired.GetPrefabForNode(new AssembledDefinitionNode { id = "flour" }) == first.m_prefab,
            "native cache resolves first valid model");
        Check(repaired.GetPrefabForNode(new AssembledDefinitionNode { id = "carrot" }) == last.m_prefab,
            "native cache resolves valid model after broken rows");
        var restrictions = repaired.GetContentRestrictions();
        Check(restrictions[0].m_amountAllowed == 2 && restrictions[0].m_restrictedContent[0].name == "egg",
            "amount and restrictions retained");
        Repair(bowl);
        Check(bowl.m_approvedContentsList == repaired && Debug.warnings == 1, "repair is idempotent");
        Repair(new CookableContainer());
        var completelyBroken = new CookableContainer { m_approvedContentsList = Lookup(null, missing) };
        Repair(completelyBroken);
        completelyBroken.m_approvedContentsList.CacheAssembledOrderNodes();
        Check(completelyBroken.m_approvedContentsList.GetContentRestrictions().Count == 0,
            "lookup with no resolvable content permits none");
        NativeCake();
        Console.WriteLine("PASS cookable lookup repair: " + checks + " assertions");
    }
}
"""


with tempfile.TemporaryDirectory(prefix="oc2-cookable-lookup-") as temp:
    project = Path(temp)
    (project / "Program.cs").write_text(HARNESS, encoding="utf-8")
    (project / "NuGet.Config").write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf-8")
    (project / "Checks.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion>'
        '<NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>'
        + "".join("<Compile Include=" + quoteattr(str(source)) + " />" for source in SOURCES)
        + "</ItemGroup></Project>", encoding="utf-8")
    subprocess.run(["dotnet", "run", "--project", str(project / "Checks.csproj")], check=True)
