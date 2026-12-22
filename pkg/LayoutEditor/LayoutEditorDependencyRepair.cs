using System;
using System.Reflection;
using HarmonyLib;
using LevelEditor;
using UnityEditor;
using UnityEngine;

// Install before scene restoration, including the first OnEnable and later Start calls.
[InitializeOnLoad]
static class LayoutEditorDependencyRepair
{
    static LayoutEditorDependencyRepair()
    {
        try
        {
            var harmony = new Harmony("oc2.layouteditor.previewinit");
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            harmony.Patch(typeof(PseudoPrefabManager).GetMethod("Init"),
                prefix: new HarmonyMethod(typeof(LayoutEditorDependencyRepair).GetMethod("InitPrefix", flags)));
            harmony.Patch(LayoutEditorManagerCompat.EnsureBundles,
                postfix: new HarmonyMethod(typeof(LayoutEditorDependencyRepair).GetMethod("LoadSharedBundlesPostfix", flags)));
            harmony.Patch(typeof(PseudoPrefab).GetMethod("ResetChild"),
                prefix: new HarmonyMethod(typeof(LayoutEditorDependencyRepair).GetMethod("ResetChildPrefix", flags)));
            harmony.Patch(typeof(PseudoPrefabReplaceMaterial).GetMethod("ResetChild"),
                prefix: new HarmonyMethod(typeof(LayoutEditorDependencyRepair).GetMethod("ResetChildPrefix", flags)));
            // Guard each override: skipping only base.Setup does not stop the
            // derived method from loading its UI/effect bundles afterwards.
            foreach (var type in typeof(SetupCustomPrefab).Assembly.GetTypes())
            {
                if (type == typeof(SetupCustomPrefab) || !typeof(SetupCustomPrefab).IsAssignableFrom(type)) continue;
                var setup = type.GetMethod("Setup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly,
                    null, Type.EmptyTypes, null);
                if (setup != null && !setup.IsAbstract)
                    harmony.Patch(setup, prefix: new HarmonyMethod(
                        typeof(LayoutEditorDependencyRepair).GetMethod("CustomSetupPrefix", flags)),
                        finalizer: new HarmonyMethod(typeof(LayoutEditorDependencyRepair).GetMethod("CustomSetupFinalizer", flags)));
                var late = type.GetMethod("LateSetup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly,
                    null, Type.EmptyTypes, null);
                if (late != null && !late.IsAbstract)
                    harmony.Patch(late, prefix: new HarmonyMethod(
                        typeof(LayoutEditorDependencyRepair).GetMethod("CustomLateSetupPrefix", flags)));
            }
            Debug.Log("[preview-init] Installed Init, ResetChild and custom Setup guards (OnEnable/Start)");
        }
        catch (Exception ex)
        {
            Debug.LogError("[preview-init] Guard installation failed: " + ex);
        }
    }

    // 只允许 SafeInit 显式调用一次宿主方法，不把整个预载和 Setup 窗口当成重入许可。
    private static PseudoPrefabManager _expectedInit;
    internal static void RunOriginalInit(PseudoPrefabManager manager)
    {
        _expectedInit = manager;
        try { manager.Init(); }
        finally { _expectedInit = null; }
    }

    private static bool InitPrefix(PseudoPrefabManager __instance)
    {
        if (!Application.isPlaying && LayoutEditorPseudoReload.CallingOriginalInit)
        {
            if (_expectedInit != __instance) return false;
            _expectedInit = null;
            return true;
        }
        if (__instance.stub == null) __instance.stub = __instance.GetComponent<LevelEditorStub.PseudoPrefabManagerStub>();
        if (__instance.stub != null) LayoutEditorNativeDependencies.Clean(__instance.stub.levelInfo);
        if (Application.isPlaying) return true;
        LayoutEditorPseudoReload.SafeInit(__instance);
        return false;
    }

    // EnsureBundlesLoaded 和宿主 Init 都会执行 postfix（即使宿主提前返回）。
    private static PseudoPrefabManager _scannedManager;
    internal static void EndInit() { _scannedManager = null; }

    // Runs after the native manifest is ready, before SetAssetRef, in Edit and Play.
    private static void LoadSharedBundlesPostfix(object __instance)
    {
        // The loader is also called by the world map on hosts with a shared base.
        var manager = __instance as PseudoPrefabManager;
        if (manager == null) return;
        if (manager.prepareForBuilding || BuildPipeline.isBuildingPlayer
            || !LayoutEditorAssetBundleLifetime.HasManifest(manager)) return;
        if (LayoutEditorPseudoReload.CallingOriginalInit && _scannedManager == manager) return;
        var roots = new System.Collections.Generic.List<UnityEngine.Object>();
        if (manager.stub != null && manager.stub.levelInfo != null) roots.Add(manager.stub.levelInfo);
        var scene = manager.gameObject.scene;
        if (scene.IsValid() && scene.isLoaded) roots.AddRange(scene.GetRootGameObjects());
        else
        {
            // OnEnable can precede scene.isLoaded. Do not miss inactive dependencies.
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
                if (go.scene == scene && go.transform.parent == null) roots.Add(go);
        }
        var names = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var asset in EditorUtility.CollectDependencies(roots.ToArray()))
        {
            var so = asset as LevelEditorStub.PseudoPrefabSO;
            if (so != null && !string.IsNullOrEmpty(so.bundleName)) names.Add(so.bundleName);
        }
        var load = LayoutEditorManagerCompat.LoadBundle;
        foreach (var name in names)
            if (!string.IsNullOrEmpty(name) && name.StartsWith("common", StringComparison.OrdinalIgnoreCase)
                && LayoutEditorCatalogApi.BundleFileExists(name))
                load.Invoke(manager, new object[] { name, false });
        LayoutEditorAssetBundleLifetime.PreloadSummerSaladsModel(manager);
        if (LayoutEditorPseudoReload.CallingOriginalInit) _scannedManager = manager;
    }

    private static bool ResetChildPrefix(PseudoPrefab __instance)
    {
        if (LayoutEditorManagerCompat.OtherManagerActive) return true;
        if (!LayoutEditorAssetBundleLifetime.CanResetChild(__instance))
            return false;
        return !LayoutEditorPseudoReload.TryResetCustomModelPreview(__instance);
    }

    private static bool CustomSetupPrefix(SetupCustomPrefab __instance)
    {
        if (LayoutEditorManagerCompat.OtherManagerActive) return true;
        return LayoutEditorAssetBundleLifetime.CanSetupCustomPrefab(__instance);
    }

    private static bool CustomLateSetupPrefix(SetupCustomPrefab __instance)
    {
        if (LayoutEditorManagerCompat.OtherManagerActive) return true;
        return LayoutEditorAssetBundleLifetime.CanLateSetupCustomPrefab(__instance);
    }

    private static Exception CustomSetupFinalizer(SetupCustomPrefab __instance, Exception __exception)
    {
        if (__exception != null && !LayoutEditorManagerCompat.OtherManagerActive)
            LayoutEditorAssetBundleLifetime.QueueFailedCustomSetup(__instance);
        return __exception; // Preserve the original error and its normal diagnostics.
    }
}
