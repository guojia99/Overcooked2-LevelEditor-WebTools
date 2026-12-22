using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using LevelEditor;

public static class SceneLayoutApplier
{
    private static readonly string[] ThemeBackgroundPrefabNames = {
        "Sky", "raft_water", "dynamic_raft_water", "Water_01", "alien_gue", "sand_01",
        "poolwater_01", "poolwater_02", "h9_pool_water_01", "water", "water_01",
        "p_dlc4_water_01", "p_dlc5_camp_water", "p_dlc5_camp_river",
        "p_dlc10_water_01", "p_dlc13_water_02", "city_water",
    };

    /// <summary>最近一次 Apply 成功后："new:…" 文档 id → 本会话真实 "u:&lt;InstanceID&gt;"。
    /// 供 LayoutEditorPartLevelStore 在写回后重导出盖章时反查（key = new:，value = u:）。
    /// Apply 开始时清空；失败路径保持清空（null 表示本次无新建）。</summary>
    public static Dictionary<string, string> LastNewIdRemap;

    public static string Apply(LayoutDocumentDto document, float snapStep, bool syncWalkable, bool itemsOnly = false)
    {
        return Apply(document, snapStep, syncWalkable, itemsOnly ? "items" : null);
    }

    /// <summary>
    /// <paramref name="only"/> scopes the write-back to one layer:
    /// null = full, "items" = gameplay items only, "decor" = decor only,
    /// "floors" = floors/background + surface items only.
    /// </summary>
    public static string Apply(LayoutDocumentDto document, float snapStep, bool syncWalkable, string only,
        Action beforeSave = null)
    {
        // 必须在开场景、删物件、烘焙、SaveScene 之前拒绝。请求可能在编辑模式入队，
        // 主线程泵执行时编辑器已经进了 Play。
        var playBlock = LayoutEditorSafety.PlayModeWriteBlockReason();
        if (!string.IsNullOrEmpty(playBlock))
            return playBlock;

        LastNewIdRemap = null;
        LayoutEditorLayoutMigrations.BeginApply();
        if (document == null || document.items == null)
            return "Empty layout document.";

        // 本次写回的告警收集起点：绑定丢弃等经 LayoutEditorLog.RecordApplyWarning
        // 入列，由 HTTP 响应透传给 web 状态栏。
        LayoutEditorLog.BeginApply();

        document.items = PruneThemeBackgroundItems(document.items);

        var scene = EditorSceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(document.sceneAssetPath) && scene.path != document.sceneAssetPath)
        {
            if (!System.IO.File.Exists(document.sceneAssetPath))
                return "Scene not found: " + document.sceneAssetPath;
            EditorSceneManager.OpenScene(document.sceneAssetPath);
            scene = EditorSceneManager.GetActiveScene();
        }

        var nativeInfo = LayoutEditorLevelInfoResolver.ResolveForScene(scene.path);
        LayoutEditorOrderSequenceBake.PreparedSequence preparedOrders;
        try { preparedOrders = LayoutEditorOrderSequenceBake.Prepare(nativeInfo); }
        catch (Exception ex) { return "订单顺序预检失败，尚未修改场景：" + ex.Message; }
        if (nativeInfo != null && nativeInfo.levelType != LevelEditorStub.LevelInfoSO.LevelType.Campaign)
        {
            if (document.partLevel != null && document.partLevel.enabled)
                return "Web 分 P 与原生 Dynamic/Horde 模式不可混用。";
            var nativeError = LayoutEditorNativeModeValidation.ValidateScene(scene, nativeInfo);
            if (nativeError != null)
                return nativeError;
        }
        if (!LayoutEditorSafety.PrepareSceneForApply())
            return LayoutEditorSafety.LastError;

        // 摇杆组绑定登记：StubIO 的 Terminal 空绑定分支据此跳过「降级为普通
        // 道具」（绑定由 PilotGroupBakery 在烘焙期直写，晚于物品首轮 Apply）。
        PilotGroupBakery.BeginApply(document);

        var before = SceneLayoutExporter.ExportFromScene();
        // 写回历史：此刻场景已打开且未做任何改动，取写回前语义快照（stripped 状态，
        // 与 SaveScene 后的 after 快照状态一致）。
        LayoutEditorWriteBackHistory.SupplySemanticBefore(document.sceneAssetPath);
        if (only == null && document.hasCeilingHeight)
        {
            var ceilingError = ApplyCeilingHeight(document.ceilingHeight);
            if (!string.IsNullOrEmpty(ceilingError))
                return ceilingError;
        }
        RemoveUnmatchedSceneItems(before, document.items, only);
        // 分 P：布局期确保 slot 根存在并归零（世界坐标 == 设计坐标）；
        // park/转场烘焙在收尾 PartTransitionBakery.Sync 统一处理。
        PartTransitionBakery.EnsureSlotRoots(document);

        // 一次性迁移：旧关卡茶杯回收台 returnClean=true -> false（详见
        // LayoutEditorLayoutMigrations；标记在 SaveScene 成功后落盘）。
        if (only == null || only == "items")
            LayoutEditorLayoutMigrations.ApplyBeforeWriteBack(document);

        var usedSceneObjectIds = new HashSet<int>();
        var createdObjects = new Dictionary<string, GameObject>();
        // 写回防堆叠守卫：同 prefab 且 XYZ 完全同落点的多条 item 是重复数据
        // （web 画布完全重叠视觉不可见；或两条 item 撞同一场景对象时旧兜底会再
        // 新建一份）。全部写入会随「写回→导出→再写回」循环成倍克隆（test12 大炮
        // 堆叠根因）。保留首条，其余跳过并打链路日志定位来源。
        // 注意必须比较 Y：同 XZ 不同高度（多层关卡、墙面立柱）是合法摆设，
        // 仅比 XZ 会静默丢件（莲花烛误删事故）。
        var placedFootprint = new Dictionary<string, Vector3>();
        foreach (var item in document.items)
        {
            if (item == null)
                continue;

            if (item.stubKind == "Collision")
            {
                if (item.airSlope)
                    ApplyAirSlopeItem(item, snapStep, usedSceneObjectIds, createdObjects);
                else
                    ApplyCollisionItem(item, snapStep, usedSceneObjectIds, createdObjects);
                continue;
            }

            if (string.IsNullOrEmpty(item.prefabAssetPath) && string.IsNullOrEmpty(item.prefabGuid))
            {
                Debug.LogWarning("[LayoutEditor] Apply: item skipped — no prefabAssetPath or prefabGuid (displayName: " + (item.displayName ?? "?") + ")");
                continue;
            }

            var assetPath = item.prefabAssetPath;
            if (string.IsNullOrEmpty(assetPath) && !string.IsNullOrEmpty(item.prefabGuid))
                assetPath = AssetDatabase.GUIDToAssetPath(item.prefabGuid);

            if (string.IsNullOrEmpty(assetPath))
            {
                Debug.LogWarning("[LayoutEditor] Apply: item skipped — cannot resolve asset path (displayName: " + (item.displayName ?? "?") + ", guid: " + (item.prefabGuid ?? "?") + ")");
                continue;
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                LayoutEditorLog.LogWarning("[Applier] item skipped — prefab not found at " + assetPath + " (displayName: " + (item.displayName ?? "?") + ")");
                continue;
            }

            // 随机箱链路追踪：Dispenser 类物品走了哪条路径（新建/匹配现有）
            if (item.stubKind == "Dispenser")
                LayoutEditorLog.Log("[随机箱链路] Applier: " + (item.displayName ?? "?") + " id=" + (item.instanceId ?? "?")
                    + " prefab=" + System.IO.Path.GetFileName(assetPath)
                    + (item.instanceId != null && item.instanceId.StartsWith("new:", StringComparison.Ordinal) ? " → 新建" : " → 匹配现有"));

            var itemSnap = SnapStepForItem(item, snapStep);
            var pos = item.localPosition != null ? item.localPosition.ToVector3() : Vector3.zero;
            pos = SnapVector(pos, itemSnap);
            var rotY = item.localRotationY;

            // New instances are placed by world position: the doc's parentPath
            // may resolve to a parent whose offset differs from the source scene
            // (e.g. Art/Ground/Left at x=-12.8) or was just created at the origin
            // by FindOrCreatePath — localPosition alone would shift the item.
            Vector3? worldPos = null;
            if (item.worldPosition != null)
            {
                var wp = item.worldPosition.ToVector3();
                wp.x = SnapScalar(wp.x, itemSnap);
                wp.z = SnapScalar(wp.z, itemSnap);
                worldPos = wp;
            }

            // ---- 防堆叠守卫（见上方注释）----
            // 分 P：不同阶段的物件设计坐标天然相同（P1/P2 同位桌台是常态），
            // 守卫键必须带 partId，否则 P2 的同位物件会被当重复静默跳过。
            {
                var guardPos = worldPos.HasValue
                    ? new Vector3(worldPos.Value.x, worldPos.Value.y, worldPos.Value.z)
                    : pos;
                var guardKey = (item.partId ?? "base") + "|" + (item.prefabGuid ?? item.prefabAssetPath ?? "");
                Vector3 prevPos;
                if (placedFootprint.TryGetValue(guardKey, out prevPos)
                    && Mathf.Abs(prevPos.x - guardPos.x) < 0.01f
                    && Mathf.Abs(prevPos.y - guardPos.y) < 0.01f
                    && Mathf.Abs(prevPos.z - guardPos.z) < 0.01f)
                {
                    LayoutEditorLog.LogWarning("[写回链路] 防堆叠守卫：跳过重复条目 "
                        + (item.displayName ?? "?") + " id=" + (item.instanceId ?? "?")
                        + " prefab=" + System.IO.Path.GetFileName(assetPath)
                        + "（同 prefab 同落点，本次写回已处理一条；web 画布重叠不可见的重复数据）");
                    continue;
                }
                placedFootprint[guardKey] = guardPos;
            }

            if (item.instanceId != null && item.instanceId.StartsWith("new:", StringComparison.Ordinal))
            {
                var created = CreateInstance(item, prefab, assetPath, pos, rotY, worldPos);
                if (created != null)
                    createdObjects[item.instanceId] = created;
            }
            else
            {
                var t = FindItemTransform(item);
                if (t != null && LayoutEditorStubIO.IsUnderManagerEnvironment(t))
                {
                    // 管理器环境 rig 物体（CheatManager/RatManager 等）禁止被物品匹配
                    // （stale u:/路径兜底误命中时会在 rig 上钉物品组件，Play Init NRE
                    // 中断全部初始化——2026-09-28 test_juice 事故）；按未匹配处理，
                    // 走 CreateInstance 在 Design/ 下重建正确物品。
                    LayoutEditorLog.LogWarning("[LayoutEditor] 物品 " + (item.displayName ?? "?") +
                        " 误匹配到管理器环境物体 " + t.name + "——跳过并在 Design/ 下重建");
                    t = null;
                }
                if (t != null)
                {
                    var objectId = t.gameObject.GetInstanceID();
                    if (!usedSceneObjectIds.Contains(objectId))
                    {
                        usedSceneObjectIds.Add(objectId);
                    ReparentPartItem(t, item, assetPath);
                    Undo.RecordObject(t, "Layout Editor Move");
                    if (PartTransitionBakery.HasPartScope(item.partId) && item.worldPosition != null)
                    {
                        var wpPart = item.worldPosition.ToVector3();
                        wpPart.x = SnapScalar(wpPart.x, itemSnap);
                        wpPart.z = SnapScalar(wpPart.z, itemSnap);
                        t.position = wpPart;
                    }
                    else if (worldPos.HasValue)
                    {
                        t.position = worldPos.Value;
                    }
                    else
                    {
                        var posFull = item.localPosition != null ? item.localPosition.ToVector3() : t.localPosition;
                        posFull.x = SnapScalar(posFull.x, itemSnap);
                        posFull.z = SnapScalar(posFull.z, itemSnap);
                        t.localPosition = posFull;
                    }
                    // X/Z 全量应用（web 权威）：JsonUtility 无法区分「字段缺省」与 0，
                    // 保留场景值的回退会让「旋转后归零」永远无法落盘。水面 quad 的
                    // x=90 由 web enrichItem 迁移强制携带，不怕被 0 冲掉。
                    t.localEulerAngles = new Vector3(item.localRotationX, rotY, item.localRotationZ);
                    ApplyItemScale(t, item);
                    LayoutEditorStubIO.ApplyStub(t.gameObject, item);
                    EnsureUniqueSiblingName(t);
                    if (!string.IsNullOrEmpty(item.instanceId))
                        createdObjects[item.instanceId] = t.gameObject;
                    continue;
                    }
                }

                var created = CreateInstance(item, prefab, assetPath, pos, rotY, worldPos);
                if (created != null && !string.IsNullOrEmpty(item.instanceId))
                    createdObjects[item.instanceId] = created;
            }
        }

        EnsurePartScopedItemHierarchy(document, createdObjects);

        // Second pass: teleportal exit pairing and serving station plate return binding
        // need both referenced objects to exist.
        foreach (var item in document.items)
        {
            if (item == null)
                continue;

            var isTeleportal = item.stubKind == "Teleportal" && item.teleportal != null;
            var isServing = item.stubKind == "ServingStation" && item.servingStation != null;
            var isTerminal = item.stubKind == "Terminal" && item.terminal != null;
            var isHeatedOven = item.stubKind == "HeatedOven" && item.heatedOven != null;
            var isMarkerLight = item.stubKind == "MarkerLight";
            if (!isTeleportal && !isServing && !isTerminal && !isHeatedOven && !isMarkerLight)
                continue;

            GameObject go;
            if (string.IsNullOrEmpty(item.instanceId) || !createdObjects.TryGetValue(item.instanceId, out go))
            {
                var t = FindItemTransform(item);
                go = t != null ? t.gameObject : null;
            }
            if (go == null)
                continue;

            if (isTeleportal)
                LayoutEditorStubIO.ApplyTeleportalExit(go, item.teleportal.exitPortalInstanceId ?? "", createdObjects);
            else if (isTerminal)
                LayoutEditorStubIO.ApplyTerminalPilotable(go, item.terminal.pilotableObjectInstanceId ?? "", createdObjects);
            else if (isMarkerLight)
                LayoutEditorStubIO.ApplyMarkerJoystickLink(go,
                    item.markerLight != null ? (item.markerLight.joystickInstanceId ?? "") : "",
                    createdObjects);
            else if (isHeatedOven)
                LayoutEditorStubIO.ApplyHeatedOvenHeatSource(go, item.heatedOven.heatedStationInstanceId ?? "", createdObjects);
            else
                LayoutEditorStubIO.ApplyServingStationPlateReturns(go, item.servingStation.plateReturnInstanceIds, createdObjects);
        }

        // Second pass (cont.): document-level switch links (按钮 → 断头台/饮料机/酱料机)。
        // 只在文档携带链接时写入；空/缺失时不动场景里既有的联动（避免误清手工配置）。
        // buttonEvents 一并传入：配了事件组的开关抑制直发广播（按压只走事件组）。
        LayoutEditorStubIO.ApplySwitchLinks(document.switchLinks, createdObjects, document.buttonEvents);
        ConveyorAnimationBakery.Sync(scene, document, createdObjects);

        if (only == null)
        {
            var headLightError = ChefHeadLightBakery.Sync(
                scene, document.chefHeadLightsEnabled, document.chefHeadLightRange);
            if (!string.IsNullOrEmpty(headLightError))
                return headLightError;
        }

        // 世界地图装饰（bundle map/ 家族，如 dlc08 绳栏）：烘焙运行时强制展开组件
        // （游戏编译，随场景保存）。全场景扫描、幂等，scoped writes 同样执行。
        LayoutEditorStubIO.BakeWorldMapDressing();

        // Snap floors with the web-sent precision (default 0.01). Floor centers sit on
        // half-cell (0.6) multiples, which are also multiples of that precision, so the
        // round trip is lossless. Snapping to full GridCellSize (1.2) would shift
        // even-sized floors by half a cell, breaking flush adjacency.
        if (only == null || only == "floors")
        {
            ApplyFloors(document, snapStep, createdObjects);
            if (syncWalkable)
                SyncWalkableToFloors(document, snapStep, createdObjects);
        }

        // Camera background/FOV + Art/Lights colors — full writes only (scoped writes
        // never touch the camera or the lights).
        string cameraLightError = null;
        if (only == null)
        {
            cameraLightError = ApplyCameraInfo(document.cameraInfo);
            var lightsError = ApplyLights(document.lights);
            if (!string.IsNullOrEmpty(lightsError))
            {
                cameraLightError = string.IsNullOrEmpty(cameraLightError)
                    ? lightsError
                    : cameraLightError + "; " + lightsError;
            }

            if (document.chefHeadLightsEnabled)
                ChefDarkEnvironmentBakery.ApplyDark();
            else if (ChefDarkEnvironmentBakery.NeedsTemplateEnvironmentRestore())
                ChefDarkEnvironmentBakery.ApplyTemplateDefault();
        }

        // Bake animation groups into the scene — full writes only (scoped writes never
        // touch the scene's existing anim groups). The scene itself (group roots +
        // Animator + TriggerQueue/TriggerTimer + controller/clips) is the single
        // source of truth: no external JSON config is kept.
        string bakeError = null;
        if (only == null && document.AnimControls != null)
        {
            // 按钮联动 phase 1：为被绑定的动画组覆写 start/end 触发器（须在烘焙前）。
            if (document.buttonLinks != null)
                ButtonLinkBakery.PrepareGroups(document);

            // Remap "new:" group member IDs to the real Unity IDs of objects created this pass.
            foreach (var group in document.AnimControls.groups ?? new AnimGroupDto[0])
            {
                if (group == null) continue;
                RemapNewIds(group.itemInstanceIds, createdObjects);
                RemapNewIds(group.floorInstanceIds, createdObjects);
                RemapNewIds(group.objectInstanceIds, createdObjects);
                if (group.doorMotions != null)
                {
                    var motionIds = new string[group.doorMotions.Length];
                    for (int mi = 0; mi < group.doorMotions.Length; mi++)
                        motionIds[mi] = group.doorMotions[mi] == null ? null : group.doorMotions[mi].instanceId;
                    RemapNewIds(motionIds, createdObjects);
                    for (int mi = 0; mi < group.doorMotions.Length; mi++)
                        if (group.doorMotions[mi] != null) group.doorMotions[mi].instanceId = motionIds[mi];
                }
            }

            // 摇杆操控组（groupKind="pilot"）：原版 PilotMovement 刚体驾驶烘焙。
            // 先于动画组——冲突成员（同属两族）在此从动画组移除，动画组随后
            // 烘焙的成员列表即已干净。
            var pilotError = PilotGroupBakery.Sync(scene, document, createdObjects);
            if (!string.IsNullOrEmpty(pilotError))
            {
                LayoutEditorLog.LogWarning(pilotError);
                bakeError = string.IsNullOrEmpty(bakeError) ? pilotError : bakeError + "; " + pilotError;
            }

            bakeError = AnimGroupBakery.Sync(scene, document.AnimControls, document, createdObjects);
            if (!string.IsNullOrEmpty(bakeError))
                LayoutEditorLog.LogWarning(bakeError);

            // 按钮联动 phase 2：动画组烘焙完成后创建逻辑 helper 并接线（组根须已存在）。
            if (document.buttonLinks != null)
            {
                var blError = ButtonLinkBakery.Sync(scene, document, createdObjects);
                if (!string.IsNullOrEmpty(blError))
                {
                    LayoutEditorLog.LogWarning(blError);
                    bakeError = string.IsNullOrEmpty(bakeError) ? blError : bakeError + "; " + blError;
                }
            }

            // 按钮事件组：独立的按钮逻辑 helper（Design/Button Event Logic），
            // 事件目标为伪根（按名字广播），done 中继写到目标伪根（Play 期挂到 child）。
            if (document.buttonEvents != null)
            {
                var beError = ButtonEventBakery.Sync(scene, document, createdObjects);
                if (!string.IsNullOrEmpty(beError))
                {
                    LayoutEditorLog.LogWarning(beError);
                    bakeError = string.IsNullOrEmpty(bakeError) ? beError : bakeError + "; " + beError;
                }
            }

            // 动画组含可行走面（地板成员 / walkable 物品成员）时，自动关闭
            // disableDynamicParenting：宿主 DynamicLandscapeParenting 在该开关
            // 为 true 时自毁，玩家/食材不会父挂载到组根 ObjectContainer 上，
            // 表现为「地板走了人留在原地」。单向自动（只关不开）。
            AutoEnableDynamicParenting(scene, document);
        }

