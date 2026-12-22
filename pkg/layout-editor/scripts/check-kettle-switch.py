#!/usr/bin/env python3
"""Exercise the production Kettle switch lifecycle and SFX routing with Unity doubles."""
from pathlib import Path
import argparse
import os
import subprocess
from tempfile import TemporaryDirectory
from xml.sax.saxutils import escape, quoteattr


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Assets/WebCustomStubRuntime/Kettle/Kettle.cs"

DOUBLES = r'''
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        internal bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.destroyed = true;
            var go = value as GameObject;
            if (ReferenceEquals(go, null)) return;
            foreach (var component in go.components) component.destroyed = true;
            foreach (var child in go.children) Destroy(child);
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public Component GetComponent(string type) { return gameObject.GetComponent(type); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        { return gameObject.GetComponentsInChildren<T>(includeInactive); }
    }

    public class Behaviour : Component { public bool enabled = true; }
    public class Coroutine { internal IEnumerator routine; internal float wait; }
    public class MonoBehaviour : Behaviour
    {
        readonly List<Coroutine> routines = new List<Coroutine>();
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            var coroutine = new Coroutine { routine = routine };
            if (Advance(coroutine)) routines.Add(coroutine);
            return coroutine;
        }
        public void StopAllCoroutines() { routines.Clear(); }
        static bool Advance(Coroutine coroutine)
        {
            if (!coroutine.routine.MoveNext()) return false;
            var wait = coroutine.routine.Current as WaitForSeconds;
            coroutine.wait = wait != null ? wait.seconds : 0f;
            return true;
        }
        public void Tick()
        {
            for (int index = routines.Count - 1; index >= 0; index--)
            {
                var coroutine = routines[index];
                coroutine.wait -= Time.deltaTime;
                if (coroutine.wait <= 0f && !Advance(coroutine)) routines.RemoveAt(index);
            }
        }
    }

    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        internal readonly List<GameObject> children = new List<GameObject>();
        public readonly Transform transform;
        public int subtreeScans;
        public GameObject(string objectName)
        {
            name = objectName;
            transform = AddComponent<Transform>();
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this, name = name };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (var component in components)
                if (component != null && component is T) return (T)component;
            return null;
        }
        public Component GetComponent(string type)
        {
            foreach (var component in components)
                if (component != null && component.GetType().Name == type) return component;
            return null;
        }
        public Component[] GetComponentsInChildren(Type type, bool includeInactive)
        {
            subtreeScans++;
            var result = new List<Component>();
            Collect(type, result);
            return result.ToArray();
        }
        void Collect(Type type, List<Component> result)
        {
            if (destroyed) return;
            foreach (var component in components)
                if (component != null && type.IsInstanceOfType(component)) result.Add(component);
            foreach (var child in children) child.Collect(type, result);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            var result = new List<T>();
            foreach (var component in GetComponentsInChildren(typeof(T), includeInactive))
                result.Add((T)component);
            return result.ToArray();
        }
        public void AddChild(GameObject child) { children.Add(child); }
    }

    public class Transform : Component { }
    public struct Vector3 { public Vector3(float x, float y, float z) { } }
    public class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float duration) { seconds = duration; }
    }
    public static class Time { public static float time, deltaTime, unscaledDeltaTime, realtimeSinceStartup; }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
    }
    public class Animator : Behaviour
    {
        public float speed;
        public readonly List<string> triggers = new List<string>();
        public void SetTrigger(string trigger) { triggers.Add(trigger); }
    }
    public class AudioSource : Behaviour
    {
        public bool isPlaying;
        public float volume = 0.8f;
        public Audio.AudioMixerGroup outputAudioMixerGroup;
        public Audio.AudioMixerGroup groupAtPlay;
        public int plays;
        public float Output { get { return volume * (outputAudioMixerGroup == null ? 1f : outputAudioMixerGroup.gain); } }
        public void Play() { groupAtPlay = outputAudioMixerGroup; plays++; isPlaying = true; }
    }
}

namespace UnityEngine.Audio
{
    public class AudioMixerGroup : UnityEngine.Object { public float gain = 1f; }
    public class AudioMixer : UnityEngine.Object
    {
        public AudioMixerGroup sfx = new AudioMixerGroup();
        public AudioMixerGroup[] FindMatchingGroups(string name)
        { return name == "SFX" && sfx != null ? new[] { sfx } : new AudioMixerGroup[0]; }
    }
}

public class AudioManager : UnityEngine.Component
{
    public UnityEngine.Audio.AudioMixer m_audioMixer = new UnityEngine.Audio.AudioMixer();
}

namespace LevelEditorStub { public class PseudoPrefabSO : UnityEngine.Object { } }
public class FakeDisable : UnityEngine.Component
{
    public UnityEngine.Behaviour m_script;
    public string m_enableTrigger = "Reset";
}

namespace CustomStub
{
    internal static class StubLog
    {
        public static readonly List<string> warnings = new List<string>();
        public static void Dbg(string text) { }
        public static void Log(string text) { }
        public static void LogWarn(string text) { warnings.Add(text); }
    }
    internal static class GameApi
    {
        internal static AudioManager audioManager;
        public static AudioManager RequestAudioManager() { return audioManager; }
        internal static MethodInfo RequestAudioManagerMethod = typeof(GameApi).GetMethod("RequestAudioManager");
        internal static FieldInfo AudioMixerField = typeof(AudioManager).GetField("m_audioMixer");
        internal static T Safe<T>(Func<T> f) where T : class
        { try { return f(); } catch (Exception) { return null; } }
        internal static Type TriggerDisableType = typeof(FakeDisable);
        internal static FieldInfo DisableScriptField = typeof(FakeDisable).GetField("m_script");
        internal static FieldInfo DisableEnableTriggerField = typeof(FakeDisable).GetField("m_enableTrigger");
        internal static FieldInfo TriggerTimerCookingUiField = null;
        internal static MethodInfo SendTriggerMethod = null, InstantiateUIControllerMethod = null;
        internal static bool server = true;
        internal static int resets;
        internal static bool deferTriggers;
        internal static bool holdQueuedResets;
        static readonly Queue<FakeDisable> queuedResets = new Queue<FakeDisable>();
        internal static bool IsServerMachine() { return server; }
        internal static UnityEngine.GameObject LoadPseudoPrefabObject(LevelEditorStub.PseudoPrefabSO source)
        { return null; }
        internal static void SendTrigger(UnityEngine.GameObject target, string trigger)
        {
            var disable = target.GetComponent<FakeDisable>();
            if (disable != null && trigger == disable.m_enableTrigger)
            {
                resets++;
                if (deferTriggers) queuedResets.Enqueue(disable);
                else disable.m_script.enabled = true;
            }
        }
        internal static void ApplyQueuedResets()
        {
            while (queuedResets.Count > 0)
            {
                var disable = queuedResets.Dequeue();
                if (disable != null && disable.m_script != null) disable.m_script.enabled = true;
            }
        }
        internal static void ClearQueuedResets() { queuedResets.Clear(); }
    }
}
'''

