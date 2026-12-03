#!/usr/bin/env python3
"""Exercise production Loader registration and pasta preparation with managed doubles."""
import os
from pathlib import Path
import runpy
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
extract = runpy.run_path(str(ROOT / "layout-editor/scripts/check-loader-contracts.py"))["extract"]
LOADER = (ROOT / "Assets/WebCustomStubRuntime/Loader~/Loader.cs").read_text(encoding="utf-8-sig")
PASTA = (ROOT / "Assets/WebCustomStubRuntime/Pasta/PastaOriginalModels.cs").read_text()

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
