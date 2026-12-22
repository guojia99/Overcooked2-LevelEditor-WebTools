#!/usr/bin/env python3
"""Exercise Loader registration and per-scene pasta/sushi preparation with managed doubles."""
import os
from pathlib import Path
import runpy
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
extract = runpy.run_path(str(ROOT / "layout-editor/scripts/check-loader-contracts.py"))["extract"]
LOADER = (ROOT / "Assets/WebCustomStubRuntime/Loader~/Loader.cs").read_text(encoding="utf-8-sig")
PASTA = (ROOT / "Assets/WebCustomStubRuntime/Pasta/PastaOriginalModels.cs").read_text()
SUSHI = (ROOT / "Assets/WebCustomStubRuntime/Sushi/SushiPrawnCombos.cs").read_text()
COMBO = (ROOT / "Assets/Scripts/Assembly-CSharp/ComboOrderToPrefabLookup.cs").read_text()

LOADER_HARNESS = r"""
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;
namespace UnityEngine
{
    public class AssetBundle
    {
        public string name;
        public bool Destroyed;
        public static bool operator ==(AssetBundle a, AssetBundle b)
        {
            bool leftNull = ReferenceEquals(a, null) || a.Destroyed;
            bool rightNull = ReferenceEquals(b, null) || b.Destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(a, b);
        }
        public static bool operator !=(AssetBundle a, AssetBundle b) { return !(a == b); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) { } }
    public class Harmony
    {
        public Harmony(string name) { }
        public void Patch(MethodInfo target, HarmonyMethod prefix)
        {
            if (target == null || prefix == null) throw new Exception("missing hook");
        }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        }
    }
}
namespace AssetBundles
{
    public class LoadedAssetBundle
    {
        public AssetBundle m_AssetBundle;
        public int m_ReferencedCount = 1;
        public LoadedAssetBundle(AssetBundle bundle) { m_AssetBundle = bundle; }
    }
    public class AssetBundleManager
    {
        private static Dictionary<string, LoadedAssetBundle> m_LoadedAssetBundles = new Dictionary<string, LoadedAssetBundle>();
        private static Dictionary<string, string> m_LoadingErrors = new Dictionary<string, string>();
        public static IDictionary Table { get { return m_LoadedAssetBundles; } }
        public static IDictionary Errors { get { return m_LoadingErrors; } }
        public static LoadedAssetBundle GetLoadedAssetBundle(string assetBundleName, out string error)
        {
            if (m_LoadingErrors.TryGetValue(assetBundleName, out error)) return null;
            LoadedAssetBundle entry;
            m_LoadedAssetBundles.TryGetValue(assetBundleName, out entry);
            return entry;
        }
        private static void LoadAssetBundleInternal() { }
        private static void UnloadAssetBundleInternal() { }
    }
}
class LevelRuntimeLoader
{
    static readonly Dictionary<string, ResidentDependency> ResidentDependencies = new Dictionary<string, ResidentDependency>();
    static FieldInfo _loadedBundleTable;
    static FieldInfo _bundleLoadingErrors;
    static FieldInfo _bundleEntryAsset;
    static FieldInfo _bundleEntryReferences;
    static ConstructorInfo _bundleEntryConstructor;
    static int checks;
    static void Check(bool success, string label)
    {
        checks++;
        if (!success) throw new Exception(label);
    }
    static void Main()
    {
        InstallDependencyRegistryPatches(typeof(AssetBundles.AssetBundleManager));
        var table = AssetBundles.AssetBundleManager.Table;
        var errors = AssetBundles.AssetBundleManager.Errors;
        var bundle = new AssetBundle { name = "commonw5" };
        errors["commonw5"] = "previous failed disk load";
        RegisterResidentDependency("commonW5", bundle);
        var entry = (AssetBundles.LoadedAssetBundle)table["commonw5"];
        Check(ReferenceEquals(entry, table["commonW5"]) && entry.m_ReferencedCount == 1, "aliases share one ownership entry");
        Check(!errors.Contains("commonw5"), "successful registration clears old load error");
        RegisterResidentDependency("commonW5", bundle);
        Check(entry.m_ReferencedCount == 1, "repeated registration is idempotent");
        Check(!ResidentDependencyUnloadPrefix("commonw5"), "resident ownership survives unload");
        entry.m_ReferencedCount++;
        Check(ResidentDependencyUnloadPrefix("commonW5"), "borrowed game references release normally");
        entry.m_ReferencedCount--;
        Check(!ResidentDependencyUnloadPrefix("commonW5"), "alias release retains ownership");
        table.Remove("commonW5");
        Check(!ResidentDependencyUnloadPrefix("commonW5") && ReferenceEquals(table["commonW5"], entry),
            "unload after an alias disappears protects the restored resident reference");
        entry.m_ReferencedCount++;
        table.Remove("commonW5");
        Check(ResidentDependencyUnloadPrefix("commonW5") && ReferenceEquals(table["commonW5"], entry),
            "unload after an alias disappears still releases borrowed references");
        entry.m_ReferencedCount--;
        table.Clear();
        errors["commonw5"] = "reload failed";
        RestoreResidentDependencyPrefix("commonw5");
        string error;
        Check(ReferenceEquals(AssetBundles.AssetBundleManager.GetLoadedAssetBundle("commonw5", out error), entry), "cleared table and stale reload errors recover");
        errors["commonw5"] = "new error while registered";
        RestoreResidentDependencyPrefix("commonw5");
        Check(AssetBundles.AssetBundleManager.GetLoadedAssetBundle("commonw5", out error) == null, "existing registration preserves subsequent errors");
        errors.Clear();
        var prior = new AssetBundle { name = "external" };
        var priorEntry = new AssetBundles.LoadedAssetBundle(prior);
        priorEntry.m_ReferencedCount = 3;
        table["external"] = priorEntry;
        RegisterResidentDependency("External", prior);
        Check(priorEntry.m_ReferencedCount == 4 && ReferenceEquals(table["External"], priorEntry), "adopting registered bundle reserves one reference");
        RegisterResidentDependency("External", prior);
        Check(priorEntry.m_ReferencedCount == 4, "adoption does not reserve twice");
        var twin = new AssetBundles.LoadedAssetBundle(prior);
        twin.m_ReferencedCount = 2;
        table["External"] = twin;
        RegisterResidentDependency("External", prior);
        Check(priorEntry.m_ReferencedCount == 6 && ReferenceEquals(table["External"], priorEntry), "separate alias wrappers preserve their reference counts");
        var conflicting = new AssetBundle { name = "conflict" };
        table["conflict"] = new AssetBundles.LoadedAssetBundle(conflicting);
        int before = ResidentDependencies.Count;
        try { RegisterResidentDependency("Conflict", new AssetBundle { name = "conflict" }); throw new Exception("conflict accepted"); }
        catch (InvalidOperationException) { }
        Check(!table.Contains("Conflict") && ResidentDependencies.Count == before, "alias conflict fails before mutation");
        Check(ResidentDependencyUnloadPrefix("unrelated"), "unrelated bundles retain native lifecycle");
        bundle.Destroyed = true;
        Check(ResidentDependencyUnloadPrefix("commonw5"), "destroyed ownership releases normally");
        table.Remove("commonw5");
        RestoreResidentDependencyPrefix("commonw5");
        Check(!table.Contains("commonw5"), "destroyed bundles are never restored");
        var replacement = new AssetBundle { name = "commonw5" };
        RegisterResidentDependency("commonW5", replacement);
        var replaced = (AssetBundles.LoadedAssetBundle)table["commonw5"];
        Check(replaced.m_AssetBundle == replacement && !ReferenceEquals(replaced, entry), "freshly loaded replacement receives new ownership");
        Console.WriteLine("Loader dependency registry checks passed " + checks);
    }
"""

