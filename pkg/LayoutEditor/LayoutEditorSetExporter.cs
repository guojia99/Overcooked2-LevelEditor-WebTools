using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>关卡集导出（打包 AssetBundle → 清理产物 → 生成 zip）。
/// Docs/zh/tutorial.md「构建和导出关卡」：场景 bundle = &lt;set&gt;/&lt;sceneName&gt;，
/// 关卡集根目录 bundle = &lt;set&gt;/info_&lt;set&gt;，Build 后产物在 Assets/AssetBundles/&lt;set&gt;/。
///
/// BuildPipeline.BuildAssetBundles 会在主线程阻塞数分钟，期间 HTTP 主线程泵
/// （PumpMainThread）无法执行——所以 /api/set/export 只负责启动任务（delayCall），
/// 状态查询由监听线程 fast-path 直答（见 LayoutEditorHttpServer.ListenLoop），
/// zip 下载同样不依赖主线程泵。
///
/// 统一运行时自动编译闭环（RunExport 闸口）：导出启动时若母本源码比
/// WebCustomStubRuntime.dll 新（外部改码尚未编译），经 RuntimeReadyGate 钩子自动
/// 触发编译，任务参数持久化到 SessionState 挂起；编译引发的域重载后由本类
/// [InitializeOnLoad] 续跑器自动重启导出——不再报「请等 Unity 编译结束后重试」。
///
/// 逐关卡选择性导出（v1 仅单集）：selectedLevels = 场景名清单，null/空 = 全量。
/// 实现要点：① prepare 只打开入选场景（被排除场景不打开不准备，也不进入本次
/// AssetBundleBuild 清单）；② 构建前把 LevelSetInfoSO.levelInfos 临时过滤为入选关卡
/// （玩家侧 OC2DIYLevel 按 levelInfos 枚举关卡，只从 zip 剔除 s_* 会留下打不开的死关），
/// 构建后立即还原；③ 崩溃自愈：改写前先做磁盘级备份
/// （LayoutEditorExports/._setinfo_backup_&lt;set&gt;），域加载 / 下次导出前检测残留备份即还原；
/// ④ BuildAssetBundles 只传入本次关卡集（及勾选场景）的 bundle，不重打 common/common01–04
/// 与其他关卡集。commonW 与统一运行时只在 all/deps 时增量构建。部分勾选不删除未选场景的
/// 已有产物。</summary>
[InitializeOnLoad]
public static class LayoutEditorSetExporter
{
    private const string LevelSetsRoot = "Assets/LevelSets";
    private const string BundlesRoot = "Assets/AssetBundles";
    /** zip 输出目录（项目根、Assets 外，避免 Unity 生成 .meta）。 */
    public const string ExportRootDir = "LayoutEditorExports";

    /// <summary>导出前置扩展钩子（参数 = 关卡集名）。解耦点：无订阅者时行为不变，
    /// 例如 CustomStub 的 Stub DLL staging（LayoutStubDllBuilder）经此接入。</summary>
    public static Action<string> BeforeBuild;

    /// <summary>统一运行时就绪闸口钩子（导出启动时调用；LayoutStubDllBuilder 注册）。
    /// 返回 null=就绪；"compiling"=已触发自动编译（或正在编译），导出任务经
    /// SessionState 挂起、域重载后由本类自动续跑；其他=不可自动恢复的原因（导出
    /// 置 error 展示）。无订阅者（CustomStub 未安装）时视为就绪。</summary>
    public static Func<string> RuntimeReadyGate;

    /// <summary>导出前孤儿脚本引用自动清理钩子（参数 = 待导出场景路径列表）。
    /// 返回清理汇总文案（进导出日志；null/空=没有发现）。CustomStubOrphanRepair
    /// 注册；安全策略：删僵尸/空组件、复活合法载体，未知签名与缺失 prefab 实例
    /// 只报告不阻断导出。无订阅者时导出行为不变。</summary>
    public static Func<List<string>, string> OrphanCleanHook;

    /// <summary>双 stub 道具自动修复钩子（2026-10-06 真机卡加载事故）：导出 prepare 前
    ///  由 LayoutEditorDualStubRepair 订阅（打开场景→PromoteDerivedStub→备份+保存，幂等）。
    ///  无订阅者时导出行为不变。</summary>
    public static Func<List<string>, string> DualStubCleanHook;

    /// <summary>统一运行时 DLL 编译状态钩子（deps 清单用；LayoutStubDllBuilder 注册，
    /// 返回 missing|stale|fresh）。无订阅者（CustomStub 未安装）返回 noStub。</summary>
    public static Func<string> RuntimeStageState;

    /// <summary>统一运行时 bundle 文件名（与 LayoutStubDllBuilder.RuntimeBundleName、
    /// Loader 的固定加载名三方同步的文件名契约——解耦故不硬引用，改动时三处同改）。</summary>
    private const string RuntimeBundleName = "webcustomstub_runtime";
    private static AssetBundleManifest _buildManifest;
    private static List<string> _builtBundleNames;
    private static List<string> _dependencyBundleNames;
    private static HashSet<string> _emptyOptionalBundles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Diagnostics.Stopwatch _phaseTimer = new System.Diagnostics.Stopwatch();
    private static readonly string[] StagePhases = {
        "queued", "starting", "compile", "preflight", "orphan-clean", "dual-stub-clean",
        "prepare", "build", "package", "zip", "restore"
    };
    private static List<SetExportStageDto> _stages = new List<SetExportStageDto>();

    private static readonly object _lock = new object();
    private static string _status = "idle"; // idle | running | done | error
    private static string _exportId = "";
    private const string SessionKey = "LayoutEditor.SetExport.Session";
    [Serializable]
    private class ExportSession
    {
        public SetExportStatusDto status;
        public string previousScene;
        public string prepareDiagnostic;
        public List<string> setNames;
        public List<string> selectedLevels;
        public string depsVersion;
        public PrepareResume prepareResume;
        public int prepareReloads;
        public long prepareStartedAt;
        public long savedAt;
        public long prepareWaitStartedAt;
    }
    private static string _prepareDiagnostic = "";
    // Replace only at committed boundaries; diagnostics inside a scene must not
    // persist its partially collected features or advance its cursor.
    [Serializable]
    private class PrepareResume
    {
        public int format;
        public string next;
        public List<ExportSceneStep> steps;
        public int index;
        public List<string> stubLines;
        public List<string> emptyOptionalBundles;
        public bool usesCustomStub;
    }
    private static PrepareResume _prepareResume;
    private static int _prepareReloads;
    private static long _prepareStartedAt;
    private static bool _prepareReopen;
    private static double _prepareReadyAt;
    private static long _prepareWaitStartedAt;
    private static long _sessionSavedAt;

    public static bool IsExportActive { get { lock (_lock) { return _status == "running"; } } }

    private static void PersistSession()
    {
        SessionState.SetString(SessionKey, JsonUtility.ToJson(new ExportSession {
            status = GetStatus(), previousScene = _resumePrevActive,
            prepareDiagnostic = _prepareDiagnostic,
            setNames = _setNames, selectedLevels = _selectedLevels, depsVersion = _depsVersion,
            prepareResume = _prepareResume, prepareReloads = _prepareReloads,
            prepareStartedAt = _prepareStartedAt, savedAt = DateTime.UtcNow.Ticks,
            prepareWaitStartedAt = _prepareWaitStartedAt
        }));
    }
    private static string _setName = "";
    /** 本趟导出的关卡集列表（多集合并导出；单集 = 1 个元素）。 */
    private static List<string> _setNames = new List<string>();
    private static string _phase = "";
    private static string _message = "";
    private static string _error = "";
    private static string _zipFileName = "";
    private static string _zipAbsPath = "";
    private static int _fileCount;
    /** 本趟导出是否有场景用到 CustomStub（决定 zip 是否携带 runtime bundle）。 */
    private static bool _usesCustomStub;
    /** 导出模式：levels | deps | all。 */
    private static string _mode = "all";
    /** 本趟依赖包打包版本（deps 模式；独立于运行时 SSOT 版本，默认 1.0.0）。 */
    private static string _depsVersion = "1.0.0";
    /** 逐关卡选择性导出（v1 仅单集；元素 = 场景名；null = 全量导出）。 */
    private static List<string> _selectedLevels;

    // ---- 逐关卡导出：LevelSetInfoSO.levelInfos 临时改写 / 还原 / 崩溃自愈 ----
    /** 当前被改写的 LevelSetInfoSO 资产路径（null = 本趟无改写）。 */
    private static string _setInfoMutatedAssetPath;
    /** 被改写的关卡集名（备份文件名后缀）。 */
    private static string _setInfoMutatedSetName;
    /** 改写前的原始 levelInfos 引用（数组本体未动，仅替换字段，可直接写回）。 */
    private static LevelInfoSO[] _setInfoSavedLevelInfos;

    // ---- 挂起导出续跑（自动编译闭环：RunExport 闸口挂起 → 域重载后续跑） ----
    /** SessionState：挂起任务参数（setNames '\t' mode '\t' depsVersion '\t' sel=逗号连接场景名；
     *  sel= 段为逐关卡导出新增，旧格式无此段，解析端双格式兼容）。 */
    private const string PendingKey = "LayoutEditor.SetExport.Pending";
    /** SessionState：挂起时刻 ticks（超时判定用）。 */
    private const string PendingAtKey = "LayoutEditor.SetExport.PendingAt";
    private const string PendingStagesKey = "LayoutEditor.SetExport.PendingStages";

    [Serializable]
    private class PendingStagesSnapshot
    {
        public string setName;
        public string mode;
        public List<SetExportStageDto> stages;
    }
    /** 续跑轮询的下次检查时刻（EditorApplication.timeSinceStartup）。 */
    private static double _resumeNextCheck;
    /** 当前 running 状态是「闸口挂起等编译」而非真实导出（区分新任务接管与自身挂起态，
     *  防续跑轮询误清挂起任务）。 */
    private static bool _deferredCompile;

    // ---- 导出准备按场景让出一帧（等 sceneOpened 的 delayCall 落定后再 DeInit/保存）----
    private static bool _exportYielding;
    private static bool _commonWMenuBusy;
    private static bool _depsYield;
    private static string _resumePrevActive;
    private static List<string> _prepareSetNames;
    private static string _prepareJoinedName;
    private static HashSet<string> _prepareIncluded;
    private static List<KeyValuePair<string, List<string>>> _preparePerSetScenes;
    private static List<string> _prepareStubLines;
    private static List<ExportSceneStep> _prepareSteps;
    private static int _prepareIndex;

    [Serializable]
    private class ExportSceneStep
    {
        public string setName;
        public string scenePath;
        public int index;
        public int total;
    }

    static LayoutEditorSetExporter()
    {
        RestoreSession();
        RestorePendingStages();
        AssemblyReloadEvents.beforeAssemblyReload -= LogBeforeAssemblyReload;
        AssemblyReloadEvents.beforeAssemblyReload += LogBeforeAssemblyReload;
        // 域重载后自动续跑挂起的导出（统一运行时自动编译闭环的收尾）
        EditorApplication.delayCall += ResumePendingExport;
        // 逐关卡导出崩溃自愈：上次导出异常中断（Unity 被杀/断电）时还原被临时
        // 过滤的 LevelSetInfo（备份在 LayoutEditorExports/ 下持久保存）。
        EditorApplication.delayCall += RecoverSetInfoBackups;
    }

