using System;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Opt-in data for scene-owned native Horde service windows.</summary>
public static class LayoutEditorHordeOrderUIBake
{
    public const string TagPrefix = "HordeOrderUI|";
    private const string NativeBundle = "bundle297";
    private const string NativeAsset = "Assets/downloadablecontent/dlc07/dlc_assets/prefabs/shared kitchen/horde/Service_Window.prefab";
    private const string UndoLabel = "Layout Editor Horde Order UI";

    // Export feature detection must include disabled doors after preview cleanup.
    // Read only the supplied scene, without baking or consulting the active scene.
    public static bool HasPreparedDoors(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return false;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var tag in root.GetComponentsInChildren<SpecificPseudoPrefabTag>(true))
                if (tag != null && tag.gameObject.scene == scene
                    && !EditorUtility.IsPersistent(tag) && !EditorUtility.IsPersistent(tag.gameObject)
                    && !string.IsNullOrEmpty(tag.prefabTag)
                    && tag.prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal)) return true;
        return false;
    }

    // Explicit writeback/export entry point. Opening a scene or reloading scripts
    // never invokes this method automatically. Inactive wrappers are included.
    public static int PrepareScene(Scene scene)
    {
        if (!IsHordeLevelScene(scene)) return 0;
        int added = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var stub in root.GetComponentsInChildren<PseudoPrefabServingStationHordeStub>(true))
                if (stub != null && stub.gameObject.scene == scene && PrepareNativeDoor(stub)) added++;
        if (added > 0 && !Application.isPlaying) EditorSceneManager.MarkSceneDirty(scene);
        return added;
    }

    // Called only from serving-window apply, after its most specific stub exists.
    public static bool PrepareDoor(GameObject go)
    {
        if (go == null || EditorUtility.IsPersistent(go) || !IsHordeLevelScene(go.scene)) return false;
        bool added = PrepareNativeDoor(go.GetComponent<PseudoPrefabServingStationHordeStub>());
        if (added && !Application.isPlaying) EditorSceneManager.MarkSceneDirty(go.scene);
        return added;
    }

    // Runtime may reflect this editor-only bridge before its scene tag scan. Tags
    // created here belong to the Play scene and disappear when Play stops.
    public static int PrepareSceneForPlay(Scene scene)
    {
        if (!Application.isEditor || !Application.isPlaying) return 0;
        return PrepareScene(scene);
    }

    private static bool PrepareNativeDoor(PseudoPrefabServingStationHordeStub stub)
    {
        if (stub == null || EditorUtility.IsPersistent(stub) || EditorUtility.IsPersistent(stub.gameObject)) return false;
        var source = stub.pseudoPrefabSO;
        if (source == null
            || !string.Equals(source.bundleName, NativeBundle, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Normalize(source.assetPath), NativeAsset, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var existing in stub.GetComponents<SpecificPseudoPrefabTag>())
            if (existing != null && !string.IsNullOrEmpty(existing.prefabTag)
                && existing.prefabTag.StartsWith(TagPrefix, StringComparison.Ordinal)) return false;
        var tag = Application.isPlaying ? stub.gameObject.AddComponent<SpecificPseudoPrefabTag>()
            : Undo.AddComponent<SpecificPseudoPrefabTag>(stub.gameObject);
        tag.prefabTag = TagPrefix;
        if (!Application.isPlaying) EditorUtility.SetDirty(tag);
        return true;
    }

    private static bool IsHordeLevelScene(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return false;
        string path = Normalize(scene.path);
        string[] parts = path.Split('/');
        if (parts.Length != 5 || !string.Equals(parts[0], "Assets", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(parts[1], "LevelSets", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(parts[3], "scenes", StringComparison.OrdinalIgnoreCase)
            || !parts[4].EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) return false;
        PseudoPrefabManagerStub owner = null;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var manager in root.GetComponentsInChildren<PseudoPrefabManagerStub>(true))
            {
                if (manager == null || manager.gameObject.scene != scene || EditorUtility.IsPersistent(manager)) continue;
                if (owner != null) return false;
                owner = manager;
            }
        if (owner == null || owner.levelInfo == null || owner.levelInfo.levelType != LevelInfoSO.LevelType.Horde) return false;
        string infoPath = Normalize(AssetDatabase.GetAssetPath(owner.levelInfo));
        string prefix = "Assets/LevelSets/" + parts[2] + "/data/";
        return infoPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[4], owner.levelInfo.sceneName + ".unity", StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string path)
    {
        return (path ?? string.Empty).Replace('\\', '/');
    }
}