PASTA_HARNESS = r"""
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public bool IsValid() { return handle != 0; }
        public static bool operator ==(Scene left, Scene right) { return left.handle == right.handle; }
        public static bool operator !=(Scene left, Scene right) { return left.handle != right.handle; }
        public override bool Equals(object value) { return value is Scene && this == (Scene)value; }
        public override int GetHashCode() { return handle; }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static int Clones;
        public static Object Instantiate(Object source) { Clones++; return new FakeLookup(); }
        public static void Destroy(Object source) { source.Destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool leftNull = ReferenceEquals(a, null) || a.Destroyed;
            bool rightNull = ReferenceEquals(b, null) || b.Destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public T[] GetComponents<T>() where T : Component { return (T[])(object)gameObject.Components; }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public Scene scene;
        public Component[] Components = new Component[0];
    }
    public class AssetBundle
    {
        public int Loads;
        public GameObject Model = new GameObject();
        public T LoadAsset<T>(string path) where T : Object { Loads++; return Model as T; }
    }
    public static class Resources
    {
        public static PastaOriginalModels[] Prefabs = new PastaOriginalModels[0];
        public static T[] FindObjectsOfTypeAll<T>() { return (T[])(object)Prefabs; }
    }
}
class FakeLookup : UnityEngine.Object
{
    private bool m_cachedAssembledOrderNodes;
    public int CacheCalls;
    public void CacheAssembledOrderNodes() { CacheCalls++; m_cachedAssembledOrderNodes = true; }
}
class FakeCosmetics : Component
{
    public UnityEngine.Object m_comboPrefabLookup;
}
static class GameApi
{
    public static AssetBundle Bundle = new AssetBundle();
    public static AssetBundle GetAssetBundle(string name) { return Bundle; }
}
static class StubLog { public static void LogWarn(string message) { throw new Exception(message); } }
public class PastaOriginalModels : MonoBehaviour
{
    const string BundleName = "bundle47";
    bool m_hasPairEntries;
    static readonly Dictionary<UnityEngine.Object, PreparedLookup> s_preparedLookups = new Dictionary<UnityEngine.Object, PreparedLookup>();
    static readonly Dictionary<string, GameObject> s_originalModels = new Dictionary<string, GameObject>();
    static readonly List<GameObject> s_pairTemplates = new List<GameObject>();
    static bool s_prepareWarned;
    static Scene s_preparedScene;
    static bool s_hasPreparedScene;
    static int replacements;
    static int toppings;
    static int checks;
    static void ReplaceCombo(UnityEngine.Object clone) { replacements++; }
    static bool AppendToppingsEntries(UnityEngine.Object clone) { toppings++; return true; }
    static void Check(bool success, string label)
    {
        checks++;
        if (!success) throw new Exception(label);
    }
    static PastaOriginalModels Plate(int scene, UnityEngine.Object source, out FakeCosmetics cosmetics)
    {
        var plate = new PastaOriginalModels();
        var root = new GameObject { scene = new Scene { handle = scene } };
        cosmetics = new FakeCosmetics { gameObject = root, m_comboPrefabLookup = source };
        plate.gameObject = root;
        root.Components = new Component[] { plate, cosmetics };
        return plate;
    }
    static void Main()
    {
        var source = new FakeLookup();
        FakeCosmetics firstCosmetics;
        var first = Plate(1, source, out firstCosmetics);
        first.Awake();
        var lookup = firstCosmetics.m_comboPrefabLookup;
        Check(!ReferenceEquals(source, lookup) && first.m_hasPairEntries, "plate binds prepared clone");
        Check(((FakeLookup)lookup).CacheCalls == 1, "assembled table is warmed before serving");
        Resources.Prefabs = new PastaOriginalModels[] { first };
        OnSceneChanged(new Scene { handle = 1 });
        PrepareForScene(new Scene { handle = 1 });
        Check(!lookup.Destroyed && ReferenceEquals(firstCosmetics.m_comboPrefabLookup, lookup), "sceneLoaded preserves table created by current scene Awake");
        FakeCosmetics secondCosmetics;
        Plate(1, source, out secondCosmetics).Awake();
        Check(ReferenceEquals(lookup, secondCosmetics.m_comboPrefabLookup) && replacements == 1 && toppings == 1, "repeated serving reuses shared table without model preparation");
        var model = LoadOriginal("pasta.prefab");
        Check(ReferenceEquals(model, LoadOriginal("pasta.prefab")) && GameApi.Bundle.Loads == 1, "runtime original model loads once");
        FakeCosmetics nextCosmetics;
        var next = Plate(2, source, out nextCosmetics);
        next.Awake();
        var nextLookup = nextCosmetics.m_comboPrefabLookup;
        Check(lookup.Destroyed && !nextLookup.Destroyed, "new scene Awake replaces old generation");
        Resources.Prefabs = new PastaOriginalModels[] { first, next };
        PrepareForScene(new Scene { handle = 2 });
        Check(!nextLookup.Destroyed && replacements == 2, "sceneLoaded skips old scene consumers");
        LoadOriginal("pasta.prefab");
        Check(GameApi.Bundle.Loads == 2, "scene transition invalidates model references");
        OnSceneChanged(new Scene { handle = 3 });
        Check(nextLookup.Destroyed && s_preparedLookups.Count == 0 && s_originalModels.Count == 0, "scene exit releases owned tables and caches");
        Console.WriteLine("Pasta preparation checks passed " + checks);
    }
"""