        // 同轴按钮组：独立逻辑 helper（Design/Coaxial Logic），仅全量写回
        // （scoped writes 不携带 coaxialLinks，场景既有组不动）。
        if (only == null && document.coaxialLinks != null)
        {
            var coaxError = CoaxialButtonBakery.Sync(scene, document, createdObjects);
            if (!string.IsNullOrEmpty(coaxError))
            {
                LayoutEditorLog.LogWarning(coaxError);
                bakeError = string.IsNullOrEmpty(bakeError) ? coaxError : bakeError + "; " + coaxError;
            }
        }

        // 随机触发器：独立逻辑 helper（Design/RandomTrigger Logic），仅全量写回
        // （scoped writes 不携带 randomTriggers，场景既有节点不动）。
        if (only == null && document.randomTriggers != null)
        {
            var rtError = RandomTriggerBakery.Sync(scene, document, createdObjects);
            if (!string.IsNullOrEmpty(rtError))
            {
                LayoutEditorLog.LogWarning(rtError);
                bakeError = string.IsNullOrEmpty(bakeError) ? rtError : bakeError + "; " + rtError;
            }
        }

        // 按钮控速 / 生成器批次：独立逻辑 helper（Design/Speed Logic）。数据在
        // items（speedControl/startByButton）+ switchLinks（触发源）。步带属 floor
        // 层（rides along floors 作用域文档），故 floors 作用域同样烘焙（前端该
        // 作用域已携带 switchLinks）；decor 作用域不含任何目标层，跳过。
        // CleanupStale 仅全量（部分文档≠删除意图）。
        if (only == null || only == "items" || only == "floors")
        {
            var scError = SpeedControlBakery.Sync(scene, document, createdObjects, only == null);
            if (!string.IsNullOrEmpty(scError))
            {
                LayoutEditorLog.LogWarning(scError);
                bakeError = string.IsNullOrEmpty(bakeError) ? scError : bakeError + "; " + scError;
            }
        }

        // 燃烧弹射器波次时序：Design/Burner Logic 定时器烘焙（item.burner.waves 权威；
        // 仅全量写回；含旧式根级 BurnerTrigger 接管迁移）。须在 ApplyStub（写
        // targetPositions）之后的二轮绑定之后执行——落点与时序同文档到达。
        if (only == null)
        {
            var burnerError = BurnerScheduleBakery.Sync(scene, document, createdObjects);
            if (!string.IsNullOrEmpty(burnerError))
            {
                LayoutEditorLog.LogWarning(burnerError);
                bakeError = string.IsNullOrEmpty(bakeError) ? burnerError : bakeError + "; " + burnerError;
            }
        }

        // HUD 订单上限：按 LevelInfoSO.maxOrderCount 烘焙 RecipeFlowGUI /
        // KitchenFlowControllerBase 覆盖（n>5 时真机 HUD 桌号池与出单上限的必需数据）。
        {
            var hudWarn = LayoutEditorHudOrderLimits.BakeActiveScene();
            if (!string.IsNullOrEmpty(hudWarn))
            {
                LayoutEditorLog.LogWarning(hudWarn);
                bakeError = string.IsNullOrEmpty(bakeError) ? hudWarn : bakeError + "; " + hudWarn;
            }
        }

        // 主网格半宽：2026-09-12 起场景 GridManager 为唯一权威存储（LevelInfoSO 禁改），
        // 写回无需再烘焙——配置经关卡配置弹窗（UpdateLevelInfo）在场景打开时即时写入场景。

        // 烤菜烤盘 / 火锅大锅：食材由前端锅具管理或菜谱自动填充写入，写回时不再追加。
        // After mutating placeholder transforms, persist with the canonical Tools workflow:
        // Toggle Prepare For Building (strip temp-loaded children so they aren't baked into the
        // saved scene) -> Save to disk -> Reload Pseudo Assets (re-load children, restore UI).
        // Groups that failed to bake are reported but never prevent the save — a write-back
        // that does not persist to disk is worse than a partial one.
        // 分 P 收尾：slot 根 park（P2+ 停放偏移）+ 转场 Animator/时间轴链/清理载体
        // 烘焙 + 已删阶段残留清理。必须在全部物件/地板/动画组 pass 之后、SaveScene 之前。
        try
        {
            PartTransitionBakery.Sync(scene, document);
        }
        catch (System.Exception e)
        {
            // 烘焙失败不吞写回：场景已一致（slot 结构/物件已就位），告警定位。
            LayoutEditorLog.LogWarning("[PartLevel] 转场烘焙失败（场景物件已写回）：" + e.Message);
        }

        // 开关 / 压力地板调色：在全部重挂（动画组/分 P）之后按最终路径重建 helper。
        // 颜色存 helper 组件 + SwitchTint| tag；运行时/编辑器预览由 CustomStub.SwitchTint 消费。
        if (only == null || only == "items")
        {
            var liveTintPaths = new HashSet<string>();
            for (int i = 0; i < document.items.Length; i++)
            {
                var item = document.items[i];
                if (item == null) continue;
                var kindName = item.stubKind;
                if (string.IsNullOrEmpty(kindName))
                {
                    if (item.pressureSwitch != null) kindName = "PressureSwitch";
                    else if (item.switchStub != null) kindName = "Switch";
                }
                if (kindName != "Switch" && kindName != "CannonSwitch" && kindName != "PressureSwitch")
                    continue;
                var tintGo = ResolveItemGo(item, createdObjects);
                if (tintGo == null) continue;

                string idleColor = null;
                string pressedColor = null;
                if (kindName == "PressureSwitch" && item.pressureSwitch != null)
                {
                    idleColor = item.pressureSwitch.idleColor;
                    pressedColor = item.pressureSwitch.pressedColor;
                }
                else if (item.switchStub != null)
                {
                    idleColor = item.switchStub.idleColor;
                    pressedColor = item.switchStub.pressedColor;
                }
                LayoutEditorStubIO.ApplySwitchTint(tintGo, idleColor, pressedColor);
                if (!string.IsNullOrEmpty(idleColor) || !string.IsNullOrEmpty(pressedColor))
                    liveTintPaths.Add(LayoutEditorHierarchy.GetHierarchyPath(tintGo.transform));
            }
            if (only == null)
                LayoutEditorStubIO.CleanupSwitchTintHelpers(liveTintPaths);
            LayoutEditorStubIO.InvalidateSwitchTintCache();
        }

        var steamerLevelInfo = LayoutEditorLevelInfoResolver.ResolveForScene(document.sceneAssetPath);
        if (steamerLevelInfo != null)
            LayoutEditorSteamerFill.SyncSteamerIngredients(steamerLevelInfo);
        LayoutEditorPancakeFill.SyncForScene(scene, steamerLevelInfo);
        if (steamerLevelInfo != null)
        {
            var modeError = LayoutEditorLevelModeStore.SyncSavedForScene(document.sceneAssetPath);
            if (modeError != null)
                return "模式配置同步失败，未保存场景：" + modeError;
        }
        // 订单顺序（4.0.0.18（原 4.7.0））：order_seq~/order_seq.json 为权威，写回幂等烘焙/清理
        // 场景载体（组件 + tag）；失败拒绝保存，避免静默导出部分序列。
        if (steamerLevelInfo != null)
        {
            try
            {
                var orderSeqWarn = LayoutEditorOrderSequenceBake.ApplyPreparedForOpenScene(steamerLevelInfo, preparedOrders);
                if (orderSeqWarn != null)
                    return orderSeqWarn;
            }
            catch (System.Exception e)
            {
                return "订单顺序烘焙失败，未保存场景；内存布局可能已改动，请重新加载核实：" + e.Message;
            }
        }
        // 分料机 2026-11 字段迁移（outputPrefab -> outputPrefabSO）：必须在 SaveScene 前。
        LayoutEditorIngredientSplitterMigration.MigrateOpenScene();
        if (beforeSave != null)
            beforeSave();
        if (nativeInfo != null && nativeInfo.levelType != LevelEditorStub.LevelInfoSO.LevelType.Campaign)
        {
            var nativeError = LayoutEditorNativeModeValidation.ValidateScene(scene, nativeInfo);
            if (nativeError != null)
                return "未保存：" + nativeError;
        }
        var removedMissingScripts = LayoutEditorMissingScriptCleanup.RemoveMissingScripts(scene);
        if (removedMissingScripts > 0)
            LayoutEditorLog.Log("[Applier] 清理 Missing Script 组件: " + removedMissingScripts);
        try
        {
            LayoutEditorPseudoReload.SaveScenePrepared(scene, false);
            AssetDatabase.SaveAssets();
        }
        catch (Exception ex)
        {
            LayoutEditorLayoutMigrations.DiscardPending();
            LayoutEditorPseudoReload.TryRestoreWritePreview();
            return "写回保存失败：" + ex.Message;
        }
        LayoutEditorLayoutMigrations.CommitPending();
        // 写回历史：SaveScene 后、Reload 前（stripped 状态）取写回后语义快照；
        // killplane 随后的同款调用会覆盖为累计状态。
        LayoutEditorWriteBackHistory.SupplySemanticAfter(document.sceneAssetPath);
        LayoutEditorPseudoReload.ReloadPseudoAssetsFull();
        // 初始关闭开关的编辑态预览：child 刚由 Reload 重建（prefab 默认绿材质），
        // 此处补关闭色（Play/真机开局由 CustomStub SwitchStartVisual 接管）。
        LayoutEditorStubIO.ApplySwitchStartVisualsInActiveScene();

        // Reload 会从 bundle 重建伪 prefab child（EditorGridSnap 的 X/Z 约束随之复位），
        // 写回末尾即时解除断头台/石炉台的半格约束，防编辑模式每帧拉回整格。
        LayoutEditorGridSnapGuard.RelaxGridSnapOnScene();

        // 分 P 盖章用：导出本次 "new:" → 会话 "u:" 换算表（场景已保存，含部分失败路径）。
        if (createdObjects.Count > 0)
        {
            var remap = new Dictionary<string, string>();
            foreach (var kv in createdObjects)
            {
                if (kv.Key == null || !kv.Key.StartsWith("new:", System.StringComparison.Ordinal))
                    continue;
                if (kv.Value == null)
                    continue;
                remap[kv.Key] = "u:" + kv.Value.GetInstanceID();
            }
            LastNewIdRemap = remap;
        }

