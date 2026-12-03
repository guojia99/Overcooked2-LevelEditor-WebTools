using System;
using System.Collections.Generic;
using System.IO;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class LayoutEditorCameraRepair
{
    // The Campaign, Dynamic and Horde templates share this camera hierarchy.
    private const string TemplatePath = "Assets/Editor/LayoutEditor/CameraRepairTemplate.prefab";
    private const string UndoLabel = "Repair Layout Editor Camera";

    internal static string Repair(string scenePath, out CameraRepairResultDto result)
    {
        result = null;
        var block = LayoutEditorSafety.PlayModeWriteBlockReason();
        if (block != null) return block;
        if (LayoutEditorSetExporter.IsExportActive || LayoutEditorPseudoReload.ExportBuildInProgress
            || EditorApplication.isCompiling || EditorApplication.isUpdating)
            return "编译、导入或导出进行中，请稍后修复相机。";
        if (string.IsNullOrEmpty(scenePath)) return "缺少目标关卡场景路径。";
        var parts = scenePath.Split('/');
        if (parts.Length != 5 || parts[0] != "Assets" || parts[1] != "LevelSets" || parts[3] != "scenes"
            || !scenePath.EndsWith(".unity", StringComparison.Ordinal))
            return "请选择关卡场景后再修复相机。";
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded || scene.path != scenePath)
            return "请先在 Unity 中打开并激活目标关卡场景。";
        if (scene.isDirty)
            return "请先保存 Unity 中的场景改动，再修复相机。";

        var group = -1;
        bool historyStarted = false, previewStripped = false, saved = false;
        try
        {
            LevelInfoSO info = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var manager = root.GetComponentInChildren<PseudoPrefabManagerStub>(true);
                if (manager == null || manager.levelInfo == null) continue;
                info = manager.levelInfo;
                break;
            }
            if (info == null) return "目标场景缺少关卡配置。";

            var template = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath);
            var templateCamera = template != null ? template.GetComponentInChildren<Camera>() : null;
            var animator = templateCamera != null ? templateCamera.GetComponent<Animator>() : null;
            if (template == null || template.GetComponent<MultiplayerCamera>() == null || templateCamera == null
                || !templateCamera.CompareTag("MainCamera") || !templateCamera.enabled || animator == null
                || animator.runtimeAnimatorController == null || templateCamera.GetComponent<AudioListener>() == null)
                return "相机模板或其进场动画、监听组件缺失：" + TemplatePath;
            foreach (var component in template.GetComponentsInChildren<Component>(true))
                if (component == null) return "相机模板存在缺失的脚本组件：" + TemplatePath;

            Transform oldRig, oldCamera;
            FindCurrentCamera(scene, out oldRig, out oldCamera);
            LayoutEditorWriteBackHistory.Begin("repair-camera", scenePath, info);
            historyStarted = true;
            previewStripped = true;
            LayoutEditorPseudoReload.PrepareSceneForWrite(scene, false);
            LayoutEditorWriteBackHistory.SupplySemanticBefore(scenePath);

            Undo.IncrementCurrentGroup();
            group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoLabel);
            var replacement = Object.Instantiate(template);
            replacement.name = template.name;
            Undo.RegisterCreatedObjectUndo(replacement, UndoLabel);
            var newRig = replacement.transform;
            var newCamera = replacement.GetComponentInChildren<Camera>();
            if (oldRig != null)
            {
                if (oldRig.parent != null)
                {
                    Undo.SetTransformParent(newRig, oldRig.parent, UndoLabel);
                    SetLocalTransform(newRig, template.transform.localPosition,
                        template.transform.localRotation, template.transform.localScale);
                }
                newRig.SetSiblingIndex(oldRig.GetSiblingIndex());
            }

            // Keep intermediate nodes between the rig and camera, including stock
            // shake components and the editor's dedicated shake Animator.
            var cameraParent = oldCamera != null ? oldCamera.parent : null;
            if (oldRig != null && (cameraParent == null || !cameraParent.IsChildOf(oldRig) || cameraParent == oldRig))
                cameraParent = oldRig.Find(AnimGroupBakery.FxShakeRigName);
            else if (oldRig == null)
                cameraParent = null;
            if (oldRig != null)
                MoveChildren(oldRig, newRig, oldCamera);
            if (oldCamera != null && oldCamera != oldRig)
                MoveChildren(oldCamera, newCamera.transform, null);
            if (cameraParent != null && cameraParent.IsChildOf(newRig))
            {
                if (cameraParent.parent == newRig && cameraParent.name == AnimGroupBakery.FxShakeRigName)
                    SetLocalTransform(cameraParent, templateCamera.transform.localPosition,
                        templateCamera.transform.localRotation, templateCamera.transform.localScale);
                Undo.SetTransformParent(newCamera.transform, cameraParent, UndoLabel);
                SetLocalTransform(newCamera.transform, Vector3.zero, Quaternion.identity, Vector3.one);
            }

            RebindReferences(scene, oldRig, oldCamera, newRig, newCamera.transform);
            if (oldCamera != null && oldCamera != oldRig)
                Undo.DestroyObjectImmediate(oldCamera.gameObject);
            if (oldRig != null)
                Undo.DestroyObjectImmediate(oldRig.gameObject);
            if (oldRig != null || oldCamera != null)
                throw new InvalidDataException("未能移除旧相机。");

            var cameraInfo = SceneLayoutExporter.CollectCameraInfo(newCamera);
            if (cameraInfo == null || !newCamera.isActiveAndEnabled)
                throw new InvalidDataException("模板相机在目标层级中未启用。");
            Undo.FlushUndoRecordObjects();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("保存修复后的场景失败。");
            saved = true;
            Undo.CollapseUndoOperations(group);
            LayoutEditorWriteBackHistory.SupplySemanticAfter(scenePath);
            LayoutEditorWriteBackHistory.CommitNow();
            result = new CameraRepairResultDto { ok = true, cameraInfo = cameraInfo, templateAssetPath = TemplatePath };
            return null;
        }
        catch (Exception ex)
        {
            if (saved)
                return "相机场景已保存，完成修复时出错，请重新读取关卡：" + ex.Message;
            try
            {
                if (group >= 0)
                {
                    Undo.FlushUndoRecordObjects();
                    Undo.RevertAllDownToGroup(group);
                }
            }
            catch (Exception undoError)
            {
                return "修复相机失败：" + ex.Message + "。撤销失败，请重新打开关卡场景：" + undoError.Message;
            }
            return "修复相机失败：" + ex.Message;
        }
        finally
        {
            if (historyStarted && !saved) LayoutEditorWriteBackHistory.Abort();
            if (previewStripped) LayoutEditorPseudoReload.TryRestoreWritePreview();
        }
    }

    private static void FindCurrentCamera(Scene scene, out Transform rig, out Transform camera)
    {
        rig = null;
        camera = null;
        var mainCameras = new List<Transform>();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr.GetComponent<MultiplayerCamera>() != null || tr.name == "MultiplayerGameCamera")
                {
                    if (rig != null) throw new InvalidDataException("场景包含多个游戏相机根节点，无法确定替换目标。");
                    rig = tr;
                }
                if (tr.CompareTag("MainCamera"))
                    mainCameras.Add(tr);
            }
        }
        if (mainCameras.Count > 1)
            throw new InvalidDataException("场景包含多个 MainCamera，请保留要修复的主相机。");
        if (mainCameras.Count == 1)
            camera = mainCameras[0];
        if (rig == null) return;
        foreach (var tr in rig.GetComponentsInChildren<Transform>(true))
        {
            if (tr == rig || (tr.name != "Camera" && tr.GetComponent<Camera>() == null)) continue;
            if (camera != null && camera != tr)
                throw new InvalidDataException("游戏相机根节点与 MainCamera 下的相机目标不唯一。");
            camera = tr;
        }
        if (camera == null && rig.GetComponent<Camera>() != null)
            camera = rig;
        if (camera != null && camera != rig && rig.IsChildOf(camera))
            throw new InvalidDataException("游戏相机根节点位于 MainCamera 内部，请先调整相机层级。");
    }

    private static void MoveChildren(Transform from, Transform to, Transform excluded)
    {
        for (var i = from.childCount - 1; i >= 0; i--)
        {
            var child = from.GetChild(i);
            if (child == excluded) continue;
            var position = child.localPosition;
            var rotation = child.localRotation;
            var scale = child.localScale;
            Undo.SetTransformParent(child, to, UndoLabel);
            SetLocalTransform(child, position, rotation, scale);
            child.SetAsFirstSibling();
        }
    }

    private static void SetLocalTransform(Transform transform, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Undo.RecordObject(transform, UndoLabel);
        transform.localPosition = position;
        transform.localRotation = rotation;
        transform.localScale = scale;
    }

    private static void RebindReferences(Scene scene, Transform oldRig, Transform oldCamera,
        Transform newRig, Transform newCamera)
    {
        var replacements = new Dictionary<Object, Object>();
        AddReplacements(replacements, oldRig, newRig, newCamera);
        if (oldCamera != oldRig)
            AddReplacements(replacements, oldCamera, newCamera, null);
        if (replacements.Count == 0) return;

        foreach (var root in scene.GetRootGameObjects())
            foreach (var component in root.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component is Transform || replacements.ContainsKey(component)) continue;
                var serialized = new SerializedObject(component);
                var property = serialized.GetIterator();
                bool changed = false;
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var previous = property.objectReferenceValue;
                    Object next;
                    if (previous == null || !replacements.TryGetValue(previous, out next)) continue;
                    if (next == null)
                        throw new InvalidDataException("相机上的自定义组件仍被引用：" + component.name + "." + property.propertyPath);
                    property.objectReferenceValue = next;
                    changed = true;
                }
                if (changed) serialized.ApplyModifiedProperties();
            }
    }

    private static void AddReplacements(Dictionary<Object, Object> replacements, Transform from,
        Transform to, Transform secondary)
    {
        if (from == null) return;
        replacements.Add(from.gameObject, to.gameObject);
        foreach (var component in from.GetComponents<Component>())
        {
            if (component == null) continue;
            var next = to.GetComponent(component.GetType());
            if (next == null && secondary != null)
                next = secondary.GetComponent(component.GetType());
            replacements.Add(component, next);
        }
    }
}

[Serializable]
internal sealed class CameraRepairRequestDto
{
    public string sceneAssetPath;
}

[Serializable]
internal sealed class CameraRepairResultDto
{
    public bool ok;
    public CameraInfoDto cameraInfo;
    public string templateAssetPath;
}
