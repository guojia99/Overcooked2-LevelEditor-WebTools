#!/usr/bin/env python3
"""Test extracted SetExporter stages and DTOs with net8.0 / C# 4.

Run: python3 layout-editor/scripts/check-export-stages.py
Requires dotnet SDK 8. Production sources are read-only; all generated files
stay in a temporary directory. No Unity, bundles, exports, or NuGet packages.
SessionState and JSON are API doubles, not Unity domain reload/serialization.
The actual gate, restore, resume and five-argument StartExport methods execute;
Prepare checkpoint validation, cursor restoration, waiting, final-save barrier
and FinishExportSession also execute production methods. Scene preparation,
asset saving, build entry and Unity serialization use doubles; builds never run.
"""
import os
from pathlib import Path
import re
import subprocess
import tempfile


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Assets/Editor/LayoutEditor/LayoutEditorSetExporter.cs"
MODELS = SOURCE.with_name("LayoutEditorModels.cs")
SERVER = SOURCE.with_name("LayoutEditorHttpServer.cs")
TOKENS = r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/|[{}]'
METHODS = [
    "GetStatus", "SetPhase", "FindStageLocked", "ResetStagesLocked",
    "SnapshotStagesLocked", "SealStageLocked", "SetStageProgress",
    "RecordExportError", "CompleteStagesLocked", "TryGateRuntimeReady",
    "RestorePendingStages", "ClearPendingExport", "ResumePendingExport",
    "ScheduleResumeRetry", "ResumeRetryTick", "SuspendForCompile", "PersistSession", "RestoreSession", "RecoverInterruptedExport",
    "TryResumePreparedExport", "ValidatePrepareResume", "CommitPrepareResume", "RestorePrepareCursor",
    "GetStageProgressSummary", "PrepareCheckpoint", "ScheduleExportContinuation", "ContinueExportAfterPrepare",
    "SettleCurrentAndMaybeContinue", "SavePreparedAssetsAndWait", "FinishExportSession",
    "NormalizeSelectedLevels",
]
FIELDS = [
    "LevelSetsRoot", "_phaseTimer", "StagePhases", "_stages", "_lock",
    "_status", "_setName", "_setNames", "_phase", "_message", "_error",
    "_zipFileName", "_zipAbsPath", "_fileCount", "_usesCustomStub", "_mode",
    "_depsVersion", "_selectedLevels", "_setInfoMutatedAssetPath",
    "_setInfoMutatedSetName", "_setInfoSavedLevelInfos", "PendingKey",
    "PendingAtKey", "PendingStagesKey", "_resumeNextCheck", "_deferredCompile", "_exportId", "SessionKey", "_resumePrevActive",
    "_prepareDiagnostic", "_prepareResume", "_prepareReloads", "_prepareStartedAt", "_prepareReopen",
    "_prepareReadyAt", "_prepareWaitStartedAt", "_sessionSavedAt", "_exportYielding", "_depsYield",
    "_prepareSetNames", "_prepareJoinedName", "_prepareIncluded", "_preparePerSetScenes",
    "_prepareStubLines", "_prepareSteps", "_prepareIndex", "_emptyOptionalBundles",
]


def extract(source, declaration):
    matches = list(re.finditer(declaration, source))
    if len(matches) != 1:
        raise AssertionError("Expected one production declaration: " + declaration)
    match = matches[0]
    start = source.index("{", match.start())
    depth = 0
    for token in re.finditer(TOKENS, source[start:]):
        if token.group() == "{":
            depth += 1
        elif token.group() == "}":
            depth -= 1
            if depth == 0:
                return source[match.start():start + token.end()]
    raise AssertionError("Unbalanced production declaration: " + declaration)


def fastpath_contract(source, server, methods):
    # Fail closed if the managed-only closure gains an unreviewed call. In
    # particular Debug/JsonUtility/SessionState must not enter this read path.
    allowed = {"GetStatus", "SnapshotStagesLocked", "Add", "SetExportStatusDto",
               "SetExportStageDto", "List", "lock", "foreach", "if"}
    for name in ("GetStatus", "SnapshotStagesLocked"):
        code = re.sub(TOKENS, lambda m: m.group() if m.group() in "{}" else "", methods[name])
        calls = set(re.findall(r"\b(\w+)\s*(?:<[^<>]+>)?\s*\(", code))
        if calls - allowed:
            raise AssertionError(name + " fastpath has unreviewed calls: " + str(sorted(calls - allowed)))
        if re.search(r"\b(UnityEngine|UnityEditor|EditorApplication|AssetDatabase|Debug|JsonUtility|SessionState)\b", code):
            raise AssertionError(name + " fastpath touches a Unity API")
    fast = extract(server, r"    private static bool TryServeExportFastPath\(")
    branch = extract(fast, r"            if \(isStatus\)")
    if not re.search(r"LayoutEditorJson\.ToJson\(LayoutEditorSetExporter\.GetStatus\(\)\)", branch):
        raise AssertionError("Listener status fastpath no longer serializes GetStatus")
    if '"/api/set/export/status"' not in fast:
        raise AssertionError("Missing listener status route")
    constructor = extract(source, r"    static LayoutEditorSetExporter\(\)")
    if "RestorePendingStages();" not in constructor or "delayCall += ResumePendingExport;" not in constructor:
        raise AssertionError("Domain reload no longer restores stages and schedules resume")
    for name in ("TryGateRuntimeReady", "ResumePendingExport", "ContinueExportAfterPrepare"):
        if not re.search(r"catch \(System\.Threading\.ThreadAbortException\)\s*\{ throw; \}\s*catch \(Exception", methods[name]):
            raise AssertionError(name + " must preserve pending state during domain unload")
    settle = extract(source, r"    private static void SettleCurrentScene\(")
    advance = methods["SettleCurrentAndMaybeContinue"]
    assert advance.index("SettleCurrentScene();") < advance.index('_prepareIndex++;') < advance.index('CommitPrepareResume("prepare")')
    assert settle.index("SaveScenePrepared(scene, false)") < settle.index("ValidateSceneForPlayerBuild(step.scenePath)")
    finish = extract(source, r"    private static void FinishPreparedExport\(")
    assert "AssetDatabase.SaveAssets();" not in finish
    assert finish.index("_prepareResume = null;") < finish.index("ApplyLevelSelectionFilter(")
    pseudo = SOURCE.with_name("LayoutEditorPseudoReload.cs").read_text(encoding="utf-8")
    for name in ("ForcePrepareManagerStrict", "SaveScenePrepared"):
        code = extract(pseudo, r"    (?:private|public) static void " + name + r"\(")
        assert code.index("catch (System.Threading.ThreadAbortException)") < code.index("catch (Exception")
    print("PASS: source contracts: managed-only GetStatus closure, listener fastpath, reload wiring", flush=True)


