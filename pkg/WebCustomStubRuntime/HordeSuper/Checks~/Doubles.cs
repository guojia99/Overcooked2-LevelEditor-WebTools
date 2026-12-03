// Managed test doubles only. These do not execute Unity or Harmony detours.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityEngine
{
    public static class Application { public static bool isEditor; }
    public enum HideFlags { HideAndDontSave }
    public class Object
    {
        public string name;
        public HideFlags hideFlags;
        public static readonly List<Object> Destroyed = new List<Object>();
        public static void Destroy(Object obj) { Destroyed.Add(obj); }
        public static void DontDestroyOnLoad(Object obj) { }
        public static Object Instantiate(Object obj)
        {
            var source = obj as GameModes.Horde.HordeLevelConfig;
            if (source == null) throw new Exception("Unsupported test clone");
            return new GameModes.Horde.HordeLevelConfig { m_targetHealth = source.m_targetHealth,
                m_targetRepairCostMax = source.m_targetRepairCostMax, m_waves = source.m_waves,
                m_targetRepairSpeed = source.m_targetRepairSpeed, m_targetRepairThreshold = source.m_targetRepairThreshold };
        }
        public static GameObject Instantiate(GameObject source, Transform parent, bool world)
        {
            var clone = new GameObject(source.name);
            clone.transform.parent = parent;
            parent.children.Add(clone.transform);
            clone.transform.localScale = source.transform.localScale;
            var original = source.GetComponent(typeof(GameModes.Horde.HordeEnemy)) as GameModes.Horde.HordeEnemy;
            if (original != null)
            {
                var enemy = clone.AddComponent<GameModes.Horde.HordeEnemy>();
                enemy.m_recipeCount = original.m_recipeCount;
                enemy.m_targetDamage = original.m_targetDamage;
                enemy.m_kitchenDamage = original.m_kitchenDamage;
                enemy.m_attackTargetFrequencySeconds = original.m_attackTargetFrequencySeconds;
                enemy.m_attackKitchenFrequencySeconds = original.m_attackKitchenFrequencySeconds;
            }
            return clone;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 localScale = Vector3.one;
        public readonly List<Transform> children = new List<Transform>();
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int i) { return children[i]; }
        public T[] GetComponents<T>() where T : Component { return gameObject.GetComponents<T>(); }
    }
    public class AssetBundle : Object
    {
        public GameObject bread;
        public T LoadAsset<T>(string path) where T : Object
        {
            return path.EndsWith("/unbread_a.prefab", StringComparison.Ordinal) ? bread as T : null;
        }
    }
    public class GameObject : Object
    {
        public Transform transform;
        public string tag;
        public bool activeSelf = true;
        public UnityEngine.SceneManagement.Scene scene;
        public readonly List<Component> components = new List<Component>();
        public GameObject(string value) { name = value; transform = new Transform { gameObject = this, name = value }; }
        public void SetActive(bool active) { activeSelf = active; }
        public Component GetComponent(Type type) { return components.Find(delegate(Component c) { return type.IsInstanceOfType(c); }); }
        public T AddComponent<T>() where T : Component, new() { var c = new T { gameObject = this }; components.Add(c); return c; }
        public T[] GetComponents<T>() where T : Component
        { return components.FindAll(delegate(Component c) { return c is T; }).ConvertAll<T>(delegate(Component c) { return (T)c; }).ToArray(); }
        public Component[] GetComponentsInChildren(Type type, bool inactive)
        {
            var result = new List<Component>();
            foreach (var c in components) if (type.IsInstanceOfType(c)) result.Add(c);
            foreach (var child in transform.children) result.AddRange(child.gameObject.GetComponentsInChildren(type, inactive));
            return result.ToArray();
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 one { get { return new Vector3 { x = 1, y = 1, z = 1 }; } }
        public static Vector3 operator *(Vector3 v, float scale) { return new Vector3 { x = v.x * scale, y = v.y * scale, z = v.z * scale }; }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
    }
    public static class Random
    {
        public static readonly Queue<int> Indices = new Queue<int>();
        public static int Range(int min, int max)
        {
            var value = Indices.Count == 0 ? min : Indices.Dequeue();
            if (value < min || value >= max) throw new InvalidOperationException("Random index outside requested menu");
            return value;
        }
    }
}
// Matches the real editor bridge's wrapper/child identity contract. Its presence
// must not cause any lookup or invocation on the non-editor runtime path.
public static class LayoutEditorHordeSuperPreview
{
    public static GameObject Wrapper, Child;
    public static Vector3 Original;
    public static int Calls;
    public static bool Throw;
    public static bool TryGetOriginalChildScale(GameObject wrapper, GameObject child, out Vector3 scale)
    {
        Calls++;
        if (Throw) throw new InvalidOperationException("Injected editor bridge failure");
        scale = Vector3.one;
        if (Wrapper != wrapper || Child != child) return false;
        scale = Original;
        return true;
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public List<GameObject> roots;
        public GameObject[] GetRootGameObjects() { return roots.ToArray(); }
        public static bool operator ==(Scene a, Scene b) { return ReferenceEquals(a.roots, b.roots); }
        public static bool operator !=(Scene a, Scene b) { return !(a == b); }
        public override bool Equals(object other) { return other is Scene && this == (Scene)other; }
        public override int GetHashCode() { return roots == null ? 0 : roots.GetHashCode(); }
    }
}
namespace HarmonyLib
{
    public enum HarmonyPatchType { All }
    public class HarmonyMethod
    {
        public HarmonyMethod(Type type, string name) { }
        public HarmonyMethod(MethodInfo method) { }
    }
    public class Harmony
    {
        public static int patches;
        public Harmony(string id) { }
        public void Patch(MethodInfo method, HarmonyMethod prefix, HarmonyMethod postfix = null) { patches++; }
        public void Unpatch(MethodInfo method, HarmonyPatchType type, string id) { patches--; }
    }
}
namespace LevelEditorStub
{
    public class SpecificPseudoPrefabTag : Component { public string prefabTag; }
    public class PseudoPrefabServingStationHordeStub : Component { }
}
namespace CustomStub
{
    internal static class StubLog
    {
        internal static bool Verbose;
        internal static readonly List<string> Warnings = new List<string>();
        internal static readonly List<string> Logs = new List<string>();
        internal static void Log(string message) { Logs.Add(message); }
        internal static void Dbg(string message) { }
        internal static void LogWarn(string message) { Warnings.Add(message); }
    }
    internal static class GameApi
    {
        internal static bool scanning;
        internal static bool synchronising;
        internal static AssetBundle HordeBundle;
        internal static AssetBundle GetAssetBundle(string name) { return name == "bundle297" ? HordeBundle : null; }
        internal static MethodInfo ScanEntitiesMethod = typeof(FakeMultiplayer).GetMethod("ScanEntities");
        internal static Type Find(string name)
        {
            var type = typeof(GameApi).Assembly.GetType(name);
            return type ?? typeof(GameApi).Assembly.GetType("GameModes.Horde." + name);
        }
        internal static bool IsEntityScanActive() { return scanning; }
        internal static bool IsSynchronisationActive() { return synchronising; }
    }
    public class FakeMultiplayer { public void ScanEntities(Action action) { } }
}
public class FakeSession { public FakeSettings LevelSettings { get; set; } }
public class FakeSettings { public FakeVariant SceneDirectoryVarientEntry; }
public class FakeVariant { public int PlayerCount; }
public static class TimeManager
{
    public static float Delta = 1f;
    public static float GetDeltaTime(GameObject go) { return Delta; }
    public static float GetDeltaTime(int layer) { return Delta; }
}
public class RepairInteractable
{
    public bool Suppressed = true;
    public void SetInteractionSuppressed(bool suppressed) { Suppressed = suppressed; }
}
// Explicitly dispatch production Harmony prefixes in managed tests. The fallback
// bodies mirror native target control flow; this does not claim detour coverage.
internal static class RepairHooks
{
    internal static bool Prefix(string name, Component target)
    {
        return (bool)typeof(CustomStub.HordeSuperRuntime).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { target });
    }
    internal static bool CanInteract(Component target, Func<bool> native)
    {
        var args = new object[] { target, false };
        var runNative = (bool)typeof(CustomStub.HordeSuperRuntime).GetMethod("FreeCanInteract", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, args);
        return runNative ? native() : (bool)args[1];
    }
}
public static class GameUtils
{
    public static int GetRequiredBitCount(int value)
    {
        var bits = 0;
        do { bits++; value >>= 1; } while (value > 0);
        return bits;
    }
    public static GameModes.Horde.HordeLevelConfig config;
    public static FakeSession session;
    public static Object GetLevelConfig() { return config; }
    public static FakeSession GetGameSession() { return session; }
}
public static class CoroutineUtils
{
    public static readonly List<float> Delays = new List<float>();
    public static IEnumerator TimerRoutine(float seconds, int layer) { Delays.Add(seconds); for (int i = 0; i < seconds; i++) yield return null; }
}
public class RecipeList { public Entry[] m_recipes; public class Entry { public string id; } }
public class SpawnableEntityCollection : Component
{
    public List<GameObject> m_spawnables = new List<GameObject>();
    public Dictionary<int, object> m_callbacks = new Dictionary<int, object>();
}
public static class NetworkUtils
{
    public sealed class Spawn { public GameObject target, prefab; public double time; public int recipeCountAtInitialisation; }
    public static readonly List<Spawn> Spawns = new List<Spawn>();
    public static double Now;
    public static void RegisterSpawnablePrefab(GameObject target, GameObject prefab)
    {
        var collection = target.GetComponent(typeof(SpawnableEntityCollection)) as SpawnableEntityCollection;
        if (collection == null) collection = target.AddComponent<SpawnableEntityCollection>();
        if (!collection.m_spawnables.Contains(prefab))
        { collection.m_callbacks.Add(collection.m_spawnables.Count, null); collection.m_spawnables.Add(prefab); }
    }
    public static GameObject ServerSpawnPrefab(GameObject target, GameObject prefab, Vector3 position, Quaternion rotation)
    {
        var collection = (SpawnableEntityCollection)target.GetComponent(typeof(SpawnableEntityCollection));
        if (collection == null || !collection.m_spawnables.Contains(prefab)) throw new Exception("Unregistered prefab");
        var spawned = new GameObject(prefab.name);
        spawned.transform.localScale = prefab.transform.localScale;
        var actual = spawned.AddComponent<GameModes.Horde.HordeEnemy>();
        var source = prefab.GetComponent(typeof(GameModes.Horde.HordeEnemy)) as GameModes.Horde.HordeEnemy;
        if (source != null) actual.m_recipeCount = source.m_recipeCount;
        Spawns.Add(new Spawn { target = target, prefab = prefab, time = Now, recipeCountAtInitialisation = actual.m_recipeCount });
        spawned.AddComponent<GameModes.Horde.ServerHordeEnemy>();
        return spawned;
    }
}
namespace GameModes.Horde
{
    public class HordeEnemy : Component
    {
        public int m_recipeCount = 1, m_targetDamage = 10, m_kitchenDamage = 7;
        public float m_attackTargetFrequencySeconds = 10, m_attackKitchenFrequencySeconds = 5;
    }
    public class HordeTarget : Component { public float m_targetRadius = 0.5f, m_spawnRadius = 0.5f; }
    public class HordeLevelConfig : Object
    {
        public int m_targetHealth = 100, m_targetRepairCostMax = 200;
        public float m_targetRepairSpeed = 0.5f, m_targetRepairThreshold = 10f;
        public HordeWavesData m_waves;
    }
    public struct HordeTargetMessage
    {
        public float m_health;
        public static void Health(ref HordeTargetMessage message, float health) { message.m_health = health; }
    }
    public struct HordeWavesData { public List<HordeWaveData> m_waves; }
    public struct HordeWaveData { public List<HordeSpawnData> m_spawns; public RecipeList m_recipes; public int m_intervalSeconds; }
    public struct HordeSpawnData { public GameObject m_prefab; public int m_spawnTimeSeconds; }
    public struct HordeFlowMessage
    {
        public string kind;
        public int index;
        public object value;
        public static void BeginWave(ref HordeFlowMessage m, int index, object score) { m.kind = "BeginWave"; m.index = index; }
        public static void EndWave(ref HordeFlowMessage m, int index, object score) { m.kind = "EndWave"; m.index = index; }
        public static void Spawn(ref HordeFlowMessage m, int index, GameObject enemy) { m.kind = "Spawn"; m.index = index; m.value = enemy; }
        public static void EntryAdded(ref HordeFlowMessage m, int index, RecipeList.Entry entry) { m.kind = "EntryAdded"; m.index = index; m.value = entry; }
    }
    public class ServerHordeEnemy : Component
    {
        public static bool FailSetup;
        public bool fed, despawned;
        public bool IsAlive { get { return !despawned; } }
        public void Setup(ServerHordeFlowController flow, ServerHordeTarget target)
        { if (FailSetup) throw new InvalidOperationException("Injected Setup failure"); }
    }
    public class ServerHordeTarget : Component
    {
        public object m_levelConfig;
        public int m_interactors;
        public float m_repairAmount;
        public RepairInteractable m_interactable = new RepairInteractable();
        public HordeTargetMessage m_message;
        public ServerHordeFlowController m_flowController = new ServerHordeFlowController();
        public ClientHordeTarget remote;
        public readonly List<HordeTargetMessage> Messages = new List<HordeTargetMessage>();
        public float Health { get; private set; }
        public float MaxHealth { get { return ((HordeLevelConfig)m_levelConfig).m_targetHealth; } }
        public void StartSynchronising(Component c) { }
        public Vector3 GenerateSpawnPosition(out Quaternion dir) { dir = Quaternion.identity; return Vector3.one; }
        private bool CanInteract() { return RepairHooks.CanInteract(this, delegate { return Health < MaxHealth && m_flowController.Money > 0; }); }
        public void Damage(float amount)
        {
            Health = Math.Max(Health - amount, 0);
            m_interactable.SetInteractionSuppressed(Health >= MaxHealth);
            HordeTargetMessage.Health(ref m_message, Health); SendServerEvent(m_message);
        }
        public void OnPlayerMoneyChanged(int money) { m_interactable.SetInteractionSuppressed(!CanInteract()); }
        public void OnBeginInteract(GameObject interacter, object dir)
        {
            if (!RepairHooks.Prefix("FreeBeginInteract", this)) return;
            if (Health < MaxHealth && m_flowController.Money > 0) m_interactors++;
        }
        public void OnEndInteract(GameObject interacter)
        {
            if (!RepairHooks.Prefix("FreeEndInteract", this)) return;
            if (m_interactors <= 0) return;
            m_interactors--;
            if (m_repairAmount > 0)
            {
                var amount = (int)Math.Ceiling(Math.Min(1, Math.Max(0, m_repairAmount / MaxHealth)) * ((HordeLevelConfig)m_levelConfig).m_targetRepairCostMax);
                if (m_flowController.SpendMoney(amount)) NativeCommit();
                m_repairAmount = 0;
            }
        }
        public void UpdateSynchronising()
        {
            if (!RepairHooks.Prefix("FreeUpdate", this)) return;
            if (m_interactors <= 0 || !(Health < MaxHealth)) return;
            var config = (HordeLevelConfig)m_levelConfig;
            m_repairAmount += config.m_targetRepairSpeed * m_interactors * TimeManager.GetDeltaTime(gameObject);
            if (m_repairAmount >= config.m_targetRepairThreshold)
            {
                var cost = Math.Min(1, Math.Max(0, m_repairAmount / MaxHealth)) * config.m_targetRepairCostMax;
                if (m_flowController.SpendMoney(cost < 1 ? 1 : (int)cost)) NativeCommit();
                m_repairAmount = 0;
            }
        }
        private void NativeCommit()
        {
            Health = Math.Min(Health + m_repairAmount, MaxHealth);
            m_interactable.SetInteractionSuppressed(!CanInteract());
            HordeTargetMessage.Health(ref m_message, Health); SendServerEvent(m_message);
        }
        public void SendServerEvent(object message)
        {
            var health = (HordeTargetMessage)message;
            Messages.Add(health);
            if (remote != null) remote.ApplyServerEvent(health);
        }
    }
    public class ClientHordeTarget : Component
    {
        public object m_levelConfig;
        public RepairInteractable m_interactable = new RepairInteractable();
        public int Money;
        public int damagedEvents;
        public float Health { get; private set; }
        public float MaxHealth { get { return ((HordeLevelConfig)m_levelConfig).m_targetHealth; } }
        public void StartSynchronising(Component c) { }
        private bool CanInteract() { return RepairHooks.CanInteract(this, delegate { return Health < MaxHealth && Money > 0; }); }
        public void OnPlayerMoneyChanged(int money) { Money = money; m_interactable.SetInteractionSuppressed(!CanInteract()); }
        public void ApplyServerEvent(HordeTargetMessage message)
        {
            Health = message.m_health;
            m_interactable.SetInteractionSuppressed(!CanInteract());
            damagedEvents++;
        }
    }
    public class ClientHordeFlowController : Component { public void StartSynchronising(Component c) { } }
    public class ServerHordeFlowController : Component
    {
        public ServerHordeTarget[] m_targets;
        public ServerHordeEnemy[] m_enemies;
        public RecipeList.Entry[] m_entries;
        public double m_waveTime;
        public int m_waveIndex, m_flowLayerId;
        public object m_score = new object();
        public int Money, Spent, SpendCalls;
        public bool SpendMoney(int amount)
        {
            SpendCalls++;
            if (Money < amount) return false;
            Money -= amount; Spent += amount; return true;
        }
        public HordeFlowMessage m_message;
        public readonly List<HordeFlowMessage> Messages = new List<HordeFlowMessage>();
        public void StartSynchronising(Component c) { }
        private IEnumerator RunWaves(HordeWavesData waves, float delay) { yield break; }
        public void RemoveDead() { for (int i = 0; i < m_enemies.Length; i++) if (m_enemies[i] != null && !m_enemies[i].IsAlive) m_enemies[i] = null; }
        public bool AnyAlive() { foreach (var enemy in m_enemies) if (enemy != null && enemy.IsAlive) return true; return false; }
        public void SendServerEvent(object message) { Messages.Add((HordeFlowMessage)message); }
    }
}
