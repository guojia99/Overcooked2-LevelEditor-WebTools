using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using CustomStub;
using GameModes.Horde;
using LevelEditorStub;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class Program
{
    private static int s_checks;
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private static void Check(bool ok, string message)
    {
        s_checks++;
        if (!ok) throw new Exception(message);
    }
    private static object Call(string name, params object[] args)
    {
        try { return typeof(HordeSuperRuntime).GetMethod(name, PrivateStatic).Invoke(null, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }
    private static void Set(string name, object value) { typeof(HordeSuperRuntime).GetField(name, PrivateStatic).SetValue(null, value); }
    private static T Get<T>(string name) { return (T)typeof(HordeSuperRuntime).GetField(name, PrivateStatic).GetValue(null); }
    private static GameObject Root(Scene scene, string name)
    {
        var go = new GameObject(name) { scene = scene };
        scene.roots.Add(go);
        return go;
    }
    private static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name) { scene = parent.scene };
        go.transform.parent = parent.transform;
        parent.transform.children.Add(go.transform);
        return go;
    }
    private static HordeSuperMode Mode(int[] times)
    {
        var mode = new HordeSuperMode { gameMode = "Horde", hordeSuper = new HordeSuperSettings(), hordeConfigs = new HordeSuperPlayer[4] };
        for (int p = 0; p < 4; p++) mode.hordeConfigs[p] = new HordeSuperPlayer { waves = new[] {
            new HordeSuperWave { id = "wave", enemyGuids = new string[times.Length], spawnTimes = (int[])times.Clone() } } };
        return mode;
    }
    private static HordeSuperRule Rule(string door, int count)
    { return new HordeSuperRule { doorPath = door, firstWave = 1, everyNWaves = 2, count = count, intervalSeconds = 5 }; }

    private static void ScheduleChecks()
    {
        var mode = Mode(new[] { 10, 0, 3, 0, 12, 0 });
        var player = mode.hordeConfigs[0];
        var wave = player.waves[0];
        player.superDoorRules = new[] { Rule("Doors/B", 2), Rule("Doors/A", 2) };
        var plan = HordeSuperSchedule.Build(player, 0, new[] { "Doors/B", "Doors/A", "Ordinary" });
        Check(plan.Length == 6 && plan[0].door == 1 && plan[1].door == 1 && plan[2].door == 0 && plan[3].door == 0, "ordinal door rules, original first K indices");
        Check(plan[4].door == -1 && plan[5].door == -1, "remaining events ordinary");
        Check(player.superDoorRules[0].doorPath == "Doors/B" && wave.spawnTimes[0] == 10, "build does not mutate DTO");
        var done = new bool[6];
        var spawnedAt = new double[6];
        var free = new[] { true, false, true };
        Check(!HordeSuperSchedule.Eligible(plan[0], wave.spawnTimes, done, spawnedAt, 10, free), "blocked reserved door cannot claim another door");
        Check(!HordeSuperSchedule.Eligible(plan[1], wave.spawnTimes, done, spawnedAt, 10, new[] { true, true, true }), "same door order survives unsorted timestamps");
        Check(HordeSuperSchedule.Eligible(plan[2], wave.spawnTimes, done, spawnedAt, 10, free), "second door continues while first blocked");
        Check(HordeSuperSchedule.Eligible(plan[5], wave.spawnTimes, done, spawnedAt, 0, free), "later ordinary event not blocked by future first event");
        done[0] = true; spawnedAt[0] = 10;
        Check(!HordeSuperSchedule.Eligible(plan[1], wave.spawnTimes, done, spawnedAt, 14, new[] { true, true, true }), "minimum interval");
        Check(HordeSuperSchedule.Eligible(plan[1], wave.spawnTimes, done, spawnedAt, 15, new[] { true, true, true }), "interval boundary");
        Check(!HordeSuperSchedule.Eligible(plan[1], wave.spawnTimes, done, spawnedAt, 15, new[] { true, false, true }), "interval elapsed still waits complete exit");
        wave.superEnemyCount = -1;
        foreach (var item in HordeSuperSchedule.Build(player, 0, new[] { "Doors/B", "Doors/A" })) Check(item.door == -1, "negative disables");
        wave.superEnemyCount = 1;
        var overridden = HordeSuperSchedule.Build(player, 0, new[] { "Doors/B", "Doors/A" });
        Check(overridden[0].door == 1 && overridden[1].door == 0 && overridden[2].door == -1, "positive is per bound door");
        wave.superEnemyCount = 0;
        var rule = player.superDoorRules[0];
        Check(HordeSuperSchedule.Count(rule, wave, 1) == 2 && HordeSuperSchedule.Count(rule, wave, 2) == 0
            && HordeSuperSchedule.Count(rule, wave, 3) == 2, "periodic count");
        rule.firstWave = 3;
        Check(HordeSuperSchedule.Count(rule, wave, 1) == 0, "before first wave");
        wave.superEnemyCount = 4;
        var rejected = false;
        try { HordeSuperSchedule.Build(player, 0, new[] { "Doors/B", "Doors/A" }); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "insufficient events rejected without truncation");
    }

    private static void PreparationChecks()
    {
        var scene = new Scene { roots = new List<GameObject>() };
        var wrapper = Root(scene, "Renamed Door");
        wrapper.AddComponent<SpecificPseudoPrefabTag>().prefabTag = "HordeSuperDoor|";
        var child = Child(wrapper, "NativeWindow");
        var target = child.AddComponent<HordeTarget>();
        var ordinary = Root(scene, "Ordinary"); ordinary.AddComponent<HordeTarget>();
        var prefab = new GameObject("unbread_c");
        var enemy = prefab.AddComponent<HordeEnemy>();
        var mode = Mode(new[] { 0, 5, 10, 15, 20, 25 });
        mode.hordeConfigs[2].superDoorRules = new[] { Rule("Renamed Door", 2) };
        GameUtils.config = new HordeLevelConfig { m_waves = new HordeWavesData { m_waves = new List<HordeWaveData>() } };
        var wave = new HordeWaveData { m_intervalSeconds = 7, m_recipes = new RecipeList { m_recipes = new[] { new RecipeList.Entry { id = "native" } } }, m_spawns = new List<HordeSpawnData>() };
        var originals = new List<GameObject>();
        for (int i = 0; i < 6; i++)
        {
            var native = i == 0 ? prefab : new GameObject("Enemy" + i);
            if (i > 0) native.AddComponent<HordeEnemy>();
            originals.Add(native);
            wave.m_spawns.Add(new HordeSpawnData { m_prefab = native, m_spawnTimeSeconds = i * 5 });
        }
        GameUtils.config.m_waves.m_waves.Add(wave);
        GameUtils.session = new FakeSession { LevelSettings = new FakeSettings { SceneDirectoryVarientEntry = new FakeVariant { PlayerCount = 3 } } };
        Set("s_mode", mode); Set("s_scene", scene);
        Call("BeforeScan");
        Check(Get<bool>("s_prepared"), "preparation succeeds: " + string.Join(";", StubLog.Warnings.ToArray()));
        Check(ReferenceEquals(Get<HordeSuperPlayer>("s_player"), mode.hordeConfigs[2]), "active native 3P variant selects 3P rules");
        Check(wrapper.transform.localScale.x == 1 && child.transform.localScale.x == 2, "root 1, native child 2");
        Check(target.m_targetRadius == 2 && target.m_spawnRadius == 1, "DistanceSq radius fourfold; spawn radius twofold");
        var templates = Get<GameObject>("s_templates");
        Check(templates.tag == "NetworkStatic" && !templates.activeSelf && templates.transform.childCount == 6, "inactive isolated template root with scan exclusion");
        var variants = Get<Dictionary<GameObject, GameObject>>("s_variants");
        var super = variants[prefab];
        var superEnemy = (HordeEnemy)super.GetComponent(typeof(HordeEnemy));
        Check(super.activeSelf && super.transform.localScale.x == 2, "spawn clone activeSelf and scale");
        Check(superEnemy.m_recipeCount == 5 && superEnemy.m_targetDamage == 90 && superEnemy.m_kitchenDamage == 14, "super stats");
        Check(superEnemy.m_attackTargetFrequencySeconds == 10 && superEnemy.m_attackKitchenFrequencySeconds == 5, "apple periods unchanged");
        Check(enemy.m_recipeCount == 1 && enemy.m_targetDamage == 10 && prefab.transform.localScale.x == 1, "source enemy untouched");
        var collection = (SpawnableEntityCollection)child.GetComponent(typeof(SpawnableEntityCollection));
        var ordinaryCollection = (SpawnableEntityCollection)ordinary.GetComponent(typeof(SpawnableEntityCollection));
        Check(collection.m_spawnables.Count == 12 && ordinaryCollection.m_spawnables.Count == 6, "6 ordinary plus 6 super fits per-door 16 slots");
        for (int i = 0; i < 6; i++) Check(ReferenceEquals(collection.m_spawnables[i], originals[i])
            && ReferenceEquals(collection.m_spawnables[i + 6], variants[originals[i]]), "deterministic registration slot " + i);
        var snapshot = collection.m_spawnables.ToArray();
        Call("BeforeScan"); Call("Register", child);
        Check(collection.m_spawnables.Count == 12 && ReferenceEquals(snapshot[6], collection.m_spawnables[6]) && child.transform.localScale.x == 2, "idempotent prepare/register, no repeated scale");
        var server = child.AddComponent<ServerHordeTarget>(); server.m_levelConfig = GameUtils.config;
        var client = child.AddComponent<ClientHordeTarget>(); client.m_levelConfig = GameUtils.config;
        Call("TargetStarted", server); Call("TargetStarted", client);
        var doorConfig = server.m_levelConfig as HordeLevelConfig;
        Check(doorConfig != null && ReferenceEquals(server.m_levelConfig, client.m_levelConfig) && !ReferenceEquals(doorConfig, GameUtils.config), "isolated config shared only by this door server/client");
        Check(doorConfig.m_targetHealth == 300 && doorConfig.m_targetRepairCostMax == 450 && server.Health == 300 && client.Health == 300, "isolated HP and repair cost on both ends");
        Check(GameUtils.config.m_targetHealth == 100 && GameUtils.config.m_targetRepairCostMax == 200, "global config unchanged");
        HordeSuperRuntime.OnSceneChanged();
        Check(child.transform.localScale.x == 1 && target.m_targetRadius == 0.5f && target.m_spawnRadius == 0.5f, "geometry restored on exit");
        Check(collection.m_spawnables.Count == 0 && collection.m_callbacks.Count == 0, "own registrations removed on exit");
        Check(ReferenceEquals(server.m_levelConfig, GameUtils.config) && ReferenceEquals(client.m_levelConfig, GameUtils.config), "native config refs restored");
        Check(Get<HordeSuperMode>("s_mode") == null && Get<Dictionary<GameObject, GameObject>>("s_variants").Count == 0, "state cleared");
        // Simulate a second peer with independent template instances and tables.
        Set("s_mode", mode); Set("s_scene", scene);
        Call("BeforeScan");
        Check(Get<bool>("s_prepared"), "reenter prepares after cleanup");
        var secondPeer = ((SpawnableEntityCollection)child.GetComponent(typeof(SpawnableEntityCollection))).m_spawnables;
        for (int i = 0; i < snapshot.Length; i++) Check(snapshot[i].name == secondPeer[i].name, "peer prefab slot identity " + i);
        HordeSuperRuntime.OnSceneChanged();
        // Preserve a compatible existing prefix/callback and remove only our suffix.
        NetworkUtils.RegisterSpawnablePrefab(child, prefab);
        var callback = new object(); collection.m_callbacks[0] = callback;
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_prepared") && collection.m_spawnables.Count == 12, "compatible existing registration prefix");
        HordeSuperRuntime.OnSceneChanged();
        Check(collection.m_spawnables.Count == 1 && ReferenceEquals(collection.m_callbacks[0], callback), "preexisting prefab and callback preserved");
        collection.m_spawnables.Clear(); collection.m_callbacks.Clear();
        var alien = new GameObject("OtherSystemPrefab"); NetworkUtils.RegisterSpawnablePrefab(ordinary, alien);
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_failed") && !Get<bool>("s_prepared"), "conflicting table rejected");
        Check(child.transform.localScale.x == 1 && target.m_targetRadius == 0.5f && collection.m_spawnables.Count == 0, "partial preparation geometry/registrations rolled back");
        Check(ordinaryCollection.m_spawnables.Count == 1 && ReferenceEquals(ordinaryCollection.m_spawnables[0], alien), "foreign table unchanged on failure");
        HordeSuperRuntime.OnSceneChanged(); ordinaryCollection.m_spawnables.Clear(); ordinaryCollection.m_callbacks.Clear();
        Set("s_mode", mode); Set("s_scene", scene); GameApi.scanning = true;
        Call("BeforeScan"); GameApi.scanning = false;
        Check(!Get<bool>("s_prepared") && Get<bool>("s_failed") && child.transform.localScale.x == 1, "scan-active hard guard");
        HordeSuperRuntime.OnSceneChanged();
        var helper = Child(Child(Root(scene, "Design"), "Horde Super"), "Config");
        helper.AddComponent<SpecificPseudoPrefabTag>().prefabTag = "HordeSuper|" + Uri.EscapeDataString("{\"gameMode\":\"Horde\",\"hordeSuper\":null}");
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 0 && Get<HordeSuperMode>("s_mode") == null, "null settings installs zero hooks");
        var carrier = helper.GetComponents<SpecificPseudoPrefabTag>()[0];
        var json = System.Text.Json.JsonSerializer.Serialize(mode, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString(json);
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 8 && Get<HordeSuperMode>("s_mode") != null, "valid encoded carrier installs eight scoped hooks including score codec");
        Check(Get<List<MethodInfo>>("s_patched").Contains(HordeSuperScoreCodec.SerialiseTarget)
            && Get<List<MethodInfo>>("s_patched").Contains(HordeSuperScoreCodec.DeserialiseTarget)
            && (bool)HordeSuperScoreCodec.SerialisePrefix.DeclaringType.GetField("s_active").GetValue(null),
            "score pair is recorded for own unpatch and activated by opt-in scene");
        HordeSuperRuntime.OnSceneChanged();
        Check(HarmonyLib.Harmony.patches == 0, "exit unpatches scoped hooks");
        Check(!(bool)HordeSuperScoreCodec.SerialisePrefix.DeclaringType.GetField("s_active").GetValue(null), "exit disables score wire protocol");
        // A leftover edit-mode preview must not be multiplied to 4x in Play.
        Application.isEditor = true;
        var baseline = new Vector3 { x = 1.5f, y = 2f, z = 0.75f };
        LayoutEditorHordeSuperPreview.Wrapper = wrapper;
        LayoutEditorHordeSuperPreview.Child = child;
        LayoutEditorHordeSuperPreview.Original = baseline;
        child.transform.localScale = baseline * 2f;
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_prepared") && child.transform.localScale.x == 3f && child.transform.localScale.y == 4f
            && child.transform.localScale.z == 1.5f, "production Prepare uses editor baseline, not already doubled preview");
        Check(target.m_targetRadius == 2f && target.m_spawnRadius == 1f, "preview bridge does not double radius adjustment");
        Call("BeforeScan");
        Check(child.transform.localScale.x == 3f, "repeat preparation with preview bridge stays 2x");
        HordeSuperRuntime.OnSceneChanged();
        Check(child.transform.localScale.x == baseline.x && child.transform.localScale.y == baseline.y
            && child.transform.localScale.z == baseline.z, "cleanup restores original baseline rather than doubled preview");
        var otherChild = Child(wrapper, "ReplacementChild");
        otherChild.transform.localScale = new Vector3 { x = 0.5f, y = 1f, z = 3f };
        var scale = (Vector3)Call("OriginalChildScale", wrapper, otherChild);
        Check(scale.x == 0.5f && scale.z == 3f, "stale preview for another child falls back to current scale");
        scale = (Vector3)Call("OriginalChildScale", ordinary, child);
        Check(scale.x == baseline.x, "bridge does not adopt baseline from another wrapper");
        LayoutEditorHordeSuperPreview.Throw = true;
        var warnings = StubLog.Warnings.Count;
        scale = (Vector3)Call("OriginalChildScale", wrapper, child);
        Check(scale.x == baseline.x && StubLog.Warnings.Count == warnings + 1, "bridge error logs and retains current scale");
        LayoutEditorHordeSuperPreview.Throw = false;
        Application.isEditor = false;
        var calls = LayoutEditorHordeSuperPreview.Calls;
        child.transform.localScale = Vector3.one;
        scale = (Vector3)Call("OriginalChildScale", wrapper, child);
        Check(scale.x == 1f && LayoutEditorHordeSuperPreview.Calls == calls, "non-editor path ignores available editor bridge");
        LayoutEditorHordeSuperPreview.Wrapper = null; LayoutEditorHordeSuperPreview.Child = null;
    }

    private static void CoroutineChecks()
    {
        var mode = Mode(new[] { 10, 0, 0, 0 });
        var player = mode.hordeConfigs[0];
        player.superDoorRules = new[] { Rule("A", 2) };
        player.superDoorRules[0].intervalSeconds = 5;
        Set("s_mode", mode); Set("s_player", player); Set("s_prepared", true);
        var prefab = new GameObject("unbread_c");
        var super = new GameObject("unbread_c_HordeSuper");
        super.AddComponent<HordeEnemy>().m_recipeCount = 7;
        super.transform.localScale = new Vector3 { x = 2f, y = 3f, z = 4f };
        Get<Dictionary<GameObject, GameObject>>("s_variants").Add(prefab, super);
        var a = new GameObject("A"); var b = new GameObject("B");
        Get<Dictionary<GameObject, string>>("s_doors").Add(a, "A");
        var targets = new[] { a.AddComponent<ServerHordeTarget>(), b.AddComponent<ServerHordeTarget>() };
        foreach (var target in targets) target.m_levelConfig = new HordeLevelConfig { m_targetHealth = 321 };
        NetworkUtils.RegisterSpawnablePrefab(a, prefab); NetworkUtils.RegisterSpawnablePrefab(a, super); NetworkUtils.RegisterSpawnablePrefab(b, prefab);
        var flow = new ServerHordeFlowController { m_targets = targets, m_enemies = new ServerHordeEnemy[2], m_entries = new RecipeList.Entry[2] };
        var recipe = new RecipeList.Entry { id = "kept native menu" };
        var wave = new HordeWaveData { m_recipes = new RecipeList { m_recipes = new[] { recipe } }, m_intervalSeconds = 3, m_spawns = new List<HordeSpawnData>() };
        foreach (var time in player.waves[0].spawnTimes) wave.m_spawns.Add(new HordeSpawnData { m_prefab = prefab, m_spawnTimeSeconds = time });
        var waves = new HordeWavesData { m_waves = new List<HordeWaveData> { wave } };
        var routine = (IEnumerator)Call("RunWaves", flow, waves, 2f);
        NetworkUtils.Spawns.Clear(); CoroutineUtils.Delays.Clear(); StubLog.Logs.Clear();
        var aliveUntil = new Dictionary<ServerHordeEnemy, int>();
        var finished = false;
        for (int tick = 0; tick < 60; tick++)
        {
            flow.m_waveTime = tick;
            NetworkUtils.Now = tick;
            foreach (var enemy in flow.m_enemies)
            {
                if (enemy == null) continue;
                if (!aliveUntil.ContainsKey(enemy)) aliveUntil.Add(enemy, tick + 4);
                enemy.fed = true; // Feed starts Despawn; it does not free the door.
                if (tick >= aliveUntil[enemy]) enemy.despawned = true;
            }
            flow.RemoveDead();
            if (!routine.MoveNext()) { finished = true; break; }
            foreach (var entry in flow.m_entries) if (entry != null) Check(ReferenceEquals(entry, recipe), "native menu entries retained");
        }
        Check(finished && flow.m_waveIndex == 1, "replacement coroutine terminates");
        Check(NetworkUtils.Spawns.Count == 4, "total event count retained");
        Check(NetworkUtils.Spawns[0].time == 2 && ReferenceEquals(NetworkUtils.Spawns[0].prefab, prefab), "intro retained; ready ordinary event bypasses future reserved head");
        var supers = NetworkUtils.Spawns.FindAll(delegate(NetworkUtils.Spawn item) { return ReferenceEquals(item.prefab, super); });
        Check(supers.Count == 2 && supers[0].target == a && supers[1].target == a && supers[1].time >= supers[0].time + 5, "super events serialized after full exit and interval");
        Check(flow.Messages.FindAll(delegate(HordeFlowMessage m) { return m.kind == "BeginWave"; }).Count == 1
            && flow.Messages.FindAll(delegate(HordeFlowMessage m) { return m.kind == "EndWave"; }).Count == 1, "native Begin/End once");
        Check(flow.Messages.FindAll(delegate(HordeFlowMessage m) { return m.kind == "Spawn"; }).Count == 4
            && flow.Messages.FindAll(delegate(HordeFlowMessage m) { return m.kind == "EntryAdded"; }).Count == 4, "native spawn/entry messages for every event");
        Check(CoroutineUtils.Delays.Count == 2 && CoroutineUtils.Delays[0] == 2 && CoroutineUtils.Delays[1] == 3, "native intro/interwave times kept");
        Check(StubLog.Logs.FindAll(delegate(string log) { return log.StartsWith("[HordeSuper] Begin wave="); }).Count == 1
            && StubLog.Logs.Contains("[HordeSuper] Begin wave=1 events=4 normal=2 level2=0 super=2"), "one begin log with actual schedule counts");
        Check(StubLog.Logs.FindAll(delegate(string log) { return log.StartsWith("[HordeSuper] Tier spawned"); }).Count == 2
            && StubLog.Logs.FindAll(delegate(string log) { return log == "[HordeSuper] Tier spawned wave=1 tier=3 door=A recipeCount=7 scale=(2,3,4) HP=321 prefab=" + super.name; }).Count == 2,
            "one log per successful super with live enemy fields/scale and real target MaxHealth");
        // Stop during intro: disposal must not start another wave or spawn afterward.
        flow.m_waveIndex = 0;
        var cancelled = (IEnumerator)Call("RunWaves", flow, waves, 5f);
        Check(cancelled.MoveNext(), "cancellation fixture entered intro");
        HordeSuperRuntime.OnSceneChanged();
        var spawnCount = NetworkUtils.Spawns.Count;
        Check(!cancelled.MoveNext() && NetworkUtils.Spawns.Count == spawnCount, "scene change cancels pending intro without spawn");
        Set("s_mode", mode); Set("s_player", player); Set("s_prepared", true);
        Get<Dictionary<GameObject, string>>("s_doors").Add(a, "A");
        Get<Dictionary<GameObject, GameObject>>("s_variants").Add(prefab, super);
        flow.m_enemies = new ServerHordeEnemy[2]; flow.m_waveIndex = 0;
        var failed = (IEnumerator)Call("RunWaves", flow, waves, 0f);
        StubLog.Logs.Clear(); ServerHordeEnemy.FailSetup = true;
        player.waves[0].spawnTimes[0] = 0;
        flow.m_waveTime = 10;
        var threw = false;
        try { failed.MoveNext(); flow.m_waveTime = 10; failed.MoveNext(); }
        catch (TargetInvocationException) { threw = true; }
        ServerHordeEnemy.FailSetup = false;
        Check(threw && StubLog.Logs.FindAll(delegate(string log) { return log.StartsWith("[HordeSuper] Tier spawned"); }).Count == 0,
            "failed Setup never reports successful super spawn");
        HordeSuperRuntime.OnSceneChanged();
    }

    private static void ReplacementGateChecks()
    {
        Set("s_prepared", true); Set("s_failed", false);
        var player = Mode(new[] { 0 }).hordeConfigs[0];
        Set("s_player", player);
        var native = BrokenRoutine();
        var args = new object[] { new object(), new object[] { null, 0f }, native };
        var prefix = typeof(HordeSuperRuntime).GetMethod("ReplaceRunWaves", PrivateStatic);
        Check((bool)prefix.Invoke(null, args) && ReferenceEquals(args[2], native), "null rules preserve native IEnumerator");
        player.superDoorRules = new HordeSuperRule[0];
        Check((bool)prefix.Invoke(null, args) && ReferenceEquals(args[2], native), "empty rules preserve native IEnumerator");
        player.superDoorRules = new[] { Rule("A", 1) };
        Check(!(bool)prefix.Invoke(null, args) && !ReferenceEquals(args[2], native), "bound rules install replacement IEnumerator");
        player.superDoorRules = null;
        player.waves[0].doorQueues = new[] { new HordeDoorQueue { doorPath = "A", normalCount = 1 } };
        args[2] = native;
        Check(!(bool)prefix.Invoke(null, args) && !ReferenceEquals(args[2], native), "explicit queue takes over without periodic rules");
        player.waves[0].doorQueues = new HordeDoorQueue[0]; args[2] = native;
        Check((bool)prefix.Invoke(null, args) && ReferenceEquals(args[2], native), "empty queues without rules remain native");
        HordeSuperRuntime.OnSceneChanged();
    }

    private static void MultiWaveChecks()
    {
        var mode = Mode(new[] { 0, 0, 0, 0, 0, 0 });
        var player = mode.hordeConfigs[0];
        player.superDoorRules = new[] { Rule("B", 1), Rule("A", 1) };
        var wave = player.waves[0];
        var disabled = new HordeSuperWave { id = "disabled", enemyGuids = wave.enemyGuids, spawnTimes = wave.spawnTimes, superEnemyCount = -1 };
        var forced = new HordeSuperWave { id = "forced", enemyGuids = wave.enemyGuids, spawnTimes = wave.spawnTimes, superEnemyCount = 2 };
        player.waves = new[] { wave, disabled, forced };
        Set("s_mode", mode); Set("s_player", player); Set("s_prepared", true);
        var prefab = new GameObject("apple"); var super = new GameObject("superApple");
        Get<Dictionary<GameObject, GameObject>>("s_variants").Add(prefab, super);
        var a = new GameObject("A"); var b = new GameObject("B");
        // Native entity sorting is deliberately opposite to ordinal wrapper sorting.
        var targets = new[] { b.AddComponent<ServerHordeTarget>(), a.AddComponent<ServerHordeTarget>() };
        foreach (var target in targets) target.m_levelConfig = new HordeLevelConfig();
        var doors = Get<Dictionary<GameObject, string>>("s_doors"); doors.Add(a, "A"); doors.Add(b, "B");
        foreach (var go in new[] { a, b }) { NetworkUtils.RegisterSpawnablePrefab(go, prefab); NetworkUtils.RegisterSpawnablePrefab(go, super); }
        var flow = new ServerHordeFlowController { m_targets = targets, m_enemies = new ServerHordeEnemy[2], m_entries = new RecipeList.Entry[2] };
        var waves = new HordeWavesData { m_waves = new List<HordeWaveData>() };
        foreach (var config in player.waves)
        {
            var native = new HordeWaveData { m_intervalSeconds = 0, m_recipes = new RecipeList { m_recipes = new[] { new RecipeList.Entry { id = config.id } } }, m_spawns = new List<HordeSpawnData>() };
            for (int i = 0; i < 6; i++) native.m_spawns.Add(new HordeSpawnData { m_prefab = prefab, m_spawnTimeSeconds = 0 });
            waves.m_waves.Add(native);
        }
        var routine = (IEnumerator)Call("RunWaves", flow, waves, 0f);
        NetworkUtils.Spawns.Clear();
        var counts = new int[3]; var total = new int[3]; var finished = false;
        for (int frame = 0; frame < 150; frame++)
        {
            flow.m_waveTime += 1;
            NetworkUtils.Now = frame;
            foreach (var enemy in flow.m_enemies) if (enemy != null) enemy.despawned = true;
            flow.RemoveDead();
            var previous = NetworkUtils.Spawns.Count;
            if (!routine.MoveNext()) { finished = true; break; }
            for (int i = previous; i < NetworkUtils.Spawns.Count; i++)
            {
                total[flow.m_waveIndex]++;
                if (NetworkUtils.Spawns[i].prefab == super) counts[flow.m_waveIndex]++;
            }
        }
        Check(finished && flow.m_waveIndex == 3, "multiple waves terminate and advance native index");
        Check(total[0] == 6 && total[1] == 6 && total[2] == 6, "all waves retain event totals");
        Check(counts[0] == 2 && counts[1] == 0 && counts[2] == 4, "periodic / disabled / per-door override through real coroutine");
        var firstSuper = NetworkUtils.Spawns.Find(delegate(NetworkUtils.Spawn s) { return s.prefab == super; });
        Check(firstSuper.target == a, "ordinal rule resolved against native target array order");
        HordeSuperRuntime.OnSceneChanged();
    }

    private static IEnumerator BrokenRoutine()
    {
        yield return null;
        throw new InvalidOperationException("Injected wave failure");
    }

    private static void GuardChecks()
    {
        Set("s_mode", Mode(new[] { 0 }));
        var routine = (IEnumerator)Call("GuardWaves", BrokenRoutine());
        Check(routine.MoveNext(), "guard advances original routine");
        var warnings = StubLog.Warnings.Count;
        Check(routine.MoveNext() && StubLog.Warnings.Count == warnings + 1, "guard reports failure without falsely finishing level");
        Check(routine.MoveNext() && StubLog.Warnings.Count == warnings + 1, "failed coroutine suspended with one warning");
        HordeSuperRuntime.OnSceneChanged();
        Check(!routine.MoveNext(), "failed coroutine stops on scene exit");
    }

    private static void FreeRepairChecks()
    {
        var scene = new Scene { roots = new List<GameObject>() };
        var wrapper = Root(scene, "Service_Window_Super");
        var child = Child(wrapper, "Native"); child.AddComponent<HordeTarget>();
        var mode = Mode(new[] { 0 }); mode.hordeSuper.repairCost = 0;
        var prefab = new GameObject("unbread_c"); prefab.AddComponent<HordeEnemy>();
        GameUtils.config = new HordeLevelConfig { m_targetRepairSpeed = 3f, m_targetRepairThreshold = 10f,
            m_waves = new HordeWavesData { m_waves = new List<HordeWaveData> { new HordeWaveData {
                m_recipes = new RecipeList { m_recipes = new[] { new RecipeList.Entry() } },
                m_spawns = new List<HordeSpawnData> { new HordeSpawnData { m_prefab = prefab } } } } } };
        GameUtils.session.LevelSettings.SceneDirectoryVarientEntry.PlayerCount = 1;
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_prepared"), "free fixture production preparation");
        var server = child.AddComponent<ServerHordeTarget>(); server.m_levelConfig = GameUtils.config;
        var client = child.AddComponent<ClientHordeTarget>(); client.m_levelConfig = GameUtils.config;
        server.remote = client;
        Call("TargetStarted", server); Call("TargetStarted", client);
        var local = (HordeLevelConfig)server.m_levelConfig;
        var chef = new GameObject("Chef");
        Check(local.m_targetRepairCostMax == 0 && server.Health == 300, "zero fee retained on isolated clone");
        server.OnBeginInteract(chef, null); server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.m_interactors == 0 && server.Messages.Count == 0, "healthy free door cannot start repair");
        server.Damage(100); server.OnPlayerMoneyChanged(0); client.OnPlayerMoneyChanged(0);
        Check(server.Health == 200 && client.Health == 200 && !server.m_interactable.Suppressed && !client.m_interactable.Suppressed,
            "damaged free door interactable on server and client with zero money");
        server.OnBeginInteract(chef, null);
        Check(server.m_interactors == 1, "free begin bypasses native zero-money gate");
        var messages = server.Messages.Count;
        TimeManager.Delta = 0;
        server.UpdateSynchronising();
        Check(server.m_repairAmount == 0 && server.Messages.Count == messages, "paused native time does not repair");
        TimeManager.Delta = 1;
        server.UpdateSynchronising(); server.UpdateSynchronising(); server.UpdateSynchronising();
        Check(server.Health == 200 && server.m_repairAmount == 9 && server.Messages.Count == messages,
            "accumulate below threshold without premature health message");
        server.UpdateSynchronising();
        Check(server.Health == 212 && client.Health == 212 && server.m_repairAmount == 0 && server.Messages.Count == messages + 1,
            "threshold commits all accumulated repair through native health message to client");
        Check(server.m_flowController.SpendCalls == 0 && server.m_flowController.Spent == 0 && server.m_flowController.Money == 0,
            "threshold does not call SpendMoney including minimum-one path");
        server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.Health == 215 && client.Health == 215 && server.m_repairAmount == 0 && server.m_interactors == 0,
            "release settles below-threshold remainder at zero money");
        messages = server.Messages.Count;
        server.OnEndInteract(chef); server.UpdateSynchronising();
        Check(server.Messages.Count == messages && server.m_interactors == 0, "duplicate release cannot underflow or repair");
        server.OnBeginInteract(chef, null); server.OnBeginInteract(new GameObject("Chef2"), null);
        server.UpdateSynchronising();
        Check(server.m_repairAmount == 6, "two chefs multiply native repair speed");
        server.OnEndInteract(chef);
        Check(server.Health == 221 && server.m_interactors == 1 && server.m_repairAmount == 0,
            "first of two releases settles accumulator while preserving remaining interactor");
        server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.Health == 224 && client.Health == 224, "remaining chef continues and release settles");
        server.m_flowController.Money = 42; client.OnPlayerMoneyChanged(42);
        server.Damage(222); // 2 HP, then destroyed, then repair from zero.
        server.Damage(2);
        Check(client.Health == 0 && !client.m_interactable.Suppressed, "destroyed free door remains repairable");
        server.OnBeginInteract(chef, null); server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.Health == 3 && client.Health == 3 && server.m_flowController.Money == 42 && server.m_flowController.SpendCalls == 0,
            "destroyed door repairs with nonzero wallet without touching it");
        server.OnBeginInteract(chef, null); server.m_flowController.Money = 0;
        server.OnPlayerMoneyChanged(0); client.OnPlayerMoneyChanged(0);
        server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.Health == 6 && client.Health == 6 && !client.m_interactable.Suppressed && server.m_flowController.SpendCalls == 0,
            "wallet emptied by another system does not cancel free repair or client interaction");
        local.m_targetRepairSpeed = 1000;
        server.OnBeginInteract(chef, null); server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.Health == 300 && client.Health == 300 && server.m_repairAmount == 0,
            "overshoot clamps health and resets accumulator");
        Check(server.m_interactable.Suppressed && client.m_interactable.Suppressed, "full health suppresses interaction on both peers");
        server.OnPlayerMoneyChanged(0); client.OnPlayerMoneyChanged(0);
        Check(server.m_interactable.Suppressed && client.m_interactable.Suppressed, "money callbacks cannot enable healthy free door");
        var ordinary = Root(scene, "Ordinary");
        var ordinaryServer = ordinary.AddComponent<ServerHordeTarget>(); ordinaryServer.m_levelConfig = GameUtils.config;
        var ordinaryClient = ordinary.AddComponent<ClientHordeTarget>(); ordinaryClient.m_levelConfig = GameUtils.config;
        ordinaryServer.remote = ordinaryClient;
        ordinaryServer.Damage(0); ordinaryServer.OnPlayerMoneyChanged(0); ordinaryClient.OnPlayerMoneyChanged(0);
        ordinaryServer.OnBeginInteract(chef, null); ordinaryServer.UpdateSynchronising();
        Check(ordinaryServer.m_interactors == 0 && ordinaryServer.Health == 0 && ordinaryServer.m_interactable.Suppressed
            && ordinaryClient.m_interactable.Suppressed, "ordinary door retains native money gates while free hooks are active");
        ordinaryServer.m_flowController.Money = 100; ordinaryClient.OnPlayerMoneyChanged(100);
        ordinaryServer.OnBeginInteract(chef, null);
        for (int i = 0; i < 4; i++) ordinaryServer.UpdateSynchronising();
        Check(ordinaryServer.Health == 12 && ordinaryServer.m_flowController.Spent == 24,
            "ordinary threshold continues native paid repair while super fee zero");
        ordinaryServer.UpdateSynchronising(); ordinaryServer.OnEndInteract(chef);
        Check(ordinaryServer.Health == 15 && ordinaryServer.m_flowController.Spent == 30,
            "ordinary release retains native ceil fee");
        local.m_targetRepairCostMax = 450; mode.hordeSuper.repairCost = 450; local.m_targetRepairSpeed = 3;
        server.Damage(100); server.m_flowController.Money = 100;
        var spent = server.m_flowController.Spent;
        server.OnBeginInteract(chef, null); for (int i = 0; i < 4; i++) server.UpdateSynchronising(); server.OnEndInteract(chef);
        Check(server.Health == 212 && server.m_flowController.Spent == spent + 18,
            "paid super door falls through to native charge instead of free branch");
        // Even an ordinary config with zero fee must not be adopted by the feature.
        GameUtils.config.m_targetRepairCostMax = 0;
        ordinaryServer.m_flowController.Money = 5;
        ordinaryServer.OnBeginInteract(chef, null); for (int i = 0; i < 4; i++) ordinaryServer.UpdateSynchronising();
        Check(ordinaryServer.m_flowController.Spent == 31, "ordinary zero-fee config retains native minimum-one behavior");
        ordinaryServer.OnEndInteract(chef);
        mode.hordeSuper.repairCost = 0;
        // A different target using a zero-cost config is still outside our registry.
        ordinaryServer.m_flowController.Money = 0; ordinaryClient.OnPlayerMoneyChanged(0);
        ordinaryServer.OnPlayerMoneyChanged(0); ordinaryServer.OnBeginInteract(chef, null);
        Check(ordinaryServer.m_interactors == 0 && ordinaryServer.m_interactable.Suppressed && ordinaryClient.m_interactable.Suppressed,
            "ordinary zero-fee config never gains free interaction while feature fee zero");
        // A stale/substituted config on the same super object cannot use free hooks.
        var ownConfig = server.m_levelConfig; server.m_levelConfig = GameUtils.config;
        server.m_flowController.Money = 0;
        Check((bool)Call("FreeBeginInteract", server), "free branch requires owned isolated config identity");
        server.m_levelConfig = ownConfig;
        HordeSuperRuntime.OnSceneChanged();
        Check(ReferenceEquals(server.m_levelConfig, GameUtils.config), "repair fixture restores native config");
    }

    private static void ActivationAndDecodeChecks()
    {
        var input = "{\"name\":\"" + new string('x', 70000) + "门😀%2F+%\"}";
        var escaped = Uri.EscapeDataString(input);
        Check((string)Call("DecodePayload", escaped) == input, "long payload URI round trip, Unicode, plus and single percent decoding");
        // UTF-8 scalar straddles the 4096-byte decoder buffer.
        var boundary = new string('中', 1365) + "😀门";
        Check((string)Call("DecodePayload", Uri.EscapeDataString(boundary)) == boundary, "UTF8 multi-byte/surrogate boundary spans decoding buffer");
        Check((string)Call("DecodePayload", "%25E4%25B8%25AD+%2b") == "%E4%B8%AD++", "no recursive unescape or form plus conversion");
        foreach (var bad in new[] { "%", "%A", "%GG", "%F0%9F", "%FF" })
        {
            var rejected = false;
            try { Call("DecodePayload", bad); } catch (Exception ex) { rejected = ex is FormatException || ex is DecoderFallbackException; }
            Check(rejected, "malformed payload rejected " + bad);
        }
        var scene = new Scene { roots = new List<GameObject>() };
        var helper = Child(Child(Root(scene, "Design"), "Horde Super"), "Config");
        var carrier = helper.AddComponent<SpecificPseudoPrefabTag>();
        var mode = Mode(new[] { 0 }); mode.hordeSuper.repairCost = 0;
        mode.hordeConfigs[0].waves[0].id = input;
        var json = System.Text.Json.JsonSerializer.Serialize(mode, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString(json);
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13 && Get<HordeSuperMode>("s_mode").hordeConfigs[0].waves[0].id == input,
            "large actual helper activates and installs five additional free-only hooks");
        var activated = Get<HordeSuperMode>("s_mode");
        for (int i = 0; i < 20; i++) HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13 && Get<List<MethodInfo>>("s_patched").Count == 13
            && ReferenceEquals(Get<HordeSuperMode>("s_mode"), activated), "repeat HealScene activation does not stack patches or replace state");
        Set("s_prepared", true); GameApi.synchronising = true;
        var warnings = StubLog.Warnings.Count;
        carrier.prefabTag += "%20";
        HordeSuperRuntime.Activate(scene); HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13 && ReferenceEquals(Get<HordeSuperMode>("s_mode"), activated)
            && StubLog.Warnings.Count == warnings + 1, "live edited config retained with one reload warning");
        carrier.prefabTag = null;
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13, "missing carrier during heal cannot tear down live feature");
        helper.AddComponent<SpecificPseudoPrefabTag>().prefabTag = "HordeSuper|%";
        carrier.prefabTag = "HordeSuper|%";
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13 && ReferenceEquals(Get<HordeSuperMode>("s_mode"), activated), "malformed duplicate helper cannot leak or tear down live patches");
        GameApi.synchronising = false;
        HordeSuperRuntime.OnSceneChanged();
        Check(HarmonyLib.Harmony.patches == 0 && Get<List<MethodInfo>>("s_patched").Count == 0, "all repeated-activation patches removed on exit");
        helper.components.RemoveAt(1);
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString(json);
        GameApi.scanning = true; HordeSuperRuntime.Activate(scene); GameApi.scanning = false;
        Check(HarmonyLib.Harmony.patches == 0 && Get<HordeSuperMode>("s_mode") == null, "late activation during entity scan rejected without installing patches");
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13, "new scene can activate after cleanup");
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString("{\"hordeSuper\":null}");
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 0 && Get<HordeSuperMode>("s_mode") == null, "pre-scan null edit cleans previous activation");
        mode.hordeSuper.repairCost = 450;
        json = System.Text.Json.JsonSerializer.Serialize(mode, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString(json);
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 8, "paid configuration does not install free repair detours");
        mode.hordeSuper.repairCost = 0;
        json = System.Text.Json.JsonSerializer.Serialize(mode, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString(json);
        HordeSuperRuntime.Activate(scene);
        Check(HarmonyLib.Harmony.patches == 13 && Get<List<MethodInfo>>("s_patched").Count == 13,
            "pre-scan config replacement removes prior hooks instead of leaking them");
        HordeSuperRuntime.OnSceneChanged();
        var decodedOnce = (string)Call("DecodePayload", Uri.EscapeDataString(json));
        Check(decodedOnce == json, "complete large mode DTO unescapes without truncation");
        var multiMegabyte = new string('x', 1024 * 1024) + "门😀%" + new string('中', 10000);
        Check((string)Call("DecodePayload", Uri.EscapeDataString(multiMegabyte)) == multiMegabyte,
            "megabyte payload retains unicode and escapes beyond legacy URI input limits");
    }

    private static HordeSuperWave QueueWave(HordeDoorQueue[] queues)
    {
        // Authoring fixture materialises the backend contract in ordinal order.
        // Production Build independently validates and compiles the resulting plan.
        var ordered = (HordeDoorQueue[])queues.Clone();
        Array.Sort(ordered, delegate(HordeDoorQueue a, HordeDoorQueue b) { return string.CompareOrdinal(a.doorPath, b.doorPath); });
        var times = new List<int>();
        foreach (var q in ordered)
            for (int i = 0; i < q.normalCount + q.level2Count + q.superCount; i++) times.Add(q.startTimeSeconds + i * q.intervalSeconds);
        var guids = new string[times.Count];
        for (int i = 0; i < guids.Length; i++) guids[i] = "opaque-editor-only-guid";
        return new HordeSuperWave { id = "queued", enemyGuids = guids, spawnTimes = times.ToArray(), doorQueues = queues };
    }

    private static void QueueScheduleChecks()
    {
        var counts = new[] { 17, 22, 29, 31, 35, 43, 54, 67, 65 };
        var dishes = new[] { 19, 29, 41, 38, 47, 64, 78, 100, 145 };
        // Actual user table: four identical ordinary-door rows plus the super
        // door row per wave, representing all 45 rows without inferred counts.
        var ordinary = new[,] { { 3, 0 }, { 3, 1 }, { 4, 1 }, { 5, 1 }, { 5, 2 }, { 6, 2 }, { 8, 3 }, { 10, 4 }, { 0, 15 } };
        var super = new[,] { { 3, 2, 0 }, { 3, 3, 0 }, { 4, 4, 1 }, { 4, 3, 0 }, { 3, 4, 0 }, { 4, 5, 2 }, { 4, 4, 2 }, { 3, 5, 3 }, { 0, 0, 5 } };
        var ordinaryIntervals = new[] { 10, 9, 8, 8, 7, 8, 8, 6, 5 };
        var superIntervals = new[] { 10, 9, 8, 8, 7, 7, 6, 8, 10 };
        var doorPaths = new[] { "Doors/Super", "Doors/D", "Doors/C", "Doors/B", "Doors/A" };
        var player = new HordeSuperPlayer { waves = new HordeSuperWave[9], superDoorRules = new[] { Rule("Doors/Super", 256) } };
        for (int w = 0; w < 9; w++)
        {
            var queues = new HordeDoorQueue[5];
            for (int d = 0; d < 4; d++) queues[4 - d] = new HordeDoorQueue { doorPath = "Doors/" + (char)('A' + d),
                normalCount = ordinary[w, 0], level2Count = ordinary[w, 1], intervalSeconds = ordinaryIntervals[w], startTimeSeconds = 0 };
            queues[0] = new HordeDoorQueue { doorPath = "Doors/Super", normalCount = super[w, 0], level2Count = super[w, 1],
                superCount = super[w, 2], intervalSeconds = superIntervals[w], startTimeSeconds = 0 };
            player.waves[w] = QueueWave(queues);
            var plan = HordeSuperSchedule.Build(player, w, doorPaths);
            var meals = 0;
            foreach (var item in plan)
            {
                meals += item.tier == 3 ? 5 : item.tier;
                Check(item.door >= 0 && item.time == player.waves[w].spawnTimes[item.sourceIndex], "queue binds native event/time " + w);
                if (item.previous >= 0) Check(item.previous == item.sourceIndex - 1 && plan[item.previous].door == item.door,
                    "per-door predecessor chain " + w);
            }
            Check(plan.Length == counts[w] && meals == dishes[w], "nine-wave production totals " + (w + 1));
            Check(queues[0].doorPath == "Doors/Super", "compilation leaves DTO order untouched");
            for (int d = 0; d < 5; d++)
            {
                var doorIndex = d;
                var row = Array.FindAll(plan, delegate(HordeSuperSchedule.Event e) { return e.door == doorIndex; });
                var n = d == 0 ? super[w, 0] : ordinary[w, 0];
                var l2 = d == 0 ? super[w, 1] : ordinary[w, 1];
                var s = d == 0 ? super[w, 2] : 0;
                var interval = d == 0 ? superIntervals[w] : ordinaryIntervals[w];
                Check(row.Length == n + l2 + s && Array.FindAll(row, delegate(HordeSuperSchedule.Event e) { return e.tier == 1; }).Length == n
                    && Array.FindAll(row, delegate(HordeSuperSchedule.Event e) { return e.tier == 2; }).Length == l2
                    && Array.FindAll(row, delegate(HordeSuperSchedule.Event e) { return e.tier == 3; }).Length == s,
                    "actual table per-door tier counts wave=" + (w + 1) + " door=" + d);
                var doneRow = new bool[plan.Length]; var actualRow = new double[plan.Length];
                var freeRow = new[] { true, true, true, true, true };
                for (int k = 0; k < row.Length; k++)
                {
                    var item = row[k];
                    Check(item.tier == (k < n ? 1 : (k < n + l2 ? 2 : 3)) && item.time == k * interval
                        && item.interval == interval && (k == 0 ? item.previous == -1 : item.previous == row[k - 1].sourceIndex),
                        "actual table order/time/interval wave=" + w + " door=" + d + " index=" + k);
                    // Simulate a very late actual spawn after all planned times:
                    // a free door still cannot catch up with multiple instant starts.
                    var now = 10000.0 + k * (interval + 7);
                    if (k > 0)
                    {
                        Check(!HordeSuperSchedule.Eligible(item, player.waves[w].spawnTimes, doneRow, actualRow,
                            actualRow[item.previous] + interval - 0.01, freeRow), "overdue queue cannot burst before actual interval");
                        freeRow[d] = false;
                        Check(!HordeSuperSchedule.Eligible(item, player.waves[w].spawnTimes, doneRow, actualRow, now, freeRow),
                            "late queue still waits complete exit for each actual table event");
                        freeRow[d] = true;
                    }
                    Check(HordeSuperSchedule.Eligible(item, player.waves[w].spawnTimes, doneRow, actualRow, now, freeRow),
                        "late event starts once its door and actual interval are ready");
                    doneRow[item.sourceIndex] = true; actualRow[item.sourceIndex] = now;
                }
            }
        }
        var fullTableMode = Mode(new[] { 0 });
        for (int p = 0; p < 4; p++) fullTableMode.hordeConfigs[p] = player;
        player.superDoorRules = new HordeSuperRule[] { null, new HordeSuperRule { doorPath = "unused", everyNWaves = 0, count = -1 } };
        Call("Validate", fullTableMode);
        Check(true, "all actual-table queue waves ignore invalid unused periodic rules");
        Check(HordeSuperSchedule.Build(player, 0, doorPaths).Length == 17, "explicit Build bypasses invalid/null periodic rules");
        var tableWaves = player.waves;
        player.waves = new[] { tableWaves[0], new HordeSuperWave { enemyGuids = new[] { "opaque" }, spawnTimes = new[] { 0 } } };
        var mixedRejected = false;
        try { Call("Validate", fullTableMode); } catch (InvalidOperationException) { mixedRejected = true; }
        Check(mixedRejected, "mixed queued/native waves still validate periodic rules");
        player.superDoorRules = new[] { Rule("Doors/Super", 1) };
        player.superDoorRules[0].everyNWaves = 1;
        Call("Validate", fullTableMode);
        Check(HordeSuperSchedule.Build(player, 1, doorPaths)[0].tier == 3, "mixed native wave continues using valid periodic rule");
        var wave = QueueWave(new[] { new HordeDoorQueue { doorPath = "Doors/A", normalCount = 1, level2Count = 1, superCount = 1,
            startTimeSeconds = 7, intervalSeconds = 4 } });
        player.waves = new[] { wave };
        var mixed = HordeSuperSchedule.Build(player, 0, doorPaths);
        Check(mixed[0].tier == 1 && mixed[1].tier == 2 && mixed[2].tier == 3 && mixed[2].time == 15,
            "normal-level2-super expansion and start/index interval formula");
        var done = new[] { true, false, false }; var actual = new[] { 20.0, 0.0, 0.0 }; var free = new[] { true, true, true, true, true };
        Check(!HordeSuperSchedule.Eligible(mixed[1], wave.spawnTimes, done, actual, 23, free), "delay follows previous actual start, not planned start");
        Check(HordeSuperSchedule.Eligible(mixed[1], wave.spawnTimes, done, actual, 24, free), "actual-start interval boundary");
        free[mixed[1].door] = false;
        Check(!HordeSuperSchedule.Eligible(mixed[1], wave.spawnTimes, done, actual, 50, free), "complete predecessor exit still required after time lower bound");
        wave.superEnemyCount = 1;
        ExpectQueueRejected(player, doorPaths, "queues cannot combine with superEnemyCount override"); wave.superEnemyCount = 0;
        wave.spawnTimes[0]++;
        ExpectQueueRejected(player, doorPaths, "native timestamp mismatch rejected"); wave.spawnTimes[0]--;
        wave.doorQueues[0].normalCount = -1;
        ExpectQueueRejected(player, doorPaths, "negative tier count rejected"); wave.doorQueues[0].normalCount = 257;
        ExpectQueueRejected(player, doorPaths, "over 256 queue events rejected");
        wave.doorQueues = new[] { new HordeDoorQueue { doorPath = "Doors/A", normalCount = 1 }, new HordeDoorQueue { doorPath = "Doors/A", normalCount = 1 } };
        ExpectQueueRejected(player, doorPaths, "duplicate queue doors rejected");
        wave.doorQueues = new[] { new HordeDoorQueue { doorPath = "Doors/Missing", normalCount = 1 } };
        ExpectQueueRejected(player, doorPaths, "missing queue door rejected");
        wave.doorQueues = new[] { new HordeDoorQueue { doorPath = "Doors/A", normalCount = 2, startTimeSeconds = int.MaxValue, intervalSeconds = 1 } };
        ExpectQueueRejected(player, doorPaths, "timestamp overflow rejected");
        player.waves[0] = QueueWave(new[] { new HordeDoorQueue { doorPath = "Doors/A", normalCount = 256 } });
        Check(HordeSuperSchedule.Build(player, 0, doorPaths).Length == 256, "256-event queue boundary accepted");
        var mode = Mode(new[] { 0 });
        for (int p = 0; p < 4; p++) mode.hordeConfigs[p] = player;
        Call("Validate", mode);
        Check(true, "complete 4P DTO validates explicit queues without periodic stacking");
        player.waves[0].superEnemyCount = -1;
        var invalid = false;
        try { Call("Validate", mode); } catch (InvalidOperationException) { invalid = true; }
        Check(invalid, "activation validation rejects disabled-super override on explicit queues");
        player.waves[0] = QueueWave(new[] { new HordeDoorQueue { doorPath = "Doors/A" }, new HordeDoorQueue { doorPath = "Doors/B", level2Count = 1 } });
        var zeroPlan = HordeSuperSchedule.Build(player, 0, doorPaths);
        Check(zeroPlan.Length == 1 && zeroPlan[0].door == Array.IndexOf(doorPaths, "Doors/B") && zeroPlan[0].tier == 2
            && zeroPlan[0].previous == -1, "zero row emits nothing and does not affect next row predecessor");
        Call("Validate", mode);
        Check(true, "zero row allowed when whole wave nonempty");
        player.waves[0] = QueueWave(new[] { new HordeDoorQueue { doorPath = "Doors/A" }, new HordeDoorQueue { doorPath = "Doors/B" } });
        ExpectQueueRejected(player, doorPaths, "entirely empty wave remains invalid");
    }

    private static void ExpectQueueRejected(HordeSuperPlayer player, string[] paths, string label)
    {
        var rejected = false;
        try { HordeSuperSchedule.Build(player, 0, paths); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, label);
    }

    private static void QueueOpeningRuntimeChecks()
    {
        var mode = Mode(new[] { 0 });
        var queue = QueueWave(new[] {
            new HordeDoorQueue { doorPath = "A", level2Count = 1, startTimeSeconds = 2 },
            new HordeDoorQueue { doorPath = "Z", normalCount = 1, startTimeSeconds = 0 } });
        mode.hordeConfigs[0].waves = new[] { queue };
        Set("s_mode", mode); Set("s_player", mode.hordeConfigs[0]); Set("s_prepared", true);
        var apple = new GameObject("unbread_c"); apple.AddComponent<HordeEnemy>().m_recipeCount = 2;
        var normal = new GameObject("unbread_c_HordeNormal"); normal.AddComponent<HordeEnemy>().m_recipeCount = 1;
        Set("s_queueNormal", normal);
        var a = new GameObject("A"); var z = new GameObject("Z");
        var targets = new[] { a.AddComponent<ServerHordeTarget>(), z.AddComponent<ServerHordeTarget>() };
        var config = new HordeLevelConfig();
        foreach (var target in targets)
        {
            target.m_levelConfig = config;
            Get<Dictionary<GameObject, string>>("s_allDoors").Add(target.gameObject, target.gameObject.name);
            NetworkUtils.RegisterSpawnablePrefab(target.gameObject, apple);
            NetworkUtils.RegisterSpawnablePrefab(target.gameObject, normal);
        }
        var wave = new HordeWaveData { m_spawns = new List<HordeSpawnData>(),
            m_recipes = new RecipeList { m_recipes = new[] { new RecipeList.Entry() } } };
        foreach (var time in queue.spawnTimes) wave.m_spawns.Add(new HordeSpawnData { m_prefab = apple, m_spawnTimeSeconds = time });
        var waves = new HordeWavesData { m_waves = new List<HordeWaveData> { wave } };
        foreach (var delay in new[] { 0, 3 })
        {
            var flow = new ServerHordeFlowController { m_targets = targets, m_enemies = new ServerHordeEnemy[2], m_entries = new RecipeList.Entry[2] };
            var routine = (IEnumerator)Call("RunWaves", flow, waves, (float)delay);
            NetworkUtils.Spawns.Clear(); CoroutineUtils.Delays.Clear();
            for (int tick = 0; tick <= delay; tick++)
            {
                flow.m_waveTime = tick; NetworkUtils.Now = tick;
                Check(routine.MoveNext(), "opening-delay fixture is still active");
            }
            Check(NetworkUtils.Spawns.Count > 0, "opening-delay fixture actually spawned");
            var first = NetworkUtils.Spawns[0];
            Check(first.target == (delay == 0 ? z : a) && first.recipeCountAtInitialisation == (delay == 0 ? 1 : 2),
                "actual RunWaves intro delay changes opener: ordinal first ready queue wins, not minimum scheduled time");
            ((IDisposable)routine).Dispose();
        }
        HordeSuperRuntime.OnSceneChanged();
    }

    private sealed class TimingFixture
    {
        internal ServerHordeFlowController flow;
        internal IEnumerator routine;
        internal double lastTime;
    }

    private static TimingFixture TimingSetup(HordeSuperWave[] authored, float intro)
    {
        HordeSuperRuntime.OnSceneChanged();
        var mode = Mode(new[] { 0 });
        mode.hordeConfigs[0].waves = authored;
        Set("s_mode", mode); Set("s_player", mode.hordeConfigs[0]); Set("s_prepared", true);
        var apple = new GameObject("unbread_c"); apple.AddComponent<HordeEnemy>().m_recipeCount = 2;
        var normal = new GameObject("unbread_c_HordeNormal"); normal.AddComponent<HordeEnemy>().m_recipeCount = 1;
        Set("s_queueNormal", normal);
        var targets = new List<ServerHordeTarget>();
        foreach (var name in new[] { "Z", "A", "B" })
        {
            var target = new GameObject(name).AddComponent<ServerHordeTarget>();
            target.m_levelConfig = new HordeLevelConfig();
            targets.Add(target);
            Get<Dictionary<GameObject, string>>("s_allDoors").Add(target.gameObject, name);
            NetworkUtils.RegisterSpawnablePrefab(target.gameObject, apple);
            NetworkUtils.RegisterSpawnablePrefab(target.gameObject, normal);
        }
        var waves = new HordeWavesData { m_waves = new List<HordeWaveData>() };
        foreach (var source in authored)
        {
            var wave = new HordeWaveData { m_spawns = new List<HordeSpawnData>(),
                m_recipes = new RecipeList { m_recipes = new[] { new RecipeList.Entry { id = source.id } } } };
            foreach (var time in source.spawnTimes)
                wave.m_spawns.Add(new HordeSpawnData { m_prefab = apple, m_spawnTimeSeconds = time });
            waves.m_waves.Add(wave);
        }
        var flow = new ServerHordeFlowController { m_targets = targets.ToArray(),
            m_enemies = new ServerHordeEnemy[targets.Count], m_entries = new RecipeList.Entry[targets.Count] };
        NetworkUtils.Spawns.Clear(); CoroutineUtils.Delays.Clear();
        return new TimingFixture { flow = flow, routine = (IEnumerator)Call("RunWaves", flow, waves, intro) };
    }

    private static bool TimingStep(TimingFixture fixture, double absoluteTime, bool clearEnemies)
    {
        fixture.flow.m_waveTime += absoluteTime - fixture.lastTime;
        fixture.lastTime = absoluteTime;
        NetworkUtils.Now = absoluteTime;
        if (clearEnemies)
            foreach (var enemy in fixture.flow.m_enemies) if (enemy != null) enemy.despawned = true;
        fixture.flow.RemoveDead();
        return fixture.routine.MoveNext();
    }

    private static void TimingClose(TimingFixture fixture)
    {
        ((IDisposable)fixture.routine).Dispose();
        HordeSuperRuntime.OnSceneChanged();
        Check(Get<HordeSuperMode>("s_mode") == null && Get<HordeSuperPlayer>("s_player") == null
            && Get<Dictionary<GameObject, string>>("s_allDoors").Count == 0,
            "smart timing scene cleanup clears all routing/generation state");
    }

    private static HordeSuperWave TimingWave(int start)
    {
        var wave = QueueWave(new[] {
            new HordeDoorQueue { doorPath = "A", normalCount = 1, startTimeSeconds = start + 5 },
            new HordeDoorQueue { doorPath = "B", normalCount = 1, startTimeSeconds = start + 2 },
            new HordeDoorQueue { doorPath = "Z", normalCount = 1, startTimeSeconds = start } });
        wave.spawnAfterIntro = true;
        return wave;
    }

    private static void SmartTimingChecks()
    {
        var wave = TimingWave(5);
        var player = new HordeSuperPlayer { waves = new[] { wave } };
        var plan = HordeSuperSchedule.Build(player, 0, new[] { "Z", "A", "B" });
        Check(plan[0].openingPrevious == 1 && plan[0].openingInterval == 3
            && plan[1].openingPrevious == 2 && plan[1].openingInterval == 2 && plan[2].openingPrevious == -1,
            "smart head dependencies follow time then ordinal path, independent of native door order");
        Check(wave.doorQueues[0].doorPath == "A" && wave.spawnTimes[0] == 10,
            "smart dependency compilation does not mutate authoring queues or timestamps");
        var done = new bool[3]; var actual = new double[3]; var free = new[] { true, true, true };
        Check(!HordeSuperSchedule.Eligible(plan[0], wave.spawnTimes, done, actual, 100, free),
            "late first tick cannot skip a not-yet-spawned opening predecessor");
        done[2] = true; actual[2] = 100;
        Check(!HordeSuperSchedule.Eligible(plan[1], wave.spawnTimes, done, actual, 101.9, free)
            && HordeSuperSchedule.Eligible(plan[1], wave.spawnTimes, done, actual, 102, free),
            "opening gap uses predecessor actual start rather than overdue authored time");
        foreach (var intro in new[] { 0, 3, 5 })
            foreach (var start in new[] { 0, 5 })
            {
                var fixture = TimingSetup(new[] { TimingWave(start) }, intro);
                for (int tick = 0; tick <= intro + start + 5; tick++)
                    Check(TimingStep(fixture, tick, false), "post-intro fixture remains active while monsters live");
                Check(NetworkUtils.Spawns.Count == 3, "smart timing spawns each door head exactly once");
                Check(NetworkUtils.Spawns[0].target.name == "Z" && NetworkUtils.Spawns[0].time == intro + start
                    && NetworkUtils.Spawns[1].target.name == "B" && NetworkUtils.Spawns[1].time == intro + start + 2
                    && NetworkUtils.Spawns[2].target.name == "A" && NetworkUtils.Spawns[2].time == intro + start + 5,
                    "intro=0/3/5 and start=0/5 preserve first delay and visible 2/3 second opening gaps");
                Check(fixture.flow.m_waveTime == intro + start + 5,
                    "smart origin never resets or rewrites the host clock after the intro");
                TimingClose(fixture);
            }

        var delayed = TimingSetup(new[] { TimingWave(5) }, 0);
        TimingStep(delayed, 0, false); TimingStep(delayed, 20, false);
        Check(NetworkUtils.Spawns.Count == 1 && NetworkUtils.Spawns[0].target.name == "Z",
            "long frame with three overdue heads only starts the first door");
        TimingStep(delayed, 21, false); Check(NetworkUtils.Spawns.Count == 1, "long-frame opening gap cannot be shortened");
        TimingStep(delayed, 22, false); Check(NetworkUtils.Spawns.Count == 2, "second overdue head waits two real schedule seconds");
        TimingStep(delayed, 25, false); Check(NetworkUtils.Spawns.Count == 3, "third overdue head waits its three-second gap");
        TimingClose(delayed);

        var equal = QueueWave(new[] {
            new HordeDoorQueue { doorPath = "Z", normalCount = 1, startTimeSeconds = 5 },
            new HordeDoorQueue { doorPath = "A", normalCount = 1, startTimeSeconds = 5 } });
        equal.spawnAfterIntro = true;
        var equalFixture = TimingSetup(new[] { equal }, 0);
        TimingStep(equalFixture, 0, false); TimingStep(equalFixture, 5, false);
        Check(NetworkUtils.Spawns.Count == 2 && NetworkUtils.Spawns[0].target.name == "A"
            && NetworkUtils.Spawns[1].target.name == "Z" && NetworkUtils.Spawns[0].time == NetworkUtils.Spawns[1].time,
            "explicit equal head times allow simultaneous ordinal openings");
        TimingClose(equalFixture);

        var busyWave = QueueWave(new[] {
            new HordeDoorQueue { doorPath = "Z", normalCount = 2, intervalSeconds = 1 },
            new HordeDoorQueue { doorPath = "B", normalCount = 1, startTimeSeconds = 2 },
            new HordeDoorQueue { doorPath = "A", normalCount = 1, startTimeSeconds = 5 } });
        busyWave.spawnAfterIntro = true;
        var busy = TimingSetup(new[] { busyWave }, 0);
        var blocker = new GameObject("busy B").AddComponent<ServerHordeEnemy>();
        busy.flow.m_enemies[2] = blocker;
        TimingStep(busy, 0, false);
        busy.flow.m_enemies[0].despawned = true;
        TimingStep(busy, 1, false); TimingStep(busy, 20, false);
        Check(NetworkUtils.Spawns.Count == 2 && NetworkUtils.Spawns[0].target.name == "Z"
            && NetworkUtils.Spawns[1].target.name == "Z" && NetworkUtils.Spawns[1].time == 1,
            "busy opening on another door does not block already-opened door's successor");
        blocker.despawned = true; TimingStep(busy, 21, false);
        Check(NetworkUtils.Spawns.Count == 3 && NetworkUtils.Spawns[2].target.name == "B", "occupied head waits until its actual door is free");
        TimingStep(busy, 23, false); Check(NetworkUtils.Spawns.Count == 3, "later head preserves gap after delayed occupied predecessor");
        TimingStep(busy, 24, false); Check(NetworkUtils.Spawns.Count == 4 && NetworkUtils.Spawns[3].target.name == "A",
            "head dependent on an occupied predecessor resumes at actual-start gap boundary");
        TimingClose(busy);

        var legacy = TimingWave(0); legacy.id = "legacy"; legacy.spawnAfterIntro = false;
        var smart = TimingWave(0); smart.id = "smart";
        var mixed = TimingSetup(new[] { legacy, smart, TimingWave(5) }, 3);
        var firstTimes = new List<double>(); var starts = new List<double>();
        var previousWave = -1; var completed = false;
        for (int tick = 0; tick < 80; tick++)
        {
            var previousCount = NetworkUtils.Spawns.Count;
            var previousMessages = mixed.flow.Messages.Count;
            var more = TimingStep(mixed, tick, true);
            for (int i = previousMessages; i < mixed.flow.Messages.Count; i++)
                if (mixed.flow.Messages[i].kind == "BeginWave") starts.Add(tick);
            if (NetworkUtils.Spawns.Count > previousCount && previousWave != mixed.flow.m_waveIndex)
            { firstTimes.Add(tick); previousWave = mixed.flow.m_waveIndex; }
            if (!more) { completed = true; break; }
        }
        Check(completed && mixed.flow.m_waveIndex == 3 && firstTimes.Count == 3 && starts.Count == 3,
            "mixed legacy/new timing coroutine advances and finishes all waves");
        Check(firstTimes[0] - starts[0] == 3 && firstTimes[1] - starts[1] == 3 && firstTimes[2] - starts[2] == 8,
            "each smart wave independently resets its origin after intro and applies its own delay");
        Check(NetworkUtils.Spawns[0].target.name == "B" && NetworkUtils.Spawns[3].target.name == "Z",
            "legacy delayed intro retains ordinal due-event opener while smart wave uses earliest scheduled head");
        TimingClose(mixed);

        var invalid = Mode(new[] { 0 }); invalid.hordeConfigs[0].waves[0].spawnAfterIntro = true;
        var rejected = false;
        try { Call("Validate", invalid); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "runtime decode rejects post-intro semantics without exclusive queues");
        rejected = false;
        try { HordeSuperSchedule.Build(invalid.hordeConfigs[0], 0, new[] { "A" }); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "direct schedule compilation also rejects invalid post-intro random wave");
        var json = System.Text.Json.JsonSerializer.Serialize(Mode(new[] { 0 }), new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        var oldJson = json.Replace(",\"spawnAfterIntro\":false", "");
        Check(!HordeSuperJson.Parse(oldJson).hordeConfigs[0].waves[0].spawnAfterIntro,
            "legacy payload without timing field decodes with old semantics");
        var serialised = System.Text.Json.JsonSerializer.Serialize(smart, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        Check(HordeSuperJson.Parse("{\"hordeConfigs\":[{\"waves\":[" + serialised + "]}]}").hordeConfigs[0].waves[0].spawnAfterIntro,
            "explicit post-intro opt-in survives runtime JSON decoding");

        foreach (var intro in new[] { 0, 5 })
        {
            var cancelled = TimingSetup(new[] { TimingWave(5) }, intro);
            TimingStep(cancelled, 0, false);
            HordeSuperRuntime.OnSceneChanged();
            Check(!TimingStep(cancelled, 100, false) && NetworkUtils.Spawns.Count == 0,
                "scene exit cancels smart intro or post-intro wait without late spawns");
            TimingClose(cancelled);
        }

        var scene = new Scene { roots = new List<GameObject>() };
        var helper = Child(Child(Root(scene, "Design"), "Horde Super"), "Config");
        var carrier = helper.AddComponent<SpecificPseudoPrefabTag>();
        var activated = Mode(new[] { 0 });
        activated.hordeConfigs[0].waves = new[] { TimingWave(5) };
        carrier.prefabTag = "HordeSuper|" + Uri.EscapeDataString(System.Text.Json.JsonSerializer.Serialize(activated,
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true }));
        HordeSuperRuntime.Activate(scene);
        Check(Get<HordeSuperMode>("s_mode") != null && Get<HordeSuperMode>("s_mode").hordeConfigs[0].waves[0].spawnAfterIntro
            && HarmonyLib.Harmony.patches == 8, "smart timing activates through actual baked carrier with unchanged patch set");
        HordeSuperRuntime.OnSceneChanged();
        Check(HarmonyLib.Harmony.patches == 0 && Get<HordeSuperMode>("s_mode") == null,
            "activated smart timing scene exit removes all patches and state");
    }

    private static void QueueRuntimeChecks(bool legacy)
    {
        var scene = new Scene { roots = new List<GameObject>() };
        var targets = new List<ServerHordeTarget>();
        for (int d = 0; d < 5; d++)
        {
            var wrapper = Root(scene, d == 4 ? "Service_Window_Super" : "Door" + d);
            wrapper.AddComponent<PseudoPrefabServingStationHordeStub>();
            var child = Child(wrapper, "Native"); child.AddComponent<HordeTarget>();
            var target = child.AddComponent<ServerHordeTarget>(); targets.Add(target);
        }
        var mode = Mode(new[] { 0 });
        var queue = QueueWave(new[] {
            new HordeDoorQueue { doorPath = "Service_Window_Super", normalCount = 1, level2Count = 1, superCount = 1, intervalSeconds = 4, startTimeSeconds = 1 },
            new HordeDoorQueue { doorPath = "Door0", normalCount = 1, level2Count = 1, intervalSeconds = 2, startTimeSeconds = 0 },
            new HordeDoorQueue { doorPath = "Door1" } });
        mode.hordeConfigs[0].waves = new[] { queue };
        mode.hordeConfigs[0].superDoorRules = new HordeSuperRule[] { null };
        var apple = new GameObject("unbread_c"); var original = apple.AddComponent<HordeEnemy>(); original.m_recipeCount = 2;
        var bread = new GameObject("unbread_a"); var single = bread.AddComponent<HordeEnemy>(); single.m_recipeCount = 1;
        original.m_targetDamage = 30; single.m_targetDamage = 10;
        if (legacy) GameApi.HordeBundle = new AssetBundle { bread = bread };
        var spawns = new List<HordeSpawnData>();
        for (int i = 0; i < queue.spawnTimes.Length; i++)
            spawns.Add(new HordeSpawnData { m_prefab = !legacy && (i == 0 || i == 2) ? bread : apple, m_spawnTimeSeconds = queue.spawnTimes[i] });
        var menu = new[] { new RecipeList.Entry { id = "shared first recipe" }, new RecipeList.Entry { id = "shared second recipe" } };
        GameUtils.config = new HordeLevelConfig { m_waves = new HordeWavesData { m_waves = new List<HordeWaveData> {
            new HordeWaveData { m_spawns = spawns, m_recipes = new RecipeList { m_recipes = menu } } } } };
        GameUtils.session.LevelSettings.SceneDirectoryVarientEntry.PlayerCount = 1;
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_prepared"), "queue pre-scan succeeds: " + string.Join(";", StubLog.Warnings.ToArray()));
        var normal = Get<GameObject>("s_queueNormal");
        Check(normal == bread && single.m_recipeCount == 1 && original.m_recipeCount == 2
            && single.m_targetDamage == 10 && original.m_targetDamage == 30,
            "tier one selects native single-dish bread, with native damage and tier two unaffected");
        Check(Get<GameObject>("s_templates").transform.childCount == (legacy ? 1 : 2), "native prefabs need no normal/level2 clones");
        var firstDoorSlots = ((SpawnableEntityCollection)targets[0].gameObject.GetComponent(typeof(SpawnableEntityCollection))).m_spawnables;
        Check(firstDoorSlots.Count == 2 && firstDoorSlots[legacy ? 1 : 0] == bread && firstDoorSlots[legacy ? 0 : 1] == apple,
            "bread and apple slots preserve native prefix and never register the same prefab twice");
        Check(Get<Dictionary<GameObject, string>>("s_allDoors").Count == 5 && Get<Dictionary<GameObject, string>>("s_doors").Count == 1,
            "ordinary and super wrapper paths registered separately from super identity");
        foreach (var target in targets) { target.m_levelConfig = GameUtils.config; Call("TargetStarted", target); }
        var flow = new ServerHordeFlowController { m_targets = targets.ToArray(), m_enemies = new ServerHordeEnemy[5], m_entries = new RecipeList.Entry[5] };
        var routine = (IEnumerator)Call("RunWaves", flow, GameUtils.config.m_waves, 0f);
        NetworkUtils.Spawns.Clear(); StubLog.Logs.Clear();
        var menuIndices = new[] { 1, 0, 1, 1, 0 };
        foreach (var index in menuIndices) UnityEngine.Random.Indices.Enqueue(index);
        var until = new Dictionary<ServerHordeEnemy, int>(); var finished = false;
        for (int frame = 0; frame < 70; frame++)
        {
            flow.m_waveTime = frame; NetworkUtils.Now = frame;
            foreach (var enemy in flow.m_enemies)
            {
                if (enemy == null) continue;
                if (!until.ContainsKey(enemy)) until.Add(enemy, frame + 5);
                enemy.fed = true;
                if (frame >= until[enemy]) enemy.despawned = true;
            }
            flow.RemoveDead();
            if (!routine.MoveNext()) { finished = true; break; }
        }
        Check(finished && NetworkUtils.Spawns.Count == 5, "explicit full plan completes exactly five events");
        var entryMessages = flow.Messages.FindAll(delegate(HordeFlowMessage message) { return message.kind == "EntryAdded"; });
        Check(entryMessages.Count == menuIndices.Length && UnityEngine.Random.Indices.Count == 0,
            "each queue monster draws independently from the full shared wave menu");
        for (int i = 0; i < menuIndices.Length; i++)
            Check(ReferenceEquals(entryMessages[i].value, menu[menuIndices[i]]), "random recipe choice independent of door and tier " + i);
        foreach (var target in targets)
        {
            var first = NetworkUtils.Spawns.Find(delegate(NetworkUtils.Spawn spawn) { return spawn.target == target.gameObject; });
            if (first != null) Check(first.recipeCountAtInitialisation == 1, "ordinary and super doors both begin with a single-dish monster");
        }
        Check(!NetworkUtils.Spawns.Exists(delegate(NetworkUtils.Spawn s) { return s.target == targets[1].gameObject; }),
            "actual RunWaves generates no enemies for zero row despite unused invalid periodic rules");
        var superSpawns = NetworkUtils.Spawns.FindAll(delegate(NetworkUtils.Spawn s) { return s.target == targets[4].gameObject; });
        Check(superSpawns.Count == 3 && superSpawns[0].prefab == normal && superSpawns[1].prefab == apple
            && superSpawns[2].prefab == Get<Dictionary<GameObject, GameObject>>("s_variants")[apple], "door receives tiers 1/2/3 in order");
        Check(superSpawns[0].recipeCountAtInitialisation == 1 && superSpawns[1].recipeCountAtInitialisation == 2
            && superSpawns[2].recipeCountAtInitialisation == 5, "three tiers present on prefab at native initialisation, not patched after Setup");
        Check(superSpawns[1].time >= superSpawns[0].time + 6 && superSpawns[2].time >= superSpawns[1].time + 6,
            "queue holds every tier through full native despawn");
        Check(StubLog.Logs.Contains("[HordeSuper] Begin wave=1 events=5 normal=2 level2=2 super=1")
            && StubLog.Logs.Exists(delegate(string s) { return s.Contains("tier=1 door=Door0 recipeCount=1 scale=(1,1,1) HP=100 prefab=unbread_a"); })
            && StubLog.Logs.Exists(delegate(string s) { return s.Contains("tier=2 door=Door0 recipeCount=2 scale=(1,1,1) HP=100 prefab=unbread_c"); })
            && StubLog.Logs.Exists(delegate(string s) { return s.Contains("tier=3 door=Service_Window_Super recipeCount=5 scale=(2,2,2) HP=300 prefab=unbread_c_HordeSuper"); }),
            "actual three-tier spawn logs give prefab and per-door HP");
        HordeSuperRuntime.OnSceneChanged();
        Check(Get<GameObject>("s_queueNormal") == null && Get<Dictionary<GameObject, string>>("s_allDoors").Count == 0,
            "normal variant and all-door routes cleared");
        GameApi.HordeBundle = null;
        if (legacy) return;
        // Invalid ordinary-super route fails before templates/registration mutate.
        queue.doorQueues[1].normalCount = 0; queue.doorQueues[1].superCount = 1;
        queue = QueueWave(queue.doorQueues); mode.hordeConfigs[0].waves[0] = queue;
        var nativeWave = GameUtils.config.m_waves.m_waves[0]; nativeWave.m_spawns.Clear();
        foreach (var time in queue.spawnTimes) nativeWave.m_spawns.Add(new HordeSpawnData { m_prefab = apple, m_spawnTimeSeconds = time });
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_failed") && Get<GameObject>("s_templates") == null, "super routed to ordinary door rejected before cloning");
        HordeSuperRuntime.OnSceneChanged();
        queue.doorQueues[1].normalCount = 1; queue.doorQueues[1].superCount = 0;
        queue = QueueWave(queue.doorQueues); mode.hordeConfigs[0].waves[0] = queue;
        nativeWave.m_spawns.Clear();
        var wrong = new GameObject("horde_biscuit_a"); wrong.AddComponent<HordeEnemy>().m_recipeCount = 2;
        foreach (var time in queue.spawnTimes) nativeWave.m_spawns.Add(new HordeSpawnData { m_prefab = wrong, m_spawnTimeSeconds = time });
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_failed") && Get<GameObject>("s_templates") == null, "queue validates actual native prefab identity without GUID dependency");
        HordeSuperRuntime.OnSceneChanged();
        // A queued wave can coexist with legacy six-enemy waves. Only the apple
        // receives an additional normal template, keeping the largest table at 13.
        nativeWave.m_spawns.Clear();
        foreach (var time in queue.spawnTimes) nativeWave.m_spawns.Add(new HordeSpawnData { m_prefab = apple, m_spawnTimeSeconds = time });
        var legacySpawns = new List<HordeSpawnData>();
        legacySpawns.Add(new HordeSpawnData { m_prefab = apple });
        for (int i = 0; i < 5; i++)
        {
            var other = new GameObject("legacy_type_" + i); other.AddComponent<HordeEnemy>();
            legacySpawns.Add(new HordeSpawnData { m_prefab = other });
        }
        GameUtils.config.m_waves.m_waves.Add(new HordeWaveData { m_spawns = legacySpawns, m_recipes = nativeWave.m_recipes });
        mode.hordeConfigs[0].waves = new[] { queue, new HordeSuperWave { id = "legacy", enemyGuids = new string[6], spawnTimes = new int[6] } };
        mode.hordeConfigs[0].superDoorRules = null;
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_prepared"), "mixed queued/legacy level prepares six originals");
        Check(Get<GameObject>("s_templates").transform.childCount == 7, "six super templates plus exactly one normal apple template");
        var superSlots = ((SpawnableEntityCollection)targets[4].gameObject.GetComponent(typeof(SpawnableEntityCollection))).m_spawnables;
        var ordinarySlots = ((SpawnableEntityCollection)targets[0].gameObject.GetComponent(typeof(SpawnableEntityCollection))).m_spawnables;
        Check(superSlots.Count == 13 && ordinarySlots.Count == 7, "max table six native plus normal apple plus six super = thirteen");
        for (int i = 0; i < 6; i++) Check(superSlots[i] == legacySpawns[i].m_prefab && superSlots[i + 7]
            == Get<Dictionary<GameObject, GameObject>>("s_variants")[legacySpawns[i].m_prefab], "mixed slot order " + i);
        Check(superSlots[6] == Get<GameObject>("s_queueNormal") && ordinarySlots[6] == superSlots[6], "normal apple uses identical stable slot on all doors");
        Call("Register", targets[4].gameObject);
        Check(superSlots.Count == 13, "thirteen-slot table registration idempotent");
        HordeSuperRuntime.OnSceneChanged();
        Check(superSlots.Count == 0 && ordinarySlots.Count == 0, "mixed table cleanup removes normal and super suffixes");
        // Wrong native recipe count also fails instead of silently turning tier2
        // into a different dish requirement.
        original.m_recipeCount = 1;
        Set("s_mode", mode); Set("s_scene", scene); Call("BeforeScan");
        Check(Get<bool>("s_failed") && Get<GameObject>("s_templates") == null, "native apple must retain recipeCount two for level2");
        HordeSuperRuntime.OnSceneChanged();
    }

    private static void Main(string[] args)
    {
        JsonChecks.Run(args.Length > 0 ? args[0] : System.IO.Directory.GetCurrentDirectory());
        ScheduleChecks(); PreparationChecks(); CoroutineChecks(); MultiWaveChecks(); GuardChecks(); FreeRepairChecks(); ActivationAndDecodeChecks(); ReplacementGateChecks();
        QueueScheduleChecks(); QueueOpeningRuntimeChecks(); SmartTimingChecks(); QueueRuntimeChecks(false); QueueRuntimeChecks(true);
        ScoreCodecChecks.Run();
        Console.WriteLine("PASS HordeSuper: " + s_checks + " managed assertions using production schedule/API/coroutine; no Unity/Play/network execution.");
        if (args.Length > 0) NativeContracts.Run(args[0]);
    }
}