HARNESS = r'''
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Text.Json;

static class ApiGuard
{
    internal static bool Forbidden;
    internal static void Touch()
    { if (Forbidden) throw new Exception("Unity API reached from GetStatus"); }
}
static class Debug
{
    public static void Log(string value) { ApiGuard.Touch(); }
    public static void LogWarning(string value) { ApiGuard.Touch(); }
    public static void LogException(Exception value) { ApiGuard.Touch(); }
}
static class SessionState
{
    internal static readonly Dictionary<string, string> Values = new Dictionary<string, string>();
    public static void SetString(string key, string value) { ApiGuard.Touch(); Values[key] = value; }
    public static string GetString(string key, string fallback)
    { ApiGuard.Touch(); string value; return Values.TryGetValue(key, out value) ? value : fallback; }
}
static class JsonUtility
{
    static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };
    public static string ToJson(object value)
    { ApiGuard.Touch(); return JsonSerializer.Serialize(value, value.GetType(), Options); }
    public static T FromJson<T>(string value)
    {
        ApiGuard.Touch();
        // Reflect public fields so the production private snapshot type needs no
        // visibility or constructor changes for the net8 serializer double.
        object result = Activator.CreateInstance(typeof(T), true);
        using (var document = JsonDocument.Parse(value))
            foreach (var field in typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                JsonElement element;
                if (document.RootElement.TryGetProperty(field.Name, out element))
                    field.SetValue(result, JsonSerializer.Deserialize(element.GetRawText(), field.FieldType, Options));
            }
        return (T)result;
    }
}
static class EditorApplication
{
    public static Action delayCall, update;
    public static double Clock = 10.0;
    public static bool isCompiling, isUpdating, isPlayingOrWillChangePlaymode;
    public static double timeSinceStartup { get { ApiGuard.Touch(); return Clock; } }
}
static class AssetDatabase
{
    public static int Saves;
    public static Action OnSave;
    public static readonly Dictionary<string, List<string>> Scenes = new Dictionary<string, List<string>>();
    public static bool IsValidFolder(string path)
    { ApiGuard.Touch(); return path == "Assets/LevelSets/fixture" || Scenes.ContainsKey(path); }
    public static void SaveAssets() { Saves++; if (OnSave != null) OnSave(); }
}
static class LayoutEditorPseudoReload
{
    public static bool ExportBuildInProgress;
    public static int Previews;
    public static void ForcePrepareForExportStrict(bool requireManager) { }
    public static void ReloadPseudoAssetsFull() { Previews++; }
}
static class LayoutEditorLog
{
    public static void Log(string value) { ApiGuard.Touch(); }
    public static void LogWarning(string value) { ApiGuard.Touch(); }
}
static class EditorUtility
{
    public static void ClearProgressBar() { }
}
static class LayoutEditorWebAssetExporter
{
    public static SetExportStatusDto GetStatus()
    { ApiGuard.Touch(); return new SetExportStatusDto { status = "idle" }; }
}
class LevelInfoSO { }
static class EditorSceneManager
{
    public static string Active = "fixture-scene";
    public static Scene GetActiveScene() { return new Scene { path = Active }; }
    public static void OpenScene(string path) { Active = path; }
}
class Scene { public string path = "fixture-scene"; }

class ExportStages
{
    public static Func<string> RuntimeReadyGate;
    static int checks, failures, groups;
    static int backups, restores, primes, settlements, builds, coreRuns, sceneRuns;
    static Action OnSettle;
    static void RecoverSetInfoBackups() { ApiGuard.Touch(); }
    static void RecoverSetInfoBackups(bool interrupted) { ApiGuard.Touch(); backups++; }
    static void RestoreSetInfoMutation() { restores++; }
    static string AbsPath(string path) { return path; }
    static List<string> CollectScenePaths(string root)
    { List<string> scenes; return AssetDatabase.Scenes.TryGetValue(root, out scenes) ? new List<string>(scenes) : new List<string>(); }
    static string StubVersionValue() { return "1.0.0"; }
    static string NormalizeDepsVersion(string value) { return value ?? "1.0.0"; }
    static void RunExport() { throw new Exception("Build callback must never run in stage harness"); }
    static bool RunExportCore(List<string> sets, List<string> selection)
    { coreRuns++; CommitPrepareResume("scenes"); ScheduleExportContinuation(); return true; }
    static void BeginScenePreparation(List<string> sets, List<string> selection)
    { sceneRuns++; }
    static void OpenAndPrimeCurrentScene()
    {
        primes++;
        EditorSceneManager.Active = _prepareSteps[_prepareIndex].scenePath;
        SetPhase("prepare", "primed"); SetStageProgress(_prepareIndex, _prepareSteps.Count);
    }
    static void SettleCurrentScene() { settlements++; if (OnSettle != null) OnSettle(); }
    static void FinishPreparedExport()
    { _prepareResume = null; PersistSession(); SetPhase("build", "build double"); builds++; }
    static void ExportDepsOnly(string setName, string version) { builds++; }
    static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL: " + label); }
    }
    static void Test(string name, Action body)
    {
        groups++;
        int before = failures;
        try { body(); }
        catch (Exception ex) { Check(false, name + ": " + ex); }
        Console.WriteLine((before == failures ? "PASS: " : "FAILED: ") + name);
    }
    static void Fresh(string mode)
    {
        _phaseTimer.Reset(); _phase = ""; _status = "idle"; _error = "";
        _message = ""; _setName = ""; _deferredCompile = false;
        SessionState.Values.Clear(); EditorApplication.delayCall = null;
        EditorApplication.update = null; RuntimeReadyGate = null;
        EditorApplication.Clock = 10; EditorApplication.isCompiling = false;
        EditorApplication.isUpdating = false; EditorApplication.isPlayingOrWillChangePlaymode = false;
        _emptyOptionalBundles.Clear(); _sessionSavedAt = 0;
        primes = settlements = builds = coreRuns = sceneRuns = backups = restores = 0;
        AssetDatabase.Saves = 0; AssetDatabase.OnSave = null; OnSettle = null;
        AssetDatabase.Scenes.Clear();
        AssetDatabase.Scenes["Assets/LevelSets/fixture"] = new List<string> {
            "Assets/LevelSets/fixture/scenes/s_other.unity", "Assets/LevelSets/fixture/scenes/s_selected.unity" };
        LayoutEditorPseudoReload.ExportBuildInProgress = false;
        LayoutEditorPseudoReload.Previews = 0;
        Check(StartExport(new List<string> { "fixture" }, mode, "2.3.4", null, null) == null,
            "actual StartExport accepts fixture");
    }
    static SetExportStageDto Stage(SetExportStatusDto status, string phase)
    { return status.stages.Find(delegate(SetExportStageDto s) { return s.phase == phase; }); }
    static void FixedStages()
    {
        var expected = new[] { "queued", "starting", "compile", "preflight", "orphan-clean",
            "dual-stub-clean", "prepare", "build", "package", "zip", "restore" };
        foreach (string mode in new[] { "all", "levels", "deps" })
        {
            Fresh(mode);
            var status = GetStatus();
            Check(status.stages.Count == 11, mode + " has exactly eleven stages");
            for (int i = 0; i < expected.Length; i++)
            {
                var stage = status.stages[i];
                bool skipped = mode == "deps" && i >= 3 && i <= 6;
                Check(stage.phase == expected[i], mode + " ordered phase " + i);
                Check(stage.state == (i == 0 ? "running" : skipped ? "skipped" : "waiting"),
                    mode + " initial state " + expected[i]);
                Check(stage.completed == 0 && stage.total == 0 && stage.elapsedMs >= 0,
                    mode + " initial counters " + expected[i]);
            }
        }
    }
    static void Timing()
    {
        Fresh("all"); SetPhase("prepare", "first");
        FindStageLocked("prepare").elapsedMs = 123;
        Thread.Sleep(30);
        long timer = _phaseTimer.ElapsedMilliseconds;
        long before = Stage(GetStatus(), "prepare").elapsedMs;
        SetPhase("prepare", "second");
        Check(_phaseTimer.IsRunning && _phaseTimer.ElapsedMilliseconds >= timer,
            "repeated prepare does not reset Stopwatch");
        Check(FindStageLocked("prepare").elapsedMs == 123
            && Stage(GetStatus(), "prepare").elapsedMs >= before,
            "repeated prepare preserves base and accumulated elapsed");
        Check(Stage(GetStatus(), "prepare").message == "second", "repeated phase updates message");
        Thread.Sleep(25);
        long active = Stage(GetStatus(), "prepare").elapsedMs;
        Check(active > before, "active snapshot elapsed continues increasing");
        Check(FindStageLocked("prepare").elapsedMs == 123, "polling never accumulates into stored elapsed");
        SetPhase("build", "building");
        long sealedMs = FindStageLocked("prepare").elapsedMs;
        Check(sealedMs >= active && FindStageLocked("prepare").state == "done", "different phase seals elapsed");
        Thread.Sleep(25);
        Check(Stage(GetStatus(), "prepare").elapsedMs == sealedMs, "sealed phase stops accumulating");
        Check(Stage(GetStatus(), "build").elapsedMs > 0 && FindStageLocked("build").elapsedMs == 0,
            "new phase has independent running timer");
    }
    static void CopyAndFastpath()
    {
        Fresh("all"); SetPhase("prepare", "original"); SetStageProgress(2, 7);
        var copy = GetStatus(); var stage = Stage(copy, "prepare");
        stage.phase = "tampered"; stage.state = "error"; stage.elapsedMs = -1;
        stage.completed = 99; stage.total = -2; stage.message = "tampered";
        copy.status = "error"; copy.setName = "tampered"; copy.message = "tampered";
        copy.stages.Clear(); copy.stages.Add(new SetExportStageDto { phase = "injected" });
        var fresh = GetStatus(); var actual = Stage(fresh, "prepare");
        Check(!object.ReferenceEquals(copy, fresh) && !object.ReferenceEquals(copy.stages, fresh.stages)
            && !object.ReferenceEquals(stage, actual), "status, list and each stage are independent");
        Check(fresh.status == "running" && fresh.setName == "fixture" && fresh.stages.Count == 11
            && actual.state == "running" && actual.elapsedMs >= 0 && actual.completed == 2
            && actual.total == 7 && actual.message == "original", "caller mutation cannot change internal state");
        Exception caught = null;
        ApiGuard.Forbidden = true;
        try
        {
            var thread = new Thread(delegate() {
                try { for (int i = 0; i < 100; i++) GetStatus(); }
                catch (Exception ex) { caught = ex; }
            });
            thread.Start(); thread.Join();
        }
        finally { ApiGuard.Forbidden = false; }
        Check(caught == null, "listener-thread GetStatus never invokes API doubles");
    }
    static void Progress()
    {
        Fresh("all"); SetPhase("prepare", "counting");
        int[,] cases = { { -1, 5, 0, 5 }, { 9, 5, 5, 5 }, { 3, -5, 0, 0 },
            { -1, -1, 0, 0 }, { 2, 5, 2, 5 }, { 1, 0, 0, 0 },
            { int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue },
            { int.MinValue, int.MinValue, 0, 0 } };
        for (int i = 0; i < cases.GetLength(0); i++)
        {
            SetStageProgress(cases[i, 0], cases[i, 1]);
            var s = Stage(GetStatus(), "prepare");
            Check(s.completed == cases[i, 2] && s.total == cases[i, 3], "progress clamps case " + i);
        }
    }
    static void ErrorAndRestore()
    {
        Fresh("all"); SetPhase("build", "build"); Thread.Sleep(20);
        RecordExportError("original build failure", false);
        var failed = GetStatus();
        Check(failed.status == "running" && failed.error == "original build failure"
            && Stage(failed, "build").state == "error", "nonterminal failure keeps session running");
        long elapsed = Stage(failed, "build").elapsedMs;
        SetPhase("restore", "restore preview");
        var restoring = GetStatus();
        Check(Stage(restoring, "build").state == "error"
            && Stage(restoring, "build").message == "original build failure"
            && Stage(restoring, "build").elapsedMs == elapsed, "original failed stage survives restore");
        Check(restoring.status == "running" && restoring.phase == "restore"
            && Stage(restoring, "restore").state == "running", "restore runs independently");
        Thread.Sleep(20); lock (_lock) { CompleteStagesLocked(); }
        var done = GetStatus();
        Check(done.status == "error" && done.phase == "error" && done.error == "original build failure"
            && done.message == done.error, "whole session ends error after successful restore");
        Check(Stage(done, "build").state == "error" && Stage(done, "restore").state == "done"
            && Stage(done, "restore").elapsedMs > 0 && !_phaseTimer.IsRunning, "restore completion preserves failure and seals timer");
        Fresh("all"); SetPhase("build", "build"); RecordExportError("first", false);
        SetPhase("restore", "restore"); RecordExportError("second", false);
        lock (_lock) { CompleteStagesLocked(); }
        Check(GetStatus().error == "first" && FindStageLocked("restore").state == "error",
            "restore failure keeps first error and its own failed stage");
        Fresh("all"); SetPhase("starting", "gate"); RecordExportError("fatal gate", true);
        Check(GetStatus().status == "error" && FindStageLocked("starting").state == "error",
            "terminal gate error completes session");
    }
    static void Success()
    {
        Fresh("all");
        foreach (string phase in new[] { "starting", "preflight", "orphan-clean", "dual-stub-clean",
            "prepare", "build", "package", "zip", "restore" }) SetPhase(phase, phase);
        lock (_lock) { CompleteStagesLocked(); }
        var done = GetStatus();
        Check(done.status == "done" && done.phase == "done" && done.error == "", "successful session completes");
        foreach (var stage in done.stages)
            Check(stage.state == (stage.phase == "compile" ? "skipped" : "done"),
                "success final state " + stage.phase);
        long elapsed = Stage(done, "restore").elapsedMs; Thread.Sleep(20);
        Check(Stage(GetStatus(), "restore").elapsedMs == elapsed, "completed timer is stable");
    }
    static void Suspend()
    {
        Fresh("levels"); _selectedLevels = new List<string> { "s_selected" };
        SetPhase("starting", "start"); FindStageLocked("starting").elapsedMs = 211;
        RuntimeReadyGate = delegate { return "compiling"; };
        Check(!TryGateRuntimeReady(), "actual gate suspends compiling export");
        Check(_deferredCompile && GetStatus().phase == "compile" && EditorApplication.update != null,
            "suspension marks compile and schedules retry");
        var json = SessionState.GetString(PendingStagesKey, "");
        var saved = JsonUtility.FromJson<PendingStagesSnapshot>(json);
        Check(saved.setName == "fixture" && saved.mode == "levels" && saved.stages.Count == 11
            && saved.stages.Find(delegate(SetExportStageDto s) { return s.phase == "starting"; }).elapsedMs >= 211,
            "SessionState snapshot contains actual accumulated stages and metadata");
        Check(SessionState.GetString(PendingKey, "") == "fixture\tlevels\t1.0.0\tsel=s_selected",
            "pending task retains selected levels and normalized levels-mode version");
        FindStageLocked("compile").elapsedMs = 999;
        Check(SessionState.GetString(PendingStagesKey, "") == json, "persisted JSON detached from live stages");
    }
    static void ReloadMemory()
    {
        _phaseTimer.Reset(); _stages = new List<SetExportStageDto>();
        _phase = ""; _status = "idle"; _mode = "all"; _setName = ""; _deferredCompile = false;
        _prepareResume = null; _prepareSteps = null; _prepareStubLines = null;
        _preparePerSetScenes = null; _prepareIncluded = null; _prepareSetNames = null;
        _prepareIndex = 0; _prepareReopen = false; _exportYielding = false; _depsYield = false;
        _prepareReloads = 0; _prepareStartedAt = _prepareWaitStartedAt = _sessionSavedAt = 0;
        _setNames = new List<string>(); _selectedLevels = null; _emptyOptionalBundles.Clear();
        LayoutEditorPseudoReload.ExportBuildInProgress = false;
        EditorApplication.delayCall = null; EditorApplication.update = null;
    }
    static void PersistenceAndResume()
    {
        Suspend();
        var saved = JsonUtility.FromJson<PendingStagesSnapshot>(SessionState.GetString(PendingStagesKey, ""));
        var compile = saved.stages.Find(delegate(SetExportStageDto s) { return s.phase == "compile"; });
        compile.elapsedMs = 431; compile.completed = 3; compile.total = 9;
        SessionState.SetString(PendingStagesKey, JsonUtility.ToJson(saved));
        SessionState.SetString(PendingAtKey, DateTime.UtcNow.AddMilliseconds(-350).Ticks.ToString());
        ReloadMemory(); RestorePendingStages();
        long restoredBase = FindStageLocked("compile").elapsedMs;
        Check(restoredBase >= 781 && _deferredCompile && _phaseTimer.IsRunning,
            "reload adds nonnegative wall-time compilation gap to saved elapsed");
        Check(GetStatus().setName == "fixture" && GetStatus().mode == "levels"
            && FindStageLocked("compile").completed == 3 && FindStageLocked("compile").total == 9,
            "reload restores snapshot metadata and progress");
        Thread.Sleep(25);
        long beforeResume = Stage(GetStatus(), "compile").elapsedMs;
        long starting = FindStageLocked("starting").elapsedMs;
        RuntimeReadyGate = delegate { return null; };
        ResumePendingExport();
        var resumed = GetStatus();
        Check(resumed.status == "running" && resumed.phase == "queued" && !_deferredCompile
            && EditorApplication.delayCall != null, "actual ResumePendingExport starts actual StartExport");
        Check(Stage(resumed, "compile").state == "done" && Stage(resumed, "compile").elapsedMs >= beforeResume
            && Stage(resumed, "starting").elapsedMs == starting, "resume retains compile gap, active time and previous phases");
        Check(_selectedLevels != null && _selectedLevels.Count == 1 && _selectedLevels[0] == "s_selected"
            && _depsVersion == "1.0.0", "resume hands selection and normalized version to StartExport");
        Check(SessionState.GetString(PendingKey, "") != "", "resume retains pending until callback gate acknowledges readiness");
        SetPhase("starting", "again"); Thread.Sleep(25); SetPhase("prepare", "prepare");
        Check(FindStageLocked("starting").elapsedMs > starting, "revisited starting phase adds elapsed rather than replacing it");
        SetPhase("restore", "restore"); lock (_lock) { CompleteStagesLocked(); }
        Check(GetStatus().status == "done" && FindStageLocked("compile").elapsedMs >= beforeResume,
            "resumed success retains compile history through completion");
        foreach (string stamp in new[] { DateTime.UtcNow.AddMinutes(1).Ticks.ToString(), "0", "invalid" })
        {
            SessionState.SetString(PendingKey, "fixture\tlevels\t2.3.4\tsel=");
            SessionState.SetString(PendingAtKey, stamp);
            SessionState.SetString(PendingStagesKey, JsonUtility.ToJson(saved));
            ReloadMemory(); RestorePendingStages();
            Check(FindStageLocked("compile").elapsedMs == 431,
                "future/missing/invalid timestamp cannot add negative compilation gap: " + stamp);
        }
        compile.elapsedMs = -500;
        SessionState.SetString(PendingStagesKey, JsonUtility.ToJson(saved));
        ReloadMemory(); RestorePendingStages();
        Check(FindStageLocked("compile").elapsedMs == 0, "negative persisted elapsed clamps to zero");
        Fresh("deps");
        SetPhase("starting", "deps start");
        RuntimeReadyGate = delegate { return "compiling"; };
        TryGateRuntimeReady(); Thread.Sleep(25);
        long firstCompile = Stage(GetStatus(), "compile").elapsedMs;
        RuntimeReadyGate = delegate { return null; }; ResumePendingExport();
        Check(_depsVersion == "2.3.4", "deps resume preserves explicit dependency version");
        SetPhase("starting", "second start");
        RuntimeReadyGate = delegate { return "compiling"; }; TryGateRuntimeReady();
        Thread.Sleep(25);
        long secondCompile = Stage(GetStatus(), "compile").elapsedMs;
        Check(secondCompile > firstCompile, "second compile suspension adds to first compile elapsed");
        RuntimeReadyGate = delegate { return null; }; ResumePendingExport();
        Check(FindStageLocked("compile").elapsedMs >= secondCompile,
            "second resume preserves cumulative compilation elapsed");
        foreach (string phase in new[] { "preflight", "orphan-clean", "dual-stub-clean", "prepare" })
            Check(FindStageLocked(phase).state == "skipped", "deps skip survives repeated resume: " + phase);
    }
    static void Prepared(int completed, bool multi)
    {
        Fresh("levels");
        if (multi)
        {
            AssetDatabase.Scenes["Assets/LevelSets/second"] = new List<string> {
                "Assets/LevelSets/second/scenes/s_second.unity" };
            _setNames.Add("second"); _setName = "fixture+second";
        }
        SetPhase("prepare", "prepare fixture");
        _prepareStartedAt = DateTime.UtcNow.Ticks;
        _prepareSteps = new List<ExportSceneStep>();
        foreach (string set in _setNames)
            foreach (string path in CollectScenePaths(LevelSetsRoot + "/" + set))
                _prepareSteps.Add(new ExportSceneStep { setName = set, scenePath = path });
        for (int i = 0; i < _prepareSteps.Count; i++)
        { _prepareSteps[i].index = i + 1; _prepareSteps[i].total = _prepareSteps.Count; }
        _prepareIndex = completed;
        _prepareStubLines = new List<string>();
        for (int i = 0; i < completed; i++)
            _prepareStubLines.Add(_prepareSteps[i].setName + "|"
                + Path.GetFileNameWithoutExtension(_prepareSteps[i].scenePath) + "|web");
        _usesCustomStub = completed > 0;
        _emptyOptionalBundles.Add("fixture/custom_content");
        SetStageProgress(completed, _prepareSteps.Count);
        CommitPrepareResume("prepare");
        RestorePrepareCursor();
        LayoutEditorPseudoReload.ExportBuildInProgress = true;
    }
    static void Tick()
    { EditorApplication.Clock += 0.6; ContinueExportAfterPrepare(); }
    static void ReloadPrepare()
    { ReloadMemory(); RestoreSession(); RecoverInterruptedExport(); }
    static void ResumePreparation()
    {
        Prepared(1, true);
        string id = _exportId;
        _selectedLevels = new List<string>(); // Unity may materialize a null List as [].
        FindStageLocked("prepare").elapsedMs = 320;
        _prepareStubLines.Add("fixture|s_selected|hotpot");
        _usesCustomStub = true;
        PrepareCheckpoint("mid-scene before validation");
        ReloadPrepare();
        Check(_exportId == id && _status == "running" && _prepareReloads == 1
            && LayoutEditorPseudoReload.ExportBuildInProgress, "reload retains identity and suppresses preview hooks");
        Check(_selectedLevels == null && FindStageLocked("prepare").elapsedMs >= 320,
            "empty serialized selection stays full export; phase time retained");
        Tick();
        Check(primes == 1 && _prepareIndex == 1 && _prepareStubLines.Count == 1,
            "reload discards partial features and reopens unfinished scene");
        Check(_preparePerSetScenes.Count == 2 && _preparePerSetScenes[0].Value.Count == 2
            && _preparePerSetScenes[1].Value.Count == 1 && _prepareIncluded == null,
            "multi-set scene mapping reconstructed without filtering full export");
        Check(_emptyOptionalBundles.Contains("fixture/custom_content"), "preflight result survives reload");
        OnSettle = delegate {
            var step = _prepareSteps[_prepareIndex];
            _prepareStubLines.Add(step.setName + "|" + Path.GetFileNameWithoutExtension(step.scenePath) + "|web");
        };
        Tick(); Tick();
        Check(_prepareIndex == 3 && _prepareResume.next == "build-ready"
            && _prepareStubLines.Count == 3 && builds == 0, "all scenes committed once; final save yields before build");
        Tick();
        Check(builds == 1 && _status == "done" && _exportId == id
            && !LayoutEditorPseudoReload.ExportBuildInProgress && LayoutEditorPseudoReload.Previews == 1,
            "one build after recovery; production finish releases guard and restores preview");
        Prepared(0, false);
        _selectedLevels = new List<string> { "s_selected" };
        _prepareSteps.RemoveAt(0); _prepareSteps[0].index = _prepareSteps[0].total = 1;
        CommitPrepareResume("prepare"); ReloadPrepare(); Tick();
        Check(_prepareIncluded != null && _prepareIncluded.SetEquals(new[] { "s_selected" })
            && _preparePerSetScenes[0].Value.Count == 1, "partial selection remains partial after reload");
    }
    static void FinalSaveAndWait()
    {
        Prepared(2, false);
        var id = _exportId;
        AssetDatabase.OnSave = delegate {
            var saved = JsonUtility.FromJson<ExportSession>(SessionState.GetString(SessionKey, ""));
            Check(saved.prepareResume.next == "prepare" && saved.prepareResume.index == 2,
                "last committed cursor remains recoverable inside SaveAssets");
            throw new InvalidOperationException("simulate interrupted SaveAssets");
        };
        try { SavePreparedAssetsAndWait(); }
        catch (InvalidOperationException) { }
        AssetDatabase.OnSave = null;
        ReloadPrepare(); Tick();
        Check(primes == 0 && settlements == 0 && builds == 0 && AssetDatabase.Saves == 2
            && _prepareResume.next == "build-ready", "completed cursor retries save without preparing scenes again");
        ReloadPrepare(); Tick();
        Check(_status == "done" && _exportId == id && builds == 1 && AssetDatabase.Saves == 2,
            "reload after completed SaveAssets goes straight through final wait to one build");
        Prepared(0, false); ScheduleExportContinuation();
        EditorApplication.isUpdating = true; Tick();
        EditorApplication.isUpdating = false; ContinueExportAfterPrepare();
        Check(settlements == 0 && _exportYielding, "import extends idle stability window");
        EditorApplication.Clock += 0.49; ContinueExportAfterPrepare();
        Check(settlements == 0, "less than 0.5 seconds idle cannot continue");
        EditorApplication.isCompiling = true; Tick();
        EditorApplication.isCompiling = false; Tick();
        Check(settlements == 1, "compile pause ends only after continuous idle window");
        Prepared(0, false); ScheduleExportContinuation();
        _prepareWaitStartedAt = DateTime.UtcNow.AddMinutes(-6).Ticks;
        PersistSession(); ReloadPrepare(); Tick();
        Check(_status == "error" && _error.Contains("5 分钟") && builds == 0
            && restores == 1 && EditorApplication.update == null, "wait deadline persists across reload and runs cleanup once");
        Prepared(2, false);
        var original = Path.GetTempFileName();
        try
        {
            _resumePrevActive = original;
            SavePreparedAssetsAndWait(); ReloadPrepare(); Tick();
            Check(EditorSceneManager.Active == original && restores == 1,
                "production finish restores saved original scene and source selection mutation");
        }
        finally { File.Delete(original); }
    }
    static void InvalidPrepareSnapshots()
    {
        Action[] corruptions = {
            delegate { _prepareResume = null; },
            delegate { _prepareResume.format = 0; },
            delegate { _prepareResume.next = "unknown"; },
            delegate { _prepareResume.index = 99; },
            delegate { _prepareResume.steps = null; },
            delegate { _prepareResume.steps[0] = null; },
            delegate { _prepareResume.steps[0].scenePath = "Assets/LevelSets/other/scenes/x.unity"; },
            delegate { _prepareResume.steps[0].index = 2; },
            delegate { _prepareResume.stubLines = null; },
            delegate { _prepareResume.emptyOptionalBundles = null; },
            delegate { _prepareResume.emptyOptionalBundles.Add("other/custom_content"); },
            delegate { _prepareResume.stubLines.Add("fixture|s_selected|web"); },
            delegate { _prepareResume.stubLines.Add("fixture|s_other|web"); },
            delegate { _prepareResume.usesCustomStub = false; },
            delegate { AssetDatabase.Scenes["Assets/LevelSets/fixture"].RemoveAt(1); },
            delegate { _selectedLevels = new List<string> { "missing" }; },
            delegate { _prepareResume.next = "build-ready"; },
            delegate { _setNames.Add("fixture"); _setName = "fixture+fixture"; }
        };
        for (int i = 0; i < corruptions.Length; i++)
        {
            Prepared(1, false); corruptions[i](); PersistSession();
            ReloadPrepare(); Tick();
            Check(_status == "error" && _error.Contains("检查点无效") && builds == 0
                && restores == 1 && !LayoutEditorPseudoReload.ExportBuildInProgress,
                "invalid snapshot rejected with cleanup: " + i);
        }
        foreach (string phase in new[] { "build", "package", "zip" })
        {
            Prepared(1, false); SetPhase(phase, phase); ReloadPrepare(); Tick();
            Check(_status == "error" && builds == 0 && backups == 1, "non-replayable phase fails closed: " + phase);
        }
        Prepared(0, false);
        for (int i = 1; i <= 3; i++)
        {
            ReloadPrepare();
            Check(_status == "running" && _prepareReloads == i, "recovery counter persists: " + i);
        }
        ReloadPrepare();
        Check(_status == "error" && _error.Contains("已达上限")
            && FindStageLocked("prepare").message.Contains("已达上限"), "fourth recovery stops without overwriting limit reason");
        Prepared(0, false); _prepareStartedAt = DateTime.UtcNow.AddMinutes(-31).Ticks;
        PersistSession(); ReloadPrepare();
        Check(_status == "error" && _error.Contains("30 分钟"), "total recovery window limited to 30 minutes");
    }
    static void PreflightRecovery()
    {
        foreach (string next in new[] { "preflight", "scenes" })
        {
            Fresh("all"); SetPhase("preflight", "preflight");
            _prepareStartedAt = DateTime.UtcNow.Ticks;
            CommitPrepareResume(next); ReloadPrepare(); Tick();
            Check(_status == "running" && (next == "preflight" ? coreRuns == 1 : sceneRuns == 1),
                "preflight dispatch resumes correct boundary: " + next);
        }
        Prepared(0, false); ScheduleExportContinuation();
        OnSettle = delegate { _prepareStubLines.Add("fixture|s_other|web"); throw new Exception("validation failed"); };
        Tick();
        Check(_status == "error" && _error == "validation failed" && _prepareIndex == 0 && builds == 0,
            "scene validation failure cannot commit cursor or enter build");
    }
    static int Main()
    {
        Test("fixed eleven stages and deps skips", FixedStages);
        Test("repeat phase, live elapsed and sealed elapsed", Timing);
        Test("deep copies and background GetStatus API guard", CopyAndFastpath);
        Test("SetStageProgress clamps", Progress);
        Test("failed stage, independent restore and terminal error", ErrorAndRestore);
        Test("successful completion skips unexecuted compile", Success);
        Test("SessionState snapshot, reload gaps and real resume accumulation", PersistenceAndResume);
        Test("prepare reload restores committed cursor, multi-set and partial selection", ResumePreparation);
        Test("last-scene save barrier, import stability and cross-domain wait timeout", FinalSaveAndWait);
        Test("invalid snapshots, non-replayable phases and recovery limits", InvalidPrepareSnapshots);
        Test("preflight boundaries and uncommitted scene validation failure", PreflightRecovery);
        Test("accepted and interrupted sessions retain identity and explicit error", delegate {
            Fresh("levels");
            string identity = GetStatus().exportId;
            Check(!string.IsNullOrEmpty(identity), "accepted task has identity");
            ReloadMemory(); RestoreSession();
            Check(GetStatus().exportId == identity && GetStatus().status == "running", "accepted snapshot restored before recovery");
            RecoverInterruptedExport();
            Check(GetStatus().status == "error" && GetStatus().exportId == identity, "reload interruption is not idle");
            Fresh("levels");
            RuntimeReadyGate = delegate {
                Check(SessionState.GetString(PendingKey, "") != "", "pending exists before compilation trigger");
                return "compiling";
            };
            TryGateRuntimeReady();
            identity = GetStatus().exportId;
            ReloadMemory(); RestoreSession(); RestorePendingStages();
            Check(GetStatus().exportId == identity && _deferredCompile, "compile reload retains identity");
        });
        Console.WriteLine((failures == 0 ? "PASS: " : "FAILED: ") + checks + " stage checks in "
            + groups + " groups, " + failures + " failures (production methods/DTOs, net8.0, C# 4).");
        Console.WriteLine("Scope: API/JSON doubles; no Unity domain reload, scene restoration or bundle build executed.");
        return failures == 0 ? 0 : 1;
    }
'''


