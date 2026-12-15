using System;
using System.Collections.Generic;
using System.Reflection;
using LevelEditor;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

// Based on the community PreviewInitAssetBundleFix: validate native objects,
// clear stale manager state, then reload through the existing preview pipeline.
[InitializeOnLoad]
internal static class LayoutEditorAssetBundleLifetime
{
    private static readonly FieldInfo BundleField = typeof(PseudoPrefabManager).GetField(
        "bundleDict", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo ManifestField = typeof(PseudoPrefabManager).GetField(
        "assetBundleManifest", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo LoadBundlesMethod = typeof(PseudoPrefabManager).GetMethod(
        "EnsureLoadAllAssetBundles", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo LoadBundleMethod = typeof(PseudoPrefabManager).GetMethod(
        "LoadAssetBundle", BindingFlags.Instance | BindingFlags.NonPublic);
    private const string SummerSaladsPath =
        "assets/downloadablecontent/dlc11/dlc_assets/models/ingredients/dlc11_summersalads_01.fbx";
    private static AssetBundle _summerSaladsBundle;
    private static GameObject _summerSaladsModel;
    private static bool _recovering;
    private static bool _rebuildPending;
    private static double _deadline;
    private static double _nextCheck;
    private static int _attempts;
    private static readonly HashSet<SetupCustomPrefab> PendingCustomSetups = new HashSet<SetupCustomPrefab>();

    static LayoutEditorAssetBundleLifetime()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        QueueRecovery();
    }

    internal static bool CanRepair(PseudoPrefabManager manager)
    {
        return manager != null && !Application.isPlaying
            && !EditorApplication.isPlayingOrWillChangePlaymode
            && !EditorApplication.isCompiling && !EditorApplication.isUpdating
            && !BuildPipeline.isBuildingPlayer && !manager.prepareForBuilding
            && !LayoutEditorPseudoReload.ExportBuildInProgress;
    }

    internal static bool HasManifest(PseudoPrefabManager manager)
    {
        return ManifestField != null
            && ManifestField.GetValue(manager) as AssetBundleManifest != null;
    }

    internal static string InvalidStateReason(PseudoPrefabManager manager, string[] dependencies)
    {
        if (BundleField == null || ManifestField == null)
            throw new InvalidOperationException("Preview bundle cache fields were not found.");
        var bundles = BundleField.GetValue(manager) as Dictionary<string, AssetBundle>;
        if (bundles == null)
            return "bundle dictionary is null";
        foreach (var pair in bundles)
            if (pair.Value == null)
                return "destroyed bundle: " + pair.Key;

        object reference = ManifestField.GetValue(manager);
        var manifest = reference as AssetBundleManifest;
        if (reference != null && manifest == null)
            return "destroyed manifest";
        // A fresh cache (or the dispenser preloader) has no manifest yet.
        if (manifest == null)
            return null;
        if (!bundles.ContainsKey("Windows"))
            return "manifest bundle Windows is missing";
        if (dependencies == null)
            return null;
        foreach (string dependency in dependencies)
        {
            if (string.IsNullOrEmpty(dependency))
                continue;
            if (!bundles.ContainsKey(dependency))
                return "required bundle is missing: " + dependency;
            foreach (string transitive in manifest.GetAllDependencies(dependency))
                if (!bundles.ContainsKey(transitive))
                    return "transitive bundle is missing: " + transitive;
        }
        return null;
    }

    internal static bool ClearStaleState(PseudoPrefabManager manager, string[] dependencies)
    {
        if (!CanRepair(manager))
            return false;
        string reason = InvalidStateReason(manager, dependencies);
        if (reason == null)
            return false;
        var bundles = BundleField.GetValue(manager) as Dictionary<string, AssetBundle>;
        var unloaded = new HashSet<AssetBundle>();
        if (bundles != null)
        {
            foreach (var bundle in new List<AssetBundle>(bundles.Values))
            {
                if (bundle == null || !unloaded.Add(bundle))
                    continue;
                bundle.Unload(true);
            }
            bundles.Clear();
        }
        else
            BundleField.SetValue(manager, new Dictionary<string, AssetBundle>());
        ManifestField.SetValue(manager, null);
        if (manager.editedMaterials != null)
            manager.editedMaterials.Clear();
        LayoutEditorLog.Log("[bundle-lifetime] Cleared stale preview state: " + reason
            + "; unloaded=" + unloaded.Count);
        _rebuildPending = true;
        QueueRecovery();
        return true;
    }

    internal static void EnsureBundlesLoaded(PseudoPrefabManager manager)
    {
        if (LoadBundlesMethod == null)
            throw new InvalidOperationException("Preview bundle loader was not found.");
        LoadBundlesMethod.Invoke(manager, null);
    }

    // In Unity 2017.4 loading DLC11_Tomato first can trigger "references runtime
    // script ... Fixing!" and request a domain reload on every scene restore.
    // Load the original model directly before ingredient lookups. DeInit unloads
    // both native objects, so a replacement bundle must be warmed again.
    internal static void PreloadSummerSaladsModel(PseudoPrefabManager manager)
    {
        if (BundleField == null || manager == null) return;
        var bundles = BundleField.GetValue(manager) as Dictionary<string, AssetBundle>;
        AssetBundle bundle;
        if (bundles == null || !bundles.TryGetValue("bundle428", out bundle) || bundle == null) return;
        if (ReferenceEquals(bundle, _summerSaladsBundle) && _summerSaladsModel != null) return;
        try
        {
            if (!bundle.Contains(SummerSaladsPath)) return;
            _summerSaladsModel = bundle.LoadAsset<GameObject>(SummerSaladsPath);
            _summerSaladsBundle = bundle;
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[bundle-lifetime] Could not preload DLC11_SummerSalads_01: " + ex.Message);
        }
    }

    // Never nest a full Init inside ResetChild; the deferred pass rebuilds all
    // previews once the native Play/domain-reload teardown has finished.
    internal static bool CanResetChild(PseudoPrefab pseudo)
    {
        if (Application.isPlaying)
            return true;
        var manager = PseudoPrefabManager.Instance;
        // A blocked repair is not a ready cache. Start can run while an import
        // or Play transition has deferred SafeInit and left the dictionary empty.
        if (!CanRepair(manager))
        {
            QueueRecovery();
            return false;
        }
        var stub = pseudo.GetComponent<PseudoPrefabStub>();
        var so = stub != null ? stub.pseudoPrefabSO : null;
        string[] required = so != null && so.asset == null && !string.IsNullOrEmpty(so.bundleName)
            ? new string[] { so.bundleName } : null;
        if (HasManifest(manager) && InvalidStateReason(manager, required) == null)
            return true;
        QueueRecovery();
        return false;
    }

    // SetupCustomPrefab.Start is independent of PseudoPrefab.ResetChild and can
    // run while import/domain-reload has deferred SafeInit. Keep the actual
    // derived Setup pending so its assignments are replayed after bundles return.
    internal static bool CanSetupCustomPrefab(SetupCustomPrefab custom)
    {
        if (Application.isPlaying) return true;
        if (custom == null) return false;
        var manager = PseudoPrefabManager.Instance;
        if (CanRepair(manager) && HasManifest(manager))
        {
            if (InvalidStateReason(manager, CustomSetupDependencies(custom, manager)) == null)
            {
                PendingCustomSetups.Remove(custom);
                return true;
            }
        }
        PendingCustomSetups.Add(custom);
        QueueRecovery();
        return false;
    }

    internal static bool CanLateSetupCustomPrefab(SetupCustomPrefab custom)
    {
        if (Application.isPlaying) return true;
        return custom != null && !PendingCustomSetups.Contains(custom) && CanSetupCustomPrefab(custom);
    }

    internal static void QueueFailedCustomSetup(SetupCustomPrefab custom)
    {
        if (Application.isPlaying || custom == null) return;
        PendingCustomSetups.Add(custom);
        QueueRecovery();
    }

    private static string[] CustomSetupDependencies(SetupCustomPrefab custom, PseudoPrefabManager manager)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        var managerStub = manager.stub != null ? manager.stub : manager.GetComponent<PseudoPrefabManagerStub>();
        if (managerStub != null && managerStub.levelInfo != null && managerStub.levelInfo.dependencies != null)
            foreach (var name in managerStub.levelInfo.dependencies)
                if (!string.IsNullOrEmpty(name)) required.Add(name);
        var stub = custom.GetComponent<SetupCustomPrefabStub>();
        if (stub != null)
            foreach (var field in stub.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                var so = field.GetValue(stub) as PseudoPrefabSO;
                if (so != null && so.asset == null && !string.IsNullOrEmpty(so.bundleName))
                    required.Add(so.bundleName);
            }
        var result = new string[required.Count];
        required.CopyTo(result);
        return result;
    }

    private static void LoadPendingCustomBundles(SetupCustomPrefab custom)
    {
        var manager = PseudoPrefabManager.Instance;
        if (!CanRepair(manager) || !HasManifest(manager) || LoadBundleMethod == null || BundleField == null) return;
        var bundles = BundleField.GetValue(manager) as Dictionary<string, AssetBundle>;
        if (bundles == null) return;
        foreach (var name in CustomSetupDependencies(custom, manager))
        {
            AssetBundle bundle;
            if (bundles.TryGetValue(name, out bundle) && bundle != null) continue;
            // Only the deferred recovery loads. Never Init inside a Setup prefix,
            // invent a dependency, or register a bundle absent from disk.
            if (LayoutEditorCatalogApi.BundleFileExists(name))
                LoadBundleMethod.Invoke(manager, new object[] { name, false });
        }
    }

    private static List<SetupCustomPrefab> ReplayPendingCustomSetups(out HashSet<SetupCustomPrefab> skipped)
    {
        var restored = new List<SetupCustomPrefab>();
        skipped = new HashSet<SetupCustomPrefab>();
        var pending = new List<SetupCustomPrefab>(PendingCustomSetups);
        PendingCustomSetups.Clear();
        foreach (var custom in pending)
        {
            if (custom == null) continue;
            try
            {
                LoadPendingCustomBundles(custom);
                if (!CanSetupCustomPrefab(custom))
                {
                    skipped.Add(custom);
                    continue;
                }
                custom.Setup();
                restored.Add(custom);
            }
            catch (Exception ex)
            {
                skipped.Add(custom);
                PendingCustomSetups.Add(custom);
                LayoutEditorLog.LogWarning("[bundle-lifetime] Custom Setup failed: " + custom.name + ": " + ex.Message);
            }
        }
        return restored;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            _deadline = 0;
            _attempts = 0;
            QueueRecovery();
        }
        else
        {
            EditorApplication.update -= Recover;
            PendingCustomSetups.Clear();
        }
    }

