using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using LevelEditor;
using LevelEditorStub;

[InitializeOnLoad]
static class LayoutEditorSceneCleanup
{
    static LayoutEditorSceneCleanup()
    {
        EditorSceneManager.sceneClosing += OnSceneClosing;
    }

    static void OnSceneClosing(Scene scene, bool removingScene)
    {
        if (!removingScene)
            return;
        RuntimePrefabManager.ClearAllRuntimePrefabs(true);
    }
}

/// <summary>导出准备失败（没有 PseudoPrefabManager，或 DeInit 抛错）。导出必须中止，
/// 不能在临时物体还在的情况下保存或构建。</summary>
public class LayoutEditorExportPrepareException : Exception
{
    public LayoutEditorExportPrepareException(string message) : base(message)
    {
    }

    public LayoutEditorExportPrepareException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public static class LayoutEditorPseudoReload
{
    /// <summary>导出正在 BuildAssetBundles。期间 LayoutEditor 的场景打开/延迟回调
    /// 不得再改场景或挂临时物体。</summary>
    public static bool ExportBuildInProgress;
    /// <summary>写回 SaveScene 前清掉 CleanPlateStackSeeder 的 DontSave 预览（防实例修改落盘）。</summary>
    public static void ClearCleanPlateStackPreviews()
    {
        MonoBehaviour[] all = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
        for (int i = 0; i < all.Length; i++)
        {
            MonoBehaviour mb = all[i];
            if (mb != null && mb.GetType().Name == "CleanPlateStackSeeder")
                mb.SendMessage("ClearPreview", SendMessageOptions.DontRequireReceiver);
        }
    }

    /// <summary>Same as Tools → Toggle Prepare For Building when entering cleared state.</summary>
    public static void EnsurePrepareForBuilding()
    {
        PrepareSceneForWrite(SceneManager.GetActiveScene(), false);
    }

    public static void PrepareSceneForWrite(Scene scene, bool requireManager)
    {
        var scenePath = scene.IsValid() ? scene.path : "<invalid>";
        LayoutEditorLog.Log("[SetExporter] strict prepare enter scene=" + scenePath
            + " requireManager=" + requireManager + " sceneCount=" + SceneManager.sceneCount);
        var block = LayoutEditorSafety.PlayModeWriteBlockReason();
        if (!string.IsNullOrEmpty(block))
        {
            LayoutEditorLog.LogWarning("[SetExporter] strict prepare blocked scene=" + scenePath + " reason=" + block);
            throw new LayoutEditorExportPrepareException(block);
        }
        if (!scene.IsValid() || !scene.isLoaded)
        {
            LayoutEditorLog.LogWarning("[SetExporter] strict prepare invalid scene=" + scenePath
                + " valid=" + scene.IsValid() + " loaded=" + scene.isLoaded);
            throw new LayoutEditorExportPrepareException("Cannot prepare an unloaded scene.");
        }
        // Host DeInit clears pseudo children globally, even when called on one manager.
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var other = SceneManager.GetSceneAt(i);
            if (other == scene || !other.IsValid() || !other.isLoaded)
                continue;
            LayoutEditorLog.Log("[SetExporter] strict prepare inspect loaded scene=" + other.path);
            foreach (var root in other.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<PseudoPrefabManager>(true) != null
                    || root.GetComponentInChildren<PseudoPrefab>(true) != null
                    || root.GetComponentInChildren<SetupCustomPrefab>(true) != null)
                {
                    LayoutEditorLog.LogWarning("[SetExporter] strict prepare rejected other scene=" + other.path
                        + " targetScene=" + scenePath);
                    throw new LayoutEditorExportPrepareException(
                        "请先关闭其他已加载的伪预制体场景再写回，避免全局 DeInit 清理其他场景：" + other.path);
                }
            }
        }
        LayoutEditorHordeOrderUIBake.PrepareScene(scene);
        LayoutEditorLog.Log("[SetExporter] strict prepare ClearCleanPlateStackPreviews begin scene=" + scenePath);
        ClearCleanPlateStackPreviews();
        LayoutEditorLog.Log("[SetExporter] strict prepare ClearCleanPlateStackPreviews complete scene=" + scenePath);
        int prepared = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var manager in root.GetComponentsInChildren<PseudoPrefabManager>(true))
            {
                LayoutEditorLog.Log("[SetExporter] strict prepare manager found scene=" + scenePath
                    + " manager=" + GetHierarchyPath(manager.transform)
                    + " instanceId=" + manager.GetInstanceID() + " prepareForBuilding=" + manager.prepareForBuilding);
                ForcePrepareManagerStrict(manager, scene.path);
                prepared++;
            }
        }
        LayoutEditorLog.Log("[SetExporter] strict prepare managers complete scene=" + scenePath + " count=" + prepared);
        if (prepared == 0 && requireManager)
        {
            LayoutEditorLog.LogWarning("[SetExporter] strict prepare manager missing scene=" + scenePath);
            throw new LayoutEditorExportPrepareException("No PseudoPrefabManager in scene: " + scene.path);
        }
        LayoutEditorLog.Log("[SetExporter] strict prepare exit scene=" + scenePath);
    }

    private static string GetHierarchyPath(Transform transform)
    {
        if (transform == null) return "<null>";
        var path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }
        return path;
    }

    public static void SaveScenePrepared(Scene scene, bool restorePreview)
    {
        try
        {
            PrepareSceneForWrite(scene, false);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new LayoutEditorExportPrepareException("SaveScene failed: " + scene.path);
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (LayoutEditorExportPrepareException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new LayoutEditorExportPrepareException("Scene save failed: " + scene.path, ex);
        }
        finally
        {
            if (restorePreview)
                TryRestoreWritePreview();
        }
    }

    public static void TryRestoreWritePreview()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || ExportBuildInProgress)
            return;
        try
        {
            ReloadPseudoAssetsFull();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[LayoutEditor] Restore preview failed: " + ex);
        }
    }

    /// <summary>导出 prepare 专用：始终执行 DeInit 剥临时伪 prefab（等同 Toggle ON），
    /// 不因 prepareForBuilding 已为 true 而跳过。OpenScene 后 OnEnable 常会 Init
    /// 再挂上临时子物体，须在 HUD/tag 烘焙与 SaveScene 之前清理。</summary>
    public static void ForcePrepareForBuildingForExport()
    {
        PrepareSceneForWrite(SceneManager.GetActiveScene(), false);
    }

    /// <summary>导出专用：强制 Toggle Prepare For Building 的 ON 侧（标志置 true 并 DeInit）。
    /// 不因标志已经是 true 而跳过。requireManager 为 true 且场景没有管理器、或 DeInit 失败时抛
    /// <see cref="LayoutEditorExportPrepareException"/>，调用方不得继续保存或构建。</summary>
    public static void ForcePrepareForExportStrict(bool requireManager)
    {
        PrepareSceneForWrite(SceneManager.GetActiveScene(), requireManager);
    }

    private static void ForcePrepareManagerStrict(PseudoPrefabManager manager, string scenePath)
    {
        var stub = manager.GetComponent<PseudoPrefabManagerStub>();
        LayoutEditorLog.Log("[SetExporter] strict prepare manager native dependency clean begin scene=" + scenePath
            + " manager=" + GetHierarchyPath(manager.transform) + " hasStub=" + (stub != null));
        if (stub != null) LayoutEditorNativeDependencies.Clean(stub.levelInfo);
        LayoutEditorLog.Log("[SetExporter] strict prepare manager native dependency clean complete scene=" + scenePath
            + " manager=" + GetHierarchyPath(manager.transform));
        manager.prepareForBuilding = true;
        LayoutEditorLog.Log("[SetExporter] strict prepare DeInit begin scene=" + scenePath
            + " manager=" + GetHierarchyPath(manager.transform)
            + " instanceId=" + manager.GetInstanceID());
        try
        {
            manager.DeInit();
            LayoutEditorLog.Log("[SetExporter] strict prepare DeInit complete scene=" + scenePath
                + " manager=" + GetHierarchyPath(manager.transform)
                + " prepareForBuilding=" + manager.prepareForBuilding);
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            manager.prepareForBuilding = false;
            LayoutEditorLog.LogWarning("[SetExporter] strict prepare DeInit exception scene=" + scenePath
                + " manager=" + GetHierarchyPath(manager.transform) + " exception=" + ex);
            throw new LayoutEditorExportPrepareException(
                "Prepare For Building DeInit 失败（" + scenePath + "）：" + ex.Message, ex);
        }
        if (!manager.prepareForBuilding)
            throw new LayoutEditorExportPrepareException(
                "Prepare For Building 未能保持开启：" + scenePath);
    }

    private static bool _reloading;
    private static PseudoPrefabManager _pendingReload;
    private static double _reloadDeadline;

    // 写回先 Prepare/DeInit 再保存；导出恢复入口甚至早于 ExportBuildInProgress 清零。
    // 仅可在安全窗口恢复当前 manager，不能在导入、Play 或导出中先卸载再等 Init。
    private static bool BeginReload(PseudoPrefabManager manager)
    {
        return !_reloading && !CallingOriginalInit && ReadyToReload(manager);
    }

    private static bool ReadyToReload(PseudoPrefabManager manager)
    {
        if (manager == null || manager != LayoutEditorManagerCompat.Current || Application.isPlaying
            || EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (ExportBuildInProgress || BuildPipeline.isBuildingPlayer || EditorApplication.isUpdating
            || EditorApplication.isCompiling)
        {
            if (_pendingReload != manager)
            {
                _pendingReload = manager;
                _reloadDeadline = EditorApplication.timeSinceStartup + 30.0;
                EditorApplication.update -= RetryReload;
                EditorApplication.update += RetryReload;
            }
            return false;
        }
        return true;
    }

    private static void CancelPendingReload()
    {
        EditorApplication.update -= RetryReload;
        _pendingReload = null;
    }

    private static void RetryReload()
    {
        if (_pendingReload == null || _pendingReload != LayoutEditorManagerCompat.Current
            || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            CancelPendingReload();
            return;
        }
        if (EditorApplication.timeSinceStartup >= _reloadDeadline)
        {
            CancelPendingReload();
            LayoutEditorLog.LogWarning("[pseudo-reload] 等待预览恢复超过 30 秒，请在编译或导出完成后手动刷新预览。");
            return;
        }
        ReloadPseudoAssetsFull();
    }

    /// <summary>Refresh scene placeholders after layout write-back (avoids full recipe SetupConfig).</summary>
    public static void ReloadPseudoAssets()
    {
        var manager = LayoutEditorManagerCompat.Current;
        if (!BeginReload(manager)) return;
        _reloading = true;
        try { ReloadLight(manager); }
        finally { _reloading = false; }
    }

    private static void ReloadLight(PseudoPrefabManager manager)
    {
        if (manager.prepareForBuilding) { ReloadFull(manager); return; }
        EnsureCustomBundleDependency(manager);
        if (!ReadyToReload(manager)) return;
        CancelPendingReload();
        var pancakeManager = manager.GetComponent<PseudoPrefabManagerStub>();
        LayoutEditorPancakeFill.SyncForScene(manager.gameObject.scene,
            pancakeManager != null ? pancakeManager.levelInfo : null);
        // 旧场景半损状态先提升派生运行时（缺运行时的回收台会让 Init/LateSetup NRE）。
        LayoutEditorStubIO.PromoteAllDerivedStubsInScene();

        // 木纹·中秋等新结构食材箱：宿主图标逻辑查不到渲染器会打断 Init，
        // 先给已加载 bundle 里的真实 prefab 根补种子渲染器（见 LayoutEditorDispenserIconFix）。
        LayoutEditorLog.Log("[dispenser-icon] ReloadPseudoAssets: light path begin（seed → ReloadSceneLayoutPrefabs）");
        LayoutEditorDispenserIconFix.SeedSceneDispenserPrefabs();

        // ReloadSceneLayoutPrefabs is added by the project patch; call it via
        // reflection so this compiles against an unpatched decompiled PseudoPrefabManager.
        var mi = manager.GetType().GetMethod(
            "ReloadSceneLayoutPrefabs",
            BindingFlags.Public | BindingFlags.Instance);
        if (mi != null)
        {
            try
            {
                mi.Invoke(manager, null);
                LayoutEditorLog.Log("[dispenser-icon] ReloadPseudoAssets: ReloadSceneLayoutPrefabs ok");
            }
            catch (Exception ex)
            {
                LayoutEditorLog.LogWarning("[dispenser-icon] ReloadSceneLayoutPrefabs failed: " + ex);
            }
            LayoutEditorDispenserIconFix.SyncSeededIcons();
            LayoutEditorGridSnapGuard.RelaxGridSnapOnScene();
            LayoutEditorStubIO.RepairFullCleanPlateStackRuntimes();
            RepairMissingPseudoMaterials();
            // 载具子树重建会连带销毁可移动火锅的编辑模式预览锅，重新布防补挂
            LayoutEditorPushablePotPreview.Arm();
            return;
        }

        // Fallback for unpatched environments: full reload.
        SafeReinit(manager);
        LayoutEditorStubIO.RepairFullCleanPlateStackRuntimes();
        RepairMissingPseudoMaterials();
        LayoutEditorPushablePotPreview.Arm();
    }

    /// <summary>Full Tools → Reload Pseudo Assets (bootstrap + recipes + scene).</summary>
    public static void ReloadPseudoAssetsFull()
    {
        var manager = LayoutEditorManagerCompat.Current;
        if (!BeginReload(manager)) return;
        _reloading = true;
        try { ReloadFull(manager); }
        finally { _reloading = false; }
    }

    private static void ReloadFull(PseudoPrefabManager manager)
    {
        EnsureCustomBundleDependency(manager);
        if (!ReadyToReload(manager)) return;
        var pancakeManager = manager.GetComponent<PseudoPrefabManagerStub>();
        LayoutEditorPancakeFill.SyncForScene(manager.gameObject.scene,
            pancakeManager != null ? pancakeManager.levelInfo : null);
        // 写回主路径：先把存量派生 stub 提升为派生运行时，再 DeInit/Init。
        LayoutEditorStubIO.PromoteAllDerivedStubsInScene();
        // 外观材质 SO 先校验：非 .mat 的 SO 会让宿主导入重入并在 Setup 中销毁 child。
        LayoutEditorSwitchMaterialRepair.SanitizeAllInScene();
        LayoutEditorLog.Log("[dispenser-icon] ReloadPseudoAssetsFull: begin（写回主路径）");
        bool completed = SafeReinit(manager);
        if (!CanRepairChildren(manager)) return;
        // 茶杯完整 prefab 误挂 PseudoPrefabCleanPlateStack 会 NRE，换成 seeder；
        // 包装堆被误挂 seeder 时在这里拆掉并补回派生运行时。须在逐对象 ResetChild 之前。
        LayoutEditorStubIO.RepairFullCleanPlateStackRuntimes();
        // 原版 Init 已包含 ResetAllPseudoPrefabs + LateSetup。正常路径只补漏；
        // 抛错中断时仍逐个重建，避免保留旧 bundle 的材质和只执行一半的 Setup。
        RepairPseudoPrefabChildren(!completed);
        // 压力开关 m_buttonBit 失效兜底（host Setup 首行 MissingReference）。
        RepairBrokenPressureSwitchChildren();
        var previews = UnityEngine.Object.FindObjectsOfType<PseudoPrefab>();
        int missingChildren = 0;
        for (int i = 0; i < previews.Length; i++)
        {
            if (previews[i].childGameObject == null)
            {
                missingChildren++;
                if (missingChildren <= 5) LayoutEditorLog.LogWarning("[pseudo-reload] Missing child: " + previews[i].name);
            }
        }
        LayoutEditorLog.Log("[pseudo-reload] Preview children: total=" + previews.Length
            + " present=" + (previews.Length - missingChildren) + " missing=" + missingChildren);
        // 写回主路径：载具由 DeInit/Init 整体重建，预览锅随旧载具销毁；域重载/开场景
        // /退 Play 三时机覆盖不到不触发编译的纯 HTTP 写回，须在此重新布防补挂。
        LayoutEditorPushablePotPreview.Arm();
    }

    /// <summary>压力开关 child 的 m_buttonBit 在 bundle 重载时可能变成已销毁引用
    /// （Setup 首行 MissingReferenceException）。把引用重新指到新 child 的 Pad
    /// MeshRenderer 并补跑 Setup；无问题返回 false。host 文件只读，自愈落编辑器侧。</summary>
    public static bool RepairBrokenPressureSwitchChild(PseudoPrefab pseudo)
    {
        if (pseudo == null)
            return false;
        if (pseudo.GetComponent<PseudoPrefabPressureSwitchStub>() == null)
            return false;

        // 只修已实例化的 child；不在这里主动 ResetChild（避免再次触发 host 的
        // 重入/半销毁时序，把一次错误变成两次）。
        var child = pseudo.childGameObject;
        if (child == null)
            return false;

        var cos = child.GetComponent("PressureSwitchCosmeticDecisions");
        if (cos == null)
            return false;
        var t = cos.GetType();
        var bitField = t.GetField("m_buttonBit",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (bitField == null)
            return false;
        var bit = bitField.GetValue(cos) as MeshRenderer;
        if (bit != null)
            return false; // 引用正常

        MeshRenderer pad = null;
        var renderers = child.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null)
                continue;
            if (string.Equals(r.gameObject.name, "Pad", StringComparison.Ordinal))
            {
                pad = r;
                break;
            }
        }
        if (pad == null)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null)
                    continue;
                if (r.gameObject.name.IndexOf("Pad", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pad = r;
                    break;
                }
            }
        }
        if (pad == null)
            return false;

        bitField.SetValue(cos, pad);
        try
        {
            pseudo.Setup();
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[pseudo-repair] 压力开关补跑 Setup 失败: "
                + pseudo.name + " — " + ex.Message);
        }
        return true;
    }

    /// <summary>扫描场景内全部压力开关，修复 m_buttonBit 指向已销毁 Pad 的 child
    /// （场景打开/域重载后的兜底；正常对象零操作）。</summary>
    public static int RepairBrokenPressureSwitchChildren()
    {
        PseudoPrefab[] all = UnityEngine.Object.FindObjectsOfType<PseudoPrefab>();
        int repaired = 0;
        for (int i = 0; i < all.Length; i++)
        {
            try
            {
                if (RepairBrokenPressureSwitchChild(all[i]))
                    repaired++;
            }
            catch (Exception ex)
            {
                LayoutEditorLog.LogWarning("[pseudo-repair] 压力开关自愈异常: "
                    + (all[i] != null ? all[i].name : "?") + " — " + ex.Message);
            }
        }
        if (repaired > 0)
            LayoutEditorLog.Log("[pseudo-repair] 压力开关 child 自愈: " + repaired + " 个");
        return repaired;
    }

    private static bool CanRepairChildren(PseudoPrefabManager manager)
    {
        return !CallingOriginalInit && LayoutEditorAssetBundleLifetime.CanRepair(manager)
            && LayoutEditorAssetBundleLifetime.HasManifest(manager);
    }

    /// <summary>只补缺失的 child，避免在宿主 Init 成功后整场重建第二次。</summary>
    public static int RepairPseudoPrefabChildren()
    {
        return RepairPseudoPrefabChildren(false);
    }

    private static int RepairPseudoPrefabChildren(bool force)
    {
        if (!CanRepairChildren(LayoutEditorManagerCompat.Current)) return 0;
        // 先提升半损派生 stub，否则逐对象 ResetChild 仍会初始化基类空 Setup。
        LayoutEditorStubIO.PromoteAllDerivedStubsInScene();
        PseudoPrefab[] all = UnityEngine.Object.FindObjectsOfType<PseudoPrefab>();
        int rebuilt = 0;
        int failed = 0;
        for (int i = 0; i < all.Length; i++)
        {
            PseudoPrefab pseudo = all[i];
            if (pseudo == null || (!force && pseudo.childGameObject != null)) continue;
            var oldChild = pseudo.childGameObject;
            try
            {
                pseudo.ResetChild();
                if (pseudo.childGameObject != null && pseudo.childGameObject != oldChild) rebuilt++;
                else failed++;
            }
            catch (Exception ex)
            {
                // 压力开关宿主的 PressureSwitchCosmeticDecisions.m_buttonBit 在
                // bundle 重载/重入时可能指向已销毁的 Pad MeshRenderer，Setup 首行
                // 即抛 MissingReferenceException。这里把 m_buttonBit 重新指到新
                // child 的 Pad 并补跑 Setup（host 文件不可改，编辑器侧自愈）。
                if (RepairBrokenPressureSwitchChild(pseudo))
                {
                    rebuilt++;
                    LayoutEditorLog.LogWarning("[pseudo-repair] ResetChild 失败后已修复压力开关 child: "
                        + pseudo.name + " — " + ex.Message);
                }
                else
                {
                    failed++;
                    if (failed <= 5) LayoutEditorLog.LogWarning("[pseudo-repair] ResetChild failed: "
                        + pseudo.name + " — " + ex);
                }
            }
        }
        LayoutEditorStubIO.ApplySwitchStartVisualsInActiveScene();
        LayoutEditorGridSnapGuard.RelaxGridSnapOnScene();
        if (rebuilt > 0 || failed > 0)
            LayoutEditorLog.Log("[pseudo-repair] child 重建: ok=" + rebuilt + " failed=" + failed);
        return rebuilt;
    }

    private static GameObject GetSelfReferencingCustomPreview(PseudoPrefab pseudo)
    {
        var manager = LayoutEditorManagerCompat.Current;
        var info = manager != null && manager.stub != null ? manager.stub.levelInfo : null;
        if (info == null)
            return null;
        string setName = GetLevelSetName(info);
        if (string.IsNullOrEmpty(setName))
            return null;
        var stub = pseudo.GetComponent<PseudoPrefabStub>();
        var source = stub != null && stub.pseudoPrefabSO != null ? stub.pseudoPrefabSO.asset as GameObject : null;
        if (source == null || !AssetDatabase.GetAssetPath(source).StartsWith(
            "Assets/LevelSets/" + setName + "/custom_content/", StringComparison.Ordinal))
            return null;
        var inner = source.GetComponent<PseudoPrefabStub>();
        return inner != null && inner.pseudoPrefabSO == stub.pseudoPrefabSO
            && source.GetComponent<PseudoPrefab>() != null ? source : null;
    }

    internal static bool TryResetCustomModelPreview(PseudoPrefab pseudo)
    {
        if (Application.isPlaying || pseudo == null)
            return false;
        var source = GetSelfReferencingCustomPreview(pseudo);
        if (source == null)
            return false;
        // Clone inactive so wrapper Start cannot recursively instantiate itself.
        var staging = new GameObject("Custom model preview staging");
        staging.hideFlags = HideFlags.HideAndDontSave;
        staging.SetActive(false);
        try
        {
            var preview = UnityEngine.Object.Instantiate(source, staging.transform, false);
            preview.name = source.name + " (model preview)";
            foreach (var inner in preview.GetComponentsInChildren<PseudoPrefab>(true))
                UnityEngine.Object.DestroyImmediate(inner);
            foreach (var t in preview.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.DontSave;
            pseudo.ClearChild();
            preview.transform.SetParent(pseudo.transform, false);
            preview.transform.localPosition = Vector3.zero;
            preview.transform.localRotation = Quaternion.identity;
            pseudo.childGameObject = preview;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(staging);
        }
        return true;
    }

    /// <summary>
    /// 只重建材质/Shader 已丢失或不受支持的 child（启动/开场景后调用，开销小）。
    /// 避免每次域重载把全部伪 prefab 都重建一遍。
    /// </summary>
    public static int RepairMissingPseudoMaterials()
    {
        if (!CanRepairChildren(LayoutEditorManagerCompat.Current)) return 0;
        PseudoPrefab[] all = UnityEngine.Object.FindObjectsOfType<PseudoPrefab>();
        int rebuilt = 0;
        int failed = 0;
        for (int i = 0; i < all.Length; i++)
        {
            PseudoPrefab pseudo = all[i];
            if (pseudo == null || pseudo.childGameObject == null)
                continue;
            if (!HasMissingPseudoMaterial(pseudo.childGameObject))
                continue;
            try
            {
                var oldChild = pseudo.childGameObject;
                pseudo.ResetChild();
                if (pseudo.childGameObject != null && pseudo.childGameObject != oldChild) rebuilt++;
                else failed++;
            }
            catch (Exception ex)
            {
                failed++;
                if (failed <= 5) LayoutEditorLog.LogWarning("[pseudo-repair] material ResetChild failed: "
                    + pseudo.name + " — " + ex.Message);
            }
        }
        if (rebuilt > 0)
        {
            LayoutEditorStubIO.ApplySwitchStartVisualsInActiveScene();
            LayoutEditorGridSnapGuard.RelaxGridSnapOnScene();
            LayoutEditorLog.Log("[pseudo-repair] 洋红/缺失材质 child 重建: " + rebuilt
                + "（失败 " + failed + "）");
        }
        return rebuilt;
    }

    /// <summary>场景打开后若 Switch 包装件的 child 尚未生成（宿主 Init 抛异常/竞态），
    /// 逐个 try/catch 重建；只针对 Switch，避免每次开场景重置全部伪 prefab。</summary>
    public static int RepairMissingSwitchChildren()
    {
        PseudoPrefab[] all = UnityEngine.Object.FindObjectsOfType<PseudoPrefab>();
        bool broken = false;
        for (int i = 0; i < all.Length; i++)
        {
            PseudoPrefab pseudo = all[i];
            if (pseudo == null)
                continue;
            PseudoPrefabSwitchStub stub = pseudo.GetComponent<PseudoPrefabSwitchStub>();
            if (stub != null && pseudo.childGameObject == null)
            {
                broken = true;
                break;
            }
        }
        if (!broken)
            return 0;
        return RepairPseudoPrefabChildren();
    }

    private static bool HasMissingPseudoMaterial(GameObject child)
    {
        if (child == null)
            return false;
        Renderer[] renderers = child.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null)
                continue;
            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0)
                continue;
            for (int j = 0; j < mats.Length; j++)
            {
                Material m = mats[j];
                if (m == null)
                    return true;
                Shader sh = m.shader;
                if (sh == null || !sh.isSupported)
                {
                    LayoutEditorLog.Log("[pseudo-repair] 材质异常: " + r.gameObject.name
                        + " mat=" + (m != null ? m.name : "<null>")
                        + " shader=" + (sh != null ? sh.name : "<null>")
                        + " supported=" + (sh != null && sh.isSupported));
                    return true;
                }
            }
        }
        return false;
    }

    [MenuItem("Layout Editor/诊断/重建伪 prefab child（修复洋红开关）")]
    public static void RepairPseudoPrefabChildrenMenu()
    {
        int rebuilt = RepairPseudoPrefabChildren(true);
        Debug.Log("[pseudo-repair] 手动重建完成: " + rebuilt);
    }

    /// <summary>写回 Reload 前：饮料/酱料机不得保留 PseudoPrefabDispenser 运行时（宿主 Setup NRE）。</summary>
    private static void HealSpecialDispenserRuntimesInScene()
    {
        var stubs = UnityEngine.Object.FindObjectsOfType<PseudoPrefabDispenserStub>();
        if (stubs == null || stubs.Length == 0)
            return;
        for (int i = 0; i < stubs.Length; i++)
        {
            var stub = stubs[i];
            if (stub == null)
                continue;
            string pid;
            if (!LayoutEditorStubIO.TryGetSpecialDispenserPrefabId(stub.gameObject, out pid))
                continue;
            LayoutEditorStubIO.PromoteDerivedStub(stub.gameObject);
        }
    }

    private static bool _initCompleted;
    private static readonly FieldInfo InitializingField = LayoutEditorManagerCompat.InitializingField;

    /// <summary>DeInit + Init，带 try/catch：宿主原版 PseudoPrefabManager 对缺失 bundle
    ///  会抛 KeyNotFoundException，插件侧不能因此中断（缺失的应已被依赖写入守卫过滤，
    ///  这里仅作最后防线）。DeInit 会卸载全部 bundle（种子随缓存资产一并销毁），故
    ///  Init 前先预载依赖 bundle 注入 manager 并补种子（见 LayoutEditorDispenserIconFix）；
    ///  Init 仍失败时补种子重试一次（自愈守卫兜底 Play/开场景路径）。</summary>
    private static bool SafeReinit(PseudoPrefabManager manager)
    {
        // 依赖同步可能触发导入。普通 QueueRecovery 不会解除写盘标志，必须重试恢复入口。
        if (!ReadyToReload(manager)) return false;
        CancelPendingReload();
        bool prepared = manager.prepareForBuilding;
        manager.prepareForBuilding = false;
        try
        {
            if (manager.stub != null)
                LayoutEditorLevelInfoSanitizer.Sanitize(manager.stub.levelInfo);
            if (!prepared || LayoutEditorAssetBundleLifetime.HasManifest(manager)) manager.DeInit();
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[dispenser-icon] PseudoPrefabManager de-init failed: " + ex);
        }
        _initCompleted = false;
        SafeInit(manager);
        return _initCompleted;
    }

    internal static bool CallingOriginalInit;

    internal static void SafeInit(PseudoPrefabManager manager)
    {
        if (!LayoutEditorAssetBundleLifetime.CanRepair(manager))
        {
            LayoutEditorAssetBundleLifetime.QueueRecovery();
            return;
        }
        if (CallingOriginalInit) return;
        CallingOriginalInit = true;
        try
        {
            // 原版 LoadAsset 在找不到素材时会主动 DeInit + Init。预载及图集查询也属
            // 本次初始化，不能因单个缺图在循环中反复卸载/重建整个场景。
            if (InitializingField != null) InitializingField.SetValue(manager, true);
            if (manager.stub == null)
                manager.stub = manager.GetComponent<PseudoPrefabManagerStub>();
            var info = manager.stub != null ? manager.stub.levelInfo : null;
            LayoutEditorPancakeFill.SyncForScene(manager.gameObject.scene, info);
            LayoutEditorNativeDependencies.Clean(info);
            LayoutEditorAssetBundleLifetime.ClearStaleState(manager, info != null ? info.dependencies : null);
            // PreloadAndSeed also traverses dependencies; filter before it as well as Init.
            var bundleField = LayoutEditorManagerCompat.BundleField;
            var bundles = bundleField != null
                ? bundleField.GetValue(manager) as Dictionary<string, AssetBundle> : null;
            if (bundles != null)
            {
                foreach (var loaded in AssetBundle.GetAllLoadedAssetBundles())
                {
                    if (loaded != null && loaded.name.StartsWith("bundle", StringComparison.Ordinal)
                        && !bundles.ContainsKey(loaded.name))
                    {
                        bundles.Add(loaded.name, loaded);
                        LayoutEditorLog.Log("[pseudo-reload] Adopt loaded bundle: " + loaded.name);
                    }
                }
            }
            if (!ManagerHasManifest(manager) && !LayoutEditorDispenserIconFix.PreloadAndSeed(manager))
            {
                LayoutEditorLog.Log("[dispenser-icon] SafeReinit: 预载不可用，退回仅对已加载 bundle 补种子");
                LayoutEditorDispenserIconFix.SeedSceneDispenserPrefabs();
            }
            else if (ManagerHasManifest(manager))
                LayoutEditorLog.Log("[preview-init] Existing manifest/bundle set; skip duplicate preload");
            // Assign the native manifest and load dependencies before recipe/atlas access,
            // including scenes where the dispenser preloader has nothing to do.
            LayoutEditorAssetBundleLifetime.EnsureBundlesLoaded(manager);
            HealSpecialDispenserRuntimesInScene();
            // 按缺失节点名分组，一个 bundle 在一次 Init 中最多扫描一次。
            var missing = new Dictionary<string, List<IngredientOrderNode>>();
            foreach (var dispenser in UnityEngine.Object.FindObjectsOfType<PseudoPrefabDispenserStub>())
            {
                if (dispenser.spawnerItemPrefabSO == null) continue;
                var node = RecipeHelper.GetIngredientOrderNode(dispenser.spawnerItemPrefabSO);
                if (node == null || node.m_crateLid == null || node.m_crateLid.m_atlasTexture != null) continue;
                List<IngredientOrderNode> nodes;
                if (!missing.TryGetValue(node.name, out nodes)) missing[node.name] = nodes = new List<IngredientOrderNode>();
                if (!nodes.Contains(node)) nodes.Add(node);
            }
            if (missing.Count > 0)
            {
                foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
                {
                    if (bundle == null) continue;
                    foreach (var original in bundle.LoadAllAssets<IngredientOrderNode>())
                    {
                        List<IngredientOrderNode> nodes;
                        if (original == null || !missing.TryGetValue(original.name, out nodes)
                            || original.m_crateLid == null || original.m_crateLid.m_atlasTexture == null) continue;
                        foreach (var node in nodes) node.m_crateLid = original.m_crateLid.DeepClone();
                        missing.Remove(original.name);
                        if (missing.Count == 0) break;
                    }
                    if (missing.Count == 0) break;
                }
            }
            LayoutEditorDependencyRepair.RunOriginalInit(manager);
            _initCompleted = true;
            var previews = UnityEngine.Object.FindObjectsOfType<PseudoPrefab>();
            int present = previews.Count(p => p.childGameObject != null);
            Debug.Log("[preview-init] " + manager.gameObject.scene.path + " children: total="
                + previews.Length + " present=" + present + " missing=" + (previews.Length - present));
            LayoutEditorLog.Log("[dispenser-icon] SafeReinit: Init ok");
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[dispenser-icon] PseudoPrefabManager re-init failed: " + ex);
            // 新结构食材箱（木纹·中秋等）图标逻辑的 MissingComponentException 会在此出现：
            // 此时 bundle 已由失败的 Init 加载完毕，补种子后重试一次完整 Init。
            if (LayoutEditorDispenserIconFix.SeedSceneDispenserPrefabs())
            {
                try
                {
                    LayoutEditorDependencyRepair.RunOriginalInit(manager);
                    _initCompleted = true;
                    LayoutEditorLog.Log("[dispenser-icon] PseudoPrefabManager re-init (seeded) ok");
                }
                catch (Exception ex2)
                {
                    LayoutEditorLog.LogWarning("[dispenser-icon] PseudoPrefabManager re-init retry failed: " + ex2);
                }
            }
            else
            {
                LayoutEditorLog.Log("[dispenser-icon] SafeReinit: 重试前补种子为 0 个（无需或失败，见上方 Seed 日志）");
            }
        }
        finally
        {
            LayoutEditorDependencyRepair.EndInit();
            CallingOriginalInit = false;
            if (InitializingField != null && manager != null) InitializingField.SetValue(manager, false);
        }
        LayoutEditorDispenserIconFix.SyncSeededIcons();
        LayoutEditorLog.Log("[dispenser-icon] SafeReinit: end");
        LayoutEditorGridSnapGuard.RelaxGridSnapOnScene();
    }

    private static string GetLevelSetName(LevelInfoSO info)
    {
        string path = AssetDatabase.GetAssetPath(info);
        string[] parts = (path ?? "").Replace('\\', '/').Split('/');
        return parts.Length > 2 && parts[0] == "Assets" && parts[1] == "LevelSets"
            ? parts[2] : "";
    }

    private static bool ManagerHasManifest(PseudoPrefabManager manager)
    {
        return LayoutEditorAssetBundleLifetime.HasManifest(manager);
    }

    internal static string[] GetPreviewDependencies(PseudoPrefabManager manager, LevelInfoSO info)
    {
        return LayoutEditorNativeDependencies.Filter(info.dependencies);
    }

    /// <summary>Clean legacy load declarations and sync native scene references.</summary>
    private static void EnsureCustomBundleDependency(PseudoPrefabManager manager)
    {
        var info = manager.stub != null ? manager.stub.levelInfo : null;
        if (info == null)
            return;
        // commonW6 已切换为 bundle 引用：Init 前补齐 SO 指向的游戏 bundle。
        LayoutEditorCommonW6Dependencies.SyncForScene(SceneManager.GetActiveScene(), info);
        if (LayoutEditorNativeDependencies.Clean(info)) AssetDatabase.SaveAssets();
    }
}

