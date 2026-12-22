#!/usr/bin/env python3
"""Offline preview bundle lifetime regression checks (Python 3, dotnet SDK 8).

Compiles the complete, unchanged production lifetime helper and Harmony guard
installer as C#4/net8 against small Unity/editor/manager doubles. Each scenario
runs in a fresh process, including real helper static initialization and event
subscriptions. SafeInit/dependency filtering are instrumented boundaries, not
copies of their production implementations; integration order is source checked.
No Unity scenes, live HTTP calls, third-party packages, or repository build files.
"""

import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


ROOT = Path(__file__).resolve().parents[2]
EDITOR = ROOT / "Assets/Editor/LayoutEditor"
TEMP_PARENT = Path("/var/folders/p8/b3ryxj6s1bd4wgsspxzhfnw40000gn/T/opencode")
SOURCES = ("LayoutEditorAssetBundleLifetime.cs", "LayoutEditorDependencyRepair.cs",
           "LayoutEditorManagerCompat.cs", "LayoutEditorPseudoReload.cs")


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def code_only(source):
    """Mask comments/literals while preserving offsets and executable tokens."""
    tokens = r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/'
    return re.sub(tokens, lambda match: re.sub(r"[^\n]", " ", match.group()), source)


def method(source, name):
    code = code_only(source)
    matches = list(re.finditer(
        r"\b(?:internal|private|public)\s+static\s+[\w\[\]]+\s+" + name + r"\s*\([^)]*\)\s*\{", code))
    require(len(matches) == 1, "Expected one method declaration: " + name)
    start = code.index("{", matches[0].start())
    depth = 1
    for index in range(start + 1, len(code)):
        depth += (code[index] == "{") - (code[index] == "}")
        if depth == 0:
            return source[start + 1:index]
    raise AssertionError("Unbalanced method: " + name)


def source_contracts(sources):
    safe = code_only(method(sources["LayoutEditorPseudoReload.cs"], "SafeInit"))
    guard_source = sources["LayoutEditorDependencyRepair.cs"]
    reset = code_only(method(guard_source, "ResetChildPrefix"))
    count = 0

    def contract(condition, label):
        nonlocal count
        require(condition, label)
        count += 1
        print("PASS source contract: " + label, flush=True)

    def before(first, second, label):
        left, right = safe.find(first), safe.find(second)
        contract(left >= 0 and right >= 0 and left < right, label)

    contract(re.match(r"\s*if\s*\(\s*!LayoutEditorAssetBundleLifetime\.CanRepair\(manager\)\s*\)\s*"
                      r"\{\s*LayoutEditorAssetBundleLifetime\.QueueRecovery\(\);\s*return\s*;\s*\}",
                      safe) is not None,
             "SafeInit blocked branch queues deferred recovery before returning or touching previews")
    before("LayoutEditorAssetBundleLifetime.ClearStaleState(",
           "AssetBundle.GetAllLoadedAssetBundles(", "SafeInit clears stale state before loaded-bundle adoption scan")
    before("LayoutEditorAssetBundleLifetime.ClearStaleState(",
           "bundles.Add(", "SafeInit clears stale state before adopting a bundle")
    before("LayoutEditorAssetBundleLifetime.ClearStaleState(",
           "LayoutEditorDispenserIconFix.PreloadAndSeed(", "SafeInit clears stale state before dispenser preload")
    before("LayoutEditorAssetBundleLifetime.EnsureBundlesLoaded(",
           "RecipeHelper.", "SafeInit loads bundles before first RecipeHelper/atlas access")
    before("LayoutEditorNativeDependencies.Clean(info)", "LayoutEditorAssetBundleLifetime.ClearStaleState(",
           "SafeInit cleans native load declarations before cache validation")
    contract("info != null ? info.dependencies : null" in safe,
             "SafeInit validates the cleaned native dependency list")
    contract(re.search(r"if\s*\(\s*!LayoutEditorAssetBundleLifetime\.CanResetChild\(__instance\)\s*\)\s*"
                       r"(?:\{\s*)?return\s+false\s*;", reset) is not None
             and reset.find("CanResetChild(") < reset.find("TryResetCustomModelPreview("),
             "ResetChild prefix gates native/custom reset on deferred lifetime guard")
    contract(re.search(r"\b(?:SafeInit|Init)\s*\(", reset) is None,
             "ResetChild prefix never directly nests manager Init")
    # String arguments are meaningful here, so retain literals but drop comments.
    contract(re.search(r'GetMethod\("ResetChild"\)[\s\S]*?GetMethod\("ResetChildPrefix",', guard_source) is not None,
             "Harmony installer attaches the ResetChild prefix")
    init = code_only(method(guard_source, "InitPrefix"))
    contract("LayoutEditorPseudoReload.SafeInit(__instance)" in init
             and "LayoutEditorPseudoReload.CallingOriginalInit" in init,
             "native Init prefix routes restoration through SafeInit with recursion escape")
    before("InitializingField.SetValue(manager, true)", "LayoutEditorDispenserIconFix.PreloadAndSeed(",
           "prevent missing asset loads during preload from re-entering DeInit and Init")
    contract(safe.count("LayoutEditorDependencyRepair.RunOriginalInit(manager)") == 2
             and "manager.Init(" not in safe and "LayoutEditorDependencyRepair.EndInit()" in safe
             and "InitializingField.SetValue(manager, false)" in safe,
             "initial attempt and one seeded retry use the guarded host call and restore state")
    custom = code_only(method(guard_source, "CustomSetupPrefix"))
    contract("LayoutEditorAssetBundleLifetime.CanSetupCustomPrefab(__instance)" in custom,
             "derived Setup prefix uses the deferred custom lifetime guard")
    contract(re.search(r'GetMethod\("Setup",\s*BindingFlags.Instance\s*\|\s*BindingFlags.Public\s*\|\s*BindingFlags.DeclaredOnly', guard_source) is not None,
             "Harmony installer guards each concrete Setup override rather than the base body alone")
    contract(re.search(r"\b(?:SafeInit|Init)\s*\(", custom) is None,
             "custom Setup prefix never nests manager Init")
    late = code_only(method(guard_source, "CustomLateSetupPrefix"))
    contract("LayoutEditorAssetBundleLifetime.CanLateSetupCustomPrefab(__instance)" in late,
             "custom LateSetup prefix respects deferred Setup state")
    can_setup = code_only(method(sources["LayoutEditorAssetBundleLifetime.cs"], "CanSetupCustomPrefab"))
    contract("LoadPendingCustomBundles(" not in can_setup and "LoadBundleMethod.Invoke(" not in can_setup,
             "custom readiness prefix never loads bundles synchronously")
    deferred_load = code_only(method(sources["LayoutEditorAssetBundleLifetime.cs"], "LoadPendingCustomBundles"))
    contract("LayoutEditorCatalogApi.BundleFileExists(name)" in deferred_load and "LoadBundleMethod.Invoke(" in deferred_load,
             "deferred custom replay loads only bundles whose files exist")
    finalizer = code_only(method(guard_source, "CustomSetupFinalizer"))
    contract("LayoutEditorAssetBundleLifetime.QueueFailedCustomSetup(__instance)" in finalizer
             and "return __exception;" in finalizer,
             "custom native Setup finalizer retains failed work and preserves original exception")
    recover = code_only(method(sources["LayoutEditorAssetBundleLifetime.cs"], "Recover"))
    for repair in ("RepairMissingPseudoMaterials", "RepairBrokenPressureSwitchChildren"):
        repair_index = recover.find("LayoutEditorPseudoReload." + repair + "(")
        late_index = recover.find("pseudo.LateSetup(")
        contract(0 <= repair_index < late_index,
                 "recovery " + repair + " precedes pseudo LateSetup")
    return count