SUSHI_HARNESS = r"""
namespace HarmonyLib {
    public class HarmonyMethod { public MethodInfo Method; public HarmonyMethod(MethodInfo m) { Method=m; } }
    public class Harmony {
        public static MethodInfo Start, Cache;
        public Harmony(string id) {}
        public void Patch(MethodInfo target, HarmonyMethod prefix, HarmonyMethod postfix=null) {
            if (target.Name=="Start") Start=prefix.Method;
            if (target.Name=="CacheRecipeListData") Cache=postfix.Method;
        }
    }
}
namespace UnityEngine.SceneManagement { public class Scene {} }
namespace UnityEngine {
    public enum RuntimeInitializeLoadType { BeforeSceneLoad }
    public class RuntimeInitializeOnLoadMethod : Attribute { public RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType t) {} }
    public class SerializeField : Attribute {}
    public class Object {
        public string name; public bool destroyed;
        public static int clones, parts;
        public static Object Instantiate(Object source) { clones++; return (Object)source.MemberwiseClone(); }
        public static Object Instantiate(Object source, Transform parent, bool world) { parts++; return new GameObject(source.name); }
        public static void Destroy(Object target) { target.destroyed=true; }
    }
    public class ScriptableObject : Object {}
    public class MonoBehaviour : Object {}
    public struct Vector3 {
        public Vector3(float x,float y,float z) {}
        public static Vector3 operator *(Vector3 v,float factor) { return v; }
    }
    public class Transform { public Vector3 localScale, localPosition; public void SetParent(Transform t,bool world) {} }
    public class GameObject : Object {
        public Transform transform=new Transform(); public MonoBehaviour component;
        public static GameObject hidden;
        public GameObject(string n) { name=n; }
        public void SetActive(bool active) { if (!active) hidden=this; }
        public MonoBehaviour GetComponent(Type t) { return t.IsInstanceOfType(component) ? component : null; }
    }
    public class AssetBundle { public T LoadAsset<T>(string path) where T:class { return null; } }
    public static class Mathf { public static int Max(int a,int b) { return Math.Max(a,b); } }
}
public class OrderContentRestriction { public OrderDefinitionNode m_content; public int m_amountAllowed; }
public class OrderDefinitionNode : ScriptableObject {
    public int m_uID; public GameObject m_platingPrefab; public OrderDefinitionNode[] m_optional;
    public static int conversions;
    public AssembledDefinitionNode Simpilfy() { conversions++; return new AssembledDefinitionNode { id=m_uID }; }
}
public class AssembledDefinitionNode {
    public int id;
    public static bool Matching(AssembledDefinitionNode a,AssembledDefinitionNode b) { return a.id==b.id; }
}
public class IngredientAssembledNode : AssembledDefinitionNode {}
public class CompositeAssembledNode : AssembledDefinitionNode { public AssembledDefinitionNode[] m_composition; }
public class CookedCompositeAssembledNode : CompositeAssembledNode { public void ReplaceData(CookedCompositeAssembledNode node) {} }
class ComboCosmeticDecisions : MonoBehaviour {
    public ComboOrderToPrefabLookup m_comboPrefabLookup;
    void Start() { m_comboPrefabLookup.CacheAssembledOrderNodes(); }
}
class ClientKitchenFlowControllerBase {
    public OrderDefinitionNode[] m_cachedRecipeList;
    void CacheRecipeListData() {}
}
namespace CustomStub {
    using Entry = ComboOrderToPrefabLookup.ContentPrefabLookup;
    using Obj = UnityEngine.Object;
    static class GameApi {
        public static int probes, reads; public static OrderDefinitionNode[] orders;
        public static Type Find(string type) { return typeof(GameApi).Assembly.GetType(type); }
        public static object[] GetAllOrderNodes() { reads++; return orders; }
        public static AssetBundle GetAssetBundle(string name) { probes++; return null; }
    }
    static class StubLog { public static void LogWarn(string message) { throw new Exception(message); } }
    static class SushiChecks {
        static void Check(bool ok,string msg) { if (!ok) throw new Exception(msg); }
        static OrderDefinitionNode Node(int uid) { return new OrderDefinitionNode { m_uID=uid }; }
        static Entry Model(string name,params int[] ids) {
            return new Entry { m_prefab=new GameObject(name), m_content=Array.ConvertAll(ids,Node) };
        }
        static string Match(ComboOrderToPrefabLookup table, params int[] ids) {
            var content=Array.ConvertAll(ids,i=>new AssembledDefinitionNode { id=i });
            var model=table.GetPrefabForNode(new CompositeAssembledNode { m_composition=content });
            return model==null ? "" : model.name;
        }
        static ComboOrderToPrefabLookup Serve(ComboOrderToPrefabLookup source) {
            var plate=new ComboCosmeticDecisions { m_comboPrefabLookup=source };
            Harmony.Start.Invoke(null,new object[]{plate});
            plate.m_comboPrefabLookup.CacheAssembledOrderNodes();
            Obj.Destroy(plate);
            return plate.m_comboPrefabLookup;
        }
        static void Warm() {
            Harmony.Cache.Invoke(null,new object[]{new ClientKitchenFlowControllerBase { m_cachedRecipeList=GameApi.orders }});
        }
        public static void Main() {
            var scene=new Scene();
            SushiPrawnCombos.Install(); SushiPrawnCombos.OnSceneChanged(scene);
            var table=new ComboOrderToPrefabLookup { name="SushiCosmeticPrefabs" };
            var entries=new[]{Model("fish",23600),Model("prawn",21875),Model("cucumber",37422),Model("roll",29396,18724),
                Model("m_recipe_sushi_01",29396,18724,23600),Model("m_recipe_sushi_03",29396,18724,37422),
                Model("m_recipe_sushi_04",29396,18724,23600,37422)};
            var field=table.GetType().GetField("m_lookupArray",BindingFlags.NonPublic|BindingFlags.Instance);
            field.SetValue(table,entries);
            var carrier=new ComboCosmeticDecisions { m_comboPrefabLookup=table };
            var optional=Node(58323027); optional.m_optional=new[]{Node(21874),Node(151714)};
            optional.m_platingPrefab=new GameObject("CompositeSushi") { component=carrier };
            var grand=Node(58323026); grand.m_platingPrefab=new GameObject("grand");
            GameApi.orders=new[]{optional, grand};
            Warm(); Check(Serve(table)==table && Obj.clones==0,"inactive scene touched");
            SushiPrawnCombos.SetSceneActive(true); Warm(); Warm();
            Check(Obj.clones==1 && Obj.parts==5 && GameApi.probes==0,"prewarm should use native references once");
            var root=GameObject.hidden; int conversions=OrderDefinitionNode.conversions;
            var shared=Serve(table); SushiPrawnCombos.OnSceneChanged(scene);
            for(int i=0;i<120;i++) Check(Serve(table)==shared,"not sharing table");
            Check(shared!=table && !shared.destroyed && !root.destroyed && Obj.parts==5 && Obj.clones==1,"plate owned scene data");
            Check(conversions==OrderDefinitionNode.conversions && GameApi.reads==0,"rebuilt recipe data while serving");
            Check(carrier.m_comboPrefabLookup==table && field.GetValue(table)==entries && Match(table,29396,18724,21874)=="","changed source");
            Check(Match(shared,29396,18724,23600)=="m_recipe_sushi_01" && Match(shared,29396,18724,21875)=="m_recipe_sushi_01","native");
            Check(Match(shared,21874,18724,29396)=="m_recipe_sushi_01" && Match(shared,151714,29396,21874,18724)=="m_recipe_sushi_03","unified");
            Check(Match(shared,23600,21874)=="web_sushi_platter_fp" && Match(shared,29396,23600,21874)=="roll","intermediate");
            Check(Match(shared,23600,21874,151714,29396,18724)=="grand","grand slam precedence");
            SushiPrawnCombos.OnSceneChanged(new Scene()); SushiPrawnCombos.SetSceneActive(true);
            Check(shared.destroyed && root.destroyed && !table.destroyed,"scene cleanup");
            var saved=entries[6].m_prefab; entries[6].m_prefab=null; Warm(); entries[6].m_prefab=saved;
            Check(Serve(table)!=table && Obj.clones==2,"prewarm failure poisoned first plate");
            SushiPrawnCombos.OnSceneChanged(new Scene()); SushiPrawnCombos.SetSceneActive(true);
            entries[6].m_prefab=null; int probes=GameApi.probes;
            for(int i=0;i<120;i++) Check(Serve(table)==table,"missing model corrupted plate");
            Check(GameApi.probes==probes+1,"missing model probed per plate");
            Console.WriteLine("Sushi prewarm, 120 shared plates, original+unified models, retry and scene reset passed");
        }
    }
}
"""