def main():
    source = SOURCE.read_text(encoding="utf-8")
    models = MODELS.read_text(encoding="utf-8")
    methods = {name: extract(source, r"    (?:private|public) static [^\n]+\b" + name + r"\(")
               for name in METHODS}
    fastpath_contract(source, SERVER.read_text(encoding="utf-8"), methods)
    members = []
    for name in FIELDS:
        matches = list(re.finditer(r"^    private (?:const|static) [^\n;]+\b" + re.escape(name)
                                  + r"\s*(?:=[^;]+)?;", source, re.MULTILINE))
        if len(matches) != 1:
            raise AssertionError("Expected one production field: " + name)
        members.append(matches[0].group())
    members.append(extract(source, r"    private class PendingStagesSnapshot\b"))
    members.append(extract(source, r"    private class ExportSession\b"))
    members.append(extract(source, r"    private class PrepareResume\b"))
    members.append(extract(source, r"    private class ExportSceneStep\b"))
    members.extend(methods.values())
    members.append(extract(source, r"    private static string StartExport\(List<string> setNames, string mode, string depsVersion,\s*List<string> selectedLevels, List<SetExportStageDto> resumedStages\)"))
    dtos = "\n".join(extract(models, r"public class " + name + r"\b")
                     for name in ("SetExportStatusDto", "SetExportStageDto"))
    with tempfile.TemporaryDirectory(prefix="export-stages-") as temp:
        directory = Path(temp)
        project = directory / "Stages.csproj"
        project.write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>'
            '<LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo>'
            '<EnableNETAnalyzers>false</EnableNETAnalyzers>'
            '<NoWarn>0414</NoWarn>'
            '</PropertyGroup></Project>', encoding="utf-8")
        (directory / "Program.cs").write_text(HARNESS + "\n".join(members) + "\n}\n" + dtos,
                                               encoding="utf-8")
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
        result = subprocess.run(["dotnet", "run", "--project", str(project)], env=env, timeout=90)
        raise SystemExit(result.returncode)


if __name__ == "__main__":
    main()