CHECKS = r'''
using System;
using System.Collections.Generic;
using System.Reflection;

public static class Program
{
    static int checks;
    static readonly List<CustomStub.Kettle> running = new List<CustomStub.Kettle>();
    static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }
    static void Invoke(CustomStub.Kettle kettle, string method, params object[] args)
    {
        typeof(CustomStub.Kettle).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(kettle, args);
    }
    static string State(CustomStub.Kettle kettle)
    {
        return typeof(CustomStub.Kettle).GetField("m_state", BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(kettle).ToString();
    }
    static void Frames(float seconds)
    {
        int count = (int)Math.Ceiling(seconds / 0.05f);
        for (int index = 0; index < count; index++)
        {
            UnityEngine.Time.deltaTime = 0.05f;
            UnityEngine.Time.unscaledDeltaTime = 0.05f;
            UnityEngine.Time.time += 0.05f;
            UnityEngine.Time.realtimeSinceStartup += 0.05f;
            if (!CustomStub.GameApi.holdQueuedResets) CustomStub.GameApi.ApplyQueuedResets();
            foreach (var kettle in running) kettle.Tick();
        }
    }
    static void Reset()
    {
        foreach (var kettle in running) Invoke(kettle, "OnDisable");
        running.Clear();
        CustomStub.GameApi.audioManager = null;
        CustomStub.GameApi.resets = 0;
        CustomStub.GameApi.server = true;
        CustomStub.GameApi.deferTriggers = false;
        CustomStub.GameApi.holdQueuedResets = false;
        CustomStub.GameApi.ClearQueuedResets();
        CustomStub.StubLog.warnings.Clear();
    }
    static FakeDisable Button(UnityEngine.GameObject root, bool enabled)
    {
        var child = new UnityEngine.GameObject("Switch child");
        root.AddChild(child);
        var script = child.AddComponent<UnityEngine.Behaviour>();
        script.enabled = enabled;
        var disable = child.AddComponent<FakeDisable>();
        disable.m_script = script;
        return disable;
    }
    static CustomStub.Kettle Kettle(UnityEngine.GameObject root, params UnityEngine.AudioSource[] sounds)
    {
        var go = new UnityEngine.GameObject("Kettle");
        foreach (var sound in sounds) go.AddChild(sound.gameObject);
        go.AddComponent<UnityEngine.Animator>();
        var kettle = go.AddComponent<CustomStub.Kettle>();
        kettle.m_switch = root;
        running.Add(kettle);
        Invoke(kettle, "OnEnable");
        return kettle;
    }
    static int HeatingCount(CustomStub.Kettle kettle)
    {
        return kettle.GetComponent<UnityEngine.Animator>().triggers.FindAll(
            delegate(string trigger) { return trigger == "StartHeating"; }).Count;
    }
    static void MixerRouting()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var boil = new UnityEngine.GameObject("SFX_Boil").AddComponent<UnityEngine.AudioSource>();
        var pour = new UnityEngine.GameObject("SFX_Pour").AddComponent<UnityEngine.AudioSource>();
        var kettle = Kettle(root, boil, pour);
        var manager = CustomStub.GameApi.audioManager = new AudioManager();
        var sfx = manager.m_audioMixer.sfx;
        button.m_script.enabled = false;
        Frames(0.1f);
        Check(boil.groupAtPlay == sfx && boil.Output == 0.8f, "boiling starts on the game's SFX group");
        Invoke(kettle, "AudioTrigger", "DLC_100_Kettle_Boil");
        Check(boil.plays == 1, "animation does not restart boiling audio");
        sfx.gain = 0.5f;
        Check(boil.Output == 0.4f && boil.volume == 0.8f, "live SFX gain applies once without changing source volume");
        Frames(5.1f);
        sfx.gain = 0f;
        kettle.OnServerFilled();
        Check(pour.groupAtPlay == sfx && pour.Output == 0f && boil.Output == 0f, "mute covers both sounds");
        sfx.gain = 1f;
        Check(pour.Output == 0.8f, "unmute restores the authored level");
    }
    static void MixerUnavailable()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        Button(root, false);
        var boil = new UnityEngine.GameObject("SFX_Boil").AddComponent<UnityEngine.AudioSource>();
        var kettle = Kettle(root, boil);
        Check(State(kettle) == "Loading" && boil.plays == 0, "missing manager never causes unmixed playback");
        var manager = CustomStub.GameApi.audioManager = new AudioManager();
        manager.m_audioMixer.sfx = null;
        Invoke(kettle, "AudioTrigger", "DLC_100_Kettle_Boil");
        Check(boil.plays == 0, "empty SFX group lookup remains silent");
        var group = manager.m_audioMixer.sfx = new UnityEngine.Audio.AudioMixerGroup();
        Invoke(kettle, "AudioTrigger", "DLC_100_Kettle_Boil");
        Check(boil.groupAtPlay == group && boil.plays == 1, "animation retries when SFX becomes available");
        Frames(5.1f);
        Check(kettle.AllowFill, "audio setup does not interrupt heating");
    }
    static void NormalPressAndFill()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        Frames(0.2f);
        Check(State(kettle) == "Inactive" && !kettle.AllowFill, "cold kettle waits for the first press");
        button.m_script.enabled = false;
        Frames(0.1f);
        Check(State(kettle) == "Loading" && !kettle.AllowFill, "first press starts heating");
        Frames(4.5f);
        Check(State(kettle) == "Loading", "five-second heating does not finish early");
        Frames(0.6f);
        Check(kettle.AllowFill, "heated kettle permits filling");
        kettle.OnServerFilled();
        Check(State(kettle) == "Inactive" && button.m_script.enabled, "fill cools kettle and resets its switch");
        Check(CustomStub.GameApi.resets == 1, "fill sends one reset");
        kettle.OnServerFilled();
        Check(CustomStub.GameApi.resets == 1, "duplicate fill callback leaves reset count unchanged");
    }
    static void AlreadyPressedBinding()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        Button(root, false);
        var kettle = Kettle(root);
        Frames(0.3f);
        Check(State(kettle) == "Loading", "initial binding catches a press that has already disabled the switch");
        Frames(5.2f);
        Check(kettle.AllowFill && HeatingCount(kettle) == 1, "held switch starts exactly one heating cycle");
    }
    static void RebuiltBeforePress()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var preview = Button(root, true);
        var kettle = Kettle(root);
        UnityEngine.Object.Destroy(preview.gameObject);
        var live = Button(root, true);
        Frames(0.4f);
        live.m_script.enabled = false;
        Frames(0.1f);
        Check(State(kettle) == "Loading", "destroyed preview child is replaced by the live switch listener");
        Frames(5.2f);
        Check(kettle.AllowFill, "rebound switch finishes heating");
    }
    static void RebuiltDuringHeating()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(0.5f);
        UnityEngine.Object.Destroy(button.gameObject);
        Frames(5.2f);
        Check(kettle.AllowFill, "heating continues while the switch child is absent");
        var replacement = Button(root, false);
        Frames(0.4f);
        Check(kettle.AllowFill && HeatingCount(kettle) == 1, "rebinding a pressed switch preserves hot water");
        kettle.OnServerFilled();
        Check(replacement.m_script.enabled && CustomStub.GameApi.resets == 1,
            "filling resets the replacement switch child");
    }
    static void DelayedBindingAndEnable()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var kettle = Kettle(root);
        Frames(1f);
        Check(State(kettle) == "Inactive", "missing child waits for binding");
        Check(root.subtreeScans <= 7, "missing-child search is throttled");
        var button = Button(root, false);
        Frames(0.4f);
        Check(State(kettle) == "Loading", "late-created pressed child starts heating");
        Invoke(kettle, "OnDisable");
        UnityEngine.Object.Destroy(button.gameObject);
        var replacement = Button(root, false);
        Invoke(kettle, "OnEnable");
        Frames(5.3f);
        Check(kettle.AllowFill && HeatingCount(kettle) == 1, "disable and reenable rebind without restarting heating");
        kettle.OnServerFilled();
        Check(replacement.m_script.enabled, "reenabled kettle resets the current switch");
    }
    static void FillWhileSwitchAbsent()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        UnityEngine.Object.Destroy(button.gameObject);
        Frames(0.3f);
        kettle.OnServerFilled();
        Check(State(kettle) == "Inactive", "hot kettle can be filled while its switch child is absent");
        var replacement = Button(root, false);
        Frames(0.4f);
        Check(replacement.m_script.enabled && CustomStub.GameApi.resets == 1,
            "deferred fill reset reaches the rebuilt switch child");
        Check(State(kettle) == "Inactive" && HeatingCount(kettle) == 1,
            "deferred reset does not start a second heating cycle");
    }
    static void ReenabledAfterReplacement()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        Invoke(kettle, "OnDisable");
        UnityEngine.Object.Destroy(button.gameObject);
        var replacement = Button(root, true);
        Invoke(kettle, "OnEnable");
        Frames(0.4f);
        replacement.m_script.enabled = false;
        Frames(0.1f);
        Check(State(kettle) == "Loading", "reenabling a cold kettle replaces its stale switch cache");
        Frames(5.3f);
        kettle.OnServerFilled();
        Check(replacement.m_script.enabled && CustomStub.GameApi.resets == 1,
            "reenabled cold kettle fills and resets normally");
    }
    static void SharedSwitch() { CheckSharedSwitch(false); }
    static void SharedSwitchAsync() { CheckSharedSwitch(true); }
    static void CheckSharedSwitch(bool deferred)
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        CustomStub.GameApi.deferTriggers = deferred;
        var kettles = new CustomStub.Kettle[4];
        for (int index = 0; index < kettles.Length; index++) kettles[index] = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        foreach (var kettle in kettles) Check(kettle.AllowFill, "one press heats all four linked kettles");
        kettles[0].OnServerFilled();
        Check(CustomStub.GameApi.resets == 1, "first filled kettle sends one shared-switch reset");
        Check(button.m_script.enabled != deferred, "reset delivery follows the configured network delay");
        Frames(0.1f);
        Check(button.m_script.enabled && State(kettles[0]) == "Inactive",
            "reset delivery restores shared switch while the filled kettle remains cold");
        button.m_script.enabled = false;
        Frames(0.1f);
        Check(State(kettles[0]) == "Loading", "second press reheats the emptied kettle");
        for (int index = 1; index < kettles.Length; index++)
            Check(kettles[index].AllowFill && HeatingCount(kettles[index]) == 1,
                "second press preserves water in the remaining hot kettles");
        CustomStub.GameApi.server = false;
        kettles[1].OnClientFillMessage();
        Check(State(kettles[1]) == "Inactive" && CustomStub.GameApi.resets == 1,
            "client fill applies cooling without a server reset");
    }
    static void RebuiltClientAwaitsServerReset()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        CustomStub.GameApi.server = false;
        kettle.OnClientFillMessage();
        UnityEngine.Object.Destroy(button.gameObject);
        var replacement = Button(root, true);
        replacement.m_script.enabled = false;
        Frames(0.4f);
        Check(State(kettle) == "Inactive" && HeatingCount(kettle) == 1,
            "cold client kettle waits for server reset while its rebuilt switch remains disabled");
        Check(CustomStub.GameApi.resets == 0, "client leaves reset delivery to the server");
        replacement.m_script.enabled = true;
        Frames(0.1f);
        replacement.m_script.enabled = false;
        Frames(0.1f);
        Check(State(kettle) == "Loading" && HeatingCount(kettle) == 2,
            "client starts its second heating cycle after observing reset and a new press");
    }
    static void RebuildDuringQueuedReset()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        CustomStub.GameApi.deferTriggers = true;
        kettle.OnServerFilled();
        UnityEngine.Object.Destroy(button.gameObject);
        var replacement = Button(root, false);
        Frames(0.4f);
        Check(replacement.m_script.enabled && State(kettle) == "Inactive",
            "an unacknowledged reset is delivered to a replacement child before accepting another press");
        Check(CustomStub.GameApi.resets == 2 && HeatingCount(kettle) == 1,
            "lost reset is resent once without reheating");
    }
    static void RebuildAfterUnobservedReset()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        CustomStub.GameApi.deferTriggers = true;
        kettle.OnServerFilled();
        CustomStub.GameApi.ApplyQueuedResets();
        UnityEngine.Object.Destroy(button.gameObject);
        var replacement = Button(root, true);
        replacement.m_script.enabled = false;
        Frames(0.4f);
        // Reset and the next press can both occur between polling frames. Without an
        // observed enabled state, the retained reset request restores the new child.
        Check(State(kettle) == "Inactive" && replacement.m_script.enabled,
            "unobserved reset across replacement preserves cooling until reset is confirmed");
        Check(CustomStub.GameApi.resets == 2 && HeatingCount(kettle) == 1,
            "replacement receives a single reset when the old acknowledgement was not observed");
    }
    static void RebuildAfterConfirmedReset()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        CustomStub.GameApi.deferTriggers = true;
        kettle.OnServerFilled();
        Frames(0.1f);
        UnityEngine.Object.Destroy(button.gameObject);
        var replacement = Button(root, true);
        replacement.m_script.enabled = false;
        Frames(0.4f);
        Check(State(kettle) == "Loading" && HeatingCount(kettle) == 2,
            "first binding to an already-pressed replacement catches the second heating cycle after confirmed reset");
    }
    static void DelayedResetIsSentOnce()
    {
        Reset();
        var root = new UnityEngine.GameObject("Switch");
        var button = Button(root, true);
        var kettle = Kettle(root);
        button.m_script.enabled = false;
        Frames(5.3f);
        CustomStub.GameApi.deferTriggers = true;
        CustomStub.GameApi.holdQueuedResets = true;
        kettle.OnServerFilled();
        Frames(0.8f);
        Check(CustomStub.GameApi.resets == 1 && !button.m_script.enabled,
            "waiting for a delayed acknowledgement sends one reset per switch instance");
        Check(State(kettle) == "Inactive" && HeatingCount(kettle) == 1,
            "pending reset keeps a filled kettle cold across multiple polling frames");
        CustomStub.GameApi.holdQueuedResets = false;
        Frames(0.1f);
        Check(button.m_script.enabled && CustomStub.GameApi.resets == 1,
            "delayed reset acknowledgement restores the switch without another send");
    }
    public static void Main()
    {
        var failures = new List<string>();
        var cases = new Action[] { MixerRouting, MixerUnavailable, NormalPressAndFill, AlreadyPressedBinding, RebuiltBeforePress,
            RebuiltDuringHeating, DelayedBindingAndEnable, FillWhileSwitchAbsent,
            ReenabledAfterReplacement, SharedSwitch, SharedSwitchAsync, RebuiltClientAwaitsServerReset,
            RebuildDuringQueuedReset, RebuildAfterUnobservedReset, RebuildAfterConfirmedReset,
            DelayedResetIsSentOnce };
        foreach (var test in cases)
        {
            try
            {
                test();
                foreach (string warning in CustomStub.StubLog.warnings)
                    Check(warning.IndexOf("协程异常") < 0, "coroutine remains alive without exceptions");
            }
            catch (Exception error) { failures.Add(test.Method.Name + ": " + error.Message); }
        }
        Reset();
        if (failures.Count > 0) throw new Exception(string.Join("\n", failures.ToArray()));
        Console.WriteLine("PASS Kettle switch lifecycle and SFX routing, " + checks + " assertions (production C#4 source)");
    }
}
'''


