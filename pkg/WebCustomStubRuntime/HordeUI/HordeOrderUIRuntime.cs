using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LevelEditorStub;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CustomStub
{
    internal static class HordeOrderUIRuntime
    {
        internal const string TagPrefix = "HordeOrderUI|";
        private const string PatchId = "oc2.customstub.hordeorderui";
        private static readonly HashSet<GameObject> Wrappers = new HashSet<GameObject>();
        private static readonly List<HordeOrderUILayout> Layouts = new List<HordeOrderUILayout>();
        private static Harmony s_harmony;
        private static MethodInfo s_setup;
        private static bool s_warned;
        private static bool s_sceneRegistered;
        private static Scene s_registeredScene;

        internal static void RegisterScene(Scene scene)
        {
            if (s_sceneRegistered && s_registeredScene == scene) return;
            s_registeredScene = scene;
            s_sceneRegistered = true;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var tag in root.GetComponentsInChildren<SpecificPseudoPrefabTag>(true))
                    if (tag != null && tag.prefabTag != null && tag.prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal))
                        RegisterFromTag(tag.gameObject);
        }

        internal static void RegisterFromTag(GameObject wrapper)
        {
            if (wrapper == null) return;
            Wrappers.Add(wrapper);
            if (s_harmony != null) return;
            try
            {
                var type = GameApi.Find("GameModes.Horde.HordeOrderUIController");
                if (type == null) throw new MissingMemberException("HordeOrderUIController");
                s_setup = type.GetMethod("Setup", BindingFlags.Public | BindingFlags.Instance);
                if (s_setup == null) throw new MissingMethodException(type.FullName, "Setup");
                var postfix = typeof(HordeOrderUIRuntime).GetMethod("AfterSetup", BindingFlags.NonPublic | BindingFlags.Static);
                var harmony = new Harmony(PatchId);
                harmony.Patch(s_setup, null, new HarmonyMethod(postfix));
                s_harmony = harmony;
            }
            catch (Exception ex)
            {
                WarnOnce("Could not install menu layout", ex);
            }
        }

        private static void AfterSetup(object __instance, Transform __0)
        {
            if (Wrappers.Count == 0 || __0 == null) return;
            HordeOrderUILayout layout = null;
            try
            {
                if (!IsMarked(__0)) return;
                var controller = __instance as Component;
                if (controller == null) return;
                layout = controller.GetComponent<HordeOrderUILayout>();
                if (layout == null) layout = controller.gameObject.AddComponent<HordeOrderUILayout>();
                layout.Initialize(controller, __0);
                if (!Layouts.Contains(layout)) Layouts.Add(layout);
            }
            catch (Exception ex)
            {
                if (layout != null)
                {
                    layout.Release();
                    UnityEngine.Object.Destroy(layout);
                }
                WarnOnce("Could not prepare menu layout", ex);
            }
        }

        private static bool IsMarked(Transform follow)
        {
            for (var current = follow; current != null; current = current.parent)
            {
                if (Wrappers.Contains(current.gameObject)) return true;
                foreach (var tag in current.GetComponents<SpecificPseudoPrefabTag>())
                    if (tag != null && tag.prefabTag != null && tag.prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal))
                        return true;
            }
            return false;
        }

        internal static void Forget(HordeOrderUILayout layout)
        {
            Layouts.Remove(layout);
        }

        internal static void WarnOnce(string message, Exception exception)
        {
            if (s_warned) return;
            s_warned = true;
            StubLog.LogWarn("[HordeOrderUI] " + message + ". " + exception.Message);
        }

        internal static void OnSceneChanged()
        {
            foreach (var layout in Layouts.ToArray())
                if (layout != null)
                {
                    layout.Release();
                    UnityEngine.Object.Destroy(layout);
                }
            Layouts.Clear();
            Wrappers.Clear();
            s_sceneRegistered = false;
            if (s_harmony != null && s_setup != null)
            {
                try { s_harmony.Unpatch(s_setup, HarmonyPatchType.Postfix, PatchId); }
                catch (Exception ex) { WarnOnce("Could not remove menu layout hook", ex); }
            }
            s_harmony = null;
            s_setup = null;
            s_warned = false;
        }
    }
}