DOUBLES = r'''
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEditor;
using LevelEditor;
using LevelEditorStub;

namespace UnityEngine
{
    public class MissingReferenceException : Exception { }
    public class Object
    {
        public static readonly List<Object> SceneObjects = new List<Object>();
        public bool Destroyed;
        public string name;
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            var result = new List<T>();
            foreach (var value in SceneObjects)
                if (value is T && !value.Destroyed) result.Add((T)value);
            return result.ToArray();
        }
        // A dead native object still has a managed wrapper. Object casts and
        // ReferenceEquals must distinguish that wrapper from actual CLR null.
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null), bn = ReferenceEquals(b, null);
            if (an && bn) return true;
            if (an) return b.Destroyed;
            if (bn) return a.Destroyed;
            return ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        protected void RequireAlive() { if (Destroyed) throw new MissingReferenceException(); }
    }
    public class Component : Object
    {
        public object Attached;
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T : class { return Attached as T; }
    }
    public class Transform { public Transform parent; }
    public class Scene {
        public bool isLoaded;
        public bool IsValid() { return true; }
        public GameObject[] GetRootGameObjects() { return new GameObject[0]; }
    }
    public class GameObject : Object { public Scene scene = new Scene(); public Transform transform = new Transform(); }
    public static class Resources
    { public static T[] FindObjectsOfTypeAll<T>() where T : Object { return new T[0]; } }
    public class Material : Object { }
    public class AssetBundle : Object
    {
        public int Unloads;
        public bool UnloadedAssets;
        public string AssetPath;
        public GameObject Model;
        public int Lookups, AssetLoads;
        public bool FailLoad;
        public bool Contains(string path) { RequireAlive(); Lookups++; return path == AssetPath; }
        public T LoadAsset<T>(string path) where T : Object
        {
            RequireAlive(); AssetLoads++;
            if (FailLoad) throw new InvalidOperationException("fixture preload failure");
            return path == AssetPath ? Model as T : null;
        }
        public void Unload(bool all)
        { RequireAlive(); Unloads++; UnloadedAssets = all; Destroyed = true; }
    }
    public class AssetBundleManifest : Object
    {
        public int Reads;
        public readonly Dictionary<string, string[]> Edges = new Dictionary<string, string[]>();
        public string[] GetAllDependencies(string bundle)
        {
            RequireAlive(); Reads++;
            var result = new HashSet<string>();
            var pending = new Queue<string>(); pending.Enqueue(bundle);
            while (pending.Count > 0)
            {
                string[] edges;
                if (!Edges.TryGetValue(pending.Dequeue(), out edges)) continue;
                foreach (string edge in edges) if (result.Add(edge)) pending.Enqueue(edge);
            }
            return new List<string>(result).ToArray();
        }
    }
    public static class Application { public static bool isPlaying; }
    public static class Debug
    { public static void Log(string s) { } public static void LogError(string s) { throw new Exception(s); } }
}
namespace UnityEditor
{
    [AttributeUsage(AttributeTargets.Class)] public class InitializeOnLoadAttribute : Attribute { }
    public enum PlayModeStateChange { EnteredEditMode, ExitingEditMode, EnteredPlayMode, ExitingPlayMode }
    public static class EditorApplication
    {
        public static bool isPlayingOrWillChangePlaymode, isCompiling, isUpdating;
        public static double timeSinceStartup = 100;
        public static event Action update;
        public static event Action<PlayModeStateChange> playModeStateChanged;
        public static int Subscribers { get { return update == null ? 0 : update.GetInvocationList().Length; } }
        public static void Tick(double elapsed)
        {
            timeSinceStartup += elapsed;
            var callback = update; if (callback != null) callback();
        }
        public static void Mode(PlayModeStateChange state)
        { var callback = playModeStateChanged; if (callback != null) callback(state); }
    }
    public static class BuildPipeline { public static bool isBuildingPlayer; }
    public static class EditorUtility
    {
        public static int Scans;
        public static UnityEngine.Object[] CollectDependencies(UnityEngine.Object[] roots) { Scans++; return roots; }
    }
}
namespace HarmonyLib
{
    public class HarmonyMethod
    { public MethodInfo Method; public HarmonyMethod(MethodInfo method) { Method = method; } }
    public class Harmony
    {
        public static readonly Dictionary<string, MethodInfo> Prefixes = new Dictionary<string, MethodInfo>();
        public static readonly Dictionary<string, MethodInfo> Postfixes = new Dictionary<string, MethodInfo>();
        public static readonly Dictionary<string, MethodInfo> Finalizers = new Dictionary<string, MethodInfo>();
        public Harmony(string id) { }
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
        {
            if (original == null || (prefix == null && postfix == null && finalizer == null)) throw new Exception("Missing patch method");
            if (prefix != null) Prefixes.Add(original.DeclaringType.Name + "." + original.Name, prefix.Method);
            if (postfix != null) Postfixes.Add(original.DeclaringType.Name + "." + original.Name, postfix.Method);
            if (finalizer != null) Finalizers.Add(original.DeclaringType.Name + "." + original.Name, finalizer.Method);
        }
    }
}
namespace LevelEditorStub
{
    public class LevelInfoSO : UnityEngine.Object { public string[] dependencies; }
    public class PseudoPrefabManagerStub : Component { public LevelInfoSO levelInfo; }
    public class PseudoPrefabSO : UnityEngine.Object { public UnityEngine.Object asset; public string bundleName; }
    public class PseudoPrefabStub : Component { public PseudoPrefabSO pseudoPrefabSO; }
    public class SetupCustomPrefabStub : Component { }
    public class SetupCustomUtensilStub : SetupCustomPrefabStub
    {
        public PseudoPrefabSO ingredientContentUIPrefabSO, sludgeSO, spawnEffectSO, progressUIPrefabSO;
    }
    public class SetupCustomTrayStub : SetupCustomUtensilStub { }
    public class SetupCustomIngredientStub : SetupCustomPrefabStub
    { public PseudoPrefabSO ingredientContentUIPrefabSO, progressUIPrefabSO; }
    public class SetupCustomCounterStub : SetupCustomPrefabStub
    { public PseudoPrefabSO progressUIPrefabSO, fireEffectPrefabSO; }
    public class SetupCustomSinkStub : SetupCustomCounterStub { public PseudoPrefabSO cleanPlateStackSO; }
}
namespace LevelEditor
{
    public class PseudoPrefabManagerBase : Component
    {
        private Dictionary<string, AssetBundle> bundleDict = new Dictionary<string, AssetBundle>();
        private AssetBundleManifest assetBundleManifest;
        public static PseudoPrefabManagerBase Instance;
        public bool prepareForBuilding;
        public Dictionary<string, Material> editedMaterials = new Dictionary<string, Material>();
        public int Loads;
        public Action OnLoad;
        public int ExtraBundleLoads;
        public Action<string> OnBundleLoad;
        public Dictionary<string, AssetBundle> Cache { get { return bundleDict; } set { bundleDict = value; } }
        public AssetBundleManifest Manifest { get { return assetBundleManifest; } set { assetBundleManifest = value; } }
        private void EnsureLoadAllAssetBundles() { Loads++; if (OnLoad != null) OnLoad(); }
        private void LoadAssetBundle(string name, bool native)
        {
            if (native) throw new Exception("deferred extra bundle must use false load flag");
            ExtraBundleLoads++;
            if (OnBundleLoad != null) OnBundleLoad(name);
            else Cache[name] = new AssetBundle();
        }
        public static UnityEngine.Object LoadAsset(PseudoPrefabSO so)
        { return so.asset != null ? so.asset : Instance.Cache[so.bundleName]; }
    }
    public class PseudoPrefabManager : PseudoPrefabManagerBase
    {
        public PseudoPrefabManagerStub stub;
        public Action InitBody;
        public void Init() {
            if (InitBody == null) throw new Exception("Native Init is not simulated");
            InitBody();
        }
    }
    public class PseudoPrefab : Component
    {
        public int LateCalls;
        public Action OnLateSetup;
        public virtual void ResetChild() { }
        public virtual void LateSetup() { LateCalls++; if (OnLateSetup != null) OnLateSetup(); }
    }
    public class PseudoPrefabReplaceMaterial : PseudoPrefab { public override void ResetChild() { } }
    public class SetupCustomPrefab : Component
    {
        public int SetupCalls, LateCalls;
        public Action OnSetup, OnLateSetup;
        public virtual void Setup() { SetupCalls++; if (OnSetup != null) OnSetup(); }
        public virtual void LateSetup() { LateCalls++; if (OnLateSetup != null) OnLateSetup(); }
        protected void Load(PseudoPrefabSO so) { if (so != null) PseudoPrefabManager.LoadAsset(so); }
    }
    // Derived bodies deliberately load after base.Setup, matching the real
    // host contract: guarding only the base method cannot stop these accesses.
    public class SetupCustomUtensil : SetupCustomPrefab
    {
        public override void Setup()
        {
            base.Setup(); var stub = GetComponent<SetupCustomUtensilStub>(); if (stub == null) return;
            Load(stub.ingredientContentUIPrefabSO); Load(stub.sludgeSO); Load(stub.spawnEffectSO); Load(stub.progressUIPrefabSO);
        }
    }
    public class SetupCustomTray : SetupCustomUtensil { public override void Setup() { base.Setup(); } }
    public class SetupCustomIngredient : SetupCustomPrefab
    {
        public override void Setup()
        { base.Setup(); var stub = GetComponent<SetupCustomIngredientStub>(); if (stub != null) { Load(stub.ingredientContentUIPrefabSO); Load(stub.progressUIPrefabSO); } }
    }
    public class SetupCustomCounter : SetupCustomPrefab
    {
        public override void Setup()
        { base.Setup(); var stub = GetComponent<SetupCustomCounterStub>(); if (stub != null) { Load(stub.progressUIPrefabSO); Load(stub.fireEffectPrefabSO); } }
    }
    public class SetupCustomSink : SetupCustomCounter
    {
        public override void Setup()
        { base.Setup(); var stub = GetComponent<SetupCustomSinkStub>(); if (stub != null) Load(stub.cleanPlateStackSO); }
    }
    public class SetupCannon : SetupCustomPrefab
    {
        public override void Setup() { base.Setup(); }
        public override void LateSetup()
        {
            if (SetupCalls == 0) throw new Exception("Cannon LateSetup requires initialized stub");
            base.LateSetup();
        }
    }
}
static class LayoutEditorNativeDependencies { public static bool Clean(LevelInfoSO info) { return false; } }
static class LayoutEditorCatalogApi
{
    public static readonly HashSet<string> Existing = new HashSet<string>(StringComparer.Ordinal);
    public static readonly List<string> Probes = new List<string>();
    public static bool BundleFileExists(string name) { Probes.Add(name); return Existing.Contains(name); }
}
static class LayoutEditorLog
{
    public static readonly List<string> Warnings = new List<string>();
    public static readonly List<string> Logs = new List<string>();
    public static void Log(string text) { Logs.Add(text); }
    public static void LogWarning(string text) { Warnings.Add(text); }
}
static class LayoutEditorPushablePotPreview
{ public static int Arms; public static void Arm() { Arms++; } }
static class LayoutEditorPseudoReload
{
    public static bool ExportBuildInProgress, CallingOriginalInit;
    public static int Inits, Children, Materials, Switches, Filters, CustomResets, ResetDepth;
    public static Action<PseudoPrefabManager> InitAction;
    public static Action RepairAction;
    public static string[] Filtered;
    public static PseudoPrefabManager FilterManager;
    public static LevelInfoSO FilterInfo;
    public static bool CustomHandled;
    public static string[] GetPreviewDependencies(PseudoPrefabManager manager, LevelInfoSO info)
    { Filters++; FilterManager = manager; FilterInfo = info; return Filtered ?? info.dependencies; }
    public static void SafeInit(PseudoPrefabManager manager)
    {
        Inits++;
        if (ResetDepth != 0) throw new Exception("Nested Init during ResetChild");
        if (InitAction != null) InitAction(manager);
    }
    public static void RepairPseudoPrefabChildren() { Children++; if (RepairAction != null) RepairAction(); }
    public static void RepairMissingPseudoMaterials() { Materials++; }
    public static void RepairBrokenPressureSwitchChildren() { Switches++; }
    public static bool TryResetCustomModelPreview(PseudoPrefab pseudo) { CustomResets++; return CustomHandled; }
}
'''


