using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneLayoutExporter
{
    /// <summary>空气墙在 web catalog 中的合成 guid（与 build-catalog.mjs 一致）。</summary>
    public const string AirWallCatalogGuid = "0d0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a";

    /// <summary>空气斜坡在 web catalog 中的合成 guid（= md5("synthetic:AirSlope")，与 build-catalog.mjs 一致）。</summary>
    public const string AirSlopeCatalogGuid = "ad9efda5019002d0edbfb92d10e6a306";

    private static readonly string[] ExportRootNames = { "Design", "Art", "Chefs" };
    private static readonly HashSet<string> SkippedSubtrees = new HashSet<string>
    {
        "Design/Collision",
        // 燃烧弹射器波次时序 helper（TriggerTimer/TriggerOnObject 逻辑载体，
        // 由 BurnerScheduleBakery 重建，不作为物品导出/匹配/删除）。
        "Design/Burner Logic",
        // 开关/压力地板调色 helper（CustomStub.SwitchTint 载体，不作为物品导出）。
        "Design/Switch Tint Logic",
    };

    public static LayoutDocumentDto ExportActiveScene()
    {
        var scene = SceneManager.GetActiveScene();
        var items = ExportFromScene();

        // 燃烧弹射器波次：从场景 timer（新式 helper / 旧式根级 BurnerTrigger）
        // 反推 item.burner.waves，供 web 编辑与展示。
        BurnerScheduleBakery.ImportFromScene(scene, items);

        // The scene itself is the single source of truth for move groups: rebuild
        // them directly from the animated objects (Animator + TriggerQueue/Timer +
        // controller/clips). No external JSON config is read.
        var sceneName = System.IO.Path.GetFileNameWithoutExtension(scene.path);
        var imported = AnimGroupImporter.ImportFromScene(scene, sceneName,
            AnimGroupBakery.GetAnimationsFolder(scene.path));

        // 摇杆操控组（Design/Pilot Objects，原版 PilotMovement 刚体驾驶）同源
        // 重建——同一 animControls 集合，groupKind="pilot"。
        var importedPilot = AnimGroupImporter.ImportPilotGroups(scene);
        if (importedPilot.Count > 0)
            imported.AddRange(importedPilot);

        LayoutEditorLog.Log("anim group: export " + scene.name + " -> " +
            imported.Count + " group(s)");

        // 按钮↔动画组联动也从场景重建（Design/Button Logic 下的 helper 接线）。
        var buttonLinks = ButtonLinkBakery.ImportFromScene(scene, imported, items);
        // Older baked controllers did not persist triggerMode in their source
        // asset. Infer it from the reconstructed button links so those groups
        // remain available in the button-link editor after a write-back/reload.
        var buttonGroupNames = new HashSet<string>();
        foreach (var link in buttonLinks)
        {
            if (link == null || link.groupNames == null) continue;
            foreach (var name in link.groupNames)
                if (!string.IsNullOrEmpty(name)) buttonGroupNames.Add(name);
        }
        foreach (var group in imported)
        {
            if (group != null && buttonGroupNames.Contains(group.displayName))
                group.triggerMode = "button";
        }

        // 按钮↔事件组联动同样从场景重建（Design/Button Event Logic 下的 helper 接线）。
        var buttonEvents = ButtonEventBakery.ImportFromScene(scene, items);

        // 同轴按钮组从场景重建（Design/Coaxial Logic 下的 helper 组件/tag）。
        var coaxialLinks = CoaxialButtonBakery.ImportFromScene(scene);

        // 随机触发器从场景重建（Design/RandomTrigger Logic 下的 helper 组件/tag）。
        var randomTriggers = RandomTriggerBakery.ImportFromScene(scene);

        // 按钮控速 / 生成器批次从场景重建（Design/Speed Logic helper）：
        // ① items 的 speedControl/startByButton 填回 stub DTO；② 触发源→目标
        // 合并为 switchLinks（stub 轮询通道，trigger 留空）。
        SpeedControlBakery.AttachExportData(items);
        var switchLinks = CollectSwitchLinks(items);
        // 去重：stub 轮询目标也会被 ApplySwitchLinks 写进 objectToTrigger（vanilla
        // 通道对 stub 组件不可达，仅残留痕迹），CollectSwitchLinks 会按 "Switch"
        // 触发名读回——同 (开关,目标) 对以 stub 条目（trigger 空）为准。
        var stubLinks = SpeedControlBakery.ImportSwitchLinks(scene);
        for (int si = 0; si < stubLinks.Count; si++)
        {
            var stubLink = stubLinks[si];
            for (int i = switchLinks.Count - 1; i >= 0; i--)
            {
                var l = switchLinks[i];
                if (l != null && l.switchId == stubLink.switchId && l.targetId == stubLink.targetId)
                    switchLinks.RemoveAt(i);
            }
            switchLinks.Add(stubLink);
        }
        // 遗留迁移：switchLink "Animate"（旧传送带直连方案，运行时投递链已证实
        // 无法送达）→ 节点环开关动画组 + ButtonLink，统一到动画组模型。
        MigrateLegacyConveyorAnimateLinks(items, imported, switchLinks, buttonLinks);

        // 迁移可能向 imported 追加组，文档快照必须在迁移之后构建。
        AnimControlDataDto animControls = imported.Count > 0
            ? new AnimControlDataDto { groups = imported.ToArray() }
            : null;
        float ceilingHeight;

        var doc = new LayoutDocumentDto
        {
            sceneAssetPath = scene.path,
            hasCeilingHeight = TryReadCeilingHeight(out ceilingHeight),
            ceilingHeight = ceilingHeight,
            chefHeadLightsEnabled = ChefHeadLightBakery.DetectEnabledInScene(scene),
            chefHeadLightRange = ChefHeadLightBakery.ReadHeadLightRangeFromScene(scene),
            items = items.ToArray(),
            floors = SceneFloorExporter.ExportFromScene().ToArray(),
            walkable = SceneWalkabilityReader.ReadWalkable().ToArray(),
            deathInfo = SceneWalkabilityReader.ReadDeathInfo(),
            animControls = animControls,
            switchLinks = switchLinks.ToArray(),
            buttonLinks = buttonLinks.Count > 0
                ? new LayoutButtonLinkDataDto { links = buttonLinks.ToArray() }
                : null,
            buttonEvents = buttonEvents.Count > 0
                ? new LayoutButtonEventDataDto { links = buttonEvents.ToArray() }
                : null,
            coaxialLinks = coaxialLinks.Count > 0
                ? new LayoutCoaxialLinkDataDto { links = coaxialLinks.ToArray() }
                : null,
            randomTriggers = randomTriggers.Count > 0
                ? new LayoutRandomTriggerDataDto { links = randomTriggers.ToArray() }
                : null,
            cameraInfo = CollectCameraInfo(),
            lights = CollectLights().ToArray()
        };
        return doc;
    }

    /// <summary>读取场景中 KitchenLoaderManager 的 Ceiling Height。旧场景未启用
    /// OptionalFloat 时按游戏默认值 2 导出，但标记为未配置，避免写回时改变旧场景。</summary>
    public static bool TryReadCeilingHeight(out float value)
    {
        value = 2f;
        var loader = FindKitchenLoaderManager();
        if (loader == null)
            return false;

        var so = new SerializedObject(loader);
        var optional = so.FindProperty("m_ceilingHeight");
        if (optional == null)
            return false;
        var hasValue = optional.FindPropertyRelative("m_hasValue");
        var rawValue = optional.FindPropertyRelative("m_value");
        if (hasValue == null || rawValue == null || !hasValue.boolValue)
            return false;
        value = Mathf.Clamp(rawValue.floatValue, 0f, 10f);
        return true;
    }

    private static KitchenLoaderManager FindKitchenLoaderManager()
    {
        var go = GameObject.Find("CampaignGameEnvironment/KitchenLoaderManager");
        if (go != null)
        {
            var direct = go.GetComponent<KitchenLoaderManager>();
            if (direct != null)
                return direct;
        }

        foreach (var loader in UnityEngine.Object.FindObjectsOfType<KitchenLoaderManager>())
        {
            if (loader != null && loader.name == "KitchenLoaderManager")
                return loader;
        }
        return null;
    }

    /// <summary>旧「传送带 + 按钮」联动（switchLink trigger="Animate" + 传送带
    ///  buttonControlled）迁移为节点环开关动画组：组内两个 rotate 节点
    ///  （+180° / −180°），ButtonLink 单组循环绑定 —— 每按一次翻转一次传送方向。
    ///  迁移只改导出的文档模型（web 端即见统一表示）；写回时按新链路烘焙，
    ///  开关 stub 的 objectToTrigger 直连随之消失。</summary>
    private static void MigrateLegacyConveyorAnimateLinks(
        System.Collections.Generic.List<LayoutItemDto> items,
        System.Collections.Generic.List<AnimGroupDto> groups,
        System.Collections.Generic.List<LayoutSwitchLinkDto> switchLinks,
        System.Collections.Generic.List<LayoutButtonLinkDto> buttonLinks)
    {
        for (int i = switchLinks.Count - 1; i >= 0; i--)
        {
            var link = switchLinks[i];
            if (link == null || link.trigger != "Animate") continue;
            var target = items.Find(it => it != null && it.instanceId == link.targetId);
            if (target == null || target.conveyor == null || !target.conveyor.buttonControlled)
                continue; // 非按钮控制传送带：保持原样（ApplySwitchLinks 会告警）

            var source = items.Find(it => it != null && it.instanceId == link.switchId);
            if (source == null)
                continue;

            // 组名去重：沿用旧预设命名习惯，避免与既有组冲突。
            string baseName = "传送带开关 " + target.displayName;
            string name = baseName;
            int n = 1;
            while (groups.Exists(g => g != null && g.displayName == name))
                name = baseName + " (" + (++n) + ")";

            var evtCw = new AnimGroupEventDto
            {
                type = "rotate",
                triggerName = "FlipOn",
                startTime = 0f,
                delay = 0f,
                rotateDegrees = 180f,
                rotateDirection = "cw",
                rotateSeconds = 0.4f
            };
            var evtCcw = new AnimGroupEventDto
            {
                type = "rotate",
                triggerName = "FlipOff",
                startTime = 1f,
                delay = 0f,
                rotateDegrees = 180f,
                rotateDirection = "ccw",
                rotateSeconds = 0.4f
            };
            // 跨会话兜底：旋转-only 组无曲线可供回退分析识别，必须带 hierarchyPath
            //（AnimGroupSource 通道，见 PersistAuthoringSource）。
            string memberPath = null;
            int targetIid;
            if (link.targetId.StartsWith("u:", System.StringComparison.Ordinal) &&
                int.TryParse(link.targetId.Substring(2), out targetIid))
            {
                var targetGo = EditorUtility.InstanceIDToObject(targetIid) as GameObject;
                if (targetGo != null)
                    memberPath = LayoutEditorHierarchy.GetHierarchyPath(targetGo.transform);
            }
            var group = new AnimGroupDto
            {
                id = "migrated:conveyor:" + link.targetId,
                displayName = name,
                groupKind = "members",
                triggerMode = "button",
                advanceMode = "press",
                itemInstanceIds = new[] { link.targetId },
                floorInstanceIds = new string[0],
                objectInstanceIds = new string[0],
                memberOffsets = new[]
                {
                    new AnimGroupMemberOffsetDto
                    {
                        instanceId = link.targetId,
                        x = 0f,
                        z = 0f,
                        displayName = target.displayName,
                        hierarchyPath = memberPath
                    }
                },
                memberStatic = new AnimGroupMemberDto[0],
                memberGroups = new AnimGroupMemberGroupDto[0],
                startDelay = 0f,
                loop = false,
                waitForFinished = true,
                waypoints = new AnimGroupWaypointDto[0],
                events = new[] { evtCw, evtCcw }
            };
            groups.Add(group);

            // 同一开关的多条 Animate 联动合并进一条 ButtonLink（组序列）。
            var existing = buttonLinks.Find(l => l != null && l.sourceId == link.switchId
                && string.IsNullOrEmpty(l.pairId));
            if (existing != null)
            {
                var names = new System.Collections.Generic.List<string>(existing.groupNames ?? new string[0]);
                if (!names.Contains(name)) names.Add(name);
                existing.groupNames = names.ToArray();
            }
            else
            {
                buttonLinks.Add(new LayoutButtonLinkDto
                {
                    id = "migrated:conveyorlink:" + link.switchId,
                    sourceId = link.switchId,
                    groupNames = new[] { name },
                    sequenceMode = "loop",
                    lockUntilFinished = true
                });
            }

            switchLinks.RemoveAt(i);
            LayoutEditorLog.Log("conveyor migrate: 传送带 Animate 联动已迁移为开关动画组「" +
                name + "」（按钮 " + source.displayName + " → 每按一次翻转 180°）");
        }
    }

    /// <summary>导出游戏相机（背景色 / FOV + 只读 transform 快照）。
    ///  优先取 tag=MainCamera 的相机，兜底第一个启用相机。</summary>
    public static CameraInfoDto CollectCameraInfo()
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return null;

        var cam = Camera.main;
        if (cam != null && cam.gameObject.scene != scene)
            cam = null;
        if (cam == null)
        {
            foreach (var rootGo in scene.GetRootGameObjects())
            {
                cam = rootGo.GetComponentInChildren<Camera>();
                if (cam != null)
                    break;
            }
        }
        return CollectCameraInfo(cam);
    }

    internal static CameraInfoDto CollectCameraInfo(Camera cam)
    {
        if (cam == null)
            return null;
        var t = cam.transform;
        var e = t.eulerAngles;
        var rig = FindCameraRigRoot(cam);
        var splitTag = LayoutEditorStubIO.GetSplitScreenTagValue(cam.gameObject);
        if (string.IsNullOrEmpty(splitTag) && rig != null)
            splitTag = LayoutEditorStubIO.GetSplitScreenTagValue(rig);
        var split = !string.IsNullOrEmpty(splitTag);
        var splitCameras = LayoutEditorStubIO.ParseSplitScreenCameras(splitTag);
        var mp = cam.GetComponentInParent<MultiplayerCamera>();
        var minDistance = 0f;
        if (mp != null)
        {
            var f = typeof(MultiplayerCamera).GetField("m_minDistance",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (f != null)
                minDistance = (float)f.GetValue(mp);
        }

        return new CameraInfoDto
        {
            backgroundColor = "#" + ColorUtility.ToHtmlStringRGB(cam.backgroundColor),
            fieldOfView = cam.fieldOfView,
            minDistance = minDistance,
            position = LayoutVector3.From(t.position),
            pitch = e.x,
            yaw = e.y,
            roll = e.z,
            nearClip = cam.nearClipPlane,
            farClip = cam.farClipPlane,
            splitScreen = split,
            splitScreenCameras = splitCameras,
            // 进场动画（按 Animator 现状反推；自定义模式从 IntroSource 还原全参数）。
            intro = CameraIntroBakery.Collect(cam)
        };
    }

    /// <summary>相机根节点：优先 MultiplayerCamera 所在节点，其次场景根。
    ///  相机偏移 tag（CameraOffset|）挂在这里；分屏 tag（SplitScreen|）优先挂
    ///  Camera 子物体（避免与 CameraOffset| 同物体互斥覆盖）。</summary>
    public static GameObject FindCameraRigRoot(Camera cam)
    {
        if (cam == null)
            return null;
        var mp = cam.GetComponentInParent<MultiplayerCamera>();
        if (mp != null)
            return mp.gameObject;
        return cam.transform.root != null ? cam.transform.root.gameObject : cam.gameObject;
    }

    /// <summary>收集所有根物体下 "Lights" 子树中的非 prefab 灯光
    ///  （通常为 Art/Lights/day；prefab 灯作为普通 item 往返，不在此列）。</summary>
    public static List<LightInfoDto> CollectLights()
    {
        var lights = new List<LightInfoDto>();
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return lights;

        foreach (var rootGo in scene.GetRootGameObjects())
        {
            for (int i = 0; i < rootGo.transform.childCount; i++)
            {
                var child = rootGo.transform.GetChild(i);
                if (child.name != "Lights")
                    continue;
                CollectNonPrefabLights(child, lights);
            }
        }
        return lights;
    }

    private static void CollectNonPrefabLights(Transform root, List<LightInfoDto> lights)
    {
        var stack = new Stack<Transform>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var t = stack.Pop();
            for (int i = 0; i < t.childCount; i++)
                stack.Push(t.GetChild(i));

            var go = t.gameObject;
            if ((go.hideFlags & HideFlags.HideAndDontSave) != 0)
                continue;

            // Prefab-instance lights (decoration_wall_light 1 …) ride as regular items.
            if (PrefabUtility.GetPrefabType(go) != PrefabType.None)
                continue;

            // Temp-loaded bundle content under a PseudoPrefab placeholder moves with
            // the placeholder and must not be exported as a scene light.
            // 2026-09-03：防线泛化到 Stub 基类——新式 SetupCustomPrefab 家族
            // （dlc08_cannon 等）的 Setup 在编辑模式实例化的模型子树同样要跳过。
            if (go.GetComponentInParent<LevelEditorStub.Stub>() != null)
                continue;

            var light = go.GetComponent<Light>();
            if (light == null)
                continue;

            // FX 闪电灯由动画组烘焙拥有（Lights/FX_Lightning），不进灯光面板。
            if (LayoutEditorHierarchy.GetHierarchyPath(t) == AnimGroupBakery.FxLightPath)
                continue;

            lights.Add(new LightInfoDto
            {
                hierarchyPath = LayoutEditorHierarchy.GetHierarchyPath(t),
                displayName = go.name,
                lightType = (int)light.type,
                color = "#" + ColorUtility.ToHtmlStringRGB(light.color),
                intensity = light.intensity,
                range = light.range,
                spotAngle = light.spotAngle,
                enabled = light.enabled,
                position = LayoutVector3.From(t.position),
                positionEdited = false,
                eulerAngles = LayoutVector3.From(t.eulerAngles),
                rotationEdited = false,
                shadows = (int)light.shadows,
                shadowStrength = light.shadowStrength,
                bounceIntensity = light.bounceIntensity,
                innerSpotAngle = LayoutEditorLightCompat.ReadInnerSpotAngle(light),
                lightmapping = (int)light.lightmapBakeType
            });
        }
    }

    /// <summary>收集场景中所有 PseudoPrefabSwitchStub 的 objectToTrigger 联动，
    ///  输出为文档级 switchLinks（断头台/饮料机/酱料机按钮触发）。</summary>
    private static System.Collections.Generic.List<LayoutSwitchLinkDto> CollectSwitchLinks(
        System.Collections.Generic.List<LayoutItemDto> items)
    {
        var links = new System.Collections.Generic.List<LayoutSwitchLinkDto>();
        foreach (var item in items)
        {
            if (item == null || string.IsNullOrEmpty(item.instanceId))
                continue;
            if (!item.instanceId.StartsWith("u:", System.StringComparison.Ordinal))
                continue;
            int id;
            if (!int.TryParse(item.instanceId.Substring(2), out id))
                continue;
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (go == null)
                continue;
            var sw = go.GetComponent<LevelEditorStub.PseudoPrefabSwitchStub>();
            // ToggleSwitch（拉杆）走 PseudoPrefabToggleSwitchStub，同款字段。
            var toggleSw = go.GetComponent<LevelEditorStub.PseudoPrefabToggleSwitchStub>();
            GameObject[] targets;
            string triggerName;
            if (sw != null)
            {
                targets = sw.objectToTrigger;
                triggerName = sw.triggerOnObject;
            }
            else if (toggleSw != null)
            {
                targets = toggleSw.objectToTrigger;
                triggerName = toggleSw.triggerOnObject;
            }
            else
            {
                continue;
            }
            if (targets == null || targets.Length == 0)
                continue;
            foreach (var target in targets)
            {
                if (target == null)
                    continue;
                links.Add(new LayoutSwitchLinkDto
                {
                    switchId = item.instanceId,
                    targetId = "u:" + target.GetInstanceID(),
                    trigger = triggerName ?? ""
                });
            }
        }
        return links;
    }

    public static List<LayoutItemDto> ExportFromScene()
    {
        var items = new List<LayoutItemDto>();
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return items;
        // 调色 helper 可能刚由写回重建/清理：每次快照都重新扫描，避免前后快照复用旧颜色。
        LayoutEditorStubIO.InvalidateSwitchTintCache();

        foreach (var rootGo in scene.GetRootGameObjects())
        {
            if (!IsExportRoot(rootGo.name))
                continue;

            CollectUnderTransform(rootGo.transform, items);
        }

        CollectCollisionObjects(items);

        return items;
    }

    private static bool IsExportRoot(string name)
    {
        for (int i = 0; i < ExportRootNames.Length; i++)
        {
            if (ExportRootNames[i] == name)
                return true;
        }

        return false;
    }

    private static void CollectUnderTransform(Transform root, List<LayoutItemDto> items)
    {
        var stack = new Stack<Transform>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var t = stack.Pop();
            for (int i = 0; i < t.childCount; i++)
                stack.Push(t.GetChild(i));

            var go = t.gameObject;
            var path = LayoutEditorHierarchy.GetHierarchyPath(t);

            if (ShouldSkipSubtree(path))
                continue;

            if ((go.hideFlags & HideFlags.HideAndDontSave) != 0)
                continue;

            if (!IsPrefabInstanceRoot(go))
                continue;

            // Skip temp-loaded bundle content spawned under a PseudoPrefab
            // placeholder: it moves with the placeholder and must not appear
            // as a separate item. The placeholder root itself carries the
            // stub, so the check must exclude the GameObject itself.
            // 2026-09-03：泛化到 Stub 基类（PseudoPrefabStub 与 SetupCannonStub 等
            // SetupCustomPrefabStub 家族的共同基类）——否则新式炮/终端等在编辑模式
            // 实例化的子树（RotatingPart/ModelParent/Target/PFX…）会被枚举成
            // 独立物品（s_test7 大炮 ×16 事故实证）。
            var stub = go.GetComponentInParent<LevelEditorStub.Stub>();
            if (stub != null && stub.gameObject != go)
                continue;

            var prefabAsset = PrefabUtility.GetPrefabParent(go) as GameObject;
            if (prefabAsset == null)
                continue;

            prefabAsset = LayoutEditorLevelModeChange.ResolveStationPrefab(go, prefabAsset);
            prefabAsset = LayoutEditorStubIO.ResolveButtonPrefab(go, prefabAsset);
            var assetPath = AssetDatabase.GetAssetPath(prefabAsset);
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            var parentPath = t.parent != null
                ? LayoutEditorHierarchy.GetHierarchyPath(t.parent)
                : string.Empty;

            var eulerY = t.localEulerAngles.y;
            items.Add(new LayoutItemDto
            {
                instanceId = "u:" + go.GetInstanceID(),
                hierarchyPath = path,
                prefabGuid = guid,
                prefabAssetPath = assetPath,
                parentPath = parentPath,
                displayName = go.name,
                localPosition = LayoutVector3.From(t.localPosition),
                worldPosition = LayoutVector3.From(t.position),
                localRotationX = t.localEulerAngles.x,
                localRotationY = eulerY,
                localRotationZ = t.localEulerAngles.z,
                localScale = LayoutVector3.From(t.localScale),
                footprint = ResolveFootprint(go, path, prefabAsset.name)
            });
            LayoutEditorStubIO.ExportStub(go, items[items.Count - 1]);
        }
    }

    private static bool ShouldSkipSubtree(string hierarchyPath)
    {
        foreach (var skipped in SkippedSubtrees)
        {
            if (hierarchyPath == skipped || hierarchyPath.StartsWith(skipped + "/"))
                return true;
        }

        return false;
    }

    private static bool IsPrefabInstanceRoot(GameObject go)
    {
        var prefabType = PrefabUtility.GetPrefabType(go);
        if (prefabType != PrefabType.PrefabInstance && prefabType != PrefabType.DisconnectedPrefabInstance)
            return false;

        var root = PrefabUtility.FindPrefabRoot(go);
        return root == go;
    }

    /// <summary>
    /// Footprint priority: hand-authored catalog override (gameplay-critical,
    /// e.g. ServingStation 2x1) > measured renderer bounds (decor only, items
    /// under Art/) > 1x1 fallback. Gameplay items (Design/, Chefs/) keep the
    /// catalog/default footprint untouched.
    /// </summary>
    private static LayoutFootprint ResolveFootprint(GameObject go, string hierarchyPath, string prefabId)
    {
        LayoutFootprint fp;
        if (LayoutEditorCatalogLookup.TryGetFootprint(prefabId, out fp))
            return fp;

        // 关卡集自定义内容：id 由用户命名，静态 footprint 表不可能预知，按 Config kind 查。
        try
        {
            var prefabParent = PrefabUtility.GetPrefabParent(go);
            var assetPath = prefabParent != null ? AssetDatabase.GetAssetPath(prefabParent) : "";
            var customFp = LayoutEditorCustomContentApi.GetFootprintForAssetPath(assetPath);
            if (customFp != null)
                return customFp;
        }
        catch
        {
        }

        if (!string.IsNullOrEmpty(hierarchyPath) && hierarchyPath.StartsWith("Art/", System.StringComparison.Ordinal))
            return LayoutEditorFootprintMeasure.MeasureCells(go);

        return new LayoutFootprint { cellsX = 1, cellsZ = 1 };
    }

    /// <summary>
    /// Collect standalone (non-prefab) collision-only GameObjects — BoxCollider
    /// objects without MeshRenderer/MeshFilter — that would otherwise be invisible
    /// to the export pipeline and lost during sync or write-back. These include
    /// Col_Wall under Design/Collision and collidor_* helpers under Art/Decoration.
    /// </summary>
    private static void CollectCollisionObjects(List<LayoutItemDto> items)
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;

        foreach (var rootGo in scene.GetRootGameObjects())
        {
            if (rootGo.name != "Design" && rootGo.name != "Art" && rootGo.name != "Chefs")
                continue;

            var stack = new Stack<Transform>();
            stack.Push(rootGo.transform);

            while (stack.Count > 0)
            {
                var t = stack.Pop();
                for (int i = 0; i < t.childCount; i++)
                    stack.Push(t.GetChild(i));

                var go = t.gameObject;
                if ((go.hideFlags & HideFlags.HideAndDontSave) != 0)
                    continue;

                if (IsPrefabInstanceRoot(go))
                    continue;

                // Skip PseudoPrefab-spawned temp content (see CollectUnderTransform).
                // 2026-09-03：泛化到 Stub 基类（同上，覆盖 SetupCustomPrefab 家族）。
                var stub = go.GetComponentInParent<LevelEditorStub.Stub>();
                if (stub != null && stub.gameObject != go)
                    continue;

                // 空气斜坡根节点（名称识别，仿 Col_AirFloor）：根无碰撞体（碰撞在
                // Step 子级上），必须在 BoxCollider 过滤器【之前】检查。
                if (go.name == SceneLayoutApplier.AirSlopeColliderName)
                {
                    var slopeDto = BuildAirSlopeDto(t, go);
                    if (slopeDto != null)
                        items.Add(slopeDto);
                    continue;
                }
                // 斜坡的台阶子级不单独导出（参数由根统一反推）。
                if (t.parent != null && t.parent.gameObject.name == SceneLayoutApplier.AirSlopeColliderName)
                    continue;

                var mr = go.GetComponent<MeshRenderer>();
                var mf = go.GetComponent<MeshFilter>();
                var col = go.GetComponent<BoxCollider>();
                if (mr != null || mf != null || col == null)
                    continue;

                // 只导出空气墙（1×1×1.132 魔法数识别，轴向无关：绕 X/Z 旋转躺平的墙也能识别）。
                // Col_Wall / Col_Floor / collidor_* 等场景碰撞助手一律过滤：
                // 它们是场景级辅助对象，不属于编辑器物品，不进入核心层。
                if (!IsAirWallCollider(col))
                    continue;

                var path = LayoutEditorHierarchy.GetHierarchyPath(t);
                var parentPath = t.parent != null
                    ? LayoutEditorHierarchy.GetHierarchyPath(t.parent)
                    : string.Empty;

                var euler = t.localEulerAngles;
                items.Add(new LayoutItemDto
                {
                    instanceId = "u:" + go.GetInstanceID(),
                    hierarchyPath = path,
                    prefabGuid = AirWallCatalogGuid,
                    prefabAssetPath = "",
                    parentPath = parentPath,
                    displayName = "AirWall",
                    localPosition = LayoutVector3.From(t.localPosition),
                    worldPosition = LayoutVector3.From(t.position),
                    localRotationX = euler.x,
                    localRotationY = euler.y,
                    localRotationZ = euler.z,
                    localScale = LayoutVector3.From(t.localScale),
                    colliderCenter = LayoutVector3.From(col.center),
                    footprint = new LayoutFootprint { cellsX = 1, cellsZ = 1 },
                    stubKind = "Collision",
                    airWall = true,
                    walkable = false
                });
            }
        }
    }

    /// <summary>空气墙魔法数识别：一轴≈1.132，另两轴≈1.2（一格）或旧版≈1（允许任意轴向排列）。</summary>
    private static bool IsAirWallCollider(BoxCollider col)
    {
        var s = col.size;
        int tall = (Mathf.Approximately(s.x, 1.132f) ? 1 : 0)
                 + (Mathf.Approximately(s.y, 1.132f) ? 1 : 0)
                 + (Mathf.Approximately(s.z, 1.132f) ? 1 : 0);
        int unit = (IsAirWallHorizontalSize(s.x) ? 1 : 0)
                 + (IsAirWallHorizontalSize(s.y) ? 1 : 0)
                 + (IsAirWallHorizontalSize(s.z) ? 1 : 0);
        return tall == 1 && unit == 2;
    }

    private static bool IsAirWallHorizontalSize(float v)
    {
        return Mathf.Approximately(v, 1f)
            || Mathf.Approximately(v, LayoutEditorCatalogLookup.GridCellSize);
    }

    /// <summary>
    /// 空气斜坡导出：从阶梯子级【精确反推】文档参数（与 ApplyAirSlopeItem /
    /// RebuildAirSlopeSteps 的构造互逆）。
    ///   根：position = 锚点（俯视占地中心 + startY），rotation = (0, yaw, 0)，无碰撞体；
    ///   Step_i：localPosition = (0, (i+1)·stepH − t/2, z_i)，size = (width, t, stepRun+overlap)。
    /// 反推：rise = 末级 localPos.y + t/2；run = N × (size.z − overlap)；
    ///   angle = atan2(rise, run)；startY = 根 y。worldPosition/localPosition 均存锚点。
    /// </summary>
    private static LayoutItemDto BuildAirSlopeDto(Transform t, GameObject go)
    {
        var euler = t.localEulerAngles;
        float yaw = euler.y;

        // 收集 Step 子级（按 localPosition.z 升序）。
        var stepCols = new List<BoxCollider>();
        var stepLocal = new List<Vector3>();
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            var bc = c.GetComponent<BoxCollider>();
            if (bc == null || c.name != "Step") continue;
            stepCols.Add(bc);
            stepLocal.Add(c.localPosition);
        }
        // 按 z 排序（同录同序，索引对齐）。
        for (int i = 0; i < stepLocal.Count; i++)
        {
            for (int j = i + 1; j < stepLocal.Count; j++)
            {
                if (stepLocal[j].z < stepLocal[i].z)
                {
                    var tz = stepLocal[i]; stepLocal[i] = stepLocal[j]; stepLocal[j] = tz;
                    var tc = stepCols[i]; stepCols[i] = stepCols[j]; stepCols[j] = tc;
                }
            }
        }
        if (stepCols.Count == 0)
        {
            // 兼容 v1/v2 遗留结构（倾斜 BoxCollider 直接挂根）：按旧倾斜盒数学反推，
            // 保证「先导出后写回」顺序下斜坡不从画布丢失；下次写回即重建为阶梯。
            var rootCol = t.GetComponent<BoxCollider>();
            if (rootCol == null)
            {
                LayoutEditorLog.LogWarning("[LayoutEditor] AirSlope 无台阶子级且无碰撞体，跳过导出: " + t.name);
                return null;
            }
            float rawX = euler.x > 180f ? euler.x - 360f : euler.x;
            float legAngle = Mathf.Clamp(-rawX, 0.5f, 58f);
            float legRad = legAngle * Mathf.Deg2Rad;
            float legYawRad = yaw * Mathf.Deg2Rad;
            var legDir = new Vector3(Mathf.Sin(legYawRad), 0f, Mathf.Cos(legYawRad));
            var legN = new Vector3(-legDir.x * Mathf.Sin(legRad), Mathf.Cos(legRad), -legDir.z * Mathf.Sin(legRad));
            float legRun = rootCol.size.z * Mathf.Cos(legRad);
            float legRise = Mathf.Tan(legRad) * legRun;
            var legTopMid = t.position + legN * (rootCol.size.y * 0.5f);
            var legAnchor = new Vector3(legTopMid.x, legTopMid.y - legRise * 0.5f, legTopMid.z);

            var legPath = LayoutEditorHierarchy.GetHierarchyPath(t);
            var legParent = t.parent != null
                ? LayoutEditorHierarchy.GetHierarchyPath(t.parent)
                : string.Empty;
            var legCell = LayoutEditorCatalogLookup.GridCellSize;
            return new LayoutItemDto
            {
                instanceId = "u:" + go.GetInstanceID(),
                hierarchyPath = legPath,
                prefabGuid = AirSlopeCatalogGuid,
                prefabAssetPath = "",
                parentPath = legParent,
                displayName = "AirSlope",
                localPosition = LayoutVector3.From(legAnchor),
                worldPosition = LayoutVector3.From(legAnchor),
                localRotationX = 0f,
                localRotationY = yaw,
                localRotationZ = 0f,
                localScale = LayoutVector3.From(t.localScale),
                footprint = new LayoutFootprint { cellsX = 1, cellsZ = 1 },
                stubKind = "Collision",
                airSlope = true,
                slope = new LayoutAirSlopeDto
                {
                    angleDeg = legAngle,
                    lengthCells = legRun / legCell,
                    widthCells = rootCol.size.x / legCell,
                    startY = legAnchor.y,
                },
                walkable = false
            };
        }

        float thickness = stepCols[0].size.y;
        float width = stepCols[0].size.x;
        float stepRun = stepCols[0].size.z - SceneLayoutApplier.AirSlopeStepOverlap;
        float run = stepRun * stepCols.Count;
        // rise = 末级顶面相对根的高度（末级中心 y + t/2）。
        float rise = stepLocal[stepLocal.Count - 1].y + thickness * 0.5f;
        float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
        float startY = t.position.y;

        var cell = LayoutEditorCatalogLookup.GridCellSize;
        var path = LayoutEditorHierarchy.GetHierarchyPath(t);
        var parentPath = t.parent != null
            ? LayoutEditorHierarchy.GetHierarchyPath(t.parent)
            : string.Empty;
        var anchor = new Vector3(t.position.x, startY, t.position.z);

        // 调试显示色：从 DebugVis 子节点的材质颜色反推（rgb，忽略固定淡显 alpha）。
        string debugColor = "";
        var debugVis = t.Find("DebugVis");
        if (debugVis != null)
        {
            var dmr = debugVis.GetComponent<MeshRenderer>();
            if (dmr != null && dmr.sharedMaterial != null)
                debugColor = "#" + ColorUtility.ToHtmlStringRGB(dmr.sharedMaterial.color);
        }

        return new LayoutItemDto
        {
            instanceId = "u:" + go.GetInstanceID(),
            hierarchyPath = path,
            prefabGuid = AirSlopeCatalogGuid,
            prefabAssetPath = "",
            parentPath = parentPath,
            displayName = "AirSlope",
            // localPosition 与 worldPosition 均存【锚点】：web 载入后 enrichItem 用
            // localPosition.y 覆写 slope.startY，两端一致即不会漂移（v1 版导出盒中心
            // 曾造成「起点 0 → 重载 0.95 → 再写回 0.95 →…」逐轮攀升）。
            localPosition = LayoutVector3.From(anchor),
            worldPosition = LayoutVector3.From(anchor),
            // X/Z 欧拉清零：坡几何由 slope 参数唯一决定（写回按参数重建阶梯，
            // 不读文档欧拉），导出原始欧拉只会污染文档。
            localRotationX = 0f,
            localRotationY = yaw,
            localRotationZ = 0f,
            localScale = LayoutVector3.From(t.localScale),
            footprint = new LayoutFootprint { cellsX = 1, cellsZ = 1 },
            stubKind = "Collision",
            airSlope = true,
            slope = new LayoutAirSlopeDto
            {
                angleDeg = angle,
                lengthCells = run / cell,
                widthCells = width / cell,
                startY = startY,
                debugColor = debugColor,
            },
            walkable = false
        };
    }
}