def compile_runtime(directory, unity, env):
    framework_root = Path(os.environ.get("NUGET_PACKAGES", str(Path.home() / ".nuget/packages")))
    frameworks = sorted(framework_root.glob(
        "microsoft.netframework.referenceassemblies.net35/*/build/.NETFramework/v3.5"))
    assert frameworks, "Cached net35 reference assemblies are required for --net35"
    runtime = ROOT / "Assets/WebCustomStubRuntime"
    sources = [source for source in runtime.rglob("*.cs")
               if all(not part.endswith("~") for part in source.relative_to(runtime).parts)]
    references = list((unity / "UnityEngine").glob("*.dll"))
    references += list((unity.parent / "UnityExtensions/Unity/GUISystem").glob("UnityEngine.UI.dll"))
    references += [ROOT / "Library/ScriptAssemblies/LevelEditorStub.dll", ROOT / "Assets/Plugins/0Harmony.dll"]
    assert len(references) > 4 and all(reference.is_file() for reference in references), "Missing Unity/host DLLs"
    project = directory / "Runtime.csproj"
    project.write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net35</TargetFramework>'
        '<LangVersion>4</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems>'
        '<AutomaticallyUseReferenceAssemblyPackages>false</AutomaticallyUseReferenceAssemblyPackages>'
        '<FrameworkPathOverride>' + escape(str(frameworks[-1])) + '</FrameworkPathOverride>'
        '<GenerateAssemblyInfo>false</GenerateAssemblyInfo><EnableNETAnalyzers>false</EnableNETAnalyzers>'
        '<NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>'
        + ''.join('<Compile Include=' + quoteattr(str(source)) + ' />' for source in sources)
        + ''.join('<Reference Include=' + quoteattr(str(reference)) + ' />' for reference in references)
        + '</ItemGroup></Project>', encoding="utf-8")
    result = subprocess.run(["dotnet", "build", str(project), "-v:quiet"],
                            cwd=directory, env=env, capture_output=True, text=True, timeout=120)
    if result.returncode:
        print(result.stdout + result.stderr, flush=True)
        result.check_returncode()
    warnings = {line.split(" [", 1)[0] for line in result.stdout.splitlines() if ": warning " in line}
    print("PASS full runtime C#4/net35, " + str(len(sources)) + " sources, "
          + str(len(warnings)) + " distinct warnings", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--net35", action="store_true", help="also compile the full production runtime")
    parser.add_argument("--unity-managed", type=Path, default=Path(
        "/Applications/Unity/Hub/Editor/2017.4.8f1/Unity.app/Contents/Managed"))
    args = parser.parse_args()
    with TemporaryDirectory(prefix="oc2-kettle-switch-") as temp:
        directory = Path(temp)
        (directory / "Doubles.cs").write_text(DOUBLES, encoding="utf-8")
        (directory / "Program.cs").write_text(CHECKS, encoding="utf-8")
        (directory / "NuGet.Config").write_text(
            '<configuration><packageSources><clear /></packageSources></configuration>', encoding="utf-8")
        project = directory / "Checks.csproj"
        project.write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>'
            '<LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo>'
            '<EnableNETAnalyzers>false</EnableNETAnalyzers><NuGetAudit>false</NuGetAudit>'
            '</PropertyGroup><ItemGroup><Compile Include=' + quoteattr(str(SOURCE)) + ' />'
            '</ItemGroup></Project>', encoding="utf-8")
        env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
        subprocess.run(["dotnet", "run", "--project", str(project), "-v:quiet"],
                       cwd=directory, env=env, check=True, timeout=90)
        if args.net35:
            compile_runtime(directory, args.unity_managed, env)


if __name__ == "__main__":
    main()