TESTS = r'''
static class Checks
{
    static int assertions;
    static readonly Dictionary<string, Action> Cases = new Dictionary<string, Action>();
    static void Check(bool ok, string message)
    { assertions++; if (!ok) throw new Exception(message); }
    static PseudoPrefabManager Manager(bool healthy)
    {
        var m = new PseudoPrefabManager();
        m.stub = new PseudoPrefabManagerStub { levelInfo = new LevelInfoSO { dependencies = new string[] { "kitchen" } } };
        m.Attached = m.stub;
        m.editedMaterials.Add("old", new Material());
        PseudoPrefabManager.Instance = m;
        if (healthy) MakeHealthy(m);
        return m;
    }
    static void MakeHealthy(PseudoPrefabManager m)
    {
        m.Cache = new Dictionary<string, AssetBundle>();
        m.Cache.Add("Windows", new AssetBundle());
        m.Cache.Add("kitchen", new AssetBundle());
        m.Manifest = new AssetBundleManifest();
    }
    static PseudoPrefab Pseudo(string bundle)
    { return new PseudoPrefab { Attached = new PseudoPrefabStub { pseudoPrefabSO = new PseudoPrefabSO { bundleName = bundle } } }; }
    static void Boot()
    { RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorAssetBundleLifetime).TypeHandle); }
    const string SaladModel = "assets/downloadablecontent/dlc11/dlc_assets/models/ingredients/dlc11_summersalads_01.fbx";
    static void AfterNativeLoad(PseudoPrefabManagerBase manager)
    {
        RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorDependencyRepair).TypeHandle);
        HarmonyLib.Harmony.Postfixes["PseudoPrefabManagerBase.EnsureLoadAllAssetBundles"].Invoke(null, new object[] { manager });
    }
    static bool ResetPrefix(PseudoPrefab pseudo)
    {
        RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorDependencyRepair).TypeHandle);
        LayoutEditorPseudoReload.ResetDepth++;
        string key = pseudo.GetType().GetMethod("ResetChild").DeclaringType.Name + ".ResetChild";
        try { return (bool)HarmonyLib.Harmony.Prefixes[key].Invoke(null, new object[] { pseudo }); }
        finally { LayoutEditorPseudoReload.ResetDepth--; }
    }
    static SetupCustomUtensil Utensil(string bundle)
    {
        var custom = new SetupCustomUtensil { name = "fixture utensil", Attached = new SetupCustomUtensilStub {
            ingredientContentUIPrefabSO = new PseudoPrefabSO { bundleName = bundle } } };
        UnityEngine.Object.SceneObjects.Add(custom);
        return custom;
    }
    static bool RunCustomSetup(SetupCustomPrefab custom)
    {
        RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorDependencyRepair).TypeHandle);
        string key = custom.GetType().GetMethod("Setup").DeclaringType.Name + ".Setup";
        LayoutEditorPseudoReload.ResetDepth++;
        try
        {
            bool run = (bool)HarmonyLib.Harmony.Prefixes[key].Invoke(null, new object[] { custom });
            MethodInfo finalizer;
            try { if (run) custom.Setup(); }
            catch (Exception ex)
            {
                var error = ex;
                if (HarmonyLib.Harmony.Finalizers.TryGetValue(key, out finalizer))
                    error = (Exception)finalizer.Invoke(null, new object[] { custom, error });
                if (error != null) throw error;
                return run;
            }
            if (HarmonyLib.Harmony.Finalizers.TryGetValue(key, out finalizer))
            {
                var error = (Exception)finalizer.Invoke(null, new object[] { custom, null });
                if (error != null) throw error;
            }
            return run;
        }
        finally { LayoutEditorPseudoReload.ResetDepth--; }
    }
    static bool RunCustomLateSetup(SetupCustomPrefab custom)
    {
        RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorDependencyRepair).TypeHandle);
        string key = custom.GetType().GetMethod("LateSetup").DeclaringType.Name + ".LateSetup";
        MethodInfo prefix;
        bool run = !HarmonyLib.Harmony.Prefixes.TryGetValue(key, out prefix)
            || (bool)prefix.Invoke(null, new object[] { custom });
        if (run) custom.LateSetup();
        return run;
    }
    static void NoInit()
    { Check(LayoutEditorPseudoReload.Inits == 0, "unexpected manager reinitialization"); }
    static void NoPreviews()
    {
        Check(LayoutEditorPseudoReload.CustomResets == 0, "blocked reset reached custom preview path");
        Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPushablePotPreview.Arms == 0,
            "blocked recovery rebuilt previews");
        Check(LayoutEditorPseudoReload.Materials == 0 && LayoutEditorPseudoReload.Switches == 0,
            "blocked recovery repaired previews");
    }
    static void Completed()
    {
        Check(LayoutEditorPseudoReload.Children == 1, "children not rebuilt once");
        Check(LayoutEditorPushablePotPreview.Arms == 1, "pot preview not armed once");
        Check(LayoutEditorPseudoReload.Materials == 1 && LayoutEditorPseudoReload.Switches == 1, "post recovery repairs missing");
        Check(EditorApplication.Subscribers == 0, "recovery remains subscribed after success");
    }
    static void Register()
    {
        Cases.Add("custom installer patches every concrete override including tray and sink", delegate {
            Manager(true);
            RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorDependencyRepair).TypeHandle);
            foreach (var type in new[] { typeof(SetupCustomUtensil), typeof(SetupCustomTray), typeof(SetupCustomIngredient), typeof(SetupCustomCounter), typeof(SetupCustomSink) })
            {
                Check(HarmonyLib.Harmony.Prefixes.ContainsKey(type.Name + ".Setup"), "missing derived Setup prefix: " + type.Name);
                Check(HarmonyLib.Harmony.Finalizers.ContainsKey(type.Name + ".Setup"), "missing derived Setup finalizer: " + type.Name);
            }
            Check(!HarmonyLib.Harmony.Prefixes.ContainsKey("SetupCustomPrefab.Setup"), "base-only Setup patch does not protect derived loads");
            Check(HarmonyLib.Harmony.Prefixes.ContainsKey("SetupCannon.LateSetup"), "concrete LateSetup override lacks readiness guard");
            Check(!HarmonyLib.Harmony.Prefixes.ContainsKey("SetupCustomPrefab.LateSetup"), "empty base LateSetup should not be patched");
        });
        foreach (string state in new[] { "missing manifest", "destroyed manifest", "empty dictionary", "missing declared bundle" })
        {
            string cacheState = state;
            Cases.Add("custom Start defers unsafe cache: " + state, delegate {
                var m = Manager(true); var custom = Utensil("kitchen");
                if (cacheState == "missing manifest") m.Manifest = null;
                if (cacheState == "destroyed manifest") m.Manifest.Destroyed = true;
                if (cacheState == "empty dictionary") m.Cache.Clear();
                if (cacheState == "missing declared bundle") m.Cache.Remove("kitchen");
                LayoutEditorPseudoReload.InitAction = MakeHealthy;
                Check(!RunCustomSetup(custom), "unsafe custom Start reached native bundle dictionary access");
                Check(custom.SetupCalls == 0 && custom.LateCalls == 0, "unsafe custom Setup changed state");
                NoInit(); Check(EditorApplication.Subscribers == 1, "unsafe custom Setup did not queue one deferred recovery");
                Check(!RunCustomSetup(custom), "repeated unsafe custom Setup allowed");
                EditorApplication.Tick(0);
                Check(LayoutEditorPseudoReload.Inits == 1, "custom recovery did not restore manager cache");
                Check(custom.SetupCalls == 1 && custom.LateCalls == 1, "pending custom Setup/LateSetup not replayed exactly once");
                Completed(); EditorApplication.Tick(1);
                Check(custom.SetupCalls == 1 && custom.LateCalls == 1, "completed custom replay repeated");
            });
        }
        foreach (string field in new[] { "ingredientContentUIPrefabSO", "sludgeSO", "spawnEffectSO", "progressUIPrefabSO" })
        {
            string fieldName = field;
            Cases.Add("custom Setup validates utensil SO field: " + field, delegate {
                var m = Manager(true); var custom = Utensil("kitchen");
                var stub = (SetupCustomUtensilStub)custom.Attached;
                typeof(SetupCustomUtensilStub).GetField(fieldName).SetValue(stub, new PseudoPrefabSO { bundleName = "required-ui" });
                Check(!RunCustomSetup(custom), "missing custom SO bundle ignored: " + fieldName);
                Check(custom.SetupCalls == 0, "missing custom SO reached native load"); NoInit();
                m.Cache.Add("required-ui", new AssetBundle());
                EditorApplication.Tick(0);
                Check(custom.SetupCalls == 1 && custom.LateCalls == 1, "ready custom SO replay missing"); NoInit();
                Check(LayoutEditorPseudoReload.Children == 0 && EditorApplication.Subscribers == 0, "SO-only replay unnecessarily rebuilt scene or kept polling");
            });
        }
        Cases.Add("custom tray and sink inherited fields participate in readiness", delegate {
            var m = Manager(true);
            var tray = new SetupCustomTray { Attached = new SetupCustomTrayStub { progressUIPrefabSO = new PseudoPrefabSO { bundleName = "tray-ui" } } };
            var sink = new SetupCustomSink { Attached = new SetupCustomSinkStub { progressUIPrefabSO = new PseudoPrefabSO { bundleName = "sink-ui" } } };
            UnityEngine.Object.SceneObjects.Add(tray); UnityEngine.Object.SceneObjects.Add(sink);
            Check(!RunCustomSetup(tray) && !RunCustomSetup(sink), "inherited missing UI field ignored"); NoInit();
            m.Cache.Add("tray-ui", new AssetBundle()); m.Cache.Add("sink-ui", new AssetBundle());
            EditorApplication.Tick(0);
            Check(tray.SetupCalls == 1 && sink.SetupCalls == 1 && tray.LateCalls == 1 && sink.LateCalls == 1, "derived inherited UI replay incomplete"); NoInit();
        });
        Cases.Add("healthy custom Setup and direct SO assets retain native path", delegate {
            Manager(true); var custom = Utensil("unbuilt-local");
            ((SetupCustomUtensilStub)custom.Attached).ingredientContentUIPrefabSO.asset = new UnityEngine.Object();
            Check(RunCustomSetup(custom), "direct asset incorrectly requires an unbuilt bundle");
            Check(custom.SetupCalls == 1 && custom.LateCalls == 0, "healthy native Start semantics changed");
            EditorApplication.Tick(0); NoInit();
            Check(custom.SetupCalls == 1 && custom.LateCalls == 0, "healthy custom Setup queued an unnecessary replay");
        });
        foreach (bool importing in new[] { false, true })
        {
            bool import = importing;
            Cases.Add("custom healthy cache replays after " + (import ? "import" : "compile") + " without manager Init", delegate {
                Manager(true); var custom = Utensil("kitchen");
                EditorApplication.isUpdating = import; EditorApplication.isCompiling = !import;
                for (int i = 0; i < 5; i++) Check(!RunCustomSetup(custom), "transient custom guard allowed native Setup");
                EditorApplication.Tick(0); NoInit();
                Check(custom.SetupCalls == 0 && custom.LateCalls == 0, "transient custom guard changed preview");
                EditorApplication.isUpdating = false; EditorApplication.isCompiling = false;
                EditorApplication.Tick(0.6); NoInit();
                Check(custom.SetupCalls == 1 && custom.LateCalls == 1, "pending-only custom Setup/LateSetup missing or duplicated");
                Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPushablePotPreview.Arms == 0, "healthy-cache custom replay rebuilt native children");
                Check(EditorApplication.Subscribers == 0, "pending-only replay kept polling");
            });
        }
        Cases.Add("custom pending-only replay finishes every Setup before LateSetup and isolates failures", delegate {
            Manager(true); EditorApplication.isUpdating = true;
            var bad = Utensil("kitchen"); bad.name = "bad custom";
            var good = Utensil("kitchen"); good.name = "good custom";
            var trace = new List<string>();
            bad.OnSetup = delegate { trace.Add("setup:bad"); throw new InvalidOperationException("custom setup fixture failure"); };
            good.OnSetup = delegate { trace.Add("setup:good"); };
            bad.OnLateSetup = delegate { throw new Exception("failed Setup must not reach LateSetup"); };
            good.OnLateSetup = delegate { Check(trace.Count == 2, "LateSetup preceded another queued Setup"); trace.Add("late:good"); };
            Check(!RunCustomSetup(bad) && !RunCustomSetup(good), "fixture did not defer both custom objects");
            EditorApplication.isUpdating = false; EditorApplication.Tick(0); NoInit();
            Check(bad.SetupCalls == 1 && bad.LateCalls == 0 && good.SetupCalls == 1 && good.LateCalls == 1, "per-custom replay failure handling incorrect");
            Check(trace.Count == 3 && trace[2] == "late:good", "pending-only setup/late barrier missing");
            Check(LayoutEditorLog.Warnings.Count == 1 && LayoutEditorLog.Warnings[0].Contains("bad custom"), "failed custom identity not logged once");
        });
        Cases.Add("custom full rebuild finishes replacements then Setup then LateSetup", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy;
            var first = Utensil("kitchen"); var second = Utensil("kitchen"); var trace = new List<string>();
            Check(!RunCustomSetup(first) && !RunCustomSetup(second), "fixture did not defer custom objects");
            LayoutEditorPseudoReload.RepairAction = delegate { trace.Add("replace:all"); };
            first.OnSetup = delegate { Check(trace.Count >= 1 && trace[0] == "replace:all", "custom Setup ran before complete replacement pass"); trace.Add("setup:first"); };
            second.OnSetup = delegate { Check(trace.Count >= 1 && trace[0] == "replace:all", "custom Setup ran before complete replacement pass"); trace.Add("setup:second"); };
            first.OnLateSetup = delegate { Check(first.SetupCalls == 1 && second.SetupCalls == 1, "LateSetup preceded all pending Setup calls"); trace.Add("late:first"); };
            second.OnLateSetup = delegate { Check(first.SetupCalls == 1 && second.SetupCalls == 1, "LateSetup preceded all pending Setup calls"); trace.Add("late:second"); };
            EditorApplication.Tick(0); Completed();
            Check(trace.Count == 5 && first.SetupCalls == 1 && second.SetupCalls == 1 && first.LateCalls == 1 && second.LateCalls == 1, "full rebuild custom setup order/counts incorrect");
        });
        Cases.Add("custom full rebuild skips LateSetup for blocked and failed Setup", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy;
            var blocked = Utensil("never-built"); blocked.name = "blocked custom";
            var failed = Utensil("kitchen"); failed.name = "failed custom";
            var good = Utensil("kitchen");
            failed.OnSetup = delegate { throw new InvalidOperationException("full rebuild custom failure"); };
            Check(!RunCustomSetup(blocked) && !RunCustomSetup(failed) && !RunCustomSetup(good), "fixture did not queue all customs");
            EditorApplication.Tick(0);
            Check(blocked.SetupCalls == 0 && blocked.LateCalls == 0, "blocked custom reached Setup or LateSetup");
            Check(failed.SetupCalls == 1 && failed.LateCalls == 0, "failed custom still reached LateSetup");
            Check(good.SetupCalls == 1 && good.LateCalls == 1, "unrelated good custom was lost");
        });
        Cases.Add("destroyed pending custom is discarded without Setup or LateSetup", delegate {
            Manager(true); var custom = Utensil("kitchen"); EditorApplication.isUpdating = true;
            Check(!RunCustomSetup(custom), "fixture did not queue custom"); custom.Destroyed = true;
            EditorApplication.isUpdating = false; EditorApplication.Tick(0); NoInit();
            Check(custom.SetupCalls == 0 && custom.LateCalls == 0 && EditorApplication.Subscribers == 0, "destroyed custom replayed or kept recovery alive");
        });
        Cases.Add("play custom Setup remains native and transitions discard edit pending", delegate {
            Manager(true); var custom = Utensil("kitchen"); EditorApplication.isUpdating = true;
            Check(!RunCustomSetup(custom), "fixture did not queue custom");
            EditorApplication.Mode(PlayModeStateChange.ExitingEditMode);
            EditorApplication.isUpdating = false; Application.isPlaying = true;
            Check(RunCustomSetup(custom), "play custom Setup intercepted");
            Check(custom.SetupCalls == 1 && custom.LateCalls == 0, "play native custom setup path changed"); NoInit();
            Application.isPlaying = false; EditorApplication.Mode(PlayModeStateChange.EnteredEditMode); EditorApplication.Tick(0); NoInit();
            Check(custom.SetupCalls == 1 && custom.LateCalls == 0, "discarded pre-play pending replayed after edit entry");
        });
        Cases.Add("unavailable custom SO exhausts bounded recovery without altering dependencies", delegate {
            var m = Manager(true); var declared = m.stub.levelInfo.dependencies; var custom = Utensil("never-built");
            Check(!RunCustomSetup(custom), "missing custom SO reached native load");
            EditorApplication.Tick(0); EditorApplication.Tick(0.6); NoInit();
            Check(EditorApplication.Subscribers == 0 && custom.SetupCalls == 0 && custom.LateCalls == 0, "unavailable custom SO kept polling or ran setup");
            Check(object.ReferenceEquals(m.stub.levelInfo.dependencies, declared) && declared.Length == 1 && declared[0] == "kitchen", "lifetime guard changed persisted dependency data");
            Check(LayoutEditorLog.Warnings.Count == 1 && LayoutEditorLog.Warnings[0].Contains("unavailable bundles"), "bounded custom failure not logged once");
            for (int i = 0; i < 5; i++) { Check(!RunCustomSetup(custom), "exhausted custom guard allowed native load"); EditorApplication.Tick(0.6); }
            Check(EditorApplication.Subscribers == 0 && LayoutEditorLog.Warnings.Count == 1, "custom Start replenished exhausted retry budget");
            Check(m.ExtraBundleLoads == 0, "nonexistent custom bundle file was loaded");
            Check(!LayoutEditorAssetBundleLifetime.CanLateSetupCustomPrefab(custom), "exhausted missing-bundle custom lost its pending LateSetup guard");
        });
        Cases.Add("deferred custom recovery loads existing extra UI bundle without changing declarations", delegate {
            var m = Manager(true); var declarations = m.stub.levelInfo.dependencies; var custom = Utensil("extra-ui");
            LayoutEditorCatalogApi.Existing.Add("extra-ui");
            Check(!RunCustomSetup(custom), "missing extra UI bundle reached synchronous Setup");
            Check(m.ExtraBundleLoads == 0 && custom.SetupCalls == 0, "custom prefix loaded bundle synchronously"); NoInit();
            EditorApplication.Tick(0); NoInit();
            Check(m.ExtraBundleLoads == 1 && m.Cache.ContainsKey("extra-ui"), "existing extra UI bundle not loaded by deferred recovery");
            Check(custom.SetupCalls == 1 && custom.LateCalls == 1, "extra-bundle custom was not restored");
            Check(object.ReferenceEquals(declarations, m.stub.levelInfo.dependencies) && declarations.Length == 1, "deferred extra load changed persisted declarations");
            EditorApplication.Tick(1);
            Check(m.ExtraBundleLoads == 1 && EditorApplication.Subscribers == 0, "settled extra bundle recovery repeated");
        });
        Cases.Add("deferred extra UI bundle load failure retries once", delegate {
            var m = Manager(true); var custom = Utensil("extra-ui"); LayoutEditorCatalogApi.Existing.Add("extra-ui");
            m.OnBundleLoad = delegate(string name) {
                if (m.ExtraBundleLoads == 1) throw new InvalidOperationException("transient extra bundle load");
                m.Cache[name] = new AssetBundle();
            };
            Check(!RunCustomSetup(custom), "fixture did not defer extra UI load");
            EditorApplication.Tick(0);
            Check(m.ExtraBundleLoads == 1 && custom.SetupCalls == 0 && custom.LateCalls == 0, "failed bundle load reached custom Setup/LateSetup");
            Check(EditorApplication.Subscribers == 1, "transient extra bundle failure discarded pending work");
            EditorApplication.Tick(0.6); NoInit();
            Check(m.ExtraBundleLoads == 2 && custom.SetupCalls == 1 && custom.LateCalls == 1, "extra bundle second attempt did not finish");
            Check(EditorApplication.Subscribers == 0 && LayoutEditorLog.Warnings.Count == 1, "successful extra bundle retry kept polling or duplicated warnings");
        });
        Cases.Add("native unconditional custom LateSetup waits for skipped Setup", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy;
            var cannon = new SetupCannon { Attached = new SetupCustomUtensilStub {
                ingredientContentUIPrefabSO = new PseudoPrefabSO { bundleName = "kitchen" } } };
            UnityEngine.Object.SceneObjects.Add(cannon);
            Check(!RunCustomSetup(cannon), "unsafe Cannon Setup was not deferred");
            Check(!RunCustomLateSetup(cannon) && cannon.LateCalls == 0, "unconditional native LateSetup reached uninitialized Cannon stub");
            NoInit(); EditorApplication.Tick(0); Completed();
            Check(cannon.SetupCalls == 1 && cannon.LateCalls == 1, "deferred Cannon Setup/LateSetup did not complete");
            Check(RunCustomLateSetup(cannon) && cannon.LateCalls == 2, "ready native Cannon LateSetup remains blocked");
        });
        Cases.Add("admitted native custom Setup body exception queues finalizer recovery and guards LateSetup", delegate {
            Manager(true);
            var cannon = new SetupCannon { name = "native failing cannon", Attached = new SetupCustomUtensilStub {
                ingredientContentUIPrefabSO = new PseudoPrefabSO { bundleName = "kitchen" } } };
            UnityEngine.Object.SceneObjects.Add(cannon);
            var original = new InvalidOperationException("native Setup body failed");
            cannon.OnSetup = delegate { if (cannon.SetupCalls == 1) throw original; };
            Exception observed = null;
            try { RunCustomSetup(cannon); } catch (Exception ex) { observed = ex; }
            Check(object.ReferenceEquals(observed, original), "Setup finalizer swallowed or replaced native exception");
            Check(cannon.SetupCalls == 1 && !RunCustomLateSetup(cannon) && cannon.LateCalls == 0,
                "admitted but failed Setup lost its pending LateSetup guard"); NoInit();
            EditorApplication.Tick(0); NoInit();
            Check(cannon.SetupCalls == 2 && cannon.LateCalls == 1 && EditorApplication.Subscribers == 0,
                "native finalizer failure did not recover through deferred Setup/LateSetup");
        });
        Cases.Add("custom Setup body failure inside native Init cannot disappear from pending snapshot", delegate {
            Manager(false);
            var cannon = new SetupCannon { name = "Init failing cannon", Attached = new SetupCustomUtensilStub {
                ingredientContentUIPrefabSO = new PseudoPrefabSO { bundleName = "kitchen" } } };
            UnityEngine.Object.SceneObjects.Add(cannon);
            var original = new InvalidOperationException("first native Init Setup failed");
            cannon.OnSetup = delegate { if (cannon.SetupCalls == 1) throw original; };
            Check(!RunCustomSetup(cannon), "fixture did not initially defer custom Setup");
            LayoutEditorPseudoReload.InitAction = delegate(PseudoPrefabManager manager) {
                MakeHealthy(manager);
                Exception observed = null;
                try { RunCustomSetup(cannon); } catch (Exception ex) { observed = ex; }
                Check(object.ReferenceEquals(observed, original), "native Init Setup error identity changed");
                Check(!RunCustomLateSetup(cannon) && cannon.LateCalls == 0, "native unconditional LateSetup ran after failed Init Setup");
            };
            EditorApplication.Tick(0); Completed();
            Check(cannon.SetupCalls == 2 && cannon.LateCalls == 1 && LayoutEditorPseudoReload.Inits == 1,
                "Setup finalizer failed to requeue object removed by native Init admission");
        });
        foreach (bool rebuild in new[] { false, true })
        {
            bool full = rebuild;
            Cases.Add("custom Setup exception retries after " + (full ? "full rebuild" : "pending-only pass"), delegate {
                Manager(!full); LayoutEditorPseudoReload.InitAction = MakeHealthy;
                var custom = Utensil("kitchen"); custom.name = "retry setup";
                custom.OnSetup = delegate { if (custom.SetupCalls == 1) throw new InvalidOperationException("transient Setup body"); };
                EditorApplication.isUpdating = !full;
                Check(!RunCustomSetup(custom), "fixture did not queue custom Setup"); EditorApplication.isUpdating = false;
                EditorApplication.Tick(0);
                Check(custom.SetupCalls == 1 && custom.LateCalls == 0 && EditorApplication.Subscribers == 1, "Setup failure discarded pending object or ran LateSetup");
                Check(LayoutEditorLog.Logs.FindAll(delegate(string log) { return log.Contains("recovery completed"); }).Count == 0, "recovery announced completion with failed Setup pending");
                EditorApplication.Tick(0.6);
                Check(custom.SetupCalls == 2 && custom.LateCalls == 1, "second Setup attempt did not restore object");
                Check(LayoutEditorPseudoReload.Inits == (full ? 1 : 0) && EditorApplication.Subscribers == 0, "Setup retry nested/repeated Init or did not settle");
                Check(LayoutEditorLog.Warnings.Count == 1, "transient Setup failure did not log exactly once");
            });
            Cases.Add("custom LateSetup exception retries after " + (full ? "full rebuild" : "pending-only pass"), delegate {
                Manager(!full); LayoutEditorPseudoReload.InitAction = MakeHealthy;
                var custom = Utensil("kitchen"); custom.name = "retry late";
                custom.OnLateSetup = delegate { if (custom.LateCalls == 1) throw new InvalidOperationException("transient LateSetup body"); };
                EditorApplication.isUpdating = !full;
                Check(!RunCustomSetup(custom), "fixture did not queue custom"); EditorApplication.isUpdating = false;
                EditorApplication.Tick(0);
                Check(custom.SetupCalls == 1 && custom.LateCalls == 1 && EditorApplication.Subscribers == 1, "LateSetup failure discarded pending object");
                Check(!LayoutEditorAssetBundleLifetime.CanLateSetupCustomPrefab(custom), "failed LateSetup no longer guarded while pending");
                EditorApplication.Tick(0.6);
                Check(custom.SetupCalls == 2 && custom.LateCalls == 2 && EditorApplication.Subscribers == 0, "LateSetup retry did not replay Setup then finish");
                Check(LayoutEditorPseudoReload.Inits == (full ? 1 : 0) && LayoutEditorLog.Warnings.Count == 1, "LateSetup retry repeated Init or warnings");
            });
        }
        Cases.Add("permanent custom Setup failure stops after two actual attempts and preserves LateSetup guard", delegate {
            Manager(true); var custom = Utensil("kitchen"); custom.name = "permanent setup";
            custom.OnSetup = delegate { throw new InvalidOperationException("permanent Setup body"); };
            EditorApplication.isUpdating = true; Check(!RunCustomSetup(custom), "fixture did not queue custom"); EditorApplication.isUpdating = false;
            EditorApplication.Tick(0); EditorApplication.Tick(0.6); NoInit();
            Check(custom.SetupCalls == 2 && custom.LateCalls == 0 && EditorApplication.Subscribers == 0, "permanent custom failure exceeded or lost two-attempt budget");
            Check(!LayoutEditorAssetBundleLifetime.CanLateSetupCustomPrefab(custom), "exhausted failed Setup lost pending LateSetup guard");
            EditorApplication.Tick(5);
            Check(custom.SetupCalls == 2 && LayoutEditorLog.Warnings.Count == 3, "permanent Setup retry did not stop or log exactly two failures plus stop");
        });
        foreach (bool stale in new[] { false, true })
        {
            bool empty = stale;
            Cases.Add("long import retains pending custom beyond deadline with " + (empty ? "empty" : "healthy") + " cache", delegate {
                Manager(!empty); LayoutEditorPseudoReload.InitAction = MakeHealthy; var custom = Utensil("kitchen");
                EditorApplication.isUpdating = true; Check(!RunCustomSetup(custom), "fixture did not defer import Setup");
                EditorApplication.Tick(16); EditorApplication.Tick(30); NoInit();
                Check(EditorApplication.Subscribers == 1 && custom.SetupCalls == 0 && custom.LateCalls == 0, "long import expired deferred custom work or touched preview");
                Check(LayoutEditorLog.Warnings.Count == 0, "guard wait consumed recovery attempts");
                EditorApplication.isUpdating = false; EditorApplication.Tick(0.6);
                Check(custom.SetupCalls == 1 && custom.LateCalls == 1 && EditorApplication.Subscribers == 0, "long-import pending work did not recover");
                Check(LayoutEditorPseudoReload.Inits == (empty ? 1 : 0), "long import changed actual Init budget");
            });
        }
        Cases.Add("fake-null wrappers differ from CLR null", delegate {
            var b = new AssetBundle { Destroyed = true };
            var manifest = new AssetBundleManifest { Destroyed = true };
            Check(b == null && manifest == null, "destroyed objects must compare Unity-null");
            Check((object)b != null && (object)manifest != null, "managed wrapper was lost");
            Check(!object.ReferenceEquals(b, null), "fake-null fixture is actually null");
            bool threw = false;
            try { manifest.GetAllDependencies("kitchen"); } catch (MissingReferenceException) { threw = true; }
            Check(threw, "destroyed manifest incorrectly permits native access");
        });
        Cases.Add("fresh and preloader-only caches need no cleanup but cannot reset", delegate {
            var m = Manager(false);
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) == null, "fresh cache rejected");
            Check(!ResetPrefix(Pseudo("kitchen")), "fresh cache allowed native reset without manifest");
            m.Cache.Add("kitchen", new AssetBundle());
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) == null, "preloaded partial cache rejected");
            Check(!LayoutEditorAssetBundleLifetime.ClearStaleState(m, m.stub.levelInfo.dependencies), "fresh cache cleared");
            Check(m.Cache.Count == 1 && m.editedMaterials.Count == 1, "fresh preload/materials changed");
            Check(!ResetPrefix(Pseudo("kitchen")), "preloader-only cache allowed native reset without manifest");
            NoInit(); NoPreviews();
        });
        Cases.Add("valid small manifest cache is a true no-op", delegate {
            var m = Manager(true); var cache = m.Cache; var manifest = m.Manifest;
            var bundle = cache["kitchen"]; var material = m.editedMaterials["old"];
            Check(LayoutEditorAssetBundleLifetime.HasManifest(m), "live manifest not detected");
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, new string[] { null, "", "kitchen" }) == null, "small cache rejected");
            Check(!LayoutEditorAssetBundleLifetime.ClearStaleState(m, m.stub.levelInfo.dependencies), "healthy cache cleared");
            Check(object.ReferenceEquals(m.Cache, cache) && object.ReferenceEquals(m.Manifest, manifest), "healthy cache replaced");
            Check(bundle.Unloads == 0 && object.ReferenceEquals(m.editedMaterials["old"], material), "healthy assets touched");
        });
        Cases.Add("destroyed manifest is cleared without native reads", delegate {
            var m = Manager(true); var dead = m.Manifest; dead.Destroyed = true;
            Check(!LayoutEditorAssetBundleLifetime.HasManifest(m), "fake-null manifest treated as live");
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) != null, "destroyed manifest accepted");
            Check(LayoutEditorAssetBundleLifetime.ClearStaleState(m, m.stub.levelInfo.dependencies), "destroyed manifest not cleared");
            Check(object.ReferenceEquals(m.Manifest, null) && dead.Reads == 0, "dead native manifest accessed or retained");
        });
        Cases.Add("destroyed and true-null bundles invalidate even fresh caches", delegate {
            foreach (bool destroyed in new bool[] { true, false })
            {
                var m = Manager(false); var dead = destroyed ? new AssetBundle { Destroyed = true } : null;
                m.Cache.Add("kitchen", dead);
                Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, null) != null, "null bundle accepted");
                Check(LayoutEditorAssetBundleLifetime.ClearStaleState(m, null), "null bundle not cleared");
                Check(m.Cache.Count == 0, "null bundle retained");
                if (destroyed) Check(dead.Unloads == 0, "destroyed bundle unloaded again");
            }
        });
        Cases.Add("missing Windows manifest bundle invalidates cache", delegate {
            var m = Manager(true); m.Cache.Remove("Windows");
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, null) != null, "manifest without owner accepted");
        });
        Cases.Add("missing direct dependency invalidates cache", delegate {
            var m = Manager(true); m.Cache.Remove("kitchen");
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) != null, "missing direct dependency accepted");
        });
        Cases.Add("missing indirect dependency invalidates complete direct set", delegate {
            var m = Manager(true);
            m.Manifest.Edges.Add("kitchen", new string[] { "shared" });
            m.Manifest.Edges.Add("shared", new string[] { "textures" });
            m.Cache.Add("shared", new AssetBundle());
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) != null, "second-hop dependency ignored");
            m.Cache.Add("textures", new AssetBundle());
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) == null, "complete transitive cache rejected");
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, null) == null, "null dependency list rejected");
        });
        Cases.Add("true-null dictionary is recreated and material state cleared", delegate {
            var m = Manager(true); m.Cache = null;
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, null) != null, "null dictionary accepted");
            Check(LayoutEditorAssetBundleLifetime.ClearStaleState(m, null), "null dictionary not repaired");
            Check(m.Cache != null && m.Cache.Count == 0, "dictionary not recreated");
            Check(object.ReferenceEquals(m.Manifest, null) && m.editedMaterials.Count == 0, "stale manifest/material state retained");
            Check(!LayoutEditorAssetBundleLifetime.ClearStaleState(m, null), "clearing fresh state is not idempotent");
        });
        Cases.Add("clear unloads each live bundle once including aliases", delegate {
            var m = Manager(true); var cache = m.Cache;
            var owner = cache["Windows"]; var shared = cache["kitchen"];
            var dead = new AssetBundle { Destroyed = true };
            cache.Add("alias", shared); cache.Add("dead", dead); cache.Add("null", null);
            Check(LayoutEditorAssetBundleLifetime.ClearStaleState(m, null), "stale cache not cleared");
            Check(owner.Unloads == 1 && shared.Unloads == 1 && dead.Unloads == 0, "unload duplicated or skipped");
            Check(owner.UnloadedAssets && shared.UnloadedAssets, "unload must release loaded assets");
            Check(object.ReferenceEquals(cache, m.Cache) && cache.Count == 0, "existing dictionary not cleared in place");
            Check(object.ReferenceEquals(m.Manifest, null) && m.editedMaterials.Count == 0, "manifest/material cache retained");
            Check(!LayoutEditorAssetBundleLifetime.ClearStaleState(m, null), "cleanup repeated");
        });
        Cases.Add("cleanup tolerates absent material cache", delegate {
            var m = Manager(true); m.editedMaterials = null; m.Manifest.Destroyed = true;
            Check(LayoutEditorAssetBundleLifetime.ClearStaleState(m, null), "null material cache blocks cleanup");
            Check(m.editedMaterials == null && m.Cache.Count == 0, "null material cache mishandled");
        });
        var guards = new Dictionary<string, Action<PseudoPrefabManager>>();
        guards.Add("play", delegate(PseudoPrefabManager m) { Application.isPlaying = true; });
        guards.Add("transition", delegate(PseudoPrefabManager m) { EditorApplication.isPlayingOrWillChangePlaymode = true; });
        guards.Add("compile", delegate(PseudoPrefabManager m) { EditorApplication.isCompiling = true; });
        guards.Add("import", delegate(PseudoPrefabManager m) { EditorApplication.isUpdating = true; });
        guards.Add("build", delegate(PseudoPrefabManager m) { BuildPipeline.isBuildingPlayer = true; });
        guards.Add("prepare", delegate(PseudoPrefabManager m) { m.prepareForBuilding = true; });
        guards.Add("export", delegate(PseudoPrefabManager m) { LayoutEditorPseudoReload.ExportBuildInProgress = true; });
        foreach (var guard in guards)
        {
            var set = guard.Value;
            Cases.Add("repair guard: " + guard.Key, delegate {
                var m = Manager(true); var live = m.Cache["kitchen"]; var manifest = m.Manifest;
                manifest.Destroyed = true; set(m);
                Check(!LayoutEditorAssetBundleLifetime.CanRepair(m), "unsafe repair allowed");
                Check(!LayoutEditorAssetBundleLifetime.ClearStaleState(m, m.stub.levelInfo.dependencies), "guarded cache mutated");
                Check(live.Unloads == 0 && m.Cache.Count == 2 && m.editedMaterials.Count == 1, "guard failed to preserve state");
                Check(object.ReferenceEquals(m.Manifest, manifest), "guard replaced manifest");
                Boot(); EditorApplication.Tick(0); NoInit();
                Check(LayoutEditorPseudoReload.Filters == 0, "unsafe recovery inspected dependencies");
            });
            if (guard.Key == "play") continue;
            foreach (string state in new string[] { "missing manifest", "empty dictionary", "healthy" })
            {
                string cacheState = state;
                Cases.Add("edit reset guard: " + guard.Key + " / " + state, delegate {
                    var m = Manager(true); var cache = m.Cache; var manifest = m.Manifest;
                    if (cacheState == "missing manifest") m.Manifest = null;
                    if (cacheState == "empty dictionary") cache.Clear();
                    var expectedManifest = m.Manifest; int count = cache.Count;
                    var live = count > 0 ? cache["kitchen"] : null;
                    set(m);
                    Check(!ResetPrefix(Pseudo("kitchen")), "edit guard allowed native reset: " + cacheState);
                    Check(EditorApplication.Subscribers == 1, "blocked reset did not queue exactly one recovery");
                    Check(!ResetPrefix(Pseudo("kitchen")), "repeated guarded reset allowed");
                    EditorApplication.Tick(0); NoInit(); NoPreviews();
                    Check(EditorApplication.Subscribers == 1, "guarded recovery lost or duplicated callback");
                    Check(LayoutEditorPseudoReload.Filters == 0 && manifest.Reads == 0,
                        "edit guard inspected dependencies or native manifest");
                    Check(object.ReferenceEquals(m.Cache, cache) && cache.Count == count
                        && object.ReferenceEquals(m.Manifest, expectedManifest), "guarded cache changed");
                    Check(m.editedMaterials.Count == 1 && (live == null || live.Unloads == 0),
                        "guarded assets or materials changed");
                });
            }
        }
        Cases.Add("play reset gate preserves native ownership without validating cache", delegate {
            Application.isPlaying = true;
            Check(LayoutEditorAssetBundleLifetime.CanResetChild(Pseudo("kitchen")), "play reset gate changed");
            var m = Manager(false);
            Check(LayoutEditorAssetBundleLifetime.CanResetChild(Pseudo("kitchen")), "play empty cache intercepted");
            m.Destroyed = true;
            Check(LayoutEditorAssetBundleLifetime.CanResetChild(Pseudo("kitchen")), "play destroyed manager intercepted");
            EditorApplication.Tick(0); NoInit(); NoPreviews();
            Check(LayoutEditorPseudoReload.Filters == 0, "play gate inspected dependencies");
        });
        foreach (bool destroyed in new bool[] { false, true })
        {
            bool dead = destroyed;
            Cases.Add("edit reset blocks " + (dead ? "destroyed" : "missing") + " manager", delegate {
                var m = dead ? Manager(true) : null;
                if (dead) m.Destroyed = true;
                Check(!LayoutEditorAssetBundleLifetime.CanRepair(m), "absent manager accepted for repair");
                Check(!ResetPrefix(Pseudo("kitchen")), "absent manager allowed native reset");
                EditorApplication.Tick(0); NoInit(); NoPreviews();
                Check(EditorApplication.Subscribers == 1, "temporarily absent manager loses recovery");
                Check(LayoutEditorPseudoReload.Filters == 0, "absent manager inspected dependencies");
            });
        }
        Cases.Add("native loader reflection invokes exactly once", delegate {
            var m = Manager(false); int calls = 0;
            m.OnLoad = delegate { calls++; MakeHealthy(m); };
            LayoutEditorAssetBundleLifetime.EnsureBundlesLoaded(m);
            Check(calls == 1 && m.Loads == 1 && LayoutEditorAssetBundleLifetime.HasManifest(m), "native loader not invoked");
        });
        Cases.Add("DLC11 preload ignores unrelated, absent, destroyed and variant bundles", delegate {
            var m = Manager(true);
            AfterNativeLoad(m);
            Check(m.Cache.Count == 2 && m.Cache["kitchen"].Lookups == 0, "unrelated bundle touched");
            m.Cache["bundle428"] = new AssetBundle { Destroyed = true };
            AfterNativeLoad(m);
            var variant = m.Cache["bundle428"] = new AssetBundle { AssetPath = "different.fbx" };
            AfterNativeLoad(m);
            Check(variant.AssetLoads == 0 && LayoutEditorLog.Warnings.Count == 0, "unavailable model accessed");
            Check(m.ExtraBundleLoads == 0 && m.Loads == 0, "preload caused bundle loading");
            NoInit();
        });
        Cases.Add("DLC11 preload uses the original model once per live bundle in Edit and Play", delegate {
            var m = Manager(true);
            var first = m.Cache["bundle428"] = new AssetBundle { AssetPath = SaladModel, Model = new GameObject() };
            AfterNativeLoad(m); AfterNativeLoad(m);
            Check(first.AssetLoads == 1, "missing or duplicate model load on repeated Init");
            first.Model.Destroyed = true;
            first.Model = new GameObject();
            AfterNativeLoad(m);
            Check(first.AssetLoads == 2, "destroyed model was still treated as ready");
            first.Unload(true);
            Application.isPlaying = true;
            var second = m.Cache["bundle428"] = new AssetBundle { AssetPath = SaladModel, Model = new GameObject() };
            AfterNativeLoad(m); AfterNativeLoad(m);
            Check(second.AssetLoads == 1 && second.Unloads == 0, "replacement bundle skipped or reloaded");
            Check(m.ExtraBundleLoads == 0 && m.Loads == 0, "preload opened another bundle");
            NoInit();
        });
        Cases.Add("DLC11 preload failures do not abort Init or mark a missing model ready", delegate {
            var m = Manager(true);
            var bundle = m.Cache["bundle428"] = new AssetBundle { AssetPath = SaladModel, FailLoad = true };
            AfterNativeLoad(m);
            Check(LayoutEditorLog.Warnings.Count == 1, "preload failure not reported");
            bundle.FailLoad = false;
            AfterNativeLoad(m);
            bundle.Model = new GameObject();
            AfterNativeLoad(m); AfterNativeLoad(m);
            Check(bundle.AssetLoads == 3 && bundle.Unloads == 0, "failed or null preload poisoned the cache");
            NoInit();
        });
        Cases.Add("ResetChild defers through installed prefix without nested Init", delegate {
            var m = Manager(false); var pseudo = Pseudo("kitchen");
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            Check(!ResetPrefix(pseudo), "unsafe ResetChild was not suppressed");
            NoInit(); Check(LayoutEditorPseudoReload.CustomResets == 0, "custom reset ran before recovery");
            Check(EditorApplication.Subscribers == 1, "deferred recovery not queued exactly once");
            Check(!ResetPrefix(pseudo), "repeated unsafe reset allowed"); NoInit();
            Check(EditorApplication.Subscribers == 1, "duplicate update callbacks");
            EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1, "deferred Init missing"); Completed();
            Check(ResetPrefix(pseudo), "healthy ResetChild remains suppressed");
            Check(LayoutEditorPseudoReload.CustomResets == 1, "healthy custom reset path skipped");
            Check(LayoutEditorAssetBundleLifetime.HasManifest(m), "recovery did not install manifest");
        });
        Cases.Add("healthy reset preserves normal and custom paths without reinit", delegate {
            Manager(true); var pseudo = Pseudo("kitchen");
            Check(ResetPrefix(pseudo), "normal native reset suppressed");
            LayoutEditorPseudoReload.CustomHandled = true;
            Check(!ResetPrefix(pseudo), "custom handled reset still invokes native path");
            NoInit(); EditorApplication.Tick(0); NoInit();
            Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPushablePotPreview.Arms == 0, "healthy previews rebuilt");
        });
        Cases.Add("material replacement override is guarded by its own installed prefix", delegate {
            Manager(false);
            var pseudo = new PseudoPrefabReplaceMaterial { Attached = new PseudoPrefabStub {
                pseudoPrefabSO = new PseudoPrefabSO { bundleName = "kitchen" } } };
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            Check(!ResetPrefix(pseudo), "unsafe material replacement override was not suppressed"); NoInit();
            Check(HarmonyLib.Harmony.Prefixes.ContainsKey("PseudoPrefab.ResetChild"), "base reset patch lost");
            Check(HarmonyLib.Harmony.Prefixes.ContainsKey("PseudoPrefabManager.Init"), "manager Init patch lost");
            Check(LayoutEditorPseudoReload.CustomResets == 0, "override reached custom reset while unsafe");
            EditorApplication.Tick(0); Completed();
            Check(ResetPrefix(pseudo), "healthy material replacement override suppressed");
            Check(LayoutEditorPseudoReload.Inits == 1, "override recovery initialized more than once");
        });
        Cases.Add("ResetChild validates the requested bundle", delegate {
            Manager(true);
            Check(!LayoutEditorAssetBundleLifetime.CanResetChild(Pseudo("missing")), "missing preview bundle allowed");
            NoInit();
            Check(EditorApplication.Subscribers == 1, "missing bundle did not queue recovery");
        });
        Cases.Add("asset-backed and stubless reset do not demand a bundle", delegate {
            Manager(true);
            var pseudo = Pseudo("unbuilt-local");
            ((PseudoPrefabStub)pseudo.Attached).pseudoPrefabSO.asset = new UnityEngine.Object();
            Check(LayoutEditorAssetBundleLifetime.CanResetChild(pseudo), "local direct asset incorrectly demands bundle");
            Check(LayoutEditorAssetBundleLifetime.CanResetChild(new PseudoPrefab()), "stubless preview rejected"); NoInit();
        });
        foreach (string state in new string[] { "missing manifest", "destroyed manifest", "empty dictionary", "missing bundle", "healthy" })
        {
            string cacheState = state;
            Cases.Add("CallingOriginalInit reset validates cache: " + state, delegate {
                var m = Manager(true);
                if (cacheState == "missing manifest") m.Manifest = null;
                if (cacheState == "destroyed manifest") m.Manifest.Destroyed = true;
                if (cacheState == "empty dictionary") m.Cache.Clear();
                if (cacheState == "missing bundle") m.Cache.Remove("kitchen");
                Boot(); EditorApplication.Mode(PlayModeStateChange.ExitingEditMode);
                LayoutEditorPseudoReload.CallingOriginalInit = true;
                bool healthy = cacheState == "healthy";
                Check(ResetPrefix(Pseudo("kitchen")) == healthy, "native Init reset ignored cache readiness");
                Check(EditorApplication.Subscribers == (healthy ? 0 : 1), "native Init reset queued wrong recovery");
                EditorApplication.Tick(0); NoInit();
                Check(LayoutEditorPseudoReload.CustomResets == (healthy ? 1 : 0), "unsafe native Init reached custom path");
                Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPushablePotPreview.Arms == 0,
                    "native Init reset synchronously rebuilt previews");
            });
        }
        Cases.Add("domain-load recovery waits for scene info then succeeds", delegate {
            var m = Manager(false); var stub = m.stub; m.stub = null; stub.levelInfo = null;
            Boot(); Check(EditorApplication.Subscribers == 1, "domain load did not schedule recovery");
            EditorApplication.Tick(0); NoInit();
            Check(object.ReferenceEquals(m.stub, stub), "manager component stub not adopted");
            Check(EditorApplication.Subscribers == 1, "missing info discarded recovery");
            stub.levelInfo = new LevelInfoSO { dependencies = new string[] { "kitchen" } };
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 1, "restored scene did not recover"); Completed();
        });
        Cases.Add("recovery uses filtered dependencies without mutating persisted list", delegate {
            var m = Manager(true); var persisted = new string[] { "kitchen", "unbuilt-local" };
            m.stub.levelInfo.dependencies = persisted;
            LayoutEditorPseudoReload.Filtered = new string[] { "kitchen" };
            Boot(); EditorApplication.Tick(0); NoInit();
            Check(LayoutEditorPseudoReload.Filters == 1, "preview dependency filter not called");
            Check(object.ReferenceEquals(LayoutEditorPseudoReload.FilterManager, m)
                && object.ReferenceEquals(LayoutEditorPseudoReload.FilterInfo, m.stub.levelInfo), "filter used wrong context");
            Check(object.ReferenceEquals(m.stub.levelInfo.dependencies, persisted) && persisted.Length == 2, "persisted dependency list mutated");
            Check(EditorApplication.Subscribers == 0, "healthy filtered cache recovery did not settle");
        });
        Cases.Add("filtered dependency absent from cache still triggers recovery", delegate {
            var m = Manager(true); m.Cache.Remove("kitchen");
            LayoutEditorPseudoReload.Filtered = new string[] { "kitchen" };
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Filters >= 1 && LayoutEditorPseudoReload.Inits == 1, "filtered required dependency ignored"); Completed();
        });
        Cases.Add("post-init validation uses preview filter rather than persisted dependencies", delegate {
            var m = Manager(false); var persisted = new string[] { "kitchen", "unbuilt-local" };
            m.stub.levelInfo.dependencies = persisted;
            LayoutEditorPseudoReload.Filtered = new string[] { "kitchen" };
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1, "filtered recovery failed"); Completed();
            Check(object.ReferenceEquals(m.stub.levelInfo.dependencies, persisted), "post-init recovery changed persisted dependencies");
            Check(!m.Cache.ContainsKey("unbuilt-local"), "fixture unexpectedly loaded unbuilt dependency");
            EditorApplication.Tick(1);
            Check(LayoutEditorPseudoReload.Inits == 1, "persisted-only dependency caused redundant retry");
        });
        Cases.Add("partial Init with live manifest must retry missing dependencies", delegate {
            Manager(false);
            LayoutEditorPseudoReload.InitAction = delegate(PseudoPrefabManager m) {
                MakeHealthy(m);
                if (LayoutEditorPseudoReload.Inits == 1) m.Cache.Remove("kitchen");
            };
            Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1 && EditorApplication.Subscribers == 1, "live manifest hid incomplete recovery");
            Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPushablePotPreview.Arms == 0, "partial cache rebuilt previews");
            EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 2, "incomplete cache did not retry"); Completed();
        });
        Cases.Add("recovery succeeds on second deferred attempt", delegate {
            Manager(false); var pseudo = Pseudo("kitchen");
            LayoutEditorPseudoReload.InitAction = delegate(PseudoPrefabManager m) {
                Check(!ResetPrefix(pseudo), "recovering Init allowed reset before populating cache");
                Check(LayoutEditorPseudoReload.CustomResets == 0, "recovering Init reached custom reset before loading");
                if (LayoutEditorPseudoReload.Inits == 2)
                {
                    MakeHealthy(m);
                    Check(ResetPrefix(pseudo), "recovering Init blocked reset after populating cache");
                    Check(LayoutEditorPseudoReload.CustomResets == 1, "ready recovery skipped custom reset path");
                }
            };
            Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1 && EditorApplication.Subscribers == 1, "first failure did not retain retry");
            Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPseudoReload.Materials == 0, "failed Init repaired previews prematurely");
            EditorApplication.Tick(0.1); Check(LayoutEditorPseudoReload.Inits == 1, "retry not deferred/throttled");
            EditorApplication.Tick(0.5);
            Check(LayoutEditorPseudoReload.Inits == 2, "second attempt missing"); Completed();
        });
        Cases.Add("repeated ResetChild cannot replenish two-attempt retry budget", delegate {
            Manager(false); var pseudo = Pseudo("kitchen"); Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1, "first attempt missing");
            for (int i = 0; i < 5; i++) Check(!LayoutEditorAssetBundleLifetime.CanResetChild(pseudo), "unsafe reset allowed during retry");
            Check(EditorApplication.Subscribers == 1, "repeated reset duplicated recovery");
            EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 2 && EditorApplication.Subscribers == 0, "retry budget reset or not stopped at two");
            Check(LayoutEditorLog.Warnings.Count == 1, "exhausted recovery did not warn once");
            EditorApplication.Tick(1); Check(LayoutEditorPseudoReload.Inits == 2, "third automatic attempt ran");
            for (int i = 0; i < 5; i++)
            {
                Check(!LayoutEditorAssetBundleLifetime.CanResetChild(pseudo), "exhausted recovery allows unsafe reset");
                Check(EditorApplication.Subscribers == 0, "ResetChild rearmed exhausted recovery");
                EditorApplication.Tick(0.6);
            }
            EditorApplication.Tick(16);
            Check(!LayoutEditorAssetBundleLifetime.CanResetChild(pseudo), "expired exhausted recovery allows unsafe reset");
            Check(EditorApplication.Subscribers == 0, "deadline expiry replenished exhausted retry budget");
            EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 2 && LayoutEditorLog.Warnings.Count == 1, "exhausted recovery retried or warned again");
            Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPseudoReload.Materials == 0, "failed recovery changed previews");
        });
        Cases.Add("new edit entry grants a fresh two-attempt budget before old deadline", delegate {
            Manager(false); Boot(); EditorApplication.Tick(0); EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 2 && EditorApplication.Subscribers == 0, "initial budget not exhausted");
            LayoutEditorPseudoReload.InitAction = delegate(PseudoPrefabManager m) {
                if (LayoutEditorPseudoReload.Inits == 4) MakeHealthy(m);
            };
            EditorApplication.Mode(PlayModeStateChange.EnteredEditMode);
            Check(EditorApplication.Subscribers == 1, "edit entry did not restart exhausted recovery");
            EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 3 && EditorApplication.Subscribers == 1, "new edit entry did not reset retry/check window");
            EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 4, "new edit entry did not grant second fresh attempt"); Completed();
            Check(LayoutEditorLog.Warnings.Count == 1, "fresh successful recovery emitted another exhaustion warning");
        });
        Cases.Add("direct stale cleanup preserves deferred rebuild after SafeInit repairs cache", delegate {
            var m = Manager(true); Boot(); EditorApplication.Tick(0); NoInit();
            Check(EditorApplication.Subscribers == 0, "initial healthy recovery did not settle");
            LayoutEditorPseudoReload.Materials = 0; LayoutEditorPseudoReload.Switches = 0;
            m.Manifest.Destroyed = true;
            Check(LayoutEditorAssetBundleLifetime.ClearStaleState(m, m.stub.levelInfo.dependencies), "direct stale cleanup failed");
            Check(EditorApplication.Subscribers == 1, "direct stale cleanup did not schedule recovery");
            Check(LayoutEditorPseudoReload.Children == 0, "cleanup rebuilt previews synchronously");
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            LayoutEditorPseudoReload.SafeInit(m);
            Check(LayoutEditorAssetBundleLifetime.InvalidStateReason(m, m.stub.levelInfo.dependencies) == null
                && LayoutEditorAssetBundleLifetime.HasManifest(m), "SafeInit boundary did not repair cache");
            Check(LayoutEditorPseudoReload.Children == 0, "previews rebuilt before deferred update");
            EditorApplication.Tick(0.6); Completed();
            Check(LayoutEditorPseudoReload.Inits == 1, "valid cache unnecessarily reinitialized during deferred rebuild");
            EditorApplication.Mode(PlayModeStateChange.EnteredEditMode); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Children == 1 && LayoutEditorPushablePotPreview.Arms == 1, "pending rebuild not consumed exactly once");
        });
        Cases.Add("rebuild runs LateSetup after all replacements and isolates each object failure", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy;
            var trace = new List<string>();
            var retired = new PseudoPrefab(); UnityEngine.Object.SceneObjects.Add(retired);
            var bad = new PseudoPrefab { name = "broken-normal" };
            var linked = new PseudoPrefabReplaceMaterial { name = "linked-normal" };
            var badCustom = new SetupCustomPrefab { name = "broken-custom" };
            var linkedCustom = new SetupCustomPrefab { name = "linked-custom" };
            UnityEngine.Object normalTarget = retired, customTarget = retired;
            int replacements = 0;
            Action verifyLinks = delegate {
                Check(replacements == 3 && LayoutEditorPseudoReload.Children == 1, "LateSetup ran before every replacement completed");
                Check(object.ReferenceEquals(normalTarget, linked) && object.ReferenceEquals(customTarget, linkedCustom), "LateSetup saw stale cross-object targets");
                Check(LayoutEditorPushablePotPreview.Arms == 0, "pot preview armed before LateSetup finished");
            };
            bad.OnLateSetup = delegate {
                verifyLinks(); trace.Add("late:broken-normal"); throw new InvalidOperationException("normal fixture failure");
            };
            linked.OnLateSetup = delegate { verifyLinks(); trace.Add("late:linked-normal"); };
            badCustom.OnLateSetup = delegate {
                if (badCustom.LateCalls == 1) { verifyLinks(); trace.Add("late:broken-custom"); throw new InvalidOperationException("custom fixture failure"); }
                trace.Add("retry:broken-custom");
            };
            linkedCustom.OnLateSetup = delegate { verifyLinks(); trace.Add("late:linked-custom"); };
            LayoutEditorPseudoReload.RepairAction = delegate {
                retired.Destroyed = true;
                UnityEngine.Object.SceneObjects.Add(bad); UnityEngine.Object.SceneObjects.Add(linked);
                normalTarget = linked; replacements++; trace.Add("replace:normal");
                UnityEngine.Object.SceneObjects.Add(badCustom); replacements++; trace.Add("replace:broken-custom");
                UnityEngine.Object.SceneObjects.Add(linkedCustom);
                customTarget = linkedCustom; replacements++; trace.Add("replace:linked-custom");
            };
            Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Children == 1 && LayoutEditorPushablePotPreview.Arms == 1,
                "rebuild or pot preview pass missing");
            Check(EditorApplication.Subscribers == 1, "failed custom LateSetup did not retain deferred recovery");
            Check(string.Join(",", trace.ToArray()) == "replace:normal,replace:broken-custom,replace:linked-custom,late:broken-normal,late:linked-normal,late:broken-custom,late:linked-custom",
                "LateSetup ordering or failure isolation changed");
            Check(retired.LateCalls == 0 && bad.LateCalls == 1 && linked.LateCalls == 1
                && badCustom.LateCalls == 1 && linkedCustom.LateCalls == 1, "LateSetup missed or repeated replacement objects");
            Check(LayoutEditorLog.Warnings.Count == 2, "per-object failures not independently reported");
            Check(LayoutEditorLog.Warnings[0].Contains("broken-normal") && LayoutEditorLog.Warnings[1].Contains("broken-custom"),
                "LateSetup warnings lack failing object identity");
            EditorApplication.Tick(1);
            Check(linked.LateCalls == 1 && linkedCustom.LateCalls == 1, "completed LateSetup repeated");
            Check(badCustom.SetupCalls == 1 && badCustom.LateCalls == 2 && EditorApplication.Subscribers == 0,
                "failed custom LateSetup did not retry its Setup before finishing");
        });
        Cases.Add("play transitions cancel and edit entry reschedules recovery", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy; Boot();
            foreach (var state in new PlayModeStateChange[] { PlayModeStateChange.ExitingEditMode,
                PlayModeStateChange.EnteredPlayMode, PlayModeStateChange.ExitingPlayMode })
            {
                EditorApplication.Mode(state);
                Check(EditorApplication.Subscribers == 0, "non-edit transition left recovery running");
                EditorApplication.Tick(0.6); NoInit();
                EditorApplication.Mode(PlayModeStateChange.EnteredEditMode);
                Check(EditorApplication.Subscribers == 1, "edit entry failed to queue recovery");
            }
            EditorApplication.Tick(0.6); Check(LayoutEditorPseudoReload.Inits == 1, "edit return did not recover"); Completed();
        });
        foreach (bool importing in new bool[] { false, true })
        {
            bool import = importing;
            Cases.Add("transient " + (import ? "import" : "compile") + " guard recovers before reset", delegate {
                var m = Manager(false); var pseudo = Pseudo("kitchen");
                LayoutEditorPseudoReload.InitAction = delegate(PseudoPrefabManager manager) {
                    LayoutEditorPseudoReload.CallingOriginalInit = true;
                    try
                    {
                        Check(!ResetPrefix(pseudo), "original recovery Init allowed reset before loading");
                        MakeHealthy(manager);
                        Check(ResetPrefix(pseudo), "original recovery Init blocked healthy children");
                    }
                    finally { LayoutEditorPseudoReload.CallingOriginalInit = false; }
                };
                EditorApplication.isCompiling = !import; EditorApplication.isUpdating = import;
                Check(!ResetPrefix(pseudo), "transient guard allowed empty-cache reset");
                EditorApplication.Tick(0); NoInit(); NoPreviews();
                Check(EditorApplication.Subscribers == 1, "transient guard discarded recovery");
                EditorApplication.isCompiling = false; EditorApplication.isUpdating = false;
                EditorApplication.Tick(0.6);
                Check(LayoutEditorPseudoReload.Inits == 1, "recovery lost after transient guard cleared"); Completed();
                Check(LayoutEditorAssetBundleLifetime.HasManifest(m) && ResetPrefix(pseudo), "recovered reset failed");
                Check(LayoutEditorPseudoReload.CustomResets == 2, "ready Init/final reset paths missing");
            });
        }
        Cases.Add("CallingOriginalInit postpones recovery without spending attempts", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy;
            LayoutEditorPseudoReload.CallingOriginalInit = true; Boot();
            EditorApplication.Tick(0); EditorApplication.Tick(0.6); EditorApplication.Tick(0.6); NoInit();
            LayoutEditorPseudoReload.CallingOriginalInit = false; EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 1, "guard consumed retry budget"); Completed();
        });
        Cases.Add("healthy edit-mode recovery never reinitializes or rebuilds children", delegate {
            var m = Manager(true); var bundle = m.Cache["kitchen"]; Boot(); EditorApplication.Tick(0); NoInit();
            Check(LayoutEditorPseudoReload.Children == 0 && LayoutEditorPushablePotPreview.Arms == 0, "normal recovery rebuilt previews");
            Check(LayoutEditorPseudoReload.Materials == 1 && LayoutEditorPseudoReload.Switches == 1, "normal light repairs missing");
            Check(bundle.Unloads == 0 && m.editedMaterials.Count == 1, "healthy cache changed");
            Check(EditorApplication.Subscribers == 0, "normal recovery did not unsubscribe");
            EditorApplication.Tick(1); NoInit();
            Check(LayoutEditorPseudoReload.Materials == 1, "settled recovery still polling");
        });
        Cases.Add("recovery deadline expires and a later edit entry can retry", delegate {
            PseudoPrefabManager.Instance = null; Boot(); EditorApplication.Tick(16);
            Check(EditorApplication.Subscribers == 0, "expired recovery still polling"); NoInit();
            Manager(false); LayoutEditorPseudoReload.InitAction = MakeHealthy;
            EditorApplication.Mode(PlayModeStateChange.EnteredEditMode); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1, "new recovery window did not start"); Completed();
        });
        Cases.Add("unexpected recovery exception stops callbacks and permits later recovery", delegate {
            Manager(false); LayoutEditorPseudoReload.InitAction = delegate(PseudoPrefabManager m) { throw new InvalidOperationException("fixture failure"); };
            Boot(); EditorApplication.Tick(0);
            Check(LayoutEditorPseudoReload.Inits == 1 && EditorApplication.Subscribers == 0, "exception leaves recovery spinning");
            Check(LayoutEditorLog.Warnings.Count == 1, "exception not reported");
            LayoutEditorPseudoReload.InitAction = MakeHealthy;
            EditorApplication.Mode(PlayModeStateChange.EnteredEditMode); EditorApplication.Tick(0.6);
            Check(LayoutEditorPseudoReload.Inits == 2, "recovering flag was not released"); Completed();
        });
        Cases.Add("shared host leaves non-level manager and previews alone", delegate {
            var map = new PseudoPrefabManagerBase();
            map.Cache.Add("map", new AssetBundle());
            PseudoPrefabManagerBase.Instance = map;
            Check(LayoutEditorManagerCompat.Current == null && LayoutEditorManagerCompat.OtherManagerActive, "non-level singleton");
            AfterNativeLoad(map);
            Check(EditorUtility.Scans == 0, "non-level scene scanned");
            Check(ResetPrefix(Pseudo("map")), "non-level ResetChild blocked");
            var custom = Utensil("map");
            Check(RunCustomSetup(custom) && RunCustomLateSetup(custom), "non-level setup blocked");
            NoInit();
        });
        Cases.Add("preload and host Init share a dependency scan only during the same refresh", delegate {
            var m = Manager(true);
            m.gameObject.scene.isLoaded = true;
            LayoutEditorPseudoReload.CallingOriginalInit = true;
            AfterNativeLoad(m); AfterNativeLoad(m);
            Check(EditorUtility.Scans == 1, "preload and original Init scanned dependencies twice");
            LayoutEditorDependencyRepair.EndInit();
            AfterNativeLoad(m);
            Check(EditorUtility.Scans == 2, "dependency scan lost on next refresh");
            LayoutEditorDependencyRepair.EndInit();
            LayoutEditorPseudoReload.CallingOriginalInit = false;
        });
        Cases.Add("Init prefix allows play and exactly one explicit host Init per attempt", delegate {
            var m = Manager(false);
            RuntimeHelpers.RunClassConstructor(typeof(LayoutEditorDependencyRepair).TypeHandle);
            var prefix = HarmonyLib.Harmony.Prefixes["PseudoPrefabManager.Init"];
            Application.isPlaying = true;
            Check((bool)prefix.Invoke(null, new object[] { m }), "play Init intercepted"); NoInit();
            Application.isPlaying = false; LayoutEditorPseudoReload.CallingOriginalInit = true;
            Check(!(bool)prefix.Invoke(null, new object[] { m }), "preload allowed nested Init");
            int entered = 0;
            m.InitBody = delegate {
                Check((bool)prefix.Invoke(null, new object[] { m }), "explicit original Init suppressed");
                entered++;
                Check(!(bool)prefix.Invoke(null, new object[] { m }), "recursive Init allowed during Setup");
            };
            LayoutEditorDependencyRepair.RunOriginalInit(m);
            LayoutEditorDependencyRepair.RunOriginalInit(m);
            Check(entered == 2, "explicit retry suppressed");
            Check(!(bool)prefix.Invoke(null, new object[] { m }), "original Init permission leaked"); NoInit();
            LayoutEditorPseudoReload.CallingOriginalInit = false;
            Check(!(bool)prefix.Invoke(null, new object[] { m }), "edit Init not intercepted");
            Check(LayoutEditorPseudoReload.Inits == 1, "edit Init not routed through SafeInit");
        });
    }
    public static int Main(string[] args)
    {
        Register();
        if (args.Length == 1 && args[0] == "--list")
        { foreach (string name in Cases.Keys) Console.WriteLine(name); return 0; }
        if (args.Length != 1 || !Cases.ContainsKey(args[0])) return 2;
        try
        {
            Cases[args[0]]();
            Console.WriteLine("PASS: " + args[0]);
            Console.WriteLine("ASSERTIONS: " + assertions);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("FAIL: " + args[0] + "\n" + ex); return 1; }
    }
}
'''