def production_members(source, names):
    return "\n".join(extract(source, r"        (?:private |internal )?static [^\n]+\b" + name + r"\(") for name in names)


def run_harness(name, source):
    with tempfile.TemporaryDirectory(prefix="oc2-" + name + "-") as temp:
        folder = Path(temp)
        project = folder / "Checks.csproj"
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                           '<TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType>'
                           '<LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo>'
                           '<EnableNETAnalyzers>false</EnableNETAnalyzers><NoWarn>0414;0169</NoWarn>'
                           '</PropertyGroup></Project>')
        (folder / "Program.cs").write_text(source)
        subprocess.run(["dotnet", "run", "--project", str(project), "--nologo"], check=True,
                       env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1"))


def main():
    loader_members = production_members(LOADER, ["InstallDependencyRegistryPatches", "RegisterResidentDependency",
                                               "RestoreResidentDependencyPrefix", "ResidentDependencyUnloadPrefix"])
    resident = extract(LOADER, r"        private sealed class ResidentDependency\b")
    run_harness("loader-registry", LOADER_HARNESS + resident + loader_members + "\n}")
    pasta_members = production_members(PASTA, ["OnSceneChanged", "PrepareForScene", "PrepareLookup", "WarnPreparation", "FindField", "LoadOriginal"])
    prepared = extract(PASTA, r"        sealed class PreparedLookup\b")
    awake = extract(PASTA, r"        void Awake\(")
    run_harness("pasta-preparation", PASTA_HARNESS + prepared + pasta_members + awake + "\n}")
    # Keep the game's actual cache and reverse-order matching logic in the test.
    run_harness("sushi-preparation", SUSHI + extract(COMBO, r"public class ComboOrderToPrefabLookup\b") + SUSHI_HARNESS)
    process = extract(LOADER, r"        private static void ProcessBundleResult\(")
    assert "RegisterResidentDependency(op.Name, bundle);" in process
    gate = extract(LOADER, r"        private static void EnsureDiyDependencyGate\(")
    assert '"OC2DIYLevel.DIYLevelAssetBundleManager"' in gate and '"DiyDependencyGatePrefix"' in gate
    awake = extract(LOADER, r"        private void Awake\(")
    assert "EnsureDiyDependencyGate();" in awake
    diy_prefix = extract(LOADER, r"        private static void DiyDependencyGatePrefix\(")
    assert diy_prefix.index("DrainScanResults();") < diy_prefix.index("if (!_filesystemScanDone)")
    assert diy_prefix.index("ApplyScanResult(ScanFilesystem(") < diy_prefix.index("LevelEntryGatePrefix(")
    apply = extract(LOADER, r"        private static void ApplyScanResult\(")
    assert apply.index("EnsureLevelEntryGate();") < apply.index("LoadDependenciesAndRuntime();")
    print("Loader queue and DIY initialization wiring passed")


if __name__ == "__main__":
    main()