        var partialError = cameraLightError;
        if (!string.IsNullOrEmpty(bakeError))
            partialError = string.IsNullOrEmpty(partialError) ? bakeError : partialError + "; " + bakeError;
        return string.IsNullOrEmpty(partialError)
            ? null
            : "部分写回失败（场景已保存）：" + partialError;
    }

    /// <summary>只通过场景序列化数据修改 KitchenLoaderManager，不修改游戏源码。
    /// OptionalFloat 未启用时自动启用，范围限制为 0~10。</summary>
    private static string ApplyCeilingHeight(float requested)
    {
        var loader = FindKitchenLoaderManager();
        if (loader == null)
            return "未找到 CampaignGameEnvironment/KitchenLoaderManager，无法修改 Ceiling Height。";

        var so = new SerializedObject(loader);
        var optional = so.FindProperty("m_ceilingHeight");
        if (optional == null)
            return "KitchenLoaderManager 缺少 m_ceilingHeight 字段。";
        var hasValue = optional.FindPropertyRelative("m_hasValue");
        var rawValue = optional.FindPropertyRelative("m_value");
        if (hasValue == null || rawValue == null)
            return "无法读取 KitchenLoaderManager 的 Ceiling Height 字段。";

        var value = Mathf.Clamp(requested, 0f, 10f);
        Undo.RecordObject(loader, "Layout Editor Ceiling Height");
        hasValue.boolValue = true;
        rawValue.floatValue = value;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(loader);
        return null;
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

    /// <summary>定位场景游戏相机：优先 tag=MainCamera，兜底第一个启用相机。</summary>
    private static Camera FindSceneCamera()
    {
        var cam = Camera.main;
        if (cam != null)
            return cam;

        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid())
            return null;
        foreach (var rootGo in scene.GetRootGameObjects())
        {
            cam = rootGo.GetComponentInChildren<Camera>();
            if (cam != null)
                return cam;
        }
        return null;
    }

    /// <summary>写回相机背景色（同时确保 clearFlags=SolidColor）、FOV 与出发点位置。
    ///  位置仅在 positionEdited=true 时写回 X/Z（Y 永不改动；防旧文档快照误移相机）。
    ///  位置写到 MultiplayerCamera 所在的相机根节点（而非 Camera.main 子物体）：
    ///  子物体上的 Animator（Camera.controller：PullBackIntro→Camera_Idle）运行时
    ///  每帧把 localPosition 钉在 0，写在子物体上的偏移 Play 时会被抹掉；
    ///  根节点摆放位由 CustomStub.CameraAuthoredOffset 以场景摆放位为跟随中心
    ///  （编辑器 Play 与真机同路径，按需 GetIdealLocation postfix）。子物体
    ///  localPosition 顺带清零，清掉旧版写回残留在子物体上的历史偏移。
    ///  X/Z 实际变化时给相机根节点烘焙 CameraOffset|<x>,<z> 载体 tag——
    ///  CustomStub.CameraAuthoredOffset 按需补丁的唯一门票（无 tag 的图零影响）。
    ///  运行时从不写这些值，改场景序列化即生效。</summary>
    private static string ApplyCameraInfo(CameraInfoDto info)
    {
        if (info == null)
            return null;

        var cam = FindSceneCamera();
        if (cam == null)
            return "场景中未找到游戏相机，背景色/FOV 未写入";

        var changed = false;
        Color bg;
        if (!string.IsNullOrEmpty(info.backgroundColor) &&
            ColorUtility.TryParseHtmlString(info.backgroundColor, out bg))
        {
            Undo.RecordObject(cam, "Layout Editor Camera");
            cam.backgroundColor = bg;
            cam.clearFlags = CameraClearFlags.SolidColor;
            changed = true;
        }
        if (info.fieldOfView > 0f)
        {
            Undo.RecordObject(cam, "Layout Editor Camera");
            cam.fieldOfView = Mathf.Clamp(info.fieldOfView, 1f, 179f);
            changed = true;
        }
        if (info.positionEdited && info.position != null)
        {
            var rig = cam.GetComponentInParent<MultiplayerCamera>();
            var targetT = rig != null ? rig.transform : cam.transform;
            var before = targetT.position;
            Undo.RecordObject(targetT, "Layout Editor Camera");
            var pos = targetT.position;
            pos.x = info.position.x;
            pos.z = info.position.z;
            targetT.position = pos;
            EditorUtility.SetDirty(targetT);
            if (targetT != cam.transform && cam.transform.localPosition != Vector3.zero)
            {
                Undo.RecordObject(cam.transform, "Layout Editor Camera");
                cam.transform.localPosition = Vector3.zero;
                EditorUtility.SetDirty(cam.transform);
            }
            // 相机偏移标记（CameraOffset|<x>,<z> 载体 tag，真机按需安装补丁的唯一
            // 门票）：仅在 X/Z 实际变化时写/更新。无实际变化（含误触步进后归零）保持
            // 原状——既有配置不丢，无配置的图也不会因一次空写回被标记。
            if (rig != null
                && (Mathf.Abs(pos.x - before.x) > 0.0005f || Mathf.Abs(pos.z - before.z) > 0.0005f))
            {
                LayoutEditorStubIO.SetCameraOffsetTag(rig.gameObject, pos.x, pos.z);
            }
            changed = true;
        }
        // 多镜头分屏 tag：与当前位置编辑解耦，每次写回都按 doc 状态同步。
        // 优先挂在 Camera 子物体（相机根上的 CameraOffset| 与 SplitScreen| 共用
        // 同一个 SpecificPseudoPrefabTag，同物体会互相覆盖）；同时清理旧版可能
        // 落在根节点的 SplitScreen|。
        var rigRoot = SceneLayoutExporter.FindCameraRigRoot(cam);
        LayoutEditorStubIO.ClearSplitScreenTag(cam.gameObject);
        if (rigRoot != null && rigRoot != cam.gameObject)
            LayoutEditorStubIO.ClearSplitScreenTag(rigRoot);
        if (info.splitScreen)
        {
            var hasAnyOffset = false;
            if (info.splitScreenCameras != null)
            {
                for (int i = 0; i < info.splitScreenCameras.Length; i++)
                {
                    if (info.splitScreenCameras[i] != null && info.splitScreenCameras[i].offset != null)
                    {
                        hasAnyOffset = true;
                        break;
                    }
                }
            }
            if (!hasAnyOffset)
            {
                // 没有逐镜头 offset（旧文档/MCP 精简写回）：只写 SplitScreen|1，
                // 让运行时按“主相机相对玩家平均位置”生成默认偏移。
                LayoutEditorStubIO.SetSplitScreenTag(cam.gameObject);
            }
            else
            {
                var cameras = new SplitScreenCameraDto[4];
                for (int i = 0; i < cameras.Length; i++)
                {
                    var src = info.splitScreenCameras != null && i < info.splitScreenCameras.Length
                        ? info.splitScreenCameras[i]
                        : null;
                    cameras[i] = new SplitScreenCameraDto
                    {
                        visible = src == null || src.visible,
                        offset = src != null && src.offset != null
                            ? new LayoutVector3 { x = src.offset.x, y = src.offset.y, z = src.offset.z }
                            : new LayoutVector3(),
                        fieldOfView = src != null ? src.fieldOfView : 0f,
                        size = src != null && src.size > 0f ? Mathf.Clamp(src.size, 0.25f, 4f) : 1f
                    };
                }
                LayoutEditorStubIO.SetSplitScreenTag(cam.gameObject, cameras);
            }
        }
        // 进场动画：intro=null 不动（旧文档/MCP 精简写回保护，防误清已有配置）；
        // mode="vanilla" 为显式恢复原版。烘焙/切换/禁用全在 CameraIntroBakery。
        string introWarning = null;
        if (info.intro != null)
            introWarning = CameraIntroBakery.Apply(cam, info.intro);
        if (changed)
            EditorUtility.SetDirty(cam);
        return introWarning;
    }

    /// <summary>写回 Art/Lights 非 prefab 灯光的颜色/强度/范围/启用状态。
    ///  按 hierarchyPath 匹配；场景缺失则新建（方向角用导出快照），
    ///  场景中多余的非 prefab 灯光（web 已删除）一并移除。</summary>
    private static string ApplyLights(LightInfoDto[] lights)
    {
        if (lights == null)
            return null;

        var keepPaths = new HashSet<string>();
        // FX 闪电灯由动画组烘焙拥有（创建/复用/清理），灯光面板不管理：
        // 无条件保留，避免写回时被当作“web 已删除”清掉。
        keepPaths.Add(AnimGroupBakery.FxLightPath);
        foreach (var dto in lights)
        {
            if (dto == null || string.IsNullOrEmpty(dto.hierarchyPath))
                continue;
            keepPaths.Add(dto.hierarchyPath);

            var t = LayoutEditorHierarchy.FindByPath(dto.hierarchyPath);
            var light = t != null ? t.GetComponent<Light>() : null;
            if (light == null)
            {
                var parentPath = ParentPathOf(dto.hierarchyPath);
                var leafName = LeafNameOf(dto.hierarchyPath);
                var parent = string.IsNullOrEmpty(parentPath)
                    ? null
                    : LayoutEditorHierarchy.FindOrCreatePath(parentPath);
                if (parent == null)
                    continue;
                var go = new GameObject(string.IsNullOrEmpty(leafName) ? "Light" : leafName);
                Undo.RegisterCreatedObjectUndo(go, "Layout Editor Light");
                go.transform.SetParent(parent, false);
                t = go.transform;
                if (dto.position != null)
                    t.position = dto.position.ToVector3();
                if (dto.eulerAngles != null)
                    t.eulerAngles = dto.eulerAngles.ToVector3();
                light = go.AddComponent<Light>();
            }
            else
            {
                if (dto.positionEdited && dto.position != null)
                {
                    Undo.RecordObject(t, "Layout Editor Light");
                    t.position = dto.position.ToVector3();
                    EditorUtility.SetDirty(t);
                }
                if (dto.rotationEdited && dto.eulerAngles != null)
                {
                    Undo.RecordObject(t, "Layout Editor Light");
                    t.eulerAngles = dto.eulerAngles.ToVector3();
                    EditorUtility.SetDirty(t);
                }
            }

            Undo.RecordObject(light, "Layout Editor Light");
            if (dto.lightType >= 0 && dto.lightType <= 4)
                light.type = (LightType)dto.lightType;
            Color c;
            if (!string.IsNullOrEmpty(dto.color) && ColorUtility.TryParseHtmlString(dto.color, out c))
                light.color = c;
            light.intensity = Mathf.Max(0f, dto.intensity);
            if (light.type == LightType.Spot || light.type == LightType.Point)
                light.range = Mathf.Max(0.01f, dto.range);
            if (light.type == LightType.Spot)
            {
                light.spotAngle = Mathf.Clamp(dto.spotAngle, 1f, 179f);
                LayoutEditorLightCompat.ApplyInnerSpotAngle(light, dto.innerSpotAngle);
            }
            light.enabled = dto.enabled;
            if (dto.shadows >= 0 && dto.shadows <= 2)
                light.shadows = (LightShadows)dto.shadows;
            light.shadowStrength = Mathf.Clamp01(dto.shadowStrength > 0f ? dto.shadowStrength : 1f);
            light.bounceIntensity = Mathf.Max(0f, dto.bounceIntensity > 0f ? dto.bounceIntensity : 1f);
            if (dto.lightmapping >= 0 && dto.lightmapping <= 4)
                light.lightmapBakeType = (LightmapBakeType)dto.lightmapping;
            EditorUtility.SetDirty(light);
        }

        RemoveUnmatchedSceneLights(keepPaths);
        return null;
    }

    /// <summary>删除 "Lights" 子树中不在文档里的非 prefab 灯光（web 侧已删除的）。</summary>
    private static void RemoveUnmatchedSceneLights(HashSet<string> keepPaths)
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;

        foreach (var rootGo in scene.GetRootGameObjects())
        {
            for (int i = 0; i < rootGo.transform.childCount; i++)
            {
                var child = rootGo.transform.GetChild(i);
                if (child.name != "Lights")
                    continue;
                RemoveUnmatchedLightsUnder(child, keepPaths);
            }
        }
    }

    private static void RemoveUnmatchedLightsUnder(Transform root, HashSet<string> keepPaths)
    {
        // Collect first: destroying while walking the hierarchy is unsafe.
        var doomed = new List<GameObject>();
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
            if (PrefabUtility.GetPrefabType(go) != PrefabType.None)
                continue;
            if (go.GetComponentInParent<LevelEditorStub.Stub>() != null)
                continue;
            if (go.GetComponent<Light>() == null)
                continue;
            if (keepPaths.Contains(LayoutEditorHierarchy.GetHierarchyPath(t)))
                continue;
            doomed.Add(go);
        }

        foreach (var go in doomed)
            Undo.DestroyObjectImmediate(go);
    }

    private static string ParentPathOf(string hierarchyPath)
    {
        if (string.IsNullOrEmpty(hierarchyPath))
            return null;
        var idx = hierarchyPath.LastIndexOf('/');
        return idx < 0 ? null : hierarchyPath.Substring(0, idx);
    }

    private static string LeafNameOf(string hierarchyPath)
    {
        if (string.IsNullOrEmpty(hierarchyPath))
            return null;
        var idx = hierarchyPath.LastIndexOf('/');
        return idx < 0 ? hierarchyPath : hierarchyPath.Substring(idx + 1);
    }

    /// <summary>Replace "new:" instance ids with the real Unity ids of objects created
    /// during this apply pass.</summary>
    private static void RemapNewIds(string[] ids, Dictionary<string, GameObject> createdObjects)
    {
        if (ids == null) return;
        for (int i = 0; i < ids.Length; i++)
        {
            var id = ids[i];
            if (string.IsNullOrEmpty(id) || !id.StartsWith("new:", StringComparison.Ordinal)) continue;
            GameObject created;
            if (createdObjects.TryGetValue(id, out created) && created != null)
                ids[i] = "u:" + created.GetInstanceID();
        }
    }

    /// <summary>可移动火锅/可推动载具 prefab（prefabAssetPath 全路径判定；与 web
    /// editor/items.ts 的 pushable id 集合镜像——新增可推动道具时两处同步扩）。</summary>
    private static readonly string[] PushablePotPrefabPaths = new[]
    {
        "Assets/commonW1/prefabs/web/hotpot/web_utensil_large_pot_01_pushable.prefab",
        "Assets/commonW1/prefabs/web/hotpot/web_dlc10_pushable_object.prefab",
        // 历史场景的裸载具（web 已迁移到可推动大火锅包装器，此处防直写漏网）
        "Assets/common03/prefabs/core/mechanisms/pushable_object.prefab",
    };

    private static bool IsPushablePotAssetPath(string path)
    {
        for (int i = 0; i < PushablePotPrefabPaths.Length; i++)
        {
            if (string.Equals(path, PushablePotPrefabPaths[i], System.StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>动画组含可行走面（floorInstanceIds 非空，或 itemInstanceIds 里有
    /// walkable 物品成员——如地砖岛），或场景含可移动火锅（可推动载具是
    /// ObjectContainer/IParentable，联机推锅人 chef 的父挂载走动态 parenting 链路）
    /// 时，把关卡 LevelInfoSO.disableDynamicParenting 置 false（只自动关、绝不
    /// 自动开；开关本身仍在 web 关卡管理里可手动调）。
    /// 宿主侧链路：DynamicLandscapeParenting.Awake 检查该开关，false 时实体脚下
    /// 碰撞体向上递归找 IParentable（烘焙已挂在组根的 ObjectContainer）并
    /// SetParent —— 玩家/食材随动画组走。开关开着时 ClientChefSynchroniser 会
    /// 跳过服务器父挂载的应用：联机推锅人 avatar 永不挂到锅上 → 隔空推锅/鬼锅
    /// （2026-09-10 真机反馈，上游作者确认含 pushable 的关卡必须取消勾选）。</summary>
    private static void AutoEnableDynamicParenting(Scene scene, LayoutDocumentDto document)
    {
        try
        {
            var hasWalkSurface = false;
            // 分 P：阶段地板是随 slot 根移动的可行走面 —— 同样要求动态父挂载开启。
            if (PartTransitionBakery.IsPartEnabled(document) && document.floors != null)
            {
                foreach (var f in document.floors)
                {
                    if (f != null && PartTransitionBakery.HasPartScope(f.partId) && f.surfaceKind != "background")
                    {
                        hasWalkSurface = true;
                        break;
                    }
                }
            }
            foreach (var g in document.AnimControls.groups ?? new AnimGroupDto[0])
            {
                if (g == null) continue;
                if (g.floorInstanceIds != null && g.floorInstanceIds.Length > 0) { hasWalkSurface = true; break; }
                if (g.itemInstanceIds == null) continue;
                foreach (var id in g.itemInstanceIds)
                {
                    var item = document.items != null
                        ? System.Array.Find(document.items, x => x != null && x.instanceId == id)
                        : null;
                    if (item != null && item.walkable) { hasWalkSurface = true; break; }
                }
                if (hasWalkSurface) break;
            }

            var hasPushable = false;
            if (document.items != null)
            {
                foreach (var it in document.items)
                {
                    if (it != null && !string.IsNullOrEmpty(it.prefabAssetPath) && IsPushablePotAssetPath(it.prefabAssetPath))
                    {
                        hasPushable = true;
                        break;
                    }
                }
            }
            if (!hasWalkSurface && !hasPushable) return;

            var info = LayoutEditorLevelInfoResolver.ResolveForScene(scene.path);
            if (info == null || !info.disableDynamicParenting) return;

            Undo.RecordObject(info, "Layout Editor Enable Dynamic Parenting");
            info.disableDynamicParenting = false;
            EditorUtility.SetDirty(info);
            AssetDatabase.SaveAssets();
            var reason = hasWalkSurface && hasPushable ? "动画组含可行走面 + 场景含可移动火锅"
                : hasPushable ? "场景含可移动火锅" : "动画组含可行走面";
            LayoutEditorLog.Log("dynamic parenting: " + reason + "，已自动关闭 disableDynamicParenting（"
                + info.name + "）—— 玩家/食材将随动画组父挂载；联机推锅人 chef 将正确挂到锅上");
        }
        catch (Exception e)
        {
            // 自动开关失败不阻断写回（场景已保存优先）。
            LayoutEditorLog.LogWarning("anim group: 自动关闭 disableDynamicParenting 失败：" + e.Message);
        }
    }

    /// <summary>
    /// Regenerate the Ground-layer "Col_Floor" walkable colliders under Design/Collision so
    /// the walkable area matches the visible floor planes (gaps between floors become fall pits).
    /// </summary>
    private static void SyncWalkableToFloors(LayoutDocumentDto document, float snapStep,
        Dictionary<string, GameObject> createdObjects)
    {
        var collision = LayoutEditorHierarchy.FindOrCreatePath("Design/Collision");
        if (collision == null)
            return;

        // 动画组成员的 walkable 碰撞不能放静态 Design/Collision（不会跟随动画）。
        // 挂为物品自身的子物体：AnimGroupBakery 会把成员 re-parent 到组根并
        // 动画其 localPosition，子碰撞体随之一起移动。
        var moveMembers = new HashSet<string>();
        var moveFloorIds = new HashSet<string>();
        var pilotFloorIds = new HashSet<string>();
        if (document != null && document.AnimControls != null && document.AnimControls.groups != null)
        {
            foreach (var g in document.AnimControls.groups)
            {
                if (g == null) continue;
                if (g.itemInstanceIds != null)
                {
                    foreach (var id in g.itemInstanceIds)
                        if (!string.IsNullOrEmpty(id))
                            moveMembers.Add(id);
                }
                // 组内地板：airFloor 的碰撞盒对象本身就是被动画的成员（不能在静态
                // 路径清除/重建，否则烘焙器拿到死 id、岛走了碰撞留在原地）；solid
                // plane 的碰撞挂为 plane 子物体随组动。
                if (g.floorInstanceIds != null)
                {
                    foreach (var id in g.floorInstanceIds)
                    {
                        if (string.IsNullOrEmpty(id)) continue;
                        moveFloorIds.Add(id);
                        // 摇杆组地板：行走面 = 组根 PilotFloor 组合包围盒，不建
                        // 静态/成员级 Col_Floor。
                        if (g.groupKind == "pilot")
                            pilotFloorIds.Add(id);
                    }
                }
            }
        }
        // 组内地板当前的场景对象（airFloor 首轮入组时仍在 Design/Collision 下，
        // 必须先解析进保留集，下面的清除循环才不会把它当旧碰撞删掉）。
        var protectedFloorGos = new HashSet<GameObject>();
        if (document != null && document.floors != null && moveFloorIds.Count > 0)
        {
            foreach (var floor in document.floors)
            {
                if (floor == null || string.IsNullOrEmpty(floor.instanceId) ||
                    !moveFloorIds.Contains(floor.instanceId)) continue;
                var go = ResolveItemGo2(floor, createdObjects);
                if (go != null)
                    protectedFloorGos.Add(go);
            }
        }

        var toRemove = new List<GameObject>();
        for (int i = 0; i < collision.childCount; i++)
        {
            var c = collision.GetChild(i);
            if (c != null && IsEditorFloorCollider(c.gameObject) && !protectedFloorGos.Contains(c.gameObject))
                toRemove.Add(c.gameObject);
        }
        foreach (var go in toRemove)
            Undo.DestroyObjectImmediate(go);

        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer < 0)
            groundLayer = 9;

        if (document == null || document.floors == null)
            return;

        foreach (var floor in document.floors)
        {
            if (floor == null)
                continue;
            // Background planes are visual only — no walkable collider.
            if (floor.surfaceKind == "background")
                continue;
            // 分 P：可见 Plane 在 slot Ground 下（带 FloorScaleFromCells 缩放）；可行走
            // Col_Floor 挂在 Ground 上与 Plane 同级（localScale=1），ObjectContainer
            // 挂在 Col_Floor 上——勿挂在缩放过的 Plane 上，否则 DynamicLandscapeParenting
            // 父挂载会继承非均匀 scale 导致厨师形变（与静态 Design/Collision 路径一致）。
            var partFloor = PartTransitionBakery.HasPartScope(floor.partId);
            if (partFloor)
            {
                if (floor.airFloor)
                {
                    // 空气地板碰撞盒已由 ApplyAirFloorCollider 放在 slot Ground 下，随根移动。
                    continue;
                }
                var partFloorGo = ResolveItemGo2(floor, createdObjects);
                if (partFloorGo != null)
                {
                    var mountParent = partFloorGo.transform.parent;
                    if (mountParent == null)
                        mountParent = partFloorGo.transform;
                    for (int i = partFloorGo.transform.childCount - 1; i >= 0; i--)
                    {
                        var c = partFloorGo.transform.GetChild(i);
                        if (c != null && IsEditorFloorCollider(c.gameObject))
                            Undo.DestroyObjectImmediate(c.gameObject);
                    }
                    var planeOc = partFloorGo.GetComponent<ObjectContainer>();
                    if (planeOc != null)
                        Undo.DestroyObjectImmediate(planeOc);
                    var lp = floor.localPosition != null
                        ? floor.localPosition.ToVector3()
                        : partFloorGo.transform.localPosition;
                    lp.x = SnapScalar(lp.x, snapStep);
                    lp.z = SnapScalar(lp.z, snapStep);
                    for (int i = mountParent.childCount - 1; i >= 0; i--)
                    {
                        var c = mountParent.GetChild(i);
                        if (c == null || c == partFloorGo.transform)
                            continue;
                        if (!IsEditorFloorCollider(c.gameObject))
                            continue;
                        var clp = c.localPosition;
                        if (Mathf.Abs(clp.x - lp.x) < 0.02f && Mathf.Abs(clp.z - lp.z) < 0.02f)
                            Undo.DestroyObjectImmediate(c.gameObject);
                    }
                    float pw = floor.widthUnits > 0f ? floor.widthUnits : (floor.widthCells > 0 ? floor.widthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
                    float pd = floor.depthUnits > 0f ? floor.depthUnits : (floor.depthCells > 0 ? floor.depthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
                    float pWalkY = FloorWalkY(floor.localPosition != null ? floor.localPosition.y : 0f);
                    CreateColFloor(mountParent, groundLayer, lp.x, lp.z, pw, pd, pWalkY, floor.localRotationY);
                    continue;
                }
                // 解析失败退回静态路径兜底（下方公共路径）。
            }
            float cx = floor.worldPosition != null ? floor.worldPosition.x : (floor.localPosition != null ? floor.localPosition.x : 0f);
            float cz = floor.worldPosition != null ? floor.worldPosition.z : (floor.localPosition != null ? floor.localPosition.z : 0f);
            // Same snap as ApplyFloorTransform so Col_Floor stays glued to the visible plane
            // (otherwise the UI shows “空气地板” strips beside shifted floors).
            cx = SnapScalar(cx, snapStep);
            cz = SnapScalar(cz, snapStep);
            float w = floor.widthUnits > 0f ? floor.widthUnits : (floor.widthCells > 0 ? floor.widthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
            float d = floor.depthUnits > 0f ? floor.depthUnits : (floor.depthCells > 0 ? floor.depthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
            float walkY = FloorWalkY(floor.localPosition != null ? floor.localPosition.y : 0f);

            // 摇杆组地板：行走面 = 组根 PilotFloor 组合包围盒（PilotGroupBakery
            // 烘焙），不建静态/成员级 Col_Floor（避免双重碰撞）。空气地板成员
            // 的碰撞盒对象即成员（保留身份随组移动）；solid plane 清掉历史子
            // 碰撞（曾入动画组的残留）后跳过。
            if (pilotFloorIds.Contains(floor.instanceId))
            {
                if (floor.airFloor)
                    continue;
                var pfGo = ResolveItemGo2(floor, createdObjects);
                if (pfGo != null)
                {
                    for (int i = pfGo.transform.childCount - 1; i >= 0; i--)
                    {
                        var c = pfGo.transform.GetChild(i);
                        if (c != null && IsEditorFloorCollider(c.gameObject))
                            Undo.DestroyObjectImmediate(c.gameObject);
                    }
                }
                continue;
            }

            if (moveFloorIds.Count > 0 && moveFloorIds.Contains(floor.instanceId))
            {
                if (floor.airFloor)
                {
                    // 碰撞盒对象即动画成员（ApplyAirFloorCollider 已就位/归位），
                    // 不在静态路径重建。
                    continue;
                }
                var floorGo = ResolveItemGo2(floor, createdObjects);
                if (floorGo != null)
                {
                    // 清掉上一轮挂的子碰撞（退出动画组/改尺寸后重建）。
                    for (int i = floorGo.transform.childCount - 1; i >= 0; i--)
                    {
                        var c = floorGo.transform.GetChild(i);
                        if (c != null && IsEditorFloorCollider(c.gameObject))
                            Undo.DestroyObjectImmediate(c.gameObject);
                    }
                    CreateColFloorOnItem(floorGo.transform, groundLayer, cx, cz, w, d, walkY, floor.localRotationY);
                    continue;
                }
                // 对象解析失败（含 themed rect 无场景对象）：退回静态碰撞兜底。
            }
            CreateColFloor(collision, groundLayer, cx, cz, w, d, walkY, floor.localRotationY,
                floor.airFloor ? SceneFloorExporter.AirFloorColliderName : "Col_Floor");
        }

        // Also make surface-floor prefab items (ice tiles, walkways, …) walkable.
        // Raft planks are walkable:false; their solid Col_Floor comes from the raft floor rect above.
        if (document.items != null)
        {
            foreach (var item in document.items)
            {
                if (item == null || !item.walkable)
                    continue;
                // 压力开关（含莲花变体）是自带碰撞的可踩踏机制，不生成隐形 Col_Floor
                // （否则 Play 期莲花底下出现一块「空气地板」）。按 prefab id 匹配，
                // 兜底处理旧文档里 walkable=true 的历史数据。
                var itemId = !string.IsNullOrEmpty(item.prefabAssetPath)
                    ? System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath) : string.Empty;
                if (itemId.IndexOf("pressureswitch", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                float cx = item.worldPosition != null ? item.worldPosition.x : (item.localPosition != null ? item.localPosition.x : 0f);
                float cz = item.worldPosition != null ? item.worldPosition.z : (item.localPosition != null ? item.localPosition.z : 0f);
                float scx = item.localScale != null ? item.localScale.x : 1f;
                float scz = item.localScale != null ? item.localScale.z : 1f;
                if (scx <= 0f) scx = 1f;
                if (scz <= 0f) scz = 1f;
                float w = (item.footprint != null && item.footprint.cellsX > 0 ? item.footprint.cellsX : 1) * LayoutEditorCatalogLookup.GridCellSize * scx;
                float d = (item.footprint != null && item.footprint.cellsZ > 0 ? item.footprint.cellsZ : 1) * LayoutEditorCatalogLookup.GridCellSize * scz;
                float walkY = FloorWalkY(item.localPosition != null ? item.localPosition.y : 0f);

                var itemGo = ResolveItemGo(item, createdObjects);
                if (itemGo != null)
                {
                    // 清掉上一轮挂在物品下的子碰撞（改组/改尺寸后重建；物品退出动画组
                    // 时下面的静态路径会重新生成，这里避免残留双重碰撞）。
                    for (int i = itemGo.transform.childCount - 1; i >= 0; i--)
                    {
                        var c = itemGo.transform.GetChild(i);
                        if (c != null && IsEditorFloorCollider(c.gameObject))
                            Undo.DestroyObjectImmediate(c.gameObject);
                    }
                }

                if (itemGo != null && (moveMembers.Contains(item.instanceId ?? "")
                        || PartTransitionBakery.HasPartScope(item.partId)))
                    CreateColFloorOnItem(itemGo.transform, groundLayer, cx, cz, w, d, walkY, item.localRotationY);
                else
                    CreateColFloor(collision, groundLayer, cx, cz, w, d, walkY, item.localRotationY);
            }
        }
    }

    /// <summary>Resolve the scene GameObject for a walkable item: freshly created
    /// instances via createdObjects, existing ones via FindItemTransform.</summary>
    private static GameObject ResolveItemGo(LayoutItemDto item, Dictionary<string, GameObject> createdObjects)
    {
        GameObject go;
        if (createdObjects != null && !string.IsNullOrEmpty(item.instanceId) &&
            createdObjects.TryGetValue(item.instanceId, out go) && go != null)
            return go;
        var t = FindItemTransform(item);
        return t != null ? t.gameObject : null;
    }

    /// <summary>Resolve the scene GameObject for a floor rect (move-group members
    /// need it to attach their walkable collider as a child).</summary>
    private static GameObject ResolveItemGo2(FloorDto floor, Dictionary<string, GameObject> createdObjects)
    {
        GameObject go;
        if (createdObjects != null && !string.IsNullOrEmpty(floor.instanceId) &&
            createdObjects.TryGetValue(floor.instanceId, out go) && go != null)
            return go;
        var t = FindFloorTransform(floor);
        return t != null ? t.gameObject : null;
    }

    /// <summary>动画组成员的 walkable 碰撞：挂为物品子物体并补偿父级旋转/缩放
    /// （贴花地砖常带 rotX=90、scale≈1.05），使世界空间碰撞盒仍为
    /// axis-aligned 的 (w,0.4,d)、顶面在 walkY。父级被动画组动画驱动时随之移动。</summary>
    private static void CreateColFloorOnItem(Transform parent, int groundLayer, float cx, float cz, float w, float d, float walkY, float rotY)
    {
        var go = new GameObject("Col_Floor");
        Undo.RegisterCreatedObjectUndo(go, "Layout Editor Col_Floor (move)");
        go.layer = groundLayer;
        var t = go.transform;
        t.SetParent(parent, false);
        // 直接给世界位姿：物品自身可能带 rotX=90 等旋转，localPosition 手算会错轴。
        t.position = new Vector3(cx, walkY, cz);
        t.rotation = Quaternion.Euler(0f, rotY, 0f);
        var ps = parent.lossyScale;
        if (ps.x <= 0.0001f) ps.x = 1f;
        if (ps.y <= 0.0001f) ps.y = 1f;
        if (ps.z <= 0.0001f) ps.z = 1f;
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(w / ps.x, 0.4f / ps.y, d / ps.z);
        col.center = new Vector3(0f, -0.2f / ps.y, 0f);
    }

    /// <summary>True for walkable colliders this editor regenerates: Col_Floor (visible
    /// floors / walkable items) and Col_AirFloor (air floors). Unity auto-suffixes
    /// duplicate sibling names with " (N)", so prefix-matching avoids stale colliders
    /// accumulating across write-backs.</summary>
    private static bool IsEditorFloorCollider(GameObject go)
    {
        if (go == null)
            return false;
        return go.name == "Col_Floor"
            || SceneFloorExporter.IsAirFloorColliderName(go.name)
            || go.name.StartsWith("Col_Floor (", StringComparison.Ordinal);
    }

    /// <summary>Walk-surface height convention shared with the web editor (floorHeight.ts):
    /// legacy default floors sit at visual y=-0.05 (plane) / 0.01 (themed) / 0 (air)
    /// while their walk surface is 0, so the dead zone [-0.05, 0.05] all means
    /// "ground level". Genuinely raised floors (y &gt; 0.05) lift the Col_Floor
    /// collider; genuinely sunken floors (y &lt; -0.05) lower it below ground
    /// (negative walk heights) — keeping legacy scenes' colliders exactly at y=0
    /// as before.</summary>
    private static float FloorWalkY(float y)
    {
        return (y >= -0.051f && y <= 0.05f) ? 0f : y;
    }

    private static void CreateColFloor(Transform parent, int groundLayer, float cx, float cz, float w, float d, float y, float rotY, string colliderName = null)
    {
        var name = string.IsNullOrEmpty(colliderName) ? "Col_Floor" : colliderName;
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Layout Editor Col_Floor");
        go.layer = groundLayer;
        var t = go.transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(cx, y, cz);
        t.localRotation = Quaternion.Euler(0f, rotY, 0f);
        t.localScale = Vector3.one;
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(w, 0.4f, d);
        col.center = new Vector3(0f, -0.2f, 0f);
        // 静态地面挂 ObjectContainer（IParentable）：玩家出生落地瞬间
        // PlayerRespawnBehaviour.OnGroundChange 就把复活锚点锁定在这块静态
        // 地板上（=出生点）；否则锚点延迟到第一次踩上 IParentable 物体才锁，
        // 会被动画组移动地板劫持——之后所有死亡都复活在移动地板边缘并随之
        // 移动。挂在这里（scale=1、Design/Collision 下）实体父挂载无变形；
        // 动画组成员的碰撞走 CreateColFloorOnItem/烘焙器，成员自身已挂，不受
        // 影响。SyncWalkableToFloors 每次写回重建碰撞体，存量场景自动治愈。
        if (go.GetComponent<ObjectContainer>() == null)
            Undo.AddComponent<ObjectContainer>(go);
    }

    /// <summary>空气地板没有可见 Plane，只有 Ground 层可行走碰撞盒（几何与普通
    /// Col_Floor 相同：size=(w,0.4,d)、center=(0,-0.2,0)，仅名称 Col_AirFloor 不同）。
    /// 无论 autoWalkable 开关都会创建/更新——否则空气地板没有任何作用。</summary>
    private static void ApplyAirFloorCollider(FloorDto floor, float snapStep,
        LayoutDocumentDto document, Dictionary<string, GameObject> createdObjects)
    {
        var parentPath = ResolvePartFloorParentPath(floor);
        // base 且 parentPath 缺省/被 slot 前缀污染（Resolve 返回 null）→ Design/Collision
        // （与原 null 兜底一致；污染路径不再回吃 floor.parentPath）。
        if (string.IsNullOrEmpty(parentPath))
            parentPath = "Design/Collision";
        var parent = LayoutEditorHierarchy.FindOrCreatePath(parentPath);
        if (parent == null)
        {
            Debug.LogWarning("[LayoutEditor] ApplyAirFloorCollider: parent path not found \"" + parentPath + "\"");
            return;
        }

        float w = floor.widthUnits > 0f ? floor.widthUnits : (floor.widthCells > 0 ? floor.widthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
        float d = floor.depthUnits > 0f ? floor.depthUnits : (floor.depthCells > 0 ? floor.depthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);

        var t = FindAirFloorTransform(floor, document);
        bool inMoveGroup = IsFloorInMoveGroup(floor, document);
        if (t != null)
        {
            ReparentPartFloor(t, floor);
            Undo.RecordObject(t, "Layout Editor Air Floor");
            Undo.RecordObject(t.gameObject, "Layout Editor Air Floor");
            if (!inMoveGroup)
            {
                var pos = floor.localPosition != null ? floor.localPosition.ToVector3() : t.localPosition;
                pos.x = SnapScalar(pos.x, snapStep);
                pos.z = SnapScalar(pos.z, snapStep);
                t.localPosition = pos;
                t.localEulerAngles = new Vector3(0f, floor.localRotationY, 0f);
                t.localScale = Vector3.one;
            }
            var colGo = AirFloorRig.GetColliderObject(t.gameObject);
            var colT = colGo != null ? colGo.transform : t;
            var col = colT.GetComponent<BoxCollider>();
            if (col != null)
            {
                Undo.RecordObject(col, "Layout Editor Air Floor");
                col.size = new Vector3(w, 0.4f, d);
                col.center = new Vector3(0f, -0.2f, 0f);
            }
            floor.hierarchyPath = LayoutEditorHierarchy.GetHierarchyPath(t);
            if (!string.IsNullOrEmpty(floor.instanceId))
                createdObjects[floor.instanceId] = colGo != null ? colGo : t.gameObject;
            PurgeDuplicateAirFloors(colT, w, d);
            EnsureObjectContainerForMoveFloor(floor, document, colGo != null ? colGo : t.gameObject);
            return;
        }

        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer < 0)
            groundLayer = 9;

        var go = new GameObject(SceneFloorExporter.AirFloorColliderName);
        Undo.RegisterCreatedObjectUndo(go, "Layout Editor Air Floor");
        go.layer = groundLayer;
        var gt = go.transform;
        gt.SetParent(parent, false);
        var newPos = floor.localPosition != null ? floor.localPosition.ToVector3() : Vector3.zero;
        newPos.x = SnapScalar(newPos.x, snapStep);
        newPos.z = SnapScalar(newPos.z, snapStep);
        gt.localPosition = newPos;
        gt.localEulerAngles = new Vector3(0f, floor.localRotationY, 0f);
        gt.localScale = Vector3.one;
        var newCol = go.AddComponent<BoxCollider>();
        newCol.size = new Vector3(w, 0.4f, d);
        newCol.center = new Vector3(0f, -0.2f, 0f);

        floor.hierarchyPath = LayoutEditorHierarchy.GetHierarchyPath(gt);
        if (createdObjects != null && !string.IsNullOrEmpty(floor.instanceId))
            createdObjects[floor.instanceId] = go;
        PurgeDuplicateAirFloors(gt, w, d);
        EnsureObjectContainerForMoveFloor(floor, document, go);
    }

    /// <summary>Resolve an air-floor collider even when hierarchyPath still points at
    /// Design/Collision but the object was reparented under a move group.</summary>
    private static Transform FindAirFloorTransform(FloorDto floor, LayoutDocumentDto document)
    {
        var t = FindFloorTransform(floor);
        if (t != null)
            return t;
        if (floor == null || !floor.airFloor)
            return null;

        // 烘焙后的岛式层级：Design/.../动画组/AirFloor/Ground
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.IsValid())
        {
            foreach (var rootGo in scene.GetRootGameObjects())
            {
                foreach (var tr in rootGo.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name != AirFloorRig.GroundChildName)
                        continue;
                    if (tr.parent == null || !AirFloorRig.IsWrapperName(tr.parent.name))
                        continue;
                    var col = tr.GetComponent<BoxCollider>();
                    if (col == null)
                        continue;
                    if (!string.IsNullOrEmpty(floor.instanceId))
                    {
                        var id = "u:" + tr.gameObject.GetInstanceID();
                        if (id == floor.instanceId)
                            return tr;
                    }
                }
            }
        }

        if (document != null && document.AnimControls != null && document.AnimControls.groups != null
            && !string.IsNullOrEmpty(floor.instanceId))
        {
            foreach (var g in document.AnimControls.groups)
            {
                if (g == null || g.floorInstanceIds == null)
                    continue;
                bool inGroup = false;
                foreach (var fid in g.floorInstanceIds)
                {
                    if (fid == floor.instanceId) { inGroup = true; break; }
                }
                if (!inGroup)
                    continue;
                foreach (var o in g.memberOffsets ?? new AnimGroupMemberOffsetDto[0])
                {
                    if (o == null || o.instanceId != floor.instanceId || string.IsNullOrEmpty(o.hierarchyPath))
                        continue;
                    t = LayoutEditorHierarchy.FindByPath(o.hierarchyPath);
                    if (t != null)
                        return t;
                }
                foreach (var m in g.memberStatic ?? new AnimGroupMemberDto[0])
                {
                    if (m == null || m.instanceId != floor.instanceId || string.IsNullOrEmpty(m.hierarchyPath))
                        continue;
                    t = LayoutEditorHierarchy.FindByPath(m.hierarchyPath);
                    if (t != null)
                        return t;
                }
            }
        }

        float cx = floor.worldPosition != null ? floor.worldPosition.x : (floor.localPosition != null ? floor.localPosition.x : 0f);
        float cz = floor.worldPosition != null ? floor.worldPosition.z : (floor.localPosition != null ? floor.localPosition.z : 0f);
        float w = floor.widthUnits > 0f ? floor.widthUnits : (floor.widthCells > 0 ? floor.widthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
        float d = floor.depthUnits > 0f ? floor.depthUnits : (floor.depthCells > 0 ? floor.depthCells * LayoutEditorCatalogLookup.GridCellSize : 1.2f);
        Transform best = null;
        float bestDist = float.MaxValue;
        if (!scene.IsValid())
            return null;
        foreach (var rootGo in scene.GetRootGameObjects())
        {
            foreach (var col in rootGo.GetComponentsInChildren<BoxCollider>(true))
            {
                var go = col.gameObject;
                if (!SceneFloorExporter.IsAirFloorColliderName(go.name)
                    && go.name != AirFloorRig.GroundChildName)
                    continue;
                if (go.layer != 9 && LayerMask.LayerToName(go.layer) != "Ground")
                    continue;
                var b = col.bounds;
                if (Mathf.Abs(b.size.x - w) > 0.2f || Mathf.Abs(b.size.z - d) > 0.2f)
                    continue;
                float dx = b.center.x - cx;
                float dz = b.center.z - cz;
                float dist = dx * dx + dz * dz;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = col.transform;
                }
            }
        }
        return best != null && bestDist < 4f ? best : null;
    }

    /// <summary>Remove Col_AirFloor clones left from stale write-backs (same size,
    /// overlapping center). Keeps the canonical transform passed in.</summary>
    private static void PurgeDuplicateAirFloors(Transform keep, float w, float d)
    {
        if (keep == null)
            return;
        var keepCol = keep.GetComponent<BoxCollider>();
        if (keepCol == null)
            return;
        var keepCenter = keepCol.bounds.center;
        var doomed = new List<GameObject>();
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;
        foreach (var rootGo in scene.GetRootGameObjects())
        {
            foreach (var col in rootGo.GetComponentsInChildren<BoxCollider>(true))
            {
                var go = col.gameObject;
                if (go == keep.gameObject)
                    continue;
                if (!SceneFloorExporter.IsAirFloorColliderName(go.name)
                    && go.name != AirFloorRig.GroundChildName)
                    continue;
                var b = col.bounds;
                if (Mathf.Abs(b.size.x - w) > 0.2f || Mathf.Abs(b.size.z - d) > 0.2f)
                    continue;
                if ((b.center - keepCenter).sqrMagnitude > 0.25f)
                    continue;
                doomed.Add(go);
            }
        }
        foreach (var go in doomed)
            Undo.DestroyObjectImmediate(go);
    }

    /// <summary>动画组内可行走面须挂 ObjectContainer，DynamicLandscapeParenting 才能把
    /// 玩家/食材父挂载到随动画移动的碰撞体上。</summary>
    private static void EnsureObjectContainerForMoveFloor(FloorDto floor, LayoutDocumentDto document, GameObject go)
    {
        if (floor == null || go == null || string.IsNullOrEmpty(floor.instanceId))
            return;
        if (!IsFloorInMoveGroup(floor, document))
            return;
        var animated = AirFloorRig.GetAnimatedMember(go);
        if (animated == null)
            animated = go;
        if (animated.GetComponent<ObjectContainer>() == null)
            Undo.AddComponent<ObjectContainer>(animated);
    }

    private static void ApplyFloors(LayoutDocumentDto document, float snapStep,
        Dictionary<string, GameObject> createdObjects)
    {
        if (document == null)
            return;

        var docFloors = document.floors;
        if (docFloors == null)
            return;

        var before = SceneFloorExporter.ExportFromScene();
        RemoveUnmatchedFloors(before, docFloors);

        var usedIds = new HashSet<int>();
        foreach (var floor in docFloors)
        {
            if (floor == null)
                continue;
            // 空气地板：无可见 Plane，只维护可行走碰撞盒（几何同普通 Col_Floor，仅名称
            // 不同）。此处无条件创建/更新——否则关闭 autoWalkable 时空气地板没有碰撞盒
            // 就毫无作用；开启时随后由 SyncWalkableToFloors 重建，终态一致。
            if (floor.airFloor)
            {
                ApplyAirFloorCollider(floor, snapStep, document, createdObjects);
                continue;
            }
            // Raft floors are visualized via planks in items[]; keep the floor
            // entry only so SyncWalkableToFloors can emit one Col_Floor for the rect.
            if (floor.surfaceKind == "raft")
                continue;
            // Themed floors (carpet / ice / snow / …) are likewise visualized via
            // tiled prefab tiles in items[] — no Plane mesh is created for them.
            if (!string.IsNullOrEmpty(floor.prefabGuid))
            {
                // Converting solid -> themed: actively remove the old Plane so it
                // never lingers next to the prefab visualization (belt & braces —
                // RemoveUnmatchedFloors above already covers the common path).
                if (floor.instanceId == null || !floor.instanceId.StartsWith("new:", StringComparison.Ordinal))
                {
                    var oldPlane = FindFloorTransform(floor);
                    if (oldPlane != null)
                        Undo.DestroyObjectImmediate(oldPlane.gameObject);
                }
                continue;
            }
            if (string.IsNullOrEmpty(floor.hierarchyPath) && string.IsNullOrEmpty(floor.instanceId))
                continue;

            if (floor.instanceId != null && floor.instanceId.StartsWith("new:", StringComparison.Ordinal))
            {
                CreateFloorInstance(floor, snapStep, createdObjects);
                continue;
            }

            var t = FindFloorTransform(floor);
            if (t != null)
            {
                var id = t.gameObject.GetInstanceID();
                if (usedIds.Add(id))
                {
                    ApplyFloorTransform(t, floor, snapStep);
                    continue;
                }
            }

            CreateFloorInstance(floor, snapStep, createdObjects);
        }

        PurgeOrphanAirFloorsForDocument(document);
    }

    private static bool IsFloorInMoveGroup(FloorDto floor, LayoutDocumentDto document)
    {
        if (floor == null || string.IsNullOrEmpty(floor.instanceId)
            || document == null || document.AnimControls == null
            || document.AnimControls.groups == null)
            return false;
        foreach (var g in document.AnimControls.groups)
        {
            if (g == null || g.floorInstanceIds == null)
                continue;
            foreach (var fid in g.floorInstanceIds)
            {
                if (fid == floor.instanceId)
                    return true;
            }
        }
        return false;
    }

    /// <summary>删除文档空气地板之外的 Col_AirFloor / 残留 AirFloor 岛副本。</summary>
    private static void PurgeOrphanAirFloorsForDocument(LayoutDocumentDto document)
    {
        if (document == null || document.floors == null)
            return;
        var keep = new HashSet<GameObject>();
        foreach (var floor in document.floors)
        {
            if (floor == null || !floor.airFloor)
                continue;
            var t = FindAirFloorTransform(floor, document);
            if (t == null)
                continue;
            var colGo = AirFloorRig.GetColliderObject(t.gameObject);
            if (colGo != null)
                keep.Add(colGo);
            var animated = AirFloorRig.GetAnimatedMember(colGo != null ? colGo : t.gameObject);
            if (animated != null)
                keep.Add(animated);
        }
        var doomed = new List<GameObject>();
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid())
            return;
        foreach (var rootGo in scene.GetRootGameObjects())
        {
            foreach (var col in rootGo.GetComponentsInChildren<Transform>(true))
            {
                var go = col.gameObject;
                if (keep.Contains(go))
                    continue;
                if (AirFloorRig.IsColliderObject(go) || AirFloorRig.IsWrapperName(go.name))
                    doomed.Add(go);
            }
        }
        foreach (var go in doomed)
            Undo.DestroyObjectImmediate(go);
    }

    private static void ApplyFloorTransform(Transform t, FloorDto floor, float snapStep)
    {
        ReparentPartFloor(t, floor);
        Undo.RecordObject(t, "Layout Editor Floor");
        Undo.RecordObject(t.gameObject, "Layout Editor Floor");
        var pos = floor.localPosition != null ? floor.localPosition.ToVector3() : t.localPosition;
        // Match web finalizeFloor — snap with the web-sent precision (lossless for
        // half-cell aligned floor centers).
        pos.x = SnapScalar(pos.x, snapStep);
        pos.z = SnapScalar(pos.z, snapStep);
        t.localPosition = pos;
        t.localEulerAngles = new Vector3(t.localEulerAngles.x, floor.localRotationY, t.localEulerAngles.z);

        var scale = FloorScaleFromCells(floor, t.localScale.y);
        t.localScale = scale;

        // Authoritatively encode the surface kind into the GameObject name so a
        // type-corrected floor (ice/sand/...) survives save/reload — otherwise
        // InferSurfaceKind can only guess from the material and reverts to solid.
        t.gameObject.name = FloorGameObjectName(floor);

        ApplyFloorMaterial(t, floor);

        // warp（透视贴合）：每次写回按相机重建网格；从 warp 切回普通模式时
        // 把内嵌 warp 网格换回内置 Plane/Quad。
        if (IsWarpFloor(floor))
            EnsureWarpFloorMesh(t, floor);
        else
            RestoreBuiltinFloorMesh(t, floor);
    }

    /** GameObject name for a floor, encoding an optional tint color suffix so
     *  the tint survives save/reload. Image floors encode their texture path +
     *  mode + opacity (+ rotation when non-zero) so the state round-trips. */
    public const string ImageFloorPrefix = "imgfloor|";

    private static string FloorGameObjectName(FloorDto floor)
    {
        // Image floor: encode texture path (with '|' for '/') + mode + opacity
        // (+ rotation as a trailing field when non-zero).
        if (floor != null && !string.IsNullOrEmpty(floor.imageTexturePath))
        {
            var mode = string.IsNullOrEmpty(floor.imageMode) ? "stretch" : floor.imageMode;
            var op = floor.imageOpacity > 0f ? floor.imageOpacity : 1f;
            var name = ImageFloorPrefix
                + floor.imageTexturePath.Replace('/', '|') + "|" + mode + "|"
                + op.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            var rot = NormalizeImageRotation(floor.imageRotation);
            if (rot != 0) name += "|" + rot;
            return name;
        }

        var baseName = !string.IsNullOrEmpty(floor.displayName) ? floor.displayName : "Floor";
        // Strip a stale tint marker from the incoming display name first.
        var hash = baseName.IndexOf('#');
        if (hash >= 0) baseName = baseName.Substring(0, hash);
        if (string.IsNullOrEmpty(baseName)) baseName = "Floor";
        // Append the manual tint color as "#rrggbb" so the tint round-trips —
        // but only while enabled (disabled tint must not persist to the name).
        if (floor != null && floor.tintEnabled && !string.IsNullOrEmpty(floor.tintColor))
            baseName += "#" + floor.tintColor.TrimStart('#');
        return baseName;
    }

    /** Snap an image rotation to the supported 90° steps (0/90/180/270). */
    public static int NormalizeImageRotation(int rotation)
    {
        var r = ((rotation % 360) + 360) % 360;
        return ((r + 45) / 90 * 90) % 360;
    }

    /// <summary>透视贴合（warp）模式：网格名前缀，后缀 "_{w}x{d}" 记录作者设定的
    ///  碰撞盒格数（warp 网格本身覆盖整个相机视野，包围盒巨大且无意义，
    ///  SceneFloorExporter 靠该后缀还原 widthCells/depthCells 供碰撞盒使用）。</summary>
    public const string WarpMeshNamePrefix = "ImgWarpFloorMesh";
    /** 游戏画面宽高比（warp 网格按此比例反投影，编辑器 Scene 视图比例不同会有偏差）。 */
    private const float WarpAspect = 16f / 9f;
    /** warp 网格细分段数（分片仿射逼近投影变换，24 段肉眼无差）。 */
    private const int WarpMeshSegments = 24;

    private static bool IsWarpFloor(FloorDto floor)
    {
        return floor != null && !string.IsNullOrEmpty(floor.imageTexturePath)
            && floor.imageMode == "warp";
    }

    /** Parse an image-floor name back into (texturePath, mode, opacity, rotation).
     *  The name shape is: imgfloor|<path with | for />|<mode>|<opacity>[|<rotation>]
     *  — opacity and rotation are optional trailing numeric fields; a single
     *  trailing number is opacity, two trailing numbers are opacity + rotation. */
    public static bool TryParseImageFloorName(string name, out string texturePath, out string mode, out float opacity, out int rotation)
    {
        texturePath = null;
        mode = null;
        opacity = 1f;
        rotation = 0;
        if (string.IsNullOrEmpty(name) || !name.StartsWith(ImageFloorPrefix, StringComparison.Ordinal))
            return false;
        var rest = name.Substring(ImageFloorPrefix.Length);
        var parts = rest.Split('|');
        if (parts.Length < 2) return false;

        int last = parts.Length - 1;
        float parsedLast = 0f, parsedPrev = 0f;
        bool lastIsNum = float.TryParse(parts[last], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out parsedLast);
        bool prevIsNum = last >= 1 && float.TryParse(parts[last - 1], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out parsedPrev);

        int modeIndex;
        if (lastIsNum && prevIsNum && parts.Length >= 4)
        {
            rotation = NormalizeImageRotation(Mathf.RoundToInt(parsedLast));
            opacity = Mathf.Clamp01(parsedPrev);
            modeIndex = last - 2;
        }
        else if (lastIsNum)
        {
            opacity = Mathf.Clamp01(parsedLast);
            modeIndex = last - 1;
        }
        else
        {
            modeIndex = last;
        }
        if (modeIndex < 1) return false;
        mode = parts[modeIndex];
        texturePath = string.Join("/", parts, 0, modeIndex);
        return true;
    }

    private static Vector3 FloorScaleFromCells(FloorDto floor, float preserveY)
    {
        // warp 网格顶点已是绝对局部坐标（按相机视野烘焙），transform 缩放必须为 1。
        if (IsWarpFloor(floor))
            return new Vector3(1f, preserveY > 0f ? preserveY : 1f, 1f);

        var cell = LayoutEditorCatalogLookup.GridCellSize;
        int wcx = floor.widthCells > 0 ? floor.widthCells : Mathf.RoundToInt(floor.widthUnits / cell);
        int dcz = floor.depthCells > 0 ? floor.depthCells : Mathf.RoundToInt(floor.depthUnits / cell);
        if (wcx <= 0) wcx = 1;
        if (dcz <= 0) dcz = 1;

        float wU = wcx * cell;
        float dU = dcz * cell;

        if (floor.meshType == "quad")
            return new Vector3(wU, dU, preserveY > 0f ? preserveY : 1f);

        // plane: base 10x10
        return new Vector3(wU / 10f, preserveY > 0f ? preserveY : 1f, dU / 10f);
    }

    private static void ApplyFloorMaterial(Transform t, FloorDto floor)
    {
        var mr = t.GetComponent<MeshRenderer>();
        if (mr == null)
            return;

        // Image floor: one material instance per (texture, mode, tiling, opacity),
        //  baked via material _MainTex_ST + color alpha — NOT MaterialPropertyBlock,
        //  which is runtime-only state lost on scene save / bundle build (the old
        //  MPB path made exported floors lose their tiling + U-flip in the game).
        // The V axis is flipped (negative tiling + offset) because Unity's Plane UVs
        // render the texture upside-down when viewed from above.
        if (!string.IsNullOrEmpty(floor.imageTexturePath))
        {
            var rot = NormalizeImageRotation(floor.imageRotation);
            float opacity = floor.imageOpacity > 0f ? Mathf.Clamp01(floor.imageOpacity) : 1f;
            var texMat = IsWarpFloor(floor)
                ? WarpFloorMaterial(floor.imageTexturePath, opacity)
                : BakedImageFloorMaterial(floor, rot, opacity);
            if (texMat != null)
            {
                Undo.RecordObject(mr, "Layout Editor Floor Material");
                // 清掉旧 MPB 方案的残留（MPB 优先级高于材质，不清会盖住烘焙值）。
                mr.SetPropertyBlock(null);
                mr.sharedMaterial = texMat;
                return;
            }
        }

        // Non-image floors never use a texture-tiling block unless the size-tag
        // scaler below applies one — clear any stale block left from a previous
        // image-floor state.
        mr.SetPropertyBlock(null);

        // Manual tint feature: only when explicitly enabled does an explicit
        // tintColor recolor the floor (flat color). Disabled tint keeps the real
        // material, so you can switch materials without the tint overriding.
        Color tint;
        if (floor.tintEnabled && !string.IsNullOrEmpty(floor.tintColor) && ColorUtility.TryParseHtmlString(floor.tintColor, out tint))
        {
            Undo.RecordObject(mr, "Layout Editor Floor Material");
            mr.sharedMaterial = ColoredMaterial(tint);
            return;
        }

        Material mat = null;
        if (!string.IsNullOrEmpty(floor.materialGuid))
        {
            var path = AssetDatabase.GUIDToAssetPath(floor.materialGuid);
            if (!string.IsNullOrEmpty(path))
                mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        }
        else if (!string.IsNullOrEmpty(floor.materialAssetPath))
        {
            mat = AssetDatabase.LoadAssetAtPath<Material>(floor.materialAssetPath);
        }
        else if (!string.IsNullOrEmpty(floor.materialName))
        {
            string resolvedGuid, resolvedPath;
            if (LayoutEditorFloorMaterialsApi.TryResolveFloorMaterialByName(floor.materialName, out resolvedGuid, out resolvedPath))
                mat = AssetDatabase.LoadAssetAtPath<Material>(resolvedPath);
        }

        if (mat != null)
        {
            Undo.RecordObject(mr, "Layout Editor Floor Material");
            var baked = BakedMaterialFloorMaterial(floor, mat);
            mr.sharedMaterial = baked ?? mat;
        }
        else if (!string.IsNullOrEmpty(floor.materialName)
            && string.IsNullOrEmpty(floor.imageTexturePath)
            && !(floor.tintEnabled && !string.IsNullOrEmpty(floor.tintColor)))
        {
            var where = !string.IsNullOrEmpty(floor.hierarchyPath) ? floor.hierarchyPath : floor.instanceId;
            if (string.IsNullOrEmpty(where))
                where = t.name;
            LayoutEditorLog.LogWarning("Layout Editor: could not resolve floor material \""
                + floor.materialName + "\" for " + where);
        }
    }

    private static int EffectiveMaterialTilingW(FloorDto floor)
    {
        if (floor == null) return 1;
        return floor.materialTilingW > 0 ? floor.materialTilingW
            : (floor.widthCells > 0 ? floor.widthCells : 1);
    }

    private static int EffectiveMaterialTilingD(FloorDto floor)
    {
        if (floor == null) return 1;
        return floor.materialTilingD > 0 ? floor.materialTilingD
            : (floor.depthCells > 0 ? floor.depthCells : 1);
    }

    private static readonly System.Collections.Generic.Dictionary<string, Material> _materialFloorMats =
        new System.Collections.Generic.Dictionary<string, Material>();

    /// <summary>材质地板：按 tiling 格数烘焙 _MainTex/_BumpMap ST 到材质资产（非 MPB、
    ///  不落场景内嵌实例），与 RotatedImageTexture 同策略，保证 bundle 导出后平铺与
    ///  Shader 引用在真机可解析。覆盖段也在此烘焙（变体名追加后缀，SceneFloorExporter
    ///  回读覆盖态的通道，与 _tilingWxH 同构）：
    ///  · PBR（pbrOverride）→ _m&lt;0-100&gt;_s&lt;0-100&gt; + SetFloat _Metallic/_Glossiness
    ///  · 渲染模式（renderModeOverride）→ _rm&lt;0-3&gt; + ApplyStandardRenderMode 四态配方
    ///  段顺序固定 &lt;base&gt;[_tilingWxH][_rm#][_m##_s##]。源材质 shader 无 PBR/_Mode
    ///  属性（模型导入的 legacy shader，commonW1/W2 约半数地板材质）时，变体换内置
    ///  Standard 重建并拷贝贴图/颜色（与图片/染色地板的 Standard 工厂同策略）。</summary>
    private static Material BakedMaterialFloorMaterial(FloorDto floor, Material source)
    {
        if (source == null) return null;
        int tilingW = EffectiveMaterialTilingW(floor);
        int tilingD = EffectiveMaterialTilingD(floor);
        bool pbr = floor != null && floor.pbrOverride;
        bool rmo = floor != null && floor.renderModeOverride;
        bool sourceSupportsPbr = source.HasProperty("_Metallic") && source.HasProperty("_Glossiness");
        bool sourceSupportsMode = source.HasProperty("_Mode");
        int tagW, tagH;
        bool hasTag = TryParseFloorSizeTag(source.name, out tagW, out tagH);
        bool needTilingVariant = !(hasTag && tilingW == tagW && tilingD == tagH);
        if (!pbr && !rmo && !needTilingVariant)
            return source;

        var pbrSuffix = pbr
            ? LayoutEditorFloorMaterialsApi.PbrVariantSuffix(floor.metallic, floor.smoothness)
            : "";
        var rmSuffix = rmo
            ? LayoutEditorFloorMaterialsApi.RenderModeVariantSuffix(floor.renderMode)
            : "";
        var guidKey = !string.IsNullOrEmpty(floor.materialGuid) ? floor.materialGuid : source.name;
        var key = guidKey + "|tiling" + tilingW + "x" + tilingD + rmSuffix + pbrSuffix;
        Material m;
        if (_materialFloorMats.TryGetValue(key, out m) && m != null)
            return m;

        var assetPath = PersistedFloorMaterialAssetPath(source, tilingW, tilingD, needTilingVariant, rmSuffix, pbrSuffix);
        if (!string.IsNullOrEmpty(assetPath))
        {
            m = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (m != null)
            {
                _materialFloorMats[key] = m;
                return m;
            }
        }

        // legacy shader 换壳：Standard 变体 + 拷贝贴图/颜色，覆盖的浮点/混合态才有落点。
        // 找不到 Standard（编辑器理论不可达）则退回源材质克隆、覆盖失效。
        bool needsRebuild = (pbr && !sourceSupportsPbr) || (rmo && !sourceSupportsMode);
        var stdShader = needsRebuild ? Shader.Find("Standard") : null;
        m = stdShader != null ? new Material(stdShader) : new Material(source);
        m.name = LayoutEditorFloorMaterialsApi.StripFloorVariantSuffixes(source.name)
            + (needTilingVariant ? "_tiling" + tilingW + "x" + tilingD : "")
            + rmSuffix + pbrSuffix;
        if (stdShader != null)
            CopyFloorMaterialSurface(m, source);
        if (needTilingVariant)
        {
            if (hasTag)
                ApplyMaterialFloorStScale(m, source, tilingW, tilingD, tagW, tagH);
            else
                ApplyMaterialFloorDirectTiling(m, tilingW, tilingD);
        }
        if (pbr)
        {
            m.SetFloat("_Metallic", Mathf.Clamp01(floor.metallic));
            m.SetFloat("_Glossiness", Mathf.Clamp01(floor.smoothness));
        }
        if (rmo)
            ApplyStandardRenderMode(m, floor.renderMode);

        if (!string.IsNullOrEmpty(assetPath))
        {
            var dir = System.IO.Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !AssetDatabase.IsValidFolder(dir))
            {
                LayoutEditorHierarchy.EnsureAssetFolder(dir);
            }
            AssetDatabase.CreateAsset(m, assetPath);
            AlignFloorMaterialInfoBundle(assetPath);
            AssetDatabase.SaveAssets();
        }

        _materialFloorMats[key] = m;
        return m;
    }

    /// <summary>Unity Standard 渲染模式四态配方（与 StandardShaderUtils/材质 Inspector
    ///  的 Rendering Mode 切换一致）：0=Opaque 1=Cutout 2=Fade 3=Transparent。
    ///  _Mode/_SrcBlend/_DstBlend/_ZWrite/三个 alpha 关键字/RenderType tag/渲染队列
    ///  全量显式设置——四态互相切换不留旧状态残留。</summary>
    private static void ApplyStandardRenderMode(Material m, int mode)
    {
        if (m == null)
            return;
        if (mode < 0 || mode > 3)
            mode = 0;
        if (m.HasProperty("_Mode"))
            m.SetFloat("_Mode", (float)mode);
        switch (mode)
        {
            case 1: // Cutout
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                m.SetInt("_ZWrite", 1);
                m.EnableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                break;
            case 2: // Fade
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                break;
            case 3: // Transparent（预乘 alpha）
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                break;
            default: // Opaque
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                m.SetInt("_ZWrite", 1);
                m.DisableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Opaque");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                break;
        }
    }

    /// <summary>legacy → Standard 换壳时拷贝源材质的主色/主贴图/法线（含 ST）。
    ///  只拷这三样——金属度/光滑度由覆盖值 SetFloat，不拷金属贴图。</summary>
    private static void CopyFloorMaterialSurface(Material dest, Material source)
    {
        if (source.HasProperty("_Color") && dest.HasProperty("_Color"))
            dest.SetColor("_Color", source.GetColor("_Color"));
        if (source.HasProperty("_MainTex") && dest.HasProperty("_MainTex"))
        {
            dest.SetTexture("_MainTex", source.GetTexture("_MainTex"));
            dest.SetTextureScale("_MainTex", source.GetTextureScale("_MainTex"));
            dest.SetTextureOffset("_MainTex", source.GetTextureOffset("_MainTex"));
        }
        if (source.HasProperty("_BumpMap") && dest.HasProperty("_BumpMap"))
        {
            dest.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
            dest.SetTextureScale("_BumpMap", source.GetTextureScale("_BumpMap"));
            dest.SetTextureOffset("_BumpMap", source.GetTextureOffset("_BumpMap"));
        }
    }

    private static string PersistedFloorMaterialAssetPath(Material source, int tilingW, int tilingD,
        bool includeTiling, string rmSuffix, string pbrSuffix)
    {
        var setName = ResolveLevelSetNameFromActiveScene();
        if (string.IsNullOrEmpty(setName) || source == null)
            return null;
        var baseName = LayoutEditorFloorMaterialsApi.StripFloorVariantSuffixes(source.name);
        if (string.IsNullOrEmpty(baseName))
            baseName = source.name;
        return "Assets/LevelSets/" + setName + "/materials/" + baseName
            + (includeTiling ? "_tiling" + tilingW + "x" + tilingD : "")
            + rmSuffix + pbrSuffix + ".mat";
    }

    private static string ResolveLevelSetNameFromActiveScene()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid())
            return null;
        var path = (scene.path ?? "").Replace('\\', '/');
        const string prefix = "Assets/LevelSets/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
            return null;
        var rest = path.Substring(prefix.Length);
        var slash = rest.IndexOf('/');
        return slash > 0 ? rest.Substring(0, slash) : null;
    }

    /// <summary>烘焙地板材质归入关卡集 info bundle（与 data/ 自定义 BGM 等同策略），
    ///  不可与场景共用 s_* bundle（Unity 禁止 scene+asset 同包）。</summary>
    private static void AlignFloorMaterialInfoBundle(string materialAssetPath)
    {
        var setName = ResolveLevelSetNameFromActiveScene();
        if (string.IsNullOrEmpty(setName))
            return;
        var setImporter = AssetImporter.GetAtPath("Assets/LevelSets/" + setName);
        if (setImporter == null || string.IsNullOrEmpty(setImporter.assetBundleName))
            return;
        var matImporter = AssetImporter.GetAtPath(materialAssetPath);
        if (matImporter == null)
            return;
        var infoBundle = setImporter.assetBundleName;
        if (matImporter.assetBundleName == infoBundle)
            return;
        matImporter.SetAssetBundleNameAndVariant(infoBundle, "");
        matImporter.SaveAndReimport();
    }

    private static void ApplyMaterialFloorStScale(Material dest, Material source,
        int tilingW, int tilingD, int tagW, int tagH)
    {
        if (source.HasProperty("_MainTex"))
        {
            var scale = source.GetTextureScale("_MainTex");
            var offset = source.GetTextureOffset("_MainTex");
            dest.SetTextureScale("_MainTex", new Vector2(
                scale.x * tilingW / tagW, scale.y * tilingD / tagH));
            dest.SetTextureOffset("_MainTex", offset);
        }
        if (source.HasProperty("_BumpMap"))
        {
            var scale = source.GetTextureScale("_BumpMap");
            var offset = source.GetTextureOffset("_BumpMap");
            dest.SetTextureScale("_BumpMap", new Vector2(
                scale.x * tilingW / tagW, scale.y * tilingD / tagH));
            dest.SetTextureOffset("_BumpMap", offset);
        }
    }

  /** 无 sizeTag 材质：与图片 tile 模式相同，翻转 U 轴以匹配 Plane UV。 */
    private static void ApplyMaterialFloorDirectTiling(Material m, int tilingW, int tilingD)
    {
        if (m.HasProperty("_MainTex"))
        {
            m.SetTextureScale("_MainTex", new Vector2(-tilingW, tilingD));
            m.SetTextureOffset("_MainTex", new Vector2(tilingW, 0f));
        }
        if (m.HasProperty("_BumpMap"))
        {
            m.SetTextureScale("_BumpMap", new Vector2(-tilingW, tilingD));
            m.SetTextureOffset("_BumpMap", new Vector2(tilingW, 0f));
        }
    }

    private static readonly System.Text.RegularExpressions.Regex FloorSizeTagRegex =
        new System.Text.RegularExpressions.Regex(@"_([0-9]+)x([0-9]+)(?:_|$)");

    /// <summary>材质 id 中的尺寸标签（mat_kevin_floor_12x8 → 12×8），
    ///  与 LayoutEditorFloorMaterialsApi.SizeTagOf 同一正则。</summary>
    private static bool TryParseFloorSizeTag(string materialName, out int w, out int h)
    {
        w = 0;
        h = 0;
        var m = FloorSizeTagRegex.Match(materialName ?? "");
        if (!m.Success)
            return false;
        return int.TryParse(m.Groups[1].Value, out w)
            && int.TryParse(m.Groups[2].Value, out h)
            && w > 0 && h > 0;
    }

    private static readonly System.Collections.Generic.Dictionary<string, Material> _imageFloorMats =
        new System.Collections.Generic.Dictionary<string, Material>();

    /** Shared runtime material for an image floor (one per uploaded texture +
     *  rotation), with the texture assigned. Per-floor tiling is set on each
     *  renderer via a MaterialPropertyBlock, so one shared material serves
     *  floors of any size. 90°-step rotations are baked into a rotated texture
     *  asset (_MainTex_ST cannot express a 90° rotation). */
    private static Material ImageFloorMaterial(string texturePath, int rotation)
    {
        // In-game the plane renders the texture rotated 180° relative to the
        // editor preview, so bake a 180° compensation into every rotation.
        rotation = NormalizeImageRotation(rotation + 180);
        var key = texturePath + "|rot" + rotation;
        Material m;
        if (_imageFloorMats.TryGetValue(key, out m) && m != null)
            return m;
        var tex = rotation == 0
            ? AssetDatabase.LoadAssetAtPath<Texture>(texturePath)
            : RotatedImageTexture(texturePath, rotation);
        if (tex == null) return null;
        var shader = Shader.Find("Standard")
            ?? Shader.Find("Universal Render Pipeline/Lit")
            ?? Shader.Find("UI/Default");
        m = new Material(shader);
        m.mainTexture = tex;
        m.name = "img_floor_" + System.IO.Path.GetFileNameWithoutExtension(texturePath)
            + (rotation != 0 ? "_rot" + rotation : "");
        // Put the material in a transparent render mode so the per-floor opacity
        // (set via MaterialPropertyBlock _Color/_BaseColor alpha) is respected.
        SetupTransparentMode(m);
        _imageFloorMats[key] = m;
        return m;
    }

    /// <summary>带烘焙 ST/透明度的图片地板材质（每 texture+mode+tiling+opacity 一份，
    ///  直接写进材质并随场景序列化；替代旧 MPB 方案——MPB 不落盘，导出 bundle 后
    ///  平铺计数与 U 轴镜像全部丢失）。旋转走旋转贴图资产，与共享版一致。</summary>
    private static Material BakedImageFloorMaterial(FloorDto floor, int rotation, float opacity)
    {
        float tileX = 1f, tileY = 1f;
        if (floor.imageMode == "tile")
        {
            tileX = floor.widthCells > 0 ? floor.widthCells : 1;
            tileY = floor.depthCells > 0 ? floor.depthCells : 1;
        }
        var key = floor.imageTexturePath + "|rot" + rotation + "|" + floor.imageMode
            + "|" + tileX + "x" + tileY + "|op" + opacity.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture);
        Material m;
        if (_imageFloorMats.TryGetValue(key, out m) && m != null)
            return m;

        var src = ImageFloorMaterial(floor.imageTexturePath, rotation);
        if (src == null) return null;
        m = new Material(src);
        m.name = src.name + "_baked";
        // Unity's Plane UVs mirror the texture horizontally; flip U (negative
        // tiling + compensating offset) so the image renders upright/correct.
        if (m.HasProperty("_MainTex"))
            m.SetTextureScale("_MainTex", new Vector2(-tileX, tileY));
        if (m.HasProperty("_MainTex"))
            m.SetTextureOffset("_MainTex", new Vector2(tileX, 0f));
        m.color = new Color(1f, 1f, 1f, opacity);
        _imageFloorMats[key] = m;
        return m;
    }

    /// <summary>warp（透视贴合）地板材质：直接用原始贴图（ImageFloorMaterial 会给
    ///  Plane 遗留问题烘焙 180° 旋转贴图，warp 的 NDC 直构 UV 不需要——否则画面里
    ///  图片会转 180°）。90° 旋转烘焙进网格 UV，ST 恒等，透明度进颜色。</summary>
    private static Material WarpFloorMaterial(string texturePath, float opacity)
    {
        var key = texturePath + "|warp|op" + opacity.ToString("0.###",
            System.Globalization.CultureInfo.InvariantCulture);
        Material m;
        if (_imageFloorMats.TryGetValue(key, out m) && m != null)
            return m;

        var tex = AssetDatabase.LoadAssetAtPath<Texture>(texturePath);
        if (tex == null) return null;
        var shader = Shader.Find("Standard")
            ?? Shader.Find("Universal Render Pipeline/Lit")
            ?? Shader.Find("UI/Default");
        m = new Material(shader);
        m.mainTexture = tex;
        m.name = "img_warp_" + System.IO.Path.GetFileNameWithoutExtension(texturePath);
        SetupTransparentMode(m);
        m.color = new Color(1f, 1f, 1f, opacity);
        _imageFloorMats[key] = m;
        return m;
    }

    /// <summary>屏幕 NDC(fx/fy ∈ [0,1]，左下原点) → 贴图 UV，含 90° 步进旋转
    ///  （俯视顺时针：显示(u,v) ← 源(1-v,u) 等）。warp 网格 UV 直接对应屏幕坐标，
    ///  无 Plane UV 的镜像问题。</summary>
    private static Vector2 WarpUv(float fx, float fy, int rotation)
    {
        float u = fx, v = fy;
        switch (rotation)
        {
            case 90: u = 1f - fy; v = fx; break;
            case 180: u = 1f - fx; v = 1f - fy; break;
            case 270: u = fy; v = 1f - fx; break;
        }
        return new Vector2(u, v);
    }

    /// <summary>构建/重建 warp（透视贴合）网格：把游戏画面（16:9 视锥）的 NxN 网格
    ///  反投影到地板高度的地面上，UV = 屏幕位置。由此图片在游戏画面里显示为原样
    ///  （四角对齐屏幕梯形四角、不透视变形）。网格为场景内嵌对象（随场景保存/打包），
    ///  名字携带作者设定的碰撞盒格数 "_WxD" 供导出器还原。</summary>
    private static void EnsureWarpFloorMesh(Transform t, FloorDto floor)
    {
        var mf = t.GetComponent<MeshFilter>();
        if (mf == null) return;

        var cam = FindSceneCamera();
        if (cam == null)
        {
            Debug.LogWarning("[LayoutEditor] warp 地板未找到场景相机，保留原网格。");
            return;
        }

        int wcx = floor.widthCells > 0 ? floor.widthCells
            : Mathf.RoundToInt(floor.widthUnits / LayoutEditorCatalogLookup.GridCellSize);
        int dcz = floor.depthCells > 0 ? floor.depthCells
            : Mathf.RoundToInt(floor.depthUnits / LayoutEditorCatalogLookup.GridCellSize);
        if (wcx <= 0) wcx = 1;
        if (dcz <= 0) dcz = 1;

        int segs = WarpMeshSegments;
        var camPos = cam.transform.position;
        var camRot = cam.transform.rotation;
        float halfH = Mathf.Tan(Mathf.Clamp(cam.fieldOfView, 1f, 170f) * 0.5f * Mathf.Deg2Rad);
        float halfW = halfH * WarpAspect;
        float floorY = t.position.y;
        var worldToLocal = t.worldToLocalMatrix;
        int rot = NormalizeImageRotation(floor.imageRotation);

        int count = (segs + 1) * (segs + 1);
        var verts = new Vector3[count];
        var norms = new Vector3[count];
        var uvs = new Vector2[count];
        int vi = 0;
        for (int j = 0; j <= segs; j++)
        {
            float fy = (float)j / segs;
            for (int i = 0; i <= segs; i++, vi++)
            {
                float fx = (float)i / segs;
                // NDC 左下原点 → 相机空间射线（+x 右、+y 上、+z 前）。
                var dir = camRot * new Vector3((fx * 2f - 1f) * halfW, (fy * 2f - 1f) * halfH, 1f);
                if (dir.y > -1e-4f) dir.y = -1e-4f; // 越过地平线的极端角点：钳到近平水平
                float dist = (floorY - camPos.y) / dir.y;
                if (dist < 0f) dist = 0f;
                if (dist > 500f) dist = 500f;
                var world = camPos + dir * dist;
                verts[vi] = worldToLocal.MultiplyPoint3x4(world);
                norms[vi] = Vector3.up;
                uvs[vi] = WarpUv(fx, fy, rot);
            }
        }

        var tris = new int[segs * segs * 6];
        int ti = 0;
        for (int j = 0; j < segs; j++)
        {
            for (int i = 0; i < segs; i++)
            {
                int a = j * (segs + 1) + i;
                int b = a + 1;
                int c = a + segs + 1;
                int d = c + 1;
                // 顶点序保证法线朝上（+Y）。
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }
        }

        var mesh = new Mesh();
        mesh.name = WarpMeshNamePrefix + "_" + wcx + "x" + dcz;
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateBounds();

        var old = mf.sharedMesh;
        Undo.RecordObject(mf, "Layout Editor Warp Floor Mesh");
        mf.sharedMesh = mesh;
        // 旧 warp 网格是上一轮的场景内嵌对象，替换后清掉防累积（内置 Plane/Quad 不动）。
        if (old != null && old != mesh && !string.IsNullOrEmpty(old.name)
            && old.name.StartsWith(WarpMeshNamePrefix, StringComparison.Ordinal)
            && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(old)))
            UnityEngine.Object.DestroyImmediate(old);
    }

    /// <summary>从 warp 切回普通模式时，把内嵌 warp 网格换回内置 Plane/Quad
    ///  （缩放已由 FloorScaleFromCells 恢复为格数换算值）。</summary>
    private static void RestoreBuiltinFloorMesh(Transform t, FloorDto floor)
    {
        var mf = t.GetComponent<MeshFilter>();
        if (mf == null) return;
        var cur = mf.sharedMesh;
        if (cur == null || string.IsNullOrEmpty(cur.name)
            || !cur.name.StartsWith(WarpMeshNamePrefix, StringComparison.Ordinal))
            return;

        var wantQuad = floor != null && floor.meshType == "quad";
        var tmp = GameObject.CreatePrimitive(wantQuad ? PrimitiveType.Quad : PrimitiveType.Plane);
        var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        UnityEngine.Object.DestroyImmediate(tmp);

        var old = mf.sharedMesh;
        Undo.RecordObject(mf, "Layout Editor Floor Mesh Restore");
        mf.sharedMesh = mesh;
        if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(old)))
            return;
        UnityEngine.Object.DestroyImmediate(old);
    }

    /** Asset path of the rotated copy of an uploaded floor texture. */
    private static string RotatedTexturePath(string texturePath, int rotation)
    {
        var dir = System.IO.Path.GetDirectoryName(texturePath);
        dir = string.IsNullOrEmpty(dir) ? "" : dir.Replace('\\', '/') + "/";
        var stem = System.IO.Path.GetFileNameWithoutExtension(texturePath);
        return dir + stem + "_rot" + rotation + ".png";
    }

    /** Load-or-create a clockwise-rotated (90° steps) copy of an uploaded floor
     *  texture as a real asset next to the source, so scene-saved materials keep
     *  a persistent texture reference. Decodes from file bytes, so the source
     *  import settings (read/write) don't matter. */
    private static Texture RotatedImageTexture(string texturePath, int rotation)
    {
        var rotPath = RotatedTexturePath(texturePath, rotation);
        var existing = AssetDatabase.LoadAssetAtPath<Texture>(rotPath);
        if (existing != null) return existing;

        try
        {
            var bytes = System.IO.File.ReadAllBytes(System.IO.Path.GetFullPath(texturePath));
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!src.LoadImage(bytes))
            {
                UnityEngine.Object.DestroyImmediate(src);
                return null;
            }
            var dst = RotateTextureClockwise(src, rotation);
            UnityEngine.Object.DestroyImmediate(src);
            if (dst == null) return null;
            var png = dst.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(dst);
            System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath(rotPath), png);
            AssetDatabase.ImportAsset(rotPath);
            return AssetDatabase.LoadAssetAtPath<Texture>(rotPath);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[LayoutEditor] Failed to rotate image floor texture: " + e.Message);
            return null;
        }
    }

    /** Rotate a texture clockwise by 90/180/270 degrees (viewed upright). */
    private static Texture2D RotateTextureClockwise(Texture2D src, int rotation)
    {
        var pix = src.GetPixels32();
        int w = src.width, h = src.height;
        Texture2D dst;
        Color32[] outp;
        if (rotation == 180)
        {
            dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
            outp = new Color32[pix.Length];
            for (int i = 0; i < pix.Length; i++)
                outp[i] = pix[pix.Length - 1 - i];
        }
        else if (rotation == 90 || rotation == 270)
        {
            dst = new Texture2D(h, w, TextureFormat.RGBA32, false);
            outp = new Color32[pix.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // Pixel rows are bottom-up. 90 CW (upright): x' = y, y' = w-1-x.
                    // 270 CW: x' = h-1-y, y' = x.
                    int di = rotation == 90
                        ? (w - 1 - x) * h + y
                        : x * h + (h - 1 - y);
                    outp[di] = pix[y * w + x];
                }
            }
        }
        else
        {
            return null;
        }
        dst.SetPixels32(outp);
        dst.Apply();
        return dst;
    }

    /** Switch a Standard (or URP/Lit) material into Fade/Transparent mode so that
     *  the color alpha controls opacity. No-op for unknown shaders. */
    private static void SetupTransparentMode(Material m)
    {
        if (m == null) return;
        // Built-in Standard shader.
        if (m.HasProperty("_Mode"))
        {
            m.SetFloat("_Mode", 2f); // Fade
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = 3000;
            return;
        }
        // Universal RP / Lit: toggle the _Surface property + surface options keyword.
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f); // 1 = Transparent
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = 3000;
        }
    }

    private static readonly System.Collections.Generic.Dictionary<string, Material> _tintedFloorMats =
        new System.Collections.Generic.Dictionary<string, Material>();

    /** A shared runtime flat-color material for the manual floor-tint feature,
     *  cached by hex color so all floors of the same tint share one instance. */
    private static Material ColoredMaterial(Color c)
    {
        var key = ColorUtility.ToHtmlStringRGBA(c);
        Material m;
        if (!_tintedFloorMats.TryGetValue(key, out m) || m == null)
        {
            var shader = Shader.Find("Standard")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("UI/Default");
            m = new Material(shader);
            m.color = c;
            m.name = "floor_tint_" + key;
            _tintedFloorMats[key] = m;
        }
        return m;
    }

    private static void CreateFloorInstance(FloorDto floor, float snapStep,
        Dictionary<string, GameObject> createdObjects)
    {
        if (floor != null && floor.surfaceKind == "raft")
            return;

        // part 感知父路径（与物件 CreateInstance 对称）：partId 进 slot、base 归
        // Art/Ground 且 sanitize slot 前缀污染（v3.4；此前直接吃文档 parentPath，
        // new: 地板会被建到陈旧 slot 路径下）。
        var parentPath = ResolvePartFloorParentPath(floor);
        if (string.IsNullOrEmpty(parentPath))
            parentPath = "Art/Ground";
        var parent = LayoutEditorHierarchy.FindOrCreatePath(parentPath);
        if (parent == null)
            parent = LayoutEditorHierarchy.FindOrCreatePath("Art");

        var isQuad = floor.meshType == "quad";
        var primitive = GameObject.CreatePrimitive(isQuad ? PrimitiveType.Quad : PrimitiveType.Plane);
        // Remove the default collider - floor collision is handled by Col_Floor.
        var collider = primitive.GetComponent<Collider>();
        if (collider != null)
            UnityEngine.Object.DestroyImmediate(collider);

        Undo.RegisterCreatedObjectUndo(primitive, "Layout Editor Floor Create");
        primitive.transform.SetParent(parent, false);
        primitive.name = FloorGameObjectName(floor);

        var pos = floor.localPosition != null ? floor.localPosition.ToVector3() : Vector3.zero;
        pos.x = SnapScalar(pos.x, snapStep);
        pos.z = SnapScalar(pos.z, snapStep);
        if (Mathf.Abs(pos.y) < 0.0001f)
            pos.y = -0.05f;
        primitive.transform.localPosition = pos;
        primitive.transform.localEulerAngles = new Vector3(0f, floor.localRotationY, 0f);
        primitive.transform.localScale = FloorScaleFromCells(floor, 1f);

        ApplyFloorMaterial(primitive.transform, floor);
        if (IsWarpFloor(floor))
            EnsureWarpFloorMesh(primitive.transform, floor);

        if (createdObjects != null && floor != null && !string.IsNullOrEmpty(floor.instanceId))
            createdObjects[floor.instanceId] = primitive;
    }

    private static Transform FindFloorTransform(FloorDto floor)
    {
        if (floor == null)
            return null;

        if (!string.IsNullOrEmpty(floor.instanceId) && floor.instanceId.StartsWith("u:", StringComparison.Ordinal))
        {
            int id;
            if (int.TryParse(floor.instanceId.Substring(2), out id))
            {
                var obj = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (obj != null)
                    return obj.transform;
            }
        }

        var path = !string.IsNullOrEmpty(floor.hierarchyPath) ? floor.hierarchyPath : floor.instanceId;
        if (string.IsNullOrEmpty(path))
            return null;
        return LayoutEditorHierarchy.FindByPath(path);
    }

    private static void RemoveUnmatchedFloors(List<FloorDto> before, FloorDto[] docFloors)
    {
        var unmatched = new List<FloorDto>(before);
        if (docFloors == null)
            docFloors = new FloorDto[0];

        foreach (var doc in docFloors)
        {
            if (doc == null)
                continue;
            if (doc.instanceId != null && doc.instanceId.StartsWith("new:", StringComparison.Ordinal))
                continue;
            // Raft floors carry no Plane mesh (visualized via planks in items[]),
            // so a raft floor must NOT rescue a pre-existing solid Plane — otherwise
            // converting solid -> raft leaves the old Plane behind as a stray floor.
            if (doc.surfaceKind == "raft")
                continue;
            // Themed floors are also visualized via tiled prefabs (no Plane) — same
            // reasoning when converting solid -> themed.
            if (!string.IsNullOrEmpty(doc.prefabGuid))
                continue;

            for (int i = 0; i < unmatched.Count; i++)
            {
                if (FloorMatches(unmatched[i], doc))
                {
                    unmatched.RemoveAt(i);
                    break;
                }
            }
        }

        for (int i = 0; i < unmatched.Count; i++)
        {
            var t = FindFloorTransform(unmatched[i]);
            if (t != null)
                Undo.DestroyObjectImmediate(t.gameObject);
        }
    }

    private static bool FloorMatches(FloorDto scene, FloorDto doc)
    {
        if (scene == null || doc == null)
            return false;
        if (!string.IsNullOrEmpty(doc.instanceId) && doc.instanceId.StartsWith("u:", StringComparison.Ordinal))
            return scene.instanceId == doc.instanceId;
        var docPath = !string.IsNullOrEmpty(doc.hierarchyPath) ? doc.hierarchyPath : doc.instanceId;
        return !string.IsNullOrEmpty(docPath) && scene.hierarchyPath == docPath;
    }

    private static void RemoveUnmatchedSceneItems(List<LayoutItemDto> before, LayoutItemDto[] documentItems, string only = null)
    {
        var unmatched = new List<LayoutItemDto>(before);
        if (documentItems == null)
            documentItems = new LayoutItemDto[0];

        foreach (var doc in documentItems)
        {
            if (doc == null)
                continue;
            if (doc.instanceId != null && doc.instanceId.StartsWith("new:", StringComparison.Ordinal))
                continue;

            var matchedIndex = -1;
            for (int i = 0; i < unmatched.Count; i++)
            {
                if (SceneItemMatchesDocumentItem(unmatched[i], doc))
                {
                    matchedIndex = i;
                    break;
                }
            }

            if (matchedIndex >= 0)
                unmatched.RemoveAt(matchedIndex);
        }

        var deletedCount = 0;
        var skippedCount = 0;
        for (int i = 0; i < unmatched.Count; i++)
        {
            if (only == "items" && !IsGameplayItem(unmatched[i]))
            {
                skippedCount++;
                continue;
            }
            if (only == "decor" && !IsDecorSceneItem(unmatched[i]))
            {
                skippedCount++;
                continue;
            }
            if (only == "floors" && !IsSurfaceLikeSceneItem(unmatched[i]))
            {
                skippedCount++;
                continue;
            }
            DeleteItem(unmatched[i]);
            deletedCount++;
        }

        if (deletedCount > 0 || skippedCount > 0)
            Debug.Log("[LayoutEditor] RemoveUnmatchedSceneItems: deleted " + deletedCount
                + " unmatched items" + (skippedCount > 0 ? ", skipped " + skippedCount + " non-gameplay items" : "")
                + " (total before: " + before.Count + ", doc: " + documentItems.Length + ")");
    }

    private static bool IsGameplayItem(LayoutItemDto item)
    {
        if (item == null)
            return false;
        var path = item.hierarchyPath ?? "";
        return path.StartsWith("Design/", StringComparison.Ordinal);
    }

    /// <summary>
    /// Decor-scope deletion candidate: a prefab item under Art/ that is not a
    /// collision stub and not a surface item (themed floor tiles / background
    /// prefabs / travelators belong to the floor layer and must survive a
    /// decor-only write-back).
    /// </summary>
    private static bool IsDecorSceneItem(LayoutItemDto item)
    {
        if (item == null)
            return false;
        var path = item.hierarchyPath ?? "";
        if (!path.StartsWith("Art/", StringComparison.Ordinal))
            return false;
        if (item.stubKind == "Collision")
            return false;
        return !IsSurfaceLikeSceneItem(item);
    }

    /// <summary>
    /// Surface (floor-layer) prefab item, mirroring build-catalog.mjs surfaceMeta:
    /// themed floor tiles, background/environment prefabs, travelators.
    /// </summary>
    private static bool IsSurfaceLikeSceneItem(LayoutItemDto item)
    {
        if (item == null)
            return false;
        var id = "";
        if (!string.IsNullOrEmpty(item.prefabAssetPath))
            id = System.IO.Path.GetFileNameWithoutExtension(item.prefabAssetPath);
        if (string.IsNullOrEmpty(id))
            id = item.displayName ?? "";
        if (string.IsNullOrEmpty(id))
            return false;

        var n = id.ToLowerInvariant();
        if (n == "sky" || n.Contains("background"))
            return true;
        if (id == "raft_water" || id == "Water_01" || id == "alien_gue" || id == "sand_01")
            return true;
        if (id == "p_dlc5_camp_water" || id == "p_dlc5_camp_river")
            return true;
        if (n.StartsWith("raft_raft_", StringComparison.Ordinal))
            return true;
        if (n.Contains("floor") || n.Contains("carpet") || n.Contains("blacktiles") || n.Contains("walkway"))
            return true;
        if (id == "Travelator")
            return true;
        return false;
    }

    private static bool SceneItemMatchesDocumentItem(LayoutItemDto scene, LayoutItemDto doc)
    {
        if (scene == null || doc == null)
            return false;

        if (!string.IsNullOrEmpty(doc.instanceId) && doc.instanceId.StartsWith("u:", StringComparison.Ordinal))
            return scene.instanceId == doc.instanceId;

        var docPath = !string.IsNullOrEmpty(doc.hierarchyPath) ? doc.hierarchyPath : doc.instanceId;
        if (!string.IsNullOrEmpty(docPath) && scene.hierarchyPath == docPath)
            return true;

        return !string.IsNullOrEmpty(doc.instanceId) && scene.instanceId == doc.instanceId;
    }

    private static void ApplyCollisionItem(LayoutItemDto item, float snapStep, HashSet<int> usedSceneObjectIds, Dictionary<string, GameObject> createdObjects)
    {
        var itemSnap = SnapStepForItem(item, snapStep);
        if (item.instanceId != null && item.instanceId.StartsWith("new:", StringComparison.Ordinal))
        {
            var parentPath = !string.IsNullOrEmpty(item.parentPath)
                ? item.parentPath
                : "Design/Collision";
            var parent = LayoutEditorHierarchy.FindOrCreatePath(parentPath);
            if (parent == null)
            {
                Debug.LogWarning("[LayoutEditor] ApplyCollisionItem: parent path not found \"" + parentPath + "\" for " + (item.displayName ?? "?"));
                return;
            }

            var go = new GameObject(item.displayName ?? "Collision");
            Undo.RegisterCreatedObjectUndo(go, "Layout Editor Create Collision");
            go.transform.SetParent(parent, false);
            if (item.worldPosition != null)
            {
                var wp = item.worldPosition.ToVector3();
                wp.x = SnapScalar(wp.x, itemSnap);
                wp.z = SnapScalar(wp.z, itemSnap);
                go.transform.position = wp;
            }
            else
            {
                var pos = item.localPosition != null ? item.localPosition.ToVector3() : Vector3.zero;
                pos.x = SnapScalar(pos.x, itemSnap);
                pos.z = SnapScalar(pos.z, itemSnap);
                go.transform.localPosition = pos;
            }
            go.transform.localEulerAngles = new Vector3(
                item.localRotationX != 0f ? item.localRotationX : 0f,
                item.localRotationY,
                item.localRotationZ != 0f ? item.localRotationZ : 0f);
            if (item.localScale != null)
            {
                var sc = item.localScale.ToVector3();
                var cur = go.transform.localScale;
                if (IsInvalidScaleComponent(sc.x)) sc.x = cur.x;
                if (IsInvalidScaleComponent(sc.y)) sc.y = cur.y;
                if (IsInvalidScaleComponent(sc.z)) sc.z = cur.z;
                go.transform.localScale = sc;
            }
            var col = go.AddComponent<BoxCollider>();
            // 空气墙：1 格占地 = GridCellSize（1.2）×1.132 高；1.132 为魔法数供导出识别。
            var cell = LayoutEditorCatalogLookup.GridCellSize;
            col.size = item.airWall
                ? new Vector3(cell, 1.132f, cell)
                : new Vector3(cell, 2f, cell);
            if (item.airWall)
            {
                col.center = item.colliderCenter != null
                    ? item.colliderCenter.ToVector3()
                    : new Vector3(0f, 1.132f * 0.5f, 0f);
            }
            else if (item.colliderCenter != null)
                col.center = item.colliderCenter.ToVector3();
            if (!string.IsNullOrEmpty(item.instanceId))
                createdObjects[item.instanceId] = go;
            return;
        }

        var t = FindItemTransform(item);
        if (t != null)
        {
            var objectId = t.gameObject.GetInstanceID();
            if (usedSceneObjectIds.Contains(objectId))
                return;
            usedSceneObjectIds.Add(objectId);
            Undo.RecordObject(t, "Layout Editor Move");
            var pos = item.localPosition != null ? item.localPosition.ToVector3() : t.localPosition;
            pos.x = SnapScalar(pos.x, itemSnap);
            pos.z = SnapScalar(pos.z, itemSnap);
            t.localPosition = pos;
            t.localEulerAngles = new Vector3(item.localRotationX, item.localRotationY, item.localRotationZ);
            ApplyItemScale(t, item);
            // 修复空气墙碰撞几何：水平 1.2×1.2（一格）、高 1.132，center 与文档一致。
            if (item.airWall)
            {
                var col = t.GetComponent<BoxCollider>();
                if (col != null)
                {
                    Undo.RecordObject(col, "Layout Editor Collision");
                    var cell = LayoutEditorCatalogLookup.GridCellSize;
                    col.size = new Vector3(cell, 1.132f, cell);
                    col.center = item.colliderCenter != null
                        ? item.colliderCenter.ToVector3()
                        : new Vector3(0f, 1.132f * 0.5f, 0f);
                }
            }
        }
    }

    /// <summary>
    /// Snap step used when writing positions back. The web client sends the selected
    /// placement precision (0.1 / 0.01 / 0.001) as the `snap` parameter; every web-side
    /// position — grid-snapped (half-cell 0.6 lattice) or free-placed — is a multiple of
    /// that precision, so snapping with it is lossless for all items.
    /// </summary>
    private static float SnapStepForItem(LayoutItemDto item, float snapStep)
    {
        return snapStep;
    }

    // ============================ 空气斜坡（v9） ============================

    /// <summary>场景中空气斜坡根节点的固定名称（导出按名称识别，仿 Col_AirFloor）。</summary>
    public const string AirSlopeColliderName = "Col_AirSlope";

    /// <summary>每级台阶的碰撞厚度（米）。</summary>
    private const float AirSlopeStepThickness = 0.2f;

    /// <summary>相邻台阶的水平搭接（米），消除台间缝隙。导出反推 run 时扣除，须与
    /// SceneLayoutExporter 共用，故 public。</summary>
    public const float AirSlopeStepOverlap = 0.05f;

    /// <summary>GroundCast c_maxGroundAngle = 58°：文档坡角硬上限（UI/校验同款）。</summary>
    private const float AirSlopeMaxAngle = 58f;

    /// <summary>
    /// 空气斜坡 = 隐形阶梯（Ground 层）+ 游戏原生 Steppable 上步机制。
    ///
    /// 演进史（两次实测失败后的终版方案）：
    ///  v1 SlopedGround 层倾斜盒 —— 本工程矩阵 Players(8)×SlopedGround(28) 关闭，
    ///     玩家物理上碰不到，直接穿过；
    ///  v2 Ground 层倾斜盒 —— 碰撞与落地检测都通，但纯物理攀爬被每固定步的
    ///     SetVelocity（按当前地面切平面重写速度，ProgressVelocityWrtFriction）
    ///     干扰，实测 10° 坡仍走不上去；
    ///  v3（本版）阶梯 + Steppable —— 游戏自带的上步机制：chef 撞上带 Steppable
    ///     的碰撞体时（ClientPlayerControlsImpl_Default.OnCollisionEnter →
    ///     StepOntoObject），把接触点竖直投影到该 Steppable 平面并【直接传送】
    ///     上去（升高 ≤ StepHeightMax=0.65 才放行）。每级台阶 ≤0.3m，逐级触发
    ///     = 确定性行走，不依赖任何物理攀爬假设；这正是原版跨高度地形的机制。
    ///
    /// 结构：根节点 Col_AirSlope（无碰撞体，position=锚点：俯视占地中心 + startY，
    /// rotation=(0,yaw,0)），子节点 Step×N（BoxCollider + Steppable + PlaneTransform
    /// 孙节点标记台面平面）。每级顶面 = startY + (i+1)·stepH，沿 local +Z 逐级抬升。
    /// yaw 即 localRotationY（Unity 前向语义）。
    /// </summary>
    private static void ApplyAirSlopeItem(LayoutItemDto item, float snapStep, HashSet<int> usedSceneObjectIds, Dictionary<string, GameObject> createdObjects)
    {
        var slope = item.slope;
        if (slope == null)
        {
            Debug.LogWarning("[LayoutEditor] ApplyAirSlopeItem: missing slope params for " + (item.displayName ?? "?"));
            return;
        }

        var cell = LayoutEditorCatalogLookup.GridCellSize;
        float angle = Mathf.Clamp(slope.angleDeg, 0.5f, AirSlopeMaxAngle);
        float run = Mathf.Max(cell * 0.5f, slope.lengthCells * cell);
        float width = Mathf.Max(cell * 0.5f, slope.widthCells * cell);

        // 解析锚点（俯视占地中心；y = 低端地板顶面高度 = 第一级前方地面）。
        Vector3 anchor;
        if (item.worldPosition != null)
        {
            anchor = item.worldPosition.ToVector3();
            anchor.x = SnapScalar(anchor.x, snapStep);
            anchor.z = SnapScalar(anchor.z, snapStep);
        }
        else if (item.localPosition != null)
        {
            anchor = item.localPosition.ToVector3();
            anchor.x = SnapScalar(anchor.x, snapStep);
            anchor.z = SnapScalar(anchor.z, snapStep);
        }
        else
        {
            anchor = Vector3.zero;
        }

        // 阶梯量化：目标每级 ≤0.2m；水平长度下限（每级 ≥0.35m，防长坡级数爆炸）
        // 只在步高安全（≤0.45m，给 StepHeightMax=0.65 留余量）时生效——陡坡宁可
        // 级密也不允许步高逼近上限（0.64m 的台沿会撞 0.65 校验失败）。
        float rise = Mathf.Tan(angle * Mathf.Deg2Rad) * run;
        int steps = Mathf.Clamp(Mathf.CeilToInt(rise / 0.2f), 2, 64);
        int maxByRun = Mathf.Max(2, Mathf.FloorToInt(run / 0.35f));
        if (steps > maxByRun && rise / maxByRun <= 0.45f)
            steps = maxByRun;
        if (rise / steps > 0.45f)
            steps = Mathf.Clamp(Mathf.CeilToInt(rise / 0.45f), 2, 64);
        float stepRun = run / steps;
        float stepH = rise / steps;

        // Ground 层（矩阵 Players×Ground 开启；SlopedGround(28) 与 Players 的物理
        // 碰撞在本工程矩阵中关闭，实测玩家会穿过 28 层——见方法头注释）。
        int slopeLayer = LayerMask.NameToLayer("Ground");
        if (slopeLayer < 0)
            slopeLayer = 9;

        // ---- 更新已有实例（根节点保持 instanceId 稳定，子级重建）----
        var t = FindItemTransform(item);
        if (t != null)
        {
            var objectId = t.gameObject.GetInstanceID();
            if (usedSceneObjectIds.Contains(objectId))
                return;
            usedSceneObjectIds.Add(objectId);
            Undo.RecordObject(t, "Layout Editor Air Slope");
            t.position = anchor;
            t.localEulerAngles = new Vector3(0f, item.localRotationY, 0f);
            RebuildAirSlopeSteps(t, width, steps, stepRun, stepH, run, slopeLayer, angle, rise, slope.debugColor);
            if (!string.IsNullOrEmpty(item.instanceId))
                createdObjects[item.instanceId] = t.gameObject;
            return;
        }

        // ---- 新建 ----
        var parentPath = !string.IsNullOrEmpty(item.parentPath) ? item.parentPath : "Design/Collision";
        var parent = LayoutEditorHierarchy.FindOrCreatePath(parentPath);
        if (parent == null)
        {
            Debug.LogWarning("[LayoutEditor] ApplyAirSlopeItem: parent path not found \"" + parentPath + "\"");
            return;
        }
        var go = new GameObject(AirSlopeColliderName);
        Undo.RegisterCreatedObjectUndo(go, "Layout Editor Air Slope");
        go.transform.SetParent(parent, false);
        go.transform.position = anchor;
        go.transform.localEulerAngles = new Vector3(0f, item.localRotationY, 0f);
        RebuildAirSlopeSteps(go.transform, width, steps, stepRun, stepH, run, slopeLayer, angle, rise, slope.debugColor);
        if (!string.IsNullOrEmpty(item.instanceId))
            createdObjects[item.instanceId] = go;
    }

    /// <summary>（重）建阶梯子级：Step_i = Ground 层 BoxCollider + Steppable（含
    /// PlaneTransform 孙节点）。顶面高度 = (i+1)·stepH（相对根 = startY），
    /// 第 i 级覆盖 local z ∈ [−run/2 + i·stepRun, −run/2 + (i+1)·stepRun]。
    /// debugColor 非空时追加 DebugVis 子节点（半透明薄板，游戏内可见，排查用）。</summary>
    private static void RebuildAirSlopeSteps(Transform root, float width, int steps, float stepRun, float stepH, float run, int layer, float angleDeg, float rise, string debugColor)
    {
        for (int i = root.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(root.GetChild(i).gameObject);

        // 旧版结构残留：v1/v2 曾把倾斜 BoxCollider 直接挂在根上，必须清掉，
        // 否则会与新台阶并存成一块隐形歪板。
        var staleCol = root.GetComponent<BoxCollider>();
        if (staleCol != null)
            Undo.DestroyObjectImmediate(staleCol);
        root.gameObject.layer = 0;

        for (int i = 0; i < steps; i++)
        {
            var seg = new GameObject("Step");
            Undo.RegisterCreatedObjectUndo(seg, "Layout Editor Air Slope Step");
            seg.transform.SetParent(root, false);
            seg.transform.localPosition = new Vector3(0f, (i + 1) * stepH - AirSlopeStepThickness * 0.5f, -run * 0.5f + (i + 0.5f) * stepRun);
            seg.transform.localRotation = Quaternion.identity;
            seg.layer = layer;
            var col = seg.AddComponent<BoxCollider>();
            col.size = new Vector3(width, AirSlopeStepThickness, stepRun + AirSlopeStepOverlap);
            col.center = Vector3.zero;

            // Steppable 平面标记：位于本台阶顶面中心、朝向 = 根朝向（水平面）。
            var plane = new GameObject("PlaneTransform");
            plane.transform.SetParent(seg.transform, false);
            plane.transform.localPosition = new Vector3(0f, AirSlopeStepThickness * 0.5f, 0f);

            var steppable = Undo.AddComponent<Steppable>(seg);
            var so = new SerializedObject(steppable);
            var prop = so.FindProperty("m_planeTransform");
            if (prop != null)
            {
                prop.objectReferenceValue = plane.transform;
                so.ApplyModifiedProperties();
            }
            else
            {
                // 字段改名兜底：找不到序列化路径时按字段反射（Steppable 私有字段）。
                var field = typeof(Steppable).GetField("m_planeTransform", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (field != null)
                    field.SetValue(steppable, plane.transform);
            }
        }

        // ---- 调试显示（可选）：贴着理想坡面的半透明薄板，游戏内可见。 ----
        Color dbg;
        if (!string.IsNullOrEmpty(debugColor) && ColorUtility.TryParseHtmlString(debugColor, out dbg))
            CreateAirSlopeDebugVis(root, width, angleDeg, rise, run, dbg);
    }

    /// <summary>调试薄板厚度（米）：比台阶薄、不与台面共面，避免深度争夺。</summary>
    private const float AirSlopeDebugThickness = 0.12f;

    /// <summary>调试薄板透明度（“淡颜色”）：固定淡显，颜色由 debugColor 决定。</summary>
    private const float AirSlopeDebugAlpha = 0.35f;

    /// <summary>调试材质缓存（按 hex 键）：与 _tintedFloorMats 同款内存实例模式，
    /// 场景保存/打包时会嵌入场景（MPB 才会丢，见 ApplyFloorMaterial 注释）。</summary>
    private static readonly Dictionary<string, Material> _slopeDebugMats = new Dictionary<string, Material>();

    private static Material SlopeDebugMaterial(Color c)
    {
        var key = ColorUtility.ToHtmlStringRGBA(c);
        Material m;
        if (!_slopeDebugMats.TryGetValue(key, out m) || m == null)
        {
            var shader = Shader.Find("Standard");
            if (shader == null)
                shader = Shader.Find("UI/Default");
            m = new Material(shader);
            // Standard 透明（Fade/AlphaBlend）配方（Unity 2017 手工切换渲染模式）。
            m.SetFloat("_Mode", 2f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.color = new Color(c.r, c.g, c.b, AirSlopeDebugAlpha);
            m.name = "airslope_debug_" + key;
            _slopeDebugMats[key] = m;
        }
        return m;
    }

    /// <summary>在根下创建 DebugVis 子节点：Cube 薄板贴理想坡面（根局部系：
    /// 表面从 (0,0,−run/2) 到 (0,rise,+run/2)，绕 X 轴 −angle 倾斜）。</summary>
    private static void CreateAirSlopeDebugVis(Transform root, float width, float angleDeg, float rise, float run, Color c)
    {
        var vis = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var col = vis.GetComponent<Collider>();
        if (col != null)
            UnityEngine.Object.DestroyImmediate(col);
        Undo.RegisterCreatedObjectUndo(vis, "Layout Editor Air Slope DebugVis");
        vis.name = "DebugVis";
        vis.transform.SetParent(root, false);
        float rad = angleDeg * Mathf.Deg2Rad;
        float cosA = Mathf.Cos(rad);
        float sinA = Mathf.Sin(rad);
        float slabLen = run / cosA;
        // 根局部系：坡面中点 (0, rise/2, 0)，法线 (0, cosA, −sinA)；盒中心沿法线退半厚。
        vis.transform.localPosition = new Vector3(0f, rise * 0.5f - cosA * (AirSlopeDebugThickness * 0.5f), sinA * (AirSlopeDebugThickness * 0.5f));
        vis.transform.localRotation = Quaternion.Euler(new Vector3(-angleDeg, 0f, 0f));
        vis.transform.localScale = new Vector3(width, AirSlopeDebugThickness, slabLen);
        var mr = vis.GetComponent<MeshRenderer>();
        mr.sharedMaterial = SlopeDebugMaterial(c);
    }

    /// <summary>分 P 写回目标父路径：文档 parentPath 若仍指向 Design/Counters 等旧路径，
    /// 强制解析为 Design/PartSlots/&lt;pid&gt;/…（与 web serialize 一致）。</summary>
    private static string ResolvePartParentPath(string partId, string documentParentPath, string defaultParentPath)
    {
        if (!PartTransitionBakery.HasPartScope(partId))
        {
            // base：parentPath 被 slot 前缀污染（棘轮事故残留）→ 归位默认父路径；
            // 缺省也回落默认父路径，配合 ReparentToLayoutParent 的 base 解锁分支
            // 把错拖进 slot 的物件搬回（正常 base 物件不受影响——解锁分支只对
            // 位于 slot 子树内的对象生效）。
            var basePath = documentParentPath;
            if (string.IsNullOrEmpty(basePath)
                || basePath.StartsWith(PartTransitionBakery.SlotsRootPath + "/", StringComparison.Ordinal))
                return defaultParentPath;
            return basePath;
        }
        var slotPrefix = PartTransitionBakery.SlotsRootPath + "/" + partId + "/";
        if (!string.IsNullOrEmpty(documentParentPath)
            && documentParentPath.StartsWith(slotPrefix, StringComparison.Ordinal))
            return documentParentPath;
        if (string.IsNullOrEmpty(defaultParentPath))
            defaultParentPath = "Art";
        var sub = defaultParentPath;
        const string designPrefix = "Design/";
        if (defaultParentPath.StartsWith(designPrefix, StringComparison.Ordinal)
            && defaultParentPath.Length > designPrefix.Length)
            sub = defaultParentPath.Substring(designPrefix.Length);
        return slotPrefix + sub;
    }

    private static string ResolvePartItemParentPath(LayoutItemDto item, string assetPath)
    {
        var catalogParent = LayoutEditorCatalogLookup.DefaultParentForAssetPath(assetPath);
        return ResolvePartParentPath(item.partId, item.parentPath, catalogParent);
    }

    private static string ResolvePartFloorParentPath(FloorDto floor)
    {
        if (floor == null || !PartTransitionBakery.HasPartScope(floor.partId))
        {
            // base：parentPath 被 slot 前缀污染（棘轮事故残留/陈旧导出）→ 返回 null，
            // 由调用方按各自语义兜底（可见地板 Art/Ground / 空气地板碰撞
            // Design/Collision）；未污染则原样返回（含 null）。
            var basePath = floor != null ? floor.parentPath : null;
            if (!string.IsNullOrEmpty(basePath)
                && basePath.StartsWith(PartTransitionBakery.SlotsRootPath + "/", StringComparison.Ordinal))
                return null;
            return basePath;
        }
        var slotPrefix = PartTransitionBakery.SlotsRootPath + "/" + floor.partId + "/";
        if (!string.IsNullOrEmpty(floor.parentPath)
            && floor.parentPath.StartsWith(slotPrefix, StringComparison.Ordinal))
            return floor.parentPath;
        return slotPrefix + "Ground";
    }

    private static bool IsTransformUnderPartSlot(Transform t, string partId)
    {
        if (t == null || string.IsNullOrEmpty(partId))
            return false;
        var needle = PartTransitionBakery.SlotsRootPath + "/" + partId + "/";
        var path = LayoutEditorHierarchy.GetHierarchyPath(t);
        return path != null && path.IndexOf(needle, StringComparison.Ordinal) >= 0;
    }

    /// <summary>对象是否位于任一阶段的 slot 子树内（base 棘轮解锁判定用）。</summary>
    private static bool IsTransformUnderAnyPartSlot(Transform t)
    {
        if (t == null)
            return false;
        var path = LayoutEditorHierarchy.GetHierarchyPath(t);
        return path != null
            && path.IndexOf(PartTransitionBakery.SlotsRootPath + "/", StringComparison.Ordinal) >= 0;
    }

    private static void ReparentToLayoutParent(Transform t, string parentPath, string partId, string logLabel)
    {
        if (t == null || string.IsNullOrEmpty(parentPath))
            return;
        if (!PartTransitionBakery.HasPartScope(partId))
        {
            // base 条目对称改挂（v3.4 棘轮解锁）：此前 base 直接 return 只进不出——
            // 物件/地板移入某 P 再移回 base 时场景对象永远滞留 slot 内随旧 P 下沉。
            // 现仅在对象确实位于任一 slot 子树时才搬回文档父路径；正常 base 对象
            // 不动（保持历史行为，避免 stale parentPath 误搬）。
            if (!IsTransformUnderAnyPartSlot(t))
                return;
        }
        var parent = LayoutEditorHierarchy.FindOrCreatePath(parentPath);
        if (parent == null)
        {
            LayoutEditorLog.LogWarning("[PartLevel] 改挂失败：父路径不存在 \"" + parentPath + "\"（"
                + (logLabel != null ? logLabel : t.name) + "）");
            return;
        }
        if (t.parent == parent)
            return;
        Undo.RecordObject(t, "Layout Editor Part Reparent");
        t.SetParent(parent, true);
        LayoutEditorLog.Log("[PartLevel] 已改挂至 " + parentPath + "："
            + (logLabel != null ? logLabel : t.name));
    }

    private static void ReparentPartItem(Transform t, LayoutItemDto item, string assetPath)
    {
        if (t == null || item == null)
            return;
        var parentPath = ResolvePartItemParentPath(item, assetPath);
        ReparentToLayoutParent(t, parentPath, item.partId,
            item.displayName != null ? item.displayName : item.instanceId);
    }

    private static void ReparentPartFloor(Transform t, FloorDto floor)
    {
        if (t == null || floor == null)
            return;
        var parentPath = ResolvePartFloorParentPath(floor);
        if (string.IsNullOrEmpty(parentPath)
            && !PartTransitionBakery.HasPartScope(floor.partId)
            && IsTransformUnderAnyPartSlot(t))
        {
            // base 棘轮解锁兜底（文档 parentPath 缺省/污染）：可见地板归 Art/Ground，
            // 空气地板碰撞归 Design/Collision。
            parentPath = floor.airFloor ? "Design/Collision" : "Art/Ground";
        }
        ReparentToLayoutParent(t, parentPath, floor.partId,
            floor.instanceId != null ? floor.instanceId : floor.hierarchyPath);
    }

    /// <summary>首轮写回后兜底：partId 已盖章但仍在 Design/Counters 等旧父下的物件迁入 slot。</summary>
    private static void EnsurePartScopedItemHierarchy(LayoutDocumentDto document,
        Dictionary<string, GameObject> createdObjects)
    {
        if (!PartTransitionBakery.IsPartEnabled(document) || document.items == null)
            return;
        for (int i = 0; i < document.items.Length; i++)
        {
            var item = document.items[i];
            if (item == null || !PartTransitionBakery.HasPartScope(item.partId))
                continue;
            GameObject go;
            if (createdObjects != null && !string.IsNullOrEmpty(item.instanceId)
                && createdObjects.TryGetValue(item.instanceId, out go) && go != null)
            {
                if (IsTransformUnderPartSlot(go.transform, item.partId))
                    continue;
            }
            else
            {
                var tr = FindItemTransform(item);
                go = tr != null ? tr.gameObject : null;
            }
            if (go == null)
                continue;
            if (IsTransformUnderPartSlot(go.transform, item.partId))
                continue;
            var assetPath = item.prefabAssetPath;
            if (string.IsNullOrEmpty(assetPath) && !string.IsNullOrEmpty(item.prefabGuid))
                assetPath = AssetDatabase.GUIDToAssetPath(item.prefabGuid);
            ReparentPartItem(go.transform, item, assetPath);
        }
    }

    private static GameObject CreateInstance(LayoutItemDto item, GameObject prefab, string assetPath, Vector3 pos, float rotY, Vector3? worldPos = null)
    {
        var catalogParent = LayoutEditorCatalogLookup.DefaultParentForAssetPath(assetPath);
        var parentPath = item.parentPath;
        if (string.IsNullOrEmpty(parentPath))
            parentPath = catalogParent;
        parentPath = ResolvePartParentPath(item.partId, parentPath, catalogParent);

        var parent = LayoutEditorHierarchy.FindOrCreatePath(parentPath);
        if (parent == null)
        {
            LayoutEditorLog.LogWarning("[Applier] CreateInstance: parent path not found \"" + parentPath
                + "\" for " + assetPath + " (displayName: " + (item.displayName ?? "?") + ")");
            return null;
        }

        LayoutEditorLog.Log("[创建] " + (item.displayName ?? "?") + " id=" + (item.instanceId ?? "?")
            + " prefab=" + assetPath);
        var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        if (instance == null)
        {
            LayoutEditorLog.LogWarning("[Applier] CreateInstance: InstantiatePrefab returned null for "
                + assetPath + " (displayName: " + (item.displayName ?? "?") + ")");
            return null;
        }
        LayoutEditorLog.Log("[创建完成] " + (item.displayName ?? "?") + " prefab=" + assetPath);

        Undo.RegisterCreatedObjectUndo(instance, "Layout Editor Create");
        instance.transform.SetParent(parent, false);
        if (worldPos.HasValue)
            instance.transform.position = worldPos.Value;
        else
            instance.transform.localPosition = pos;
        // Preserve the doc's euler X/Z (quad floor tiles lie flat via x=90; Z rotation
        // is web-editable since v9) instead of forcing identity — otherwise recreated
        // tiles render standing up and tilted decor loses its lean.
        instance.transform.localEulerAngles = new Vector3(item.localRotationX, rotY, item.localRotationZ);
        ApplyItemScale(instance.transform, item);

        if (!string.IsNullOrEmpty(item.displayName))
            instance.name = item.displayName;
        EnsureUniqueSiblingName(instance.transform);

        LayoutEditorStubIO.ApplyStub(instance, item);
        return instance;
    }

    /// <summary>同名兄弟去重：按钮事件组的 SendTriggerToObject 按 GameObject.Find(名字)
    /// 投递，两个断头台等同类目标同名时事件全部命中第一个。同父下按兄弟顺序，
    /// 靠前的保留原名，靠后的追加 " (n)"（n 取最小空闲值）。幂等：重跑不再改名，
    /// 首对象名保持稳定（旧烘焙引用不断）。</summary>
    private static void EnsureUniqueSiblingName(Transform t)
    {
        if (t == null)
            return;
        var parent = t.parent;
        if (parent == null)
            return;

        int myIndex = t.GetSiblingIndex();
        string name = t.name;
        bool earlierDuplicate = false;
        for (int i = 0; i < myIndex; i++)
        {
            if (parent.GetChild(i).name == name)
            {
                earlierDuplicate = true;
                break;
            }
        }
        if (!earlierDuplicate)
            return;

        int suffix = 1;
        while (true)
        {
            string candidate = name + " (" + suffix + ")";
            bool taken = false;
            for (int i = 0; i < parent.childCount; i++)
            {
                if (i == myIndex)
                    continue;
                if (parent.GetChild(i).name == candidate)
                {
                    taken = true;
                    break;
                }
            }
            if (!taken)
            {
                Undo.RecordObject(t.gameObject, "Layout Editor Unique Name");
                t.name = candidate;
                return;
            }
            suffix++;
        }
    }

    /// <summary>缩放分量是否为「脏数据」（0 / NaN / Infinity），需要回退到当前值。
    /// 负数是合法的 Unity 镜像约定（如 DLC4 池塘/路径装饰的 localScale.x=-7），
    /// 必须原样保留——2026-09-17 之前这里用 `s.x &lt;= 0f`，把负数也当脏数据回退，
    /// 对「同步布局」新建的物件（CreateInstance 里 t.localScale 是刚实例化预制体
    /// 的默认缩放，通常是 1）会把镜像装饰的负号和量级一起冲掉，同步后镜像水体/
    /// 路径装饰被压扁成默认大小（dlc04 池塘同步到 jia_carnival 复现）。</summary>
    private static bool IsInvalidScaleComponent(float v)
    {
        return v == 0f || float.IsNaN(v) || float.IsInfinity(v);
    }

    private static void ApplyItemScale(Transform t, LayoutItemDto item)
    {
        if (item == null || item.localScale == null)
            return;
        var s = item.localScale.ToVector3();
        if (IsInvalidScaleComponent(s.x)) s.x = t.localScale.x;
        if (IsInvalidScaleComponent(s.y)) s.y = t.localScale.y;
        if (IsInvalidScaleComponent(s.z)) s.z = t.localScale.z;
        // 文档显式携带 scale 即权威（含用户改回 1,1,1 的场景——旧的「≈1 则跳过」
        // 会让改回 1 永远写不进去）；未携带（新建物件默认无 localScale）则保持
        // prefab 默认 scale 不动。仅在与当前实例值有差异时写，避免无意义 SetDirty。
        if ((t.localScale - s).sqrMagnitude > 0.000001f)
            t.localScale = s;
    }

    private static Transform FindItemTransform(LayoutItemDto item)
    {
        if (item == null)
            return null;

        if (!string.IsNullOrEmpty(item.instanceId) && item.instanceId.StartsWith("u:", StringComparison.Ordinal))
        {
            int id;
            if (int.TryParse(item.instanceId.Substring(2), out id))
            {
                var obj = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (obj != null)
                    return obj.transform;
            }
        }

        var path = !string.IsNullOrEmpty(item.hierarchyPath) ? item.hierarchyPath : item.instanceId;
        if (string.IsNullOrEmpty(path))
            return null;
        return LayoutEditorHierarchy.FindByPath(path);
    }

    private static void DeleteItem(LayoutItemDto item)
    {
        var t = FindItemTransform(item);
        if (t == null)
            return;
        Undo.DestroyObjectImmediate(t.gameObject);
    }

    private static bool IsThemeBackgroundPrefab(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath))
            return false;
        var id = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        for (int i = 0; i < ThemeBackgroundPrefabNames.Length; i++)
        {
            if (ThemeBackgroundPrefabNames[i] == id)
                return true;
        }
        return false;
    }

    /// <summary>Prune only *stacked* theme-background duplicates (same prefab at the
    /// same position) — historically the doc kept at most one background, which broke
    /// legitimately tiled backgrounds such as a pond made of many p_dlc4_water_01
    /// tiles at distinct cells. Different-prefab or spatially distinct tiles survive.</summary>
    private static LayoutItemDto[] PruneThemeBackgroundItems(LayoutItemDto[] items)
    {
        if (items == null || items.Length == 0)
            return items ?? new LayoutItemDto[0];

        bool hasBg = false;
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] != null && IsThemeBackgroundPrefab(items[i].prefabAssetPath))
            {
                hasBg = true;
                break;
            }
        }
        if (!hasBg)
            return items;

        var result = new List<LayoutItemDto>(items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            var it = items[i];
            if (it == null)
                continue;
            if (IsThemeBackgroundPrefab(it.prefabAssetPath) && IsStackedBackgroundDuplicate(items, i))
                continue;
            result.Add(it);
        }
        return result.ToArray();
    }

    /// <summary>True when a later item uses the same background prefab at (nearly)
    /// the same position — i.e. an accidental stack, not a tiled pond.</summary>
    private static bool IsStackedBackgroundDuplicate(LayoutItemDto[] items, int idx)
    {
        var a = items[idx];
        var pa = a.worldPosition ?? a.localPosition;
        for (int j = idx + 1; j < items.Length; j++)
        {
            var b = items[j];
            if (b == null || !IsThemeBackgroundPrefab(b.prefabAssetPath))
                continue;
            if (b.prefabAssetPath != a.prefabAssetPath)
                continue;
            var pb = b.worldPosition ?? b.localPosition;
            if (pa == null || pb == null)
                return true;
            if (Mathf.Abs(pa.x - pb.x) < 0.01f
                && Mathf.Abs(pa.y - pb.y) < 0.01f
                && Mathf.Abs(pa.z - pb.z) < 0.01f)
                return true;
        }
        return false;
    }

    private static Vector3 SnapVector(Vector3 v, float step)
    {
        if (step <= 0f)
            return v;
        return new Vector3(
            SnapScalar(v.x, step),
            v.y,
            SnapScalar(v.z, step));
    }

    private static float SnapScalar(float v, float step)
    {
        if (step <= 0f)
            return v;
        return Mathf.Round(v / step) * step;
    }
}

