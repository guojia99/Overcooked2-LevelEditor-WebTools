using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Persistent data only. Runtime owns enhancement/scheduling and deserializes its own DTO mirror.
public static class LayoutEditorHordeSuperBake
{
    public const string TagPrefix = "HordeSuper|";
    public const string HelperPath = "Design/Horde Super/Config";
    public const string SuperDoorId = "Service_Window_Super";

    public static string ValidateConfig(LevelModeConfigDto mode)
    {
        if (mode == null) return "缺少模式配置。";
        var queueError = LayoutEditorLevelModeStore.ValidateDoorQueues(mode);
        if (queueError != null) return queueError;
        var settings = mode.hordeSuper;
        if (settings != null)
        {
            if (mode.gameMode != "Horde") return "超级门设置仅适用于 Horde。";
            if (settings.targetHealth < 1 || settings.targetHealth > 1000000
                || settings.repairCost < 0 || settings.repairCost > 1000000
                || settings.recipeCount < 1 || settings.recipeCount > LayoutEditorLevelModeStore.MaxRecipesPerMenu
                || !Finite(settings.scale, 0.01f, 100f)
                || !Finite(settings.targetDamage, 0f, 1000000f)
                || !Finite(settings.kitchenDamage, 0f, 1000000f))
                return "超级门生命/费用须在有效范围，菜数须在 1 到 256，倍率须在 0.01 到 100，伤害须在 0 到 1000000 且为有限数。";
        }
        if (mode.gameMode != "Horde" || mode.hordeConfigs == null) return null;
        for (int p = 0; p < mode.hordeConfigs.Length; p++)
        {
            var player = mode.hordeConfigs[p];
            if (player == null) continue; // Native DTO validation reports missing players/waves.
            if (player.waves != null)
                foreach (var wave in player.waves)
                    if (wave != null && (wave.superEnemyCount < -1 || wave.superEnemyCount > LayoutEditorLevelModeStore.MaxEnemiesPerWave))
                        return "superEnemyCount 须为 -1、0 或 1 到 256。";
            var rules = player.superDoorRules;
            if (rules == null || rules.Length == 0 || !HasPeriodicWaves(player)) continue;
            if (rules.Length > LayoutEditorLevelModeStore.MaxEnemiesPerWave) return "每份人数配置最多绑定 256 个超级门。";
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in rules)
            {
                if (rule == null || !ValidDoorPath(rule.doorPath) || !paths.Add(rule.doorPath))
                    return (p + 1) + "P 超级门路径必须是唯一、无空段的完整场景层级路径。";
                if (rule.firstWave < 1 || rule.firstWave > LayoutEditorLevelModeStore.MaxWavesPerPlayer
                    || rule.everyNWaves < 1 || rule.everyNWaves > LayoutEditorLevelModeStore.MaxWavesPerPlayer
                    || rule.count < 1 || rule.count > LayoutEditorLevelModeStore.MaxEnemiesPerWave
                    || rule.intervalSeconds < 0 || rule.intervalSeconds > 86400)
                    return (p + 1) + "P 超级门首波/周期须在 1 到 128，每门数量须在 1 到 256，间隔须在 0 到 86400 秒。";
            }
            if (player.waves == null) continue;
            for (int w = 0; w < player.waves.Length; w++)
            {
                var wave = player.waves[w];
                if (wave == null || settings == null || LayoutEditorLevelModeStore.HasDoorQueues(wave)) continue;
                var needed = 0;
                foreach (var rule in rules) needed += ReplacementCount(rule, wave, w + 1);
                if (wave.enemyGuids != null && needed > wave.enemyGuids.Length)
                    return (p + 1) + "P 第 " + (w + 1) + " 波超级敌人需要替换 " + needed
                        + " 个事件，原有事件只有 " + wave.enemyGuids.Length + " 个；不能增加或截断事件。";
            }
        }
        return null;
    }

    // Shared schedule contract: sort doors ordinally, consume the first K list entries
    // consecutively, keep the original enemy/time arrays and total event count intact.
    public static int ReplacementCount(HordeSuperDoorRuleDto rule, HordeWaveDto wave, int waveNumber)
    {
        if (LayoutEditorLevelModeStore.HasDoorQueues(wave) || wave.superEnemyCount < 0) return 0;
        if (wave.superEnemyCount > 0) return wave.superEnemyCount;
        return waveNumber >= rule.firstWave && (waveNumber - rule.firstWave) % rule.everyNWaves == 0 ? rule.count : 0;
    }

    private static bool Finite(float value, float min, float max)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value) && value >= min && value <= max;
    }

    public static bool ValidDoorPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 2048 || path.IndexOf('\\') >= 0) return false;
        foreach (var part in path.Split('/'))
        {
            if (part.Length == 0 || part == "." || part == ".." || part.Trim() != part) return false;
            foreach (var c in part) if (char.IsControl(c)) return false;
        }
        return true;
    }

    public static string ScenePath(string infoPath, LevelInfoSO info)
    {
        var parts = (infoPath ?? "").Split('/');
        if (parts.Length != 6 || parts[0] != "Assets" || parts[1] != "LevelSets" || parts[3] != "data"
            || info == null || string.IsNullOrEmpty(info.sceneName) || info.sceneName.IndexOfAny(new[] { '/', '\\', ':', '.' }) >= 0)
            throw new InvalidDataException("超级门烘焙需要有效的目标关卡和 sceneName。");
        return "Assets/LevelSets/" + parts[2] + "/scenes/" + info.sceneName + ".unity";
    }

    // Never opens a scene or resolves through the active scene/global manager.
    public static string ValidateForSave(string infoPath, LevelInfoSO info, LevelModeConfigDto mode)
    {
        var error = ValidateConfig(mode);
        if (error != null) return error;
        var scene = SceneManager.GetSceneByPath(ScenePath(infoPath, info));
        if (!scene.IsValid() || !scene.isLoaded)
        {
            if (mode.gameMode == "Horde" && mode.hordeConfigs != null)
            {
                // Also compare deleted bindings. Closed-scene export may retain existing
                // queues, but adding/removing/repointing a door requires live validation.
                var previous = LayoutEditorLevelModeStore.Load(infoPath, info);
                var hasBindings = false;
                foreach (var player in mode.hordeConfigs) if (HasBindings(player)) hasBindings = true;
                if (previous != null && previous.hordeConfigs != null)
                    foreach (var player in previous.hordeConfigs) if (HasBindings(player)) hasBindings = true;
                if (hasBindings && !SameBindings(previous, mode)) return "请先打开目标场景后修改门绑定，以校验层级路径。";
            }
            return null;
        }
        return ValidateScene(scene, info, mode);
    }

    private static bool SameBindings(LevelModeConfigDto a, LevelModeConfigDto b)
    {
        if (a == null || a.hordeConfigs == null || a.hordeConfigs.Length != b.hordeConfigs.Length) return false;
        for (int p = 0; p < a.hordeConfigs.Length; p++)
        {
            var left = a.hordeConfigs[p] == null || !HasPeriodicWaves(a.hordeConfigs[p]) ? null : a.hordeConfigs[p].superDoorRules;
            var right = b.hordeConfigs[p] == null || !HasPeriodicWaves(b.hordeConfigs[p]) ? null : b.hordeConfigs[p].superDoorRules;
            var count = left == null ? 0 : left.Length;
            if (count != (right == null ? 0 : right.Length)) return false;
            for (int r = 0; r < count; r++)
                if (JsonUtility.ToJson(left[r]) != JsonUtility.ToJson(right[r])) return false;
            var leftWaves = a.hordeConfigs[p] == null ? null : a.hordeConfigs[p].waves;
            var rightWaves = b.hordeConfigs[p] == null ? null : b.hordeConfigs[p].waves;
            var waveCount = Math.Max(leftWaves == null ? 0 : leftWaves.Length, rightWaves == null ? 0 : rightWaves.Length);
            for (int w = 0; w < waveCount; w++)
            {
                var leftWave = leftWaves != null && w < leftWaves.Length ? leftWaves[w] : null;
                var rightWave = rightWaves != null && w < rightWaves.Length ? rightWaves[w] : null;
                var leftQueues = QueueBindings(leftWave);
                var rightQueues = QueueBindings(rightWave);
                if (leftQueues.Count != rightQueues.Count) return false;
                foreach (var binding in rightQueues)
                {
                    bool wasSuper;
                    if (!leftQueues.TryGetValue(binding.Key, out wasSuper) || wasSuper != binding.Value) return false;
                }
            }
        }
        return true;
    }

    private static Dictionary<string, bool> QueueBindings(HordeWaveDto wave)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (LayoutEditorLevelModeStore.HasDoorQueues(wave))
            foreach (var row in wave.doorQueues) result.Add(row.doorPath, row.superCount > 0);
        return result;
    }

    private static bool HasPeriodicWaves(HordePlayerConfigDto player)
    {
        if (player.waves != null)
            foreach (var wave in player.waves)
                if (wave != null && !LayoutEditorLevelModeStore.HasDoorQueues(wave)) return true;
        return false;
    }

    private static bool HasBindings(HordePlayerConfigDto player)
    {
        if (player == null) return false;
        if (HasPeriodicWaves(player) && player.superDoorRules != null && player.superDoorRules.Length > 0) return true;
        if (player.waves != null)
            foreach (var wave in player.waves)
                if (LayoutEditorLevelModeStore.HasDoorQueues(wave)) return true;
        return false;
    }

    public static string ValidateScene(Scene scene, LevelInfoSO info, LevelModeConfigDto mode)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return "超级门烘焙只允许已打开的目标场景。";
        var expectedPath = ScenePath(AssetDatabase.GetAssetPath(info), info);
        if (!string.Equals(scene.path.Replace('\\', '/'), expectedPath, StringComparison.OrdinalIgnoreCase))
            return "超级门烘焙目标场景不一致：当前 " + scene.path + "；配置目标 " + expectedPath + "。";
        var error = ValidateConfig(mode);
        if (error != null) return error;
        if (mode.gameMode != "Horde" || mode.hordeSuper == null) return null;
        var managers = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var manager in root.GetComponentsInChildren<PseudoPrefabManagerStub>(true))
            {
                if (manager.levelInfo != info) return "目标场景 Manager 与超级门配置不一致。";
                managers++;
            }
        if (managers != 1) return "超级门烘焙要求目标场景恰好一个 Manager。";
        if (mode.gameMode == "Horde" && mode.hordeConfigs != null)
            foreach (var player in mode.hordeConfigs)
            {
                if (player == null) continue;
                if (HasPeriodicWaves(player) && player.superDoorRules != null)
                    foreach (var rule in player.superDoorRules)
                    {
                        Transform door;
                        error = Resolve(scene, rule.doorPath, out door);
                        if (error != null) return error;
                        if (door == null || !IsSuperDoor(door.gameObject)) return "绑定路径不是超级门：" + rule.doorPath;
                    }
                if (player.waves != null)
                    foreach (var wave in player.waves)
                        if (LayoutEditorLevelModeStore.HasDoorQueues(wave))
                            foreach (var row in wave.doorQueues)
                            {
                                Transform door;
                                error = Resolve(scene, row.doorPath, out door);
                                if (error != null) return error;
                                if (door == null || door.GetComponent<PseudoPrefabServingStationHordeStub>() == null)
                                    return "逐门队列绑定路径不是真实 Horde 门：" + row.doorPath;
                                if (row.superCount > 0 && !IsSuperDoor(door.gameObject))
                                    return "逐门队列 superCount 大于 0 时必须绑定超级门：" + row.doorPath;
                            }
            }
        Transform helper;
        error = Resolve(scene, HelperPath, out helper);
        if (error != null) return error;
        if (helper != null)
        {
            var tags = helper.GetComponents<SpecificPseudoPrefabTag>();
            var occupied = tags.Length > 1 || (tags.Length == 1 && !string.IsNullOrEmpty(tags[0].prefabTag)
                && !tags[0].prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal));
            if (occupied)
                return "超级门 helper 路径已被其他 tag 占用：" + HelperPath;
        }
        return null;
    }

    public static bool IsSuperDoor(GameObject go)
    {
        if (go == null) return false;
        foreach (var tag in go.GetComponents<SpecificPseudoPrefabTag>())
            if (!string.IsNullOrEmpty(tag.prefabTag) && tag.prefabTag.StartsWith("HordeSuperDoor|", StringComparison.Ordinal))
                return true;
        if (IsMarker(go.name)) return true;
        var stub = go.GetComponent<PseudoPrefabStub>();
        var so = stub != null ? stub.pseudoPrefabSO : null;
        if (so != null && (IsMarker(so.name) || IsMarker(so.prefabName)
            || IsMarker(Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(so)))
            || IsMarker(Path.GetFileNameWithoutExtension(so.assetPath)))) return true;
        var prefab = PrefabUtility.GetPrefabParent(go) as GameObject;
        return prefab != null && IsMarker(prefab.name);
    }

    private static bool IsMarker(string value)
    {
        return value == SuperDoorId || (!string.IsNullOrEmpty(value)
            && (value.StartsWith(SuperDoorId + " (", StringComparison.Ordinal)
                || value.StartsWith(SuperDoorId + "(", StringComparison.Ordinal)
                || value.StartsWith(SuperDoorId + "_", StringComparison.Ordinal)));
    }

    private static string Resolve(Scene scene, string path, out Transform found)
    {
        found = null;
        foreach (var part in path.Split('/'))
        {
            Transform next = null;
            if (found == null)
            {
                foreach (var root in scene.GetRootGameObjects())
                    if (root.name == part)
                    {
                        if (next != null) return "场景路径存在重名歧义：" + path;
                        next = root.transform;
                    }
            }
            else
                for (int i = 0; i < found.childCount; i++)
                {
                    var child = found.GetChild(i);
                    if (child.name != part) continue;
                    if (next != null) return "场景路径存在重名歧义：" + path;
                    next = child;
                }
            if (next == null) { found = null; return null; }
            found = next;
        }
        return null;
    }

    public static void SortRules(LevelModeConfigDto mode)
    {
        if (mode.hordeConfigs == null) return;
        foreach (var player in mode.hordeConfigs)
        {
            if (player == null) continue;
            if (player.superDoorRules != null && HasPeriodicWaves(player))
                Array.Sort(player.superDoorRules, delegate(HordeSuperDoorRuleDto a, HordeSuperDoorRuleDto b)
                    { return string.Compare(a.doorPath, b.doorPath, StringComparison.Ordinal); });
            if (player.waves != null)
                foreach (var wave in player.waves)
                    if (LayoutEditorLevelModeStore.HasDoorQueues(wave))
                        Array.Sort(wave.doorQueues, delegate(HordeDoorQueueDto a, HordeDoorQueueDto b)
                            { return string.Compare(a.doorPath, b.doorPath, StringComparison.Ordinal); });
        }
    }

    public static string BuildTag(LevelModeConfigDto mode)
    {
        // Bake the supplied mirror. Rebuilding derived arrays here could get
        // ahead of the native SO graph when exporting an older saved level.
        var copy = LayoutEditorLevelModeStore.ParseAuthoringJson(LayoutEditorLevelModeStore.ToJson(mode));
        copy.hordeSmartConfig = null; // Authoring options do not belong in the runtime carrier.
        copy.enemies = null;
        SortRules(copy);
        var json = LayoutEditorLevelModeStore.ToJson(copy);
        // .NET 3.5 Uri has a per-call length limit. Chunk at a Unicode boundary;
        // concatenation is byte-equivalent to escaping the complete JSON once.
        var tag = new StringBuilder(TagPrefix);
        for (int start = 0; start < json.Length; )
        {
            var length = Math.Min(16000, json.Length - start);
            if (start + length < json.Length && char.IsHighSurrogate(json[start + length - 1])) length--;
            tag.Append(Uri.EscapeDataString(json.Substring(start, length)));
            start += length;
        }
        return tag.ToString();
    }

    // Returns an error, never a warning to ignore. Caller saves scene after Prepare.
    public static string BakeScene(Scene scene, LevelInfoSO info, LevelModeConfigDto mode)
    {
        var error = ValidateScene(scene, info, mode);
        if (error != null) return error;
        if (mode.gameMode != "Horde" || mode.hordeSuper == null)
        {
            ClearBakedTags(scene);
            return null;
        }
        Transform helper;
        Resolve(scene, HelperPath, out helper);
        var value = BuildTag(mode);
        if (helper == null)
        {
            var path = "";
            Transform parent = null;
            foreach (var part in HelperPath.Split('/'))
            {
                path = path.Length == 0 ? part : path + "/" + part;
                Transform current;
                Resolve(scene, path, out current);
                if (current == null)
                {
                    var go = new GameObject(part);
                    SceneManager.MoveGameObjectToScene(go, scene);
                    Undo.RegisterCreatedObjectUndo(go, "Bake Horde super config");
                    if (parent != null) go.transform.SetParent(parent, false);
                    current = go.transform;
                }
                parent = current;
            }
            helper = parent;
        }
        var carrier = helper.GetComponent<SpecificPseudoPrefabTag>();
        if (carrier != null && carrier.prefabTag == value) return null;
        if (carrier == null) carrier = Undo.AddComponent<SpecificPseudoPrefabTag>(helper.gameObject);
        else Undo.RecordObject(carrier, "Bake Horde super config");
        carrier.prefabTag = value;
        EditorUtility.SetDirty(carrier);
        EditorSceneManager.MarkSceneDirty(scene);
        return null;
    }

    // Save may target a closed scene (e.g. new level initialization). Never open it here.
    public static string BakeLoadedScene(string infoPath, LevelInfoSO info, LevelModeConfigDto mode)
    {
        var scene = SceneManager.GetSceneByPath(ScenePath(infoPath, info));
        return scene.IsValid() && scene.isLoaded ? BakeScene(scene, info, mode) : null;
    }

    private static void ClearBakedTags(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var tag in root.GetComponentsInChildren<SpecificPseudoPrefabTag>(true))
                if (!string.IsNullOrEmpty(tag.prefabTag) && tag.prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal))
                {
                    Undo.DestroyObjectImmediate(tag);
                    EditorSceneManager.MarkSceneDirty(scene);
                }
    }

    // Export/writeback hook: invoke for the explicitly opened scene before tag feature scan/save.
    public static string BakeSavedScene(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return "超级门重烘需要已打开的目标场景。";
        LevelInfoSO info = null;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var manager in root.GetComponentsInChildren<PseudoPrefabManagerStub>(true))
            {
                if (info != null || manager.levelInfo == null) return "目标场景 Manager 绑定缺失或不唯一。";
                info = manager.levelInfo;
            }
        if (info == null) return "目标场景缺少 Manager。";
        // Export runs for every mode. Non-Horde scenes have no super config to
        // bake; only remove this feature's stale carriers in the passed scene.
        // Keep explicit BakeScene/ValidateScene target checks and Horde binding
        // validation intact instead of opening a different scene or rebinding it.
        if (info.levelType != LevelInfoSO.LevelType.Horde)
        {
            ClearBakedTags(scene);
            return null;
        }
        try { return BakeScene(scene, info, LayoutEditorLevelModeStore.Load(AssetDatabase.GetAssetPath(info), info)); }
        catch (System.Threading.ThreadAbortException) { throw; }
        catch (Exception ex) { return "超级门重烘失败：" + ex.Message; }
    }
}