/// <summary>场景打开/域重载后的一次性自愈：仅当伪 prefab child 的材质/Shader
/// 丢失时重建（核心 Switch 的 bundle 材质在 ReInit 竞态下会变洋红）。</summary>
[InitializeOnLoad]
static class LayoutEditorPseudoMaterialRepairHook
{
    static LayoutEditorPseudoMaterialRepairHook()
    {
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorApplication.delayCall -= OnDelay;
        EditorApplication.delayCall += OnDelay;
    }

    static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall -= OnDelay;
        EditorApplication.delayCall += OnDelay;
    }

    static void OnDelay()
    {
        if (Application.isPlaying || LayoutEditorPseudoReload.ExportBuildInProgress)
            return;
        var activeScene = SceneManager.GetActiveScene();
        if (activeScene.IsValid())
        {
            // 无迁移基线的旧关卡：茶杯回收台 returnClean=true -> false。
            // 新关卡在 CreateLevel 时已写基线，不受影响。标记在 Scene 保存/写回后落盘。
            if (LayoutEditorLayoutMigrations.ApplyToOpenScene(activeScene) > 0)
                EditorSceneManager.MarkSceneDirty(activeScene);
        }
        if (LayoutEditorStubIO.PromoteAllDerivedStubsInScene() > 0 && activeScene.IsValid())
            EditorSceneManager.MarkSceneDirty(activeScene);
        if (LayoutEditorSwitchMaterialRepair.SanitizeAllInScene() > 0 && activeScene.IsValid())
            EditorSceneManager.MarkSceneDirty(activeScene);
        LayoutEditorStubIO.RepairFullCleanPlateStackRuntimes();
        if (activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path))
        {
            var levelInfo = LayoutEditorLevelInfoResolver.ResolveForScene(activeScene.path);
            if (levelInfo != null)
                LayoutEditorSteamerFill.SyncSteamerIngredients(levelInfo);
            LayoutEditorPancakeFill.SyncForScene(activeScene, levelInfo);
        }
        LayoutEditorPseudoReload.RepairMissingPseudoMaterials();
        LayoutEditorPseudoReload.RepairMissingSwitchChildren();
        LayoutEditorPseudoReload.RepairBrokenPressureSwitchChildren();
        LayoutEditorStubIO.ApplySwitchStartVisualsInActiveScene();
    }
}
