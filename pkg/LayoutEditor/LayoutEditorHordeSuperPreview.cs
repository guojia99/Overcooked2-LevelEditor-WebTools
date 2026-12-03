using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LevelEditor;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Edit-only geometry for HordeSuperDoor|. Native radii are never changed.</summary>
[InitializeOnLoad]
public static class LayoutEditorHordeSuperPreview
{
    private sealed class Preview
    {
        public GameObject child;
        public Vector3 originalScale;
    }

    private static readonly Dictionary<GameObject, Preview> Previews = new Dictionary<GameObject, Preview>();

    static LayoutEditorHordeSuperPreview()
    {
        try
        {
            var target = typeof(PseudoPrefab).GetMethod("ResetChild", BindingFlags.Public | BindingFlags.Instance);
            var postfix = typeof(LayoutEditorHordeSuperPreview).GetMethod("AfterResetChild", BindingFlags.NonPublic | BindingFlags.Static);
            new Harmony("oc2.layouteditor.hordesuperpreview").Patch(target, postfix: new HarmonyMethod(postfix));
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[HordeSuperPreview] ResetChild patch failed: " + ex.Message);
        }
        LayoutEditorDispenserIconFix.AfterRandomCrateSync += Sync;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += RestoreAll;
        EditorApplication.delayCall += Sync;
    }

    private static void AfterResetChild(PseudoPrefab __instance)
    {
        Apply(__instance);
    }

    internal static void Apply(PseudoPrefab pseudo)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || LayoutEditorPseudoReload.ExportBuildInProgress
            || pseudo == null || EditorUtility.IsPersistent(pseudo)) return;
        var child = pseudo.childGameObject;
        if (child == null || child.transform.parent != pseudo.transform) return;
        bool marked = false;
        foreach (var tag in pseudo.GetComponents<SpecificPseudoPrefabTag>())
            if (tag != null && !string.IsNullOrEmpty(tag.prefabTag)
                && tag.prefabTag.StartsWith("HordeSuperDoor|", StringComparison.Ordinal)) marked = true;
        Preview previous;
        if (!marked)
        {
            if (Previews.TryGetValue(pseudo.gameObject, out previous))
            {
                if (previous.child != null) previous.child.transform.localScale = previous.originalScale;
                Previews.Remove(pseudo.gameObject);
            }
            return;
        }
        if (!Previews.TryGetValue(pseudo.gameObject, out previous) || previous.child != child)
        {
            previous = new Preview { child = child, originalScale = child.transform.localScale };
            Previews[pseudo.gameObject] = previous;
        }
        child.transform.localScale = previous.originalScale * 2f;
    }

    // Optional reflection bridge for runtime: use this baseline instead of an already
    // doubled preview scale. Radii remain native, so runtime must still capture them as-is.
    public static bool TryGetOriginalChildScale(GameObject wrapper, GameObject child, out Vector3 scale)
    {
        Preview preview;
        if (wrapper != null && child != null && Previews.TryGetValue(wrapper, out preview) && preview.child == child)
        {
            scale = preview.originalScale;
            return true;
        }
        scale = Vector3.one;
        return false;
    }

    private static void Sync()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || LayoutEditorPseudoReload.ExportBuildInProgress) return;
        var stale = new List<GameObject>();
        foreach (var pair in Previews)
            if (pair.Key == null || pair.Value.child == null) stale.Add(pair.Key);
        foreach (var wrapper in stale) Previews.Remove(wrapper);
        foreach (var pseudo in UnityEngine.Object.FindObjectsOfType<PseudoPrefabServingStationHorde>()) Apply(pseudo);
        SceneView.RepaintAll();
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += Sync;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode) RestoreAll();
        else if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Sync;
    }

    internal static void RestoreAll()
    {
        foreach (var preview in Previews.Values)
            if (preview.child != null) preview.child.transform.localScale = preview.originalScale;
        Previews.Clear();
    }
}
