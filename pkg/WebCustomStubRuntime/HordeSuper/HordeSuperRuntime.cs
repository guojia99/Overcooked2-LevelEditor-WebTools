using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using LevelEditorStub;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CustomStub
{
    internal static class HordeSuperRuntime
    {
        internal const string TagPrefix = "HordeSuper|";
        internal const string DoorTagPrefix = "HordeSuperDoor|";
        private const string PatchId = "oc2.customstub.hordesuper";
        private static HordeSuperMode s_mode;
        private static HordeSuperPlayer s_player;
        private static Scene s_scene;
        private static Harmony s_harmony;
        private static bool s_prepared;
        private static bool s_failed;
        private static string s_payload;
        private static bool s_liveChangeWarned;
        private static MethodInfo s_deltaTime;
        private static GameObject s_templates;
        private static GameObject s_queueNormal;
        private static readonly List<GameObject> s_originals = new List<GameObject>();
        private static readonly Dictionary<GameObject, GameObject> s_variants = new Dictionary<GameObject, GameObject>();
        private static readonly Dictionary<GameObject, UnityEngine.Object> s_configs = new Dictionary<GameObject, UnityEngine.Object>();
        private static readonly Dictionary<GameObject, string> s_doors = new Dictionary<GameObject, string>();
        private static readonly Dictionary<GameObject, string> s_allDoors = new Dictionary<GameObject, string>();
        private static readonly List<Geometry> s_geometry = new List<Geometry>();
        private static readonly List<MethodInfo> s_patched = new List<MethodInfo>();
        private static readonly List<Registration> s_registrations = new List<Registration>();
        private static readonly List<TargetConfig> s_targetConfigs = new List<TargetConfig>();
        private static readonly HashSet<string> s_activationDiagnosticKeys = new HashSet<string>(StringComparer.Ordinal);

        private sealed class Registration
        {
            internal GameObject target;
            internal int count;
        }

        private sealed class TargetConfig
        {
            internal Component sync;
            internal object original;
        }

        private sealed class Geometry
        {
            internal Transform wrapper;
            internal Transform child;
            internal Vector3 wrapperScale;
            internal Vector3 childScale;
            internal Component target;
            internal float targetRadius;
            internal float spawnRadius;
        }

        internal static void Activate(Scene scene)
        {
            // Only called behind EntryPoint's hordesuper feature gate. Null settings
            // do not even install hooks on historical levels.
            var previous = s_mode;
            try
            {
                const string helperPath = "Design/Horde Super/Config";
                LogActivationDiagnosticOnce("activation-attempt", "[HordeSuper] Activation reached");
                var helper = Resolve(scene, helperPath);
                if (helper == null)
                {
                    LogActivationDiagnosticOnce("helper-missing", "[HordeSuper] Config helper missing: expected path=" + helperPath);
                    return;
                }
                var carrierPath = Path(helper);
                var tags = helper.GetComponents<SpecificPseudoPrefabTag>();
                if (tags == null || tags.Length == 0)
                {
                    LogActivationDiagnosticOnce("tag-component-missing", "[HordeSuper] Config helper has no SpecificPseudoPrefabTag: carrier=" + carrierPath);
                    return;
                }
                string payload = null;
                foreach (var tag in tags)
                    if (tag != null && tag.prefabTag != null && tag.prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal))
                    {
                        if (payload != null) throw new InvalidOperationException("Duplicate HordeSuper config carrier");
                        payload = tag.prefabTag.Substring(TagPrefix.Length);
                    }
                if (payload == null)
                {
                    LogActivationDiagnosticOnce("tag-prefix-missing", "[HordeSuper] Config helper has no HordeSuper| carrier tag: carrier=" + carrierPath
                        + ", SpecificPseudoPrefabTag count=" + tags.Length);
                    return;
                }
                if (payload.Length == 0)
                {
                    LogActivationDiagnosticOnce("payload-empty", "[HordeSuper] Config carrier payload is empty: carrier=" + carrierPath);
                    return;
                }
                if (s_mode != null)
                {
                    if (s_scene == scene && s_payload == payload) return;
                    // Healing may run repeatedly while synchronisers still own our
                    // configs and prefab IDs. Apply edits only on the next scene load.
                    if (s_scene == scene && (s_prepared || GameApi.IsEntityScanActive() || GameApi.IsSynchronisationActive()))
                    {
                        if (!s_liveChangeWarned)
                            StubLog.LogWarn("[HordeSuper] Config changed during an active level; reload required");
                        s_liveChangeWarned = true;
                        return;
                    }
                    OnSceneChanged();
                }
                var json = DecodePayload(payload);
                var mode = HordeSuperJson.Parse(json);
                if (mode == null || mode.hordeSuper == null)
                {
                    LogActivationDiagnosticOnce("settings-missing", "[HordeSuper] Config parsed without runtime settings: carrier=" + carrierPath
                        + ", payload chars=" + payload.Length + ", json chars=" + json.Length
                        + ", hordeSuper key index=" + json.IndexOf("\"hordeSuper\"", StringComparison.Ordinal)
                        + ", mode missing=" + (mode == null) + ", hordeSuper missing=" + (mode == null || mode.hordeSuper == null));
                    return;
                }
                StubLog.Log("[HordeSuper] Config carrier found: path=" + carrierPath + ", scale=" + mode.hordeSuper.scale);
                Validate(mode);
                if (GameApi.IsEntityScanActive() || GameApi.IsSynchronisationActive())
                    throw new InvalidOperationException("Config activated after entity scan started; reload required");
                s_mode = mode;
                s_scene = scene;
                s_payload = payload;
                s_harmony = new Harmony(PatchId);
                InstallScoreCodec();
                Patch(GameApi.ScanEntitiesMethod, "BeforeScan", null);
                Patch(HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ServerHordeTarget"), "StartSynchronising", 1), null, "TargetStarted");
                Patch(HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ClientHordeTarget"), "StartSynchronising", 1), null, "TargetStarted");
                Patch(HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ServerHordeFlowController"), "StartSynchronising", 1), "BeforeFlow", null);
                Patch(HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ClientHordeFlowController"), "StartSynchronising", 1), "BeforeFlow", null);
                Patch(HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ServerHordeFlowController"), "RunWaves", 2), "ReplaceRunWaves", null);
                if (mode.hordeSuper.repairCost == 0)
                {
                    var server = HordeSuperApi.Type("GameModes.Horde.ServerHordeTarget");
                    Patch(HordeSuperApi.Method(server, "CanInteract", 0), "FreeCanInteract", null);
                    Patch(HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ClientHordeTarget"), "CanInteract", 0), "FreeCanInteract", null);
                    Patch(HordeSuperApi.Method(server, "OnBeginInteract", 2), "FreeBeginInteract", null);
                    Patch(HordeSuperApi.Method(server, "OnEndInteract", 1), "FreeEndInteract", null);
                    Patch(HordeSuperApi.Method(server, "UpdateSynchronising", 0), "FreeUpdate", null);
                }
                StubLog.Log("[HordeSuper] Config activated; native menu, timing and network messages retained");
            }
            catch (Exception ex)
            {
                // A malformed helper found by a later heal must not tear down
                // live prefab/config references. Initial/partial installs roll back.
                if (previous == null || !ReferenceEquals(previous, s_mode)) OnSceneChanged();
                StubLog.LogWarn("[HordeSuper] Activation failed: " + ex);
            }
        }

        private static void LogActivationDiagnosticOnce(string reason, string message)
        {
            if (s_activationDiagnosticKeys.Add(reason))
                StubLog.LogWarn(message);
        }

        // Decode percent bytes incrementally instead of passing a multi-megabyte
        // string through legacy Uri APIs. UTF-8 state spans buffer boundaries;
        // escaped percent signs are decoded once and '+' is never form-decoded.
        private static string DecodePayload(string payload)
        {
            var result = new StringBuilder(payload.Length);
            var bytes = new byte[4096];
            var chars = new char[8192];
            var decoder = new UTF8Encoding(false, true).GetDecoder();
            var i = 0;
            while (i < payload.Length)
            {
                if (payload[i] != '%') { result.Append(payload[i++]); continue; }
                var count = 0;
                while (i < payload.Length && payload[i] == '%')
                {
                    if (i + 2 >= payload.Length) throw new FormatException("Incomplete percent escape");
                    var high = Hex(payload[i + 1]);
                    var low = Hex(payload[i + 2]);
                    if (high < 0 || low < 0) throw new FormatException("Invalid percent escape");
                    bytes[count++] = (byte)(high * 16 + low);
                    i += 3;
                    if (count == bytes.Length)
                    {
                        result.Append(chars, 0, decoder.GetChars(bytes, 0, count, chars, 0, false));
                        count = 0;
                    }
                }
                result.Append(chars, 0, decoder.GetChars(bytes, 0, count, chars, 0, true));
                decoder.Reset();
            }
            return result.ToString();
        }

        private static int Hex(char value)
        {
            if (value >= '0' && value <= '9') return value - '0';
            if (value >= 'a' && value <= 'f') return value - 'a' + 10;
            if (value >= 'A' && value <= 'F') return value - 'A' + 10;
            return -1;
        }

        private static void Validate(HordeSuperMode mode)
        {
            var settings = mode.hordeSuper;
            if (mode.gameMode != "Horde" || mode.hordeConfigs == null || mode.hordeConfigs.Length != 4
                || settings.targetHealth < 1 || settings.targetHealth > 1000000
                || settings.repairCost < 0 || settings.repairCost > 1000000
                || settings.recipeCount < 1 || settings.recipeCount > 256
                || !Finite(settings.scale, 0.01f, 100f)
                || !Finite(settings.targetDamage, 0f, 1000000f) || !Finite(settings.kitchenDamage, 0f, 1000000f))
                throw new InvalidOperationException("Invalid HordeSuper settings");
            foreach (var player in mode.hordeConfigs)
            {
                if (player == null || player.waves == null || player.waves.Length < 1 || player.waves.Length > 128)
                    throw new InvalidOperationException("Invalid player waves");
                var usesPeriodicRules = false;
                foreach (var wave in player.waves)
                    if (wave == null || !HordeSuperSchedule.HasQueues(wave)) { usesPeriodicRules = true; break; }
                var paths = new HashSet<string>(StringComparer.Ordinal);
                if (usesPeriodicRules && player.superDoorRules != null)
                    foreach (var rule in player.superDoorRules)
                    {
                        if (rule == null || string.IsNullOrEmpty(rule.doorPath) || !paths.Add(rule.doorPath)
                            || rule.firstWave < 1 || rule.everyNWaves < 1 || rule.count < 1 || rule.count > 256
                            || rule.intervalSeconds < 0 || rule.intervalSeconds > 86400)
                            throw new InvalidOperationException("Invalid super door rule");
                    }
                for (int w = 0; w < player.waves.Length; w++)
                {
                    var wave = player.waves[w];
                    if (wave == null || wave.enemyGuids == null || wave.spawnTimes == null
                        || wave.enemyGuids.Length != wave.spawnTimes.Length || wave.enemyGuids.Length < 1
                        || wave.enemyGuids.Length > 256 || wave.superEnemyCount < -1 || wave.superEnemyCount > 256)
                        throw new InvalidOperationException("Invalid wave events");
                    if (wave.spawnAfterIntro && !HordeSuperSchedule.HasQueues(wave))
                        throw new InvalidOperationException("Post-intro scheduling requires explicit door queues");
                    var needed = 0;
                    if (HordeSuperSchedule.HasQueues(wave))
                    {
                        var queuePaths = new List<string>();
                        foreach (var queue in wave.doorQueues)
                        {
                            if (queue == null) throw new InvalidOperationException("Null door queue");
                            queuePaths.Add(queue.doorPath);
                        }
                        HordeSuperSchedule.Build(player, w, queuePaths.ToArray());
                        continue; // Complete event plan; periodic rules do not stack.
                    }
                    if (player.superDoorRules != null)
                        foreach (var rule in player.superDoorRules) needed += HordeSuperSchedule.Count(rule, wave, w + 1);
                    if (needed > wave.enemyGuids.Length) throw new InvalidOperationException("Replacement count exceeds events");
                }
            }
        }

        private static bool Finite(float value, float min, float max)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= min && value <= max;
        }

        private static void Patch(MethodInfo method, string prefix, string postfix)
        {
            if (method == null) throw new MissingMethodException("HordeSuper patch target");
            s_harmony.Patch(method, prefix == null ? null : new HarmonyMethod(typeof(HordeSuperRuntime), prefix),
                postfix == null ? null : new HarmonyMethod(typeof(HordeSuperRuntime), postfix));
            s_patched.Add(method);
        }

        private static void InstallScoreCodec()
        {
            HordeSuperScoreCodec.Initialise(HordeSuperApi.Type("GameModes.Horde.TeamScoreStats"));
            s_harmony.Patch(HordeSuperScoreCodec.SerialiseTarget, new HarmonyMethod(HordeSuperScoreCodec.SerialisePrefix));
            s_patched.Add(HordeSuperScoreCodec.SerialiseTarget);
            s_harmony.Patch(HordeSuperScoreCodec.DeserialiseTarget, new HarmonyMethod(HordeSuperScoreCodec.DeserialisePrefix));
            s_patched.Add(HordeSuperScoreCodec.DeserialiseTarget);
            HordeSuperScoreCodec.SetActive(true);
        }

        private static Transform Resolve(Scene scene, string path)
        {
            Transform found = null;
            foreach (var part in path.Split('/'))
            {
                if (part.Length == 0 || part == "." || part == "..") throw new InvalidOperationException("Invalid scene path: " + path);
                Transform next = null;
                if (found == null)
                {
                    foreach (var root in scene.GetRootGameObjects())
                        if (root.name == part)
                        {
                            if (next != null) throw new InvalidOperationException("Ambiguous scene path: " + path);
                            next = root.transform;
                        }
                }
                else
                    for (int i = 0; i < found.childCount; i++)
                    {
                        var child = found.GetChild(i);
                        if (child.name != part) continue;
                        if (next != null) throw new InvalidOperationException("Ambiguous scene path: " + path);
                        next = child;
                    }
                if (next == null) return null;
                found = next;
            }
            return found;
        }

        private static string Path(Transform transform)
        {
            var value = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                value = transform.name + "/" + value;
            }
            return value;
        }

        private static bool IsSuper(Transform wrapper)
        {
            var name = wrapper.name;
            if (name == "Service_Window_Super" || name.StartsWith("Service_Window_Super (", StringComparison.Ordinal)
                || name.StartsWith("Service_Window_Super(", StringComparison.Ordinal)
                || name.StartsWith("Service_Window_Super_", StringComparison.Ordinal)) return true;
            foreach (var tag in wrapper.GetComponents<SpecificPseudoPrefabTag>())
                if (tag != null && tag.prefabTag != null && tag.prefabTag.StartsWith(DoorTagPrefix, StringComparison.Ordinal)) return true;
            return false;
        }

        private static void BeforeScan()
        {
            if (s_mode == null || s_prepared || s_failed) return;
            try { Prepare(); }
            catch (Exception ex)
            {
                s_failed = true;
                ReleasePrepared();
                StubLog.LogWarn("[HordeSuper] Pre-scan preparation failed; enhancement disabled: " + ex);
            }
        }

        private static void Prepare()
        {
            if (GameApi.IsEntityScanActive()) throw new InvalidOperationException("Cannot prepare during entity scan");
            var config = HordeSuperApi.Static("GameUtils", "GetLevelConfig") as UnityEngine.Object;
            if (config == null || !HordeSuperApi.Type("GameModes.Horde.HordeLevelConfig").IsInstanceOfType(config))
                throw new InvalidOperationException("Native Horde config is not ready before scan");
            var session = HordeSuperApi.Static("GameUtils", "GetGameSession");
            var variant = HordeSuperApi.Get(HordeSuperApi.Property(session, "LevelSettings"), "SceneDirectoryVarientEntry");
            var playerCount = Convert.ToInt32(HordeSuperApi.Get(variant, "PlayerCount"));
            if (playerCount < 1 || playerCount > 4) throw new InvalidOperationException("Missing explicit 1P-4P native variant");
            s_player = s_mode.hordeConfigs[playerCount - 1];
            var waves = NativeWaves(HordeSuperApi.Get(config, "m_waves"));
            if (waves.Count != s_player.waves.Length) throw new InvalidOperationException("Native/baked wave count mismatch");
            var allTargets = new List<Component>();
            foreach (var root in s_scene.GetRootGameObjects())
                allTargets.AddRange(root.GetComponentsInChildren(HordeSuperApi.Type("GameModes.Horde.HordeTarget"), true));
            allTargets.Sort(delegate(Component a, Component b) { return string.Compare(Path(a.transform), Path(b.transform), StringComparison.Ordinal); });
            foreach (var target in allTargets)
            {
                var owner = target.transform;
                while (owner != null && owner.gameObject.GetComponent(typeof(PseudoPrefabServingStationHordeStub)) == null) owner = owner.parent;
                if (owner == null) owner = target.transform;
                Transform wrapper = target.transform;
                while (wrapper != null && !IsSuper(wrapper)) wrapper = wrapper.parent;
                var targetPath = Path(wrapper == null ? owner : wrapper);
                if (s_allDoors.ContainsValue(targetPath)) throw new InvalidOperationException("Ambiguous target path: " + targetPath);
                s_allDoors.Add(target.gameObject, targetPath);
                if (wrapper == null) continue;
                if (target.transform == wrapper) throw new InvalidOperationException("Super door must have a real native child");
                var child = target.transform;
                while (child.parent != wrapper) child = child.parent;
                foreach (var existing in s_geometry)
                    if (existing.wrapper == wrapper) throw new InvalidOperationException("Multiple native targets under super door: " + Path(wrapper));
                s_geometry.Add(new Geometry { wrapper = wrapper, child = child, target = target,
                    wrapperScale = wrapper.localScale, childScale = OriginalChildScale(wrapper.gameObject, child.gameObject),
                    targetRadius = Convert.ToSingle(HordeSuperApi.Get(target, "m_targetRadius")),
                    spawnRadius = Convert.ToSingle(HordeSuperApi.Get(target, "m_spawnRadius")) });
                s_doors.Add(target.gameObject, Path(wrapper));
            }
            var paths = new List<string>(s_allDoors.Values).ToArray();
            var legacyNormalSource = ValidateNativeWaves(waves, paths);
            // Resolve every live-path member before touching geometry/registrations.
            PreflightApi();
            // Inactive is not enough: the native scan includes inactive descendants.
            // A separate NetworkStatic root in DontDestroyOnLoad excludes templates
            // from the active-scene scan, including their nested native components.
            s_templates = new GameObject("HordeSuper.Templates");
            s_templates.tag = "NetworkStatic";
            s_templates.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(s_templates);
            if (s_queueNormal == null && legacyNormalSource != null)
            {
                // Historical exports used apple for every slot. Resolve the bread
                // from the same already-loaded DLC bundle before using the old clone.
                var bundle = GameApi.GetAssetBundle("bundle297");
                var bread = bundle != null ? bundle.LoadAsset<GameObject>(
                    "assets/downloadablecontent/dlc07/dlc_assets/prefabs/horde/enemies/unbread_a.prefab") : null;
                if (IsQueueEnemy(bread, "unbread_a", 1)) s_queueNormal = bread;
                else
                {
                    StubLog.LogWarn("[HordeSuper] Legacy queue bread prefab unavailable; retaining single-dish apple fallback");
                    s_queueNormal = UnityEngine.Object.Instantiate(legacyNormalSource, s_templates.transform, false);
                    s_queueNormal.name = legacyNormalSource.name + "_HordeNormal";
                    s_queueNormal.hideFlags = HideFlags.HideAndDontSave;
                    s_queueNormal.SetActive(true);
                    HordeSuperApi.Set(s_queueNormal.GetComponent(HordeSuperApi.Type("GameModes.Horde.HordeEnemy")), "m_recipeCount", 1);
                }
            }
            foreach (var original in s_originals)
            {
                var clone = UnityEngine.Object.Instantiate(original, s_templates.transform, false);
                clone.name = original.name + "_HordeSuper";
                clone.hideFlags = HideFlags.HideAndDontSave;
                clone.SetActive(true); // inactive parent prevents Awake; spawned copies are active
                var enemy = clone.GetComponent(HordeSuperApi.Type("GameModes.Horde.HordeEnemy"));
                HordeSuperApi.Set(enemy, "m_recipeCount", s_mode.hordeSuper.recipeCount);
                HordeSuperApi.Set(enemy, "m_targetDamage", Mathf.RoundToInt(s_mode.hordeSuper.targetDamage));
                HordeSuperApi.Set(enemy, "m_kitchenDamage", Mathf.RoundToInt(s_mode.hordeSuper.kitchenDamage));
                clone.transform.localScale = original.transform.localScale * s_mode.hordeSuper.scale;
                // Attack periods and animation transitions are inherited unchanged.
                s_variants.Add(original, clone);
            }
            foreach (var geometry in s_geometry)
            {
                var local = UnityEngine.Object.Instantiate(config);
                local.hideFlags = HideFlags.HideAndDontSave;
                HordeSuperApi.Set(local, "m_targetHealth", s_mode.hordeSuper.targetHealth);
                HordeSuperApi.Set(local, "m_targetRepairCostMax", s_mode.hordeSuper.repairCost);
                s_configs.Add(geometry.target.gameObject, local);
                var childScaleBefore = geometry.child.localScale;
                geometry.wrapper.localScale = Vector3.one;
                geometry.child.localScale = geometry.childScale * 2f;
                StubLog.Log("[HordeSuper] Super door geometry scale: path=" + Path(geometry.wrapper)
                    + ", child=" + FormatScale(childScaleBefore) + " -> " + FormatScale(geometry.child.localScale));
                // Vanilla uses DistanceSq > radius + radius, not radius squared.
                HordeSuperApi.Set(geometry.target, "m_targetRadius", geometry.targetRadius * 4f);
                HordeSuperApi.Set(geometry.target, "m_spawnRadius", geometry.spawnRadius * 2f);
            }
            foreach (var target in allTargets) Register(target.gameObject);
            s_prepared = true;
            StubLog.Log("[HordeSuper] Prepared before scan: " + playerCount + "P, super doors=" + s_doors.Count
                + ", prefabs=" + s_originals.Count + "+" + s_variants.Count + ", template root excluded from scan");
        }

        private static string FormatScale(Vector3 value)
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "({0:0.###},{1:0.###},{2:0.###})", value.x, value.y, value.z);
        }

        private static GameObject ValidateNativeWaves(IList waves, string[] paths)
        {
            var enemyType = HordeSuperApi.Type("GameModes.Horde.HordeEnemy");
            GameObject legacyNormalSource = null;
            for (int w = 0; w < waves.Count; w++)
            {
                var wave = s_player.waves[w];
                var events = HordeSuperSchedule.Build(s_player, w, paths);
                var queued = HordeSuperSchedule.HasQueues(wave);
                var recipes = (Array)HordeSuperApi.Get(HordeSuperApi.Get(waves[w], "m_recipes"), "m_recipes");
                if (recipes.Length == 0) throw new InvalidOperationException("Native wave menu is empty");
                var spawns = (IList)HordeSuperApi.Get(waves[w], "m_spawns");
                if (spawns.Count != wave.enemyGuids.Length) throw new InvalidOperationException("Native/baked event count mismatch");
                foreach (var item in events)
                    if (item.tier == 3 && !s_doors.ContainsValue(paths[item.door]))
                        throw new InvalidOperationException("Super enemy routed to ordinary door: " + paths[item.door]);
                bool canonical = true, legacyAppleOnly = true;
                for (int i = 0; i < spawns.Count; i++)
                {
                    if (Convert.ToInt32(HordeSuperApi.Get(spawns[i], "m_spawnTimeSeconds")) != wave.spawnTimes[i])
                        throw new InvalidOperationException("Native/baked spawn time mismatch");
                    var prefab = HordeSuperApi.Get(spawns[i], "m_prefab") as GameObject;
                    if (prefab == null || prefab.GetComponent(enemyType) == null)
                        throw new InvalidOperationException("Missing native enemy prefab");
                    if (!s_originals.Contains(prefab)) s_originals.Add(prefab);
                    var bread = IsQueueEnemy(prefab, "unbread_a", 1);
                    if (bread && s_queueNormal == null) s_queueNormal = prefab;
                    if (!queued) continue;
                    var apple = IsQueueEnemy(prefab, "unbread_c", 2);
                    var normal = events[i].tier == 1;
                    canonical &= normal ? bread : apple;
                    legacyAppleOnly &= apple;
                    if (normal && apple && legacyNormalSource == null) legacyNormalSource = prefab;
                }
                if (queued && !canonical && !legacyAppleOnly)
                    throw new InvalidOperationException("Door queue native prefabs do not match tiers or the legacy all-apple format");
            }
            if (s_originals.Count > 6) throw new InvalidOperationException("More than six enemy types; 4-bit spawn slots would overflow");
            return legacyNormalSource;
        }

        private static bool IsQueueEnemy(GameObject prefab, string name, int dishes)
        {
            if (prefab == null) return false;
            var actual = prefab.name;
            var slash = actual.LastIndexOf('/');
            if (slash >= 0) actual = actual.Substring(slash + 1);
            if (actual.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) actual = actual.Substring(0, actual.Length - 7);
            if (!string.Equals(actual, name, StringComparison.OrdinalIgnoreCase)) return false;
            var enemy = prefab.GetComponent(HordeSuperApi.Type("GameModes.Horde.HordeEnemy"));
            return enemy != null && Convert.ToInt32(HordeSuperApi.Get(enemy, "m_recipeCount")) == dishes;
        }

        private static Vector3 OriginalChildScale(GameObject wrapper, GameObject child)
        {
            var scale = child.transform.localScale;
            if (!Application.isEditor) return scale;
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type = assembly.GetType("LayoutEditorHordeSuperPreview", false);
                    if (type == null) continue;
                    var method = type.GetMethod("TryGetOriginalChildScale", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(GameObject), typeof(GameObject), typeof(Vector3).MakeByRefType() }, null);
                    if (method == null || method.ReturnType != typeof(bool)) return scale;
                    var args = new object[] { wrapper, child, scale };
                    if ((bool)method.Invoke(null, args)) return (Vector3)args[2];
                    return scale;
                }
            }
            catch (Exception ex)
            {
                StubLog.LogWarn("[HordeSuper] Editor preview scale bridge failed; using current child scale: " + ex.Message);
            }
            return scale;
        }

        private static IList NativeWaves(object waves)
        {
            return (IList)HordeSuperApi.Get(waves, "m_waves");
        }

        private static void PreflightApi()
        {
            var server = HordeSuperApi.Type("GameModes.Horde.ServerHordeFlowController");
            foreach (var field in new[] { "m_targets", "m_enemies", "m_entries", "m_waveTime", "m_waveIndex", "m_score", "m_message", "m_flowLayerId" })
                HordeSuperApi.Field(server, field);
            HordeSuperApi.Method(server, "RemoveDead", 0);
            HordeSuperApi.Method(server, "AnyAlive", 0);
            HordeSuperApi.Method(server, "SendServerEvent", 1);
            HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ServerHordeEnemy"), "Setup", 2);
            HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.ServerHordeTarget"), "GenerateSpawnPosition", 1);
            HordeSuperApi.Method(HordeSuperApi.Type("NetworkUtils"), "ServerSpawnPrefab", 4);
            HordeSuperApi.Method(HordeSuperApi.Type("NetworkUtils"), "RegisterSpawnablePrefab", 2);
            HordeSuperApi.Method(HordeSuperApi.Type("CoroutineUtils"), "TimerRoutine", 2);
            foreach (var name in new[] { "BeginWave", "EndWave", "Spawn", "EntryAdded" })
                HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.HordeFlowMessage"), name, 3);
            foreach (var name in new[] { "GameModes.Horde.ServerHordeTarget", "GameModes.Horde.ClientHordeTarget" })
            {
                var type = HordeSuperApi.Type(name);
                HordeSuperApi.Field(type, "m_levelConfig");
                var health = type.GetProperty("Health", BindingFlags.Public | BindingFlags.Instance);
                if (health == null || health.GetSetMethod(true) == null) throw new MissingMemberException(name + ".Health setter");
            }
            if (s_mode.hordeSuper.repairCost == 0)
            {
                var target = HordeSuperApi.Type("GameModes.Horde.ServerHordeTarget");
                foreach (var field in new[] { "m_interactors", "m_repairAmount", "m_interactable", "m_message" }) HordeSuperApi.Field(target, field);
                var config = HordeSuperApi.Type("GameModes.Horde.HordeLevelConfig");
                HordeSuperApi.Field(config, "m_targetRepairSpeed");
                HordeSuperApi.Field(config, "m_targetRepairThreshold");
                HordeSuperApi.Method(target, "SendServerEvent", 1);
                HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.HordeTargetMessage"), "Health", 2);
                s_deltaTime = HordeSuperApi.Type("TimeManager").GetMethod("GetDeltaTime", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(GameObject) }, null);
                if (s_deltaTime == null) throw new MissingMethodException("TimeManager.GetDeltaTime(GameObject)");
            }
        }

        private static void Register(GameObject target)
        {
            var collection = target.GetComponent(HordeSuperApi.Type("SpawnableEntityCollection"));
            var existing = collection == null ? null : (IList)HordeSuperApi.Get(collection, "m_spawnables");
            var required = new List<GameObject>(s_originals);
            if (s_queueNormal != null && !required.Contains(s_queueNormal)) required.Add(s_queueNormal);
            if (s_doors.ContainsKey(target))
                foreach (var original in s_originals) required.Add(s_variants[original]);
            // Do not clear other systems' registrations or callbacks. Unexpected
            // occupants are a hard diagnostic rather than truncated network IDs.
            if (existing != null)
            {
                if (existing.Count > required.Count) throw new InvalidOperationException("Unexpected spawn slots on " + Path(target.transform));
                for (int i = 0; i < existing.Count; i++)
                    if ((GameObject)existing[i] != required[i]) throw new InvalidOperationException("Spawn slot order mismatch on " + Path(target.transform));
            }
            if (required.Count > 16) throw new InvalidOperationException("4-bit spawn slot overflow");
            var recorded = false;
            foreach (var entry in s_registrations) if (entry.target == target) { recorded = true; break; }
            if (!recorded) s_registrations.Add(new Registration { target = target, count = existing == null ? 0 : existing.Count });
            foreach (var prefab in required) HordeSuperApi.Static("NetworkUtils", "RegisterSpawnablePrefab", target, prefab);
            if (!recorded && StubLog.Verbose)
            {
                var slots = new string[required.Count];
                for (int i = 0; i < required.Count; i++) slots[i] = i + ":" + required[i].name;
                StubLog.Dbg("[HordeSuper] Prefab slots " + Path(target.transform) + "=" + string.Join(",", slots));
            }
        }

        private static void BeforeFlow(Component __instance)
        {
            if (!s_prepared || s_failed) return;
            // Native server registers on the flow object, client on every target.
            // Both door tables were prepared identically before either callback.
            if (__instance.gameObject.scene != s_scene) return;
            foreach (var geometry in s_geometry)
                if (geometry.target != null) Register(geometry.target.gameObject);
        }

        private static void TargetStarted(Component __instance)
        {
            if (!s_prepared || s_failed) return;
            UnityEngine.Object config;
            if (!s_configs.TryGetValue(__instance.gameObject, out config)) return;
            var recorded = false;
            foreach (var item in s_targetConfigs) if (item.sync == __instance) { recorded = true; break; }
            if (!recorded) s_targetConfigs.Add(new TargetConfig { sync = __instance, original = HordeSuperApi.Get(__instance, "m_levelConfig") });
            HordeSuperApi.Set(__instance, "m_levelConfig", config);
            var health = __instance.GetType().GetProperty("Health", BindingFlags.Public | BindingFlags.Instance);
            health.GetSetMethod(true).Invoke(__instance, new object[] { (float)s_mode.hordeSuper.targetHealth });
        }

        private static bool IsFreeRepair(Component target)
        {
            if (!s_prepared || s_failed || s_mode == null || s_mode.hordeSuper.repairCost != 0) return false;
            UnityEngine.Object config;
            return s_configs.TryGetValue(target.gameObject, out config)
                && ReferenceEquals(HordeSuperApi.Get(target, "m_levelConfig"), config);
        }

        private static bool FreeCanInteract(Component __instance, ref bool __result)
        {
            if (!IsFreeRepair(__instance)) return true;
            __result = Convert.ToSingle(HordeSuperApi.Property(__instance, "Health"))
                < Convert.ToSingle(HordeSuperApi.Property(__instance, "MaxHealth"));
            return false;
        }

        private static bool FreeBeginInteract(Component __instance)
        {
            if (!IsFreeRepair(__instance)) return true;
            if (Convert.ToSingle(HordeSuperApi.Property(__instance, "Health"))
                < Convert.ToSingle(HordeSuperApi.Property(__instance, "MaxHealth")))
                HordeSuperApi.Set(__instance, "m_interactors", Convert.ToInt32(HordeSuperApi.Get(__instance, "m_interactors")) + 1);
            return false;
        }

        private static bool FreeEndInteract(Component __instance)
        {
            if (!IsFreeRepair(__instance)) return true;
            var interactors = Convert.ToInt32(HordeSuperApi.Get(__instance, "m_interactors"));
            if (interactors <= 0) return false;
            HordeSuperApi.Set(__instance, "m_interactors", interactors - 1);
            // Native semantics settle accumulated repair on every release, even
            // when another chef is still interacting, then reset the accumulator.
            if (Convert.ToSingle(HordeSuperApi.Get(__instance, "m_repairAmount")) > 0f) CommitFreeRepair(__instance);
            return false;
        }

        private static bool FreeUpdate(Component __instance)
        {
            if (!IsFreeRepair(__instance)) return true;
            var interactors = Convert.ToInt32(HordeSuperApi.Get(__instance, "m_interactors"));
            if (interactors <= 0 || !(Convert.ToSingle(HordeSuperApi.Property(__instance, "Health"))
                < Convert.ToSingle(HordeSuperApi.Property(__instance, "MaxHealth")))) return false;
            var config = HordeSuperApi.Get(__instance, "m_levelConfig");
            var amount = Convert.ToSingle(HordeSuperApi.Get(__instance, "m_repairAmount"))
                + Convert.ToSingle(HordeSuperApi.Get(config, "m_targetRepairSpeed")) * interactors
                * (float)s_deltaTime.Invoke(null, new object[] { __instance.gameObject });
            HordeSuperApi.Set(__instance, "m_repairAmount", amount);
            if (amount >= Convert.ToSingle(HordeSuperApi.Get(config, "m_targetRepairThreshold"))) CommitFreeRepair(__instance);
            return false;
        }

        private static void CommitFreeRepair(Component target)
        {
            var maxHealth = Convert.ToSingle(HordeSuperApi.Property(target, "MaxHealth"));
            var health = Mathf.Min(Convert.ToSingle(HordeSuperApi.Property(target, "Health"))
                + Convert.ToSingle(HordeSuperApi.Get(target, "m_repairAmount")), maxHealth);
            target.GetType().GetProperty("Health", BindingFlags.Public | BindingFlags.Instance).GetSetMethod(true)
                .Invoke(target, new object[] { health });
            HordeSuperApi.Call(HordeSuperApi.Get(target, "m_interactable"), "SetInteractionSuppressed", !(health < maxHealth));
            var args = new object[] { HordeSuperApi.Get(target, "m_message"), health };
            HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.HordeTargetMessage"), "Health", 2).Invoke(null, args);
            HordeSuperApi.Set(target, "m_message", args[0]);
            HordeSuperApi.Call(target, "SendServerEvent", args[0]);
            HordeSuperApi.Set(target, "m_repairAmount", 0f);
        }

        private static bool ReplaceRunWaves(object __instance, object[] __args, ref IEnumerator __result)
        {
            if (!s_prepared || s_failed || s_player == null) return true;
            var queued = false;
            if (s_player.waves != null)
                foreach (var wave in s_player.waves) if (HordeSuperSchedule.HasQueues(wave)) { queued = true; break; }
            if (!queued && (s_player.superDoorRules == null || s_player.superDoorRules.Length == 0)) return true;
            __result = GuardWaves(RunWaves(__instance, __args[0], Convert.ToSingle(__args[1])));
            return false;
        }

        private static IEnumerator GuardWaves(IEnumerator routine)
        {
            var generation = s_mode;
            var failed = false;
            while (true)
            {
                if (failed)
                {
                    if (s_mode != generation) yield break;
                    yield return null;
                    continue;
                }
                bool more = false;
                try { more = routine.MoveNext(); }
                catch (Exception ex)
                {
                    // Restarting native RunWaves here would duplicate already spawned
                    // events; completing it would incorrectly finish the level. Leave
                    // it suspended until restart/exit, with one actionable error.
                    StubLog.LogWarn("[HordeSuper] Wave coroutine suspended after failure; restart/exit required: " + ex);
                    failed = true;
                }
                if (failed) continue;
                if (!more) yield break;
                yield return routine.Current;
            }
        }

        private static IEnumerator RunWaves(object flow, object nativeWaves, float waveNumberUIDelay)
        {
            var waves = NativeWaves(nativeWaves);
            var generation = s_mode;
            var targets = (Array)HordeSuperApi.Get(flow, "m_targets");
            var enemies = (Array)HordeSuperApi.Get(flow, "m_enemies");
            var entries = (Array)HordeSuperApi.Get(flow, "m_entries");
            var paths = new string[targets.Length];
            for (int d = 0; d < targets.Length; d++)
            {
                var targetObject = ((Component)targets.GetValue(d)).gameObject;
                if (!s_allDoors.TryGetValue(targetObject, out paths[d])) s_doors.TryGetValue(targetObject, out paths[d]);
            }
            while (s_mode == generation && Convert.ToInt32(HordeSuperApi.Get(flow, "m_waveIndex")) < waves.Count)
            {
                HordeSuperApi.Call(flow, "RemoveDead");
                var waveIndex = Convert.ToInt32(HordeSuperApi.Get(flow, "m_waveIndex"));
                var wave = waves[waveIndex];
                var events = HordeSuperSchedule.Build(s_player, waveIndex, paths);
                var spawns = (IList)HordeSuperApi.Get(wave, "m_spawns");
                var recipeEntries = (Array)HordeSuperApi.Get(HordeSuperApi.Get(wave, "m_recipes"), "m_recipes");
                if (recipeEntries.Length == 0) throw new InvalidOperationException("Native wave menu is empty");
                var done = new bool[events.Length];
                var spawnedAt = new double[events.Length];
                var free = new bool[targets.Length];
                var remaining = events.Length;
                HordeSuperApi.Set(flow, "m_waveTime", 0.0);
                Message(flow, "BeginWave", waveIndex, HordeSuperApi.Get(flow, "m_score"));
                var superCount = 0;
                var level2Count = 0;
                foreach (var scheduled in events)
                {
                    if (scheduled.tier == 3) superCount++;
                    if (scheduled.tier == 2) level2Count++;
                }
                StubLog.Log("[HordeSuper] Begin wave=" + (waveIndex + 1) + " events=" + events.Length
                    + " normal=" + (events.Length - superCount - level2Count) + " level2=" + level2Count + " super=" + superCount);
                var timer = (IEnumerator)HordeSuperApi.Static("CoroutineUtils", "TimerRoutine", waveNumberUIDelay, HordeSuperApi.Get(flow, "m_flowLayerId"));
                while (s_mode == generation && timer != null && timer.MoveNext()) yield return null;
                if (s_mode != generation) yield break;
                // Keep the host's clock and network messages unchanged. Only
                // explicitly opted-in queue waves use an origin after the intro.
                var scheduleOrigin = s_player.waves[waveIndex].spawnAfterIntro
                    ? Convert.ToDouble(HordeSuperApi.Get(flow, "m_waveTime")) : 0.0;
                while (remaining > 0 && s_mode == generation)
                {
                    var now = Convert.ToDouble(HordeSuperApi.Get(flow, "m_waveTime")) - scheduleOrigin;
                    for (int d = 0; d < free.Length; d++)
                    {
                        // RemoveDead only clears after the complete Despawned state.
                        var enemy = enemies.GetValue(d) as Component;
                        free[d] = enemy == null;
                    }
                    var eventIndex = -1;
                    for (int i = 0; i < events.Length; i++)
                        if (HordeSuperSchedule.Eligible(events[i], s_player.waves[waveIndex].spawnTimes, done, spawnedAt, now, free))
                        { eventIndex = i; break; }
                    if (eventIndex < 0) { yield return null; continue; }
                    var item = events[eventIndex];
                    var door = item.door;
                    if (door < 0)
                    {
                        var options = new List<int>();
                        for (int d = 0; d < free.Length; d++) if (free[d]) options.Add(d);
                        door = options[UnityEngine.Random.Range(0, options.Count)];
                    }
                    var target = (Component)targets.GetValue(door);
                    var prefab = (GameObject)HordeSuperApi.Get(spawns[eventIndex], "m_prefab");
                    if (item.tier == 1) prefab = s_queueNormal;
                    else if (item.tier == 3) prefab = s_variants[prefab];
                    var positionArgs = new object[] { Quaternion.identity };
                    var position = (Vector3)HordeSuperApi.Method(target.GetType(), "GenerateSpawnPosition", 1).Invoke(target, positionArgs);
                    var obj = (GameObject)HordeSuperApi.Static("NetworkUtils", "ServerSpawnPrefab", target.gameObject, prefab, position, positionArgs[0]);
                    var serverEnemy = obj.GetComponent(HordeSuperApi.Type("GameModes.Horde.ServerHordeEnemy"));
                    HordeSuperApi.Call(serverEnemy, "Setup", flow, target);
                    if (item.tier > 0)
                    {
                        var actualEnemy = obj.GetComponent(HordeSuperApi.Type("GameModes.Horde.HordeEnemy"));
                        var actualScale = obj.transform.localScale;
                        StubLog.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "[HordeSuper] Tier spawned wave={0} tier={7} door={1} recipeCount={2} scale=({3},{4},{5}) HP={6} prefab={8}",
                            waveIndex + 1, paths[door], HordeSuperApi.Get(actualEnemy, "m_recipeCount"),
                            actualScale.x, actualScale.y, actualScale.z, HordeSuperApi.Property(target, "MaxHealth"), item.tier, prefab.name));
                    }
                    Message(flow, "Spawn", door, obj);
                    enemies.SetValue(serverEnemy, door);
                    var entry = recipeEntries.GetValue(UnityEngine.Random.Range(0, recipeEntries.Length));
                    Message(flow, "EntryAdded", door, entry);
                    entries.SetValue(entry, door);
                    done[eventIndex] = true;
                    spawnedAt[eventIndex] = now;
                    remaining--;
                }
                while (s_mode == generation && (bool)HordeSuperApi.Call(flow, "AnyAlive")) yield return null;
                if (s_mode != generation) yield break;
                Message(flow, "EndWave", waveIndex, HordeSuperApi.Get(flow, "m_score"));
                timer = (IEnumerator)HordeSuperApi.Static("CoroutineUtils", "TimerRoutine",
                    (float)Convert.ToInt32(HordeSuperApi.Get(wave, "m_intervalSeconds")), HordeSuperApi.Get(flow, "m_flowLayerId"));
                while (s_mode == generation && timer != null && timer.MoveNext()) yield return null;
                if (s_mode != generation) yield break;
                HordeSuperApi.Set(flow, "m_waveIndex", waveIndex + 1);
            }
            yield return null;
        }

        private static void Message(object flow, string kind, int index, object value)
        {
            var message = HordeSuperApi.Get(flow, "m_message");
            var args = new object[] { message, index, value };
            HordeSuperApi.Method(HordeSuperApi.Type("GameModes.Horde.HordeFlowMessage"), kind, 3).Invoke(null, args);
            HordeSuperApi.Set(flow, "m_message", args[0]);
            HordeSuperApi.Call(flow, "SendServerEvent", args[0]);
        }

        private static void RestoreGeometry()
        {
            foreach (var geometry in s_geometry)
            {
                if (geometry.wrapper != null) geometry.wrapper.localScale = geometry.wrapperScale;
                if (geometry.child != null) geometry.child.localScale = geometry.childScale;
                if (geometry.target != null)
                {
                    HordeSuperApi.Set(geometry.target, "m_targetRadius", geometry.targetRadius);
                    HordeSuperApi.Set(geometry.target, "m_spawnRadius", geometry.spawnRadius);
                }
            }
        }

        internal static void OnSceneChanged()
        {
            HordeSuperScoreCodec.SetActive(false);
            s_mode = null;
            s_player = null;
            s_prepared = false;
            s_failed = false;
            s_payload = null;
            s_liveChangeWarned = false;
            s_deltaTime = null;
            if (s_harmony != null)
                foreach (var method in s_patched) s_harmony.Unpatch(method, HarmonyPatchType.All, PatchId);
            s_harmony = null;
            s_patched.Clear();
            ReleasePrepared();
        }

        private static void ReleasePrepared()
        {
            RestoreGeometry();
            foreach (var item in s_targetConfigs)
                if (item.sync != null) HordeSuperApi.Set(item.sync, "m_levelConfig", item.original);
            s_targetConfigs.Clear();
            foreach (var item in s_registrations)
            {
                if (item.target == null) continue;
                var collection = item.target.GetComponent(HordeSuperApi.Type("SpawnableEntityCollection"));
                if (collection == null) continue;
                var spawnables = (IList)HordeSuperApi.Get(collection, "m_spawnables");
                var callbacks = (IDictionary)HordeSuperApi.Get(collection, "m_callbacks");
                // Only remove our suffix. Other systems' preexisting registrations
                // and callbacks are preserved, including during failed preparation.
                for (int i = spawnables.Count - 1; i >= item.count; i--)
                {
                    var prefab = spawnables[i] as GameObject;
                    if (!s_originals.Contains(prefab) && !s_variants.ContainsValue(prefab) && prefab != s_queueNormal) break;
                    spawnables.RemoveAt(i);
                    callbacks.Remove(i);
                }
            }
            s_registrations.Clear();
            s_geometry.Clear();
            s_doors.Clear();
            s_allDoors.Clear();
            foreach (var config in s_configs.Values) if (config != null) UnityEngine.Object.Destroy(config);
            s_configs.Clear();
            if (s_templates != null) UnityEngine.Object.Destroy(s_templates);
            s_templates = null;
            s_queueNormal = null;
            s_variants.Clear();
            s_originals.Clear();
        }
    }
}