    private static void RestoreSession()
    {
        var json = SessionState.GetString(SessionKey, "");
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            var session = JsonUtility.FromJson<ExportSession>(json);
            if (session == null || session.status == null) return;
            var saved = session.status;
            _exportId = saved.exportId;
            _status = saved.status;
            _setName = saved.setName;
            _mode = saved.mode;
            _phase = saved.phase;
            _message = saved.message;
            _error = saved.error;
            _zipFileName = saved.zipFileName;
            _fileCount = saved.fileCount;
            _stages = saved.stages ?? new List<SetExportStageDto>();
            _resumePrevActive = session.previousScene;
            _prepareDiagnostic = session.prepareDiagnostic ?? "";
            _setNames = session.setNames ?? new List<string>();
            _selectedLevels = session.selectedLevels != null && session.selectedLevels.Count > 0
                ? session.selectedLevels : null;
            _depsVersion = session.depsVersion;
            _prepareResume = session.prepareResume;
            _prepareReloads = session.prepareReloads;
            _prepareStartedAt = session.prepareStartedAt;
            _sessionSavedAt = session.savedAt;
            _prepareWaitStartedAt = session.prepareWaitStartedAt;
            if (_status == "running" && string.IsNullOrEmpty(SessionState.GetString(PendingKey, "")))
            {
                // Suppress scene repair hooks before any recovery delayCall runs.
                LayoutEditorPseudoReload.ExportBuildInProgress = true;
                EditorApplication.delayCall += RecoverInterruptedExport;
            }
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex) { Debug.LogException(ex); }
    }

    private static void RecoverInterruptedExport()
    {
        if (_status != "running") return;
        try
        {
            if (TryResumePreparedExport()) return;
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            RecordExportError("导出准备恢复失败：" + ex.Message, false);
            Debug.LogException(ex);
        }
        var previousMessage = _message;
        var previousStatus = _status;
        var previousPhase = _phase;
        var previousExportId = _exportId;
        var previousSet = _setName;
        var previousProgress = GetStageProgressSummary();
        var previousDiagnostic = _prepareDiagnostic;
        var detail = !string.IsNullOrEmpty(_error) ? _error : "导出因域重载中断（阶段 " + previousPhase + "；" + previousMessage
            + "；进度 " + previousProgress + "；最后 prepare 步骤 " + previousDiagnostic
            + "），未自动重新构建；请检查 logs/layout_editor.log 中的 SetExporter 诊断后重试。";
        var diagnostic = "[SetExporter] recovered interrupted exportId=" + previousExportId
            + " status=" + previousStatus + " phase=" + previousPhase + " set=" + previousSet
            + " message=" + previousMessage + " progress=" + previousProgress
            + " lastPrepareStep=" + previousDiagnostic;
        LayoutEditorLog.LogWarning(diagnostic);
        Debug.LogWarning(diagnostic);
        RecordExportError(detail, false);
        RecoverSetInfoBackups(true);
        FinishExportSession();
    }

    private static bool TryResumePreparedExport()
    {
        if (!string.IsNullOrEmpty(_error) || _mode == "deps"
            || (_phase != "preflight" && _phase != "orphan-clean"
                && _phase != "dual-stub-clean" && _phase != "prepare"))
            return false;
        if (_prepareResume == null || _prepareResume.format != 1)
        {
            RecordExportError("导出准备检查点无效，已停止自动恢复：缺少兼容的准备快照", false);
            return false;
        }
        if (_prepareReloads >= 3 || _prepareStartedAt <= 0
            || _prepareStartedAt > DateTime.UtcNow.Ticks || _prepareReloads < 0
            || DateTime.UtcNow.Ticks - _prepareStartedAt > TimeSpan.TicksPerMinute * 30)
        {
            RecordExportError("导出准备自动恢复已达上限（最多 3 次域重载、总计 30 分钟），请检查 Unity Console 后重试。", false);
            return false;
        }
        _prepareReloads++;
        // GetStatus persisted the active Stopwatch value. Only add the unloaded gap.
        lock (_lock)
        {
            var stage = FindStageLocked(_phase);
            if (stage != null && _sessionSavedAt > 0)
                stage.elapsedMs += Math.Max(0, DateTime.UtcNow.Ticks - _sessionSavedAt) / TimeSpan.TicksPerMillisecond;
            _phaseTimer.Reset();
            _phaseTimer.Start();
        }
        _prepareReopen = true;
        LayoutEditorPseudoReload.ExportBuildInProgress = true;
        var message = "[SetExporter] resume prepare exportId=" + _exportId
            + " reload=" + _prepareReloads + "/3 next=" + _prepareResume.next
            + " index=" + _prepareResume.index;
        LayoutEditorLog.LogWarning(message);
        Debug.LogWarning(message);
        SetPhase(_phase, "域重载后自动恢复导出准备（" + _prepareReloads + "/3）…");
        PersistSession();
        ScheduleExportContinuation();
        return true;
    }

    private static string ValidatePrepareResume()
    {
        var resume = _prepareResume;
        if (resume == null || resume.format != 1) return "缺少兼容的准备快照";
        if (_mode != "levels" && _mode != "all") return "导出模式不匹配";
        if (_setNames == null || _setNames.Count == 0
            || string.Join("+", _setNames.ToArray()) != _setName) return "关卡集列表不匹配";
        var sets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setName in _setNames)
            if (string.IsNullOrEmpty(setName) || setName.IndexOf('/') >= 0 || setName.IndexOf('\\') >= 0
                || setName == "." || setName == ".." || !sets.Add(setName)
                || !AssetDatabase.IsValidFolder(LevelSetsRoot + "/" + setName)) return "关卡集不存在或重复";
        if (resume.stubLines == null || resume.emptyOptionalBundles == null) return "准备集合缺失";
        foreach (var bundle in resume.emptyOptionalBundles)
        {
            if (string.IsNullOrEmpty(bundle)) return "空包列表无效";
            var slash = bundle.IndexOf('/');
            if (slash < 1 || !sets.Contains(bundle.Substring(0, slash))
                || bundle.IndexOf("..", StringComparison.Ordinal) >= 0 || bundle.IndexOf('\\') >= 0)
                return "空包不属于本次关卡集";
        }
        if (_selectedLevels != null && _selectedLevels.Count == 0) _selectedLevels = null;
        if (_selectedLevels != null)
        {
            List<string> normalized;
            var selectionError = NormalizeSelectedLevels(_setNames, _mode, _selectedLevels, out normalized);
            if (selectionError != null) return selectionError;
            _selectedLevels = normalized;
        }
        if (resume.next == "preflight" || resume.next == "scenes")
            return resume.index == 0 && resume.stubLines.Count == 0 && !resume.usesCustomStub
                && (resume.steps == null || resume.steps.Count == 0) ? null : "预检快照包含场景进度";
        if (resume.next != "prepare" && resume.next != "build-ready") return "未知恢复位置";
        if (resume.steps == null || resume.steps.Count == 0 || resume.index < 0
            || resume.index > resume.steps.Count
            || (resume.next == "build-ready" && resume.index != resume.steps.Count)) return "场景游标越界";
        var expected = new List<ExportSceneStep>();
        foreach (var setName in _setNames)
        {
            var scenes = CollectScenePaths(LevelSetsRoot + "/" + setName);
            foreach (var scenePath in scenes)
                if (_selectedLevels == null || _selectedLevels.Contains(Path.GetFileNameWithoutExtension(scenePath)))
                    expected.Add(new ExportSceneStep { setName = setName, scenePath = scenePath });
            if (!expected.Exists(s => s.setName == setName)) return "关卡集没有入选场景";
        }
        if (expected.Count != resume.steps.Count) return "场景列表已变化";
        var completed = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < expected.Count; i++)
        {
            var step = resume.steps[i];
            if (step == null || step.setName != expected[i].setName || step.scenePath != expected[i].scenePath
                || step.index != i + 1 || step.total != expected.Count) return "场景列表或顺序不匹配";
            if (i < resume.index)
                completed.Add(step.setName + "|" + Path.GetFileNameWithoutExtension(step.scenePath));
        }
        var manifests = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in resume.stubLines)
        {
            var parts = (line ?? "").Split('|');
            if (parts.Length != 3 || string.IsNullOrEmpty(parts[2])
                || !completed.Contains(parts[0] + "|" + parts[1])
                || !manifests.Add(parts[0] + "|" + parts[1])) return "清单包含未提交场景或重复条目";
        }
        return resume.usesCustomStub == (resume.stubLines.Count > 0) ? null : "运行时特征标记不匹配";
    }

    private static void CommitPrepareResume(string next)
    {
        _prepareResume = new PrepareResume {
            format = 1, next = next, steps = _prepareSteps == null ? null : new List<ExportSceneStep>(_prepareSteps),
            index = _prepareIndex,
            stubLines = _prepareStubLines == null ? new List<string>() : new List<string>(_prepareStubLines),
            emptyOptionalBundles = new List<string>(_emptyOptionalBundles), usesCustomStub = _usesCustomStub
        };
        PersistSession();
    }

    private static void RestorePrepareCursor()
    {
        _prepareSetNames = new List<string>(_setNames);
        _prepareJoinedName = string.Join("+", _setNames.ToArray());
        _prepareIncluded = _selectedLevels == null ? null
            : new HashSet<string>(_selectedLevels, StringComparer.Ordinal);
        _prepareSteps = new List<ExportSceneStep>(_prepareResume.steps);
        _prepareIndex = _prepareResume.index;
        SetStageProgress(_prepareIndex, _prepareSteps.Count);
        _prepareStubLines = new List<string>(_prepareResume.stubLines);
        _emptyOptionalBundles = new HashSet<string>(_prepareResume.emptyOptionalBundles, StringComparer.OrdinalIgnoreCase);
        _usesCustomStub = _prepareResume.usesCustomStub;
        _preparePerSetScenes = new List<KeyValuePair<string, List<string>>>();
        foreach (var setName in _setNames)
        {
            var scenes = new List<string>();
            foreach (var step in _prepareSteps)
                if (step.setName == setName) scenes.Add(step.scenePath);
            _preparePerSetScenes.Add(new KeyValuePair<string, List<string>>(setName, scenes));
        }
    }

    private static string GetStageProgressSummary()
    {
        lock (_lock)
        {
            var stage = FindStageLocked(_phase);
            if (stage == null) return "unknown";
            return stage.completed + "/" + stage.total;
        }
    }

    private static void PrepareCheckpoint(string step)
    {
        var message = "prepare checkpoint exportId=" + _exportId + " scene="
            + (_prepareSteps != null && _prepareIndex >= 0 && _prepareIndex < _prepareSteps.Count
                ? _prepareSteps[_prepareIndex].scenePath : "<unknown>") + " step=" + step;
        _prepareDiagnostic = message;
        PersistSession();
        LayoutEditorLog.Log(message);
    }

    private static void LogBeforeAssemblyReload()
    {
        try
        {
            if (_status != "running") return;
            PersistSession();
            LayoutEditorPseudoReload.ExportBuildInProgress = true;
            var activeScene = EditorSceneManager.GetActiveScene();
            var prepareScene = _prepareSteps != null && _prepareIndex >= 0
                && _prepareIndex < _prepareSteps.Count ? _prepareSteps[_prepareIndex].scenePath : "<not available after reload>";
            var message = "[SetExporter] before assembly reload exportId=" + _exportId
                + " set=" + _setName + " phase=" + _phase + " message=" + _message
                + " lastPrepareStep=" + _prepareDiagnostic
                + " prepareScene=" + prepareScene + " activeScene=" + activeScene.path
                + " prepareIndex=" + _prepareIndex + "/"
                + (_prepareSteps == null ? 0 : _prepareSteps.Count)
                + " exportYielding=" + _exportYielding + " depsYield=" + _depsYield
                + " pendingCompile=" + !string.IsNullOrEmpty(SessionState.GetString(PendingKey, ""))
                + " isCompiling=" + EditorApplication.isCompiling
                + " isUpdating=" + EditorApplication.isUpdating;
            LayoutEditorLog.LogWarning(message);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] failed to record pre-reload diagnostics: " + ex);
        }
    }

    /// <summary>CustomStub tag 载体前缀（SpecificPseudoPrefabTag.prefabTag）。
    ///  与 CustomStub/EntryPoint.HealObject + loader 的解析保持同步；
    ///  新增 stub 类型时此处必须补前缀。</summary>
    private static readonly string[] CustomStubTagPrefixes =
    {
        "RandomCrate|", "WebBackpack|", "WebKillerGhost|", "TimedSwitch|", "PushablePot|", "SwitchReenable|", "WorldMapDressing|",
        "UtensilTiming|", "CameraOffset|", "SplitScreen|", "TravelatorReverse|", "TeleportalExitOnly|", "RatHeist|",
        "ConveyorDirectionSync|", "ConveyorServe|", "BLRelay|", "Coaxial|", "RandomTrigger|", "SpeedCtl|", "SpawnerBatch|", "Kettle|",
        "DirtyTeacup|", "SwitchTint|", "OrderSeq|", "HordeSuper|", "HordeSuperDoor|", "HordeOrderUI|",
    };

    /// <summary>tag 前缀 → 清单特征（v3.5.0 stub_levels.txt 数据源之一）。
    ///  新增 stub 类型时四处同步：① CustomStubTagPrefixes、② 本表、
    ///  ③ StubComponentFeatureMap、④ 运行时特征消费方（EntryPoint 逐关卡闸门）。</summary>
    private static readonly Dictionary<string, string> StubTagFeatureMap =
        new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "RandomCrate|", "crate" },
        { "WebBackpack|", "webbackpack" },
        { "WebKillerGhost|", "webkillerghost" },
        { "TimedSwitch|", "switch" },
        { "PushablePot|", "pushable" },
        { "SwitchReenable|", "switch" },
        { "WorldMapDressing|", "worldmap" },
        { "UtensilTiming|", "timing" },
        { "CameraOffset|", "camera" },
        { "SplitScreen|", "camera" },
        { "TravelatorReverse|", "travelator" },
        { "TeleportalExitOnly|", "teleportal" },
        { "RatHeist|", "rat" },
        { "ConveyorDirectionSync|", "conveyor" },
        { "ConveyorServe|", "conveyor" },
        { "BLRelay|", "blrelay" },
        { "Coaxial|", "coaxial" },
        { "RandomTrigger|", "randomtrigger" },
        { "SpeedCtl|", "speedctl" },
        { "SpawnerBatch|", "spawnerbatch" },
        { "Kettle|", "kettle" },
        { "DirtyTeacup|", "stub" },
        { "SwitchTint|", "switch" },
        { "OrderSeq|", "orderseq" },
        { "HordeSuper|", "hordesuper" },
        { "HordeSuperDoor|", "hordesuper" },
        { "HordeOrderUI|", "hordeui" },
    };

    /// <summary>CustomStub 命名空间组件名 → 清单特征（双通道兜底：tag 缺失/旧格式时
    ///  场景里烘焙的组件仍能标出该关卡用 stub）。</summary>
    private static readonly Dictionary<string, string> StubComponentFeatureMap =
        new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "RandomCrate", "crate" },
        { "WebBackpackStorage", "webbackpack" },
        { "WebKillerGhost", "webkillerghost" },
        { "TimedCookingSwitch", "switch" },
        { "PushablePot", "pushable" },
        { "SwitchReenable", "switch" },
        { "WorldMapDressing", "worldmap" },
        { "UtensilTimingConfig", "timing" },
        { "TravelatorReverser", "travelator" },
        { "TeleportalExitOnly", "teleportal" },
        { "RatHeist", "rat" },
        { "ConveyorDirectionSync", "conveyor" },
        { "ConveyorServe", "conveyor" },
        { "ButtonLogicRelay", "blrelay" },
        { "CoaxialButtonGroup", "coaxial" },
        { "RandomTrigger", "randomtrigger" },
        { "ButtonSpeedControl", "speedctl" },
        { "ButtonSpawnerBatch", "spawnerbatch" },
        { "AnimGridMemberSync", "animgrid" },
        { "SwitchStartVisual", "startvisual" },
        { "AnimPilotFloorMarker", "terminal" },
        { "Kettle", "kettle" },
        // 开关/压力地板调色（MPB 预览 + Play/真机状态切换）。
        { "SwitchTint", "switch" },
        // 完整 prefab（common04 克隆）CleanPlateStack 的服务端补盘/编辑预览初始化。
        // 不需要独立运行时特征；归入 stub 核心即可。
        { "CleanPlateStackSeeder", "stub" },
        // 茶杯洗涤链路：水槽茶杯化 / 单杯合并。归入 stub 核心（补丁与显隐校正
        // 在 EntryPoint 安装时无条件挂载；特征只负责清单激活）。
        { "TeacupSinkRebuilder", "stub" },
        { "DirtyTeacupMergeWatcher", "stub" },
        // 订单顺序（4.0.0.18（原 4.7.0））：关卡级出单序列接管（PseudoPrefabManager 物体上的
        // 纯数据组件 + OrderSeq| tag）。
        { "OrderSequenceSettings", "orderseq" },
        { "HordeOrderUILayout", "hordeui" },
    };

    /// <summary>扫描当前打开的场景是否用到 CustomStub（= 逐场景特征收集的非空判定）。
    ///  导出 prepare 阶段逐场景调用（场景此时已打开）；写回守卫
    ///  （CustomStubWriteBackGuard）在 Apply 完成后也复用本方法判定是否检查 stub。</summary>
    public static bool ActiveSceneUsesCustomStub()
    {
        return CollectActiveSceneStubFeatures().Count > 0;
    }

    /// <summary>逐场景收集 CustomStub 清单特征（v3.5.0，stub_levels.txt 数据源；
    ///  运行时 EntryPoint 据此做逐关卡零介入闸门与按特征挂载）。三通道：
    ///  ① stub tag 前缀（StubTagFeatureMap）；
    ///  ② 命名空间 CustomStub 的组件（StubComponentFeatureMap；未知类型按 "stub"
    ///     兜底 + 告警——防止新增组件漏映射导致该关卡被闸门误杀）；
    ///  ③ 无 tag 内容：web 大锅/可移动火锅（名字子串，镜像运行时 HotPot.IsLargePot
    ///     → hotpot/pushable）、web 大炮（SetupCannonStub 根 → cannon）、未绑定终端
    ///     （Terminal.m_pilotableObject==null → terminal）、初始关闭开关
    ///     （PseudoPrefabSwitchStub.startEnabled==false → startvisual）、动画组成员
    ///     （Design/Animated Objects 有组根 → animgrid）。
    ///  场景必须处于打开状态（导出 prepare 阶段逐场景调用）。</summary>
    public static List<string> CollectActiveSceneStubFeatures()
    {
        var feats = new HashSet<string>(StringComparer.Ordinal);
        if (LayoutEditorHordeOrderUIBake.HasPreparedDoors(UnityEngine.SceneManagement.SceneManager.GetActiveScene()))
            feats.Add("hordeui");
        var levelInfo = LayoutEditorLevelInfoResolver.ResolveForScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
        if (LayoutEditorSaladSauceFactory.UsesSauces(levelInfo)) feats.Add("saladsauce");
        if (LayoutEditorUnifiedHotdog.UsesAssembly(levelInfo)) feats.Add("unifiedhotdog");
        if (LayoutEditorCatalogApi.UsesCookedMixedBatter(levelInfo)) feats.Add("mixedbatter");

        // ① tag 通道
        foreach (var tag in UnityEngine.Object.FindObjectsOfType<LevelEditorStub.SpecificPseudoPrefabTag>())
        {
            var t = tag.prefabTag;
            if (string.IsNullOrEmpty(t))
                continue;
            foreach (var kv in StubTagFeatureMap)
            {
                if (t.StartsWith(kv.Key, StringComparison.Ordinal))
                {
                    feats.Add(kv.Value);
                    break;
                }
            }
        }

        // ② 组件通道 + 未绑定终端探测（Terminal.m_pilotableObject==null）
        foreach (var mb in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
        {
            if (mb == null)
                continue; // missing script
            var type = mb.GetType();
            if (type.Namespace == "CustomStub")
            {
                string f;
                if (StubComponentFeatureMap.TryGetValue(type.Name, out f))
                    feats.Add(f);
                else
                {
                    feats.Add("stub");
                    Debug.LogWarning("[SetExporter] 未知 CustomStub 组件未进特征表（按 stub 兜底，运行时激活核心但不确定子系统）: "
                        + type.Name + " @ " + mb.gameObject.name + "——请在 StubComponentFeatureMap 补映射");
                }
                continue;
            }
            if (type.Name == "Terminal")
            {
                var pilotable = type.GetField("m_pilotableObject",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (pilotable != null && pilotable.GetValue(mb) == null)
                    feats.Add("terminal");
            }
        }

        // ③ 无 tag 通道（续）：web 大锅/可移动火锅（名字子串镜像 HotPot.IsLargePot）
        foreach (var tr in UnityEngine.Object.FindObjectsOfType<Transform>())
        {
            var n = tr.name;
            if (n.IndexOf("pot_01_pushable", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("pushable_object", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                feats.Add("pushable");
                feats.Add("hotpot");
            }
            else if (n.IndexOf("large_pot", StringComparison.OrdinalIgnoreCase) >= 0)
                feats.Add("hotpot");
        }
        // Prepare removes preview children. Persisted SO identity survives both that
        // operation and user renames of the wrapper GameObject.
        foreach (var stub in UnityEngine.Object.FindObjectsOfType<PseudoPrefabStub>())
        {
            if (stub == null || stub.pseudoPrefabSO == null)
                continue;
            var prefabName = stub.pseudoPrefabSO.prefabName ?? "";
            if (prefabName.IndexOf("pot_01_pushable", StringComparison.OrdinalIgnoreCase) >= 0
                || prefabName.IndexOf("pushable_object", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                feats.Add("pushable");
                feats.Add("hotpot");
            }
            else if (prefabName.IndexOf("large_pot", StringComparison.OrdinalIgnoreCase) >= 0)
                feats.Add("hotpot");
            var terminal = stub as PseudoPrefabTerminalStub;
            if ((terminal != null || (prefabName.IndexOf("ControlTerminal", StringComparison.OrdinalIgnoreCase) >= 0
                && prefabName.IndexOf("_Marker", StringComparison.OrdinalIgnoreCase) < 0))
                && (terminal == null || terminal.pilotableObject == null))
                feats.Add("terminal");
        }
        // web 大炮（SetupCannonStub 根）
        if (UnityEngine.Object.FindObjectsOfType<LevelEditorStub.SetupCannonStub>().Length > 0)
            feats.Add("cannon");
        // 初始关闭开关及专用机器按钮（SwitchStartVisual 无 tag 自愈）
        foreach (var sw in UnityEngine.Object.FindObjectsOfType<LevelEditorStub.PseudoPrefabSwitchStub>())
        {
            if (sw != null && (!sw.startEnabled || LayoutEditorStubIO.IsMachineButton(sw)))
            {
                feats.Add("startvisual");
                break;
            }
        }
        // 动画组成员（Design/Animated Objects 组根 → AnimGridMemberSync 换装目标）
        var animatedRoot = GameObject.Find("Design/Animated Objects");
        if (animatedRoot != null && animatedRoot.transform.childCount > 0)
            feats.Add("animgrid");

        // Static PartSlotRespawnGuard has no scene component/tag to discover.
        // A web manifest hit lets EntryPoint.HealScene install the existing guard.
        var partSlotsRoot = GameObject.Find("Design/PartSlots");
        if (partSlotsRoot != null && partSlotsRoot.transform.childCount > 0)
            feats.Add("web");

        // 上游自定义内容通道：SetupCustom* 组件 / 分料机 / DestroyComponentOfChildStub
        // 以及 TriggerOnChild / Bellows / cobble 等伪 prefab 标签。运行时按特征挂载
        // 对应的 SetupCustom / upstream-pseudo 自愈模块（无这些内容的关卡零介入）。
        if (UnityEngine.Object.FindObjectsOfType<LevelEditorStub.SetupCustomPrefabStub>().Length > 0)
            feats.Add("setupcustom");
        if (UnityEngine.Object.FindObjectsOfType<LevelEditorStub.DestroyComponentOfChildStub>().Length > 0)
            feats.Add("destroychild");
        foreach (var mb in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
        {
            if (mb != null && mb.GetType().Name == "IngredientSplitter")
            {
                feats.Add("splitter");
                break;
            }
        }
        foreach (var tag in UnityEngine.Object.FindObjectsOfType<LevelEditorStub.SpecificPseudoPrefabTag>())
        {
            if (tag == null || string.IsNullOrEmpty(tag.prefabTag))
                continue;
            if (tag.prefabTag == "TriggerOnChild" || tag.prefabTag == "Bellows" || tag.prefabTag == "cobble")
                feats.Add("upstreampseudo");
        }

        // ④ commonW/common04/custom_content 素材引用通道（2026-10-06 空清单休眠→进图卡加载事故）：场景引用了
        //    commonW1/W2/W3... 素材时标 "web" 特征——commonW 包只由 Loader 激活时加载，
        //    无 CustomStub 玩法的关卡不标特征会让清单为空 → 加载器休眠 → commonW 不加载
        //    → 场景外部引用（cab）无法解析 → 进图卡加载。web 特征仅作激活信号（运行时
        //    无消费方，EntryPoint 对未知特征安全忽略）。
        try
        {
            var activeScenePath = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            if (AssetTextReferencesCommonW(activeScenePath))
                feats.Add("web");
        }
        catch
        {
        }

        return new List<string>(feats);
    }

    /// <summary>资产文本 guid 扫描：任一 guid 解析进 Assets/commonW* / Assets/common04 /
    ///  关卡集 custom_content（素材/材质/网格/SO）即认为该资产需要依赖包
    ///  （stub_levels.txt "web" 特征数据源）。场景与 LevelInfoSO 通用。</summary>
    private static bool AssetTextReferencesCommonW(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        string text;
        try { text = File.ReadAllText(AbsPath(assetPath)); }
        catch { return false; }
        if (string.IsNullOrEmpty(text))
            return false;
        foreach (Match m in Regex.Matches(text, @"guid:\s*([a-f0-9]{32})"))
        {
            var path = AssetDatabase.GUIDToAssetPath(m.Groups[1].Value);
            if (string.IsNullOrEmpty(path))
                continue;
            if (path.StartsWith("Assets/commonW", StringComparison.Ordinal)
                || path.StartsWith("Assets/common04", StringComparison.Ordinal)
                || path.IndexOf("/custom_content/", StringComparison.Ordinal) >= 0)
                return true;
        }
        return false;
    }

    /// <summary>该关 LevelInfoSO（recipes/allIngredients/matchlists）引用了 commonW 素材
    ///  （commonW3 自定义菜谱可能只出现在订单里，场景文本扫不到，需补此通道）。</summary>
    private static bool LevelInfoReferencesCommonW(string sceneAssetPath)
    {
        try
        {
            var info = LayoutEditorLevelInfoResolver.ResolveForScene(sceneAssetPath);
            if (info == null)
                return false;
            if (AssetTextReferencesCommonW(AssetDatabase.GetAssetPath(info)))
                return true;
            // 菜谱/食材资产内部引用 custom_content / common04（场景文本扫不到 GUID）。
            return LevelInfoReferencesCustomContent(info);
        }
        catch
        {
            return false;
        }
    }

    private static bool LevelInfoReferencesCustomContent(LevelInfoSO info)
    {
        var seen = new HashSet<ScriptableObject>();
        if (info.recipes != null)
            foreach (var r in info.recipes)
                if (ReferencesCustomContentDeep(r, seen)) return true;
        if (info.allIngredients != null)
            foreach (var r in info.allIngredients)
                if (ReferencesCustomContentDeep(r, seen)) return true;
        if (info.optionalRecipeMatchListItems != null)
            foreach (var r in info.optionalRecipeMatchListItems)
                if (ReferencesCustomContentDeep(r, seen)) return true;
        return false;
    }

    private static bool ReferencesCustomContentDeep(ScriptableObject so, HashSet<ScriptableObject> seen)
    {
        if (so == null || !seen.Add(so))
            return false;
        var path = AssetDatabase.GetAssetPath(so);
        if (!string.IsNullOrEmpty(path)
            && (path.IndexOf("/custom_content/", StringComparison.Ordinal) >= 0
                || path.StartsWith("Assets/common04", StringComparison.Ordinal)))
            return true;
        var pseudo = so as PseudoPrefabSO;
        if (pseudo != null && pseudo.asset != null)
        {
            var assetPath = AssetDatabase.GetAssetPath(pseudo.asset);
            if (!string.IsNullOrEmpty(assetPath)
                && (assetPath.IndexOf("/custom_content/", StringComparison.Ordinal) >= 0
                    || assetPath.StartsWith("Assets/common04", StringComparison.Ordinal)))
                return true;
        }
        var custom = so as CustomRecipeSO;
        if (custom == null)
            return false;
        if (custom.compositionSOs != null)
            foreach (var c in custom.compositionSOs)
                if (ReferencesCustomContentDeep(c, seen)) return true;
        if (LayoutEditorOptionalRecipe.IsAssembly(custom))
        {
            var refs = new System.Collections.Generic.List<UnityEngine.ScriptableObject>();
            LayoutEditorOptionalRecipe.CollectAssemblySoRefs(custom, refs);
            for (int i = 0; i < refs.Count; i++)
                if (ReferencesCustomContentDeep(refs[i], seen)) return true;
            var sandwich = custom as CustomRecipeOptionalSandwichSO;
            if (sandwich != null)
            {
                if (ReferencesCustomContentGo(sandwich.ingredientModels)) return true;
                if (ReferencesCustomContentGo(sandwich.sauceInPlateModels)) return true;
                if (ReferencesCustomContentGo(sandwich.sauceOnToastModels)) return true;
                if (ReferencesCustomContentGo(sandwich.wrongSauceInPlateModel)) return true;
                if (ReferencesCustomContentGo(sandwich.wrongSauceOnToastModel)) return true;
            }
        }
        else if (custom.optionalSOs != null)
            foreach (var c in custom.optionalSOs)
                if (ReferencesCustomContentDeep(c, seen)) return true;
        if (ReferencesCustomContentDeep(custom.modelSO, seen)) return true;
        if (ReferencesCustomContentDeep(custom.cookingStepSO, seen)) return true;
        if (ReferencesCustomContentDeep(custom.platingStepSO, seen)) return true;
        return false;
    }

    private static bool ReferencesCustomContentGo(GameObject go)
    {
        if (go == null)
            return false;
        var path = AssetDatabase.GetAssetPath(go);
        return !string.IsNullOrEmpty(path)
            && (path.IndexOf("/custom_content/", StringComparison.Ordinal) >= 0
                || path.StartsWith("Assets/common04", StringComparison.Ordinal));
    }

    private static bool ReferencesCustomContentGo(UnityEngine.Object[] arr)
    {
        if (arr == null)
            return false;
        for (int i = 0; i < arr.Length; i++)
        {
            if (ReferencesCustomContentGo(arr[i] as GameObject))
                return true;
        }
        return false;
    }

    // Application.dataPath 仅主线程可用；导出下载 fast-path 在监听线程只读缓存。
    private static volatile string s_exportRootAbsPath;

    public static void PrecomputeExportRootPath()
    {
        if (!string.IsNullOrEmpty(s_exportRootAbsPath))
            return;
        var dataPath = Application.dataPath.Replace('\\', '/');
        var root = Path.GetDirectoryName(dataPath);
        s_exportRootAbsPath = (root ?? "").Replace('\\', '/') + "/" + ExportRootDir;
    }

    public static string ExportRootAbsPath()
    {
        PrecomputeExportRootPath();
        return s_exportRootAbsPath;
    }

    /// <summary>状态快照（监听线程安全读取）。</summary>
    public static SetExportStatusDto GetStatus()
    {
        lock (_lock)
        {
            return new SetExportStatusDto
            {
                status = _status,
                exportId = _exportId,
                setName = _setName,
                phase = _phase,
                mode = _mode,
                stages = SnapshotStagesLocked(),
                message = _message,
                error = _error,
                zipFileName = _zipFileName,
                fileCount = _fileCount
            };
        }
    }

    /// <summary>启动导出任务（主线程调用）。返回 null 表示已启动，否则为错误信息。
    /// mode：levels（仅关卡集）| deps（仅依赖包）| all（全部一起，默认/未知回落 all）。</summary>
    public static string StartExport(string setName)
    {
        return StartExport(setName, "all");
    }

    public static string StartExport(string setName, string mode)
    {
        var list = new List<string>();
        if (!string.IsNullOrEmpty(setName))
            list.Add(setName);
        return StartExport(list, mode);
    }

    /// <summary>多集合并导出：一次打包多个关卡集到同一 zip（OC2DIYLevel/levels/&lt;set1&gt;/、
    /// levels/&lt;set2&gt;/… 并列，依赖包只带一份）。单集时行为与旧接口完全一致。
    /// deps 模式与集无关（统一运行时依赖包），多于一个集时只取第一个。</summary>
    public static string StartExport(List<string> setNames, string mode)
    {
        return StartExport(setNames, mode, null);
    }

    /// <summary>deps 模式可带依赖包打包版本（depsVersion，独立于运行时/关卡集版本，
    /// 规范化见 NormalizeDepsVersion）；其余模式忽略该参数。</summary>
    public static string StartExport(List<string> setNames, string mode, string depsVersion)
    {
        return StartExport(setNames, mode, depsVersion, null);
    }

    /// <summary>逐关卡选择性导出（v1 仅单集）：selectedLevels = 场景名清单
    /// （LevelInfoSO.sceneName / scenes/ 文件名去扩展），null/空 = 全量导出。
    /// 部分导出时 info_&lt;set&gt; 内 levelInfos 临时过滤为入选关卡（构建后还原，
    /// 见 ApplyLevelSelectionFilter），zip 只携带入选 s_* bundle。</summary>
    public static string StartExport(List<string> setNames, string mode, string depsVersion,
        List<string> selectedLevels)
    {
        return StartExport(setNames, mode, depsVersion, selectedLevels, null);
    }

    private static string StartExport(List<string> setNames, string mode, string depsVersion,
        List<string> selectedLevels, List<SetExportStageDto> resumedStages)
    {
        if (setNames == null || setNames.Count == 0)
            return "缺少关卡集标识。";
        lock (_lock)
        {
            if (_status == "running" && !(resumedStages != null && _deferredCompile))
                return "已有导出任务正在进行（" + _setName + "），请等待完成后再试。";
        }
        var webAssetStatus = LayoutEditorWebAssetExporter.GetStatus();
        if (webAssetStatus != null && webAssetStatus.status == "running")
            return "Web 资源导出正在进行中，请等待完成后再导出关卡集。";
        // 上次导出异常中断的 LevelSetInfo 备份先还原（此刻无导出在跑，安全）
        RecoverSetInfoBackups();
        var safeList = new List<string>();
        foreach (var raw in setNames)
        {
            if (string.IsNullOrEmpty(raw))
                continue;
            var safe = raw.Trim();
            if (safeList.Contains(safe))
                continue; // 去重（保序）
            safeList.Add(safe);
        }
        if (safeList.Count == 0)
            return "缺少关卡集标识。";
        var m = (mode ?? "all").Trim().ToLower();
        if (m != "levels" && m != "deps" && m != "all")
            m = "all";
        if (m == "deps" && safeList.Count > 1)
            safeList.RemoveRange(1, safeList.Count - 1); // 依赖包与集无关，取第一个

        foreach (var safe in safeList)
        {
            if (safe.IndexOf('/') >= 0 || safe.IndexOf('\\') >= 0 || safe == "." || safe == "..")
                return "关卡集标识非法：" + safe;
            if (!AssetDatabase.IsValidFolder(LevelSetsRoot + "/" + safe))
                return "关卡集不存在：" + safe;
        }

        // 选择清单校验/规范化：仅 levels/all 模式且单集时有效；全选 = 等价全量（置 null）。
        List<string> sel;
        var selErr = NormalizeSelectedLevels(safeList, m, selectedLevels, out sel);
        if (!string.IsNullOrEmpty(selErr))
            return selErr;

        if (m == "deps" && (depsVersion == null || depsVersion.Trim().Length == 0))
            depsVersion = StubVersionValue();
        var normalizedDepsVersion = NormalizeDepsVersion(m == "deps" ? depsVersion : null);
        lock (_lock)
        {
            if (_status == "running" && !(resumedStages != null && _deferredCompile))
                return "已有导出任务正在进行（" + _setName + "），请等待完成后再试。";
            _status = "running";
            if (resumedStages == null) _exportId = Guid.NewGuid().ToString("N");
            _setName = string.Join("+", safeList.ToArray());
            _setNames = safeList;
            _phase = "queued";
            _message = "任务已排队…";
            ResetStagesLocked(m);
            if (resumedStages != null)
            {
                foreach (var saved in resumedStages)
                {
                    var stage = FindStageLocked(saved.phase);
                    if (stage == null) continue;
                    stage.state = saved.state == "running" ? "done" : saved.state;
                    stage.elapsedMs = saved.elapsedMs;
                    stage.completed = saved.completed;
                    stage.total = saved.total;
                    stage.message = saved.message;
                }
            }
            var queued = FindStageLocked("queued");
            queued.state = "running";
            queued.message = _message;
            _phaseTimer.Reset();
            _phaseTimer.Start();
            _error = "";
            _zipFileName = "";
            _zipAbsPath = "";
            _fileCount = 0;
            _usesCustomStub = false;
            _mode = m;
            _depsVersion = normalizedDepsVersion;
            _deferredCompile = false;
            _selectedLevels = sel;
            // 逐关卡导出改写登记清零（此前已 RecoverSetInfoBackups，磁盘已自愈）
            _setInfoMutatedAssetPath = null;
            _setInfoMutatedSetName = null;
            _setInfoSavedLevelInfos = null;
            _prepareDiagnostic = "";
            _prepareResume = null;
            _prepareReloads = 0;
            _prepareStartedAt = 0;
            _prepareReopen = false;
            _prepareWaitStartedAt = 0;
            _prepareSteps = null;
            _prepareStubLines = null;
            _prepareIndex = 0;
        }
        if (resumedStages == null) _resumePrevActive = EditorSceneManager.GetActiveScene().path;
        PersistSession();
        EditorApplication.delayCall += RunExport;
        Debug.Log("[SetExporter] accepted exportId=" + _exportId + " set=" + _setName + " mode=" + _mode);
        return null;
    }

    /// <summary>校验并规范化逐关卡选择清单。返回 null 表示通过（outSelLevels =
    /// null 全量导出 / 非空部分导出）；返回非空字符串 = 错误信息（导出不启动）。</summary>
    private static string NormalizeSelectedLevels(List<string> safeList, string mode,
        List<string> selectedLevels, out List<string> outSelLevels)
    {
        outSelLevels = null;
        var normalized = new List<string>();
        if ((mode == "levels" || mode == "all")
            && selectedLevels != null && selectedLevels.Count > 0)
        {
            if (safeList.Count > 1)
                return "逐关卡选择性导出暂不支持多集合并导出（请单集导出；多集导出始终包含全部关卡）。";
            var sceneFiles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in CollectScenePaths(LevelSetsRoot + "/" + safeList[0]))
                sceneFiles.Add(Path.GetFileNameWithoutExtension(p));
            foreach (var raw in selectedLevels)
            {
                if (string.IsNullOrEmpty(raw))
                    continue;
                var s = raw.Trim();
                if (s.Length == 0 || normalized.Contains(s))
                    continue;
                if (s.IndexOf('/') >= 0 || s.IndexOf('\\') >= 0 || s == "." || s == "..")
                    return "所选关卡名非法：" + s;
                if (!sceneFiles.Contains(s))
                    return "所选关卡不存在：" + s + "（关卡集 " + safeList[0]
                        + " 的 scenes/ 下未找到对应场景）";
                normalized.Add(s);
            }
            if (normalized.Count == 0)
                return "所选关卡清单为空。";
            if (normalized.Count < sceneFiles.Count)
                outSelLevels = normalized; // 部分导出；全选 = null 全量
        }
        return null;
    }

    /// <summary>解析 zip 下载请求为绝对路径（监听线程调用，只做纯路径拼接 + 存在性检查，
    ///  不触碰 Unity API）。优先返回刚导出完成的产物，其次按文件名回退。</summary>
    public static string ResolveDownloadPath(string setName, string fileName)
    {
        lock (_lock)
        {
            if (_status == "done" && _setName == setName && !string.IsNullOrEmpty(_zipAbsPath)
                && File.Exists(_zipAbsPath))
                return _zipAbsPath;
        }
        if (string.IsNullOrEmpty(fileName) || fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0
            || fileName == "." || fileName == "..")
            return null;
        var candidate = ExportRootAbsPath() + "/" + fileName;
        return File.Exists(candidate) ? candidate : null;
    }

    private static void SetPhase(string phase, string message)
    {
        string previous = null;
        long elapsed = 0;
        lock (_lock)
        {
            if (_phase != phase)
            {
                previous = _phase;
                SealStageLocked("done");
                var old = FindStageLocked(previous);
                if (old != null) elapsed = old.elapsedMs;
                _phaseTimer.Reset();
                _phaseTimer.Start();
            }
            _phase = phase;
            _message = message;
            var stage = FindStageLocked(phase);
            if (stage != null)
            {
                if (stage.state != "error") stage.state = "running";
                stage.message = message;
            }
        }
        if (previous != null)
            Debug.Log("[SetExporter] 阶段耗时 " + previous + ": " + elapsed + " ms");
        Debug.Log("[SetExporter] exportId=" + _exportId + " " + phase + " · " + message);
        PersistSession();
    }

    // All stage helpers operate only on managed state while holding _lock.
    private static SetExportStageDto FindStageLocked(string phase)
    {
        foreach (var stage in _stages)
            if (stage.phase == phase) return stage;
        return null;
    }

    private static void ResetStagesLocked(string mode)
    {
        _stages = new List<SetExportStageDto>();
        foreach (var phase in StagePhases)
        {
            var skipped = mode == "deps" && (phase == "preflight" || phase == "orphan-clean"
                || phase == "dual-stub-clean" || phase == "prepare");
            _stages.Add(new SetExportStageDto {
                phase = phase, state = skipped ? "skipped" : "waiting",
                message = skipped ? "依赖包模式不适用" : ""
            });
        }
    }

    private static List<SetExportStageDto> SnapshotStagesLocked()
    {
        var result = new List<SetExportStageDto>();
        foreach (var stage in _stages)
            result.Add(new SetExportStageDto {
                phase = stage.phase, state = stage.state,
                elapsedMs = stage.elapsedMs + (stage.phase == _phase && _phaseTimer.IsRunning
                    ? _phaseTimer.ElapsedMilliseconds : 0),
                completed = stage.completed, total = stage.total, message = stage.message
            });
        return result;
    }

    private static void SealStageLocked(string state)
    {
        var stage = FindStageLocked(_phase);
        if (stage != null && _phaseTimer.IsRunning)
            stage.elapsedMs += _phaseTimer.ElapsedMilliseconds;
        _phaseTimer.Reset();
        if (stage != null && stage.state == "running") stage.state = state;
    }

    private static void SetStageProgress(int completed, int total)
    {
        lock (_lock)
        {
            var stage = FindStageLocked(_phase);
            if (stage == null) return;
            stage.total = Math.Max(0, total);
            stage.completed = Math.Max(0, Math.Min(completed, stage.total));
        }
    }

    private static void RecordExportError(string message, bool terminal)
    {
        lock (_lock)
        {
            if (string.IsNullOrEmpty(_error)) _error = message;
            var stage = FindStageLocked(_phase);
            if (stage != null) stage.message = message;
            SealStageLocked("error");
            if (terminal) CompleteStagesLocked();
        }
        PersistSession();
    }

    private static void CompleteStagesLocked()
    {
        ClearPendingExport();
        SealStageLocked("done");
        foreach (var stage in _stages)
            if (stage.state == "waiting") stage.state = "skipped";
        _status = string.IsNullOrEmpty(_error) ? "done" : "error";
        _phase = _status;
        _message = _status == "done" ? "导出完成：" + _zipFileName : _error;
        _deferredCompile = false;
    }

    private static void RunExport()
    {
        SetPhase("starting", "Unity 已开始执行：检查运行时编译状态…");
        _buildManifest = null;
        _builtBundleNames = null;
        _dependencyBundleNames = null;
        _emptyOptionalBundles.Clear();
        // 统一运行时就绪闸口：母本源码比 DLL 新（外部改码尚未编译）→ 自动触发编译，
        // 任务挂起（SessionState），域重载后 ResumePendingExport 自动续跑——导出不再
        // 因「尚未编译完成」报错中断。批处理（LayoutEditorBatchExport）同路径：挂起时
        // 状态非 done、exit 3，外层流水线等编译完成后再跑一遍即可。
        if (!TryGateRuntimeReady())
            return;
        // Scene-open repair hooks must not mutate scenes while prepare owns the scene lifecycle.
        LayoutEditorPseudoReload.ExportBuildInProgress = true;
        var setNames = new List<string>();
        List<string> selectedLevels = null;
        lock (_lock)
        {
            setNames.AddRange(_setNames);
            if (_selectedLevels != null)
                selectedLevels = new List<string>(_selectedLevels);
        }
        _exportYielding = false;
        _depsYield = false;
        try
        {
            var yielded = RunExportCore(setNames, selectedLevels);
            if (yielded)
                return;
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            RecordExportError(ex.Message, false);
        }
        if (_exportYielding)
            return;
        FinishExportSession();
    }

    private static void ScheduleExportContinuation()
    {
        _exportYielding = true;
        _prepareReadyAt = EditorApplication.timeSinceStartup + 0.5;
        if (_prepareWaitStartedAt == 0) _prepareWaitStartedAt = DateTime.UtcNow.Ticks;
        EditorApplication.update -= ContinueExportAfterPrepare;
        EditorApplication.update += ContinueExportAfterPrepare;
        PersistSession();
    }

    /// <summary>上一帧已经 DeInit。本帧先让已排队的场景回调跑完，再 DeInit 一次并继续。</summary>
    private static void ContinueExportAfterPrepare()
    {
        if (!_exportYielding)
            return;
        var waitExpired = DateTime.UtcNow.Ticks - _prepareWaitStartedAt > TimeSpan.TicksPerMinute * 5;
        if (!waitExpired)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating
                || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _prepareReadyAt = EditorApplication.timeSinceStartup + 0.5;
                return;
            }
            if (EditorApplication.timeSinceStartup < _prepareReadyAt) return;
        }
        EditorApplication.update -= ContinueExportAfterPrepare;
        _exportYielding = false;
        _prepareWaitStartedAt = 0;
        try
        {
            if (waitExpired)
                throw new Exception("等待 Unity 导入/编译结束超时（5 分钟），已停止导出，请检查 Unity Console。");
            if (_prepareReopen)
            {
                var invalid = ValidatePrepareResume();
                if (invalid != null)
                    throw new Exception("导出准备检查点无效，已停止自动恢复：" + invalid);
            }
            if (_prepareResume != null && _prepareResume.next == "preflight")
            {
                _prepareReopen = false;
                RunExportCore(new List<string>(_setNames), _selectedLevels);
                return;
            }
            if (_prepareResume != null && _prepareResume.next == "scenes")
            {
                _prepareReopen = false;
                _emptyOptionalBundles = new HashSet<string>(_prepareResume.emptyOptionalBundles, StringComparer.OrdinalIgnoreCase);
                BeginScenePreparation(new List<string>(_setNames), _selectedLevels);
                return;
            }
            if (_prepareReopen && _prepareResume != null)
            {
                RestorePrepareCursor();
                _prepareReopen = false;
                if (_prepareIndex < _prepareSteps.Count)
                {
                    OpenAndPrimeCurrentScene();
                    ScheduleExportContinuation();
                    return;
                }
                if (_prepareResume.next == "prepare")
                {
                    SavePreparedAssetsAndWait();
                    return;
                }
            }
            if (_prepareResume != null && _prepareResume.next == "build-ready")
            {
                FinishPreparedExport();
                FinishExportSession();
                return;
            }
            bool yielded;
            if (_depsYield)
            {
                _depsYield = false;
                LayoutEditorPseudoReload.ForcePrepareForExportStrict(false);
                ExportDepsOnly(_prepareSetNames != null && _prepareSetNames.Count > 0
                    ? _prepareSetNames[0] : _setNames[0], _depsVersion);
                yielded = false;
            }
            else
            {
                yielded = SettleCurrentAndMaybeContinue();
            }
            if (yielded)
                return;
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            RecordExportError(ex.Message, false);
            if (_prepareReopen) RecoverSetInfoBackups(true);
        }
        if (_exportYielding)
            return;
        FinishExportSession();
    }

    private static void FinishExportSession()
    {
        EditorApplication.update -= ContinueExportAfterPrepare;
        _exportYielding = false;
        _prepareWaitStartedAt = 0;
        _prepareReopen = false;
        _prepareResume = null;
        SetPhase("restore", "恢复导出前场景与预览…");
        try
        {
            EditorUtility.ClearProgressBar();
            // 逐关卡导出兜底还原（正常路径 FinishPreparedExport 内已还原；此处防异常逃逸）
            RestoreSetInfoMutation();
            if (!string.IsNullOrEmpty(_resumePrevActive) && File.Exists(AbsPath(_resumePrevActive))
                && EditorSceneManager.GetActiveScene().path != _resumePrevActive)
                EditorSceneManager.OpenScene(_resumePrevActive);
            LayoutEditorPseudoReload.ReloadPseudoAssetsFull();
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            RecordExportError("恢复场景失败：" + ex.Message, false);
            Debug.LogWarning("[SetExporter] 恢复场景失败：" + ex.Message);
        }
        _prepareSteps = null;
        _prepareStubLines = null;
        _preparePerSetScenes = null;
        _prepareIncluded = null;
        _prepareSetNames = null;
        lock (_lock)
        {
            CompleteStagesLocked();
        }
        LayoutEditorPseudoReload.ExportBuildInProgress = false;
        PersistSession();
    }

    /// <summary>导出前统一运行时就绪闸口。true=就绪继续导出；false=已挂起（编译已
    /// 触发，域重载后自动续跑）或已置 error。levels 没有 BeforeBuild staging，
    /// 闸口异常必须显式失败，不能把未知编译状态当作就绪。</summary>
    private static bool TryGateRuntimeReady()
    {
        var gate = RuntimeReadyGate;
        if (gate == null)
            return true;
        string verdict;
        try
        {
            // Persist before the gate can call Refresh/ImportAsset and unload this domain.
            SuspendForCompile();
            verdict = gate();
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            var error = "运行时编译状态校验失败：" + ex.Message;
            RecordExportError(error, true);
            Debug.LogWarning("[SetExporter] " + error);
            return false;
        }
        if (verdict == null)
        {
            ClearPendingExport();
            _deferredCompile = false;
            return true;
        }
        if (verdict != "compiling")
        {
            var error = "统一运行时未就绪：" + verdict;
            RecordExportError(error, true);
            Debug.LogWarning("[SetExporter] 导出未启动：" + error);
            return false;
        }
        SetPhase("compile", "等待运行时编译完成后继续导出…");
        SessionState.SetString(PendingStagesKey, JsonUtility.ToJson(new PendingStagesSnapshot {
            setName = _setName, mode = _mode, stages = GetStatus().stages
        }));
        ScheduleResumeRetry();
        return false;
    }

    private static void SuspendForCompile()
    {
        List<string> pendingSets;
        string mode;
        string depsVersion;
        List<string> pendingSelection;
        lock (_lock)
        {
            pendingSets = new List<string>(_setNames);
            mode = _mode;
            depsVersion = _depsVersion;
            pendingSelection = _selectedLevels != null
                ? new List<string>(_selectedLevels) : null;
        }
        PendingStagesSnapshot snapshot;
        lock (_lock)
        {
            _deferredCompile = true;
            snapshot = new PendingStagesSnapshot {
                setName = _setName, mode = _mode, stages = SnapshotStagesLocked()
            };
        }
        SessionState.SetString(PendingStagesKey, JsonUtility.ToJson(snapshot));
        SessionState.SetString(PendingAtKey, DateTime.UtcNow.Ticks.ToString());
        SessionState.SetString(PendingKey,
            string.Join("\t", pendingSets.ToArray()) + "\t" + mode + "\t" + (depsVersion ?? "")
            + "\t" + "sel=" + (pendingSelection != null ? string.Join(",", pendingSelection.ToArray()) : ""));
        PersistSession();
        ScheduleResumeRetry();
    }

    private static void RestorePendingStages()
    {
        if (string.IsNullOrEmpty(SessionState.GetString(PendingKey, ""))) return;
        PendingStagesSnapshot snapshot = null;
        try
        {
            snapshot = JsonUtility.FromJson<PendingStagesSnapshot>(SessionState.GetString(PendingStagesKey, ""));
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 恢复阶段记录失败：" + ex.Message);
        }
        long suspendedAt;
        long.TryParse(SessionState.GetString(PendingAtKey, "0"), out suspendedAt);
        // Stopwatch cannot survive domain reload. Only the suspended compile gap uses
        // persisted UTC wall time; clamp clock corrections to a nonnegative delta.
        var gapMs = suspendedAt > 0
            ? Math.Max(0L, (DateTime.UtcNow.Ticks - suspendedAt) / TimeSpan.TicksPerMillisecond) : 0L;
        lock (_lock)
        {
            _mode = snapshot != null && snapshot.mode != null ? snapshot.mode : "all";
            _setName = snapshot != null ? snapshot.setName : "";
            ResetStagesLocked(_mode);
            if (snapshot != null && snapshot.stages != null)
            {
                foreach (var saved in snapshot.stages)
                {
                    if (saved == null) continue;
                    var stage = FindStageLocked(saved.phase);
                    if (stage == null) continue;
                    stage.state = saved.state;
                    stage.elapsedMs = Math.Max(0L, saved.elapsedMs);
                    stage.completed = saved.completed;
                    stage.total = saved.total;
                    stage.message = saved.message;
                }
            }
            _phase = "compile";
            _message = "等待统一运行时编译完成（完成后自动继续导出）…";
            var compile = FindStageLocked("compile");
            compile.state = "running";
            compile.elapsedMs += gapMs;
            compile.message = _message;
            _phaseTimer.Reset();
            _phaseTimer.Start();
            _status = "running";
            _deferredCompile = true;
        }
    }

    private static void ClearPendingExport()
    {
        SessionState.SetString(PendingKey, "");
        SessionState.SetString(PendingAtKey, "");
        SessionState.SetString(PendingStagesKey, "");
    }

    /// <summary>域重载后自动续跑挂起的导出（编译完成 → 运行时就绪 → 重新走完整
    /// StartExport 链）。~1s 节流轮询；超时（5 分钟）或闸口报失败（编译错误）才置
    /// error 收场。</summary>
    private static void ResumePendingExport()
    {
        var pending = SessionState.GetString(PendingKey, "");
        if (string.IsNullOrEmpty(pending))
            return;
        bool superseded;
        lock (_lock)
        {
            // 已有新的导出任务接管（running 且非本任务挂起态），旧挂起任务作废
            superseded = _status == "running" && !_deferredCompile;
        }
        if (superseded) return;
        var gate = RuntimeReadyGate;
        string verdict = null;
        if (gate != null)
        {
            try { verdict = gate(); }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception ex) { verdict = "续跑闸口异常：" + ex.Message; }
        }
        if (verdict == null)
        {
            // Capture before StartExport resets state; restore inside its lock before delayCall.
            List<SetExportStageDto> resumedStages;
            lock (_lock) { resumedStages = SnapshotStagesLocked(); }
            var parts = pending.Split('\t');
            if (parts.Length < 3)
            {
                RecordExportError("自动续跑导出失败：挂起任务参数不完整。", true);
                return;
            }
            // 新格式末段 "sel=<逗号连接的场景名>"（逐关卡导出）；旧格式无此段。
            List<string> selectedLevels = null;
            var setCount = parts.Length - 2;
            var mode = parts[parts.Length - 2];
            var depsVersion = parts[parts.Length - 1];
            if (parts[parts.Length - 1].StartsWith("sel=", StringComparison.Ordinal))
            {
                if (parts.Length < 4)
                {
                    RecordExportError("自动续跑导出失败：挂起任务参数不完整。", true);
                    return;
                }
                var selRaw = parts[parts.Length - 1].Substring("sel=".Length);
                selectedLevels = new List<string>();
                foreach (var s in selRaw.Split(','))
                {
                    if (!string.IsNullOrEmpty(s))
                        selectedLevels.Add(s);
                }
                if (selectedLevels.Count == 0)
                    selectedLevels = null;
                setCount = parts.Length - 3;
                mode = parts[parts.Length - 3];
                depsVersion = parts[parts.Length - 2];
            }
            var setNames = new List<string>();
            for (var i = 0; i < setCount; i++)
            {
                if (!string.IsNullOrEmpty(parts[i]))
                    setNames.Add(parts[i]);
            }
            var err = StartExport(setNames, mode,
                string.IsNullOrEmpty(depsVersion) ? null : depsVersion, selectedLevels, resumedStages);
            if (!string.IsNullOrEmpty(err))
            {
                var error = "自动续跑导出失败：" + err;
                RecordExportError(error, true);
                Debug.LogWarning("[SetExporter] " + error);
            }
            else
                Debug.Log("[SetExporter] 统一运行时编译完成，已自动续跑导出（"
                    + string.Join("+", setNames.ToArray()) + "）");
            return;
        }
        if (verdict == "compiling")
        {
            long startedAt;
            long.TryParse(SessionState.GetString(PendingAtKey, "0"), out startedAt);
            if (startedAt > 0 && DateTime.UtcNow.Ticks - startedAt > TimeSpan.TicksPerMinute * 5)
            {
                ClearPendingExport();
                var error = "等待统一运行时自动编译超时（5 分钟），请查看 Unity Console 后重试导出。";
                RecordExportError(error, true);
                Debug.LogWarning("[SetExporter] " + error);
                return;
            }
            ScheduleResumeRetry();
            return;
        }
        ClearPendingExport();
        var failure = "统一运行时自动编译未完成：" + verdict;
        RecordExportError(failure, true);
        Debug.LogWarning("[SetExporter] " + failure);
    }

    private static void ScheduleResumeRetry()
    {
        _resumeNextCheck = EditorApplication.timeSinceStartup + 1.0;
        EditorApplication.update -= ResumeRetryTick;
        EditorApplication.update += ResumeRetryTick;
    }

    private static void ResumeRetryTick()
    {
        if (EditorApplication.timeSinceStartup < _resumeNextCheck)
            return;
        EditorApplication.update -= ResumeRetryTick;
        ResumePendingExport();
    }

    /// <summary>返回 true 表示已让出一帧，调用方不要收尾。</summary>
    private static bool RunExportCore(List<string> setNames, List<string> selectedLevels)
    {
        var mode = _mode;
        var joinedName = string.Join("+", setNames.ToArray());

        // 逐关卡选择（v1 仅单集；StartExport 已校验）：null = 全量导出。
        HashSet<string> includedSceneNames = null;
        if (selectedLevels != null && selectedLevels.Count > 0)
        {
            includedSceneNames = new HashSet<string>(selectedLevels, StringComparer.Ordinal);
            Debug.Log("[SetExporter] 逐关卡选择性导出：" + selectedLevels.Count + "/"
                + CollectScenePaths(LevelSetsRoot + "/" + setNames[0]).Count + " 关（"
                + string.Join(",", selectedLevels.ToArray()) + "）。");
        }

        // ---- 依赖包模式（deps）：不碰关卡场景，仅打包 OC2DIYLevelRuntimeWLoader/ 依赖 ----
        if (mode == "deps")
        {
            _prepareSetNames = setNames;
            SetPhase("build", "准备依赖包构建…");
            LayoutEditorPseudoReload.ForcePrepareForExportStrict(false);
            _depsYield = true;
            ScheduleExportContinuation();
            return true;
        }

        if (_prepareStartedAt == 0) _prepareStartedAt = DateTime.UtcNow.Ticks;
        SetPhase("preflight", "导出预检：检查可选空包与实际引用…");
        CommitPrepareResume("preflight");
        _emptyOptionalBundles = LayoutEditorOptionalBundlePreflight.Run(setNames);
        CommitPrepareResume("scenes");
        ScheduleExportContinuation();
        return true;
    }

    private static void BeginScenePreparation(List<string> setNames, List<string> selectedLevels)
    {
        var joinedName = string.Join("+", setNames.ToArray());
        HashSet<string> includedSceneNames = selectedLevels == null || selectedLevels.Count == 0 ? null
            : new HashSet<string>(selectedLevels, StringComparer.Ordinal);

        // ---- 1. prepare：逐集逐场景 Open → 清临时物体 → 重打 stub tag → Save ----
        var perSetScenes = new List<KeyValuePair<string, List<string>>>();
        // v3.5.0 逐关卡清单：每条 "集|关卡|特征1,特征2,..."（stub_levels.txt 数据源）。
        var stubManifestLines = new List<string>();
        var totalScenes = 0;
        foreach (var setName in setNames)
        {
            var scenes = CollectScenePaths(LevelSetsRoot + "/" + setName);
            if (scenes.Count == 0)
                throw new Exception("关卡集没有可用场景（" + LevelSetsRoot + "/" + setName
                    + "/scenes/ 为空）。");
            // 逐关卡导出：只准备/构建入选场景——被排除场景不打开不烘焙（落盘场景由
            // 写回链路保证无临时伪 prefab 实例，不打开即无内存态，构建安全），其
            // s_* 产物（若有历史 bundle 名）绝不进 zip。选择 ⇒ 单集（StartExport 已校验）。
            if (includedSceneNames != null)
            {
                scenes.RemoveAll(p => !includedSceneNames.Contains(Path.GetFileNameWithoutExtension(p)));
                if (scenes.Count == 0)
                    throw new Exception("逐关卡导出：选择清单未命中任何场景（" + LevelSetsRoot
                        + "/" + setName + "）。");
            }
            perSetScenes.Add(new KeyValuePair<string, List<string>>(setName, scenes));
            totalScenes += scenes.Count;
        }

        // ---- 0. orphan-clean：导出前自动清理场景孤儿脚本引用（磁盘文本级，此时场景
        //      尚未打开；安全策略经 OrphanCleanHook 钩子由 CustomStubOrphanRepair 提供，
        //      仅报告项不阻断导出）----
        if (OrphanCleanHook != null)
        {
            SetPhase("orphan-clean", "检查并清理孤儿脚本引用…");
            var allScenes = new List<string>();
            foreach (var pair in perSetScenes)
                foreach (var scenePath in pair.Value)
                {
                    var nativeInfo = LayoutEditorLevelInfoResolver.ResolveForScene(scenePath);
                    // Native mode components must be diagnosed, never removed as orphan tags.
                    if (nativeInfo == null || nativeInfo.levelType == LevelInfoSO.LevelType.Campaign)
                        allScenes.Add(scenePath);
                }
            try
            {
                var orphanSummary = OrphanCleanHook(allScenes);
                if (!string.IsNullOrEmpty(orphanSummary))
                    Debug.Log("[SetExporter] 导出前孤儿脚本清理:\n" + orphanSummary);
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (LayoutEditorExportPrepareException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SetExporter] 孤儿脚本清理异常（继续导出）: " + ex.Message);
            }
        }

        // ---- 0.5 dual-stub-clean：双 stub 道具自动修复（经 DualStubCleanHook 钩子由
        //      LayoutEditorDualStubRepair 提供：打开场景→清理基础 stub 组件对→保存）----
        if (DualStubCleanHook != null)
        {
            SetPhase("dual-stub-clean", "检查并修复双 Stub 道具（逐场景）…");
            var allScenesDual = new List<string>();
            foreach (var pair in perSetScenes)
                allScenesDual.AddRange(pair.Value);
            try
            {
                var dualStubSummary = DualStubCleanHook(allScenesDual);
                if (!string.IsNullOrEmpty(dualStubSummary))
                    Debug.Log("[SetExporter] 导出前双 stub 修复:\n" + dualStubSummary);
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (LayoutEditorExportPrepareException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SetExporter] 双 stub 修复异常（继续导出）: " + ex.Message);
            }
        }

        _prepareSetNames = setNames;
        _prepareJoinedName = joinedName;
        _prepareIncluded = includedSceneNames;
        _preparePerSetScenes = perSetScenes;
        _prepareStubLines = stubManifestLines;
        _prepareSteps = new List<ExportSceneStep>();
        var stepIndex = 0;
        foreach (var pair in perSetScenes)
        {
            foreach (var scenePath in pair.Value)
            {
                stepIndex++;
                var step = new ExportSceneStep();
                step.setName = pair.Key;
                step.scenePath = scenePath;
                step.index = stepIndex;
                step.total = totalScenes;
                _prepareSteps.Add(step);
            }
        }
        if (_prepareSteps.Count == 0)
            throw new Exception("没有可导出的场景。");
        _prepareIndex = 0;
        _prepareReopen = false;
        CommitPrepareResume("prepare");
        OpenAndPrimeCurrentScene();
        ScheduleExportContinuation();
    }


    private static void OpenAndPrimeCurrentScene()
    {
        var step = _prepareSteps[_prepareIndex];
        SetPhase("prepare", "准备场景 " + step.index + "/" + step.total + "（" + step.setName + "）："
            + Path.GetFileName(step.scenePath));
        SetStageProgress(_prepareIndex, _prepareSteps.Count);
        EditorUtility.DisplayProgressBar("导出关卡集 " + _prepareJoinedName,
            "准备场景 " + step.index + "/" + step.total + "…", (float)step.index / (step.total + 1));
        PrepareCheckpoint("OpenScene begin");
        var scene = EditorSceneManager.OpenScene(step.scenePath, OpenSceneMode.Single);
        PrepareCheckpoint("OpenScene complete");
        var nativeInfo = LayoutEditorLevelInfoResolver.ResolveForScene(step.scenePath);
        if (nativeInfo != null && nativeInfo.levelType != LevelInfoSO.LevelType.Campaign)
        {
            var nativeError = LayoutEditorNativeModeValidation.ValidateScene(scene, nativeInfo);
            if (nativeError != null) throw new Exception(nativeError);
        }
        PrepareCheckpoint("CommonW6Dependencies.SyncForScene begin");
        LayoutEditorCommonW6Dependencies.SyncForScene(
            scene, LayoutEditorLevelInfoResolver.ResolveForScene(step.scenePath));
        PrepareCheckpoint("CommonW6Dependencies.SyncForScene complete");
        PrepareCheckpoint("IngredientSplitterMigration begin");
        LayoutEditorIngredientSplitterMigration.MigrateOpenScene();
        PrepareCheckpoint("IngredientSplitterMigration complete");
        PrepareCheckpoint("LayoutMigrations begin");
        var migratedTeacupReturns = LayoutEditorLayoutMigrations.ApplyToOpenScene(scene);
        PrepareCheckpoint("LayoutMigrations complete");
        if (migratedTeacupReturns > 0)
            EditorSceneManager.MarkSceneDirty(scene);
        PrepareCheckpoint("PromoteAllDerivedStubs begin");
        var promotedRuntimes = LayoutEditorStubIO.PromoteAllDerivedStubsInScene();
        PrepareCheckpoint("PromoteAllDerivedStubs complete");
        if (promotedRuntimes > 0)
            EditorSceneManager.MarkSceneDirty(scene);
        PrepareCheckpoint("ForcePrepareForExportStrict begin");
        LayoutEditorPseudoReload.ForcePrepareForExportStrict(true);
        PrepareCheckpoint("ForcePrepareForExportStrict complete");
    }

    /// <summary>返回 true 表示又让出一帧。</summary>
    private static bool SettleCurrentAndMaybeContinue()
    {
        SettleCurrentScene();
        _prepareIndex++;
        SetStageProgress(_prepareIndex, _prepareSteps.Count);
        CommitPrepareResume("prepare");
        if (_prepareIndex < _prepareSteps.Count)
        {
            OpenAndPrimeCurrentScene();
            ScheduleExportContinuation();
            return true;
        }
        SavePreparedAssetsAndWait();
        return true;
    }

    private static void SavePreparedAssetsAndWait()
    {
        // Keep the completed prepare cursor recoverable while SaveAssets may import.
        PrepareCheckpoint("SaveAssets before build begin");
        AssetDatabase.SaveAssets();
        PrepareCheckpoint("SaveAssets before build complete");
        CommitPrepareResume("build-ready");
        ScheduleExportContinuation();
    }

    private static void SettleCurrentScene()
    {
        var step = _prepareSteps[_prepareIndex];
        SetPhase("prepare", "确认构建准备 " + step.index + "/" + step.total + "："
            + Path.GetFileName(step.scenePath));
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != step.scenePath)
        {
            PrepareCheckpoint("reopen active scene begin");
            scene = EditorSceneManager.OpenScene(step.scenePath, OpenSceneMode.Single);
            PrepareCheckpoint("reopen active scene complete");
        }
        PrepareCheckpoint("PancakeFill.SyncForScene begin");
        LayoutEditorPancakeFill.SyncForScene(scene,
            LayoutEditorLevelInfoResolver.ResolveForScene(step.scenePath));
        PrepareCheckpoint("PancakeFill.SyncForScene complete");
        var modeInfo = LayoutEditorLevelInfoResolver.ResolveForScene(step.scenePath);
        PrepareCheckpoint("OrderSequenceBake.Prepare begin");
        var preparedOrders = LayoutEditorOrderSequenceBake.Prepare(modeInfo);
        PrepareCheckpoint("OrderSequenceBake.Prepare complete");
        if (modeInfo != null)
        {
            PrepareCheckpoint("LevelModeStore.SyncSavedForScene begin");
            var modeError = LayoutEditorLevelModeStore.SyncSavedForScene(step.scenePath);
            PrepareCheckpoint("LevelModeStore.SyncSavedForScene complete");
            if (modeError != null)
                throw new Exception("模式配置同步失败：" + modeError);
            var nativeError = LayoutEditorNativeModeValidation.ValidateScene(scene, modeInfo);
            if (nativeError != null) throw new Exception(nativeError);
        }
        PrepareCheckpoint("ForcePrepareForExportStrict begin");
        LayoutEditorPseudoReload.ForcePrepareForExportStrict(true);
        PrepareCheckpoint("ForcePrepareForExportStrict complete");
        var superError = LayoutEditorHordeSuperBake.BakeSavedScene(scene);
        if (superError != null) throw new Exception("超级门烘焙失败：" + superError);
        PrepareCheckpoint("HudOrderLimits.BakeActiveScene begin");
        var hudWarn = LayoutEditorHudOrderLimits.BakeActiveScene();
        PrepareCheckpoint("HudOrderLimits.BakeActiveScene complete");
        if (!string.IsNullOrEmpty(hudWarn))
            Debug.LogWarning("[SetExporter] " + hudWarn);
        // 订单顺序（4.0.0.18（原 4.7.0））：导出前幂等烘焙（order_seq~/order_seq.json 为权威，
        // 禁用/缺失即清理场景残留）；必须在 CollectActiveSceneStubFeatures 之前——
        // orderseq 特征靠场景载体（组件/tag）识别。
        try
        {
            PrepareCheckpoint("OrderSequenceBake.ApplyPreparedForOpenScene begin");
            var orderInfo = LayoutEditorLevelInfoResolver.ResolveForScene(step.scenePath);
            if (orderInfo != null)
            {
                var orderSeqWarn = LayoutEditorOrderSequenceBake.ApplyPreparedForOpenScene(orderInfo, preparedOrders);
                PrepareCheckpoint("OrderSequenceBake.ApplyPreparedForOpenScene complete");
                if (!string.IsNullOrEmpty(orderSeqWarn))
                    throw new Exception(orderSeqWarn);
            }
        }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception e)
        {
            throw new Exception("订单顺序烘焙失败，已停止导出：" + e.Message, e);
        }
        PrepareCheckpoint("RefreshStubTagsInActiveScene begin");
        var retagged = LayoutEditorStubIO.RefreshStubTagsInActiveScene();
        PrepareCheckpoint("RefreshStubTagsInActiveScene complete");
        if (retagged > 0)
            Debug.Log("[SetExporter] 已重打 " + retagged + " 个 stub tag：" + step.scenePath);
        PrepareCheckpoint("CollectActiveSceneStubFeatures begin");
        var feats = CollectActiveSceneStubFeatures();
        PrepareCheckpoint("CollectActiveSceneStubFeatures complete count=" + feats.Count);
        if (!feats.Contains("web"))
        {
            PrepareCheckpoint("LevelInfoReferencesCommonW begin");
            var referencesCommonW = LevelInfoReferencesCommonW(step.scenePath);
            PrepareCheckpoint("LevelInfoReferencesCommonW complete result=" + referencesCommonW);
            if (referencesCommonW)
                feats.Add("web");
        }
        if (feats.Count > 0)
        {
            _prepareStubLines.Add(step.setName + "|" + Path.GetFileNameWithoutExtension(step.scenePath)
                + "|" + string.Join(",", feats.ToArray()));
            if (!_usesCustomStub)
            {
                _usesCustomStub = true;
                Debug.Log("[SetExporter] 检测到 CustomStub 用法（tag/组件/无 tag 内容）：" + step.scenePath);
            }
        }
        if (scene.isDirty || retagged > 0)
        {
            PrepareCheckpoint("SaveScenePrepared begin");
            LayoutEditorMissingScriptCleanup.RemoveMissingScripts(scene);
            LayoutEditorPseudoReload.SaveScenePrepared(scene, false);
            PrepareCheckpoint("SaveScenePrepared complete");
        }
        else
            Debug.Log("[SetExporter] 场景无磁盘变更，跳过 SaveScene：" + step.scenePath);
        LayoutEditorLayoutMigrations.CommitPending();
        PrepareCheckpoint("ValidateSceneForPlayerBuild begin");
        var buildWarnings = ValidateSceneForPlayerBuild(step.scenePath);
        PrepareCheckpoint("ValidateSceneForPlayerBuild scan complete warnings=" + buildWarnings.Count);
        foreach (var w in buildWarnings)
            Debug.LogWarning("[SetExporter] Player 构建校验: " + w);
        PrepareCheckpoint("ValidateSceneForPlayerBuild complete");
        var commonW1Info = DescribeCommonW1PrefabRefs(step.scenePath);
        if (!string.IsNullOrEmpty(commonW1Info))
            Debug.Log("[SetExporter] " + commonW1Info);
    }

    private static void FinishPreparedExport()
    {
        // From here onward a reload must fail closed: filtering/building is not replayable.
        _prepareResume = null;
        PersistSession();
        // ---- 1.5 逐关卡导出：levelInfos 临时过滤（info_<set> 构建产物随之为部分集；
        //      构建完成后在 finally 还原源资产，崩溃自愈见 RecoverSetInfoBackups）----
        if (_prepareIncluded != null)
            ApplyLevelSelectionFilter(_prepareSetNames[0], _prepareIncluded);

        try
        {
        var partialLevels = _prepareIncluded != null;
        Debug.Log("[SetExporter] 保留 bundle 与 manifest，复用 Unity 增量构建缓存。");

        // ---- 3. build：只构建本次关卡集（及 all 模式的 commonW / 运行时）----
        SetPhase("build", "构建本次 AssetBundle"
            + (_prepareIncluded != null ? "（" + _prepareIncluded.Count + " 关）" : "") + "…");
        foreach (var pair in _preparePerSetScenes)
        {
            LayoutEditorLevelAdminApi.EnsureSetInfoBundle(pair.Key);
            EnsureSceneBundleNames(pair.Key, pair.Value);
            foreach (var w in ValidateSetBundleNaming(pair.Key))
                Debug.LogWarning("[SetExporter] " + w);
        }
        if (_mode == "all" && BeforeBuild != null)
            BeforeBuild(_prepareSetNames[0]); // 钩子为统一运行时 staging，与集名无关，只调一次
        var bundleNames = CollectLevelBundleNames(_preparePerSetScenes, partialLevels);
        if (_mode == "all")
        {
            EnsureCommonWBundleNames();
            var depNames = CollectDependencyBundleNames();
            _dependencyBundleNames = depNames;
            for (int d = 0; d < depNames.Count; d++)
                AddBundleName(bundleNames, depNames[d]);
        }
        BuildListedBundles(bundleNames, true);
        if (_mode == "all")
        {
            var missingW = ValidateCommonWProducts();
            if (missingW.Count > 0)
                throw new Exception("commonW 构建产物缺失: " + string.Join("、", missingW.ToArray())
                    + "（源目录存在但未产出）");
        }
        foreach (var setName in _prepareSetNames)
        {
            if (ResolveBuiltSetBundleDir(setName) == null)
                throw new Exception("构建完成但没有输出目录 " + BundlesRoot + "/" + setName
                    + "（bundle 名可能未设置或与关卡集文件夹名不一致，如 latiao/* vs LaTiao/）。");
        }

        SetPhase("package", "按本次构建清单收集文件（保留缓存 manifest）…");

        // ---- 5. zip：新结构（整体解压到 BepInEx/plugins/ 即全部就位）----
        //   OC2DIYLevel/levels/<set1>/… <set2>/…   各集关卡 bundle（info_<set> / s_*）+ requires.txt（逐集）
        //   OC2DIYLevelRuntimeWLoader/…         仅 all 模式：Loader.dll + debugLog.dll + 配置
        //                                     + webcustomstub_runtime
        //                                     + commonW1/commonW2/...（依赖包只带一份）

        var entries = new List<LayoutEditorZipWriter.ZipEntrySource>();
        foreach (var setName in _prepareSetNames)
        {
            var absOutDir = ResolveBuiltSetBundleDir(setName);
            if (absOutDir == null)
                throw new Exception("没有可打包的 bundle 目录（" + setName + "）。");
            var payloads = new List<string>();
            foreach (var bundleName in _builtBundleNames)
            {
                if (bundleName.StartsWith(setName + "/", StringComparison.OrdinalIgnoreCase))
                    payloads.Add(AbsPath(BundlesRoot) + "/" + bundleName);
            }
            // 旧体系 per-set runtime bundle 已废除，若产物里残留 runtime 文件一律剔除
            // （统一运行时改由依赖包 OC2DIYLevelRuntimeWLoader/webcustomstub_runtime 分发）。
            payloads.RemoveAll(p =>
                string.Equals(Path.GetFileName(p), "runtime", StringComparison.OrdinalIgnoreCase));
            if (payloads.Count == 0)
                throw new Exception("清理后没有可打包的 bundle 文件（" + setName + "）。");
            var infoFile = "info_" + setName;
            if (!payloads.Exists(p => string.Equals(Path.GetFileName(p), infoFile, StringComparison.OrdinalIgnoreCase)))
                throw new Exception("zip 内未找到 " + infoFile
                    + "——OC2DIYLevel 将无法加载关卡集 info bundle（LevelInfo/地板材质等会缺失）。"
                    + " 请确认关卡集根目录 AssetBundle = " + setName + "/info_" + setName);

            // 关卡 bundle → OC2DIYLevel/levels/<set>/（模组从此固定路径读关卡）
            foreach (var p in payloads)
                entries.Add(new LayoutEditorZipWriter.ZipEntrySource(
                    "OC2DIYLevel/levels/" + setName + "/" + Path.GetFileName(p), p));

            // requires.txt：本关卡集要求的依赖包版本（= 统一运行时 SSOT 版本）；
            // Loader 用自身 PluginVersion semver 比较，< 时警告跳过 stub 支持。
            var requiresAbs = WriteRequiresFile(setName);
            if (!string.IsNullOrEmpty(requiresAbs))
                entries.Add(new LayoutEditorZipWriter.ZipEntrySource(
                    "OC2DIYLevel/levels/" + setName + "/requires.txt", requiresAbs));

            // stub_levels.txt（v3.5.0 逐关卡清单）：loader/EntryPoint 据此做逐关卡
            // 零介入闸门（清单未命中的场景不扫描/不探测/不装补丁）与按特征挂载。
            // 每个集都写（含空清单）——文件缺失会被 loader 按「旧版导出」处理。
            var prefix = setName + "|";
            var levelLines = _prepareStubLines.FindAll(l => l.StartsWith(prefix, StringComparison.Ordinal));
            var manifestAbs = WriteStubLevelsFile(setName, levelLines);
            if (!string.IsNullOrEmpty(manifestAbs))
                entries.Add(new LayoutEditorZipWriter.ZipEntrySource(
                    "OC2DIYLevel/levels/" + setName + "/stub_levels.txt", manifestAbs));
        }

        // all 模式：附带依赖包 OC2DIYLevelRuntimeWLoader/（commonW2 随任一集引用按需）
        if (_mode == "all")
            AddDependencyEntries(entries, _prepareSetNames, false);

        var zipFileName = BuildZipFileName(_prepareSetNames, _mode);
        var zipAbsPath = ExportRootAbsPath() + "/" + zipFileName;
        SetPhase("zip", "生成 zip：" + zipFileName + "（" + entries.Count + " 个文件）…");
        LayoutEditorZipWriter.WriteZip(zipAbsPath, entries);

        lock (_lock)
        {
            _zipFileName = zipFileName;
            _zipAbsPath = zipAbsPath;
            _fileCount = entries.Count;
            _message = "导出完成：" + zipFileName;
        }
        }
        finally
        {
            // 逐关卡导出：还原 LevelSetInfoSO.levelInfos（源资产零残留）。
            RestoreSetInfoMutation();
        }
    }

    private static void AddBundleName(List<string> names, string bundleName)
    {
        if (names == null || string.IsNullOrEmpty(bundleName))
            return;
        var normalized = bundleName.Replace('\\', '/').ToLowerInvariant();
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], normalized, StringComparison.OrdinalIgnoreCase))
                return;
        }
        names.Add(normalized);
    }

    /// <summary>本次关卡集要构建的 bundle。partial 时不含未勾选的纯场景包。</summary>
    private static List<string> CollectLevelBundleNames(
        List<KeyValuePair<string, List<string>>> scenesBySet, bool partial)
    {
        var names = new List<string>();
        if (scenesBySet == null)
            return names;
        foreach (var pair in scenesBySet)
        {
            AddBundleName(names, pair.Key + "/info_" + pair.Key);
            foreach (var scenePath in pair.Value)
            {
                var imp = AssetImporter.GetAtPath(scenePath);
                var expected = pair.Key + "/" + Path.GetFileNameWithoutExtension(scenePath);
                if (imp == null || imp.assetBundleName != expected || !string.IsNullOrEmpty(imp.assetBundleVariant))
                    throw new Exception("场景 bundle 归属不规范: " + scenePath);
                AddBundleName(names, imp.assetBundleName);
            }
        }
        return names;
    }

    private static bool BundleContainsOnlyScenes(string bundleName)
    {
        var paths = AssetDatabase.GetAssetPathsFromAssetBundle(bundleName);
        if (paths == null || paths.Length == 0)
            return false;
        for (int i = 0; i < paths.Length; i++)
        {
            if (!paths[i].EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    /// <summary>commonW1–6（含子 bundle）与 webcustomstub_runtime。</summary>
    private static List<string> CollectDependencyBundleNames()
    {
        var names = new List<string>();
        var all = AssetDatabase.GetAllAssetBundleNames();
        foreach (var index in CollectCommonWSourceIndices())
        {
            var folder = "Assets/commonW" + index;
            var folderImp = AssetImporter.GetAtPath(folder);
            if (folderImp != null && !string.IsNullOrEmpty(folderImp.assetBundleName))
                AddBundleName(names, folderImp.assetBundleName);
            var prefix = folder + "/";
            if (all == null)
                continue;
            for (int i = 0; i < all.Length; i++)
            {
                var bundleName = all[i];
                if (string.IsNullOrEmpty(bundleName))
                    continue;
                var paths = AssetDatabase.GetAssetPathsFromAssetBundle(bundleName);
                if (paths == null || paths.Length == 0)
                    continue;
                for (int p = 0; p < paths.Length; p++)
                {
                    if (paths[p].Replace('\\', '/').StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        AddBundleName(names, bundleName);
                        break;
                    }
                }
            }
        }
        AddBundleName(names, RuntimeBundleName);
        return OrderDependencyBundles(names);
    }

    private static bool IsBaseGameBundle(string name)
    {
        return Regex.IsMatch(name, @"^common(?:0[1-4](?:_textures)?|)(?:/|$)", RegexOptions.IgnoreCase);
    }

    // Base-game bundles, including common01_textures, remain supplied by the installed
    // prerequisite. Web-owned dependencies (including hashed sub-bundles) travel with parents.
    private static List<string> OrderDependencyBundles(List<string> roots)
    {
        var ordered = new List<string>();
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
            VisitDependencyBundle(root, ordered, visiting, visited);
        return ordered;
    }

    private static void VisitDependencyBundle(string name, List<string> ordered,
        HashSet<string> visiting, HashSet<string> visited)
    {
        if (visited.Contains(name))
            return;
        if (IsBaseGameBundle(name) && !string.Equals(name, "common01", StringComparison.OrdinalIgnoreCase))
            return;
        if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf('.') >= 0
            || name.IndexOf('|') >= 0 || name.IndexOf(':') >= 0 || name.Trim() != name)
            throw new Exception("依赖 bundle 必须是依赖目录内的文件名: " + name);
        if (!visiting.Add(name))
            throw new Exception("依赖 bundle 存在循环: " + name);
        var deps = AssetDatabase.GetAssetBundleDependencies(name, false);
        if (deps != null)
        {
            Array.Sort(deps, StringComparer.OrdinalIgnoreCase);
            foreach (var dep in deps)
                VisitDependencyBundle(dep, ordered, visiting, visited);
        }
        visiting.Remove(name);
        visited.Add(name);
        if (!IsBaseGameBundle(name))
            ordered.Add(name);
    }

    private static void DeleteBuiltBundle(string bundleName)
    {
        if (string.IsNullOrEmpty(bundleName))
            return;
        var abs = AbsPath(BundlesRoot) + "/" + bundleName.Replace('\\', '/');
        try
        {
            if (File.Exists(abs))
            {
                File.Delete(abs);
                Debug.Log("[SetExporter] 已删除旧产物: " + bundleName);
            }
            if (File.Exists(abs + ".manifest"))
                File.Delete(abs + ".manifest");
            if (File.Exists(abs + ".meta"))
                File.Delete(abs + ".meta");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 删除 " + bundleName + " 旧产物失败: " + ex.Message);
        }
    }

    private static List<string> CollectBuildOwnership(List<string> requested)
    {
        var names = new List<string>();
        if (requested != null)
            foreach (var name in requested)
                AddBundleName(names, name);
        // Keep referenced shared assets in their original bundles. Omitting their
        // ownership from an explicit build map can embed them in each level.
        for (int i = 0; i < names.Count; i++)
        {
            var dependencies = AssetDatabase.GetAssetBundleDependencies(names[i], false);
            if (dependencies == null)
                continue;
            Array.Sort(dependencies, StringComparer.OrdinalIgnoreCase);
            foreach (var dependency in dependencies)
                AddBundleName(names, dependency);
        }
        return names;
    }

    /// <summary>只构建列出的 bundle。构建前再强制 DeInit 一次，期间禁止场景回调改场景。</summary>
    private static void BuildListedBundles(List<string> bundleNames, bool requireManager)
    {
        var builds = new List<AssetBundleBuild>();
        var logNames = new List<string>();
        var ownership = CollectBuildOwnership(bundleNames);
        if (ownership != null)
        {
            for (int i = 0; i < ownership.Count; i++)
            {
                var name = ownership[i];
                var paths = AssetDatabase.GetAssetPathsFromAssetBundle(name);
                if (paths == null || paths.Length == 0)
                    throw new Exception("请求构建的 bundle 无资产，拒绝使用旧产物: " + name);
                var kept = new List<string>();
                for (int p = 0; p < paths.Length; p++)
                {
                    if (AssetDatabase.IsValidFolder(paths[p]))
                        continue;
                    kept.Add(paths[p]);
                }
                if (kept.Count == 0)
                    throw new Exception("请求构建的 bundle 只有文件夹: " + name);
                var build = new AssetBundleBuild();
                build.assetBundleName = name;
                build.assetNames = kept.ToArray();
                builds.Add(build);
                logNames.Add(name);
            }
        }
        if (builds.Count == 0)
            throw new Exception("没有可构建的 AssetBundle。");
        var shown = string.Join(", ", logNames.ToArray());
        if (shown.Length > 1500)
            shown = shown.Substring(0, 1500) + "…";
        Debug.Log("[SetExporter] 本次交付根包 " + (bundleNames != null ? bundleNames.Count : 0)
            + " 个，含所需共享资源归属的增量构建 map " + builds.Count + " 个: " + shown);
        if (!Directory.Exists(AbsPath(BundlesRoot)))
            Directory.CreateDirectory(AbsPath(BundlesRoot));
        LayoutEditorPseudoReload.ExportBuildInProgress = true;
        try
        {
            LayoutEditorPseudoReload.ForcePrepareForExportStrict(requireManager);
            var manifest = BuildPipeline.BuildAssetBundles(
                BundlesRoot, builds.ToArray(), BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows);
            if (manifest == null)
                throw new Exception("BuildPipeline.BuildAssetBundles 返回 null，构建失败（详见 Console）。");
            _buildManifest = manifest;
            _builtBundleNames = new List<string>(bundleNames);
            var produced = new HashSet<string>(manifest.GetAllAssetBundles(), StringComparer.OrdinalIgnoreCase);
            foreach (var name in logNames)
            {
                if (!produced.Contains(name) || !File.Exists(AbsPath(BundlesRoot) + "/" + name))
                    throw new Exception("本次构建未产出预期 bundle: " + name);
            }
        }
        finally
        {
            LayoutEditorPseudoReload.ExportBuildInProgress = false;
        }
    }

    // ==================== 逐关卡导出：LevelSetInfo 临时过滤 / 还原 / 崩溃自愈 ====================

    /// <summary>关卡集 LevelSetInfoSO 资产路径（LevelSets/&lt;set&gt;/data/ 下第一个；null=未找到）。</summary>
    private static string SetInfoAssetPath(string setName)
    {
        var dataDir = LevelSetsRoot + "/" + setName + "/data";
        if (!string.IsNullOrEmpty(setName) && AssetDatabase.IsValidFolder(dataDir))
        {
            foreach (var guid in AssetDatabase.FindAssets("t:LevelSetInfoSO", new[] { dataDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(p))
                    return p;
            }
        }
        return null;
    }

    /// <summary>LevelSetInfo 磁盘备份绝对路径。放 LayoutEditorExports/（Assets 外、
    ///  持久保存）——Unity 崩溃重启会清 Temp/，放临时目录会丢自愈数据。</summary>
    private static string SetInfoBackupAbsPath(string setName)
    {
        return ExportRootAbsPath() + "/._setinfo_backup_" + setName;
    }

    /// <summary>构建前把 levelInfos 过滤为入选关卡（按 LevelInfoSO.sceneName 匹配）。
    ///  顺序：磁盘备份 → 登记改写（还原依据）→ 过滤 + SaveAssets。备份失败直接中止
    ///  （源资产零改动）；登记后任何失败由 RestoreSetInfoMutation 兜底。</summary>
    private static void ApplyLevelSelectionFilter(string setName, HashSet<string> includedSceneNames)
    {
        var assetPath = SetInfoAssetPath(setName);
        if (string.IsNullOrEmpty(assetPath))
            throw new Exception("逐关卡导出：未找到 LevelSetInfoSO（" + LevelSetsRoot
                + "/" + setName + "/data/ 下应有 LevelSetInfo.asset）。");
        var so = AssetDatabase.LoadAssetAtPath<LevelSetInfoSO>(assetPath);
        if (so == null)
            throw new Exception("逐关卡导出：LevelSetInfoSO 加载失败（" + assetPath + "）。");

        var backupAbs = SetInfoBackupAbsPath(setName);
        try
        {
            var dir = ExportRootAbsPath();
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.Copy(AbsPath(assetPath), backupAbs, true);
        }
        catch (Exception ex)
        {
            throw new Exception("逐关卡导出：备份 LevelSetInfo 失败，已中止（源数据未改动）: " + ex.Message);
        }

        _setInfoMutatedAssetPath = assetPath;
        _setInfoMutatedSetName = setName;
        _setInfoSavedLevelInfos = so.levelInfos;

        var keep = new List<LevelInfoSO>();
        var total = 0;
        if (so.levelInfos != null)
        {
            total = so.levelInfos.Length;
            foreach (var li in so.levelInfos)
            {
                if (li != null && includedSceneNames.Contains(li.sceneName ?? ""))
                    keep.Add(li);
            }
        }
        if (keep.Count == 0)
            throw new Exception("逐关卡导出：选择清单与 levelInfos 不匹配（0 命中）——场景名与 "
                + "LevelInfoSO.sceneName 不一致，请检查改名关卡。");
        so.levelInfos = keep.ToArray();
        EditorUtility.SetDirty(so);
        AssetDatabase.SaveAssets();
        Debug.Log("[SetExporter] 逐关卡导出：levelInfos 临时过滤为 " + keep.Count + "/" + total
            + " 关（构建后自动还原；崩溃备份 " + backupAbs + "）。");
    }

    /// <summary>还原被临时过滤的 LevelSetInfoSO：优先内存写回（原数组引用直接复赋值），
    ///  失败回落磁盘备份复制 + ImportAsset。幂等；成功后删备份并清登记。</summary>
    private static void RestoreSetInfoMutation()
    {
        var assetPath = _setInfoMutatedAssetPath;
        if (string.IsNullOrEmpty(assetPath))
            return;
        var setName = _setInfoMutatedSetName;
        var backupAbs = SetInfoBackupAbsPath(setName);
        try
        {
            var so = AssetDatabase.LoadAssetAtPath<LevelSetInfoSO>(assetPath);
            var restored = false;
            if (so != null && _setInfoSavedLevelInfos != null)
            {
                so.levelInfos = _setInfoSavedLevelInfos;
                EditorUtility.SetDirty(so);
                AssetDatabase.SaveAssets();
                restored = true;
            }
            if (!restored && File.Exists(backupAbs))
            {
                File.Copy(backupAbs, AbsPath(assetPath), true);
                AssetDatabase.ImportAsset(assetPath);
                restored = true;
            }
            if (!restored)
                Debug.LogWarning("[SetExporter] LevelSetInfo 还原跳过（SO 与备份均不可用）: " + assetPath);
            else
                Debug.Log("[SetExporter] 逐关卡导出：LevelSetInfo 已还原（" + setName + "）。");
        }
        catch (Exception ex)
        {
            // 保留备份与登记：下次 StartExport / 域加载时 RecoverSetInfoBackups 再试
            RecordExportError("LevelSetInfo 还原失败：" + ex.Message, false);
            Debug.LogError("[SetExporter] LevelSetInfo 还原失败！请手动用备份还原（" + backupAbs
                + " → " + assetPath + "）: " + ex.Message);
            return;
        }
        try
        {
            if (File.Exists(backupAbs))
                File.Delete(backupAbs);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 删除 LevelSetInfo 备份失败（不影响导出结果）: " + ex.Message);
        }
        _setInfoMutatedAssetPath = null;
        _setInfoMutatedSetName = null;
        _setInfoSavedLevelInfos = null;
    }

    /// <summary>崩溃自愈：Unity 被杀/断电导致 finally 未跑时，按残留备份还原
    ///  LevelSetInfo（域加载 delayCall 与每次 StartExport 都会调用；导出进行中跳过）。</summary>
    private static void RecoverSetInfoBackups()
    {
        RecoverSetInfoBackups(false);
    }

    private static void RecoverSetInfoBackups(bool interrupted)
    {
        try
        {
            lock (_lock)
            {
                if (_status == "running" && !interrupted)
                    return; // 备份属于进行中的导出，不动
            }
            var dir = ExportRootAbsPath();
            if (!Directory.Exists(dir))
                return;
            foreach (var backup in Directory.GetFiles(dir, "._setinfo_backup_*"))
            {
                var setName = Path.GetFileName(backup).Substring("._setinfo_backup_".Length);
                var assetPath = SetInfoAssetPath(setName);
                if (string.IsNullOrEmpty(assetPath) || !File.Exists(AbsPath(assetPath)))
                {
                    File.Delete(backup); // 关卡集已删除，备份无意义
                    continue;
                }
                File.Copy(backup, AbsPath(assetPath), true);
                AssetDatabase.ImportAsset(assetPath);
                File.Delete(backup);
                Debug.LogWarning("[SetExporter] 检测到上次导出异常中断，已还原关卡集关卡列表（"
                    + setName + "）。若该集此后有编辑丢失，可从写回历史恢复。");
            }
        }
        catch (Exception ex)
        {
            if (interrupted) RecordExportError("备份恢复失败：" + ex.Message, false);
            Debug.LogWarning("[SetExporter] LevelSetInfo 备份自愈检查失败: " + ex.Message);
        }
    }

    /// <summary>导出 zip 文件名：单集 = &lt;set&gt;_v&lt;ver&gt;[_levels]_&lt;yyyyMMdd&gt;.zip（与历史
    /// 完全一致）；多集 = 各集 name_v&lt;ver&gt; 用 + 连接（超长时回落 multi&lt;N&gt;sets）。</summary>
    private static string BuildZipFileName(List<string> setNames, string mode)
    {
        var parts = new List<string>();
        foreach (var setName in setNames)
            parts.Add(setName + "_v" + SanitizeVersion(FindSetVersion(setName)));
        var modeSuffix = mode == "levels" ? "_levels" : "";
        var baseName = string.Join("+", parts.ToArray());
        if (baseName.Length > 120)
            baseName = "multi" + setNames.Count + "sets";
        return baseName + modeSuffix + "_" + DateTime.Now.ToString("yyyyMMdd") + ".zip";
    }

    /// <summary>依赖包（deps）模式：不构建关卡场景，只重打 commonW 与统一运行时。
    /// 调用方已在上一帧做过 Prepare For Building，这里在 BuildAssetBundles 前再做一次。
    /// depsVersion = 依赖包打包版本（独立于运行时 SSOT 版本，用于 zip 命名与
    /// package_version.txt；装一次即可长期复用，版本变更即提示玩家更新）。</summary>
    private static void ExportDepsOnly(string setName, string depsVersion)
    {
        SetPhase("build", "打包依赖 OC2DIYLevelRuntimeWLoader…");
        // 统一运行时新鲜度校验 + staging（BeforeBuild = StageRuntime(throwOnStale)）
        if (BeforeBuild != null)
            BeforeBuild(setName);

        DeleteStaleDependencyOutput("common01_textures");
        // 先补回丢失的根 bundle 名（.meta 误动后不会产出）；
        // 只重打 commonW 与统一运行时，不构建关卡场景和上游提供的基础包。
        var fixedWNames = EnsureCommonWBundleNames();
        if (fixedWNames != null)
            Debug.Log("[SetExporter] 导出前已补回 commonW 根目录 bundle 名: " + fixedWNames);
        var depNames = CollectDependencyBundleNames();
        _dependencyBundleNames = depNames;
        DeleteBundleProduct("common01_textures");
        SetPhase("build", "增量构建 commonW 与统一运行时…");
        BuildListedBundles(depNames, false);
        var missingW = ValidateCommonWProducts();
        if (missingW.Count > 0)
            throw new Exception("commonW 构建产物缺失: " + string.Join("、", missingW.ToArray())
                + "（源目录存在但 BuildAssetBundles 未产出）——请先用菜单「Layout Editor/CustomStub（关卡代码分发）"
                + "/重新打包 commonW 素材包 (Rebuild commonW Bundles)」修复后再导出。");

        SetPhase("package", "按本次构建清单收集依赖包文件…");
        var entries = new List<LayoutEditorZipWriter.ZipEntrySource>();
        AddDependencyEntries(entries, new List<string> { setName }, true); // deps 模式：commonW1/W2 均无条件携带
        if (entries.Count == 0)
            throw new Exception("依赖包为空：未找到 Loader.dll / webcustomstub_runtime / commonW1，"
                + "请先执行菜单「Layout Editor/CustomStub（关卡代码分发）/构建 AssetBundles（含 Runtime 打包）」。");

        // 构建清单 package_version.txt：打包版本/时间/环境 + 包内全部文件 MD5（排查用），
        // 作为最后一个条目进 zip（自身不参与 MD5，见 WritePackageVersionFile）。
        var pkgVerAbs = WritePackageVersionFile(depsVersion, entries);
        if (!string.IsNullOrEmpty(pkgVerAbs))
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(
                "OC2DIYLevelRuntimeWLoader/package_version.txt", pkgVerAbs));

        var zipFileName = "OC2DIYLevelRuntimeWLoader_v" + depsVersion
            + "_" + DateTime.Now.ToString("yyyyMMdd") + ".zip";
        var zipAbsPath = ExportRootAbsPath() + "/" + zipFileName;
        SetPhase("zip", "生成 zip：" + zipFileName + "（" + entries.Count + " 个文件）…");
        LayoutEditorZipWriter.WriteZip(zipAbsPath, entries);
        SaveLastDepsVersion(depsVersion);
        lock (_lock)
        {
            _zipFileName = zipFileName;
            _zipAbsPath = zipAbsPath;
            _fileCount = entries.Count;
            _message = "依赖包导出完成：" + zipFileName;
        }
    }

    /// <summary>删除 Assets/AssetBundles 下某个 bundle 产物（+ .manifest）。用于依赖包
    /// 导出前清理 commonW1/W2 旧产物再重建，杜绝遗留。仅删构建产物本身，不碰源资产
    /// 的 .meta（源目录 assetBundleName 已在源侧标记，勿动）。</summary>
    private static void DeleteBundleProduct(string bundleFileName)
    {
        try
        {
            var abs = AbsPath(BundlesRoot) + "/" + bundleFileName;
            if (File.Exists(abs))
            {
                File.Delete(abs);
                Debug.Log("[SetExporter] 已删除旧产物: " + BundlesRoot + "/" + bundleFileName);
            }
            var manifest = abs + ".manifest";
            if (File.Exists(manifest))
                File.Delete(manifest);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 删除 " + bundleFileName + " 旧产物失败: " + ex.Message);
        }
    }

    private static void DeleteStaleDependencyOutput(string fileName)
    {
        try
        {
            var path = ExportRootAbsPath() + "/OC2DIYLevelRuntimeWLoader/" + fileName;
            if (File.Exists(path))
            {
                File.Delete(path);
                Debug.Log("[SetExporter] 已清理未纳入本次依赖清单的旧产物: " + fileName);
            }
        }
        catch (Exception ex)
        {
            throw new Exception("清理旧依赖产物失败（" + fileName + "）: " + ex.Message);
        }
    }

    // ==================== commonW 素材包强制重打（2026-10-06） ====================
    // 背景：依赖包/关卡集导出虽会删旧重打 commonW*，但没有独立入口（只想重打素材包
    // 必须跑完整导出）；且源目录 assetBundleName 丢失（.meta 误动）时 BuildAssetBundles
    // 静默不产出 → 依赖包缺 commonW3 等 → 真机老鼠模型/新菜谱失效，此前仅 LogWarning。

    /// <summary>枚举存在的 commonW 源目录索引（Assets/commonW&lt;N&gt;，N≥1）。</summary>
    private static List<int> CollectCommonWSourceIndices()
    {
        var list = new List<int>();
        for (int i = 1; i <= 32; i++)
        {
            if (AssetDatabase.IsValidFolder("Assets/commonW" + i))
                list.Add(i);
        }
        return list;
    }

    /// <summary>确保每个 commonW 源目录的根 assetBundleName 已设置（空值时补
    ///  “commonw&lt;N&gt;”）。.meta 被误动/清空后 BuildAssetBundles 不会产出对应包，
    ///  依赖包将静默缺失——此处前置修复。返回补回的 bundle 名清单（null=无需修复）。</summary>
    internal static string EnsureCommonWBundleNames()
    {
        var fixedList = new List<string>();
        foreach (var index in CollectCommonWSourceIndices())
        {
            var dir = "Assets/commonW" + index;
            var importer = AssetImporter.GetAtPath(dir);
            if (importer == null)
                continue;
            var expected = "commonw" + index;
            if (string.IsNullOrEmpty(importer.assetBundleName))
            {
                importer.assetBundleName = expected;
                importer.SaveAndReimport();
                fixedList.Add(expected);
            }
            else if (!string.Equals(importer.assetBundleName, expected, StringComparison.Ordinal))
            {
                Debug.LogWarning("[SetExporter] commonW 源目录 " + dir + " 的 bundle 名为 "
                    + importer.assetBundleName + "（≠ " + expected + "），保持不改——如非有意请手动核对。");
            }
        }
        return fixedList.Count > 0 ? string.Join("、", fixedList.ToArray()) : null;
    }

    /// <summary>校验 commonW 构建产物：源目录存在的每个 commonW&lt;N&gt; 必须有
    ///  Assets/AssetBundles/commonw&lt;N&gt; 产物。返回缺失清单（空=全部就绪）。</summary>
    private static List<string> ValidateCommonWProducts()
    {
        var missing = new List<string>();
        foreach (var index in CollectCommonWSourceIndices())
        {
            var abs = AbsPath(BundlesRoot) + "/commonw" + index;
            if (!File.Exists(abs))
                missing.Add("commonw" + index);
        }
        return missing;
    }

    [MenuItem("Layout Editor/CustomStub（关卡代码分发）/重新打包 commonW 素材包 (Rebuild commonW Bundles)", false, 13)]
    public static void RebuildCommonWBundlesMenu()
    {
        if (_commonWMenuBusy)
        {
            EditorUtility.DisplayDialog("重新打包 commonW", "已有 commonW 打包在进行，请等待完成。", "确定");
            return;
        }
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorUtility.DisplayDialog("重新打包 commonW", "Unity 正在编译/导入脚本，请等待完成后再构建。", "确定");
            return;
        }
        var indices = CollectCommonWSourceIndices();
        if (indices.Count == 0)
        {
            EditorUtility.DisplayDialog("重新打包 commonW", "未找到任何 Assets/commonW<N> 源目录。", "确定");
            return;
        }
        var names = new List<string>();
        foreach (var index in indices)
            names.Add("commonw" + index);
        if (!EditorUtility.DisplayDialog("重新打包 commonW",
            "将删除并重建 " + indices.Count + " 个 commonW 素材包（"
            + string.Join("、", names.ToArray()) + "）以及统一运行时。\n"
            + "不构建关卡场景，也不构建 common/common01-04。\n继续？",
            "开始", "取消"))
            return;
        try
        {
            var fixedNames = EnsureCommonWBundleNames();
            if (fixedNames != null)
                Debug.Log("[SetExporter] 已补回 commonW 根目录 bundle 名: " + fixedNames);
            LayoutEditorPseudoReload.ForcePrepareForExportStrict(false);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("重新打包 commonW", "Prepare For Building 失败:\n" + ex.Message, "确定");
            return;
        }
        _commonWMenuBusy = true;
        EditorApplication.delayCall -= RebuildCommonWAfterPrepare;
        EditorApplication.delayCall += RebuildCommonWAfterPrepare;
    }

    private static void RebuildCommonWAfterPrepare()
    {
        try
        {
            LayoutEditorPseudoReload.ForcePrepareForExportStrict(false);
            var depNames = CollectDependencyBundleNames();
            DeleteBundleProduct("common01_textures");
            for (int i = 0; i < depNames.Count; i++)
                DeleteBuiltBundle(depNames[i]);
            foreach (var index in CollectCommonWSourceIndices())
                DeleteBundleProduct("commonw" + index);
            DeleteBundleProduct(RuntimeBundleName);
            AssetDatabase.Refresh();
            EditorUtility.DisplayProgressBar("重新打包 commonW", "只构建 commonW 与统一运行时…", 0.5f);
            BuildListedBundles(depNames, false);
            var missing = ValidateCommonWProducts();
            if (missing.Count > 0)
                throw new Exception("以下 commonW 源目录存在但构建产物缺失: "
                    + string.Join("、", missing.ToArray())
                    + "\n（常见原因：目录内无可打包内容，或 bundle 名异常——请查看 Console 的构建告警）");
            var sb = new System.Text.StringBuilder();
            foreach (var index in CollectCommonWSourceIndices())
            {
                var name = "commonw" + index;
                var abs = AbsPath(BundlesRoot) + "/" + name;
                if (!File.Exists(abs))
                    continue;
                sb.Append(name).Append(": ")
                    .Append((new FileInfo(abs).Length / 1024f / 1024f).ToString("F2")).Append(" MB（")
                    .Append(File.GetLastWriteTime(abs).ToString("MM-dd HH:mm")).Append("）\n");
            }
            EditorUtility.DisplayDialog("重新打包 commonW", "完成：\n" + sb, "确定");
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("重新打包 commonW", "失败:\n" + ex.Message, "确定");
        }
        finally
        {
            _commonWMenuBusy = false;
            EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>把依赖包内容加入 zip 条目：OC2DIYLevelRuntimeWLoader/{Loader.dll,
    /// webcustomstub_runtime, commonW1, commonW2, commonW3...}。多集合并导出时整包
    /// 只带一份（调用一次）。按本次构建的 commonW/运行时依赖闭包交付，
    /// 并写 bundle_dependencies.txt，传递依赖排在引用者之前。</summary>
    private static void AddDependencyEntries(List<LayoutEditorZipWriter.ZipEntrySource> entries,
        List<string> setNames, bool alwaysCommonW2)
    {
        const string depDir = "OC2DIYLevelRuntimeWLoader/";

        SyncLoaderDllForExport();
        EnsureLoaderMatchesRuntime();

        // Loader.dll（build.sh → bin/Release；导出前 SyncLoaderDllForExport 同步到 web/public）
        var loaderDllAbs = ProjectRootAbsPath() + "/layout-editor/web/public/Loader.dll";
        if (File.Exists(loaderDllAbs))
        {
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "Loader.dll", loaderDllAbs));
            Debug.Log("[SetExporter] 附带 Loader.dll（"
                + File.GetLastWriteTime(loaderDllAbs).ToString("yyyy-MM-dd HH:mm:ss") + "）");
        }
        else
        {
            Debug.LogWarning("[SetExporter] 未找到 " + loaderDllAbs
                + "，依赖包不含 Loader.dll —— CustomStub 玩法将无法生效。");
        }

        // version.txt 与 Loader/debugLog 的构建输出保持一致，随依赖包一起分发，
        // 方便玩家和开发者确认 DLL 是否来自同一套构建产物。
        var versionAbs = ProjectRootAbsPath() + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/version.txt";
        if (File.Exists(versionAbs))
        {
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "version.txt", versionAbs));
            Debug.Log("[SetExporter] 附带 version.txt（"
                + File.GetLastWriteTime(versionAbs).ToString("yyyy-MM-dd HH:mm:ss") + "）");
        }
        else
        {
            Debug.LogWarning("[SetExporter] 未找到 " + versionAbs
                + "，依赖包不含 version.txt —— 请先构建 Loader。");
        }

        // debugLog.dll 与 Loader 同级分发。日志默认 info 级别，缺失时不阻断关卡包导出。
        var debugDllAbs = ProjectRootAbsPath() + "/layout-editor/web/public/debugLog.dll";
        if (File.Exists(debugDllAbs))
        {
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "debugLog.dll", debugDllAbs));
            Debug.Log("[SetExporter] 附带 debugLog.dll（v2.0.1，会话日志/BepInEx 捕捉）");
        }
        else
        {
            Debug.LogWarning("[SetExporter] 未找到 " + debugDllAbs + "，依赖包不含 debugLog.dll（不影响游戏运行）。");
        }

        var debugConfigAbs = ProjectRootAbsPath() + "/layout-editor/web/public/log_config.txt";
        if (File.Exists(debugConfigAbs))
        {
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "log_config.txt", debugConfigAbs));
        }
        else
        {
            Debug.LogWarning("[SetExporter] 未找到 " + debugConfigAbs + "，debugLog.dll 将使用内置默认配置。");
        }

        var readmeAbs = ProjectRootAbsPath() + "/layout-editor/web/public/readme.txt";
        if (File.Exists(readmeAbs))
        {
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "readme.txt", readmeAbs));
        }
        else
        {
            Debug.LogWarning("[SetExporter] 未找到 " + readmeAbs + "，依赖包不含使用说明。");
        }

        if (_buildManifest == null || _dependencyBundleNames == null)
            throw new Exception("本次依赖构建清单缺失，不能从旧目录猜测交付文件。");
        var names = new HashSet<string>(_dependencyBundleNames, StringComparer.OrdinalIgnoreCase);
        var produced = new HashSet<string>(_buildManifest.GetAllAssetBundles(), StringComparer.OrdinalIgnoreCase);
        var loadOrder = new List<string>();
        foreach (var name in _dependencyBundleNames)
        {
            if (!produced.Contains(name))
                throw new Exception("依赖未出现在本次构建 manifest: " + name);
            foreach (var dep in _buildManifest.GetAllDependencies(name))
            {
                if (!names.Contains(dep) && !IsBaseGameBundle(dep))
                    throw new Exception("依赖闭包不完整: " + name + " -> " + dep);
                if (names.Contains(dep) && _dependencyBundleNames.IndexOf(dep) >= _dependencyBundleNames.IndexOf(name))
                    throw new Exception("构建 manifest 与依赖加载顺序不一致: " + name + " -> " + dep);
            }
            var abs = AbsPath(BundlesRoot) + "/" + name;
            if (!File.Exists(abs))
                throw new Exception("依赖构建产物缺失: " + name);
            int index;
            var fileName = TryGetCommonWIndex(name, out index) ? "commonW" + index : name;
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + fileName, abs));
            if (!string.Equals(name, RuntimeBundleName, StringComparison.OrdinalIgnoreCase))
                loadOrder.Add(fileName);
        }
        var listAbs = ExportRootAbsPath() + "/._bundle_dependencies.txt";
        File.WriteAllLines(listAbs, loadOrder.ToArray(), new System.Text.UTF8Encoding(false));
        entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "bundle_dependencies.txt", listAbs));
    }

    private static bool TryGetCommonWIndex(string fileName, out int index)
    {
        index = 0;
        if (string.IsNullOrEmpty(fileName)
            || !fileName.StartsWith("commonw", StringComparison.OrdinalIgnoreCase))
            return false;
        var suffix = fileName.Substring("commonw".Length);
        return suffix.Length > 0 && int.TryParse(suffix, out index) && index > 0;
    }

    private static void AddCommonWEntry(List<LayoutEditorZipWriter.ZipEntrySource> entries,
        string depDir, int index, bool required)
    {
        var fileName = "commonw" + index;
        var abs = AbsPath(BundlesRoot) + "/" + fileName;
        if (File.Exists(abs))
            entries.Add(new LayoutEditorZipWriter.ZipEntrySource(depDir + "commonW" + index, abs));
        else if (required)
            Debug.LogWarning("[SetExporter] 未找到 " + fileName + " bundle（" + abs + "）。");
    }

    // ---- 依赖包清单（deps manifest）与构建信息（package_version.txt） ----

    /// <summary>依赖包清单（GET /api/set/export/deps-manifest）：逐条镜像 AddDependencyEntries
    ///  的条目来源与判定，供导出弹窗展示真实打包内容。只读文件系统 + mtime 比对，
    ///  不触碰 Unity 资产 API。commonW3+ 按源目录判定（导出会删产物重建，按产物判会漏报）。</summary>
    public static DepsManifestDto BuildDepsManifest()
    {
        const string depDir = "OC2DIYLevelRuntimeWLoader/";
        var dto = new DepsManifestDto();
        dto.ok = true;
        dto.runtimeState = RuntimeStageState != null ? RuntimeStageState() : "noStub";
        dto.runtimeVersion = StubVersionValue();
        dto.loaderVersion = EffectiveLoaderVersion();
        dto.versionsAligned = !string.IsNullOrEmpty(dto.runtimeVersion)
            && !string.IsNullOrEmpty(dto.loaderVersion)
            && CompareSemver(dto.loaderVersion, dto.runtimeVersion) >= 0;
        dto.lastDepsVersion = GetLastDepsVersion();
        var entries = new List<DepsManifestEntryDto>();

        var loaderNote = "BepInEx 插件（PluginVersion 不低于运行时 SSOT v" + dto.runtimeVersion + "）";
        AddManifestLoaderEntry(entries, depDir + "Loader.dll",
            ProjectRootAbsPath() + "/layout-editor/web/public/Loader.dll",
            loaderNote, dto.versionsAligned);
        AddManifestFileEntry(entries, depDir + "version.txt",
            ProjectRootAbsPath() + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/version.txt",
            "Loader/debugLog 构建版本记录（build.sh 生成）");
        AddManifestFileEntry(entries, depDir + "debugLog.dll",
            ProjectRootAbsPath() + "/layout-editor/web/public/debugLog.dll",
            "会话日志插件（可选，缺失不阻断）");
        AddManifestFileEntry(entries, depDir + "log_config.txt",
            ProjectRootAbsPath() + "/layout-editor/web/public/log_config.txt",
            "debugLog 配置（可选，缺失用内置默认）");
        AddManifestFileEntry(entries, depDir + "readme.txt",
            ProjectRootAbsPath() + "/layout-editor/web/public/readme.txt",
            "安装与使用说明");

        // 统一运行时 bundle：状态 = DLL 编译状态映射到条目契约 ok|stale|missing
        // （fresh→ok；DLL missing 但旧产物仍在 → missing 提示先编译）。
        var runtimeAbs = AbsPath(BundlesRoot) + "/" + RuntimeBundleName;
        var runtimeExists = File.Exists(runtimeAbs);
        var runtimeEntryState = "missing";
        if (runtimeExists && dto.runtimeState == "fresh")
            runtimeEntryState = "ok";
        else if (runtimeExists && dto.runtimeState == "stale")
            runtimeEntryState = "stale";
        AddManifestEntry(entries, depDir + RuntimeBundleName,
            "统一运行时 bundle（CustomStub 关卡代码）；未就绪时先「编译 Runtime DLL」",
            runtimeEntryState,
            runtimeExists ? new FileInfo(runtimeAbs).Length : 0);

        // 构建前产物大小仅供参考；源资产与依赖闭包在导出时重新校验。
        var w1Abs = AbsPath(BundlesRoot) + "/commonw1";
        AddManifestEntry(entries, depDir + "commonW1",
            "编辑器增量素材（必备；保留缓存按变更构建，大小为当前产物仅供参考）",
            "ok", File.Exists(w1Abs) ? new FileInfo(w1Abs).Length : 0);
        var w2Abs = AbsPath(BundlesRoot) + "/commonw2";
        AddManifestEntry(entries, depDir + "commonW2",
            "汉堡菜谱素材（依赖闭包携带；保留缓存按变更构建）",
            "ok", File.Exists(w2Abs) ? new FileInfo(w2Abs).Length : 0);

        // commonW3+：按源目录 Assets/commonW<数字> 判定（存在即导出时重建并携带）。
        try
        {
            var addedCommonW = new HashSet<int>();
            var assetDirs = Directory.GetDirectories(Application.dataPath.Replace('\\', '/'));
            for (int i = 0; i < assetDirs.Length; i++)
            {
                int index;
                if (!TryGetCommonWIndex(Path.GetFileName(assetDirs[i]), out index) || index < 3)
                    continue;
                if (!addedCommonW.Add(index))
                    continue;
                AddManifestEntry(entries, depDir + "commonW" + index,
                    "扩展素材包（源目录存在即增量构建并携带；导出前无产物故大小显示 —，" +
                    "可随时用菜单「重新打包 commonW 素材包」单独重打）", "ok", 0);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 清单扫描 commonW3+ 失败：" + ex.Message);
        }

        // Read-only preflight: include nonnumeric dependencies rather than showing
        // a smaller, misleading list than the actual dependency archive.
        try
        {
            foreach (var name in CollectDependencyBundleNames())
            {
                int index;
                if (name == RuntimeBundleName || TryGetCommonWIndex(name, out index))
                    continue;
                var abs = AbsPath(BundlesRoot) + "/" + name;
                AddManifestEntry(entries, depDir + name, "共享素材传递依赖（导出时增量构建并校验）",
                    "ok", File.Exists(abs) ? new FileInfo(abs).Length : 0);
            }
        }
        catch (Exception ex)
        {
            dto.ok = false;
            AddManifestEntry(entries, depDir + "bundle_dependencies.txt", "依赖计划失败: " + ex.Message, "missing", 0);
        }
        if (dto.ok)
            AddManifestEntry(entries, depDir + "bundle_dependencies.txt", "本次导出生成：依赖先于引用者的加载清单（含哈希子包）", "ok", 0);

        AddManifestEntry(entries, depDir + "package_version.txt",
            "本次导出自动生成：打包版本/时间/环境 + 全部文件 MD5（排查用）", "ok", 0);

        dto.entries = entries;
        return dto;
    }

    private static void AddManifestFileEntry(List<DepsManifestEntryDto> entries,
        string zipPath, string sourceAbs, string note)
    {
        var exists = File.Exists(sourceAbs);
        AddManifestEntry(entries, zipPath, note, exists ? "ok" : "missing",
            exists ? new FileInfo(sourceAbs).Length : 0);
    }

    private static void AddManifestLoaderEntry(List<DepsManifestEntryDto> entries,
        string zipPath, string sourceAbs, string note, bool versionAligned)
    {
        var exists = File.Exists(sourceAbs);
        var state = "missing";
        if (exists)
            state = versionAligned ? "ok" : "stale";
        AddManifestEntry(entries, zipPath, note, state,
            exists ? new FileInfo(sourceAbs).Length : 0);
    }

    private static void AddManifestEntry(List<DepsManifestEntryDto> entries,
        string zipPath, string note, string state, long sizeBytes)
    {
        var e = new DepsManifestEntryDto();
        e.zipPath = zipPath;
        e.label = zipPath.Substring(zipPath.LastIndexOf('/') + 1);
        e.state = state;
        e.sizeBytes = sizeBytes;
        e.note = note;
        entries.Add(e);
    }

    /// <summary>依赖包打包版本规范化：trim → 去前导 v/V → SanitizeVersion → 空/无效回落
    ///  "1.0.0"。deps 模式未传参时 StartExport 已预填 StubVersion.Value。</summary>
    private static string NormalizeDepsVersion(string version)
    {
        var v = (version ?? "").Trim();
        if (v.Length > 1 && (v[0] == 'v' || v[0] == 'V'))
            v = v.Substring(1).Trim();
        v = SanitizeVersion(v);
        return v == "0" ? "1.0.0" : v;
    }

    private const string DepsVersionFile = "deps_version.txt";

    /// <summary>持久化上次依赖包导出版本（LayoutEditorExports/deps_version.txt），
    ///  清单端点返回给导出弹窗预填（跨浏览器一致）。</summary>
    private static void SaveLastDepsVersion(string depsVersion)
    {
        try
        {
            File.WriteAllText(ExportRootAbsPath() + "/" + DepsVersionFile, depsVersion ?? "");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 记录依赖包版本失败（不影响导出结果）: " + ex.Message);
        }
    }

    /// <summary>上次依赖包导出版本（无记录返回 null，前端回落默认 v1.0.0）。</summary>
    public static string GetLastDepsVersion()
    {
        try
        {
            var path = ExportRootAbsPath() + "/" + DepsVersionFile;
            if (!File.Exists(path))
                return null;
            var v = (File.ReadAllText(path) ?? "").Trim();
            return v.Length > 0 ? v : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>写依赖包构建清单（package_version.txt）到临时目录并返回绝对路径。
    ///  内容 key=value 机器可解析：打包版本/时间（含 UTC 偏移）/Unity 与 OS 环境/
    ///  运行时与 Loader 版本 + 包内全部条目源文件 MD5（store-only zip 源字节=解压后
    ///  字节，校验等价；不含本文件自身——自指无法哈希）。</summary>
    private static string WritePackageVersionFile(string depsVersion,
        List<LayoutEditorZipWriter.ZipEntrySource> entries)
    {
        try
        {
            var dir = ExportRootAbsPath();
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var path = dir + "/._deps_pkgver.txt";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("# OC2DIYLevelRuntimeWLoader dependency package build info (auto-generated).");
            sb.AppendLine("# Verify installed files against md5 below when troubleshooting.");
            sb.AppendLine("package_version=" + depsVersion);
            sb.AppendLine("build_time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("utc_offset=" + FormatUtcOffset());
            sb.AppendLine("unity_version=" + Application.unityVersion);
            sb.AppendLine("build_os=" + Application.platform + " (" + System.Environment.OSVersion + ")");
            sb.AppendLine("runtime_version=" + StubVersionValue());
            sb.AppendLine("loader_version=" + LoaderBuildVersion("Loader"));
            sb.AppendLine("debuglog_version=" + LoaderBuildVersion("debugLog"));
            sb.AppendLine();
            sb.AppendLine("# file md5 (all package entries, excluding this file)");
            for (int i = 0; i < entries.Count; i++)
            {
                var source = entries[i].SourcePath;
                if (string.IsNullOrEmpty(source) || !File.Exists(source))
                    continue;
                var md5 = ComputeFileMd5(source);
                if (md5 != null)
                    sb.AppendLine(entries[i].FileName + "=" + md5);
            }
            File.WriteAllText(path, sb.ToString());
            return path;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 写 package_version.txt 失败（不影响其余依赖打包）: " + ex.Message);
            return null;
        }
    }

    /// <summary>解析 Loader 构建输出 version.txt 的 key=值（如 Loader=3.6.0）。
    /// 缺失时回落从 Loader.cs / debugLog.cs 的 PluginVersion 常量读取。</summary>
    private static string LoaderBuildVersion(string key)
    {
        try
        {
            var path = ProjectRootAbsPath() + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/version.txt";
            if (File.Exists(path))
            {
                var lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    var line = (lines[i] ?? "").Trim();
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                        return line.Substring(key.Length + 1).Trim();
                }
            }
        }
        catch { }
        return LoaderBuildVersionFromSource(key);
    }

    private static string LoaderBuildVersionFromSource(string key)
    {
        try
        {
            string rel;
            if (string.Equals(key, "Loader", StringComparison.OrdinalIgnoreCase))
                rel = "/Assets/WebCustomStubRuntime/Loader~/Loader.cs";
            else if (string.Equals(key, "debugLog", StringComparison.OrdinalIgnoreCase))
                rel = "/Assets/WebCustomStubRuntime/debugLog~/debugLog.cs";
            else
                return "";
            var path = ProjectRootAbsPath() + rel;
            if (!File.Exists(path))
                return "";
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i] ?? "";
                var idx = line.IndexOf("PluginVersion = \"", StringComparison.Ordinal);
                if (idx < 0)
                    continue;
                var start = idx + "PluginVersion = \"".Length;
                var end = line.IndexOf('"', start);
                if (end > start)
                    return line.Substring(start, end - start);
            }
        }
        catch { }
        return "";
    }

    /// <summary>本地时区 UTC 偏移（+08:00 形式；取值失败回落 +00:00）。</summary>
    private static string FormatUtcOffset()
    {
        try
        {
            var offset = TimeZone.CurrentTimeZone.GetUtcOffset(DateTime.Now);
            var sign = offset < TimeSpan.Zero ? "-" : "+";
            return sign + Math.Abs(offset.Hours).ToString("00") + ":" + Math.Abs(offset.Minutes).ToString("00");
        }
        catch
        {
            return "+00:00";
        }
    }

    /// <summary>计算文件 MD5（小写十六进制）。失败返回 null（单文件失败不阻断清单）。</summary>
    private static string ComputeFileMd5(string absPath)
    {
        try
        {
            using (var md5 = new System.Security.Cryptography.MD5CryptoServiceProvider())
            using (var fs = File.OpenRead(absPath))
            {
                var hash = md5.ComputeHash(fs);
                var sb = new System.Text.StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 计算 MD5 失败（" + absPath + "）: " + ex.Message);
            return null;
        }
    }

    /// <summary>统一运行时 SSOT 版本（CustomStub.StubVersion.Value；requires.txt 门控、
    ///  deps 打包版本默认、Loader.PluginVersion 对齐基准）。</summary>
    public static string GetRuntimeSsotVersion()
    {
        return StubVersionValue();
    }

    private static string LoaderDllBuildAbs()
    {
        return ProjectRootAbsPath() + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/Loader.dll";
    }

    private static string LoaderDllPublicAbs()
    {
        return ProjectRootAbsPath() + "/layout-editor/web/public/Loader.dll";
    }

    /// <summary>导出前：bin/Release/Loader.dll（build.sh）→ web/public + web/dist（及 version.txt）。</summary>
    private static void SyncLoaderDllForExport()
    {
        var built = LoaderDllBuildAbs();
        if (!File.Exists(built))
        {
            Debug.LogWarning("[SetExporter] 未找到 " + built
                + "，请先执行 Assets/WebCustomStubRuntime/Loader~/build.sh。");
            return;
        }
        var builtVer = ReadVersionTxtKey(
            ProjectRootAbsPath() + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/version.txt",
            "Loader");
        if (string.IsNullOrEmpty(builtVer))
            builtVer = LoaderBuildVersionFromSource("Loader");
        var publicDll = LoaderDllPublicAbs();
        var needCopy = !File.Exists(publicDll);
        if (!needCopy && File.GetLastWriteTimeUtc(built) > File.GetLastWriteTimeUtc(publicDll))
            needCopy = true;
        var publicVer = EffectiveLoaderVersion();
        if (!string.IsNullOrEmpty(builtVer) && builtVer != publicVer)
            needCopy = true;
        if (!needCopy)
            return;
        var publicDir = Path.GetDirectoryName(publicDll);
        if (!string.IsNullOrEmpty(publicDir) && !Directory.Exists(publicDir))
            Directory.CreateDirectory(publicDir);
        File.Copy(built, publicDll, true);
        var builtVersionTxt = ProjectRootAbsPath()
            + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/version.txt";
        CopyIfExists(builtVersionTxt, ProjectRootAbsPath() + "/layout-editor/web/public/version.txt");
        CopyIfExists(built, ProjectRootAbsPath() + "/layout-editor/web/dist/Loader.dll");
        CopyIfExists(builtVersionTxt, ProjectRootAbsPath() + "/layout-editor/web/dist/version.txt");
        Debug.Log("[SetExporter] 已同步 Loader.dll → web/public（及 dist），版本 " + builtVer);
    }

    private static void CopyIfExists(string source, string dest)
    {
        if (!File.Exists(source))
            return;
        var dir = Path.GetDirectoryName(dest);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);
        File.Copy(source, dest, true);
    }

    /// <summary>阻断导出：Loader.PluginVersion 必须不低于 StubVersion（semver 门控 requires.txt）。</summary>
    private static void EnsureLoaderMatchesRuntime()
    {
        var runtime = StubVersionValue();
        var loader = EffectiveLoaderVersion();
        if (string.IsNullOrEmpty(loader))
            throw new Exception("Loader 版本未知：请先执行 Assets/WebCustomStubRuntime/Loader~/build.sh，"
                + "并确认 layout-editor/web/public/Loader.dll 存在。");
        if (CompareSemver(loader, runtime) < 0)
            throw new Exception("Loader.dll 版本（" + loader + "）与统一运行时 SSOT（" + runtime
                + "）不兼容：Loader 低于运行时要求。关卡 requires.txt 将写入 " + runtime
                + "，已装 Loader 必须 ≥ 该版本才会加载 stub 清单。请 build.sh 编译后重新导出依赖包。");
    }

    private static int CompareSemver(string left, string right)
    {
        var a = (left ?? "").Split('.');
        var b = (right ?? "").Split('.');
        for (var i = 0; i < 3; i++)
        {
            int av;
            int bv;
            if (!int.TryParse(i < a.Length ? a[i] : "0", out av)) av = 0;
            if (!int.TryParse(i < b.Length ? b[i] : "0", out bv)) bv = 0;
            if (av != bv) return av.CompareTo(bv);
        }
        return 0;
    }

    private static string EffectiveLoaderVersion()
    {
        var fromPublic = ReadVersionTxtKey(
            ProjectRootAbsPath() + "/layout-editor/web/public/version.txt", "Loader");
        if (!string.IsNullOrEmpty(fromPublic))
            return fromPublic;
        var fromBuild = ReadVersionTxtKey(
            ProjectRootAbsPath() + "/Assets/WebCustomStubRuntime/Loader~/bin/Release/version.txt",
            "Loader");
        if (!string.IsNullOrEmpty(fromBuild))
            return fromBuild;
        return LoaderBuildVersionFromSource("Loader");
    }

    private static string ReadVersionTxtKey(string path, string key)
    {
        try
        {
            if (!File.Exists(path))
                return "";
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = (lines[i] ?? "").Trim();
                if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                    return line.Substring(key.Length + 1).Trim();
            }
        }
        catch { }
        return "";
    }

    /// <summary>统一运行时 SSOT 版本号（反射 CustomStub.StubVersion.Value，缺失回落）。</summary>
    private static string StubVersionValue()
    {
        try
        {
            var t = LayoutEditorStubIO.FindCustomStubType("", "StubVersion");
            if (t != null)
            {
                var f = t.GetField("Value", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (f != null)
                {
                    var v = f.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(v))
                        return SanitizeVersion(v);
                }
            }
        }
        catch { }
        return "0";
    }

    /// <summary>写 requires.txt 到临时目录并返回绝对路径（内容 = SSOT 版本号单行）。</summary>
    private static string WriteRequiresFile(string setName)
    {
        try
        {
            var dir = ExportRootAbsPath();
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var path = dir + "/._requires_" + setName + ".txt";
            File.WriteAllText(path, StubVersionValue());
            return path;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 写 requires.txt 失败: " + ex.Message);
            return null;
        }
    }

    /// <summary>v3.5.0 写 stub_levels.txt（逐关卡清单）到临时目录并返回绝对路径。
    /// 内容：'#' 头注释 + 每行 "&lt;关卡&gt;|&lt;特征1,特征2,...&gt;"（levelLines 为
    /// "集|关卡|特征" 前缀匹配后的关卡段）。空清单也写文件（文件缺失会被 loader
    /// 按「旧版导出」处理，导致该集 stub 运行时休眠）。</summary>
    private static string WriteStubLevelsFile(string setName, List<string> levelLines)
    {
        try
        {
            var dir = ExportRootAbsPath();
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var path = dir + "/._stublevals_" + setName + ".txt";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("# web stub level manifest (v3.5.0+). Format: <level>|<feature,feature,...>");
            sb.AppendLine("# Written by the level-set exporter; consumed by OC2LevelRuntimeLoader/");
            sb.AppendLine("# CustomStub.EntryPoint for per-level gating. Do not edit by hand.");
            for (int i = 0; i < levelLines.Count; i++)
            {
                var line = levelLines[i];
                var firstBar = line.IndexOf('|');
                if (firstBar >= 0 && firstBar < line.Length - 1)
                    sb.AppendLine(line.Substring(firstBar + 1));
            }
            File.WriteAllText(path, sb.ToString());
            return path;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[SetExporter] 写 stub_levels.txt 失败（该集将被 loader 按旧版处理，运行时休眠）: " + ex.Message);
            return null;
        }
    }

    private static List<string> CollectScenePaths(string setDir)
    {
        var result = new List<string>();
        var scenesDir = setDir + "/scenes";
        if (!AssetDatabase.IsValidFolder(scenesDir))
            return result;
        foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { scenesDir }))
        {
            var p = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(p) && File.Exists(AbsPath(p)))
                result.Add(p);
        }
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    /// <summary>Enforce native set ownership again after scene preparation.</summary>
    private static void EnsureSceneBundleNames(string setName, List<string> scenePaths)
    {
        // Prepare can create new assets; enforce ownership again before building.
        LayoutEditorSetBundleOwnership.Normalize(setName);
    }

    private static string FindSetVersion(string setName)
    {
        var dataDir = LevelSetsRoot + "/" + setName + "/data";
        if (!AssetDatabase.IsValidFolder(dataDir))
            return "";
        foreach (var guid in AssetDatabase.FindAssets("t:LevelSetInfoSO", new[] { dataDir }))
        {
            var so = AssetDatabase.LoadAssetAtPath<LevelSetInfoSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (so != null)
                return so.version ?? "";
        }
        return "";
    }

    private static string SanitizeVersion(string version)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in (version ?? "").Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch == '.' || ch == '-' || ch == '_')
                sb.Append(ch);
            else
                sb.Append('-');
        }
        var s = sb.ToString();
        return s.Length > 0 ? s : "0";
    }

    private static bool HasJunkExtension(string path)
    {
        var lower = path.ToLower();
        return lower.EndsWith(".manifest") || lower.EndsWith(".meta");
    }

    private static string AbsPath(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return "";
        var dataPath = Application.dataPath.Replace('\\', '/');
        if (assetPath.StartsWith("Assets/", StringComparison.Ordinal))
            return dataPath + assetPath.Substring("Assets".Length);
        return assetPath;
    }

    /// <summary>工程根目录绝对路径（Assets 的父目录，正斜杠）。</summary>
    private static string ProjectRootAbsPath()
    {
        var root = Path.GetDirectoryName(Application.dataPath.Replace('\\', '/'));
        return (root ?? "").Replace('\\', '/');
    }

    /// <summary>Unity 按 bundle 名首段建子目录；收集与关卡集文件夹同名（及历史大小写变体）的产物目录。</summary>
    private static List<string> CollectSetBundleOutputDirs(string setName)
    {
        var dirs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<string> add = rel =>
        {
            if (string.IsNullOrEmpty(rel) || !seen.Add(rel))
                return;
            dirs.Add(rel);
        };
        add(BundlesRoot + "/" + setName);
        var setDir = LevelSetsRoot + "/" + setName;
        var importer = AssetImporter.GetAtPath(setDir);
        if (importer != null && !string.IsNullOrEmpty(importer.assetBundleName))
        {
            var slash = importer.assetBundleName.IndexOf('/');
            if (slash > 0)
                add(BundlesRoot + "/" + importer.assetBundleName.Substring(0, slash));
        }
        return dirs;
    }

    private static string ResolveBuiltSetBundleDir(string setName)
    {
        foreach (var rel in CollectSetBundleOutputDirs(setName))
        {
            var abs = AbsPath(rel);
            if (Directory.Exists(abs) && Directory.GetFiles(abs).Length > 0)
                return abs;
        }
        return null;
    }

    /// <summary>关卡集 bundle 前缀应与文件夹名一致（LaTiao/info_LaTiao），否则 OC2DIYLevel
    ///  找不到 info_* 文件、地板材质/LevelInfo 不会加载。</summary>
    private static List<string> ValidateSetBundleNaming(string setName)
    {
        var warnings = new List<string>();
        if (string.IsNullOrEmpty(setName))
            return warnings;
        var expectedInfo = setName + "/info_" + setName;
        var setDir = LevelSetsRoot + "/" + setName;
        var setImporter = AssetImporter.GetAtPath(setDir);
        if (setImporter != null && !string.IsNullOrEmpty(setImporter.assetBundleName)
            && !string.Equals(setImporter.assetBundleName, expectedInfo, StringComparison.Ordinal))
        {
            warnings.Add("关卡集根目录 AssetBundle「" + setImporter.assetBundleName
                + "」与约定「" + expectedInfo + "」不一致——真机可能无法 LoadFromFile info bundle。");
        }
        var scenesDir = setDir + "/scenes";
        if (!AssetDatabase.IsValidFolder(scenesDir))
            return warnings;
        foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { scenesDir }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var sceneImporter = AssetImporter.GetAtPath(path);
            if (sceneImporter == null || string.IsNullOrEmpty(sceneImporter.assetBundleName))
                continue;
            var prefix = setName + "/";
            if (!sceneImporter.assetBundleName.StartsWith(prefix, StringComparison.Ordinal))
            {
                warnings.Add("场景「" + path + "」bundle「" + sceneImporter.assetBundleName
                    + "」前缀不是「" + prefix + "」。");
            }
        }
        return warnings;
    }

    private const string EmbeddedBuiltInStandardShader =
        "m_Shader: {fileID: 7, guid: 0000000000000000f000000000000000, type: 0}";

    /// <summary>导出前扫描场景 YAML：内嵌 built-in Standard 材质在 Player 中会粉紫，
    ///  应持久化为 LevelSets/&lt;set&gt;/materials/ 资产。</summary>
    private static List<string> ValidateSceneForPlayerBuild(string sceneAssetPath)
    {
        var warnings = new List<string>();
        var abs = AbsPath(sceneAssetPath);
        if (string.IsNullOrEmpty(abs) || !File.Exists(abs))
            return warnings;

        var text = File.ReadAllText(abs);
        var sections = text.Split(new[] { "--- !u!21 &" }, StringSplitOptions.None);
        for (int i = 1; i < sections.Length; i++)
        {
            var block = sections[i];
            if (!block.StartsWith("Material:", StringComparison.Ordinal)
                && block.IndexOf("\nMaterial:", StringComparison.Ordinal) < 0)
                continue;
            if (!block.Contains("m_PrefabInternal: {fileID: 0}"))
                continue;
            if (!block.Contains(EmbeddedBuiltInStandardShader))
                continue;

            var nameMatch = Regex.Match(block, @"m_Name:\s*(.+)");
            var matName = nameMatch.Success ? nameMatch.Groups[1].Value.Trim() : "(unknown)";
            warnings.Add(sceneAssetPath + ": 内嵌 Standard Shader 材质「" + matName
                + "」在 Player 中会粉紫；请持久化到 LevelSets/<set>/materials/ 资产。");
            if (Regex.IsMatch(matName, @"_tiling\d+x\d+", RegexOptions.IgnoreCase))
            {
                warnings.Add(sceneAssetPath + ": 烘焙地板材质「" + matName
                    + "」应持久化为工程 .mat 资产而非场景内嵌。");
            }
        }

        var sceneImporter = AssetImporter.GetAtPath(sceneAssetPath);
        if (sceneImporter != null && !string.IsNullOrEmpty(sceneImporter.assetBundleName))
        {
            var sceneBundle = sceneImporter.assetBundleName;
            foreach (Match m in Regex.Matches(text, @"guid:\s*([a-f0-9]{32})", RegexOptions.IgnoreCase))
            {
                var refPath = AssetDatabase.GUIDToAssetPath(m.Groups[1].Value);
                if (string.IsNullOrEmpty(refPath) || refPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                    continue;
                var refImporter = AssetImporter.GetAtPath(refPath);
                if (refImporter == null || string.IsNullOrEmpty(refImporter.assetBundleName))
                    continue;
                if (refImporter.assetBundleName != sceneBundle)
                    continue;
                warnings.Add(sceneAssetPath + ": 资产「" + refPath + "」与场景共用 bundle「"
                    + sceneBundle + "」——Unity 禁止 scene+asset 同包，请改为 info bundle。");
            }
        }
        return warnings;
    }

    /// <summary>信息级：场景引用的 commonW1 资产（由 Loader 常驻加载，非 stub）。</summary>
    private static string DescribeCommonW1PrefabRefs(string sceneAssetPath)
    {
        var abs = AbsPath(sceneAssetPath);
        if (string.IsNullOrEmpty(abs) || !File.Exists(abs))
            return null;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var text = File.ReadAllText(abs);
        foreach (Match m in Regex.Matches(text, @"guid:\s*([a-f0-9]{32})", RegexOptions.IgnoreCase))
        {
            var path = AssetDatabase.GUIDToAssetPath(m.Groups[1].Value);
            if (string.IsNullOrEmpty(path))
                continue;
            path = path.Replace('\\', '/');
            if (!path.StartsWith("Assets/commonW1/", StringComparison.OrdinalIgnoreCase))
                continue;
            if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                seen.Add(path);
        }
        if (seen.Count == 0)
            return null;
        return sceneAssetPath + ": 引用 commonW1 预制体 " + seen.Count + " 个（Loader 常驻，非 CustomStub）："
            + string.Join(", ", new List<string>(seen).ToArray());
    }
}