public static class LayoutEditorSafety
{
    public static string LastError { get; private set; }

    public static bool PrepareSceneForApply()
    {
        LastError = null;
        try
        {
            LayoutEditorPseudoReload.EnsurePrepareForBuilding();
            return true;
        }
        catch (Exception ex)
        {
            LastError = "写回准备失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Play 模式（含正在进入或退出）下禁止写回。返回 null 表示可以写；
    /// 非 null 时应原样返回给调用方，且不得再开场景、写历史或落盘。
    /// </summary>
    public static string PlayModeWriteBlockReason()
    {
        if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            return "Unity 正在 Play 模式，写回已全部拦截。请先退出 Play 模式后再写回。";
        return null;
    }

    public static bool CheckCanApply()
    {
        LastError = null;
        var scene = SceneManager.GetActiveScene();
        var manager = scene.GetRootGameObjects()
            .Select(root => root.GetComponent<PseudoPrefabManager>())
            .FirstOrDefault(comp => comp != null);

        if (manager == null && LayoutEditorManagerCompat.OtherManagerActive)
        {
            LastError = "当前场景不是关卡，请先打开关卡场景再写回。";
            return false;
        }
        if (manager == null)
            manager = LayoutEditorManagerCompat.Current;

        if (manager != null && !manager.prepareForBuilding)
        {
            LastError =
                "请先点击 Tools - Toggle Prepare For Building 清除临时物体后再写回场景。";
            return false;
        }

        return true;
    }
}