def run(command, directory, env, timeout=120):
    result = subprocess.run(command, cwd=directory, env=env, text=True,
                            capture_output=True, timeout=timeout)
    if result.returncode:
        raise RuntimeError("Command failed: " + " ".join(map(str, command)) + "\n"
                           + result.stdout + result.stderr)
    return result.stdout


def main():
    require(shutil.which("dotnet") is not None, "dotnet SDK 8 required")
    require(TEMP_PARENT.is_dir(), "Approved temporary directory is missing: " + str(TEMP_PARENT))
    require(TEMP_PARENT != ROOT and ROOT not in TEMP_PARENT.parents, "Temporary projects must stay outside repo")
    # Capture once so contracts and compilation describe the same revision, then
    # reject concurrent source drift instead of reporting stale passing checks.
    snapshots = {name: (EDITOR / name).read_bytes() for name in SOURCES}
    sources = {name: data.decode("utf-8-sig") for name, data in snapshots.items()}
    contracts = source_contracts(sources)
    with tempfile.TemporaryDirectory(prefix="preview-bundle-lifetime-", dir=TEMP_PARENT) as temp:
        directory = Path(temp)
        (directory / "NuGet.Config").write_text(
            '<configuration><packageSources><clear /></packageSources></configuration>', encoding="utf-8")
        (directory / "Checks.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion>'
            '<GenerateAssemblyInfo>false</GenerateAssemblyInfo><EnableNETAnalyzers>false</EnableNETAnalyzers>'
            '<NuGetAudit>false</NuGetAudit><RestoreIgnoreFailedSources>false</RestoreIgnoreFailedSources>'
            '</PropertyGroup></Project>', encoding="utf-8")
        (directory / "Program.cs").write_text(DOUBLES + TESTS, encoding="utf-8")
        for name in SOURCES[:-1]:
            (directory / name).write_bytes(snapshots[name])
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
                   DOTNET_NOLOGO="1", DOTNET_CLI_HOME=str(directory / "sdk-home"),
                   TMPDIR=str(directory), PYTHONDONTWRITEBYTECODE="1")
        run(["dotnet", "build", str(directory / "Checks.csproj"), "--verbosity", "quiet",
             "--disable-build-servers"], directory, env)
        executable = directory / "bin/Debug/net8.0/Checks.dll"
        scenarios = run(["dotnet", str(executable), "--list"], directory, env).splitlines()
        require(len(scenarios) >= 30 and len(set(scenarios)) == len(scenarios), "Missing or duplicate scenarios")
        assertions = 0
        failures = []
        for scenario in scenarios:
            try:
                output = run(["dotnet", str(executable), scenario], directory, env, timeout=30)
                match = re.search(r"^ASSERTIONS: (\d+)$", output, re.MULTILINE)
                require(match is not None, "Missing assertion count: " + scenario)
                assertions += int(match.group(1))
                print("PASS: " + scenario, flush=True)
            except (AssertionError, RuntimeError, subprocess.TimeoutExpired) as error:
                failures.append(str(error))
                print(str(error), flush=True)
        changed = [name for name in SOURCES if (EDITOR / name).read_bytes() != snapshots[name]]
        require(not changed, "Production sources changed during checks; rerun against latest: " + ", ".join(changed))
        require(not failures, str(len(failures)) + " behavioral scenario(s) failed")
    digest = hashlib.sha256(snapshots[SOURCES[0]]).hexdigest()[:12]
    print("RESULT: " + str(len(scenarios)) + " behavioral scenarios, " + str(assertions)
          + " assertions, " + str(contracts) + " source contracts; C#4/net8; helper SHA256 " + digest, flush=True)
    print("LIMIT: Unity fake-null/editor events and manager loader are doubles; Harmony prefixes are invoked "
          "directly, not patched. SafeInit ordering is source checked; its execution and the real dependency "
          "filter, native bundle loading, Unity 2017/net35 compatibility, scene restoration, atlas rendering "
          "and domain reload timing require Unity validation. No scenes mutated or HTTP calls made.", flush=True)


if __name__ == "__main__":
    main()