    internal static void QueueRecovery()
    {
        // Repeated Start/ResetChild calls must not reset the retry budget.
        if (_attempts >= 2)
            return;
        EditorApplication.update -= Recover;
        EditorApplication.update += Recover;
        if (_deadline > EditorApplication.timeSinceStartup)
            return;
        _deadline = EditorApplication.timeSinceStartup + 15.0;
        _nextCheck = 0;
        _attempts = 0;
    }

    private static void Recover()
    {
        double now = EditorApplication.timeSinceStartup;
        var manager = PseudoPrefabManager.Instance;
        if (PendingCustomSetups.Count > 0 && manager != null && !CanRepair(manager))
        {
            // Import/compile/export can outlast the active retry window. Wait
            // without consuming attempts, then use the normal bounded recovery.
            _deadline = now + 15.0;
            return;
        }
        if (now > _deadline)
        {
            EditorApplication.update -= Recover;
            return;
        }
        if (now < _nextCheck)
            return;
        _nextCheck = now + 0.5;
        if (!CanRepair(manager) || LayoutEditorPseudoReload.CallingOriginalInit || _recovering)
            return;
        _recovering = true;
        try
        {
            if (manager.stub == null)
                manager.stub = manager.GetComponent<PseudoPrefabManagerStub>();
            var info = manager.stub != null ? manager.stub.levelInfo : null;
            if (info == null)
                return;
            string[] dependencies = LayoutEditorPseudoReload.GetPreviewDependencies(manager, info);
            bool needsInit = !HasManifest(manager) || InvalidStateReason(manager, dependencies) != null;
            if (needsInit)
            {
                _attempts++;
                LayoutEditorPseudoReload.SafeInit(manager);
                if (!HasManifest(manager) || InvalidStateReason(manager, dependencies) != null)
                {
                    if (_attempts >= 2)
                    {
                        LayoutEditorLog.LogWarning("[bundle-lifetime] Preview recovery failed twice; stopped.");
                        EditorApplication.update -= Recover;
                    }
                    return;
                }
                _rebuildPending = true;
            }
            bool rebuilt = _rebuildPending;
            if (rebuilt)
            {
                _rebuildPending = false;
                LayoutEditorPseudoReload.RepairPseudoPrefabChildren();
                LayoutEditorPseudoReload.RepairMissingPseudoMaterials();
                LayoutEditorPseudoReload.RepairBrokenPressureSwitchChildren();
                HashSet<SetupCustomPrefab> skipped;
                ReplayPendingCustomSetups(out skipped);
                // ResetChild replaces objects referenced by other previews. Restore
                // cross-object links only after every replacement has completed.
                foreach (var pseudo in UnityEngine.Object.FindObjectsOfType<PseudoPrefab>())
                {
                    try { pseudo.LateSetup(); }
                    catch (Exception ex)
                    {
                        LayoutEditorLog.LogWarning("[bundle-lifetime] LateSetup failed: " + pseudo.name + ": " + ex.Message);
                    }
                }
                foreach (var custom in UnityEngine.Object.FindObjectsOfType<SetupCustomPrefab>())
                {
                    if (skipped.Contains(custom)) continue;
                    try { custom.LateSetup(); }
                    catch (Exception ex)
                    {
                        PendingCustomSetups.Add(custom);
                        LayoutEditorLog.LogWarning("[bundle-lifetime] Custom LateSetup failed: " + custom.name + ": " + ex.Message);
                    }
                }
                LayoutEditorPushablePotPreview.Arm();
                if (PendingCustomSetups.Count == 0)
                    LayoutEditorLog.Log("[bundle-lifetime] Preview bundle recovery completed.");
            }
            if (!rebuilt)
            {
                LayoutEditorPseudoReload.RepairMissingPseudoMaterials();
                LayoutEditorPseudoReload.RepairBrokenPressureSwitchChildren();
                // An import can defer custom Setup even with an otherwise
                // healthy cache. It still needs Setup, then LateSetup, once.
                HashSet<SetupCustomPrefab> skipped;
                var restored = ReplayPendingCustomSetups(out skipped);
                foreach (var custom in restored)
                {
                    if (custom == null) continue;
                    try { custom.LateSetup(); }
                    catch (Exception ex)
                    {
                        PendingCustomSetups.Add(custom);
                        LayoutEditorLog.LogWarning("[bundle-lifetime] Custom LateSetup failed: " + custom.name + ": " + ex.Message);
                    }
                }
            }
            if (PendingCustomSetups.Count > 0)
            {
                if (!needsInit) _attempts++;
                if (_attempts >= 2)
                {
                    LayoutEditorLog.LogWarning("[bundle-lifetime] Custom Setup still requires unavailable bundles after two recovery attempts; stopped.");
                    EditorApplication.update -= Recover;
                }
                return;
            }
            EditorApplication.update -= Recover;
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[bundle-lifetime] Preview recovery failed: " + ex);
            EditorApplication.update -= Recover;
        }
        finally
        {
            _recovering = false;
        }
    }
}
